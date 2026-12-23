using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace ViralForge
{
    static class Captions
    {
        /// <summary>Слова проєкту — у робочій папці, щоб перерендер брав ті самі (Whisper, SRT чи YouTube).</summary>
        public static void Save(string work, List<Word> words)
        {
            try { System.IO.File.WriteAllText(System.IO.Path.Combine(work, "words.json"), Json.Serialize(words ?? new List<Word>())); } catch { }
        }

        /// <summary>
        /// Ручна правка субтитрів (з ViralCut 1.6): той самий текст з виправленими словами.
        /// Якщо слів стільки ж — беремо старий час кожного слова, інакше рівномірно розкладаємо по часу мови.
        /// </summary>
        public static List<Word> ApplyEdit(List<Word> original, string edited, double start, double end)
        {
            var tokens = edited.Split(new[] { ' ', '\n', '\r', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length == 0) return new List<Word>();
            if (original.Count == tokens.Length)
                return original.Select((w, i) => new Word(w.Start, w.End, tokens[i])).ToList();
            double a = original.Count > 0 ? original[0].Start : start, b = original.Count > 0 ? original[original.Count - 1].End : end;
            if (b - a < 0.5) { a = start; b = end; }
            // час пропорційний довжині слова — довгі слова звучать довше
            double total = tokens.Sum(t => t.Length + 2.0), t0 = a;
            var res = new List<Word>();
            foreach (var t in tokens)
            {
                double d = (b - a) * (t.Length + 2.0) / total;
                res.Add(new Word(t0, t0 + d * 0.92, t));
                t0 += d;
            }
            return res;
        }

        /// <summary>SRT для кліпу (з ViralCut 1.6): фрази по 3–7 слів, час — уже з урахуванням вирізаних пауз і швидкості.</summary>
        public static string ToSrt(List<Word> words)
        {
            var sb = new System.Text.StringBuilder();
            int n = 0, i = 0;
            while (i < words.Count)
            {
                int j = i;
                while (j + 1 < words.Count && j - i < 6 && words[j + 1].Start - words[j].End < 0.6 && !EndsSentence(words[j].Text)) j++;
                n++;
                sb.Append(n).Append("\r\n").Append(SrtTime(words[i].Start)).Append(" --> ").Append(SrtTime(Math.Max(words[j].End, words[i].Start + 0.3))).Append("\r\n");
                sb.Append(string.Join(" ", words.Skip(i).Take(j - i + 1).Select(w => w.Text))).Append("\r\n\r\n");
                i = j + 1;
            }
            return sb.ToString();
        }

        static string SrtTime(double t)
        {
            if (t < 0) t = 0;
            var ts = TimeSpan.FromMilliseconds(Math.Round(t * 1000));
            return ((int)ts.TotalHours).ToString("00") + ":" + ts.Minutes.ToString("00") + ":" + ts.Seconds.ToString("00") + "," + ts.Milliseconds.ToString("000");
        }

        public static List<Word> Load(string work)
        {
            try
            {
                var p = System.IO.Path.Combine(work, "words.json");
                if (System.IO.File.Exists(p)) return Json.Deserialize<List<Word>>(System.IO.File.ReadAllText(p));
            }
            catch { }
            return null;
        }

        class Token { public double Start; public double EventEnd; public string Text; }

        /// <summary>Розбирає формат YouTube json3. Автосубтитри мають час кожного слова (tOffsetMs).</summary>
        public static List<Word> ParseJson3(string json)
        {
            var root = Json.Parse(json);
            var tokens = new List<Token>();
            foreach (var ev in Json.Arr(root, "events"))
            {
                var segs = Json.Arr(ev, "segs");
                if (segs.Length == 0) continue;
                double start = Json.Num(ev, "tStartMs", 0) / 1000.0;
                double dur = Json.Num(ev, "dDurationMs", 0) / 1000.0;
                double end = start + Math.Max(dur, 0.2);

                bool hasOffsets = segs.Length > 1 && segs.Skip(1).Any(s => Json.Get(s, "tOffsetMs") != null);
                if (hasOffsets)
                {
                    foreach (var s in segs)
                    {
                        var t = Json.Str(s, "utf8");
                        if (string.IsNullOrWhiteSpace(t)) continue;
                        double off = Json.Num(s, "tOffsetMs", 0) / 1000.0;
                        var parts = Split(t);
                        // декілька слів в одному сегменті — розподіляємо рівномірно на ~0.3с
                        for (int i = 0; i < parts.Count; i++)
                            tokens.Add(new Token { Start = start + off + i * 0.25, EventEnd = end, Text = parts[i] });
                    }
                }
                else
                {
                    var text = string.Join(" ", segs.Select(s => Json.Str(s, "utf8") ?? ""));
                    var parts = Split(text);
                    if (parts.Count == 0) continue;
                    int totalChars = parts.Sum(p => p.Length + 1);
                    double pos = start;
                    foreach (var p in parts)
                    {
                        tokens.Add(new Token { Start = pos, EventEnd = end, Text = p });
                        pos += (end - start) * (p.Length + 1) / totalChars;
                    }
                }
            }

            tokens = tokens.OrderBy(t => t.Start).ToList();
            var words = new List<Word>();
            for (int i = 0; i < tokens.Count; i++)
            {
                var t = tokens[i];
                double next = i + 1 < tokens.Count ? tokens[i + 1].Start : t.EventEnd;
                double e = Math.Min(Math.Min(next, t.EventEnd), t.Start + 1.6);
                if (e < t.Start + 0.08) e = t.Start + 0.08;
                // пропускаємо дублікати (однаковий текст в той самий момент)
                if (words.Count > 0)
                {
                    var last = words[words.Count - 1];
                    if (Math.Abs(last.Start - t.Start) < 0.01 && last.Text == t.Text) continue;
                }
                words.Add(new Word(t.Start, e, t.Text));
            }
            return words;
        }

        static readonly Regex Noise = new Regex(@"^\[.*\]$");

        static List<string> Split(string text)
        {
            var res = new List<string>();
            foreach (var p in Regex.Split(text.Replace("\n", " "), @"\s+"))
            {
                var w = p.Trim();
                if (w.Length == 0 || Noise.IsMatch(w)) continue;
                res.Add(w);
            }
            return res;
        }

        public static string Clean(string w)
        {
            return Regex.Replace(w ?? "", @"[^\p{L}\p{N}'’\-]", "");
        }

        public static bool EndsSentence(string w)
        {
            if (string.IsNullOrEmpty(w)) return false;
            char c = w[w.Length - 1];
            return c == '.' || c == '!' || c == '?' || c == '…';
        }

        public static List<Word> Slice(List<Word> words, double start, double end)
        {
            var res = new List<Word>();
            foreach (var w in words)
            {
                if (w.End <= start + 0.05 || w.Start >= end - 0.05) continue;
                res.Add(new Word(Math.Max(0, w.Start - start), Math.Min(end - start, w.End - start), w.Text));
            }
            return res;
        }

        public static string JoinText(List<Word> words)
        {
            return string.Join(" ", words.Select(w => w.Text));
        }

        /// <summary>Субтитри з файлу .srt/.vtt поруч із локальним відео. Час слів розподіляється рівномірно в межах репліки.</summary>
        public static List<Word> FromSidecar(string videoPath)
        {
            try
            {
                var dir = System.IO.Path.GetDirectoryName(videoPath);
                var name = System.IO.Path.GetFileNameWithoutExtension(videoPath);
                foreach (var ext in new[] { ".srt", ".vtt" })
                {
                    var cand = System.IO.Directory.GetFiles(dir, name + "*" + ext).OrderBy(f => f.Length).FirstOrDefault();
                    if (cand != null) return ParseSrtFile(cand);
                }
            }
            catch { }
            return new List<Word>();
        }

        public static List<Word> ParseSrtFile(string file)
        {
            var res = new List<Word>();
            try
            {
                var text = System.IO.File.ReadAllText(file);
                var rx = new Regex(@"(\d+):(\d{2}):(\d{2})[\.,](\d{3})\s*-->\s*(\d+):(\d{2}):(\d{2})[\.,](\d{3})[^\n]*\n([\s\S]*?)(?:\r?\n\s*\r?\n|$)");
                foreach (Match m in rx.Matches(text.Replace("\r", "")))
                {
                    double a = T(m, 1), b = T(m, 5);
                    var line = Regex.Replace(m.Groups[9].Value, "<[^>]+>", " ");
                    var ws = line.Split(new[] { ' ', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries).Select(Clean).Where(w => w.Length > 0).ToList();
                    if (ws.Count == 0 || b <= a) continue;
                    double step = (b - a) / ws.Count;
                    for (int i = 0; i < ws.Count; i++) res.Add(new Word(a + i * step, a + (i + 1) * step, ws[i]));
                }
            }
            catch { }
            return res;
        }

        static double T(Match m, int g)
        {
            return int.Parse(m.Groups[g].Value) * 3600 + int.Parse(m.Groups[g + 1].Value) * 60 + int.Parse(m.Groups[g + 2].Value) + int.Parse(m.Groups[g + 3].Value) / 1000.0;
        }
    }
}
