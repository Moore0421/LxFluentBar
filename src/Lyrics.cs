using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace LxFluentBar
{
    public class LyricLine
    {
        public double Time;
        public string Text = "";
        public string Trans = "";
    }

    public class LyricDoc
    {
        public List<LyricLine> Lines = new List<LyricLine>();

        /// <summary>返回时间不晚于 time 的最后一行下标，早于第一行时返回 -1。</summary>
        public int IndexAt(double time)
        {
            int lo = 0;
            int hi = Lines.Count - 1;
            int found = -1;
            while (lo <= hi)
            {
                int mid = (lo + hi) / 2;
                if (Lines[mid].Time <= time)
                {
                    found = mid;
                    lo = mid + 1;
                }
                else
                {
                    hi = mid - 1;
                }
            }
            return found;
        }
    }

    /// <summary>LRC 歌词解析：支持一行多个时间标签，并按时间合并翻译行。</summary>
    public static class LrcParser
    {
        private static readonly Regex TimeTag = new Regex(
            @"\[(\d{1,3}):(\d{1,2})(?:[.:](\d{1,3}))?\]", RegexOptions.Compiled);

        public static LyricDoc Parse(string lrc, string tlrc)
        {
            LyricDoc doc = new LyricDoc();
            List<LyricLine> lines = ParseLines(lrc);
            if (lines.Count == 0) return doc;

            lines.Sort(delegate(LyricLine a, LyricLine b) { return a.Time.CompareTo(b.Time); });

            List<LyricLine> trans = ParseLines(tlrc);
            if (trans.Count > 0)
            {
                Dictionary<int, string> map = new Dictionary<int, string>();
                for (int i = 0; i < trans.Count; i++)
                {
                    int key = (int)Math.Round(trans[i].Time * 100);
                    if (!map.ContainsKey(key)) map[key] = trans[i].Text;
                }
                for (int i = 0; i < lines.Count; i++)
                {
                    string text;
                    if (map.TryGetValue((int)Math.Round(lines[i].Time * 100), out text))
                        lines[i].Trans = text;
                }
            }

            doc.Lines = lines;
            return doc;
        }

        private static List<LyricLine> ParseLines(string text)
        {
            List<LyricLine> list = new List<LyricLine>();
            if (string.IsNullOrEmpty(text)) return list;

            string[] rows = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            for (int i = 0; i < rows.Length; i++)
            {
                string row = rows[i].Trim();
                if (row.Length == 0) continue;

                List<double> times = new List<double>();
                int pos = 0;
                while (pos < row.Length && row[pos] == '[')
                {
                    Match m = TimeTag.Match(row, pos);
                    if (!m.Success || m.Index != pos) break;
                    times.Add(ToTime(m));
                    pos += m.Length;
                }
                if (times.Count == 0) continue; // 元数据行（[ti:]、[ar:] 等）跳过

                string content = row.Substring(pos).Trim();
                if (content.Length == 0) continue;

                for (int k = 0; k < times.Count; k++)
                {
                    LyricLine line = new LyricLine();
                    line.Time = times[k];
                    line.Text = content;
                    list.Add(line);
                }
            }
            return list;
        }

        private static double ToTime(Match m)
        {
            int minute = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            int second = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
            double fraction = 0;
            if (m.Groups[3].Success)
            {
                fraction = double.Parse("0." + m.Groups[3].Value, CultureInfo.InvariantCulture);
            }
            return minute * 60 + second + fraction;
        }
    }
}
