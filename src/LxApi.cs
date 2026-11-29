using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace LxFluentBar
{
    public class PlayerStatus
    {
        public string Status = "";
        public string Name = "";
        public string Singer = "";
        public string AlbumName = "";
        public string LyricLine = "";
        public string PicUrl = "";
        public double Progress;
        public double Duration;
        public double Volume;
        public bool Mute;
        public bool Collect;

        public PlayerStatus Clone()
        {
            PlayerStatus s = new PlayerStatus();
            s.Status = Status;
            s.Name = Name;
            s.Singer = Singer;
            s.AlbumName = AlbumName;
            s.LyricLine = LyricLine;
            s.PicUrl = PicUrl;
            s.Progress = Progress;
            s.Duration = Duration;
            s.Volume = Volume;
            s.Mute = Mute;
            s.Collect = Collect;
            return s;
        }
    }

    /// <summary>歌词接口返回的原始 LRC 文本。</summary>
    public class LrcPack
    {
        public string Lyric = "";
        public string Tlyric = "";
    }

    /// <summary>
    /// 洛雪音乐桌面版本地 OpenAPI 客户端（默认 http://127.0.0.1:23330）
    /// </summary>
    public class LxApi
    {
        /// <summary>状态接口需要订阅的字段（含收藏、音量、静音）。</summary>
        public const string StatusFilter =
            "status,name,singer,albumName,lyricLineText,duration,progress,picUrl,volume,mute,collect";

        private volatile string baseUrl;
        private readonly object streamLock = new object();
        private HttpWebResponse activeResponse;

        public LxApi()
            : this(AppSettings.DefaultApiUrl)
        {
        }

        public LxApi(string baseUrl)
        {
            this.baseUrl = NormalizeBaseUrl(baseUrl);
        }

        public string BaseUrl
        {
            get { return baseUrl; }
        }

        /// <summary>切换洛雪 API 地址；正在进行的 SSE 连接会被关闭以便立即重连。</summary>
        public void SetBaseUrl(string url)
        {
            string normalized = NormalizeBaseUrl(url);
            if (string.Equals(normalized, baseUrl, StringComparison.OrdinalIgnoreCase)) return;
            baseUrl = normalized;

            lock (streamLock)
            {
                if (activeResponse != null)
                {
                    try { activeResponse.Close(); }
                    catch { }
                }
            }
        }

        private static string NormalizeBaseUrl(string url)
        {
            string u = (url ?? "").Trim();
            if (u.Length == 0) u = AppSettings.DefaultApiUrl;
            if (!u.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !u.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                u = "http://" + u;
            return u.TrimEnd('/');
        }

        private class LxWebClient : WebClient
        {
            private readonly int timeout;

            public LxWebClient(int timeoutMs)
            {
                timeout = timeoutMs;
                Proxy = null;
            }

            protected override WebRequest GetWebRequest(Uri address)
            {
                WebRequest req = base.GetWebRequest(address);
                if (req != null) req.Timeout = timeout;
                HttpWebRequest http = req as HttpWebRequest;
                if (http != null)
                {
                    http.Proxy = null;
                    http.Timeout = timeout;
                    http.ReadWriteTimeout = timeout;
                    http.KeepAlive = false;
                    http.UserAgent = "LxFluentBar/1.0";
                }
                return req;
            }
        }

        public PlayerStatus Fetch()
        {
            string url = BaseUrl + "/status?filter=" + StatusFilter;
            using (LxWebClient wc = new LxWebClient(1500))
            {
                byte[] raw = wc.DownloadData(url);
                string body = Encoding.UTF8.GetString(raw);
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                serializer.MaxJsonLength = int.MaxValue;
                Dictionary<string, object> data = serializer.Deserialize<Dictionary<string, object>>(body);
                if (data == null) throw new InvalidDataException("empty status");

                PlayerStatus s = new PlayerStatus();
                s.Status = Str(data, "status");
                s.Name = Str(data, "name");
                s.Singer = Str(data, "singer");
                s.AlbumName = Str(data, "albumName");
                s.LyricLine = Str(data, "lyricLineText");
                s.PicUrl = NormalizeUrl(Str(data, "picUrl"));
                s.Progress = Num(data, "progress");
                s.Duration = Num(data, "duration");
                s.Volume = Num(data, "volume");
                s.Mute = Bool(data, "mute");
                s.Collect = Bool(data, "collect");
                return s;
            }
        }

        /// <summary>获取当前歌曲的 LRC 与翻译歌词。</summary>
        public LrcPack FetchLyricAll()
        {
            LrcPack pack = new LrcPack();
            using (LxWebClient wc = new LxWebClient(5000))
            {
                byte[] raw = wc.DownloadData(BaseUrl + "/lyric-all");
                string body = Encoding.UTF8.GetString(raw);
                if (string.IsNullOrEmpty(body)) return pack;

                JavaScriptSerializer serializer = new JavaScriptSerializer();
                serializer.MaxJsonLength = int.MaxValue;
                Dictionary<string, object> data = serializer.Deserialize<Dictionary<string, object>>(body);
                if (data == null) return pack;
                pack.Lyric = Str(data, "lyric");
                pack.Tlyric = Str(data, "tlyric");
            }
            return pack;
        }

        /// <summary>
        /// 订阅 SSE 播放器状态事件流。事件到达时回调 (事件名, data 原文)；
        /// 连接断开、异常或 keepRunning 返回 false 时返回。
        /// </summary>
        public void Stream(Action<string, string> onEvent, Func<bool> keepRunning)
        {
            string url = BaseUrl + "/subscribe-player-status?filter=" + StatusFilter;

            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Proxy = null;
            req.Method = "GET";
            req.KeepAlive = true;
            req.Timeout = 6000;
            req.ReadWriteTimeout = 20000;
            req.Accept = "text/event-stream";
            req.UserAgent = "LxFluentBar/1.0";

            using (HttpWebResponse response = (HttpWebResponse)req.GetResponse())
            {
                lock (streamLock) activeResponse = response;
                try
                {
                    using (Stream stream = response.GetResponseStream())
                    using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                    {
                        string evt = null;
                        StringBuilder data = new StringBuilder();

                        while (keepRunning())
                        {
                            string line = reader.ReadLine();
                            if (line == null) return; // 服务端关闭连接

                            if (line.Length == 0)
                            {
                                // 空行表示一个事件结束
                                if (evt != null && data.Length > 0) onEvent(evt, data.ToString());
                                evt = null;
                                data.Length = 0;
                                continue;
                            }

                            if (line.StartsWith("event:", StringComparison.Ordinal))
                            {
                                evt = line.Substring(6).Trim();
                            }
                            else if (line.StartsWith("data:", StringComparison.Ordinal))
                            {
                                string chunk = line.Substring(5);
                                if (chunk.StartsWith(" ", StringComparison.Ordinal)) chunk = chunk.Substring(1);
                                if (data.Length > 0) data.Append('\n');
                                data.Append(chunk);
                            }
                        }
                    }
                }
                finally
                {
                    lock (streamLock)
                    {
                        if (activeResponse == response) activeResponse = null;
                    }
                }
            }
        }

        public void Send(string action, params string[] args)
        {
            StringBuilder sb = new StringBuilder(BaseUrl);
            sb.Append('/').Append(action);
            for (int i = 0; i + 1 < args.Length; i += 2)
            {
                sb.Append(i == 0 ? '?' : '&');
                sb.Append(Uri.EscapeDataString(args[i]));
                sb.Append('=');
                sb.Append(Uri.EscapeDataString(args[i + 1]));
            }
            using (LxWebClient wc = new LxWebClient(2500))
            {
                wc.DownloadString(sb.ToString());
            }
        }

        public void SendAsync(string action, params string[] args)
        {
            string[] copy = (string[])args.Clone();
            ThreadPool.QueueUserWorkItem(delegate
            {
                try { Send(action, copy); }
                catch { }
            });
        }

        public Image DownloadImage(string url)
        {
            if (string.IsNullOrEmpty(url)) return null;

            // Data URL：data:image/png;base64,xxxx
            if (url.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                int comma = url.IndexOf(',');
                if (comma <= 0) return null;

                string meta = url.Substring(5, comma - 5);
                if (meta.IndexOf("base64", StringComparison.OrdinalIgnoreCase) < 0) return null;

                string payload = url.Substring(comma + 1)
                    .Replace("\r", "").Replace("\n", "").Replace(" ", "");
                byte[] bytes = Convert.FromBase64String(payload);
                using (MemoryStream ms = new MemoryStream(bytes))
                using (Image raw = Image.FromStream(ms))
                {
                    return new Bitmap(raw);
                }
            }

            using (LxWebClient wc = new LxWebClient(6000))
            {
                byte[] bytes = wc.DownloadData(url);
                using (MemoryStream ms = new MemoryStream(bytes))
                using (Image raw = Image.FromStream(ms))
                {
                    return new Bitmap(raw);
                }
            }
        }

        public static string NormalizeUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return "";
            if (url.StartsWith("//", StringComparison.Ordinal)) return "http:" + url;
            return url;
        }

        /// <summary>解析 SSE 事件里的 JSON 字符串值（不依赖 JavaScriptSerializer，避免 Data URL 超长）。</summary>
        public static string ParseJsonString(string data)
        {
            string t = (data ?? "").Trim();
            if (t.Length < 2 || t[0] != '"' || t[t.Length - 1] != '"') return t;

            string inner = t.Substring(1, t.Length - 2);
            StringBuilder sb = new StringBuilder(inner.Length);
            for (int i = 0; i < inner.Length; i++)
            {
                char c = inner[i];
                if (c != '\\' || i + 1 >= inner.Length)
                {
                    sb.Append(c);
                    continue;
                }

                char n = inner[++i];
                switch (n)
                {
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'u':
                        if (i + 4 < inner.Length)
                        {
                            int code;
                            if (int.TryParse(inner.Substring(i + 1, 4),
                                NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code))
                            {
                                sb.Append((char)code);
                                i += 4;
                            }
                        }
                        break;
                    default: sb.Append(n); break;
                }
            }
            return sb.ToString();
        }

        public static double ParseJsonNumber(string data)
        {
            double v;
            string t = (data ?? "").Trim();
            if (double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return v;
            return 0;
        }

        public static bool ParseJsonBool(string data)
        {
            return string.Equals((data ?? "").Trim(), "true", StringComparison.OrdinalIgnoreCase);
        }

        private static string Str(Dictionary<string, object> data, string key)
        {
            object v;
            if (!data.TryGetValue(key, out v) || v == null) return "";
            return Convert.ToString(v);
        }

        private static double Num(Dictionary<string, object> data, string key)
        {
            object v;
            if (!data.TryGetValue(key, out v) || v == null) return 0;
            try { return Convert.ToDouble(v); }
            catch { return 0; }
        }

        private static bool Bool(Dictionary<string, object> data, string key)
        {
            object v;
            if (!data.TryGetValue(key, out v) || v == null) return false;
            bool b;
            if (v is bool) return (bool)v;
            if (bool.TryParse(Convert.ToString(v), out b)) return b;
            return false;
        }
    }
}
