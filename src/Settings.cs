using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace LxFluentBar
{
    /// <summary>用户配置：悬浮窗 / 音乐条 / 主题与 API。</summary>
    public class AppSettings
    {
        public const string DefaultApiUrl = "http://127.0.0.1:23330";

        // 悬浮窗
        public bool FlyoutEnabled = true;
        public bool FlyoutArt = true;
        public bool FlyoutTitle = true;
        public bool FlyoutLyric = true;
        public bool FlyoutProgress = true;
        public bool FlyoutControls = true;
        public int FlyoutWidth = 0;   // 0 = 默认 430
        public int FlyoutHeight = 0;  // 0 = 默认 204

        // 音乐条
        public bool BarEnabled = true;
        public bool BarBackground = false;
        public bool BarArt = true;
        public bool BarTitle = true;
        public bool BarLyric = true;
        public bool BarVisualizer = true;
        public bool BarVisualizerRealtime = true;
        public bool BarProgress = true;
        public bool BarControls = true;
        public int BarWidth = 0;      // 0 = 默认 430
        public string BarPosition = "left"; // left / center / right
        public bool BarDraggable = false;   // 允许拖动音乐条到任意位置
        public int BarX = -1;               // 拖动后的屏幕坐标，-1 = 未设置
        public int BarY = -1;
        public int BarOffsetX = 0;          // 锚定模式下水平平移（px），负数左移、正数右移
        public bool FlyoutFollowBar = false; // 悬浮窗跟随音乐条位置

        // 更多自定义
        public string Position = "bottomLeft"; // topLeft/topCenter/topRight/bottomLeft/bottomCenter/bottomRight
        public string ColorMode = "system";    // system / custom
        public string CustomColor = "#0078D4";
        public string ThemeMode = "system";    // system / dark / light
        public string ApiBaseUrl = DefaultApiUrl;
        public int ZoomPercent = 100;          // 50 - 200
        public int FontSize = 12;              // 8 - 24

        // 歌词效果
        public bool LyricScroll = true;        // 长歌词横向滚动
        public bool LyricKaraoke = true;       // 卡拉 OK 式逐字高亮
        public bool FlyoutLyricSlide = true;   // 悬浮窗歌词上下滑动动画
        public double LyricOffset = 0;         // 歌词偏移（秒），正数延后、负数提前

        public static string FilePath
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "LxMusicFlyout", "settings.json");
            }
        }

        public AppSettings Clone()
        {
            AppSettings s = new AppSettings();
            s.FlyoutEnabled = FlyoutEnabled;
            s.FlyoutArt = FlyoutArt;
            s.FlyoutTitle = FlyoutTitle;
            s.FlyoutLyric = FlyoutLyric;
            s.FlyoutProgress = FlyoutProgress;
            s.FlyoutControls = FlyoutControls;
            s.FlyoutWidth = FlyoutWidth;
            s.FlyoutHeight = FlyoutHeight;
            s.BarEnabled = BarEnabled;
            s.BarBackground = BarBackground;
            s.BarArt = BarArt;
            s.BarTitle = BarTitle;
            s.BarLyric = BarLyric;
            s.BarVisualizer = BarVisualizer;
            s.BarVisualizerRealtime = BarVisualizerRealtime;
            s.BarProgress = BarProgress;
            s.BarControls = BarControls;
            s.BarWidth = BarWidth;
            s.BarPosition = BarPosition;
            s.BarDraggable = BarDraggable;
            s.BarX = BarX;
            s.BarY = BarY;
            s.BarOffsetX = BarOffsetX;
            s.FlyoutFollowBar = FlyoutFollowBar;
            s.Position = Position;
            s.ColorMode = ColorMode;
            s.CustomColor = CustomColor;
            s.ThemeMode = ThemeMode;
            s.ApiBaseUrl = ApiBaseUrl;
            s.ZoomPercent = ZoomPercent;
            s.FontSize = FontSize;
            s.LyricScroll = LyricScroll;
            s.LyricKaraoke = LyricKaraoke;
            s.FlyoutLyricSlide = FlyoutLyricSlide;
            s.LyricOffset = LyricOffset;
            return s;
        }

        public static AppSettings Load()
        {
            try
            {
                string path = FilePath;
                if (!File.Exists(path)) return new AppSettings();

                string json = File.ReadAllText(path, Encoding.UTF8);
                if (string.IsNullOrEmpty(json)) return new AppSettings();

                JavaScriptSerializer serializer = new JavaScriptSerializer();
                AppSettings s = serializer.Deserialize<AppSettings>(json);
                if (s == null) return new AppSettings();
                s.Normalize();
                return s;
            }
            catch
            {
                return new AppSettings();
            }
        }

        public void Save()
        {
            try
            {
                string path = FilePath;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                File.WriteAllText(path, serializer.Serialize(this), Encoding.UTF8);
            }
            catch { }
        }

        /// <summary>容错：补空值、纠正越界数值。</summary>
        public void Normalize()
        {
            if (FlyoutWidth < 0) FlyoutWidth = 0;
            if (FlyoutHeight < 0) FlyoutHeight = 0;
            if (BarWidth < 0) BarWidth = 0;
            if (BarOffsetX < -4000) BarOffsetX = -4000;
            if (BarOffsetX > 4000) BarOffsetX = 4000;
            if (ZoomPercent < 50) ZoomPercent = 50;
            if (ZoomPercent > 200) ZoomPercent = 200;
            if (FontSize < 8) FontSize = 8;
            if (FontSize > 24) FontSize = 24;
            if (LyricOffset < -5) LyricOffset = -5;
            if (LyricOffset > 5) LyricOffset = 5;

            if (string.IsNullOrEmpty(Position)) Position = "bottomLeft";
            if (string.IsNullOrEmpty(BarPosition)) BarPosition = "left";
            if (string.IsNullOrEmpty(ColorMode)) ColorMode = "system";
            if (string.IsNullOrEmpty(ThemeMode)) ThemeMode = "system";
            if (string.IsNullOrEmpty(CustomColor)) CustomColor = "#0078D4";
            if (string.IsNullOrEmpty(ApiBaseUrl)) ApiBaseUrl = DefaultApiUrl;
            else ApiBaseUrl = ApiBaseUrl.Trim().TrimEnd('/');
        }

        /// <summary>整体缩放系数（0.5 - 2.0）。</summary>
        public float Zoom()
        {
            int p = ZoomPercent;
            if (p < 50) p = 50;
            if (p > 200) p = 200;
            return p / 100f;
        }

        /// <summary>字体大小相对默认 12pt 的偏移。</summary>
        public int FontDelta()
        {
            int f = FontSize;
            if (f < 8) f = 8;
            if (f > 24) f = 24;
            return f - 12;
        }

        /// <summary>自定义强调色；“跟随系统”时返回 Empty。</summary>
        public Color AccentOverrideColor()
        {
            if (!string.Equals(ColorMode, "custom", StringComparison.OrdinalIgnoreCase))
                return Color.Empty;

            string hex = (CustomColor ?? "").Trim();
            if (hex.StartsWith("#", StringComparison.Ordinal)) hex = hex.Substring(1);
            if (hex.Length != 6) return Color.Empty;

            int v;
            if (!int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v))
                return Color.Empty;
            return Color.FromArgb((v >> 16) & 0xFF, (v >> 8) & 0xFF, v & 0xFF);
        }
    }
}
