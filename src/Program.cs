using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Threading;
using System.Windows.Forms;

namespace LxFluentBar
{
    internal static class Program
    {
        private const string MutexName = "LxFluentBar_SingleInstance";

        [STAThread]
        private static void Main(string[] args)
        {
            bool withLx = false;
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], "--with-lx", StringComparison.OrdinalIgnoreCase))
                    withLx = true;
            }

            bool createdNew = false;
            using (Mutex mutex = new Mutex(true, MutexName, out createdNew))
            {
                if (!createdNew)
                {
                    if (withLx) LaunchLx();
                    return;
                }

                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                ServicePointManager.Expect100Continue = false;
                ServicePointManager.DefaultConnectionLimit = 16;

                if (withLx) LaunchLx();

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new TrayContext());
                GC.KeepAlive(mutex);
            }
        }

        public static bool IsLxRunning()
        {
            try
            {
                return Process.GetProcessesByName("lx-music-desktop").Length > 0;
            }
            catch
            {
                return false;
            }
        }

        private static string ResolveLxPath()
        {
            try
            {
                string cfg = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "lxpath.txt");
                if (File.Exists(cfg))
                {
                    string p = File.ReadAllText(cfg).Trim();
                    if (p.Length > 0 && File.Exists(p)) return p;
                }
            }
            catch { }

            string[] candidates = new string[]
            {
                @"C:\Program Files\lx-music-desktop\lx-music-desktop.exe",
                @"C:\Program Files (x86)\lx-music-desktop\lx-music-desktop.exe"
            };
            for (int i = 0; i < candidates.Length; i++)
            {
                if (File.Exists(candidates[i])) return candidates[i];
            }
            return null;
        }

        public static void LaunchLx()
        {
            if (IsLxRunning()) return;
            string path = ResolveLxPath();
            if (path == null) return;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(path);
                psi.WorkingDirectory = Path.GetDirectoryName(path);
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch { }
        }
    }
}
