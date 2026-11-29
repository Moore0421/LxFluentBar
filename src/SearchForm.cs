using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LxFluentBar
{
    /// <summary>
    /// 悬浮窗上方的搜索面板：搜索音乐、搜索并播放、打开/播放歌单。
    /// 全部通过 lxmusic:// Scheme URL 交给洛雪音乐处理。
    /// </summary>
    public class SearchForm : Form
    {
        private const int FormW = 430;
        private const int FormH = 200;
        private const int CueBanner = 0x1501;

        private static readonly string[] SourceNames = { "全部", "酷我", "酷狗", "QQ音乐", "网易云", "咪咕" };
        private static readonly string[] SourceKeys = { "", "kw", "kg", "tx", "wy", "mg" };

        private readonly TextBox keywordBox;
        private readonly ComboBox sourceBox;
        private readonly Button searchButton;
        private readonly Button searchPlayButton;
        private readonly TextBox listBox;
        private readonly ComboBox listSourceBox;
        private readonly Button openListButton;
        private readonly Button playListButton;
        private readonly Button closeButton;
        private readonly Label statusLabel;
        private readonly Font titleFont;
        private readonly Font uiFont;
        private readonly Font symbolFont;
        private readonly Label hintLabel;

        private ThemePalette palette = ThemePalette.Dark;

        public SearchForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            AutoScaleMode = AutoScaleMode.None; // 坐标按像素布局，避免系统字体缩放导致控件溢出
            DoubleBuffered = true;
            Text = "搜索音乐";
            ClientSize = new Size(FormW, FormH);
            BackColor = palette.Surface;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);

            titleFont = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold, GraphicsUnit.Point);
            uiFont = new Font("Microsoft YaHei UI", 9f, FontStyle.Regular, GraphicsUnit.Point);
            symbolFont = new Font("Segoe UI Symbol", 9f, FontStyle.Regular, GraphicsUnit.Point);

            keywordBox = MakeInput(18, 42, 228, 30);
            sourceBox = MakeCombo(254, 42, 64, 30);
            searchButton = MakeButton("搜索", 324, 42, 88, 30, true);

            searchPlayButton = MakeButton("搜索并播放", 18, 80, 128, 30, false);
            hintLabel = new Label();
            hintLabel.Text = "输入「歌名 - 歌手」可直接播放";
            hintLabel.ForeColor = palette.TextSub;
            hintLabel.Font = uiFont;
            hintLabel.AutoSize = false;
            hintLabel.Bounds = new Rectangle(154, 86, 258, 18);
            hintLabel.BackColor = Color.Transparent;
            Controls.Add(hintLabel);

            listSourceBox = MakeCombo(60, 124, 62, 28);
            listBox = MakeInput(128, 124, 156, 28);
            openListButton = MakeButton("打开歌单", 290, 124, 58, 28, false);
            playListButton = MakeButton("播放歌单", 354, 124, 58, 28, false);

            statusLabel = new Label();
            statusLabel.ForeColor = palette.TextSub;
            statusLabel.Font = uiFont;
            statusLabel.AutoSize = false;
            statusLabel.Bounds = new Rectangle(18, 170, 394, 18);
            statusLabel.BackColor = Color.Transparent;
            statusLabel.Text = "建议洛雪音乐 v1.17.0 及以上";
            Controls.Add(statusLabel);

            closeButton = MakeButton("\u2715", 388, 10, 26, 24, false);
            closeButton.Font = symbolFont;
            closeButton.Click += delegate { Hide(); };

            searchButton.Click += delegate { DoSearch(false); };
            searchPlayButton.Click += delegate { DoSearch(true); };
            openListButton.Click += delegate { DoSonglist(false); };
            playListButton.Click += delegate { DoSonglist(true); };

            keywordBox.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    DoSearch(false);
                }
            };
            listBox.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    DoSonglist(false);
                }
            };

            AcceptButton = searchButton;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            SendMessage(keywordBox.Handle, CueBanner, (IntPtr)1, "输入歌名、歌手或关键词");
            SendMessage(listBox.Handle, CueBanner, (IntPtr)1, "歌单 ID 或链接");
            ApplyRoundedRegion();
        }

        /// <summary>显示在悬浮窗上方（空间不足时放到下方），并应用主题。</summary>
        public void ShowFor(FlyoutForm owner, ThemePalette p)
        {
            ApplyPalette(p);
            AlignTo(owner);
            base.Show();
            Activate();
            keywordBox.Focus();
            keywordBox.SelectAll();
        }

        public void ApplyPalette(ThemePalette p)
        {
            palette = p;
            BackColor = palette.Surface;

            foreach (Control c in Controls)
            {
                TextBox tb = c as TextBox;
                ComboBox cb = c as ComboBox;
                Button bt = c as Button;
                Label lb = c as Label;
                if (tb != null)
                {
                    tb.BackColor = palette.Surface;
                    tb.ForeColor = palette.TextMain;
                }
                else if (cb != null)
                {
                    cb.BackColor = palette.Surface;
                    cb.ForeColor = palette.TextMain;
                }
                else if (bt != null)
                {
                    bool primary = bt == searchButton;
                    bt.BackColor = primary ? palette.Accent : palette.SurfaceHover;
                    bt.ForeColor = primary ? palette.PlayIcon : palette.TextMain;
                    bt.FlatAppearance.BorderColor = primary ? palette.Accent : palette.Border;
                    bt.FlatAppearance.MouseOverBackColor = primary ? palette.AccentHover : palette.ButtonHover;
                    bt.FlatAppearance.MouseDownBackColor = primary ? palette.AccentHover : palette.ButtonHover;
                }
                else if (lb != null && lb != statusLabel)
                {
                    lb.ForeColor = palette.TextMain;
                }
            }

            statusLabel.ForeColor = palette.TextSub;
            hintLabel.ForeColor = palette.TextSub;
            Invalidate();
        }

        /// <summary>对齐到悬浮窗上方，空间不足时改到下方。</summary>
        public void AlignTo(FlyoutForm owner)
        {
            if (owner == null || owner.IsDisposed) return;
            Rectangle ob = owner.Bounds;
            Rectangle wa = Screen.FromRectangle(ob).WorkingArea;

            int x = ob.Left + (ob.Width - Width) / 2;
            int y = ob.Top - Height - 10;
            if (y < wa.Top + 4) y = ob.Bottom + 10;
            if (y + Height > wa.Bottom - 4) y = wa.Bottom - Height - 4;
            if (y < wa.Top + 4) y = wa.Top + 4;
            if (x < wa.Left + 4) x = wa.Left + 4;
            if (x + Width > wa.Right - 4) x = wa.Right - Width - 4;

            Location = new Point(x, y);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape)
            {
                Hide();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            using (LinearGradientBrush bg = new LinearGradientBrush(
                ClientRectangle, palette.BgTop, palette.BgBottom, LinearGradientMode.Vertical))
            {
                g.FillRectangle(bg, ClientRectangle);
            }

            using (Pen pen = new Pen(palette.Border))
            {
                g.DrawLine(pen, 18, 120, ClientSize.Width - 18, 120);
            }

            using (GraphicsPath path = Rounded(new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), 12f))
            using (Pen pen = new Pen(palette.Border))
            {
                g.DrawPath(pen, path);
            }

            TextRenderer.DrawText(g, "搜索音乐", titleFont,
                new Rectangle(18, 8, 300, 24), palette.TextMain,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            TextRenderer.DrawText(g, "歌单", uiFont,
                new Rectangle(18, 129, 40, 18), palette.TextMain,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        }

        private void ApplyRoundedRegion()
        {
            using (GraphicsPath path = Rounded(new Rectangle(0, 0, Width, Height), 12f))
            {
                Region = new Region(path);
            }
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

        // ---------------- 操作 ----------------

        private void DoSearch(bool play)
        {
            string keywords = keywordBox.Text.Trim();
            if (keywords.Length == 0)
            {
                SetStatus("请输入搜索关键词");
                keywordBox.Focus();
                return;
            }

            if (play)
            {
                Run(LxScheme.SearchPlay(keywords), "已请求播放：" + keywords);
                return;
            }

            Run(LxScheme.Search(keywords, SelectedSource(sourceBox)),
                "已在洛雪音乐中搜索：" + keywords);
        }

        private void DoSonglist(bool play)
        {
            string id = listBox.Text.Trim();
            if (id.Length == 0)
            {
                SetStatus("请输入歌单 ID 或链接");
                listBox.Focus();
                return;
            }

            string source = SelectedSource(listSourceBox);
            if (!play)
            {
                Run(LxScheme.OpenSonglist(string.IsNullOrEmpty(source) ? "kw" : source, id),
                    "已打开歌单");
                return;
            }

            Run(LxScheme.PlaySonglist(string.IsNullOrEmpty(source) ? "kw" : source, id, 0),
                "已开始播放歌单");
        }

        private void Run(string url, string okText)
        {
            string error;
            if (LxScheme.TryOpen(url, out error))
            {
                SetStatus(okText);
                Hide();
            }
            else
            {
                SetStatus(error + "（请确认已安装洛雪音乐并注册 lxmusic 协议）");
            }
        }

        private void SetStatus(string text)
        {
            statusLabel.Text = text;
        }

        private static string SelectedSource(ComboBox box)
        {
            int i = box.SelectedIndex;
            if (i < 0 || i >= SourceKeys.Length) return "";
            return SourceKeys[i];
        }

        // ---------------- 控件创建 ----------------

        private TextBox MakeInput(int x, int y, int w, int h)
        {
            TextBox box = new TextBox();
            box.BorderStyle = BorderStyle.FixedSingle;
            box.Font = uiFont;
            box.Bounds = new Rectangle(x, y + 3, w, 24);
            box.BackColor = palette.Surface;
            box.ForeColor = palette.TextMain;
            Controls.Add(box);
            return box;
        }

        private ComboBox MakeCombo(int x, int y, int w, int h)
        {
            ComboBox box = new ComboBox();
            box.DropDownStyle = ComboBoxStyle.DropDownList;
            box.FlatStyle = FlatStyle.Flat;
            box.Font = uiFont;
            box.Bounds = new Rectangle(x, y + 3, w, 24);
            box.BackColor = palette.Surface;
            box.ForeColor = palette.TextMain;
            box.Items.AddRange(SourceNames);
            box.SelectedIndex = 0;
            Controls.Add(box);
            return box;
        }

        private Button MakeButton(string text, int x, int y, int w, int h, bool primary)
        {
            Button button = new Button();
            button.Text = text;
            button.Font = uiFont;
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderSize = 1;
            button.Bounds = new Rectangle(x, y, w, h);
            button.BackColor = primary ? palette.Accent : palette.SurfaceHover;
            button.ForeColor = primary ? palette.PlayIcon : palette.TextMain;
            button.FlatAppearance.BorderColor = primary ? palette.Accent : palette.Border;
            button.FlatAppearance.MouseOverBackColor = primary ? palette.AccentHover : palette.ButtonHover;
            button.FlatAppearance.MouseDownBackColor = primary ? palette.AccentHover : palette.ButtonHover;
            Controls.Add(button);
            return button;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                titleFont.Dispose();
                uiFont.Dispose();
                symbolFont.Dispose();
            }
            base.Dispose(disposing);
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);
    }
}
