using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ViralForge
{
    // ШІ-помічник (з ViralCut 1.6): чат, що виконує дії — нарізати, змінити рецепт, виправити кліп, порадити
    partial class MainForm
    {
        TableLayoutPanel chatList;
        ScrollHost chatScroll;
        TextBox chatBox;
        Dropdown aiProviderDd;
        TextBox aiBaseBox, aiModelBox, aiKeyBox;
        Label aiStatus;
        Control aiBaseRow, aiKeyRow;
        AButton chatSend;
        bool chatBusy, loadingAi;
        readonly List<KeyValuePair<string, string>> chatHistory = new List<KeyValuePair<string, string>>();
        readonly Stack<Tuple<Recipe, AppSettings>> undoStack = new Stack<Tuple<Recipe, AppSettings>>();

        Page BuildAssistantPage()
        {
            // --- модель ---
            aiProviderDd = Dd("Модель", Assistant.Providers.Select(p => (object)p.Label).ToArray());
            aiBaseBox = new TextBox();
            aiModelBox = new TextBox();
            aiKeyBox = new TextBox { UseSystemPasswordChar = true };
            aiStatus = new Label { AutoSize = true, ForeColor = Theme.Secondary, Margin = new Padding(8, 6, 3, 3), MaximumSize = new Size(620, 0) };
            loadingAi = true;
            aiProviderDd.SelectedIndex = Math.Max(0, Array.FindIndex(Assistant.Providers, p => p.Id == settings.AiProvider));
            aiBaseBox.Text = settings.AiBase ?? "";
            aiModelBox.Text = settings.AiModel ?? "";
            aiKeyBox.Text = string.IsNullOrEmpty(settings.AiKeyProtected) ? "" : AppSettings.Unprotect(settings.AiKeyProtected);
            loadingAi = false;
            aiProviderDd.SelectedIndexChanged += (s, e) =>
            {
                if (loadingAi) return;
                var p = Assistant.Providers[Math.Max(0, aiProviderDd.SelectedIndex)];
                aiBaseBox.Text = p.Base; aiModelBox.Text = p.Model;
                SaveAi();
            };
            foreach (var tb in new[] { aiBaseBox, aiModelBox, aiKeyBox }) tb.Leave += (s, e) => SaveAi();
            var baseField = new Field(aiBaseBox, 0, "http://127.0.0.1:11434/v1") { Width = (int)(300 * Theme.Dpi) };
            var modelField = new Field(aiModelBox, 0, "назва моделі") { Width = (int)(200 * Theme.Dpi) };
            var keyField = new Field(aiKeyBox, 0, "ключ API") { Width = (int)(300 * Theme.Dpi) };
            aiBaseRow = Row(Lbl("Адреса"), baseField, Lbl("модель"), modelField,
                Btn("Знайти локальну модель", (s, e) => FindLocalModel(), ButtonKind.Plain, Glyphs.Refresh));
            aiKeyRow = Row(Lbl("Ключ"), keyField, Btn("Де взяти ключ", (s, e) =>
            {
                var p = Assistant.Providers[Math.Max(0, aiProviderDd.SelectedIndex)];
                if (p.KeyUrl != null) OpenUrl(p.KeyUrl);
            }, ButtonKind.Plain, Glyphs.Link));
            var modelCard = CardOf(Stack(Row(aiProviderDd, aiStatus), 0, aiBaseRow, 0, aiKeyRow, 0));
            modelCard.Margin = new Padding(0, 0, 0, 14);

            // --- чат ---
            chatList = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, Margin = new Padding(0), Padding = new Padding(0, 4, 12, 4) };
            chatList.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            chatScroll = new ScrollHost(chatList);
            var chatCard = CardOf(chatScroll);
            chatCard.Margin = new Padding(0, 0, 0, 12);

            chatBox = new TextBox();
            chatBox.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter && !e.Shift) { e.SuppressKeyPress = true; SendChat(chatBox.Text); }
            };
            chatSend = Btn("Надіслати", (s, e) => SendChat(chatBox.Text), ButtonKind.Accent, Glyphs.Upload);
            var input = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Margin = new Padding(0) };
            input.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            input.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            input.Controls.Add(new Field(chatBox, 0, "Напишіть, що зробити: «наріж 10 кліпів 9:16 без пауз», «зроби субтитри в першому кліпі жовтими»…") { Dock = DockStyle.Fill }, 0, 0);
            input.Controls.Add(chatSend, 1, 0);

            var chips = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = new Padding(0, 8, 0, 0) };
            foreach (var q in new[] { "Наріж 10 кліпів 9:16 без пауз і з музикою", "Зроби субтитри в першому кліпі жовтими", "Покажи кліпи й таймкоди",
                                      "Порадь, коли публікувати", "Постав потужність 50%", "Відміни останню правку" })
            {
                var qq = q;
                chips.Controls.Add(Btn(q, (s, e) => SendChat(qq), ButtonKind.Chip, Glyphs.Sparkle));
            }

            ShowAiState();
            AddBubble(false, "Привіт! Я виконую дії, а не лише раджу: нарізаю відео, змінюю рецепт (формат, паузи, музика, швидкість, субтитри), " +
                             "виправляю текст і стиль кліпу, підказую найкращий час публікації.\n\n" +
                             "Без моделі я розумію прості команди. Щоб говорити вільно, підключіть Ollama чи LM Studio (локально, без ключа) або сервіс за ключем.");
            return new Page("Помічник", "Чат, який виконує дії — без ключа працюють вбудовані правила",
                Stack(modelCard, 0, chatCard, 100, input, 0, chips, 0));
        }

        void ShowAiState()
        {
            var p = Assistant.Providers[Math.Max(0, aiProviderDd.SelectedIndex)];
            aiBaseRow.Visible = p.Id != "rules";
            aiKeyRow.Visible = !p.Keyless;
            aiStatus.Text = p.Id == "rules" ? "Розумію короткі команди українською та російською. Для вільної розмови оберіть модель."
                : p.Keyless ? "Запустіть " + (p.Id == "ollama" ? "Ollama" : "LM Studio") + " на цьому комп’ютері — дані нікуди не передаються."
                : "Текст запитів надсилається сервісу " + p.Label.Replace(" (ключ)", "") + ".";
        }

        void SaveAi()
        {
            if (loadingAi) return;
            var p = Assistant.Providers[Math.Max(0, aiProviderDd.SelectedIndex)];
            settings.AiProvider = p.Id;
            settings.AiBase = aiBaseBox.Text.Trim();
            settings.AiModel = aiModelBox.Text.Trim();
            settings.AiKeyProtected = string.IsNullOrWhiteSpace(aiKeyBox.Text) ? null : AppSettings.Protect(aiKeyBox.Text.Trim());
            try { settings.Save(); } catch { }
            ShowAiState();
        }

        async void FindLocalModel()
        {
            aiStatus.Text = "Шукаю Ollama (11434) і LM Studio (1234)…";
            var r = await Assistant.FindLocalAsync(CancellationToken.None);
            if (r == null) { aiStatus.Text = "Локальної моделі не знайдено. Встановіть Ollama (ollama.com) і виконайте: ollama pull qwen2.5:7b"; return; }
            loadingAi = true;
            aiProviderDd.SelectedIndex = Array.FindIndex(Assistant.Providers, p => p.Id == (r.Item1.Contains("11434") ? "ollama" : "lmstudio"));
            aiBaseBox.Text = r.Item1;
            if (r.Item2.Count > 0 && (string.IsNullOrWhiteSpace(aiModelBox.Text) || !r.Item2.Contains(aiModelBox.Text))) aiModelBox.Text = r.Item2[0];
            loadingAi = false;
            SaveAi();
            aiStatus.Text = "Знайдено: " + r.Item1 + (r.Item2.Count > 0 ? " · моделі: " + string.Join(", ", r.Item2.Take(6)) : " · моделей немає — завантажте хоча б одну");
        }

        void AddBubble(bool user, string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            var maxW = Math.Max(300, chatScroll.Width - (int)(120 * Theme.Dpi));
            var lbl = new Label
            {
                Text = text.Trim(), AutoSize = true, MaximumSize = new Size(Math.Min(maxW, (int)(760 * Theme.Dpi)), 0),
                ForeColor = user ? Color.FromArgb(20, 20, 22) : Theme.Text, BackColor = user ? Theme.Accent : Theme.Fill,
                Padding = new Padding(12, 8, 12, 8), Margin = new Padding(0, 4, 0, 4), Anchor = user ? AnchorStyles.Right : AnchorStyles.Left,
                Font = Theme.F(10F)
            };
            chatList.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            chatList.Controls.Add(lbl, 0, chatList.RowStyles.Count - 1);
            chatList.RowCount = chatList.RowStyles.Count;
            chatScroll.ScrollToEnd();
        }

        async void SendChat(string text)
        {
            text = (text ?? "").Trim();
            if (text.Length == 0 || chatBusy) return;
            chatBox.Clear();
            AddBubble(true, text);
            chatBusy = true;
            chatSend.Enabled = false;
            try
            {
                var cfg = Assistant.ConfigOf(settings);
                if (cfg.Rules)
                {
                    var acts = Assistant.ParseLocal(text);
                    if (acts.Count == 0)
                    {
                        AddBubble(false, "Не зрозумів без моделі. Спробуйте: «наріж 20 кліпів 1:1», «без пауз», «музика фонк», «швидкість 1.25», " +
                                         "«субтитри зверху», «зроби другий кліп жовтим», «потужність 50%», «порадь, коли публікувати». " +
                                         "Або підключіть модель угорі — тоді можна говорити вільно.");
                        return;
                    }
                    var results = new List<string>();
                    foreach (var a in acts) results.Add(await ExecuteAction(a, text));
                    AddBubble(false, string.Join("\n", results.Where(r => !string.IsNullOrEmpty(r))));
                    return;
                }

                // модель: до 6 кроків «дія → результат → наступний крок»
                if (chatHistory.Count == 0) chatHistory.Add(new KeyValuePair<string, string>("system", Assistant.ActionsSpec));
                chatHistory.Add(new KeyValuePair<string, string>("user", text + "\n\n" + ContextSummary()));
                for (int step = 0; step < 6; step++)
                {
                    aiStatus.Text = step == 0 ? "Модель думає…" : "Крок " + (step + 1) + "…";
                    var answer = await Assistant.ChatAsync(cfg, chatHistory, CancellationToken.None);
                    chatHistory.Add(new KeyValuePair<string, string>("assistant", answer));
                    var say = Assistant.StripActions(answer);
                    if (say.Length > 0) AddBubble(false, say);
                    var acts = Assistant.ParseActions(answer);
                    if (acts.Count == 0) break;
                    var results = new List<string>();
                    foreach (var a in acts) results.Add(a.Type + ": " + await ExecuteAction(a, text));
                    AddBubble(false, "✓ " + string.Join("\n✓ ", results));
                    chatHistory.Add(new KeyValuePair<string, string>("user", "Результати дій:\n" + string.Join("\n", results) + "\nЯкщо завдання виконано — коротко підсумуй без нових дій."));
                }
                while (chatHistory.Count > 30) chatHistory.RemoveAt(1);
                ShowAiState();
            }
            catch (Exception ex)
            {
                AddBubble(false, "Помилка: " + ex.Message);
                ShowAiState();
            }
            finally
            {
                chatBusy = false;
                chatSend.Enabled = true;
            }
        }

        /// <summary>Поточний проєкт для «першого кліпу» тощо: вибраний на сторінці «Кліпи» або останній з кліпами.</summary>
        Job ContextJob()
        {
            var sel = SelectedClip();
            if (sel != null) return sel.Item1;
            var f = projectFilter != null && projectFilter.SelectedItem is ComboItem ? ((ComboItem)projectFilter.SelectedItem).Value as Job : null;
            return f ?? jobs.LastOrDefault(j => j.Clips.Count > 0);
        }

        string ContextSummary()
        {
            var r = settings.Recipe;
            var sb = new StringBuilder("[Стан програми] Рецепт: формат " + (r.Aspect ?? "9:16") + ", макет " + (r.Layout ?? "crop") +
                ", субтитри " + (r.Captions ? SubtitleStyles.Get(settings.SubtitleStyle).Name : "вимкнено") + ", паузи " + (r.CutPauses ? "вирізати" : "лишати") +
                ", музика " + Music.Label(r.MusicPath) + ", швидкість " + (r.Speed > 0 ? r.Speed : 1).ToString("0.##", CultureInfo.InvariantCulture) +
                "×, кліпів " + settings.ClipsPerVideo + ". Потужність " + settings.Power + "%.");
            var j = ContextJob();
            if (j != null)
            {
                sb.Append(" Поточний проєкт: «" + j.DisplayName + "», кліпів " + j.Clips.Count + ": ");
                sb.Append(string.Join("; ", j.Clips.Take(30).Select(c => "№" + c.Index + " " + T(c.Start) + "–" + T(c.End) + " «" + (c.Title ?? c.Hook ?? "") + "» " + VirOf(c) + "/100")));
            }
            sb.Append(" Стилі субтитрів: " + string.Join(", ", SubtitleStyles.All.Select(s => s.Name)) + ".");
            return sb.ToString();
        }

        void PushUndo()
        {
            undoStack.Push(Tuple.Create(settings.Recipe.Clone(), (AppSettings)settings.ShallowCopy()));
            while (undoStack.Count > 20) { var arr = undoStack.ToArray(); undoStack.Clear(); foreach (var x in arr.Take(20).Reverse()) undoStack.Push(x); }
        }

        static string MusicKey(string word)
        {
            switch ((word ?? "").ToLowerInvariant())
            {
                case "off": case "none": case "": return null;
                case "lofi": return Music.Key(Music.Builtin[0]);
                case "synth": return Music.Key(Music.Builtin[1]);
                case "phonk": return Music.Key(Music.Builtin[2]);
                case "ambient": return Music.Key(Music.Builtin[3]);
                case "piano": return Music.Key(Music.Builtin[4]);
                default: return Music.Key(Music.Builtin[0]);
            }
        }

        /// <summary>Виконує одну дію з білого списку й повертає короткий результат для чату (і для моделі).</summary>
        async Task<string> ExecuteAction(Assistant.Action a, string question)
        {
            try
            {
                switch (a.Type)
                {
                    case "set_recipe":
                    {
                        PushUndo();
                        var r = settings.Recipe;
                        var done = new List<string>();
                        var asp = a.Str("aspect");
                        if (asp != null && Recipe.Aspects.Any(x => x[1] == asp)) { r.Aspect = asp; done.Add("формат " + asp); }
                        var lay = a.Str("layout");
                        if (lay != null && new[] { "crop", "fit", "stream", "dual", "pip" }.Contains(lay))
                        {
                            r.Layout = lay; done.Add("макет " + lay);
                            if ((lay == "dual" || lay == "pip") && string.IsNullOrEmpty(r.SecondVideo)) done.Add("(оберіть друге відео в «Новому проєкті»)");
                        }
                        if (a.Bool("captions").HasValue) { r.Captions = a.Bool("captions").Value; done.Add(r.Captions ? "субтитри увімкнено" : "без субтитрів"); }
                        if (a.Bool("cut_pauses").HasValue) { r.CutPauses = a.Bool("cut_pauses").Value; done.Add(r.CutPauses ? "без пауз" : "паузи лишаються"); }
                        if (a.Bool("skip_ads").HasValue) { r.SkipAds = a.Bool("skip_ads").Value; done.Add(r.SkipAds ? "без реклами" : "реклама не пропускається"); }
                        if (a.Bool("hook").HasValue) { r.Hook = a.Bool("hook").Value; done.Add(r.Hook ? "з гачком" : "без гачка"); }
                        if (a.Bool("zoom").HasValue) { r.AutoZoom = a.Bool("zoom").Value; done.Add(r.AutoZoom ? "автонаближення" : "без наближення"); }
                        if (a.Bool("colors").HasValue) { r.ColorBoost = a.Bool("colors").Value; done.Add(r.ColorBoost ? "яскраві кольори" : "звичайні кольори"); }
                        if (a.Bool("clean_audio").HasValue) { r.EnhanceAudio = a.Bool("clean_audio").Value; done.Add(r.EnhanceAudio ? "чистий звук" : "звук як є"); }
                        if (a.Args.ContainsKey("music")) { r.MusicPath = MusicKey(a.Str("music")); done.Add("музика: " + Music.Label(r.MusicPath)); }
                        if (a.Num("music_volume").HasValue) { r.MusicVolume = (int)Math.Max(5, Math.Min(60, a.Num("music_volume").Value)); done.Add("гучність музики " + r.MusicVolume + "%"); }
                        if (a.Num("speed").HasValue) { r.Speed = Math.Max(0.8, Math.Min(1.5, a.Num("speed").Value)); done.Add("швидкість " + r.Speed.ToString("0.##", CultureInfo.InvariantCulture) + "×"); }
                        var pos = a.Str("sub_position");
                        if (pos != null) { r.SubPosition = pos == "top" ? "Верх" : pos == "middle" ? "Центр" : "Низ"; done.Add("субтитри: " + r.SubPosition.ToLowerInvariant()); }
                        if (a.Num("sub_size").HasValue) { r.SubSize = (int)Math.Max(70, Math.Min(150, a.Num("sub_size").Value)); done.Add("розмір субтитрів " + r.SubSize + "%"); }
                        var font = a.Str("font");
                        if (font != null)
                        {
                            var f = Fonts.All.FirstOrDefault(x => x.Label.IndexOf(font, StringComparison.OrdinalIgnoreCase) >= 0);
                            if (f != null) { r.FontName = f.Label; done.Add("шрифт " + f.Label); }
                        }
                        var style = a.Str("style");
                        if (style != null)
                        {
                            var st = SubtitleStyles.All.FirstOrDefault(x => x.Name.IndexOf(style, StringComparison.OrdinalIgnoreCase) >= 0);
                            if (st != null) { settings.SubtitleStyle = st.Name; done.Add("стиль «" + st.Name + "»"); }
                        }
                        if (a.Num("clips").HasValue) { settings.ClipsPerVideo = (int)Math.Max(1, Math.Min(200, a.Num("clips").Value)); done.Add("кліпів " + settings.ClipsPerVideo); }
                        if (a.Num("min_len").HasValue) settings.MinSeconds = (int)Math.Max(8, Math.Min(150, a.Num("min_len").Value));
                        if (a.Num("max_len").HasValue) settings.MaxSeconds = (int)Math.Max(settings.MinSeconds + 5, Math.Min(180, a.Num("max_len").Value));
                        if (a.Num("min_len").HasValue || a.Num("max_len").HasValue) done.Add("довжина " + settings.MinSeconds + "–" + settings.MaxSeconds + " с");
                        settings.Save();
                        return done.Count == 0 ? "нічого не змінено" : "Рецепт для нових проєктів: " + string.Join(", ", done) + ".";
                    }
                    case "set_settings":
                    {
                        PushUndo();
                        var done = new List<string>();
                        if (a.Num("power").HasValue) { settings.Power = (int)Math.Max(25, Math.Min(100, Math.Round(a.Num("power").Value / 25) * 25)); Tools.Power = settings.Power; done.Add("потужність " + settings.Power + "%"); }
                        var enc = a.Str("encoder");
                        if (enc == "auto" || enc == "gpu" || enc == "cpu") { settings.Encoder = enc; done.Add("кодування: " + (enc == "cpu" ? "процесор" : enc == "gpu" ? "відеокарта" : "авто")); }
                        var wh = a.Str("whisper");
                        if (wh == "auto" || wh == "always" || wh == "off") { settings.WhisperMode = wh; done.Add("Whisper: " + wh); }
                        var q = a.Str("quality");
                        if (q == "1080" || q == "720" || q == "480") { settings.YouTubeQuality = q; done.Add("якість " + q + "p"); }
                        if (a.Bool("economy").HasValue) { settings.EconomyMode = a.Bool("economy").Value; done.Add(settings.EconomyMode ? "економний режим" : "без економного режиму"); }
                        settings.Save();
                        return done.Count == 0 ? "нічого не змінено" : "Налаштування: " + string.Join(", ", done) + ".";
                    }
                    case "undo":
                    {
                        if (undoStack.Count == 0) return "Немає що скасовувати.";
                        var u = undoStack.Pop();
                        settings.Recipe = u.Item1;
                        settings.CopyFrom(u.Item2);
                        Tools.Power = settings.Power;
                        settings.Save();
                        return "Скасовано останню правку налаштувань.";
                    }
                    case "start_cut":
                    {
                        var url = a.Str("url");
                        if (string.IsNullOrWhiteSpace(url))
                        {
                            var m = System.Text.RegularExpressions.Regex.Match(question ?? "", @"https?://\S+");
                            if (m.Success) url = m.Value.TrimEnd('.', ',', ')');
                        }
                        if (string.IsNullOrWhiteSpace(url)) return "Потрібне посилання на відео — надішліть його в повідомленні.";
                        var rec = settings.Recipe.Clone();
                        var asp = a.Str("aspect");
                        if (asp != null && Recipe.Aspects.Any(x => x[1] == asp)) rec.Aspect = asp;
                        var prompt = a.Str("prompt");
                        if (!string.IsNullOrWhiteSpace(prompt)) rec.AiPrompt = prompt;
                        int count = a.Num("clips").HasValue ? (int)Math.Max(1, Math.Min(200, a.Num("clips").Value)) : settings.ClipsPerVideo;
                        var job = new Job { Url = url, StyleName = settings.SubtitleStyle, ClipCount = count, Recipe = rec, AddedUtc = DateTime.UtcNow,
                                            ChannelId = settings.DefaultChannelId, AutoPublish = false };
                        jobs.Add(job);
                        AppSettings.SaveJobs(jobs);
                        RefreshJobs();
                        LoadThumbsAsync();
                        if (!running) StartStop();
                        return "Почав нарізку: " + count + " кліпів, формат " + (rec.Aspect ?? "9:16") + (rec.AiPrompt != null ? ", ШІ-режим: «" + rec.AiPrompt + "»" : "") + ". Прогрес — на головній.";
                    }
                    case "list_projects":
                        return jobs.Count == 0 ? "Проєктів немає." : string.Join("\n", jobs.Select((j, i) => (i + 1) + ". " + j.DisplayName + " — " + (j.Error != null ? "помилка" : j.Done ? j.Clips.Count + " кліпів" : j.Status ?? "у черзі")));
                    case "list_clips":
                    {
                        var j = ContextJob();
                        if (j == null || j.Clips.Count == 0) return "Готових кліпів ще немає.";
                        return "«" + j.DisplayName + "»:\n" + string.Join("\n", j.Clips.Select(c => "№" + c.Index + "  " + T(c.Start) + "–" + T(c.End) + "  " + VirOf(c) + "/100  " + (c.Title ?? c.Hook ?? "")));
                    }
                    case "get_clip":
                    {
                        var c = ClipByNumber(a);
                        if (c == null) return "Такого кліпу немає.";
                        return "№" + c.Item2.Index + " " + T(c.Item2.Start) + "–" + T(c.Item2.End) + ", стиль «" + (c.Item2.StyleName ?? c.Item1.StyleName ?? settings.SubtitleStyle) +
                               "», текст: " + (c.Item2.EditedText ?? c.Item2.Text ?? "");
                    }
                    case "rerender_clip":
                    {
                        var c = ClipByNumber(a);
                        if (c == null) return "Такого кліпу немає.";
                        if (running) return "Зараз іде обробка черги — спробуйте, коли вона закінчиться.";
                        if (c.Item2.Published) return "Кліп уже опубліковано — змінювати не буду.";
                        var clip = c.Item2;
                        var done = new List<string>();
                        var style = a.Str("style");
                        if (style != null)
                        {
                            var st = SubtitleStyles.All.FirstOrDefault(x => x.Name.IndexOf(style, StringComparison.OrdinalIgnoreCase) >= 0);
                            if (st != null) { clip.StyleName = st.Name; done.Add("стиль «" + st.Name + "»"); }
                        }
                        var text = a.Str("text");
                        if (!string.IsNullOrWhiteSpace(text)) { clip.EditedText = text.Trim(); done.Add("текст субтитрів"); }
                        var s0 = a.Num("start"); var e0 = a.Num("end");
                        if (s0.HasValue && e0.HasValue && e0.Value - s0.Value >= 3) { clip.Start = s0.Value; clip.End = e0.Value; clip.EditedText = null; done.Add("межі " + T(clip.Start) + "–" + T(clip.End)); }
                        running = true;
                        UpdateNav();
                        try { await pipeline.RerenderAsync(c.Item1, clip, CancellationToken.None); }
                        finally { running = false; AppSettings.SaveJobs(jobs); RefreshClips(); UpdateNav(); }
                        return "Кліп №" + clip.Index + " перероблено" + (done.Count > 0 ? ": " + string.Join(", ", done) : "") + ".";
                    }
                    case "advice":
                        return Advice();
                    case "open_page":
                    {
                        var p = a.Str("page") ?? "home";
                        int idx = p == "clips" ? PClips : p == "calendar" ? PCalendar : p == "stats" ? PReport : p == "channels" ? PChannels : p == "log" ? PLog : p == "settings" ? PSettings : PHome;
                        ShowPage(idx);
                        return "Відкрив сторінку.";
                    }
                }
                return "Невідома дія.";
            }
            catch (Exception ex) { return "не вдалося — " + ex.Message; }
        }

        Tuple<Job, ClipItem> ClipByNumber(Assistant.Action a)
        {
            var j = ContextJob();
            if (j == null) return null;
            var n = a.Num("clip_number") ?? a.Num("clip_id");
            if (!n.HasValue) { var sel = SelectedClip(); return sel; }
            var c = j.Clips.FirstOrDefault(x => x.Index == (int)n.Value) ?? (n.Value >= 1 && n.Value <= j.Clips.Count ? j.Clips[(int)n.Value - 1] : null);
            return c == null ? null : Tuple.Create(j, c);
        }

        /// <summary>Порада без моделі: найсильніші кліпи, найкращий час, що підкрутити в рецепті.</summary>
        string Advice()
        {
            var sb = new StringBuilder();
            var j = ContextJob();
            if (j != null && j.Clips.Count > 0)
            {
                var top = j.Clips.OrderByDescending(VirOf).Take(3).ToList();
                sb.Append("Найсильніші кліпи «" + j.DisplayName + "»: " + string.Join(", ", top.Select(c => "№" + c.Index + " (" + VirOf(c) + "/100" + (string.IsNullOrEmpty(c.Reason) ? "" : ", " + c.Reason) + ")")) + ". Публікуйте їх першими.\n");
                var weak = j.Clips.Where(c => VirOf(c) < 70).ToList();
                if (weak.Count > 0) sb.Append("Слабші (" + string.Join(", ", weak.Select(c => "№" + c.Index)) + ") можна не викладати або посилити гачком.\n");
                if (j.Clips.Any(c => string.IsNullOrWhiteSpace(c.Text))) sb.Append("У частини кліпів немає тексту — увімкніть Whisper у налаштуваннях, і субтитри з’являться.\n");
            }
            var ch = settings.FindChannel(settings.DefaultChannelId) ?? settings.Channels.FirstOrDefault();
            if (ch != null)
            {
                var next = BestTime.NextSlotUtc(ch, settings.Published.Where(p => p.ChannelId == ch.Id).Select(p => p.PublishAtUtc), DateTime.UtcNow);
                sb.Append("Найближчий гарний час для «" + ch.Title + "»: " + BestTime.Format(next) + " (за Києвом). " + BestTime.Describe(ch) + "\n");
            }
            else sb.Append("Найкращий час для шортсів в Україні — 17:00–22:00, найсильніші п’ятниця й неділя. Підключіть канал, і я порахую за вашими переглядами.\n");
            var r = settings.Recipe;
            if (!r.CutPauses) sb.Append("Порада: увімкніть «Вирізати паузи» — темп помітно зростає.\n");
            if (!r.Hook) sb.Append("Порада: гачок у перші 3 секунди утримує глядача — увімкніть «Заголовок-гачок».\n");
            if (settings.MaxSeconds > 60) sb.Append("Кліпи до 45–60 с зазвичай досматривають краще.\n");
            return sb.ToString().Trim();
        }
    }
}
