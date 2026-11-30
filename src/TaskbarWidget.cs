using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace LxFluentBar
{
    /// <summary>
    /// 贴在任务栏左侧的透明音乐信息条。Windows 不允许第三方原生任务栏控件，
    /// 这里用置顶的分层窗口对齐到任务栏区域实现同样的视觉效果。
    /// </summary>
    public class TaskbarWidget : Form
    {
        private const int DefaultW = 430;
        private const int MinW = 240;

        private int widgetW = DefaultW;
        private AppSettings settings = new AppSettings();

        private ThemePalette palette = ThemePalette.Dark;
        private Color accentRaw = Color.Empty;
        private bool lightTheme;
        private bool fullscreen;

        private readonly LxApi api;
        private readonly AudioSpectrum spectrum = new AudioSpectrum();
        private PlayerStatus status = new PlayerStatus();
        private bool online;
        private bool playing;

        private Image art;
        private Image artThumb;   // 按当前显示尺寸缓存的缩略图，避免每帧缩放大图
        private int artThumbSize;
        private string artUrl = "";
        private string artPending = "";

        private double progressBase;
        private int progressTick;

        private LyricDoc lyricDoc;
        private string lyricKey = "";
        private string lyricPending = "";
        private string lyricLastKey = "";
        private int lyricAttempt;
        private int lyricRetryAt;
        private int lastLyricIndex = -2;
        private int lyricLineStart;

        private float volume = 100;
        private int pendingVolume = -1;

        private bool hover;
        private int hoverButton = -1;

        private readonly System.Windows.Forms.Timer timer;
        private readonly System.Windows.Forms.Timer volumeTimer;
        private readonly System.Windows.Forms.Timer clickTimer;
        private bool clickPending;
        private Font titleFont;
        private Font artistFont;
        private float uiScale = 1f;
        private int fontDelta;
        private readonly float[] barLevels = new float[AudioSpectrum.BandCount];
        private int ticks;
        private bool renderDirty;
        private int lastRenderTick;

        private Bitmap surface;
        private Rectangle artRect;
        private Rectangle titleRect;
        private Rectangle artistRect;
        private Rectangle barsRect;
        private Rectangle prevRect;
        private Rectangle playRect;
        private Rectangle nextRect;

        public event EventHandler ToggleRequested;

        /// <summary>拖动过程中位置变化（用于悬浮窗跟随）。</summary>
        public event EventHandler Moved;

        /// <summary>拖动结束（用于保存位置）。</summary>
        public event EventHandler DragFinished;

        private bool dragging;
        private bool dragMoved;
        private Point dragMouseStart;
        private Point dragWindowStart;

        public TaskbarWidget(LxApi api)
        {
            this.api = api;

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            lightTheme = AppTheme.IsLight();
            accentRaw = AppTheme.AccentColor();
            palette = ThemePalette.Create(lightTheme, accentRaw);
            DoubleBuffered = true;
            Text = "洛雪音乐任务栏信息";
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);

            uiScale = 1f;
            fontDelta = 0;
            RebuildFonts();

            ClientSize = new Size(widgetW, 52);

            spectrum.Start();

            timer = new System.Windows.Forms.Timer();
            timer.Interval = 33; // 最高 30fps，老旧 CPU 上不再每 60ms 全量合成一帧
            timer.Tick += delegate { OnTick(); };
            timer.Start();

            // 滚轮调音量：合并连续滚动，停止 200ms 后发送一次请求
            volumeTimer = new System.Windows.Forms.Timer();
            volumeTimer.Interval = 200;
            volumeTimer.Tick += delegate
            {
                volumeTimer.Stop();
                int v = pendingVolume;
                pendingVolume = -1;
                if (v > 0) api.SendAsync("volume", "volume", v.ToString());
            };

            // 单击任务栏音乐条延迟触发，用于区分双击（双击切换播放/暂停）
            clickTimer = new System.Windows.Forms.Timer();
            clickTimer.Interval = 280;
            clickTimer.Tick += delegate
            {
                clickTimer.Stop();
                if (!clickPending) return;
                clickPending = false;
                EventHandler handler = ToggleRequested;
                if (handler != null) handler(this, EventArgs.Empty);
            };

            SyncToTaskbar();
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW
                cp.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE，不抢焦点
                cp.ExStyle |= 0x00080000; // WS_EX_LAYERED，逐像素透明
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Render();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // 分层窗口由 UpdateLayeredWindow 负责呈现，无需 GDI 背景
        }

        public void ApplyStatus(PlayerStatus st)
        {
            if (st == null)
            {
                if (online)
                {
                    online = false;
                    playing = false;
                    status = new PlayerStatus();
                    RequestArt("");
                    ClearLyrics();
                    RequestRender();
                }
                return;
            }

            online = true;
            playing = string.Equals(st.Status, "playing", StringComparison.OrdinalIgnoreCase);
            status = st;
            spectrum.SetVolume((int)Math.Round(st.Volume));
            if (pendingVolume < 0)
                volume = (float)Math.Max(0, Math.Min(100, st.Volume));

            int now = Environment.TickCount;
            double predicted = progressBase + unchecked(now - progressTick) / 1000.0;
            double diff = st.Progress - predicted;
            // 数据源交错时进度可能轻微回退，忽略它避免卡拉 OK 在换行处倒退闪一下
            if (!playing || diff > 0 || diff <= -1.5)
            {
                progressBase = st.Progress;
                progressTick = now;
            }

            if (st.PicUrl != artUrl && st.PicUrl != artPending) RequestArt(st.PicUrl);

            string lyricNewKey = st.Name + "\u0001" + st.Singer;
            if (lyricNewKey != lyricKey && lyricNewKey != lyricPending &&
                unchecked(Environment.TickCount - lyricRetryAt) >= 0)
                RequestLyrics(lyricNewKey);

            RequestRender();
        }

        /// <summary>应用用户配置：宽度、缩放与各元素开关。</summary>
        public void ApplySettings(AppSettings s)
        {
            settings = s != null ? s : new AppSettings();

            float z = settings.Zoom();
            int delta = settings.FontDelta();
            bool needFonts = Math.Abs(z - uiScale) > 0.001f || delta != fontDelta;
            uiScale = z;
            fontDelta = delta;
            if (needFonts) RebuildFonts();

            int baseW = settings.BarWidth > 0 ? settings.BarWidth : DefaultW;
            int w = (int)Math.Round(baseW * uiScale);
            if (w < MinW) w = MinW;

            if (widgetW != w || ClientSize.Width != w)
            {
                widgetW = w;
                ClientSize = new Size(w, ClientSize.Height);
            }
            if (settings.BarDraggable) RestorePosition();
            else SyncToTaskbar();
            Render();
        }

        /// <summary>允许拖动时恢复到上次拖动的位置。</summary>
        private void RestorePosition()
        {
            if (settings.BarX < 0 || settings.BarY < 0) return;

            int x = settings.BarX;
            int y = settings.BarY;
            Rectangle vs = SystemInformation.VirtualScreen;
            if (x > vs.Right - S(60)) x = vs.Right - S(60);
            if (x + widgetW < vs.Left + S(60)) x = vs.Left + S(60) - widgetW;
            if (y < vs.Top) y = vs.Top;
            if (y > vs.Bottom - S(20)) y = vs.Bottom - S(20);
            SetBounds(x, y, widgetW, ClientSize.Height);
        }

        private static Font MakeFont(float basePt, float scale, int delta, FontStyle style)
        {
            float size = basePt * scale + delta;
            if (size < 5f) size = 5f;
            return new Font("Microsoft YaHei UI", size, style, GraphicsUnit.Point);
        }

        private void RebuildFonts()
        {
            if (titleFont != null) titleFont.Dispose();
            if (artistFont != null) artistFont.Dispose();
            titleFont = MakeFont(9.5f, uiScale, fontDelta, FontStyle.Bold);
            artistFont = MakeFont(8.5f, uiScale, fontDelta, FontStyle.Regular);
        }

        private int S(int value)
        {
            return (int)Math.Round(value * uiScale);
        }

        private float F(float value)
        {
            return value * uiScale;
        }

        /// <summary>对齐到任务栏（可左/中/右）并保持在最上层（比居中位置抬高 2px）。</summary>
        public void SyncToTaskbar()
        {
            // 允许拖动时不再自动吸附回任务栏
            if (settings != null && settings.BarDraggable) return;

            IntPtr taskbar = FindWindow("Shell_TrayWnd", null);
            if (taskbar == IntPtr.Zero) return;

            RECT rect;
            if (!GetWindowRect(taskbar, out rect)) return;

            int barHeight = rect.Bottom - rect.Top;
            if (barHeight <= 0) return;

            int height = Math.Max(38, barHeight - 8);
            int x;
            if (string.Equals(settings.BarPosition, "center", StringComparison.OrdinalIgnoreCase))
                x = rect.Left + (rect.Right - rect.Left - widgetW) / 2;
            else if (string.Equals(settings.BarPosition, "right", StringComparison.OrdinalIgnoreCase))
                x = rect.Right - widgetW - S(10);
            else
                x = rect.Left + S(10);

            // 锚定位置基础上叠加用户设置的水平平移（负数左移、正数右移），并保证不会完全移出屏幕
            x += settings.BarOffsetX;
            Rectangle screen = Screen.FromRectangle(new Rectangle(rect.Left, rect.Top, 1, 1)).Bounds;
            if (x < screen.Left - widgetW + 60) x = screen.Left - widgetW + 60;
            if (x > screen.Right - 60) x = screen.Right - 60;

            int y = rect.Top + (barHeight - height) / 2 - 2;

            if (Bounds.X != x || Bounds.Y != y || Width != widgetW || Height != height)
            {
                SetBounds(x, y, widgetW, height);
                Render();
            }
        }

        public void RaiseAboveTaskbar()
        {
            if (!IsHandleCreated || fullscreen) return;
            SetWindowPos(Handle, HWND_TOPMOST, 0, 0, 0, 0,
                SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }

        /// <summary>立即刷新主题（设置页实时预览用）。</summary>
        public void RefreshThemeNow()
        {
            lightTheme = !AppTheme.IsLight();
            accentRaw = Color.Empty;
            RefreshTheme();
            Render();
        }

        private void RefreshTheme()
        {
            bool light = AppTheme.IsLight();
            Color accent = AppTheme.AccentColor();
            if (light == lightTheme && accent.ToArgb() == accentRaw.ToArgb()) return;
            lightTheme = light;
            accentRaw = accent;
            palette = ThemePalette.Create(light, accent);
            Render();
        }

        private void UpdateFullscreen()
        {
            bool fs = FullscreenDetector.IsForegroundFullscreen();
            if (fs == fullscreen) return;
            fullscreen = fs;
            if (!IsHandleCreated) return;
            // 全屏时取消置顶（让出画面），退出全屏后恢复
            SetWindowPos(Handle, fs ? HWND_NOTOPMOST : HWND_TOPMOST, 0, 0, 0, 0,
                SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }

        private void OnTick()
        {
            ticks++;
            if (!Visible) return;

            if (ticks % 15 == 0) UpdateFullscreen();   // 约 0.5s
            if (ticks % 60 == 0) RefreshTheme();       // 约 2s
            if (ticks % 45 == 0)                       // 约 1.5s
            {
                SyncToTaskbar();
                RaiseAboveTaskbar();
            }

            // 数据或交互产生变化时补一帧；播放中严格限制在 30fps
            if (renderDirty)
            {
                Render();
                return;
            }
            if (online && playing &&
                unchecked(Environment.TickCount - lastRenderTick) >= 33)
            {
                Render();
            }
        }

        private double CurrentProgress()
        {
            if (!online) return 0;
            if (!playing) return progressBase;
            double p = progressBase + unchecked(Environment.TickCount - progressTick) / 1000.0;
            if (status.Duration > 0 && p > status.Duration) p = status.Duration;
            if (p < 0) p = 0;
            return p;
        }

        /// <summary>歌词时间：叠加用户设置的偏移（正数延后、负数提前），始终生效。</summary>
        private double LyricTime()
        {
            double offset = settings != null ? settings.LyricOffset : 0;
            double p = CurrentProgress() - offset;
            return p < 0 ? 0 : p;
        }

        // ---------------- 绘制 ----------------

        /// <summary>请求重绘：由 33ms 定时器合并到下一帧，避免每个状态事件都同步全量合成。</summary>
        private void RequestRender()
        {
            renderDirty = true;
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (!Visible) return;
            RefreshTheme(); // 隐藏期间主题可能变化，显示时先对齐
            Render();
        }

        private void Render()
        {
            if (!IsHandleCreated) return;

            renderDirty = false;
            lastRenderTick = Environment.TickCount;

            int w = ClientSize.Width;
            int h = ClientSize.Height;
            if (w <= 0 || h <= 0) return;

            ComputeLayout(w, h);

            if (surface == null || surface.Width != w || surface.Height != h)
            {
                if (surface != null) surface.Dispose();
                surface = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            }

            using (Graphics g = Graphics.FromImage(surface))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                DrawContent(g, w, h);
            }

            IntPtr screenDc = GetDC(IntPtr.Zero);
            IntPtr memDc = CreateCompatibleDC(screenDc);
            IntPtr hBitmap = IntPtr.Zero;
            IntPtr oldBitmap = IntPtr.Zero;
            try
            {
                hBitmap = surface.GetHbitmap(Color.FromArgb(0));
                oldBitmap = SelectObject(memDc, hBitmap);

                SIZE size;
                size.cx = w;
                size.cy = h;
                POINT src;
                src.x = 0;
                src.y = 0;
                POINT dst;
                dst.x = Left;
                dst.y = Top;

                BLENDFUNCTION blend;
                blend.BlendOp = 0;
                blend.BlendFlags = 0;
                blend.SourceConstantAlpha = 255;
                blend.AlphaFormat = 1;

                UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, 2);
            }
            finally
            {
                if (oldBitmap != IntPtr.Zero) SelectObject(memDc, oldBitmap);
                if (hBitmap != IntPtr.Zero) DeleteObject(hBitmap);
                DeleteDC(memDc);
                ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        private void ComputeLayout(int w, int h)
        {
            int artSize = Math.Max(S(22), Math.Min(S(36), h - S(14)));
            int artX = S(8);
            artRect = new Rectangle(artX, (h - artSize) / 2 - 1, artSize, artSize);

            int btn = Math.Max(S(18), Math.Min(S(24), h - S(12)));
            int gap = Math.Max(S(4), S(6));
            int clusterW = btn * 3 + gap * 2;
            int clusterX = w - S(8) - clusterW;
            int btnY = (h - btn) / 2 - 1;
            prevRect = new Rectangle(clusterX, btnY, btn, btn);
            playRect = new Rectangle(clusterX + btn + gap, btnY, btn, btn);
            nextRect = new Rectangle(clusterX + (btn + gap) * 2, btnY, btn, btn);

            int barW = Math.Max(2, S(3));
            int barGap = Math.Max(2, S(3));
            int barsW = AudioSpectrum.BandCount * barW + (AudioSpectrum.BandCount - 1) * barGap;
            int barsX = clusterX - S(12) - barsW;
            barsRect = new Rectangle(barsX, 0, barsW, h);

            int textX = artRect.Right + S(9);
            int textW = Math.Max(S(40), barsX - S(6) - textX);
            titleRect = new Rectangle(textX, S(4), textW, h / 2 - S(4));
            artistRect = new Rectangle(textX, h / 2 - 1, textW, h / 2 - S(5));
        }

        private void DrawContent(Graphics g, int w, int h)
        {
            // alpha=1 的透明底让整块区域都能接收点击，视觉上与完全透明一致
            using (SolidBrush hitArea = new SolidBrush(Color.FromArgb(1, 0, 0, 0)))
            {
                g.FillRectangle(hitArea, 0, 0, w, h);
            }

            if (settings.BarBackground) DrawBackground(g, w, h);

            if (hover)
            {
                using (GraphicsPath path = Rounded(new Rectangle(0, 0, w, h), F(9f)))
                using (SolidBrush brush = new SolidBrush(palette.SurfaceHover))
                {
                    g.FillPath(brush, path);
                }
            }

            if (settings.BarArt) DrawArt(g);
            DrawTexts(g);
            if (settings.BarVisualizer) DrawVisualizer(g, h);
            if (settings.BarControls) DrawTransport(g, h);
            if (settings.BarProgress) DrawProgressLine(g, w, h);
        }

        private void DrawBackground(Graphics g, int w, int h)
        {
            using (GraphicsPath path = Rounded(new Rectangle(1, 1, w - 2, h - 2), F(9f)))
            {
                using (SolidBrush brush = new SolidBrush(Color.FromArgb(205, palette.Surface)))
                {
                    g.FillPath(brush, path);
                }
                using (Pen pen = new Pen(palette.Border))
                {
                    g.DrawPath(pen, path);
                }
            }
        }

        private void DrawArt(Graphics g)
        {
            using (GraphicsPath clip = Rounded(new RectangleF(artRect.X, artRect.Y, artRect.Width, artRect.Height), F(6f)))
            {
                g.SetClip(clip, CombineMode.Replace);
                Image img = art;
                if (img != null)
                {
                    // 缩略图按显示尺寸缓存，绘制时 1:1 贴图，避免每帧把原始大图做双三次缩放
                    if (artThumb == null || artThumbSize != artRect.Width)
                    {
                        if (artThumb != null) artThumb.Dispose();
                        artThumb = BuildThumb(img, artRect.Width, artRect.Height);
                        artThumbSize = artRect.Width;
                    }

                    if (artThumb != null)
                    {
                        g.DrawImage(artThumb, artRect);
                    }
                    else
                    {
                        float scale = Math.Max(artRect.Width / (float)img.Width, artRect.Height / (float)img.Height);
                        float dw = img.Width * scale;
                        float dh = img.Height * scale;
                        g.DrawImage(img, artRect.X + (artRect.Width - dw) / 2f, artRect.Y + (artRect.Height - dh) / 2f, dw, dh);
                    }
                }
                else
                {
                    using (LinearGradientBrush b = new LinearGradientBrush(artRect,
                        palette.ArtTop, palette.ArtBottom, LinearGradientMode.ForwardDiagonal))
                    {
                        g.FillRectangle(b, artRect);
                    }
                    using (Font noteFont = new Font("Segoe UI Symbol", F(13f), FontStyle.Regular, GraphicsUnit.Point))
                    using (SolidBrush noteBrush = new SolidBrush(palette.ArtNote))
                    {
                        StringFormat sf = new StringFormat();
                        sf.Alignment = StringAlignment.Center;
                        sf.LineAlignment = StringAlignment.Center;
                        g.DrawString("\u266A", noteFont, noteBrush, artRect, sf);
                        sf.Dispose();
                    }
                }
                g.ResetClip();
                using (Pen pen = new Pen(palette.ArtBorder))
                {
                    g.DrawPath(pen, clip);
                }
            }
        }

        /// <summary>按显示尺寸生成居中裁切的封面缩略图（只做一次，绘制时 1:1 贴图）。</summary>
        private static Bitmap BuildThumb(Image src, int w, int h)
        {
            if (src == null || w <= 0 || h <= 0) return null;

            try
            {
                Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.CompositingQuality = CompositingQuality.HighQuality;

                    float scale = Math.Max(w / (float)src.Width, h / (float)src.Height);
                    float sw = w / scale;
                    float sh = h / scale;
                    float sx = (src.Width - sw) / 2f;
                    float sy = (src.Height - sh) / 2f;
                    g.DrawImage(src, new Rectangle(0, 0, w, h), sx, sy, sw, sh, GraphicsUnit.Pixel);
                }
                return bmp;
            }
            catch
            {
                return null;
            }
        }

        private void DrawTexts(Graphics g)
        {
            bool showTitle = settings.BarTitle;
            bool showLyric = settings.BarLyric;

            string line1 = "";
            string line2 = "";
            Color color1 = palette.TextMain;
            bool timed = false;
            int idx = -1;
            List<LyricLine> lines = null;

            if (online && showLyric && lyricDoc != null && lyricDoc.Lines.Count > 0)
            {
                lines = lyricDoc.Lines;
                idx = lyricDoc.IndexAt(LyricTime());
                if (idx < 0) idx = 0;
                if (idx >= lines.Count) idx = lines.Count - 1;
                timed = true;

                if (idx != lastLyricIndex)
                {
                    lastLyricIndex = idx;
                    lyricLineStart = Environment.TickCount;
                }
            }

            bool hasText = online && showLyric && !string.IsNullOrEmpty(status.LyricLine);

            if (!online)
            {
                line1 = "洛雪音乐未运行";
                line2 = "点击此处或托盘打开控制条";
                color1 = palette.TextSub;
            }
            else if (string.IsNullOrEmpty(status.Name))
            {
                line1 = "未在播放";
                color1 = palette.TextSub;
            }
            else if (timed || hasText)
            {
                line1 = timed ? lines[idx].Text : status.LyricLine;
                if (showTitle)
                    line2 = string.IsNullOrEmpty(status.Singer)
                        ? status.Name
                        : status.Name + " - " + status.Singer;
                color1 = palette.Accent;
            }
            else if (showTitle)
            {
                line1 = status.Name;
                line2 = status.Singer;
                color1 = palette.TextMain;
            }

            if (timed)
                DrawLyricText(g, line1, titleFont, titleRect, color1, LyricFraction(lines, idx));
            else
                DrawTextLine(g, line1, titleFont, titleRect, color1);
            DrawTextLine(g, line2, artistFont, artistRect, palette.TextSub);
        }

        /// <summary>当前行卡拉 OK 进度（0-1）。</summary>
        private float LyricFraction(List<LyricLine> lines, int idx)
        {
            if (!settings.LyricKaraoke) return 1f;
            if (lines == null || idx < 0 || idx >= lines.Count) return 1f;

            double t0 = lines[idx].Time;
            double t1 = idx + 1 < lines.Count ? lines[idx + 1].Time : status.Duration;
            if (t1 <= t0 + 0.05) t1 = t0 + 4;

            double f = (LyricTime() - t0) / (t1 - t0);
            if (f < 0) f = 0;
            if (f > 1) f = 1;
            return (float)f;
        }

        /// <summary>绘制歌词行：支持卡拉 OK 逐字填充与横向滚动。</summary>
        private void DrawLyricText(Graphics g, string text, Font font, Rectangle rect, Color color, float fraction)
        {
            if (string.IsNullOrEmpty(text)) return;

            int offsetX = 0;
            if (settings.LyricScroll && playing)
            {
                Size size = TextRenderer.MeasureText(text, font);
                int extra = size.Width - rect.Width + S(8);
                if (extra > 0)
                {
                    if (settings.LyricKaraoke && fraction >= 0f)
                    {
                        // 跟随卡拉 OK 进度滚动，让演唱位置保持在中间
                        float off = rect.Width / 2f - size.Width * fraction;
                        float min = rect.Width - size.Width;
                        if (off < min) off = min;
                        if (off > 0f) off = 0f;
                        offsetX = (int)Math.Round(off);
                    }
                    else
                    {
                        int hold = 1200;
                        int sweep = 5000;
                        int t = unchecked(Environment.TickCount - lyricLineStart);
                        if (t < 0) t = 0;
                        int pos = t % (hold * 2 + sweep);
                        float ratio;
                        if (pos < hold) ratio = 0f;
                        else if (pos < hold + sweep) ratio = (pos - hold) / (float)sweep;
                        else ratio = 1f;
                        offsetX = -(int)Math.Round(extra * ratio);
                    }
                }
            }

            Region oldClip = g.Clip;
            g.SetClip(rect, CombineMode.Intersect);

            TextRenderingHint oldHint = g.TextRenderingHint;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;

            int extraWidth = offsetX != 0 ? Math.Abs(offsetX) + S(12) : 0;
            Rectangle textRect = new Rectangle(rect.X + offsetX, rect.Y,
                rect.Width + extraWidth, rect.Height);

            using (StringFormat sf = new StringFormat(StringFormatFlags.NoWrap))
            {
                sf.LineAlignment = StringAlignment.Center;
                sf.Trimming = (offsetX != 0 || settings.LyricScroll)
                    ? StringTrimming.None
                    : StringTrimming.EllipsisCharacter;

                bool karaoke = settings.LyricKaraoke && fraction < 1f;
                Color baseColor = karaoke ? Color.FromArgb(110, color) : color;

                using (SolidBrush brush = new SolidBrush(baseColor))
                {
                    g.DrawString(text, font, brush, textRect, sf);
                }

                if (karaoke && fraction > 0f)
                {
                    // 以文字实际宽度计算填充比例，避免短歌词高亮超前
                    float textWidth = g.MeasureString(text, font, new SizeF(4096f, rect.Height), sf).Width;
                    int w = (int)Math.Round(textWidth * fraction);
                    if (w > 0)
                    {
                        g.SetClip(new Rectangle(rect.X + offsetX, rect.Y - 2, w, rect.Height + 4),
                            CombineMode.Intersect);
                        using (SolidBrush fill = new SolidBrush(color))
                        {
                            g.DrawString(text, font, fill, textRect, sf);
                        }
                    }
                }
            }

            g.TextRenderingHint = oldHint;
            g.Clip = oldClip;
            oldClip.Dispose();
        }

        private void DrawTextLine(Graphics g, string text, Font font, Rectangle rect, Color color)
        {
            if (string.IsNullOrEmpty(text)) return;

            using (StringFormat sf = new StringFormat(StringFormatFlags.NoWrap))
            {
                sf.Trimming = StringTrimming.EllipsisCharacter;
                sf.LineAlignment = StringAlignment.Center;

                using (SolidBrush shadow = new SolidBrush(palette.TextShadow))
                {
                    g.DrawString(text, font, shadow, new Rectangle(rect.X, rect.Y + Math.Max(1, S(1)), rect.Width, rect.Height), sf);
                }
                using (SolidBrush brush = new SolidBrush(color))
                {
                    g.DrawString(text, font, brush, rect, sf);
                }
            }
        }

        private void DrawVisualizer(Graphics g, int h)
        {
            bool live = online && playing;
            bool realtime = settings.BarVisualizerRealtime;
            int bars = AudioSpectrum.BandCount;

            if (realtime && spectrum.Available)
            {
                spectrum.CopyLevels(barLevels);
            }

            int barW = Math.Max(2, S(3));
            int barGap = Math.Max(2, S(3));
            int bottom = h - S(8);
            int dash = 1;
            // 可视化条占满可用高度：顶部留 4px、底部留 8px
            int maxH = h - S(4) - S(8);
            if (maxH < dash) maxH = dash;
            int t = Environment.TickCount;

            for (int i = 0; i < bars; i++)
            {
                float v;
                if (!realtime)
                {
                    if (!live)
                    {
                        // 未播放时全部归零
                        v = 0f;
                    }
                    else
                    {
                        // 关闭“实时”后显示有规律的波浪动画，不再受音频采样影响
                        float phase = t / 260f;
                        v = 0.42f + 0.34f * (float)Math.Sin(phase + i * 0.55f)
                                  + 0.14f * (float)Math.Sin(phase * 0.6f + i * 1.2f);
                        if (v < 0.08f) v = 0.08f;
                        if (v > 1f) v = 1f;
                    }
                }
                else if (!live)
                {
                    // 暂停时与“播放但无音量”一致，只保留 1px 横杠
                    v = 0f;
                }
                else if (spectrum.Available)
                {
                    v = barLevels[i];
                }
                else
                {
                    // 采集不可用时的占位动画
                    v = (float)(0.42 + 0.30 * Math.Sin(t / 210.0 + i * 1.1) +
                                0.22 * Math.Sin(t / 105.0 + i * 2.3));
                    if (v < 0.12f) v = 0.12f;
                    if (v > 1f) v = 1f;
                }

                // 负值 / NaN（静音或采集异常）按 0 处理，但仍保留一条短横杠，避免某根条凭空消失
                if (float.IsNaN(v) || float.IsInfinity(v) || v < 0f) v = 0f;
                if (v > 1f) v = 1f;

                int barH = dash + (int)Math.Round(maxH * v);
                if (barH > maxH + dash) barH = maxH + dash;

                Rectangle r = new Rectangle(barsRect.X + i * (barW + barGap), bottom - barH, barW, barH);
                int alpha = online ? 150 + i * 6 : 40;
                if (alpha > 235) alpha = 235;
                using (SolidBrush brush = new SolidBrush(Color.FromArgb(alpha, palette.Accent)))
                {
                    g.FillRectangle(brush, r);
                }
            }
        }

        private void DrawTransport(Graphics g, int h)
        {
            if (hoverButton == 0 || hoverButton == 2)
            {
                Rectangle r = hoverButton == 0 ? prevRect : nextRect;
                using (SolidBrush brush = new SolidBrush(palette.ButtonHover))
                {
                    g.FillEllipse(brush, r);
                }
            }

            Color iconColor = online ? palette.Icon : palette.IconDisabled;
            using (SolidBrush brush = new SolidBrush(iconColor))
            {
                float cx = prevRect.Left + prevRect.Width / 2f;
                float cy = prevRect.Top + prevRect.Height / 2f;
                g.FillRectangle(brush, cx - F(6f), cy - F(5f), F(2.2f), F(10f));
                using (GraphicsPath path = new GraphicsPath())
                {
                    path.AddPolygon(new PointF[]
                    {
                        new PointF(cx + F(5.5f), cy - F(5.5f)),
                        new PointF(cx + F(5.5f), cy + F(5.5f)),
                        new PointF(cx - F(3.5f), cy)
                    });
                    g.FillPath(brush, path);
                }

                cx = nextRect.Left + nextRect.Width / 2f;
                cy = nextRect.Top + nextRect.Height / 2f;
                g.FillRectangle(brush, cx + F(3.8f), cy - F(5f), F(2.2f), F(10f));
                using (GraphicsPath path = new GraphicsPath())
                {
                    path.AddPolygon(new PointF[]
                    {
                        new PointF(cx - F(5.5f), cy - F(5.5f)),
                        new PointF(cx - F(5.5f), cy + F(5.5f)),
                        new PointF(cx + F(3.5f), cy)
                    });
                    g.FillPath(brush, path);
                }
            }

            Color circleColor;
            if (!online) circleColor = palette.TrackBg;
            else if (hoverButton == 1) circleColor = palette.AccentHover;
            else circleColor = palette.Accent;

            using (SolidBrush brush = new SolidBrush(circleColor))
            {
                g.FillEllipse(brush, playRect);
            }

            Color playIcon = online ? palette.PlayIcon : palette.IconDisabled;
            using (SolidBrush brush = new SolidBrush(playIcon))
            {
                float cx = playRect.Left + playRect.Width / 2f;
                float cy = playRect.Top + playRect.Height / 2f;
                if (playing)
                {
                    g.FillRectangle(brush, cx - F(4f), cy - F(5f), F(2.8f), F(10f));
                    g.FillRectangle(brush, cx + F(1.2f), cy - F(5f), F(2.8f), F(10f));
                }
                else
                {
                    using (GraphicsPath path = new GraphicsPath())
                    {
                        path.AddPolygon(new PointF[]
                        {
                            new PointF(cx - F(2.6f), cy - F(5.4f)),
                            new PointF(cx - F(2.6f), cy + F(5.4f)),
                            new PointF(cx + F(5.8f), cy)
                        });
                        g.FillPath(brush, path);
                    }
                }
            }
        }

        private void DrawProgressLine(Graphics g, int w, int h)
        {
            double duration = status.Duration;
            double current = CurrentProgress();
            float pct = duration > 0 ? (float)Math.Max(0, Math.Min(1, current / duration)) : 0f;

            int margin = S(10);
            int lineH = Math.Max(1, S(2));
            Rectangle track = new Rectangle(margin, h - S(3), Math.Max(4, w - margin * 2), lineH);
            using (SolidBrush brush = new SolidBrush(palette.TrackBg))
            {
                g.FillRectangle(brush, track);
            }
            if (pct > 0f)
            {
                using (SolidBrush brush = new SolidBrush(Color.FromArgb(170, palette.Accent)))
                {
                    g.FillRectangle(brush, track.X, track.Y, (int)(track.Width * pct), track.Height);
                }
            }
        }

        // ---------------- 交互 ----------------

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            hover = true;
            Cursor = Cursors.Hand;
            Render();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hover = false;
            hoverButton = -1;
            Cursor = Cursors.Default;
            Render();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);

            if (dragging)
            {
                Point cur = Cursor.Position;
                int dx = cur.X - dragMouseStart.X;
                int dy = cur.Y - dragMouseStart.Y;
                if (!dragMoved && Math.Abs(dx) + Math.Abs(dy) > 4) dragMoved = true;
                if (dragMoved)
                {
                    Location = new Point(dragWindowStart.X + dx, dragWindowStart.Y + dy);
                    EventHandler moved = Moved;
                    if (moved != null) moved(this, EventArgs.Empty);
                }
                return;
            }

            int button = -1;
            if (online && settings.BarControls)
            {
                if (prevRect.Contains(e.Location)) button = 0;
                else if (playRect.Contains(e.Location)) button = 1;
                else if (nextRect.Contains(e.Location)) button = 2;
            }
            if (button != hoverButton)
            {
                hoverButton = button;
                Render();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;

            if (online && settings.BarControls && prevRect.Contains(e.Location))
            {
                api.SendAsync("skip-prev");
                return;
            }
            if (online && settings.BarControls && playRect.Contains(e.Location))
            {
                TogglePlay();
                return;
            }
            if (online && settings.BarControls && nextRect.Contains(e.Location))
            {
                api.SendAsync("skip-next");
                return;
            }

            // 允许拖动时，空白处按下即开始拖动整条
            if (settings != null && settings.BarDraggable)
            {
                dragging = true;
                dragMoved = false;
                dragMouseStart = Cursor.Position;
                dragWindowStart = Location;
                return;
            }

            // 单击/双击区分：第一次点击延迟执行，双击则切换播放/暂停
            if (clickPending)
            {
                clickTimer.Stop();
                clickPending = false;
                if (online) TogglePlay();
                return;
            }

            clickPending = true;
            clickTimer.Start();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (!dragging) return;

            dragging = false;
            if (!dragMoved)
            {
                // 没有移动，按单击处理：显示/隐藏悬浮窗
                EventHandler toggle = ToggleRequested;
                if (toggle != null) toggle(this, EventArgs.Empty);
                return;
            }

            if (settings != null)
            {
                settings.BarX = Location.X;
                settings.BarY = Location.Y;
            }
            EventHandler finished = DragFinished;
            if (finished != null) finished(this, EventArgs.Empty);
        }

        private void TogglePlay()
        {
            bool willPlay = !playing;
            api.SendAsync(willPlay ? "play" : "pause");
            playing = willPlay;
            status.Status = willPlay ? "playing" : "paused";
            progressTick = Environment.TickCount;
            Render();
        }

        private void RequestArt(string url)
        {
            if (url == artPending) return;
            artPending = url;

            if (string.IsNullOrEmpty(url))
            {
                SetArt(null, "");
                return;
            }

            ThreadPool.QueueUserWorkItem(delegate
            {
                Image img = null;
                try { img = api.DownloadImage(url); }
                catch { }

                try
                {
                    BeginInvoke((Action)delegate
                    {
                        if (artPending != url)
                        {
                            if (img != null) img.Dispose();
                            return;
                        }
                        SetArt(img, url);
                    });
                }
                catch
                {
                    if (img != null) img.Dispose();
                }
            });
        }

        private void SetArt(Image img, string url)
        {
            Image old = art;
            art = img;
            artUrl = url;
            if (artThumb != null)
            {
                artThumb.Dispose();
                artThumb = null;
            }
            artThumbSize = 0;
            if (old != null) old.Dispose();
            Render();
        }

        private void ClearLyrics()
        {
            lyricKey = "";
            lyricPending = "";
            lyricLastKey = "";
            lyricAttempt = 0;
            lyricRetryAt = 0;
            lyricDoc = null;
            lastLyricIndex = -2;
        }

        private void RequestLyrics(string key)
        {
            if (string.IsNullOrEmpty(key) || key == "\u0001")
            {
                ClearLyrics();
                RequestRender();
                return;
            }

            if (key != lyricLastKey)
            {
                lyricLastKey = key;
                lyricAttempt = 0;
                lyricDoc = null;
                lastLyricIndex = -2;
                RequestRender();
            }

            lyricAttempt++;
            lyricPending = key;

            ThreadPool.QueueUserWorkItem(delegate
            {
                LyricDoc doc = null;
                bool ok = false;
                try
                {
                    LrcPack pack = api.FetchLyricAll();
                    doc = LrcParser.Parse(pack.Lyric, pack.Tlyric);
                    ok = true;
                }
                catch { }

                try
                {
                    BeginInvoke((Action)delegate
                    {
                        if (lyricPending != key) return;
                        lyricPending = "";

                        if (ok && doc != null && doc.Lines.Count > 0)
                        {
                            lyricKey = key;
                            lyricDoc = doc;
                            lyricAttempt = 0;
                            lyricRetryAt = 0;
                        }
                        else
                        {
                            lyricKey = "";
                            lyricDoc = null;
                            if (lyricAttempt >= 8)
                            {
                                lyricKey = key;
                                lyricRetryAt = 0;
                            }
                            else
                            {
                                lyricRetryAt = unchecked(Environment.TickCount + 2000);
                            }
                        }

                        lastLyricIndex = -2;
                        Render();
                    });
                }
                catch { }
            });
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                timer.Stop();
                timer.Dispose();
                volumeTimer.Stop();
                volumeTimer.Dispose();
                clickTimer.Stop();
                clickTimer.Dispose();
                spectrum.Dispose();
                titleFont.Dispose();
                artistFont.Dispose();
                if (surface != null)
                {
                    surface.Dispose();
                    surface = null;
                }
                if (art != null)
                {
                    art.Dispose();
                    art = null;
                }
                if (artThumb != null)
                {
                    artThumb.Dispose();
                    artThumb = null;
                }
            }
            base.Dispose(disposing);
        }

        private static GraphicsPath Rounded(Rectangle r, float radius)
        {
            return Rounded(new RectangleF(r.X, r.Y, r.Width, r.Height), radius);
        }

        private static GraphicsPath Rounded(RectangleF r, float radius)
        {
            float d = radius * 2f;
            GraphicsPath path = new GraphicsPath();
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int x;
            public int y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SIZE
        {
            public int cx;
            public int cy;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct BLENDFUNCTION
        {
            public byte BlendOp;
            public byte BlendFlags;
            public byte SourceConstantAlpha;
            public byte AlphaFormat;
        }

        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);
        private const int SWP_NOSIZE = 0x0001;
        private const int SWP_NOMOVE = 0x0002;
        private const int SWP_NOACTIVATE = 0x0010;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindow(string className, string windowName);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter,
            int x, int y, int cx, int cy, int flags);

        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr obj);

        [DllImport("user32.dll")]
        private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst,
            ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pptSrc,
            int crKey, ref BLENDFUNCTION pblend, int dwFlags);
    }
}
