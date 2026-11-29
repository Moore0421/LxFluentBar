using System;
using System.Diagnostics;

namespace LxFluentBar
{
    /// <summary>洛雪音乐 Scheme URL（lxmusic://）构造与调用。</summary>
    public static class LxScheme
    {
        public const string Prefix = "lxmusic://";

        /// <summary>用系统默认协议处理器打开 lxmusic:// 链接。</summary>
        public static bool TryOpen(string url, out string error)
        {
            error = null;
            try
            {
                ProcessStartInfo info = new ProcessStartInfo(url);
                info.UseShellExecute = true;
                Process.Start(info);
                return true;
            }
            catch (Exception ex)
            {
                error = "调用失败：" + ex.Message;
                return false;
            }
        }

        /// <summary>搜索歌曲：music/search[/source]/keywords。</summary>
        public static string Search(string keywords, string source)
        {
            string url = Prefix + "music/search/";
            if (!string.IsNullOrEmpty(source)) url += source + "/";
            return url + Uri.EscapeDataString(keywords == null ? "" : keywords);
        }

        /// <summary>搜索并播放：music/searchPlay/歌曲名[-歌手]。</summary>
        public static string SearchPlay(string text)
        {
            return Prefix + "music/searchPlay/" + Uri.EscapeDataString(text == null ? "" : text);
        }

        /// <summary>打开歌单：songlist/open/source/歌单ID或链接。</summary>
        public static string OpenSonglist(string source, string idOrUrl)
        {
            return Prefix + "songlist/open/" + Uri.EscapeDataString(source) + "/" +
                Uri.EscapeDataString(idOrUrl);
        }

        /// <summary>播放歌单：songlist/play?data=JSON，ID 与 URL 二选一。</summary>
        public static string PlaySonglist(string source, string idOrUrl, int index)
        {
            bool isUrl = idOrUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase);
            string json = "{\"source\":\"" + EscapeJson(source) + "\",\"" +
                (isUrl ? "url" : "id") + "\":\"" + EscapeJson(idOrUrl) + "\"";
            if (index > 0) json += ",\"index\":" + index;
            json += "}";
            return Prefix + "songlist/play?data=" + Uri.EscapeDataString(json);
        }

        private static string EscapeJson(string value)
        {
            return (value == null ? "" : value).Replace("\\", "\\\\").Replace("\"", "\\\"");
        }
    }
}
