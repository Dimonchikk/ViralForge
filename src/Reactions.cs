using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace ViralForge
{
    /// <summary>
    /// Сміх і оплески за звуком (з ViralCut 1.6, analyze.py): найсильніший сигнал «це варто дивитися», який не видно з тексту.
    /// Покадрові ознаки (16 кГц, вікно 512, крок 256): гучність, спектральна «пласкість», частка високих частот, перетини нуля.
    /// Сміх — ритмічні «ха-ха» (модуляція огибаючої 3–9 Гц), оплески — рівний широкосмуговий шум.
    /// </summary>
    static class Reactions
    {
        const int SR = 16000, NFFT = 512, HOP = 256;
        const double Win = 1.0, Step = 0.25;

        public class Segment { public double Start, End, Score; public bool Laughter; }

        public class Result
        {
            public List<Segment> Laughter = new List<Segment>(), Applause = new List<Segment>();
            /// <summary>Сила реакції для кожної секунди: сміх 1, оплески 0.6.</summary>
            public double[] PerSecond(int n)
            {
                var r = new double[n];
                foreach (var s in Laughter) for (int i = (int)s.Start; i < Math.Min(n, (int)Math.Ceiling(s.End)); i++) r[i] = Math.Max(r[i], Math.Min(1, 0.6 + s.Score * 0.4));
                foreach (var s in Applause) for (int i = (int)s.Start; i < Math.Min(n, (int)Math.Ceiling(s.End)); i++) r[i] = Math.Max(r[i], 0.6 * Math.Min(1, 0.6 + s.Score * 0.4));
                return r;
            }
        }

        public static async Task<Result> DetectAsync(string media, string work, CancellationToken ct)
        {
            var cache = Path.Combine(work, "reactions.json");
            if (File.Exists(cache))
            {
                try { return Json.Deserialize<Result>(File.ReadAllText(cache)); } catch { }
            }
            var rms = new List<float>(); var flat = new List<float>(); var high = new List<float>(); var zcr = new List<float>();
            var win = new double[NFFT];
            for (int i = 0; i < NFFT; i++) win[i] = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (NFFT - 1));
            int lo = (int)Math.Round(1500.0 * NFFT / SR), hi = (int)Math.Round(7000.0 * NFFT / SR);
            var re = new double[NFFT]; var im = new double[NFFT];
            var ring = new float[NFFT];
            int filled = 0, sinceHop = 0, head = 0;

            await Tools.RunBinaryAsync(Tools.FFmpeg, "-v error -i " + Tools.Q(media) + " -vn -ac 1 -ar " + SR + " -f s16le -", stream =>
            {
                var buf = new byte[1 << 15];
                int n, carry = 0;
                while ((n = stream.Read(buf, carry, buf.Length - carry)) > 0)
                {
                    int total = carry + n, samples = total / 2;
                    for (int s = 0; s < samples; s++)
                    {
                        float v = BitConverter.ToInt16(buf, s * 2) / 32768f;
                        ring[head] = v;
                        head = (head + 1) % NFFT;
                        if (filled < NFFT) { filled++; if (filled < NFFT) continue; }
                        else if (++sinceHop < HOP) continue;
                        sinceHop = 0;
                        // ознаки кадру (кільцевий буфер: найстаріший відлік — у head)
                        double e = 0; int zc = 0; float prev = 0;
                        for (int k = 0; k < NFFT; k++)
                        {
                            float x = ring[(head + k) % NFFT];
                            e += x * x;
                            if (k > 0 && (x < 0) != (prev < 0)) zc++;
                            prev = x;
                            re[k] = x * win[k]; im[k] = 0;
                        }
                        Fft(re, im);
                        double sumP = 0, sumLog = 0, sumHigh = 0;
                        int bins = NFFT / 2 + 1;
                        for (int k = 0; k < bins; k++)
                        {
                            double p = re[k] * re[k] + im[k] * im[k] + 1e-20;
                            sumP += p; sumLog += Math.Log(p);
                            if (k >= lo && k <= hi) sumHigh += p;
                        }
                        rms.Add((float)Math.Sqrt(e / NFFT + 1e-12));
                        flat.Add((float)(Math.Exp(sumLog / bins) / (sumP / bins + 1e-12)));
                        high.Add((float)(sumHigh / (sumP + 1e-12)));
                        zcr.Add((float)zc / (NFFT - 1));
                    }
                    carry = total - samples * 2;
                    if (carry > 0) buf[0] = buf[total - 1];
                    if (ct.IsCancellationRequested) return;
                }
            }, ct);
            ct.ThrowIfCancellationRequested();

            var res = new Result();
            if (rms.Count >= 8)
            {
                res.Laughter = Segments(rms, flat, high, zcr, true);
                // край вікна сміху теж схожий на оплески — такі шматки відкидаємо
                res.Applause = Segments(rms, flat, high, zcr, false)
                    .Where(a => !res.Laughter.Any(l => a.Start < l.End && a.End > l.Start)).ToList();
            }
            try { File.WriteAllText(cache, Json.Serialize(res)); } catch { }
            return res;
        }

        static List<Segment> Segments(List<float> rms, List<float> flatness, List<float> high, List<float> zcr, bool laughter)
        {
            double spf = (double)HOP / SR;
            var sorted = rms.OrderBy(x => x).ToList();
            double quiet = Math.Max(sorted[(int)(sorted.Count * 0.05)] * 2.0, 0.004);
            int win = Math.Max(8, (int)Math.Round(Win / spf)), step = Math.Max(1, (int)Math.Round(Step / spf));
            double minActive = laughter ? 0.20 : 0.60;
            var pos = new List<Segment>();
            var env = new double[win];
            for (int a = 0; a + win <= rms.Count; a += step)
            {
                int active = 0; double wsum = 0, fl = 0, hr = 0, cr = 0;
                for (int k = 0; k < win; k++)
                {
                    double r = rms[a + k];
                    env[k] = r;
                    if (r > quiet) active++;
                    double w = r + 1e-9;
                    wsum += w; fl += flatness[a + k] * w; hr += high[a + k] * w; cr += zcr[a + k] * w;
                }
                if ((double)active / win < minActive) continue;
                fl /= wsum; hr /= wsum; cr /= wsum;
                double mod = Modulation(env, spf);
                double score;
                if (laughter)
                {
                    if (mod <= 0.38 || !(fl > 0.02 && fl < 0.65) || hr <= 0.30 || !(cr > 0.04 && cr < 0.58)) continue;
                    score = Math.Min(1, hr * 1.6) * (0.45 + Math.Min(1, mod));
                }
                else
                {
                    if (mod >= 0.55 || fl <= 0.05 || hr <= 0.50 || cr <= 0.24) continue;
                    score = Math.Min(1, fl * 4.0) * Math.Min(1, hr * 1.2);
                }
                pos.Add(new Segment { Start = a * spf, End = (a + win) * spf, Score = score, Laughter = laughter });
            }
            var merged = new List<Segment>();
            foreach (var p in pos)
            {
                if (merged.Count > 0 && p.Start - merged[merged.Count - 1].End <= 0.35)
                {
                    var m = merged[merged.Count - 1];
                    m.End = p.End; m.Score = Math.Max(m.Score, p.Score);
                }
                else merged.Add(p);
            }
            double minLen = laughter ? 0.6 : 0.9;
            return merged.Where(s => s.End - s.Start >= minLen).Select(s => new Segment { Start = Math.Round(s.Start, 2), End = Math.Round(s.End, 2), Score = Math.Round(s.Score, 3), Laughter = laughter }).ToList();
        }

        /// <summary>Частка енергії огибаючої в смузі 3–9 Гц (ритм «ха-ха-ха»).</summary>
        static double Modulation(double[] env, double spf)
        {
            int n = env.Length;
            double mean = env.Average();
            double total = 0, band = 0;
            // ДПФ напряму: вікно мале (≈62 відліки)
            for (int k = 0; k <= n / 2; k++)
            {
                double f = k / (n * spf), sr = 0, si = 0;
                for (int t = 0; t < n; t++)
                {
                    double hann = 0.5 - 0.5 * Math.Cos(2 * Math.PI * t / (n - 1));
                    double v = (env[t] - mean) * hann, ang = -2 * Math.PI * k * t / n;
                    sr += v * Math.Cos(ang); si += v * Math.Sin(ang);
                }
                double mag = Math.Sqrt(sr * sr + si * si);
                total += mag;
                if (f >= 3 && f <= 9) band += mag;
            }
            return total > 1e-12 ? band / total : 0;
        }

        /// <summary>Швидке перетворення Фур’є (радикс-2, на місці).</summary>
        static void Fft(double[] re, double[] im)
        {
            int n = re.Length;
            for (int i = 1, j = 0; i < n; i++)
            {
                int bit = n >> 1;
                for (; (j & bit) != 0; bit >>= 1) j ^= bit;
                j ^= bit;
                if (i < j) { double t = re[i]; re[i] = re[j]; re[j] = t; t = im[i]; im[i] = im[j]; im[j] = t; }
            }
            for (int len = 2; len <= n; len <<= 1)
            {
                double ang = -2 * Math.PI / len, wr = Math.Cos(ang), wi = Math.Sin(ang);
                for (int i = 0; i < n; i += len)
                {
                    double cr = 1, ci = 0;
                    for (int k = 0; k < len / 2; k++)
                    {
                        int a = i + k, b = i + k + len / 2;
                        double tr = re[b] * cr - im[b] * ci, ti = re[b] * ci + im[b] * cr;
                        re[b] = re[a] - tr; im[b] = im[a] - ti;
                        re[a] += tr; im[a] += ti;
                        double ncr = cr * wr - ci * wi; ci = cr * wi + ci * wr; cr = ncr;
                    }
                }
            }
        }
    }
}
