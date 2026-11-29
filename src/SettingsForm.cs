using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace LxFluentBar
{
    /// <summary>托盘“设置…”打开的配置窗口，改动实时预览，确定后才保存。</summary>
    public class SettingsForm : Form
    {
        private readonly AppSettings settings;
        private Panel content;

        private CheckBox flyoutEnable;
        private CheckBox flyoutArt;
        private CheckBox flyoutTitle;
        private CheckBox flyoutLyric;
        private CheckBox flyoutProgress;
        private CheckBox flyoutControls;
        private NumericUpDown flyoutWidth;
        private NumericUpDown flyoutHeight;
        private RadioButton posTopLeft;
        private RadioButton posTopCenter;
        private RadioButton posTopRight;
        private RadioButton posBottomLeft;
        private RadioButton posBottomCenter;
        private RadioButton posBottomRight;

        private CheckBox barEnable;
        private CheckBox barBackground;
        private CheckBox barArt;
        private CheckBox barTitle;
        private CheckBox barLyric;
        private CheckBox barVisualizer;
        private CheckBox barRealtime;
        private CheckBox barProgress;
        private CheckBox barControls;
        private NumericUpDown barWidth;
        private RadioButton barPosLeft;
        private RadioButton barPosCenter;
        private RadioButton barPosRight;
        private CheckBox barDraggable;
        private NumericUpDown barOffsetX;
        private CheckBox barFollow;

        private RadioButton colorSystem;
        private RadioButton colorCustom;
        private TextBox colorText;

        private RadioButton themeSystem;
        private RadioButton themeDark;
        private RadioButton themeLight;

        private TextBox apiText;

        private Label zoomValue;
        private Label fontValue;
        private int zoomPercent;
        private int fontSize;

        private CheckBox lyricScroll;
        private CheckBox lyricKaraoke;
        private CheckBox lyricSlide;
        private Label offsetValue;
        private double lyricOffset;

        /// <summary>任何改动后触发，用于实时预览（此时尚未保存）。</summary>
        public event EventHandler PreviewChanged;

        /// <summary>当前界面上的配置（预览时也用它）。</summary>
        public AppSettings Settings
        {
            get { return settings; }
        }

        public SettingsForm(AppSettings source)
        {
            settings = (source ?? new AppSettings()).Clone();
            settings.Normalize();

            Text = "设置 - 洛雪音乐控制条";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = true;
            StartPosition = FormStartPosition.CenterScreen;
            try
            {
                Icon appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (appIcon != null) Icon = appIcon;
            }
            catch { }
            ClientSize = new Size(520, 700);
            BackColor = Color.FromArgb(247, 247, 250);
            Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Regular, GraphicsUnit.Point);

            content = new Panel();
            content.Dock = DockStyle.Fill;
            content.AutoScroll = true;
            content.AutoScrollMinSize = new Size(0, 1152);
            content.BackColor = BackColor;

            Panel bottom = new Panel();
            bottom.Dock = DockStyle.Bottom;
            bottom.Height = 54;
            bottom.BackColor = Color.FromArgb(238, 238, 242);

            Controls.Add(content);
            Controls.Add(bottom);

            BuildFlyoutGroup(content);
            BuildBarGroup(content);
            BuildMoreGroup(content);
            BuildLyricGroup(content);

            Button reset = new Button();
            reset.Text = "恢复默认";
            reset.SetBounds(12, 12, 96, 30);
            reset.Click += delegate { LoadControls(new AppSettings()); RaisePreview(); };
            bottom.Controls.Add(reset);

            Button cancel = new Button();
            cancel.Text = "取消";
            cancel.SetBounds(332, 12, 80, 30);
            cancel.DialogResult = DialogResult.Cancel;
            bottom.Controls.Add(cancel);

            Button ok = new Button();
            ok.Text = "确定";
            ok.SetBounds(420, 12, 88, 30);
            ok.Click += delegate { OnOk(); };
            bottom.Controls.Add(ok);

            AcceptButton = ok;
            CancelButton = cancel;

            LoadControls(settings);
            WirePreview(this);

            Shown += delegate
            {
                ActiveControl = flyoutEnable;
                content.AutoScrollPosition = new Point(0, 0);
                BeginInvoke((Action)delegate { content.AutoScrollPosition = new Point(0, 0); });
            };
        }

        // ---------------- 分组布局 ----------------

        private void BuildFlyoutGroup(Panel parent)
        {
            GroupBox group = NewGroup("悬浮窗", 8, 292);
            parent.Controls.Add(group);

            flyoutEnable = Check("启用悬浮窗", 12, 22);
            flyoutArt = Check("启用封面", 30, 48);
            flyoutTitle = Check("启用歌曲名", 30, 72);
            flyoutLyric = Check("启用歌词", 30, 96);
            flyoutProgress = Check("启用进度条", 30, 120);
            flyoutControls = Check("启用控制栏", 30, 144);

            group.Controls.Add(flyoutEnable);
            group.Controls.Add(flyoutArt);
            group.Controls.Add(flyoutTitle);
            group.Controls.Add(flyoutLyric);
            group.Controls.Add(flyoutProgress);
            group.Controls.Add(flyoutControls);

            group.Controls.Add(LabelAt("宽度", 30, 176));
            flyoutWidth = Num(74, 172);
            group.Controls.Add(flyoutWidth);
            group.Controls.Add(LabelAt("px", 148, 176));

            group.Controls.Add(LabelAt("高度", 196, 176));
            flyoutHeight = Num(240, 172);
            group.Controls.Add(flyoutHeight);
            group.Controls.Add(LabelAt("px", 314, 176));
            group.Controls.Add(LabelAt("0 = 默认", 348, 176));

            group.Controls.Add(LabelAt("显示位置", 12, 208));
            Panel posPanel = new Panel();
            posPanel.SetBounds(24, 226, 320, 50);
            group.Controls.Add(posPanel);
            posTopLeft = Radio("左上", 6, 4);
            posTopCenter = Radio("中上", 96, 4);
            posTopRight = Radio("右上", 186, 4);
            posBottomLeft = Radio("左下", 6, 28);
            posBottomCenter = Radio("中下", 96, 28);
            posBottomRight = Radio("右下", 186, 28);
            posPanel.Controls.Add(posTopLeft);
            posPanel.Controls.Add(posTopCenter);
            posPanel.Controls.Add(posTopRight);
            posPanel.Controls.Add(posBottomLeft);
            posPanel.Controls.Add(posBottomCenter);
            posPanel.Controls.Add(posBottomRight);

            flyoutEnable.CheckedChanged += delegate { UpdateEnableStates(); };
        }

        private void BuildBarGroup(Panel parent)
        {
            GroupBox group = NewGroup("音乐条", 308, 404);
            parent.Controls.Add(group);

            barEnable = Check("启用音乐条", 12, 22);
            barBackground = Check("启用背景", 30, 48);
            barArt = Check("启用封面", 30, 72);
            barTitle = Check("启用歌曲名", 30, 96);
            barLyric = Check("启用歌词", 30, 120);
            barVisualizer = Check("启用音频可视化", 30, 144);
            barRealtime = Check("实时", 176, 144);
            barProgress = Check("启用进度条", 30, 168);
            barControls = Check("启用控制栏", 30, 192);

            group.Controls.Add(barEnable);
            group.Controls.Add(barBackground);
            group.Controls.Add(barArt);
            group.Controls.Add(barTitle);
            group.Controls.Add(barLyric);
            group.Controls.Add(barVisualizer);
            group.Controls.Add(barRealtime);
            group.Controls.Add(barProgress);
            group.Controls.Add(barControls);

            group.Controls.Add(LabelAt("宽度", 30, 222));
            barWidth = Num(74, 218);
            group.Controls.Add(barWidth);
            group.Controls.Add(LabelAt("px", 148, 222));
            group.Controls.Add(LabelAt("0 = 默认", 180, 222));

            group.Controls.Add(LabelAt("位置", 12, 254));
            Panel barPosPanel = new Panel();
            barPosPanel.SetBounds(24, 272, 320, 30);
            group.Controls.Add(barPosPanel);
            barPosLeft = Radio("左侧", 6, 4);
            barPosCenter = Radio("居中", 96, 4);
            barPosRight = Radio("右侧", 186, 4);
            barPosPanel.Controls.Add(barPosLeft);
            barPosPanel.Controls.Add(barPosCenter);
            barPosPanel.Controls.Add(barPosRight);

            barDraggable = Check("允许拖动（自由摆放，关闭后自动回到上方位置）", 30, 306);
            group.Controls.Add(barDraggable);

            group.Controls.Add(LabelAt("平移", 30, 336));
            barOffsetX = new NumericUpDown();
            barOffsetX.SetBounds(74, 332, 70, 24);
            barOffsetX.Minimum = -4000;
            barOffsetX.Maximum = 4000;
            group.Controls.Add(barOffsetX);
            group.Controls.Add(LabelAt("px", 148, 336));
            group.Controls.Add(LabelAt("负数左移 / 正数右移", 180, 336));

            barFollow = Check("悬浮窗跟随音乐条位置", 30, 362);
            group.Controls.Add(barFollow);

            barEnable.CheckedChanged += delegate { UpdateEnableStates(); };
            barVisualizer.CheckedChanged += delegate { UpdateEnableStates(); };
        }

        private void BuildMoreGroup(Panel parent)
        {
            GroupBox group = NewGroup("更多自定义", 720, 278);
            parent.Controls.Add(group);

            group.Controls.Add(LabelAt("颜色设置", 12, 22));
            // 每组单选项放进独立容器，避免三个设置项互相取消选中
            Panel colorPanel = new Panel();
            colorPanel.SetBounds(24, 40, 400, 52);
            group.Controls.Add(colorPanel);
            colorSystem = Radio("跟随系统", 6, 4);
            colorCustom = Radio("自定义", 6, 28);
            colorText = new TextBox();
            colorText.SetBounds(126, 27, 105, 24);
            colorText.MaxLength = 7;
            colorPanel.Controls.Add(colorSystem);
            colorPanel.Controls.Add(colorCustom);
            colorPanel.Controls.Add(colorText);

            group.Controls.Add(LabelAt("主题设置", 12, 102));
            Panel themePanel = new Panel();
            themePanel.SetBounds(24, 120, 320, 30);
            group.Controls.Add(themePanel);
            themeSystem = Radio("跟随系统", 6, 4);
            themeDark = Radio("黑色", 96, 4);
            themeLight = Radio("白色", 186, 4);
            themePanel.Controls.Add(themeSystem);
            themePanel.Controls.Add(themeDark);
            themePanel.Controls.Add(themeLight);

            group.Controls.Add(LabelAt("洛雪 API 地址", 12, 158));
            apiText = new TextBox();
            apiText.SetBounds(30, 180, 430, 24);
            group.Controls.Add(apiText);

            group.Controls.Add(LabelAt("整体缩放", 12, 216));
            Button zoomMinus = StepButton("-0.1x", 24, 234, 50);
            Button zoomPlus = StepButton("+0.1x", 162, 234, 50);
            zoomValue = ValueBox("1.00x", 80, 234, 76);
            group.Controls.Add(zoomMinus);
            group.Controls.Add(zoomValue);
            group.Controls.Add(zoomPlus);
            zoomMinus.Click += delegate { SetZoom(zoomPercent - 10); };
            zoomPlus.Click += delegate { SetZoom(zoomPercent + 10); };

            group.Controls.Add(LabelAt("字体大小", 208, 216));
            Button fontMinus = StepButton("-1", 208, 234, 44);
            Button fontPlus = StepButton("+1", 340, 234, 44);
            fontValue = ValueBox("12", 258, 234, 76);
            group.Controls.Add(fontMinus);
            group.Controls.Add(fontValue);
            group.Controls.Add(fontPlus);
            fontMinus.Click += delegate { SetFontSize(fontSize - 1); };
            fontPlus.Click += delegate { SetFontSize(fontSize + 1); };

            colorSystem.CheckedChanged += delegate { UpdateEnableStates(); };
            colorCustom.CheckedChanged += delegate { UpdateEnableStates(); };
        }

        private void BuildLyricGroup(Panel parent)
        {
            GroupBox group = NewGroup("歌词", 1006, 136);
            parent.Controls.Add(group);

            lyricScroll = Check("滚动显示（长歌词横向滚动）", 12, 20);
            lyricKaraoke = Check("卡拉 OK 式高亮（逐字填充）", 12, 46);
            lyricSlide = Check("上下滑动动画（仅悬浮窗）", 12, 72);
            group.Controls.Add(lyricScroll);
            group.Controls.Add(lyricKaraoke);
            group.Controls.Add(lyricSlide);

            group.Controls.Add(LabelAt("歌词偏移", 12, 100));
            Button offsetMinus = StepButton("-0.1s", 84, 96, 50);
            offsetValue = ValueBox("0.0s", 140, 96, 76);
            Button offsetPlus = StepButton("+0.1s", 222, 96, 50);
            group.Controls.Add(offsetMinus);
            group.Controls.Add(offsetValue);
            group.Controls.Add(offsetPlus);
            group.Controls.Add(LabelAt("正数延后、负数提前", 284, 100));
            offsetMinus.Click += delegate { SetOffset(lyricOffset - 0.1); };
            offsetPlus.Click += delegate { SetOffset(lyricOffset + 0.1); };
        }

        private static GroupBox NewGroup(string title, int top, int height)
        {
            GroupBox group = new GroupBox();
            group.Text = title;
            group.SetBounds(10, top, 480, height);
            return group;
        }

        private static CheckBox Check(string text, int x, int y)
        {
            CheckBox c = new CheckBox();
            c.Text = text;
            c.AutoSize = true;
            c.Location = new Point(x, y);
            return c;
        }

        private static RadioButton Radio(string text, int x, int y)
        {
            RadioButton r = new RadioButton();
            r.Text = text;
            r.AutoSize = true;
            r.Location = new Point(x, y);
            return r;
        }

        private static Label LabelAt(string text, int x, int y)
        {
            Label label = new Label();
            label.Text = text;
            label.AutoSize = true;
            label.Location = new Point(x, y);
            return label;
        }

        private static NumericUpDown Num(int x, int y)
        {
            NumericUpDown n = new NumericUpDown();
            n.SetBounds(x, y, 70, 24);
            n.Minimum = 0;
            n.Maximum = 2000;
            return n;
        }

        private static Button StepButton(string text, int x, int y, int width)
        {
            Button b = new Button();
            b.Text = text;
            b.SetBounds(x, y, width, 24);
            return b;
        }

        private static Label ValueBox(string text, int x, int y, int width)
        {
            Label l = new Label();
            l.Text = text;
            l.SetBounds(x, y, width, 24);
            l.TextAlign = ContentAlignment.MiddleCenter;
            l.BorderStyle = BorderStyle.FixedSingle;
            l.BackColor = Color.White;
            return l;
        }

        // ---------------- 读写配置 ----------------

        private void LoadControls(AppSettings s)
        {
            flyoutEnable.Checked = s.FlyoutEnabled;
            flyoutArt.Checked = s.FlyoutArt;
            flyoutTitle.Checked = s.FlyoutTitle;
            flyoutLyric.Checked = s.FlyoutLyric;
            flyoutProgress.Checked = s.FlyoutProgress;
            flyoutControls.Checked = s.FlyoutControls;
            flyoutWidth.Value = Clamp(s.FlyoutWidth, flyoutWidth);
            flyoutHeight.Value = Clamp(s.FlyoutHeight, flyoutHeight);

            barEnable.Checked = s.BarEnabled;
            barBackground.Checked = s.BarBackground;
            barArt.Checked = s.BarArt;
            barTitle.Checked = s.BarTitle;
            barLyric.Checked = s.BarLyric;
            barVisualizer.Checked = s.BarVisualizer;
            barRealtime.Checked = s.BarVisualizerRealtime;
            barProgress.Checked = s.BarProgress;
            barControls.Checked = s.BarControls;
            barWidth.Value = Clamp(s.BarWidth, barWidth);
            barDraggable.Checked = s.BarDraggable;
            barOffsetX.Value = Clamp(s.BarOffsetX, barOffsetX);
            barFollow.Checked = s.FlyoutFollowBar;

            switch (s.Position)
            {
                case "topLeft": posTopLeft.Checked = true; break;
                case "topCenter": posTopCenter.Checked = true; break;
                case "topRight": posTopRight.Checked = true; break;
                case "bottomCenter": posBottomCenter.Checked = true; break;
                case "bottomRight": posBottomRight.Checked = true; break;
                default: posBottomLeft.Checked = true; break;
            }

            switch (s.BarPosition)
            {
                case "center": barPosCenter.Checked = true; break;
                case "right": barPosRight.Checked = true; break;
                default: barPosLeft.Checked = true; break;
            }

            bool custom = string.Equals(s.ColorMode, "custom", StringComparison.OrdinalIgnoreCase);
            colorCustom.Checked = custom;
            colorSystem.Checked = !custom;
            colorText.Text = string.IsNullOrEmpty(s.CustomColor) ? "#0078D4" : s.CustomColor;

            if (string.Equals(s.ThemeMode, "dark", StringComparison.OrdinalIgnoreCase)) themeDark.Checked = true;
            else if (string.Equals(s.ThemeMode, "light", StringComparison.OrdinalIgnoreCase)) themeLight.Checked = true;
            else themeSystem.Checked = true;

            apiText.Text = string.IsNullOrEmpty(s.ApiBaseUrl) ? AppSettings.DefaultApiUrl : s.ApiBaseUrl;

            lyricScroll.Checked = s.LyricScroll;
            lyricKaraoke.Checked = s.LyricKaraoke;
            lyricSlide.Checked = s.FlyoutLyricSlide;

            lyricOffset = s.LyricOffset;
            if (lyricOffset < -5) lyricOffset = -5;
            if (lyricOffset > 5) lyricOffset = 5;
            UpdateOffsetLabel();

            zoomPercent = s.ZoomPercent;
            if (zoomPercent < 50) zoomPercent = 50;
            if (zoomPercent > 200) zoomPercent = 200;
            UpdateZoomLabel();

            fontSize = s.FontSize;
            if (fontSize < 8) fontSize = 8;
            if (fontSize > 24) fontSize = 24;
            UpdateFontLabel();

            UpdateEnableStates();
        }

        private static decimal Clamp(int value, NumericUpDown box)
        {
            decimal v = value;
            if (v < box.Minimum) v = box.Minimum;
            if (v > box.Maximum) v = box.Maximum;
            return v;
        }

        private void SetZoom(int percent)
        {
            zoomPercent = Math.Max(50, Math.Min(200, percent));
            UpdateZoomLabel();
            RaisePreview();
        }

        private void SetFontSize(int size)
        {
            fontSize = Math.Max(8, Math.Min(24, size));
            UpdateFontLabel();
            RaisePreview();
        }

        private void SetOffset(double seconds)
        {
            lyricOffset = Math.Max(-5, Math.Min(5, seconds));
            lyricOffset = Math.Round(lyricOffset, 1);
            UpdateOffsetLabel();
            RaisePreview();
        }

        private void UpdateOffsetLabel()
        {
            offsetValue.Text = lyricOffset.ToString("0.0", CultureInfo.InvariantCulture) + "s";
        }

        private void UpdateZoomLabel()
        {
            zoomValue.Text = (zoomPercent / 100f).ToString("0.00", CultureInfo.InvariantCulture) + "x";
        }

        private void UpdateFontLabel()
        {
            fontValue.Text = fontSize.ToString(CultureInfo.InvariantCulture);
        }

        private void UpdateEnableStates()
        {
            bool f = flyoutEnable.Checked;
            flyoutArt.Enabled = f;
            flyoutTitle.Enabled = f;
            flyoutLyric.Enabled = f;
            flyoutProgress.Enabled = f;
            flyoutControls.Enabled = f;
            flyoutWidth.Enabled = f;
            flyoutHeight.Enabled = f;
            posTopLeft.Enabled = f;
            posTopCenter.Enabled = f;
            posTopRight.Enabled = f;
            posBottomLeft.Enabled = f;
            posBottomCenter.Enabled = f;
            posBottomRight.Enabled = f;

            bool b = barEnable.Checked;
            barBackground.Enabled = b;
            barArt.Enabled = b;
            barTitle.Enabled = b;
            barLyric.Enabled = b;
            barVisualizer.Enabled = b;
            barRealtime.Enabled = b && barVisualizer.Checked;
            barProgress.Enabled = b;
            barControls.Enabled = b;
            barWidth.Enabled = b;
            barDraggable.Enabled = b;
            barOffsetX.Enabled = b;
            barFollow.Enabled = b;
            barPosLeft.Enabled = b;
            barPosCenter.Enabled = b;
            barPosRight.Enabled = b;

            colorText.Enabled = colorCustom.Checked;
        }

        /// <summary>把界面上的开关同步到 settings（预览时不提交 API 地址，避免频繁重连）。</summary>
        private void SyncFromControls(bool commitApi)
        {
            settings.FlyoutEnabled = flyoutEnable.Checked;
            settings.FlyoutArt = flyoutArt.Checked;
            settings.FlyoutTitle = flyoutTitle.Checked;
            settings.FlyoutLyric = flyoutLyric.Checked;
            settings.FlyoutProgress = flyoutProgress.Checked;
            settings.FlyoutControls = flyoutControls.Checked;
            settings.FlyoutWidth = (int)flyoutWidth.Value;
            settings.FlyoutHeight = (int)flyoutHeight.Value;

            settings.BarEnabled = barEnable.Checked;
            settings.BarBackground = barBackground.Checked;
            settings.BarArt = barArt.Checked;
            settings.BarTitle = barTitle.Checked;
            settings.BarLyric = barLyric.Checked;
            settings.BarVisualizer = barVisualizer.Checked;
            settings.BarVisualizerRealtime = barRealtime.Checked;
            settings.BarProgress = barProgress.Checked;
            settings.BarControls = barControls.Checked;
            settings.BarWidth = (int)barWidth.Value;
            settings.BarDraggable = barDraggable.Checked;
            settings.BarOffsetX = (int)barOffsetX.Value;
            settings.FlyoutFollowBar = barFollow.Checked;

            if (posTopLeft.Checked) settings.Position = "topLeft";
            else if (posTopCenter.Checked) settings.Position = "topCenter";
            else if (posTopRight.Checked) settings.Position = "topRight";
            else if (posBottomCenter.Checked) settings.Position = "bottomCenter";
            else if (posBottomRight.Checked) settings.Position = "bottomRight";
            else settings.Position = "bottomLeft";

            if (barPosCenter.Checked) settings.BarPosition = "center";
            else if (barPosRight.Checked) settings.BarPosition = "right";
            else settings.BarPosition = "left";

            if (colorCustom.Checked)
            {
                Color parsed;
                if (TryParseColor(colorText.Text, out parsed))
                    settings.CustomColor = ToHex(parsed);
            }
            settings.ColorMode = colorCustom.Checked ? "custom" : "system";

            if (themeDark.Checked) settings.ThemeMode = "dark";
            else if (themeLight.Checked) settings.ThemeMode = "light";
            else settings.ThemeMode = "system";

            settings.ZoomPercent = zoomPercent;
            settings.FontSize = fontSize;
            settings.LyricScroll = lyricScroll.Checked;
            settings.LyricKaraoke = lyricKaraoke.Checked;
            settings.FlyoutLyricSlide = lyricSlide.Checked;
            settings.LyricOffset = lyricOffset;

            if (commitApi) settings.ApiBaseUrl = NormalizeApi(apiText.Text);
        }

        private void RaisePreview()
        {
            SyncFromControls(false);
            EventHandler handler = PreviewChanged;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        private void WirePreview(Control parent)
        {
            foreach (Control c in parent.Controls)
            {
                CheckBox check = c as CheckBox;
                if (check != null) check.CheckedChanged += OnAnyChanged;

                RadioButton radio = c as RadioButton;
                if (radio != null) radio.CheckedChanged += OnAnyChanged;

                NumericUpDown num = c as NumericUpDown;
                if (num != null) num.ValueChanged += OnAnyChanged;

                TextBox text = c as TextBox;
                if (text != null) text.TextChanged += OnAnyChanged;

                if (c.HasChildren) WirePreview(c);
            }
        }

        private void OnAnyChanged(object sender, EventArgs e)
        {
            RaisePreview();
        }

        private static bool TryParseColor(string input, out Color color)
        {
            color = Color.Empty;
            string hex = (input ?? "").Trim();
            if (hex.StartsWith("#", StringComparison.Ordinal)) hex = hex.Substring(1);
            if (hex.Length != 6) return false;

            int value;
            if (!int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value))
                return false;

            color = Color.FromArgb((value >> 16) & 0xFF, (value >> 8) & 0xFF, value & 0xFF);
            return true;
        }

        private static string ToHex(Color color)
        {
            return "#" + color.R.ToString("X2") + color.G.ToString("X2") + color.B.ToString("X2");
        }

        private static string NormalizeApi(string url)
        {
            string u = (url ?? "").Trim();
            if (u.Length == 0) u = AppSettings.DefaultApiUrl;
            if (!u.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !u.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                u = "http://" + u;
            return u.TrimEnd('/');
        }

        private void OnOk()
        {
            if (colorCustom.Checked)
            {
                Color parsed;
                if (!TryParseColor(colorText.Text, out parsed))
                {
                    MessageBox.Show(this, "请输入有效的颜色，例如 #0078D4。", "颜色格式错误",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    colorText.Focus();
                    colorText.SelectAll();
                    return;
                }
                settings.CustomColor = ToHex(parsed);
            }

            SyncFromControls(true);
            settings.Normalize();
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
