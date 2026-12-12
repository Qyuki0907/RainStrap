using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml;

namespace RainStrap
{
    internal static class MusicTimedLyrics
    {
        private static double Stamp(string text)
        {
            if (String.IsNullOrWhiteSpace(text)) return 0;
            text = text.Trim(); double result;
            if (text.EndsWith("ms", StringComparison.Ordinal) && Double.TryParse(text.Substring(0, text.Length - 2), NumberStyles.Float, CultureInfo.InvariantCulture, out result)) return Finite(result / 1000);
            if (text.EndsWith("s", StringComparison.Ordinal) && Double.TryParse(text.Substring(0, text.Length - 1), NumberStyles.Float, CultureInfo.InvariantCulture, out result)) return Finite(result);
            var parts = text.Replace(',', '.').Split(':'); double seconds = 0;
            if (parts.Length > 3) throw new InvalidDataException("不支持的歌词时间格式。");
            foreach (string part in parts) { if (!Double.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out result) || Double.IsNaN(result) || Double.IsInfinity(result) || result < 0) throw new InvalidDataException("歌词时间无效。"); seconds = seconds * 60 + result; }
            return seconds;
        }
        private static double Finite(double value) { if (Double.IsInfinity(value) || Double.IsNaN(value) || value < 0) throw new InvalidDataException("歌词时间无效。"); return value; }
        private static List<LyricLine> Finish(List<LyricLine> lines)
        {
            if (lines.Count > 10000 || lines.Sum(line => line.Words.Count) > 100000) throw new InvalidDataException("歌词时间标签过多。");
            return lines.OrderBy(line => line.Time).GroupBy(line => line.Time).Select(group => new LyricLine { Time = group.Key, Text = String.Join("\n", group.Select(line => line.Text).Distinct()), Words = group.First().Words }).ToList();
        }
        internal static List<LyricLine> Ttml(string source)
        {
            var document = new XmlDocument { XmlResolver = null };
            using (var reader = XmlReader.Create(new StringReader(source), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 1048576 })) document.Load(reader);
            var result = new List<LyricLine>();
            foreach (XmlElement p in document.SelectNodes("//*[local-name()='p']")) {
                string begin = p.GetAttribute("begin"); if (begin.Length == 0) continue;
                double start = Stamp(begin); var line = new LyricLine { Time = start, Text = p.InnerText.Trim() };
                foreach (XmlElement span in p.SelectNodes(".//*[local-name()='span' and @begin]")) {
                    if (span.SelectSingleNode(".//*[local-name()='span' and @begin]") != null) continue;
                    line.Words.Add(new LyricWord { Time = Stamp(span.GetAttribute("begin")), End = span.HasAttribute("end") ? Stamp(span.GetAttribute("end")) : 0, Text = span.InnerText });
                }
                if (line.Text.Length > 0) result.Add(line);
            }
            return Finish(result);
        }
        internal static List<LyricLine> Yrc(string source)
        {
            var result = new List<LyricLine>();
            foreach (string raw in source.Split('\n')) {
                var head = Regex.Match(raw, @"^\[(\d+),(\d+)\]"); if (!head.Success) continue;
                double start = Double.Parse(head.Groups[1].Value, CultureInfo.InvariantCulture) / 1000;
                var line = new LyricLine { Time = start }; var tags = Regex.Matches(raw, @"\((\d+),(\d+),\d+\)");
                for (int i = 0; i < tags.Count; i++) {
                    int from = tags[i].Index + tags[i].Length, to = i + 1 < tags.Count ? tags[i + 1].Index : raw.Length;
                    double time = Double.Parse(tags[i].Groups[1].Value, CultureInfo.InvariantCulture) / 1000;
                    line.Words.Add(new LyricWord { Time = time, End = time + Double.Parse(tags[i].Groups[2].Value, CultureInfo.InvariantCulture) / 1000, Text = raw.Substring(from, to - from).TrimEnd('\r') });
                }
                line.Text = String.Concat(line.Words.Select(word => word.Text)); if (line.Text.Length > 0) result.Add(line);
            }
            return Finish(result);
        }
        internal static List<LyricLine> Vtt(string source)
        {
            var result = new List<LyricLine>(); var rows = source.Replace("\r", "").Split('\n');
            for (int i = 0; i < rows.Length; i++) {
                var time = Regex.Match(rows[i], @"^(\d{1,3}:\d\d(?:[:.]\d\d)?(?:\.\d{1,3})?)\s+-->\s+");
                if (!time.Success) continue; var body = new List<string>();
                while (i + 1 < rows.Length && rows[i + 1].Length > 0) body.Add(rows[++i]);
                string text = System.Net.WebUtility.HtmlDecode(Regex.Replace(String.Join("\n", body), "<[^>]*>", ""));
                if (text.Length > 0) result.Add(new LyricLine { Time = Stamp(time.Groups[1].Value), Text = text });
            }
            return Finish(result);
        }
    }
}
