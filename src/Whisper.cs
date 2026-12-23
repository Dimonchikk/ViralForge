using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace ViralForge
{
    /// <summary>
    /// Локальне розпізнавання мови (з ViralCut 1.6 і ViralCut2): whisper.cpp на комп’ютері, без ключів і без інтернету після завантаження.
    /// whisper-cli збирається в нашому GitHub Actions (whisper.yml) і лежить у релізі «whisper-bin»; модель — з Hugging Face.
    /// </summary>
    static class Whisper
    {
        public class Model
        {
            public string Id, File, Label;
            public int SizeMb;
            public Model(string id, string file, string label, int mb) { Id = id; File = file; Label = label; SizeMb = mb; }
        }

        public static readonly Model[] Models =
        {
            new Model("base", "ggml-base-q5_1.bin", "Base — швидко", 57),
            new Model("small", "ggml-small-q5_1.bin", "Small — збалансовано", 181),
            new Model("medium", "ggml-medium-q5_0.bin", "Medium — точніше, повільніше", 514),
            new Model("turbo", "ggml-large-v3-turbo-q5_0.bin", "Large v3 Turbo — найточніше", 547),
        };

        public static readonly string[][] Languages =
        {
            new[] { "Визначити автоматично", "auto" },
            new[] { "Українська", "uk" },
            new[] { "Російська", "ru" },
            new[] { "Англійська", "en" },
            new[] { "Польська", "pl" },
            new[] { "Німецька", "de" },
            new[] { "Іспанська", "es" },
        };

        const string BinBase = "https://github.com/" + AppVersion.Repo + "/releases/download/whisper-bin/";
        const string ModelBase = "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/";

        static string Dir { get { var d = Path.Combine(AppSettings.LocalDir, "whisper"); Directory.CreateDirectory(d); return d; } }
        static string CpuExe { get { return Path.Combine(Dir, "whisper-cli.exe"); } }
        static string GpuExe { get { return Path.Combine(Dir, "whisper-cli-vulkan.exe"); } }
        static bool gpuFailed;

        public static Model Find(string id) { return Models.FirstOrDefault(m => m.Id == id) ?? Models[1]; }

        public static bool Installed(string modelId)
        {
            var m = Find(modelId);
            return System.IO.File.Exists(CpuExe) && System.IO.File.Exists(Path.Combine(Dir, m.File));
        }

        /// <summary>Завантажує whisper-cli і модель, якщо їх ще немає.</summary>
        public static async Task EnsureAsync(string modelId, Action<string> log, CancellationToken ct)
        {
            if (!System.IO.File.Exists(CpuExe))
            {
                log("Завантажую Whisper (розпізнавання мови, один раз)…");
                await Net.DownloadFileAsync(BinBase + "whisper-cli.exe", CpuExe, null, ct);
                try { await Net.DownloadFileAsync(BinBase + "whisper-cli-vulkan.exe", GpuExe, null, ct); }
                catch (OperationCanceledException) { throw; }
                catch { }   // версії для відеокарти може не бути — працюємо на процесорі
            }
            var m = Find(modelId);
            var mp = Path.Combine(Dir, m.File);
            if (!System.IO.File.Exists(mp))
            {
                log("Завантажую модель Whisper «" + m.Label + "» (" + m.SizeMb + " МБ, один раз)…");
                int last = -10;
                await Net.DownloadFileAsync(ModelBase + m.File, mp, p => { if (p >= last + 10) { last = p; log("Модель Whisper: " + p + "%"); } }, ct);
            }
        }

        /// <summary>
        /// Розпізнає мову у відрізку відео і повертає слова з часом (секунди від початку відео).
        /// Результат кешується в робочій папці.
        /// </summary>
        public static async Task<List<Word>> TranscribeAsync(string video, double from, double to, string lang, string modelId, string work,
                                                             Action<string> log, Action<int> progress, CancellationToken ct)
        {
            var m = Find(modelId);
            if (string.IsNullOrEmpty(lang)) lang = "auto";
            var key = m.Id + "_" + lang + "_" + ((int)from) + "_" + ((int)to);
            var cache = Path.Combine(work, "whisper_" + key + ".json");
            if (System.IO.File.Exists(cache))
            {
                try { return Json.Deserialize<List<Word>>(System.IO.File.ReadAllText(cache)); } catch { }
            }
            await EnsureAsync(modelId, log, ct);

            var wav = Path.Combine(work, "whisper_audio.wav");
            var args = "-y -v error " + (from > 0 ? "-ss " + Num(from) + " " : "") + "-i " + Tools.Q(video) +
                       (to > from ? " -t " + Num(to - from) : "") + " -vn -ac 1 -ar 16000 -c:a pcm_s16le " + Tools.Q(wav);
            var r = await Tools.RunAsync(Tools.FFmpeg, args, work, null, ct);
            if (!System.IO.File.Exists(wav)) throw new Exception("Не вдалося витягти звук для розпізнавання: " + r.Tail(300));

            var outBase = Path.Combine(work, "whisper_out");
            List<Word> words = null;
            foreach (var exe in new[] { GpuExe, CpuExe })
            {
                if (!System.IO.File.Exists(exe) || (exe == GpuExe && gpuFailed)) continue;
                try { System.IO.File.Delete(outBase + ".json"); } catch { }
                var wa = "-m " + Tools.Q(Path.Combine(Dir, m.File)) + " -f " + Tools.Q(wav) + " -l " + lang +
                         " -t " + Math.Max(1, Tools.Threads) + " -ml 1 -sow -oj -pp -of " + Tools.Q(outBase) + (exe == CpuExe ? " -ng" : "");
                int lastP = -1;
                var res = await Tools.RunAsync(exe, wa, Dir, line =>
                {
                    var mm = Regex.Match(line, @"progress\s*=\s*(\d+)%");
                    if (mm.Success && progress != null)
                    {
                        int p = int.Parse(mm.Groups[1].Value);
                        if (p != lastP) { lastP = p; progress(p); }
                    }
                }, ct);
                if (res.ExitCode == 0 && System.IO.File.Exists(outBase + ".json"))
                {
                    words = Parse(System.IO.File.ReadAllText(outBase + ".json"), from);
                    if (exe == GpuExe) log("Whisper працював на відеокарті (Vulkan).");
                    break;
                }
                if (exe == GpuExe) { gpuFailed = true; log("Whisper на відеокарті не запустився — розпізнаю на процесорі."); }
                else throw new Exception("Whisper не впорався: " + res.Tail(400));
            }
            if (words == null) throw new Exception("Whisper не знайдено.");
            try { System.IO.File.Delete(wav); } catch { }
            try { System.IO.File.WriteAllText(cache, Json.Serialize(words)); } catch { }
            return words;
        }

        /// <summary>Розбирає whisper-cli -oj з -ml 1: кожен сегмент — одне слово. Розділові знаки чіпляємо до попереднього слова.</summary>
        public static List<Word> Parse(string json, double offset)
        {
            var res = new List<Word>();
            var root = Json.Parse(json);
            foreach (var seg in Json.Arr(root, "transcription"))
            {
                var text = (Json.Str(seg, "text") ?? "").Replace("\u00a0", " ");
                if (text.Contains("[") && Regex.IsMatch(text.Trim(), @"^\[.*\]$")) continue;   // [музика], [BLANK_AUDIO]
                var t = text.Trim();
                if (t.Length == 0) continue;
                var off = Json.Get(seg, "offsets");
                double a = Json.Num(off, "from", 0) / 1000.0 + offset, b = Json.Num(off, "to", 0) / 1000.0 + offset;
                bool punctOnly = Regex.IsMatch(t, @"^[\p{P}…]+$");
                bool glue = !text.StartsWith(" ") && res.Count > 0;   // продовження того ж слова (токени)
                if ((punctOnly || glue) && res.Count > 0)
                {
                    res[res.Count - 1].Text += t;
                    res[res.Count - 1].End = Math.Max(res[res.Count - 1].End, b);
                    continue;
                }
                if (punctOnly) continue;
                res.Add(new Word(a, Math.Max(b, a + 0.05), t));
            }
            return res;
        }

        static string Num(double v) { return v.ToString("0.###", CultureInfo.InvariantCulture); }
    }
}
