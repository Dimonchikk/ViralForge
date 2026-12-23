using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace ViralForge
{
    /// <summary>Вбудована фонова музика (з ViralCut2). Файли лежать у репозиторії й завантажуються, коли їх вибрали.</summary>
    static class Music
    {
        public class Track
        {
            public string File, Title, Note;
            public Track(string f, string t, string n) { File = f; Title = t; Note = n; }
        }

        public static readonly Track[] Builtin =
        {
            new Track("01-lofi-chill.m4a", "Lo-Fi для подкасту", "80 BPM · м’який біт"),
            new Track("02-dark-synth.m4a", "Dark Synth · бізнес", "100 BPM · кіберпульс"),
            new Track("03-phonk-drive.m4a", "Драйв · фонк", "120 BPM · динаміка"),
            new Track("04-deep-ambient.m4a", "Глибокий ембієнт", "атмосфера без ударних"),
            new Track("05-warm-piano.m4a", "М’яке піаніно", "спокійні акорди"),
        };

        const string BaseUrl = "https://raw.githubusercontent.com/" + AppVersion.Repo + "/main/music/";
        const string Prefix = "builtin:";

        public static string Key(Track t) { return Prefix + t.File; }

        public static Track FindBuiltin(string key)
        {
            if (string.IsNullOrEmpty(key) || !key.StartsWith(Prefix)) return null;
            var f = key.Substring(Prefix.Length);
            return Builtin.FirstOrDefault(t => t.File == f);
        }

        public static string Label(string key)
        {
            if (string.IsNullOrEmpty(key)) return "без музики";
            var b = FindBuiltin(key);
            return b != null ? b.Title : Path.GetFileNameWithoutExtension(key);
        }

        /// <summary>Шлях до файлу музики (вбудовану завантажує один раз).</summary>
        public static async Task<string> ResolveAsync(string key, CancellationToken ct)
        {
            if (string.IsNullOrEmpty(key)) return null;
            var b = FindBuiltin(key);
            if (b == null) return File.Exists(key) ? key : null;
            var dir = Path.Combine(AppSettings.LocalDir, "music");
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, b.File);
            if (File.Exists(path) && new FileInfo(path).Length > 10000) return path;
            await Net.DownloadFileAsync(BaseUrl + b.File, path, null, ct);
            return path;
        }
    }
}
