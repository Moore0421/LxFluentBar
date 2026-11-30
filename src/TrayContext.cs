using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace LxFluentBar
{
    public class TrayContext : ApplicationContext
    {
        private const int DisconnectExitMs = 5000;
        private const int SseStaleMs = 2500;

        private readonly FlyoutForm form;
        private readonly TaskbarWidget widget;
        private readonly NotifyIcon tray;
        private readonly LxApi api;
        private readonly ContextMenuStrip menu;
        private readonly ToolStripMenuItem toggleItem;
        private AppSettings settings;
        private SettingsForm settingsForm;
        private readonly object sync = new object();
        private readonly PlayerStatus streamStatus = new PlayerStatus();
        private readonly Thread sseThread;
        private readonly Thread pollThread;
        private volatile bool running = true;
        private volatile int lastSseTick;
        private string lastError;

        // 状态合帧：洛雪可能每秒推送多次进度事件，这里只保留最新快照，
        // 并保证 UI 线程上最多只有一个待执行的投递，避免消息队列积压。
        private readonly object publishSync = new object();
        private PlayerStatus pendingStatus;
        private bool publishQueued;

        public TrayContext()
        {
            settings = AppSettings.Load();
            AppTheme.ThemeMode = settings.ThemeMode;
            AppTheme.AccentOverride = settings.AccentOverrideColor();

            api = new LxApi(settings.ApiBaseUrl);

            form = new FlyoutForm(api);
            form.ExitRequested += delegate { ExitApp(); };
            form.FormClosed += delegate { Shutdown(); };
            form.ApplySettings(settings);

            widget = new TaskbarWidget(api);
            widget.ToggleRequested += delegate { ToggleForm(); };
            widget.Moved += delegate { form.FollowBar(widget.Bounds); };
            widget.DragFinished += delegate
            {
                settings.BarX = widget.Left;
                settings.BarY = widget.Top;
                // 设置窗口打开时先不落盘，避免把预览中的未确认配置写入
                if (settingsForm == null || settingsForm.IsDisposed) settings.Save();
                form.FollowBar(widget.Bounds);
            };
            widget.ApplySettings(settings);

            toggleItem = new ToolStripMenuItem("显示/隐藏控制条");
            toggleItem.Click += delegate { ToggleForm(); };

            menu = new ContextMenuStrip();
            menu.Items.Add(toggleItem);
            menu.Items.Add("设置…", null, delegate { OpenSettings(); });
            menu.Items.Add("关于…", null, delegate { OpenAbout(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("退出", null, delegate { ExitApp(); });

            tray = new NotifyIcon();
            tray.Icon = LoadIcon();
            tray.Text = "洛雪音乐控制条（单击显示/隐藏）";
            tray.ContextMenuStrip = menu;
            tray.MouseClick += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) ToggleForm();
            };
            tray.Visible = true;

            widget.Show();
            widget.SyncToTaskbar();
            widget.RaiseAboveTaskbar();

            ApplyWindowSettings(settings);

            sseThread = new Thread(SseLoop);
            sseThread.IsBackground = true;
            sseThread.Name = "LxStatusSse";
            sseThread.Start();

            pollThread = new Thread(PollLoop);
            pollThread.IsBackground = true;
            pollThread.Name = "LxStatusPoller";
            pollThread.Start();
        }

        /// <summary>应用一份配置（用于启动、确定保存以及实时预览）。</summary>
        private void ApplySettings(AppSettings s)
        {
            AppTheme.ThemeMode = s.ThemeMode;
            AppTheme.AccentOverride = s.AccentOverrideColor();

            api.SetBaseUrl(s.ApiBaseUrl);

            form.ApplySettings(s);
            widget.ApplySettings(s);
            form.FollowBar(widget.Bounds);
            form.RefreshThemeNow();
            widget.RefreshThemeNow();

            ApplyWindowSettings(s);
        }

        /// <summary>按配置显示 / 隐藏两个窗口。</summary>
        private void ApplyWindowSettings(AppSettings s)
        {
            toggleItem.Enabled = s.FlyoutEnabled;

            if (s.FlyoutEnabled)
            {
                if (!form.Visible) ShowForm();
            }
            else if (form.Visible)
            {
                form.Hide();
            }

            if (s.BarEnabled)
            {
                if (!widget.Visible) widget.Show();
                widget.SyncToTaskbar();
                widget.RaiseAboveTaskbar();
                form.FollowBar(widget.Bounds);
            }
            else if (widget.Visible)
            {
                widget.Hide();
            }
        }

        private void OpenSettings()
        {
            if (settingsForm != null && !settingsForm.IsDisposed)
            {
                settingsForm.Activate();
                return;
            }

            AppSettings original = settings;
            SettingsForm dialog = new SettingsForm(original);
            settingsForm = dialog;
            dialog.PreviewChanged += delegate { ApplySettings(dialog.Settings); };

            try
            {
                if (dialog.ShowDialog() == DialogResult.OK)
                {
                    settings = dialog.Settings;
                    settings.Save();
                    ApplySettings(settings);
                }
                else
                {
                    // 取消：恢复打开前的配置
                    ApplySettings(original);
                }
            }
            finally
            {
                settingsForm = null;
                dialog.Dispose();
            }
        }

        private void OpenAbout()
        {
            if (settingsForm != null && !settingsForm.IsDisposed) return;
            using (AboutForm about = new AboutForm())
            {
                about.ShowDialog();
            }
        }

        private void ShowForm()
        {
            if (form.IsDisposed) return;
            form.Show();
            form.ApplyTopMost(!form.IsFullscreen);
            form.BringToFront();
        }

        private void ToggleForm()
        {
            if (form.IsDisposed || !settings.FlyoutEnabled) return;
            if (form.Visible) form.Hide();
            else ShowForm();
        }

        // ---------------- SSE 订阅（主通道） ----------------

        private void SseLoop()
        {
            while (running)
            {
                try
                {
                    api.Stream(OnSseEvent, delegate { return running; });
                }
                catch (Exception ex)
                {
                    LogOnce(ex);
                }

                if (!running) return;
                Thread.Sleep(1000);
            }
        }

        private void OnSseEvent(string evt, string data)
        {
            PlayerStatus snapshot;

            lock (sync)
            {
                bool songChanged = false;

                if (evt == "status") streamStatus.Status = LxApi.ParseJsonString(data);
                else if (evt == "name")
                {
                    string name = LxApi.ParseJsonString(data);
                    if (name != streamStatus.Name)
                    {
                        streamStatus.Name = name;
                        songChanged = true;
                    }
                }
                else if (evt == "singer") streamStatus.Singer = LxApi.ParseJsonString(data);
                else if (evt == "albumName") streamStatus.AlbumName = LxApi.ParseJsonString(data);
                else if (evt == "lyricLineText") streamStatus.LyricLine = LxApi.ParseJsonString(data);
                else if (evt == "picUrl") streamStatus.PicUrl = LxApi.NormalizeUrl(LxApi.ParseJsonString(data));
                else if (evt == "progress") streamStatus.Progress = LxApi.ParseJsonNumber(data);
                else if (evt == "duration") streamStatus.Duration = LxApi.ParseJsonNumber(data);
                else if (evt == "volume") streamStatus.Volume = LxApi.ParseJsonNumber(data);
                else if (evt == "mute") streamStatus.Mute = LxApi.ParseJsonBool(data);
                else if (evt == "collect") streamStatus.Collect = LxApi.ParseJsonBool(data);
                else return;

                if (songChanged)
                {
                    // 换歌：清掉上一首残留的字段，后续事件会重新填充
                    streamStatus.Singer = "";
                    streamStatus.AlbumName = "";
                    streamStatus.LyricLine = "";
                    streamStatus.PicUrl = "";
                    streamStatus.Progress = 0;
                    streamStatus.Duration = 0;
                    streamStatus.Collect = false;
                }

                snapshot = streamStatus.Clone();
            }

            lastSseTick = Environment.TickCount;
            lastError = null;
            Publish(snapshot);
        }

        // ---------------- HTTP 轮询（SSE 不可用时兜底） ----------------

        private void PollLoop()
        {
            int failSince = 0;

            while (running)
            {
                bool sseFresh = unchecked(Environment.TickCount - lastSseTick) < SseStaleMs;
                if (sseFresh)
                {
                    failSince = 0;
                }
                else
                {
                    PlayerStatus status = null;
                    try
                    {
                        status = api.Fetch();
                        lastError = null;
                    }
                    catch (Exception ex)
                    {
                        LogOnce(ex);
                    }

                    if (status != null)
                    {
                        failSince = 0;
                        Publish(status);
                    }
                    else
                    {
                        if (failSince == 0) failSince = Environment.TickCount;
                        // 连接已断开：立即让界面进入离线状态，停止进度外推与歌词自行滚动
                        Publish(null);
                    }
                }

                if (failSince != 0 && unchecked(Environment.TickCount - failSince) >= DisconnectExitMs)
                {
                    // 与洛雪音乐的连接连续失败 5 秒，退出程序
                    Log("连接失败超过 5 秒，退出");
                    try
                    {
                        form.BeginInvoke((Action)ExitApp);
                    }
                    catch { }
                    return;
                }

                Thread.Sleep(300);
            }
        }

        private void Publish(PlayerStatus snapshot)
        {
            lock (publishSync)
            {
                pendingStatus = snapshot;
                if (publishQueued) return; // 已有一次投递在排队，最新的快照会覆盖旧的
                publishQueued = true;
            }

            try
            {
                form.BeginInvoke((Action)FlushStatus);
            }
            catch
            {
                lock (publishSync) { publishQueued = false; }
            }
        }

        /// <summary>UI 线程消费：只应用最后一次状态，高频事件不会堆积成消息洪水。</summary>
        private void FlushStatus()
        {
            PlayerStatus snapshot;
            lock (publishSync)
            {
                snapshot = pendingStatus;
                pendingStatus = null;
                publishQueued = false;
            }

            if (!form.IsDisposed) form.ApplyStatus(snapshot);
            if (!widget.IsDisposed) widget.ApplyStatus(snapshot);
        }

        private void ExitApp()
        {
            running = false;
            if (form.IsDisposed)
            {
                Shutdown();
                return;
            }
            form.Close();
        }

        private void Shutdown()
        {
            running = false;
            tray.Visible = false;
            tray.Dispose();
            if (!widget.IsDisposed) widget.Dispose();
            ExitThread();
        }

        private void LogOnce(Exception ex)
        {
            string message = ex.GetType().Name + ": " + ex.Message;
            if (message == lastError) return;
            lastError = message;
            Log(message);
        }

        private static void Log(string message)
        {
            try
            {
                string dir = System.IO.Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LxMusicFlyout");
                System.IO.Directory.CreateDirectory(dir);
                string file = System.IO.Path.Combine(dir, "log.txt");
                System.IO.FileInfo info = new System.IO.FileInfo(file);
                if (info.Exists && info.Length > 64 * 1024) System.IO.File.Delete(file);
                if (message.Length > 300) message = message.Substring(0, 300);
                System.IO.File.AppendAllText(file,
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + message + Environment.NewLine);
            }
            catch { }
        }

        private static Icon LoadIcon()
        {
            try
            {
                return Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch
            {
                return (Icon)SystemIcons.Application.Clone();
            }
        }
    }
}
