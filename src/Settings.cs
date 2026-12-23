using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace ViralForge
{
    public class AppSettings
    {
        public string ClientId { get; set; }
        public string ClientSecret { get; set; }
        public string OutputFolder { get; set; }
        public string TitleTemplate { get; set; }
        public string DescriptionTemplate { get; set; }
        public string TagsTemplate { get; set; }
        public string SubtitleStyle { get; set; }
        public int ClipsPerVideo { get; set; }
        public int MinSeconds { get; set; }
        public int MaxSeconds { get; set; }
        public bool FaceFraming { get; set; }
        public bool HookTitle { get; set; }
        public Recipe Recipe { get; set; }          // останні вибрані налаштування обробки
        public bool NavCollapsed { get; set; }
        public string GoogleEmail { get; set; }
        public bool RequirePreview { get; set; }
        public bool UploadCover { get; set; }
        public string DefaultChannelId { get; set; }
        public string Encoder { get; set; }          // "auto" | "gpu" | "cpu"
        public string WhisperMode { get; set; }      // "auto" — коли немає субтитрів, "always" — завжди, "off" — ніколи
        public string WhisperModel { get; set; }     // base | small | medium | turbo
        public string WhisperLang { get; set; }      // auto | uk | ru | en …
        public string YouTubeQuality { get; set; }   // 1080 | 720 | 480
        public bool EconomyMode { get; set; }        // довгі відео: качати лише звук і потрібні шматки
        public bool Welcomed { get; set; }           // майстер першого запуску вже показано
        public string Preset { get; set; }           // вибраний готовий стиль (Presets.Id) або null — свій
        public bool ShowChips { get; set; }          // розгорнуте «Тонке налаштування» на головній
        public bool ShowAdvanced { get; set; }       // усі налаштування на сторінці нового проєкту
        // ШІ-помічник (з ViralCut 1.6) — необов’язковий: без нього працюють вбудовані правила
        public string AiProvider { get; set; }       // rules | ollama | lmstudio | openai | deepseek | custom
        public string AiBase { get; set; }
        public string AiModel { get; set; }
        public string AiKeyProtected { get; set; }
        public int Power { get; set; }               // скільки потужності віддавати обробці, %
        public List<ChannelInfo> Channels { get; set; }
        public List<PublishedItem> Published { get; set; }

        public AppSettings()
        {
            OutputFolder = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "ViralForge");
            TitleTemplate = "{hook} #shorts";
            DescriptionTemplate = "{hook}\r\n\r\nПовне відео: {source_url}\r\n\r\n{hashtags} #shorts";
            TagsTemplate = "{keywords}, {source_tags}, shorts";
            SubtitleStyle = SubtitleStyles.All[0].Name;
            ClipsPerVideo = 3;
            MinSeconds = 30;
            MaxSeconds = 60;
            FaceFraming = true;
            HookTitle = true;
            RequirePreview = true;
            UploadCover = true;
            Channels = new List<ChannelInfo>();
            Published = new List<PublishedItem>();
            Recipe = new Recipe();
            NavCollapsed = true;
            Encoder = "auto";
            WhisperMode = "auto"; WhisperModel = "small"; WhisperLang = "auto";
            YouTubeQuality = "1080"; EconomyMode = true;
            AiProvider = "rules";
            Power = 100;
        }

        public static string AppDir
        {
            get
            {
                var d = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ViralForge");
                Directory.CreateDirectory(d);
                return d;
            }
        }

        public static string LocalDir
        {
            get
            {
                var d = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ViralForge");
                Directory.CreateDirectory(d);
                return d;
            }
        }

        static string FilePath { get { return System.IO.Path.Combine(AppDir, "settings.json"); } }
        static string JobsPath { get { return System.IO.Path.Combine(AppDir, "jobs.json"); } }

        public static AppSettings Load()
        {
            AppSettings s = null;
            try
            {
                if (File.Exists(FilePath)) s = Json.Deserialize<AppSettings>(File.ReadAllText(FilePath, Encoding.UTF8));
            }
            catch { }
            if (s == null) s = new AppSettings();
            if (s.Channels == null) s.Channels = new List<ChannelInfo>();
            if (s.Published == null) s.Published = new List<PublishedItem>();
            if (s.Recipe == null) { s.Recipe = new Recipe(); s.Recipe.Hook = s.HookTitle; }
            if (s.MinSeconds < 10) s.MinSeconds = 30;
            if (s.MaxSeconds < s.MinSeconds + 5) s.MaxSeconds = Math.Max(60, s.MinSeconds + 5);
            if (s.ClipsPerVideo < 1) s.ClipsPerVideo = 3;
            if (s.ClipsPerVideo > 200) s.ClipsPerVideo = 200;
            if (s.Power < 25 || s.Power > 100) s.Power = 100;
            if (string.IsNullOrEmpty(s.Encoder)) s.Encoder = "auto";
            if (string.IsNullOrEmpty(s.WhisperMode)) s.WhisperMode = "auto";
            if (string.IsNullOrEmpty(s.WhisperModel)) s.WhisperModel = "small";
            if (string.IsNullOrEmpty(s.WhisperLang)) s.WhisperLang = "auto";
            if (string.IsNullOrEmpty(s.YouTubeQuality)) s.YouTubeQuality = "1080";
            if (string.IsNullOrEmpty(s.Recipe.Aspect)) s.Recipe.Aspect = "9:16";
            if (string.IsNullOrEmpty(s.Recipe.SubPosition)) s.Recipe.SubPosition = "Низ";
            if (s.Recipe.SubSize < 50) s.Recipe.SubSize = 100;
            if (s.Recipe.Speed < 0.8 || s.Recipe.Speed > 1.5) s.Recipe.Speed = 1.0;
            if (s.Recipe.LogoScale < 5 || s.Recipe.LogoScale > 95) s.Recipe.LogoScale = 20;
            if (SubtitleStyles.Find(s.SubtitleStyle) == null) s.SubtitleStyle = SubtitleStyles.All[0].Name;
            return s;
        }

        public void Save()
        {
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, Json.Serialize(this), Encoding.UTF8);
            if (File.Exists(FilePath)) File.Delete(FilePath);
            File.Move(tmp, FilePath);
        }

        public static List<Job> LoadJobs()
        {
            try
            {
                if (File.Exists(JobsPath))
                {
                    var l = Json.Deserialize<List<Job>>(File.ReadAllText(JobsPath, Encoding.UTF8));
                    if (l != null)
                    {
                        foreach (var j in l)
                        {
                            if (j.Clips == null) j.Clips = new List<ClipItem>();
                            if (j.SourceTags == null) j.SourceTags = new List<string>();
                            if (!j.Done && j.Error == null) { j.Status = "В черзі"; j.Progress = 0; }
                        }
                        return l;
                    }
                }
            }
            catch { }
            return new List<Job>();
        }

        public static void SaveJobs(List<Job> jobs)
        {
            try
            {
                var tmp = JobsPath + ".tmp";
                File.WriteAllText(tmp, Json.Serialize(jobs), Encoding.UTF8);
                if (File.Exists(JobsPath)) File.Delete(JobsPath);
                File.Move(tmp, JobsPath);
            }
            catch { }
        }

        // свій Client ID з налаштувань, інакше вбудований у програму
        public string GoogleClientId()
        {
            return !string.IsNullOrWhiteSpace(ClientId) ? ClientId.Trim() : BuiltInGoogle.ClientId;
        }

        public string GoogleClientSecret()
        {
            return !string.IsNullOrWhiteSpace(ClientId) ? (ClientSecret ?? "").Trim() : BuiltInGoogle.ClientSecret;
        }

        public bool HasGoogleClient() { return !string.IsNullOrWhiteSpace(GoogleClientId()); }

        public ChannelInfo FindChannel(string id)
        {
            foreach (var c in Channels) if (c.Id == id) return c;
            return null;
        }

        public object ShallowCopy() { return MemberwiseClone(); }

        /// <summary>Повертає налаштування з копії (скасування правок помічника): лише прості поля, без каналів і списків.</summary>
        public void CopyFrom(AppSettings o)
        {
            foreach (var pi in typeof(AppSettings).GetProperties())
            {
                if (!pi.CanWrite || !pi.CanRead) continue;
                var t = pi.PropertyType;
                if (t.IsPrimitive || t == typeof(string) || t == typeof(decimal) || t.IsEnum) pi.SetValue(this, pi.GetValue(o, null), null);
            }
        }

        public static string Protect(string plain)
        {
            if (string.IsNullOrEmpty(plain)) return null;
            var bytes = ProtectedData.Protect(Encoding.UTF8.GetBytes(plain), null, DataProtectionScope.CurrentUser);
            return Convert.ToBase64String(bytes);
        }

        public static string Unprotect(string enc)
        {
            if (string.IsNullOrEmpty(enc)) return null;
            var bytes = ProtectedData.Unprotect(Convert.FromBase64String(enc), null, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(bytes);
        }
    }
}
