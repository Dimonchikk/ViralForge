using System;
using System.Linq;

namespace ViralForge
{
    /// <summary>Готові набори налаштувань під тип відео: один клік замість десятка перемикачів.</summary>
    static class Presets
    {
        public class P
        {
            public string Id, Name, Hint, Glyph;
            public Action<Recipe, AppSettings> Apply;
        }

        static void Base(Recipe r)
        {
            r.Captions = true; r.Hook = true; r.EnhanceAudio = true; r.SkipAds = true; r.Fades = true;
            r.MusicPath = null; r.Speed = 1.0; r.SecondVideo = null; r.SubPosition = "Низ"; r.SubSize = 100;
        }

        public static readonly P[] All =
        {
            new P { Id = "talk", Name = "Подкаст, інтерв’ю", Glyph = Glyphs.People,
                Hint = "Кадр за мовцем, без пауз, автонаближення, зелені субтитри",
                Apply = (r, s) => { Base(r); r.Layout = "crop"; r.TrackFace = true; r.CutPauses = true; r.AutoZoom = true; r.ColorBoost = false; s.SubtitleStyle = "Опус (зелений)"; } },
            new P { Id = "stream", Name = "Стрім, гра", Glyph = Glyphs.Play,
                Hint = "Камера зверху, гра знизу, яскраві кольори, жовті субтитри по центру",
                Apply = (r, s) => { Base(r); r.Layout = "stream"; r.TrackFace = false; r.CutPauses = false; r.AutoZoom = false; r.ColorBoost = true; r.SubPosition = "Центр"; s.SubtitleStyle = "Жовтий акцент"; } },
            new P { Id = "lesson", Name = "Лекція, навчання", Glyph = Glyphs.Captions,
                Hint = "Ціле відео на розмитому фоні, без пауз, трохи швидше (1.1×), субтитри на плашці",
                Apply = (r, s) => { Base(r); r.Layout = "fit"; r.TrackFace = false; r.CutPauses = true; r.AutoZoom = false; r.ColorBoost = false; r.Speed = 1.1; s.SubtitleStyle = "Плашка"; } },
            new P { Id = "vlog", Name = "Влог, блог", Glyph = Glyphs.Video,
                Hint = "Фонова музика, яскраві кольори, автонаближення, караоке-субтитри",
                Apply = (r, s) => { Base(r); r.Layout = "crop"; r.TrackFace = true; r.CutPauses = true; r.AutoZoom = true; r.ColorBoost = true; r.MusicPath = Music.Key(Music.Builtin[0]); s.SubtitleStyle = "Караоке"; } },
            new P { Id = "clean", Name = "Мінімум", Glyph = Glyphs.Check,
                Hint = "Лише акуратні субтитри — без гачка, наближень і ефектів",
                Apply = (r, s) => { Base(r); r.Hook = false; r.Fades = false; r.Layout = "crop"; r.TrackFace = true; r.CutPauses = false; r.AutoZoom = false; r.ColorBoost = false; s.SubtitleStyle = "Мінімал"; } },
        };

        public static P Find(string id) { return All.FirstOrDefault(p => p.Id == id); }
    }

    /// <summary>Зрозумілі пояснення помилок замість технічних повідомлень yt-dlp і FFmpeg.</summary>
    static class Errors
    {
        static bool Has(string m, params string[] keys) { return keys.Any(k => m.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0); }

        public static string Friendly(string m)
        {
            if (string.IsNullOrEmpty(m)) return "Щось пішло не так. Подробиці — у «Журналі».";
            if (Has(m, "Private video")) return "Відео приватне. Відкрийте до нього доступ або візьміть інше.";
            if (Has(m, "not a bot")) return "YouTube просить підтвердити, що ви не бот. Зачекайте 15–30 хвилин і натисніть «Обробити заново».";
            if (Has(m, "confirm your age", "age-restricted", "inappropriate for some users")) return "Відео 18+ — YouTube не віддає його без входу. Завантажте файл і додайте з комп’ютера.";
            if (Has(m, "members-only", "Join this channel")) return "Відео лише для спонсорів каналу.";
            if (Has(m, "Premieres in", "live event will begin", "is upcoming")) return "Трансляція або прем’єра ще не почалася.";
            if (Has(m, "HTTP Error 429", "Too Many Requests")) return "Забагато запитів до сайту. Зачекайте трохи й натисніть «Обробити заново».";
            if (Has(m, "Video unavailable", "has been removed", "HTTP Error 404", "does not exist")) return "Відео недоступне або видалене.";
            if (Has(m, "Unsupported URL", "is not a valid URL")) return "Це посилання не схоже на відео. Перевірте адресу.";
            if (Has(m, "No space left", "not enough space", "disk full")) return "Закінчилося місце на диску. Звільніть місце або виберіть іншу папку в «Налаштуваннях».";
            if (Has(m, "Unable to download webpage", "getaddrinfo", "timed out", "Connection reset", "Name or service not known", "No such host", "Network is unreachable"))
                return "Немає зв’язку із сайтом. Перевірте інтернет і натисніть «Обробити заново».";
            if (Has(m, "Invalid data found", "moov atom not found", "could not find codec")) return "Файл пошкоджений або недозаписаний. Спробуйте інший файл.";
            if (Has(m, "Permission denied", "Access is denied", "being used by another process")) return "Файл зайнятий іншою програмою або немає доступу. Закрийте його й спробуйте знову.";
            return m;
        }
    }
}
