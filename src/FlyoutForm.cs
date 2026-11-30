using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace LxFluentBar
{
    /// <summary>
    /// 屏幕左下角的洛雪音乐悬浮控制条（FluentFlyout 风格）。
    /// </summary>
    public class FlyoutForm : Form
    {
        private const int DefaultW = 430;
        private const int DefaultH = 204;
        private const int MinW = 360;
        private const int MinH = 180;

        private AppSettings settings = new AppSettings();

        private ThemePalette palette = ThemePalette.Dark;
        private Color accentRaw = Color.Empty;
        private bool lightTheme;
        private bool fullscreen;
        private int tickCount;
        private int topMostRetries;

        private const TextFormatFlags TextFlags =
            TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis |
            TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix;

        private readonly LxApi api;
        private PlayerStatus status = new PlayerStatus();
        private bool online;
        private bool playing;

        private Image art;
        private Image artThumb;   // 按当前显示尺寸缓存的缩略图，避免每帧缩放大图
        private int artThumbSize;
        private string artUrl = "";
        private string artPending = "";

        private LyricDoc lyricDoc;
        private string lyricKey = "";
        private string lyricPending = "";
        private string lyricLastKey = "";
        private int lyricAttempt;
        private int lyricRetryAt;
        private int lastLyricIndex = -2;
        private int lyricLineStart;
        private int lyricSlideStart;
        private int lyricSlideOldIndex = -1;
        private string lastSongName = "";

        private double progressBase;
        private int progressTick;
        private int suppressProgressUntil;
        private bool seeking;
        private double seekValue;

        private float volume;
        private bool volumeDragging;
        private float volumePreview;

        private int hover = -1;
        private int pressed = -1;

        private readonly System.Windows.Forms.Timer uiTimer;
        private Font lyricFont;
        private Font headerFont;
        private Font titleFont;
        private Font titleSmallFont;
        private Font tipFont;
        private Font timeFont;
        private float uiScale = 1f;
        private int fontDelta;

        private Rectangle artRect;
        private Rectangle titleRect;
        private Rectangle lyricPrevRect;
        private Rectangle lyricRect;
        private Rectangle lyricNextRect;
        private Rectangle transRect;
        private Rectangle lyricPanelRect;
        private Rectangle titleOnlyRect;
        private Rectangle tipRect;
        private Rectangle noLyricSingerRect;
        private Rectangle noLyricNameRect;
        private Rectangle noLyricNameOnlyRect;
        private Rectangle trackRect;
        private Rectangle trackHitRect;
        private Rectangle timeRect;
        private Rectangle prevRect;
        private Rectangle playRect;
        private Rectangle nextRect;
        private Rectangle heartRect;
        private Rectangle minimizeRect;
        private Rectangle searchRect;
        private SearchForm search;
        private Rectangle volumeIconRect;
        private Rectangle volTrackRect;
        private Rectangle volHitRect;

        public event EventHandler ExitRequested;

        public bool IsFullscreen
        {
            get { return fullscreen; }
        }

        public FlyoutForm(LxApi api)
        {
            this.api = api;

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            lightTheme = AppTheme.IsLight();
            accentRaw = AppTheme.AccentColor();
            palette = ThemePalette.Create(lightTheme, accentRaw);
            BackColor = palette.Surface;
            ClientSize = new Size(DefaultW, DefaultH);
            DoubleBuffered = true;
            Text = "洛雪音乐控制条";
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);

            lyricFont = null;
            headerFont = null;
            titleFont = null;
            titleSmallFont = null;
            tipFont = null;
            timeFont = null;
            RebuildFonts();

            ContextMenuStrip = BuildMenu();

            uiTimer = new System.Windows.Forms.Timer();
            uiTimer.Interval = 50;
            uiTimer.Tick += delegate { OnUiTick(); };
            uiTimer.Start();

            RecalcLayout();
            PositionWindow();
        }

        /// <summary>应用用户配置：尺寸、显示位置与各元素开关。</summary>
        public void ApplySettings(AppSettings s)
        {
            settings = s != null ? s : new AppSettings();

            float z = settings.Zoom();
            int delta = settings.FontDelta();
            bool needFonts = Math.Abs(z - uiScale) > 0.001f || delta != fontDelta;
            uiScale = z;
            fontDelta = delta;
            if (needFonts) RebuildFonts();

            int baseW = settings.FlyoutWidth > 0 ? settings.FlyoutWidth : DefaultW;
            int baseH = settings.FlyoutHeight > 0 ? settings.FlyoutHeight : DefaultH;
            int w = (int)Math.Round(baseW * uiScale);
            int h = (int)Math.Round(baseH * uiScale);
            if (w < MinW) w = MinW;
            if (h < MinH) h = MinH;

            if (ClientSize.Width != w || ClientSize.Height != h)
            {
                ClientSize = new Size(w, h);
                if (Region != null) UseRoundedRegion();
            }

            RecalcLayout();
            PositionWindow();
            Invalidate();
        }

        private static Font MakeFont(float basePt, float scale, int delta, FontStyle style)
        {
            float size = basePt * scale + delta;
            if (size < 5f) size = 5f;
            return new Font("Microsoft YaHei UI", size, style, GraphicsUnit.Point);
        }

        private void RebuildFonts()
        {
            DisposeFont(lyricFont);
            DisposeFont(headerFont);
            DisposeFont(titleFont);
            DisposeFont(titleSmallFont);
            DisposeFont(tipFont);
            DisposeFont(timeFont);

            lyricFont = MakeFont(12.5f, uiScale, fontDelta, FontStyle.Regular);
            headerFont = MakeFont(12f, uiScale, fontDelta, FontStyle.Bold);
            titleFont = MakeFont(12.5f, uiScale, fontDelta, FontStyle.Bold);
            titleSmallFont = MakeFont(10.5f, uiScale, fontDelta, FontStyle.Bold);
            tipFont = MakeFont(9f, uiScale, fontDelta, FontStyle.Regular);
            timeFont = MakeFont(8f, uiScale, fontDelta, FontStyle.Regular);
        }

        private static void DisposeFont(Font font)
        {
            if (font != null) font.Dispose();
        }

        private int S(int value)
        {
            return (int)Math.Round(value * uiScale);
        }

        private float F(float value)
        {
            return value * uiScale;
        }

        /// <summary>按当前尺寸计算各区域：文本随宽度伸展，进度/控制栏贴着底部，音量贴右。</summary>
        private void RecalcLayout()
        {
            int w = ClientSize.Width;
            int h = ClientSize.Height;
            if (w <= 0 || h <= 0) return;

            artRect = new Rectangle(S(14), S(20), S(74), S(74));

            int textX = S(98);
            int textW = Math.Max(S(120), w - textX - S(14));
            int titleW = Math.Max(S(60), w - textX - S(48));

            titleRect = new Rectangle(textX, S(12), titleW, S(20));
            lyricPrevRect = new Rectangle(textX, S(42), textW, S(15));
            lyricRect = new Rectangle(textX, S(58), textW, S(27));
            lyricNextRect = new Rectangle(textX, S(86), textW, S(15));
            transRect = new Rectangle(textX, S(106), textW, S(14));
            lyricPanelRect = new Rectangle(textX, S(10), textW + S(4), S(112));
            titleOnlyRect = new Rectangle(textX, S(36), textW, S(32));
            tipRect = new Rectangle(textX, S(64), textW, S(16));
            noLyricSingerRect = new Rectangle(textX, S(54), textW, S(18));
            noLyricNameRect = new Rectangle(textX, S(73), textW, S(32));
            noLyricNameOnlyRect = new Rectangle(textX, S(52), textW, S(54));

            int trackY = h - S(74);
            trackRect = new Rectangle(textX, trackY, textW, S(4));
            trackHitRect = new Rectangle(textX - S(6), trackY - S(11), textW + S(12), S(23));
            timeRect = new Rectangle(textX, trackY + S(6), textW, S(14));

            prevRect = new Rectangle(S(134), h - S(43), S(28), S(28));
            playRect = new Rectangle(S(173), h - S(46), S(34), S(34));
            nextRect = new Rectangle(S(218), h - S(43), S(28), S(28));
            heartRect = new Rectangle(S(254), h - S(44), S(26), S(26));

            minimizeRect = new Rectangle(w - S(40), S(12), S(26), S(26));
            searchRect = new Rectangle(w - S(72), S(12), S(26), S(26));

            volumeIconRect = new Rectangle(S(290), h - S(42), S(26), S(26));
            int volW = Math.Max(S(24), w - S(324) - S(22));
            volTrackRect = new Rectangle(S(324), h - S(32), volW, S(4));
            int volHitW = Math.Max(S(30), w - S(318) - S(16));
            volHitRect = new Rectangle(S(318), h - S(46), volHitW, S(32));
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
                cp.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW，避免出现在 Alt+Tab
                cp.ClassStyle |= 0x00020000; // CS_DROPSHADOW
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int preference = 2; // DWMWCP_ROUND
                int hr = DwmSetWindowAttribute(Handle, 33, ref preference, sizeof(int));
                if (hr != 0) UseRoundedRegion();
            }
            catch
            {
                UseRoundedRegion();
            }
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            PositionWindow();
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
                    lyricDoc = null;
                    lyricKey = "";
                    lyricPending = "";
                    RequestArt("");
                    Invalidate();
                }
                return;
            }

            bool wasOnline = online;
            bool wasPlaying = playing;
            string oldName = status.Name;
            string oldSinger = status.Singer;
            string oldLyricLine = status.LyricLine;
            bool oldCollect = status.Collect;
            double oldVolume = status.Volume;
            bool oldMute = status.Mute;
            double oldProgress = status.Progress;
            double oldDuration = status.Duration;

            online = true;
            playing = string.Equals(st.Status, "playing", StringComparison.OrdinalIgnoreCase);
            status = st;

            if (!volumeDragging)
                volume = (float)Math.Max(0, Math.Min(100, st.Volume));

            int now = Environment.TickCount;
            if (unchecked(now - suppressProgressUntil) >= 0)
            {
                double predicted = progressBase + unchecked(now - progressTick) / 1000.0;
                double diff = st.Progress - predicted;
                // SSE 与轮询数据交错时进度偶尔轻微回退，忽略它避免歌词行号抖动；
                // 大幅回退仍视为拖动进度条
                if (!playing || diff > 0 || diff <= -1.5)
                {
                    progressBase = st.Progress;
                    progressTick = now;
                }
            }

            if (st.PicUrl != artUrl && st.PicUrl != artPending) RequestArt(st.PicUrl);

            // 换歌时立即丢弃旧歌词文档，避免新进度套用旧歌词造成行号回跳
            if (st.Name != lastSongName)
            {
                lastSongName = st.Name;
                lyricDoc = null;
                lyricKey = "";
                lyricPending = "";
                lastLyricIndex = -2;
                lyricSlideOldIndex = -1;
            }

            string key = st.Name + "\u0001" + st.Singer;
            if (key != lyricKey && key != lyricPending &&
                unchecked(Environment.TickCount - lyricRetryAt) >= 0)
                RequestLyrics(key);

            // 只有上线 / 播放状态 / 歌曲变化才整窗重绘；
            // 其余（进度、音量、收藏、歌词行）只刷新对应区域，避免高频事件拖垮老机器
            if (!wasOnline ||
                wasPlaying != playing ||
                !string.Equals(oldName, st.Name, StringComparison.Ordinal) ||
                !string.Equals(oldSinger, st.Singer, StringComparison.Ordinal))
            {
                Invalidate();
            }
            else
            {
                if (oldCollect != st.Collect) Invalidate(heartRect);
                if (oldMute != st.Mute || Math.Abs(oldVolume - st.Volume) > 0.01)
                    Invalidate(volHitRect);
                if (Math.Abs(oldDuration - st.Duration) > 0.01 ||
                    Math.Abs(oldProgress - st.Progress) > 0.01)
                    Invalidate(new Rectangle(trackRect.X - 6, trackRect.Y - 11, trackRect.Width + 12, 36));
                if (!string.Equals(oldLyricLine, st.LyricLine, StringComparison.Ordinal))
                    Invalidate(lyricPanelRect);
            }
        }

        /// <summary>悬浮窗是否跟随音乐条位置（拖动模式或用户开启「跟随」开关时）。</summary>
        private bool FollowsBar()
        {
            return settings != null && (settings.BarDraggable || settings.FlyoutFollowBar);
        }

        private void PositionWindow()
        {
            // 跟随音乐条时不再使用固定位置
            if (FollowsBar()) return;

            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int x;
            int y;
            string pos = settings != null ? settings.Position : "bottomLeft";

            switch (pos)
            {
                case "topLeft":
                    x = wa.Left + 10;
                    y = wa.Top + 10;
                    break;
                case "topCenter":
                    x = wa.Left + (wa.Width - Width) / 2;
                    y = wa.Top + 10;
                    break;
                case "topRight":
                    x = wa.Right - Width - 10;
                    y = wa.Top + 10;
                    break;
                case "bottomCenter":
                    x = wa.Left + (wa.Width - Width) / 2;
                    y = wa.Bottom - Height - 10;
                    break;
                case "bottomRight":
                    x = wa.Right - Width - 10;
                    y = wa.Bottom - Height - 10;
                    break;
                default: // bottomLeft
                    x = wa.Left + 10;
                    y = wa.Bottom - Height - 10;
                    break;
            }

            Location = new Point(x, y);
            AlignSearch();
        }

        /// <summary>悬浮窗移动时让搜索面板跟随。</summary>
        private void AlignSearch()
        {
            if (search != null && !search.IsDisposed && search.Visible)
                search.AlignTo(this);
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (!Visible && search != null && !search.IsDisposed && search.Visible)
                search.Hide();
        }

        /// <summary>跟随音乐条：优先放在其上方，空间不足则放下方，并避免超出屏幕。</summary>
        public void FollowBar(Rectangle bar)
        {
            if (!FollowsBar()) return;

            Rectangle wa = Screen.FromRectangle(bar).WorkingArea;
            const int gap = 8;

            int x = bar.Left + (bar.Width - Width) / 2;
            if (x < wa.Left + gap) x = wa.Left + gap;
            if (x + Width > wa.Right - gap) x = wa.Right - Width - gap;
            if (x < wa.Left) x = wa.Left;

            int y;
            if (bar.Top - Height - gap >= wa.Top + gap)
                y = bar.Top - Height - gap;          // 上方有空间
            else if (bar.Bottom + gap + Height <= wa.Bottom - gap)
                y = bar.Bottom + gap;                // 上方放不下，放到下方
            else
                y = wa.Top + gap;                    // 上下都放不下，贴住可用区顶部

            if (y < wa.Top) y = wa.Top;
            Location = new Point(x, y);
            AlignSearch();
        }

        /// <summary>滚轮调音量：仅在音量控制区生效。</summary>
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (!online || e.Delta == 0) return;
            if (!volHitRect.Contains(e.Location)) return;

            float baseValue = volumeDragging ? volumePreview : volume;
            int next = (int)Math.Round(baseValue) + (e.Delta > 0 ? 5 : -5);
            if (next < 0) next = 0;
            if (next > 100) next = 100;

            volume = next;
            volumePreview = next;
            api.SendAsync("volume", "volume", next.ToString(CultureInfo.InvariantCulture));
            Invalidate(volHitRect);
        }

        private void UseRoundedRegion()
        {
            using (GraphicsPath path = Rounded(new Rectangle(0, 0, ClientSize.Width, ClientSize.Height), F(14f)))
            {
                Region = new Region(path);
            }
        }

        private ContextMenuStrip BuildMenu()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add("隐藏控制条", null, delegate { Hide(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("退出", null, delegate
            {
                EventHandler handler = ExitRequested;
                if (handler != null) handler(this, EventArgs.Empty);
            });
            return menu;
        }

        private void OnUiTick()
        {
            tickCount++;
            if (!Visible) return;

            if (tickCount % 10 == 0)
            {
                UpdateFullscreen();
                RetryTopMost();
            }
            if (tickCount % 40 == 0) RefreshTheme();

            if (online && playing && !seeking)
                Invalidate(new Rectangle(trackRect.X - 6, trackRect.Y - 11, trackRect.Width + 12, 36));

            // 当前歌词行变化时重绘歌词区域
            if (online && lyricDoc != null && lyricDoc.Lines.Count > 0)
            {
                int idx = lyricDoc.IndexAt(LyricTime());
                if (idx < 0) idx = 0;
                if (idx != lastLyricIndex)
                {
                    lyricSlideOldIndex = lastLyricIndex;
                    lastLyricIndex = idx;
                    lyricLineStart = Environment.TickCount;
                    lyricSlideStart = lyricLineStart;
                    Invalidate(lyricPanelRect);
                }
                else if (LyricSliding ||
                         (playing && settings.FlyoutLyric && (settings.LyricKaraoke || settings.LyricScroll)))
                {
                    // 卡拉 OK / 滚动 / 滑动动画需要连续重绘
                    Invalidate(lyricPanelRect);
                }
            }
        }

        /// <summary>立即刷新主题（设置页实时预览用）。</summary>
        public void RefreshThemeNow()
        {
            lightTheme = !AppTheme.IsLight();
            accentRaw = Color.Empty;
            RefreshTheme();
            Invalidate();
        }

        private void RefreshTheme()
        {
            bool light = AppTheme.IsLight();
            Color accent = AppTheme.AccentColor();
            if (light == lightTheme && accent.ToArgb() == accentRaw.ToArgb()) return;
            lightTheme = light;
            accentRaw = accent;
            palette = ThemePalette.Create(light, accent);
            BackColor = palette.Surface;
            if (search != null && !search.IsDisposed && search.Visible)
                search.ApplyPalette(palette);
            Invalidate();
        }

        private void UpdateFullscreen()
        {
            bool fs = FullscreenDetector.IsForegroundFullscreen();
            if (fs == fullscreen) return;
            fullscreen = fs;

            if (fs)
            {
                topMostRetries = 0;
                ApplyTopMost(false); // 全屏时取消置顶
            }
            else
            {
                // 退出全屏后恢复置顶。系统在退出全屏瞬间可能拒绝设置，稍后重试
                topMostRetries = 10;
                ApplyTopMost(true);
            }
        }

        private void RetryTopMost()
        {
            if (topMostRetries <= 0) return;
            if (HasTopMost())
            {
                topMostRetries = 0;
                return;
            }
            topMostRetries--;
            ApplyTopMost(true);
        }

        private bool HasTopMost()
        {
            return IsHandleCreated && (GetWindowLong(Handle, -20) & 0x8) != 0;
        }

        /// <summary>直接改窗口 Z 序，避免 WinForms TopMost 属性在复用句柄时失效。</summary>
        public void ApplyTopMost(bool topMost)
        {
            if (TopMost != topMost) TopMost = topMost;
            if (!IsHandleCreated) return;
            SetWindowPos(Handle, topMost ? HWND_TOPMOST : HWND_NOTOPMOST, 0, 0, 0, 0,
                SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }

        private double CurrentProgress()
        {
            if (seeking) return seekValue;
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

        private float CurrentVolume()
        {
            return volumeDragging ? volumePreview : volume;
        }

        private double TimeFromX(int x)
        {
            double pct = (x - (double)trackRect.X) / Math.Max(1, trackRect.Width);
            if (pct < 0) pct = 0;
            if (pct > 1) pct = 1;
            return pct * (status.Duration > 0 ? status.Duration : 0);
        }

        private float VolumeFromX(int x)
        {
            float pct = (x - volTrackRect.X) / (float)volTrackRect.Width;
            if (pct < 0) pct = 0;
            if (pct > 1) pct = 1;
            return pct * 100f;
        }

        private int HitTest(Point p)
        {
            if (minimizeRect.Contains(p)) return 5;
            if (searchRect.Contains(p)) return 8;

            if (settings.FlyoutControls)
            {
                if (playRect.Contains(p)) return 1;
                if (prevRect.Contains(p)) return 0;
                if (nextRect.Contains(p)) return 2;
                if (online)
                {
                    if (heartRect.Contains(p)) return 7;
                    if (volumeIconRect.Contains(p)) return 6;
                    if (volHitRect.Contains(p)) return 4;
                }
            }

            if (settings.FlyoutProgress && online && trackHitRect.Contains(p)) return 3;
            return -1;
        }

        // ---------------- 绘制 ----------------

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            int w = ClientSize.Width;
            int h = ClientSize.Height;

            using (LinearGradientBrush bg = new LinearGradientBrush(
                new Rectangle(0, 0, w, h),
                palette.BgTop, palette.BgBottom,
                LinearGradientMode.Vertical))
            {
                g.FillRectangle(bg, 0, 0, w, h);
            }

            using (GraphicsPath border = Rounded(new RectangleF(0.5f, 0.5f, w - 1f, h - 1f), F(13.5f)))
            using (Pen pen = new Pen(palette.Border))
            {
                g.DrawPath(pen, border);
            }

            if (settings.FlyoutArt) DrawArt(g);
            DrawTexts(g);
            if (settings.FlyoutProgress) DrawProgress(g);
            if (settings.FlyoutControls)
            {
                DrawButtons(g);
                DrawHeart(g);
                DrawVolume(g);
            }
            DrawMinimize(g);
            DrawSearch(g);
        }

        private void DrawArt(Graphics g)
        {
            using (GraphicsPath clip = Rounded(new RectangleF(artRect.X, artRect.Y, artRect.Width, artRect.Height), F(8f)))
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
                        float w = img.Width * scale;
                        float h = img.Height * scale;
                        float x = artRect.X + (artRect.Width - w) / 2f;
                        float y = artRect.Y + (artRect.Height - h) / 2f;
                        g.DrawImage(img, x, y, w, h);
                    }
                }
                else
                {
                    using (LinearGradientBrush b = new LinearGradientBrush(artRect,
                        palette.ArtTop, palette.ArtBottom, LinearGradientMode.ForwardDiagonal))
                    {
                        g.FillRectangle(b, artRect);
                    }
                    using (Font noteFont = new Font("Segoe UI Symbol", F(26f), FontStyle.Regular, GraphicsUnit.Point))
                    using (SolidBrush noteBrush = new SolidBrush(palette.ArtNote))
                    {
                        StringFormat sf = new StringFormat();
                        sf.Alignment = StringAlignment.Center;
                        sf.LineAlignment = StringAlignment.Center;
                        g.DrawString("\u266A", noteFont, noteBrush,
                            new RectangleF(artRect.X, artRect.Y + 1, artRect.Width, artRect.Height), sf);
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
            if (!online)
            {
                TextRenderer.DrawText(g, "洛雪音乐未运行", titleFont, titleOnlyRect,
                    palette.TextSub, TextFlags);
                TextRenderer.DrawText(g, "点击任务栏音乐条或托盘图标打开", tipFont, tipRect,
                    palette.LyricDim, TextFlags);
                return;
            }

            if (string.IsNullOrEmpty(status.Name))
            {
                TextRenderer.DrawText(g, "未在播放", titleFont, titleOnlyRect, palette.TextSub, TextFlags);
                return;
            }

            bool showTitle = settings.FlyoutTitle;
            bool showLyric = settings.FlyoutLyric;

            string title = status.Name;
            if (!string.IsNullOrEmpty(status.Singer)) title += " - " + status.Singer;

            List<LyricLine> lines = showLyric && lyricDoc != null ? lyricDoc.Lines : null;
            if (lines != null && lines.Count > 0)
            {
                int idx = lyricDoc.IndexAt(LyricTime());
                if (idx < 0) idx = 0;
                if (idx >= lines.Count) idx = lines.Count - 1;

                // 首次绘制到新行时就启动动画，避免先按静止布局画一帧再回退重放
                if (idx != lastLyricIndex)
                {
                    lyricSlideOldIndex = lastLyricIndex;
                    lastLyricIndex = idx;
                    lyricLineStart = Environment.TickCount;
                    lyricSlideStart = lyricLineStart;
                }

                if (showTitle)
                    TextRenderer.DrawText(g, title, headerFont, titleRect, palette.TextMain, TextFlags);

                float slide = LyricSlideProgress();
                if (slide < 1f && lyricSlideOldIndex >= 0 && lyricSlideOldIndex != idx &&
                    lyricSlideOldIndex < lines.Count)
                {
                    DrawLyricTransition(g, lines, lyricSlideOldIndex, idx, slide);
                }
                else
                {
                    DrawLyricBlock(g, lines, idx, 0);
                }
            }
            else if (showLyric && !string.IsNullOrEmpty(status.LyricLine))
            {
                if (showTitle)
                    TextRenderer.DrawText(g, title, headerFont, titleRect, palette.TextMain, TextFlags);
                DrawActiveLyric(g, status.LyricLine, lyricFont, lyricRect,
                    1f, LyricScrollOffset(status.LyricLine, lyricFont, lyricRect, lyricLineStart, -1f));
            }
            else
            {
                // 歌词关闭或无歌词：显示无歌词样式（歌手名 + 歌曲名）。歌曲名关闭则整块留白
                if (!showTitle) return;

                if (!string.IsNullOrEmpty(status.Singer))
                {
                    TextRenderer.DrawText(g, status.Singer, titleSmallFont, noLyricSingerRect,
                        palette.TextSub, TextFlags);
                    TextRenderer.DrawText(g, status.Name, titleFont, noLyricNameRect,
                        palette.TextMain, TextFlags);
                }
                else
                {
                    TextRenderer.DrawText(g, status.Name, titleFont, noLyricNameOnlyRect,
                        palette.TextMain, TextFlags);
                }
            }
        }

        private static Rectangle ShiftY(Rectangle rect, int dy)
        {
            if (dy == 0) return rect;
            Rectangle r = rect;
            r.Y += dy;
            return r;
        }

        private bool LyricSliding
        {
            get
            {
                if (!settings.FlyoutLyricSlide) return false;
                int elapsed = unchecked(Environment.TickCount - lyricSlideStart);
                return elapsed >= 0 && elapsed < 320;
            }
        }

        /// <summary>整块歌词滑动的进度（0-1）。</summary>
        private float LyricSlideProgress()
        {
            if (!settings.FlyoutLyricSlide) return 1f;
            int elapsed = unchecked(Environment.TickCount - lyricSlideStart);
            if (elapsed < 0 || elapsed >= 320) return 1f;
            return elapsed / 320f;
        }

        /// <summary>绘制一组歌词（上一行 / 当前行 / 翻译 / 下一行）。</summary>
        private void DrawLyricBlock(Graphics g, List<LyricLine> lines, int idx, int dy)
        {
            if (idx < 0 || idx >= lines.Count) return;

            if (idx > 0)
                DrawSmallLine(g, lines[idx - 1].Text, ShiftY(lyricPrevRect, dy),
                    palette.LyricDim);

            DrawActiveLyric(g, lines[idx].Text, lyricFont, ShiftY(lyricRect, dy),
                SongLyricFraction(lines, idx),
                LyricScrollOffset(lines[idx].Text, lyricFont, lyricRect, lyricLineStart,
                    SongLyricFraction(lines, idx)));

            string trans = lines[idx].Trans;
            if (!string.IsNullOrEmpty(trans))
            {
                // 翻译紧跟当前行下方；下一行顺延到原翻译位置
                DrawSmallLine(g, trans, ShiftY(lyricNextRect, dy),
                    Color.FromArgb(205, palette.Accent));
                if (idx + 1 < lines.Count)
                    DrawSmallLine(g, lines[idx + 1].Text, ShiftY(transRect, dy),
                        palette.LyricDim);
            }
            else if (idx + 1 < lines.Count)
            {
                // 无翻译：下一行直接顶到当前行下方，不留空行
                DrawSmallLine(g, lines[idx + 1].Text, ShiftY(lyricNextRect, dy),
                    palette.LyricDim);
            }
        }

        /// <summary>行中心 Y，直接取自静止布局的矩形中心，保证动画与定格位置一致。</summary>
        private int LyricCenterY(int index, int current, List<LyricLine> lines)
        {
            int curY = lyricRect.Y + lyricRect.Height / 2;
            int prevY = lyricPrevRect.Y + lyricPrevRect.Height / 2;
            int nextY = lyricNextRect.Y + lyricNextRect.Height / 2;
            int pitch = nextY - curY;

            if (index == current) return curY;
            // 当前行上方的行按固定行距上推，不受翻译行下移的影响
            if (index < current) return prevY - (current - 1 - index) * pitch;

            int extra = 0;
            if (current >= 0 && current < lines.Count && !string.IsNullOrEmpty(lines[current].Trans))
                extra = transRect.Y + transRect.Height / 2 - nextY;

            return nextY + extra + (index - current - 1) * pitch;
        }

        /// <summary>当前行下方可见的歌词行数：有翻译时为 2 行，否则 1 行。</summary>
        private int VisibleBelow(int current, List<LyricLine> lines)
        {
            if (current >= 0 && current < lines.Count && !string.IsNullOrEmpty(lines[current].Trans))
                return 2;
            return 1;
        }

        private void DrawSmallLine(Graphics g, string text, Rectangle rect, Color color)
        {
            if (string.IsNullOrEmpty(text)) return;

            using (SolidBrush brush = new SolidBrush(color))
            using (StringFormat sf = new StringFormat(StringFormatFlags.NoWrap))
            {
                sf.LineAlignment = StringAlignment.Center;
                sf.Trimming = StringTrimming.EllipsisCharacter;
                g.DrawString(text, tipFont, brush, rect, sf);
            }
        }

        private static Color BlendColor(Color a, Color b, float t)
        {
            if (t <= 0f) return a;
            if (t >= 1f) return b;
            return Color.FromArgb(
                (int)Math.Round(a.A + (b.A - a.A) * t),
                (int)Math.Round(a.R + (b.R - a.R) * t),
                (int)Math.Round(a.G + (b.G - a.G) * t),
                (int)Math.Round(a.B + (b.B - a.B) * t));
        }

        /// <summary>某一行在当前静止布局里占用的矩形高度，用于动画收尾与静止画面完全对齐。</summary>
        private int RoleHeight(int index, int current, List<LyricLine> lines)
        {
            if (index == current) return lyricRect.Height;
            if (index == current - 1) return lyricPrevRect.Height;

            bool hasTrans = current >= 0 && current < lines.Count &&
                            !string.IsNullOrEmpty(lines[current].Trans);
            return hasTrans ? transRect.Height : lyricNextRect.Height;
        }

        private void DrawTransitionRow(Graphics g, string text, float strength, Color color, Rectangle rect)
        {
            if (string.IsNullOrEmpty(text)) return;

            float size = tipFont.Size + (lyricFont.Size - tipFont.Size) * strength;

            using (Font font = new Font(lyricFont.FontFamily, size, FontStyle.Regular, GraphicsUnit.Point))
            using (SolidBrush brush = new SolidBrush(color))
            using (StringFormat sf = new StringFormat(StringFormatFlags.NoWrap))
            {
                sf.LineAlignment = StringAlignment.Center;
                sf.Trimming = settings.LyricScroll
                    ? StringTrimming.None
                    : StringTrimming.EllipsisCharacter;

                g.DrawString(text, font, brush, rect, sf);
            }
        }

        private void DrawTransitionTrans(Graphics g, string text, int centerY, int alpha)
        {
            if (string.IsNullOrEmpty(text) || alpha <= 4) return;

            using (SolidBrush brush = new SolidBrush(Color.FromArgb(alpha, palette.Accent)))
            using (StringFormat sf = new StringFormat(StringFormatFlags.NoWrap))
            {
                sf.LineAlignment = StringAlignment.Center;
                sf.Trimming = StringTrimming.EllipsisCharacter;

                // 与静止布局使用同一矩形高度，避免过渡末帧出现 1px 偏移
                int h = lyricNextRect.Height;
                Rectangle r = new Rectangle(lyricNextRect.X, centerY - h / 2, lyricNextRect.Width, h);
                g.DrawString(text, tipFont, brush, r, sf);
            }
        }

        /// <summary>换行过渡：所有歌词行作为整体一起连续滑动。</summary>
        private void DrawLyricTransition(Graphics g, List<LyricLine> lines, int from, int to, float progress)
        {
            float ease = progress * progress * (3f - 2f * progress);

            bool hasTrans = (from >= 0 && from < lines.Count && !string.IsNullOrEmpty(lines[from].Trans)) ||
                            (to >= 0 && to < lines.Count && !string.IsNullOrEmpty(lines[to].Trans));

            int clipTop = lyricRect.Y - S(18);
            int clipBottom = hasTrans ? transRect.Bottom + S(4) : lyricNextRect.Bottom + S(12);

            Region oldClip = g.Clip;
            g.SetClip(new Rectangle(lyricRect.X - S(4), clipTop,
                lyricRect.Width + S(8), clipBottom - clipTop), CombineMode.Intersect);

            // 不做渲染提示切换：与静止画面使用同一套文字渲染，避免收尾时字形闪烁
            TextRenderingHint oldHint = g.TextRenderingHint;

            int lo = Math.Min(from, to) - 1;
            int hi = Math.Max(from, to) + 2;

            for (int j = lo; j <= hi; j++)
            {
                if (j < 0 || j >= lines.Count) continue;

                int oldY = LyricCenterY(j, from, lines);
                int newY = LyricCenterY(j, to, lines);

                // 全程都在视口外的行不参与绘制
                if ((oldY > clipBottom + S(40) && newY > clipBottom + S(40)) ||
                    (oldY < clipTop - S(40) && newY < clipTop - S(40))) continue;

                float oldActive = j == from ? 1f : 0f;
                float newActive = j == to ? 1f : 0f;

                // 边缘行：前半程淡出、后半程淡入，中段保持严格三行
                // 带翻译时静止布局会多显示一行，这一行也属于“可见行”，
                // 这样翻译消失导致第三行上移时能平滑靠拢，而不是突然出现。
                bool oldVisible = j >= from - 1 && j <= from + VisibleBelow(from, lines);
                bool newVisible = j >= to - 1 && j <= to + VisibleBelow(to, lines);
                int alpha;
                if (oldVisible && newVisible)
                    alpha = 255;
                else if (!oldVisible && newVisible)
                    alpha = (int)Math.Round(255 * Math.Max(0f, (ease - 0.65f) / 0.35f));
                else if (oldVisible && !newVisible)
                    alpha = (int)Math.Round(255 * Math.Max(0f, 1f - ease / 0.35f));
                else
                    alpha = 0; // 与前后任一静止布局都无关的行不参与绘制
                if (alpha <= 4) continue;

                Color accentBase = settings.LyricKaraoke
                    ? Color.FromArgb(110, palette.Accent)
                    : palette.Accent;

                float strength;
                Color color;
                if (oldActive > 0.5f)
                {
                    // 旧当前行变为新的上一行：平滑缩小、由强调色过渡到暗淡色，保持不透明
                    strength = 1f - ease;
                    color = BlendColor(palette.Accent, palette.LyricDim, ease);
                }
                else if (newActive > 0.5f)
                {
                    strength = ease;
                    color = BlendColor(palette.LyricDim, accentBase, ease);
                }
                else
                {
                    strength = 0f;
                    color = palette.LyricDim;
                }

                if (alpha < 255 && color.A > alpha)
                    color = Color.FromArgb(alpha, color.R, color.G, color.B);

                int y;
                if (!oldVisible && newVisible)
                {
                    // 新进入的边缘行直接在最终槽位淡入，避免从底部露出半个字头
                    y = newY;
                }
                else
                {
                    y = (int)Math.Round(oldY + (newY - oldY) * ease);
                }
                int oldH = RoleHeight(j, from, lines);
                int newH = RoleHeight(j, to, lines);
                int h = (int)Math.Round(oldH + (newH - oldH) * ease);
                Rectangle rowRect = new Rectangle(lyricRect.X, y - h / 2, lyricRect.Width, h);
                DrawTransitionRow(g, lines[j].Text, strength, color, rowRect);

                string trans = lines[j].Trans;
                if (!string.IsNullOrEmpty(trans))
                {
                    if (j == from && j != to)
                    {
                        // 旧当前行的翻译：动画一开始就淡出，把位置让给滚动的歌词
                        int a = (int)(205 * Math.Max(0f, 1f - ease / 0.35f));
                        DrawTransitionTrans(g, trans, lyricNextRect.Y + lyricNextRect.Height / 2, a);
                    }
                    else if (j == to && j != from)
                    {
                        // 新当前行的翻译：动画接近结束时再淡入
                        int a = (int)(205 * Math.Max(0f, (ease - 0.65f) / 0.35f));
                        DrawTransitionTrans(g, trans, lyricNextRect.Y + lyricNextRect.Height / 2, a);
                    }
                }
            }

            g.TextRenderingHint = oldHint;
            g.Clip = oldClip;
            oldClip.Dispose();
        }

        /// <summary>长歌词横向滚动：卡拉 OK 开启时跟随逐字进度，保证演唱位置不跑出视野。</summary>
        private int LyricScrollOffset(string text, Font font, Rectangle rect, int seed, float fraction)
        {
            if (!settings.LyricScroll || !playing || string.IsNullOrEmpty(text)) return 0;

            Size size = TextRenderer.MeasureText(text, font);
            int extra = size.Width - rect.Width + S(10);
            if (extra <= 0) return 0;

            if (settings.LyricKaraoke && fraction >= 0f)
            {
                // 演唱位置保持在中间，首尾两端自动贴边
                float off = rect.Width / 2f - size.Width * fraction;
                float min = rect.Width - size.Width;
                if (off < min) off = min;
                if (off > 0f) off = 0f;
                return (int)Math.Round(off);
            }

            int hold = 1200;
            int sweep = 5000;
            int t = unchecked(Environment.TickCount - seed);
            if (t < 0) t = 0;
            int pos = t % (hold * 2 + sweep);
            float ratio;
            if (pos < hold) ratio = 0f;
            else if (pos < hold + sweep) ratio = (pos - hold) / (float)sweep;
            else ratio = 1f;
            return -(int)Math.Round(extra * ratio);
        }

        /// <summary>当前行卡拉 OK 进度（0-1）。</summary>
        private float SongLyricFraction(List<LyricLine> lines, int idx)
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

        /// <summary>绘制当前歌词：支持卡拉 OK 逐字填充与横向滚动。</summary>
        private void DrawActiveLyric(Graphics g, string text, Font font, Rectangle rect, float fraction, int offsetX)
        {
            if (string.IsNullOrEmpty(text)) return;

            Region oldClip = g.Clip;
            g.SetClip(rect, CombineMode.Intersect);

            TextRenderingHint oldHint = g.TextRenderingHint;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;

            int extraWidth = offsetX != 0 ? Math.Abs(offsetX) + S(20) : 0;
            Rectangle textRect = new Rectangle(rect.X + offsetX, rect.Y,
                rect.Width + extraWidth, rect.Height);

            using (StringFormat sf = new StringFormat(StringFormatFlags.NoWrap))
            {
                sf.LineAlignment = StringAlignment.Center;
                sf.Trimming = (offsetX != 0 || settings.LyricScroll)
                    ? StringTrimming.None
                    : StringTrimming.EllipsisCharacter;

                bool karaoke = settings.LyricKaraoke && fraction < 1f;
                Color baseColor = karaoke ? Color.FromArgb(110, palette.Accent) : palette.Accent;

                using (SolidBrush brush = new SolidBrush(baseColor))
                {
                    g.DrawString(text, font, brush, textRect, sf);
                }

                if (karaoke && fraction > 0f)
                {
                    // 以文字实际宽度计算填充比例，避免歌词较短时高亮超前
                    float textWidth = g.MeasureString(text, font, new SizeF(4096f, rect.Height), sf).Width;
                    int w = (int)Math.Round(textWidth * fraction);
                    if (w > 0)
                    {
                        g.SetClip(new Rectangle(rect.X + offsetX, rect.Y - S(2), w, rect.Height + S(4)),
                            CombineMode.Intersect);
                        using (SolidBrush fill = new SolidBrush(palette.Accent))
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

        private void DrawProgress(Graphics g)
        {
            double duration = status.Duration;
            double current = CurrentProgress();
            float pct = 0f;
            if (duration > 0) pct = (float)Math.Max(0, Math.Min(1, current / duration));

            using (GraphicsPath path = Rounded(trackRect, F(2f)))
            using (SolidBrush brush = new SolidBrush(palette.TrackBg))
            {
                g.FillPath(brush, path);
            }

            if (pct > 0f)
            {
                int w = Math.Max(S(4), (int)Math.Round(trackRect.Width * pct));
                if (w > trackRect.Width) w = trackRect.Width;
                Rectangle fillRect = new Rectangle(trackRect.X, trackRect.Y, w, trackRect.Height);
                using (GraphicsPath path = Rounded(fillRect, F(2f)))
                using (SolidBrush brush = new SolidBrush(online ? palette.Accent : palette.TrackDisabled))
                {
                    g.FillPath(brush, path);
                }
            }

            if (online && (seeking || hover == 3))
            {
                float x = trackRect.X + trackRect.Width * pct;
                using (SolidBrush brush = new SolidBrush(palette.Thumb))
                {
                    g.FillEllipse(brush, x - F(4.5f), trackRect.Y - F(2.5f), F(9f), F(9f));
                }
            }

            TextRenderer.DrawText(g, FormatTime(current), timeFont, timeRect, palette.TextSub,
                TextFlags | TextFormatFlags.Left);
            TextRenderer.DrawText(g, FormatTime(duration), timeFont, timeRect, palette.TextSub,
                TextFlags | TextFormatFlags.Right);
        }

        private void DrawButtons(Graphics g)
        {
            DrawRoundHover(g, prevRect, hover == 0);
            DrawRoundHover(g, nextRect, hover == 2);

            Color iconColor = online ? palette.Icon : palette.IconDisabled;
            using (SolidBrush brush = new SolidBrush(iconColor))
            {
                float cx = prevRect.Left + prevRect.Width / 2f;
                float cy = prevRect.Top + prevRect.Height / 2f;
                g.FillRectangle(brush, cx - F(7f), cy - F(6f), F(2.6f), F(12f));
                using (GraphicsPath path = new GraphicsPath())
                {
                    path.AddPolygon(new PointF[]
                    {
                        new PointF(cx + F(6.5f), cy - F(6.5f)),
                        new PointF(cx + F(6.5f), cy + F(6.5f)),
                        new PointF(cx - F(4.5f), cy)
                    });
                    g.FillPath(brush, path);
                }

                cx = nextRect.Left + nextRect.Width / 2f;
                cy = nextRect.Top + nextRect.Height / 2f;
                g.FillRectangle(brush, cx + F(4.4f), cy - F(6f), F(2.6f), F(12f));
                using (GraphicsPath path = new GraphicsPath())
                {
                    path.AddPolygon(new PointF[]
                    {
                        new PointF(cx - F(6.5f), cy - F(6.5f)),
                        new PointF(cx - F(6.5f), cy + F(6.5f)),
                        new PointF(cx + F(4.5f), cy)
                    });
                    g.FillPath(brush, path);
                }
            }

            Color circleColor;
            if (!online) circleColor = palette.TrackBg;
            else if (hover == 1) circleColor = palette.AccentHover;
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
                    g.FillRectangle(brush, cx - F(5f), cy - F(6.5f), F(3.6f), F(13f));
                    g.FillRectangle(brush, cx + F(1.4f), cy - F(6.5f), F(3.6f), F(13f));
                }
                else
                {
                    using (GraphicsPath path = new GraphicsPath())
                    {
                        path.AddPolygon(new PointF[]
                        {
                            new PointF(cx - F(3.6f), cy - F(7f)),
                            new PointF(cx - F(3.6f), cy + F(7f)),
                            new PointF(cx + F(7.6f), cy)
                        });
                        g.FillPath(brush, path);
                    }
                }
            }
        }

        private void DrawVolume(Graphics g)
        {
            float value = CurrentVolume();
            bool muted = status.Mute || value <= 0.5f;

            if (hover == 6 || hover == 4)
            {
                using (SolidBrush brush = new SolidBrush(palette.SurfaceHover))
                {
                    g.FillEllipse(brush, volumeIconRect);
                }
            }

            Color iconColor = online
                ? Color.FromArgb(muted ? 150 : 255, palette.Icon)
                : palette.IconDisabled;

            float sx = volumeIconRect.Left + F(6f);
            float sy = volumeIconRect.Top + volumeIconRect.Height / 2f;

            using (SolidBrush brush = new SolidBrush(iconColor))
            {
                using (GraphicsPath speaker = new GraphicsPath())
                {
                    speaker.AddRectangle(new RectangleF(sx - F(1f), sy - F(3f), F(3.4f), F(6f)));
                    speaker.AddPolygon(new PointF[]
                    {
                        new PointF(sx + F(2.2f), sy - F(3f)),
                        new PointF(sx + F(6.5f), sy - F(7f)),
                        new PointF(sx + F(6.5f), sy + F(7f)),
                        new PointF(sx + F(2.2f), sy + F(3f))
                    });
                    g.FillPath(brush, speaker);
                }

                if (!muted)
                {
                    using (Pen pen = new Pen(iconColor, F(1.3f)))
                    {
                        g.DrawArc(pen, sx + F(5.5f), sy - F(4.5f), F(5.5f), F(9f), -60, 120);
                        g.DrawArc(pen, sx + F(4.5f), sy - F(7.5f), F(10f), F(15f), -55, 110);
                    }
                }
                else
                {
                    using (Pen pen = new Pen(iconColor, F(1.6f)))
                    {
                        g.DrawLine(pen, sx + F(8.5f), sy - F(4f), sx + F(13.5f), sy + F(4f));
                        g.DrawLine(pen, sx + F(13.5f), sy - F(4f), sx + F(8.5f), sy + F(4f));
                    }
                }
            }

            float pct = Math.Max(0, Math.Min(1, value / 100f));

            using (GraphicsPath path = Rounded(volTrackRect, F(2f)))
            using (SolidBrush brush = new SolidBrush(palette.TrackBg))
            {
                g.FillPath(brush, path);
            }

            if (pct > 0f)
            {
                int w = Math.Max(S(4), (int)Math.Round(volTrackRect.Width * pct));
                Rectangle fillRect = new Rectangle(volTrackRect.X, volTrackRect.Y, w, volTrackRect.Height);
                using (GraphicsPath path = Rounded(fillRect, F(2f)))
                using (SolidBrush brush = new SolidBrush(online ? palette.Accent : palette.TrackDisabled))
                {
                    g.FillPath(brush, path);
                }
            }

            float thumbX = volTrackRect.X + volTrackRect.Width * pct;
            using (SolidBrush brush = new SolidBrush(online ? palette.Thumb : palette.IconDisabled))
            {
                g.FillEllipse(brush, thumbX - F(4f), volTrackRect.Y - F(2f), F(8f), F(8f));
            }
        }

        private void DrawHeart(Graphics g)
        {
            if (hover == 7)
            {
                using (SolidBrush brush = new SolidBrush(palette.ButtonHover))
                {
                    g.FillEllipse(brush, heartRect);
                }
            }

            bool collected = online && status.Collect;
            Color color;
            if (!online) color = palette.IconDisabled;
            else if (collected) color = palette.HeartCollected;
            else color = palette.HeartIdle;

            RectangleF r = new RectangleF(heartRect.X + F(5f), heartRect.Y + F(6f),
                heartRect.Width - F(10f), heartRect.Height - F(10f));
            using (GraphicsPath path = HeartPath(r))
            {
                if (collected)
                {
                    using (SolidBrush brush = new SolidBrush(color))
                    {
                        g.FillPath(brush, path);
                    }
                }
                else
                {
                    using (Pen pen = new Pen(color, F(1.6f)))
                    {
                        g.DrawPath(pen, path);
                    }
                }
            }
        }

        private static GraphicsPath HeartPath(RectangleF r)
        {
            float x = r.X;
            float y = r.Y;
            float w = r.Width;
            float h = r.Height;
            float cx = x + w / 2f;
            float top = y + h * 0.28f;
            float bottom = y + h;

            GraphicsPath path = new GraphicsPath();
            path.StartFigure();
            path.AddBezier(cx, bottom,
                x + w * 0.02f, y + h * 0.58f,
                x + w * 0.02f, y + h * 0.06f,
                cx, top);
            path.AddBezier(cx, top,
                x + w * 0.98f, y + h * 0.06f,
                x + w * 0.98f, y + h * 0.58f,
                cx, bottom);
            path.CloseFigure();
            return path;
        }

        private void DrawMinimize(Graphics g)
        {
            if (hover == 5)
            {
                using (SolidBrush brush = new SolidBrush(palette.ButtonHover))
                {
                    g.FillEllipse(brush, minimizeRect);
                }
            }

            Color color = online ? palette.Icon : palette.IconDisabled;
            using (Pen pen = new Pen(color, F(1.8f)))
            {
                float cx = minimizeRect.Left + minimizeRect.Width / 2f;
                float cy = minimizeRect.Top + minimizeRect.Height / 2f;
                g.DrawLine(pen, cx - F(5f), cy, cx + F(5f), cy);
            }
        }

        /// <summary>搜索图标：放大镜，点击在悬浮窗上方打开搜索面板。</summary>
        private void DrawSearch(Graphics g)
        {
            bool open = search != null && !search.IsDisposed && search.Visible;
            if (hover == 8 || open)
            {
                using (SolidBrush brush = new SolidBrush(palette.ButtonHover))
                {
                    g.FillEllipse(brush, searchRect);
                }
            }

            using (Pen pen = new Pen(palette.Icon, F(1.7f)))
            {
                float r = F(4.3f);
                float cx = searchRect.Left + searchRect.Width / 2f - F(1.2f);
                float cy = searchRect.Top + searchRect.Height / 2f - F(1.2f);
                g.DrawEllipse(pen, cx - r, cy - r, r * 2f, r * 2f);
                g.DrawLine(pen, cx + r * 0.72f, cy + r * 0.72f,
                    cx + r * 1.95f, cy + r * 1.95f);
            }
        }

        /// <summary>显示 / 隐藏搜索面板。</summary>
        private void ToggleSearch()
        {
            if (search == null || search.IsDisposed)
            {
                search = new SearchForm();
            }

            if (search.Visible)
            {
                search.Hide();
            }
            else
            {
                search.ShowFor(this, palette);
            }

            Invalidate(searchRect);
        }

        private void DrawRoundHover(Graphics g, Rectangle rect, bool active)
        {
            if (!active) return;
            using (SolidBrush brush = new SolidBrush(palette.ButtonHover))
            {
                g.FillEllipse(brush, rect);
            }
        }

        // ---------------- 交互 ----------------

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);

            if (seeking)
            {
                double v = TimeFromX(e.X);
                if (Math.Abs(v - seekValue) > 0.3)
                {
                    seekValue = v;
                    Invalidate(new Rectangle(trackRect.X - 6, trackRect.Y - 11, trackRect.Width + 12, 36));
                }
                return;
            }

            if (volumeDragging)
            {
                float v = VolumeFromX(e.X);
                if (Math.Abs(v - volumePreview) > 0.5f)
                {
                    volumePreview = v;
                    Invalidate(volHitRect);
                }
                return;
            }

            int h = HitTest(e.Location);
            if (h != hover)
            {
                hover = h;
                Cursor = h >= 0 ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hover != -1 && !seeking && !volumeDragging)
            {
                hover = -1;
                Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;

            int h = HitTest(e.Location);
            if (h == 3)
            {
                seeking = true;
                seekValue = TimeFromX(e.X);
                Invalidate(new Rectangle(trackRect.X - 6, trackRect.Y - 11, trackRect.Width + 12, 36));
                return;
            }
            if (h == 4)
            {
                volumeDragging = true;
                volumePreview = VolumeFromX(e.X);
                Invalidate(volHitRect);
                return;
            }
            pressed = h;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;

            if (seeking)
            {
                seeking = false;
                double v = seekValue;
                progressBase = v;
                progressTick = Environment.TickCount;
                suppressProgressUntil = Environment.TickCount + 900;
                if (online && status.Duration > 0)
                    api.SendAsync("seek", "offset", v.ToString("0.###", CultureInfo.InvariantCulture));
                Invalidate();
                return;
            }

            if (volumeDragging)
            {
                volumeDragging = false;
                volume = volumePreview;
                if (online)
                    api.SendAsync("volume", "volume", ((int)Math.Round(volume)).ToString(CultureInfo.InvariantCulture));
                Invalidate(volHitRect);
                return;
            }

            int h = pressed;
            pressed = -1;
            if (h < 0 || h != HitTest(e.Location)) return;

            if (h == 5)
            {
                Hide();
                return;
            }
            if (h == 8)
            {
                ToggleSearch();
                return;
            }
            if (!online) return;

            if (h == 0)
            {
                api.SendAsync("skip-prev");
            }
            else if (h == 1)
            {
                bool willPlay = !playing;
                api.SendAsync(willPlay ? "play" : "pause");
                playing = willPlay;
                status.Status = willPlay ? "playing" : "paused";
                progressTick = Environment.TickCount;
                Invalidate();
            }
            else if (h == 2)
            {
                api.SendAsync("skip-next");
            }
            else if (h == 6)
            {
                bool willMute = !status.Mute;
                api.SendAsync("mute", "mute", willMute ? "true" : "false");
                status.Mute = willMute;
                Invalidate(volHitRect);
            }
            else if (h == 7)
            {
                bool willCollect = !status.Collect;
                api.SendAsync(willCollect ? "collect" : "uncollect");
                status.Collect = willCollect;
                Invalidate(heartRect);
            }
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

        private void RequestLyrics(string key)
        {
            if (string.IsNullOrEmpty(key) || key == "\u0001")
            {
                lyricKey = "";
                lyricPending = "";
                lyricLastKey = "";
                lyricAttempt = 0;
                lyricRetryAt = 0;
                lyricDoc = null;
                lastLyricIndex = -2;
                Invalidate(lyricPanelRect);
                return;
            }

            if (key != lyricLastKey)
            {
                // 换歌：立即清掉上一首的歌词，避免短暂串行显示
                lyricLastKey = key;
                lyricAttempt = 0;
                lyricDoc = null;
                lastLyricIndex = -2;
                Invalidate(lyricPanelRect);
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
                        if (lyricPending != key) return; // 已切歌，丢弃旧结果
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
                            // 换歌瞬间歌词可能还没加载出来：清空缓存，2 秒后重试
                            lyricKey = "";
                            lyricDoc = null;
                            if (lyricAttempt >= 8)
                            {
                                lyricKey = key; // 多次仍为空，放弃重试，退回单行歌词
                                lyricRetryAt = 0;
                            }
                            else
                            {
                                lyricRetryAt = unchecked(Environment.TickCount + 2000);
                            }
                        }

                        lastLyricIndex = -2;
                        Invalidate(lyricPanelRect);
                    });
                }
                catch { }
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
            if (old != null)
            {
                old.Dispose();
            }
            Invalidate(new Rectangle(10, 16, 82, 84));
        }

        private static string FormatTime(double seconds)
        {
            if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0) seconds = 0;
            int total = (int)Math.Floor(seconds);
            int h = total / 3600;
            int m = (total % 3600) / 60;
            int s = total % 60;
            if (h > 0) return string.Format("{0}:{1:00}:{2:00}", h, m, s);
            return string.Format("{0}:{1:00}", m, s);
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

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                uiTimer.Stop();
                uiTimer.Dispose();
                lyricFont.Dispose();
                headerFont.Dispose();
                titleFont.Dispose();
                titleSmallFont.Dispose();
                tipFont.Dispose();
                timeFont.Dispose();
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
                if (ContextMenuStrip != null)
                {
                    ContextMenuStrip.Dispose();
                }
                if (search != null && !search.IsDisposed)
                {
                    search.Dispose();
                    search = null;
                }
            }
            base.Dispose(disposing);
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);
        private const int SWP_NOSIZE = 0x0001;
        private const int SWP_NOMOVE = 0x0002;
        private const int SWP_NOACTIVATE = 0x0010;

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hWnd, int index);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter,
            int x, int y, int cx, int cy, int flags);
    }
}
