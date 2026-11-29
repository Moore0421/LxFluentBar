using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace LxFluentBar
{
    /// <summary>
    /// 深色 / 浅色两套配色。浅色跟随 Windows 任务栏主题（SystemUsesLightTheme）。
    /// </summary>
    public sealed class ThemePalette
    {
        public Color BgTop;
        public Color BgBottom;
        public Color Border;
        public Color Surface;
        public Color Accent;
        public Color AccentHover;
        public Color TextMain;
        public Color TextSub;
        public Color LyricDim;
        public Color Icon;
        public Color IconDisabled;
        public Color ButtonHover;
        public Color SurfaceHover;
        public Color TrackBg;
        public Color TrackDisabled;
        public Color Thumb;
        public Color HeartIdle;
        public Color HeartCollected;
        public Color ArtTop;
        public Color ArtBottom;
        public Color ArtNote;
        public Color ArtBorder;
        public Color PlayIcon;
        public Color TextShadow;

        public static readonly ThemePalette Dark = CreateDark();
        public static readonly ThemePalette Light = CreateLight();

        private static ThemePalette CreateDark()
        {
            ThemePalette p = new ThemePalette();
            p.BgTop = Color.FromArgb(41, 41, 47);
            p.BgBottom = Color.FromArgb(22, 22, 26);
            p.Border = Color.FromArgb(46, 255, 255, 255);
            p.Surface = Color.FromArgb(24, 24, 28);
            p.Accent = Color.FromArgb(96, 205, 255);
            p.AccentHover = Color.FromArgb(146, 226, 255);
            p.TextMain = Color.FromArgb(246, 246, 250);
            p.TextSub = Color.FromArgb(160, 160, 172);
            p.LyricDim = Color.FromArgb(188, 188, 200);
            p.Icon = Color.FromArgb(246, 246, 250);
            p.IconDisabled = Color.FromArgb(110, 110, 120);
            p.ButtonHover = Color.FromArgb(28, 255, 255, 255);
            p.SurfaceHover = Color.FromArgb(16, 255, 255, 255);
            p.TrackBg = Color.FromArgb(38, 255, 255, 255);
            p.TrackDisabled = Color.FromArgb(70, 255, 255, 255);
            p.Thumb = Color.White;
            p.HeartIdle = Color.FromArgb(190, 190, 200);
            p.HeartCollected = Color.FromArgb(255, 96, 132);
            p.ArtTop = Color.FromArgb(76, 76, 88);
            p.ArtBottom = Color.FromArgb(38, 38, 46);
            p.ArtNote = Color.FromArgb(150, 255, 255, 255);
            p.ArtBorder = Color.FromArgb(42, 255, 255, 255);
            p.PlayIcon = Color.FromArgb(12, 20, 26);
            p.TextShadow = Color.FromArgb(90, 0, 0, 0);
            return p;
        }

        private static ThemePalette CreateLight()
        {
            ThemePalette p = new ThemePalette();
            p.BgTop = Color.FromArgb(252, 252, 254);
            p.BgBottom = Color.FromArgb(234, 234, 240);
            p.Border = Color.FromArgb(38, 0, 0, 0);
            p.Surface = Color.FromArgb(244, 244, 248);
            p.Accent = Color.FromArgb(0, 120, 212);
            p.AccentHover = Color.FromArgb(0, 150, 228);
            p.TextMain = Color.FromArgb(28, 28, 34);
            p.TextSub = Color.FromArgb(108, 108, 120);
            p.LyricDim = Color.FromArgb(128, 128, 140);
            p.Icon = Color.FromArgb(40, 40, 48);
            p.IconDisabled = Color.FromArgb(155, 155, 165);
            p.ButtonHover = Color.FromArgb(20, 0, 0, 0);
            p.SurfaceHover = Color.FromArgb(12, 0, 0, 0);
            p.TrackBg = Color.FromArgb(36, 0, 0, 0);
            p.TrackDisabled = Color.FromArgb(80, 0, 0, 0);
            p.Thumb = Color.FromArgb(58, 58, 66);
            p.HeartIdle = Color.FromArgb(140, 140, 152);
            p.HeartCollected = Color.FromArgb(226, 62, 100);
            p.ArtTop = Color.FromArgb(226, 226, 234);
            p.ArtBottom = Color.FromArgb(200, 200, 212);
            p.ArtNote = Color.FromArgb(130, 120, 120, 132);
            p.ArtBorder = Color.FromArgb(30, 0, 0, 0);
            p.PlayIcon = Color.White;
            p.TextShadow = Color.FromArgb(130, 255, 255, 255);
            return p;
        }

        public static Color WithAlpha(Color color, int alpha)
        {
            return Color.FromArgb(alpha, color);
        }

        /// <summary>用系统重点色生成配色；accent 为空时沿用主题默认值。</summary>
        public static ThemePalette Create(bool light, Color accent)
        {
            ThemePalette p = light ? CreateLight() : CreateDark();
            if (accent.IsEmpty) return p;

            Color c = EnsureContrast(accent, light);
            p.Accent = c;
            p.AccentHover = light ? Blend(c, Color.Black, 0.16f) : Blend(c, Color.White, 0.38f);
            // 亮色重点色上用深色图标，深色重点色上用白色图标
            p.PlayIcon = Luminance(c) > 0.5f ? Color.FromArgb(18, 18, 22) : Color.White;
            return p;
        }

        // 过亮/过暗的重点色做轻微修正，保证文字和图标可读
        private static Color EnsureContrast(Color color, bool light)
        {
            float lum = Luminance(color);
            if (light && lum > 0.75f) return Blend(color, Color.Black, 0.30f);
            if (!light && lum < 0.40f) return Blend(color, Color.White, 0.30f);
            return color;
        }

        private static float Luminance(Color c)
        {
            return (0.2126f * c.R + 0.7152f * c.G + 0.0722f * c.B) / 255f;
        }

        private static Color Blend(Color a, Color b, float t)
        {
            return Color.FromArgb(
                (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t),
                (int)(a.B + (b.B - a.B) * t));
        }
    }

    /// <summary>读取 Windows 主题（任务栏使用浅色还是深色）。</summary>
    public static class AppTheme
    {
        /// <summary>主题覆盖：system / dark / light。</summary>
        public static string ThemeMode = "system";

        /// <summary>自定义强调色；Empty 表示跟随系统。</summary>
        public static Color AccentOverride = Color.Empty;

        /// <summary>读取 Windows 重点色（用户在设置里选择的强调色，ABGR 存储）。</summary>
        public static Color AccentColor()
        {
            if (!AccentOverride.IsEmpty) return AccentOverride;

            int abgr;
            // DWM\AccentColor 与资源管理器 AccentColorMenu 都是 ABGR
            if (TryReadInt(@"Software\Microsoft\Windows\DWM", "AccentColor", out abgr) ||
                TryReadInt(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent", "AccentColorMenu", out abgr))
            {
                return Color.FromArgb(abgr & 0xFF, (abgr >> 8) & 0xFF, (abgr >> 16) & 0xFF);
            }

            // 兜底：窗口边框色为 AARRGGBB
            int argb;
            if (TryReadInt(@"Software\Microsoft\Windows\DWM", "ColorizationColor", out argb))
                return Color.FromArgb((argb >> 16) & 0xFF, (argb >> 8) & 0xFF, argb & 0xFF);

            return Color.Empty;
        }

        private static bool TryReadInt(string subKey, string name, out int value)
        {
            value = 0;
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(subKey))
                {
                    if (key == null) return false;
                    object raw = key.GetValue(name);
                    if (raw is int)
                    {
                        value = (int)raw;
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }

        public static bool IsLight()
        {
            if (string.Equals(ThemeMode, "light", StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(ThemeMode, "dark", StringComparison.OrdinalIgnoreCase)) return false;

            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (key == null) return false;
                    object value = key.GetValue("SystemUsesLightTheme");
                    if (value is int) return (int)value == 1;
                }
            }
            catch { }
            return false;
        }
    }

    /// <summary>判断前台窗口是否全屏（用于全屏时取消置顶）。</summary>
    public static class FullscreenDetector
    {
        public static bool IsForegroundFullscreen()
        {
            try
            {
                IntPtr hwnd = GetForegroundWindow();
                if (hwnd == IntPtr.Zero) return false;

                uint pid;
                GetWindowThreadProcessId(hwnd, out pid);
                if (pid == GetCurrentProcessId()) return false; // 自己的窗口

                StringBuilder cls = new StringBuilder(64);
                GetClassName(hwnd, cls, cls.Capacity);
                string name = cls.ToString();
                if (name == "Progman" || name == "WorkerW" || name == "Shell_TrayWnd") return false;

                if (IsIconic(hwnd)) return false;

                RECT wr;
                if (!GetWindowRect(hwnd, out wr)) return false;

                IntPtr monitor = MonitorFromWindow(hwnd, 2 /* MONITOR_DEFAULTTONEAREST */);
                MONITORINFO mi = new MONITORINFO();
                mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
                if (!GetMonitorInfo(monitor, ref mi)) return false;

                RECT mr = mi.rcMonitor;
                // 覆盖整个显示器（允许 2px 误差），即视为全屏
                return wr.Left <= mr.Left + 2 && wr.Top <= mr.Top + 2 &&
                       wr.Right >= mr.Right - 2 && wr.Bottom >= mr.Bottom - 2;
            }
            catch { }
            return false;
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
        private struct MONITORINFO
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public int dwFlags;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentProcessId();

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder className, int maxCount);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hWnd, int flags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO info);
    }
}
