using System;
using System.Threading;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace ViralForge
{
    public partial class MainForm
    {
        TextBox clientIdBox, clientSecretBox, outputBox, titleTplBox, descTplBox, tagsTplBox;
        Stepper minNum, maxNum, defClipsNum;
        Dropdown defStyleCombo;
        Toggle faceCheck, hookCheck, coverCheck;

        Page BuildSettingsTab()
        {
            var outer = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, Padding = new Padding(0, 0, 14, 10) };
            outer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            Func<string, string, TableLayoutPanel> group = (title, note) =>
            {
                outer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                var l = Section(title);
                l.Margin = new Padding(4, 4, 3, 6);
                outer.Controls.Add(l, 0, outer.RowStyles.Count - 1);
                var g = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Margin = new Padding(0) };
                g.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                var card = CardOf(g);
                card.Margin = new Padding(0, 0, 0, note == null ? 18 : 4);
                outer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                outer.Controls.Add(card, 0, outer.RowStyles.Count - 1);
                if (note != null)
                {
                    outer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                    var n = Hint(note);
                    n.Margin = new Padding(6, 2, 3, 18);
                    n.Font = Theme.F(9F);
                    outer.Controls.Add(n, 0, outer.RowStyles.Count - 1);
                }
                return g;
            };

            Action<TableLayoutPanel, string, Control> add = (g, label, c) =>
            {
                c.Dock = DockStyle.Fill;
                g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                var l = new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = Theme.Text, Margin = new Padding(3, 4, 18, 4) };
                g.Controls.Add(l, 0, g.RowStyles.Count - 1);
                g.Controls.Add(c, 1, g.RowStyles.Count - 1);
            };
            Action<TableLayoutPanel, Control> addWide = (g, c) =>
            {
                c.Dock = DockStyle.Fill;
                g.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                g.Controls.Add(c, 0, g.RowStyles.Count - 1);
                g.SetColumnSpan(c, 2);
            };

            clientIdBox = new TextBox { Text = settings.ClientId ?? "" };
            clientSecretBox = new TextBox { Text = settings.ClientSecret ?? "", UseSystemPasswordChar = true };
            outputBox = new TextBox { Text = settings.OutputFolder };
            titleTplBox = new TextBox { Text = settings.TitleTemplate };
            descTplBox = new TextBox { Text = settings.DescriptionTemplate, Multiline = true, ScrollBars = ScrollBars.Vertical };
            tagsTplBox = new TextBox { Text = settings.TagsTemplate };
            minNum = new Stepper(110) { Minimum = 10, Maximum = 170, Value = Math.Max(10, Math.Min(170, settings.MinSeconds)) };
            maxNum = new Stepper(110) { Minimum = 15, Maximum = 180, Value = Math.Max(15, Math.Min(180, settings.MaxSeconds)) };
            defClipsNum = new Stepper(110) { Minimum = 1, Maximum = 200, Value = Math.Max(1, Math.Min(200, settings.ClipsPerVideo)) };
            encoderDd = Dd(null, "Авто — відеокарта, якщо є", "Відеокарта", "Процесор");
            encoderDd.SelectedIndex = settings.Encoder == "gpu" ? 1 : settings.Encoder == "cpu" ? 2 : 0;
            encoderInfo = new Label { AutoSize = true, ForeColor = Theme.Secondary, Margin = new Padding(8, 6, 3, 3) };
            powerDd = Dd(null, PowerLevels.Select(p => (object)p[0]).ToArray());
            powerDd.SelectedIndex = Math.Max(0, Array.FindIndex(PowerLevels, p => p[1] == settings.Power.ToString()));
            defStyleCombo = Dd(null);
            defStyleCombo.ItemImage = o => StylePreview.Get(SubtitleStyles.Get(o as string), (int)(120 * Theme.Dpi), (int)(44 * Theme.Dpi));
            foreach (var st in SubtitleStyles.All) defStyleCombo.Items.Add(st.Name);
            defStyleCombo.SelectedItem = settings.SubtitleStyle;
            defStyleCombo.Relayout();
            faceCheck = new Toggle("Кадрувати за обличчям (вбудований детектор Windows)" + (FaceFrame.Available ? "" : " — недоступно на цьому ПК")) { Checked = settings.FaceFraming };
            hookCheck = new Toggle("Показувати заголовок-гачок перші 3 секунди") { Checked = settings.HookTitle };
            coverCheck = new Toggle("Ставити обкладинку (найяскравіший кадр + назва)") { Checked = settings.UploadCover };

            var yt = group("YouTube", "Кожен канал входить через свій Google-акаунт. Щоб додати ще один — натисніть кнопку ще раз і виберіть інший акаунт або канал.");
            var google = new GoogleButton("Увійти через Google");
            google.Click += (s, e) => AddChannel();
            var ytHead = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, AutoSize = true, Margin = new Padding(0, 0, 0, 6) };
            ytHead.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            ytHead.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            accountsTitle = new Label { AutoSize = true, Font = Theme.Semi(10.5F), ForeColor = Theme.Text, Anchor = AnchorStyles.Left, Margin = new Padding(3) };
            ytHead.Controls.Add(accountsTitle, 0, 0);
            google.Anchor = AnchorStyles.Right;
            ytHead.Controls.Add(google, 1, 0);
            accountsList = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, Margin = new Padding(0) };
            accountsList.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            addWide(yt, ytHead);
            addWide(yt, accountsList);
            RefreshAccounts();

            var files = group("Файли", null);
            var browse = Btn("Огляд…", (s, e) =>
            {
                using (var d = new FolderBrowserDialog { SelectedPath = outputBox.Text })
                    if (d.ShowDialog(this) == DialogResult.OK) outputBox.Text = d.SelectedPath;
            }, ButtonKind.Secondary, Glyphs.Folder);
            var outRow = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Margin = new Padding(0) };
            outRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            outRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var outField = new Field(outputBox, 0, null) { Dock = DockStyle.Fill };
            outRow.Controls.Add(outField, 0, 0);
            browse.Anchor = AnchorStyles.Left;
            outRow.Controls.Add(browse, 1, 0);
            add(files, "Папка для кліпів", outRow);

            var tpl = group("Шаблони публікації",
                "Змінні: {hook} — перше речення фрагмента, {source_title}, {source_channel}, {source_url}, {keywords}, {hashtags}, {source_tags}, {n}, {text}");
            add(tpl, "Назва", new Field(titleTplBox, 0, null));
            add(tpl, "Опис", new Field(descTplBox, 86, null));
            add(tpl, "Теги", new Field(tagsTplBox, 0, null));

            var clips = group("Кліпи", null);
            add(clips, "Довжина, с", Row(Lbl("від"), minNum, Lbl("до"), maxNum));
            add(clips, "Кліпів з одного відео", Row(defClipsNum));
            add(clips, "Стиль субтитрів", Row(defStyleCombo));

            var proc = group("Обробка", null);
            addWide(proc, faceCheck);
            addWide(proc, hookCheck);
            addWide(proc, coverCheck);
            add(proc, "Кодування", Row(encoderDd, encoderInfo));
            add(proc, "Потужність", Row(powerDd, Lbl("менше — тихіше й холодніше, але довше")));
            benchInfo = new Label { AutoSize = true, ForeColor = Theme.Secondary, Margin = new Padding(8, 6, 3, 3), MaximumSize = new Size(560, 0) };
            add(proc, "Тест швидкості", Row(Btn("Перевірити кодувальники", (s, e) => RunBench(), ButtonKind.Secondary, Glyphs.Play), benchInfo));
            DetectEncoderInfo();

            // розпізнавання мови і завантаження (з ViralCut 1.6)
            var asr = group("Розпізнавання мови (Whisper)", "Працює на вашому комп’ютері, без ключів. Потрібне для Twitch, TikTok, своїх файлів і відео без субтитрів. Модель завантажується один раз.");
            whisperModeDd = Dd(null, WhisperModes.Select(m => (object)m[0]).ToArray());
            whisperModeDd.SelectedIndex = Math.Max(0, Array.FindIndex(WhisperModes, m => m[1] == settings.WhisperMode));
            whisperModelDd = Dd(null, Whisper.Models.Select(m => (object)(m.Label + " · " + m.SizeMb + " МБ")).ToArray());
            whisperModelDd.SelectedIndex = Math.Max(0, Array.FindIndex(Whisper.Models, m => m.Id == settings.WhisperModel));
            whisperLangDd = Dd(null, Whisper.Languages.Select(m => (object)m[0]).ToArray());
            whisperLangDd.SelectedIndex = Math.Max(0, Array.FindIndex(Whisper.Languages, m => m[1] == settings.WhisperLang));
            whisperInfo = new Label { AutoSize = true, ForeColor = Theme.Secondary, Margin = new Padding(8, 6, 3, 3), MaximumSize = new Size(520, 0) };
            add(asr, "Коли розпізнавати", Row(whisperModeDd));
            add(asr, "Модель", Row(whisperModelDd));
            add(asr, "Мова", Row(whisperLangDd));
            add(asr, "Файли", Row(Btn("Завантажити зараз", (s, e) => DownloadWhisper(), ButtonKind.Secondary, Glyphs.Download), whisperInfo));
            whisperModelDd.SelectedIndexChanged += (s, e) => ShowWhisperState();
            ShowWhisperState();

            var dl = group("Завантаження відео", null);
            qualityDd = Dd(null, Qualities.Select(q => (object)q[0]).ToArray());
            qualityDd.SelectedIndex = Math.Max(0, Array.FindIndex(Qualities, q => q[1] == settings.YouTubeQuality));
            economyCheck = new Toggle("Економний режим для довгих відео (від 25 хв): качати лише звук і потрібні шматки, а не всі години відео") { Checked = settings.EconomyMode, AutoSize = true, Margin = new Padding(3, 6, 3, 6) };
            add(dl, "Якість", Row(qualityDd, Lbl("YouTube, Twitch, TikTok, Instagram, VK, X — усе, що вміє yt-dlp")));
            addWide(dl, economyCheck);

            var link = new LinkLabel { Text = "Сторінка програми", AutoSize = true, LinkColor = Theme.Accent, BackColor = Theme.Bg, ActiveLinkColor = Theme.AccentPressed, LinkBehavior = LinkBehavior.HoverUnderline };
            link.LinkClicked += (s, e) => OpenUrl("https://github.com/" + AppVersion.Repo);
            var footer = Row(Btn("Зберегти налаштування", (s, e) => SaveSettings(), ButtonKind.Primary, Glyphs.Save),
                             Lbl("ViralForge " + AppVersion.Text), link);
            outer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            outer.Controls.Add(footer, 0, outer.RowStyles.Count - 1);
            outer.RowCount = outer.RowStyles.Count;

            var scroll = new ScrollHost(outer);
            return new Page("Налаштування", "Вхід Google, шаблони текстів і параметри нарізки", scroll);
        }

        TableLayoutPanel accountsList;
        Label accountsTitle;

        // Список підключених акаунтів: аватарка, назва, @нікнейм, кнопка «Відключити»
        void RefreshAccounts()
        {
            if (accountsList == null) return;
            accountsList.SuspendLayout();
            foreach (Control c in accountsList.Controls.Cast<Control>().ToList()) c.Dispose();
            accountsList.Controls.Clear();
            accountsList.RowStyles.Clear();
            accountsTitle.Text = settings.Channels.Count == 0 ? "Жодного каналу ще не підключено" : "Підключені канали · " + settings.Channels.Count;
            int i = 0;
            foreach (var ch in settings.Channels)
            {
                var c0 = ch;
                var row = new TableLayoutPanel { ColumnCount = 3, RowCount = 1, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 4) };
                row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                var av = new Avatar { ImagePath = ch.AvatarPath, Letter = string.IsNullOrEmpty(ch.Title) ? "?" : ch.Title.Substring(0, 1).ToUpperInvariant(), Tint = ChannelColor(ch.Id), Anchor = AnchorStyles.Left };
                row.Controls.Add(av, 0, 0);
                var txt = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Anchor = AnchorStyles.Left, Margin = new Padding(0) };
                txt.Controls.Add(new Label { Text = ch.Title, AutoSize = true, Font = Theme.Semi(10.5F), ForeColor = Theme.Text, Margin = new Padding(0) });
                txt.Controls.Add(new Label
                {
                    Text = "● Підключено" + (string.IsNullOrEmpty(ch.Handle) ? "" : " · " + ch.Handle) + " · найкращий час: " + BestTime.Describe(ch),
                    AutoSize = true, ForeColor = Theme.Secondary, Font = Theme.F(9F), Margin = new Padding(0, 2, 0, 0)
                });
                row.Controls.Add(txt, 1, 0);
                var off = Btn("Відключити", (s, e) =>
                {
                    if (MessageBox.Show("Відключити канал «" + c0.Title + "» від ViralForge?", "ViralForge", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
                    settings.Channels.Remove(c0);
                    if (settings.DefaultChannelId == c0.Id) settings.DefaultChannelId = null;
                    settings.Save();
                    RefreshChannels();
                }, ButtonKind.Danger);
                off.Anchor = AnchorStyles.Right;
                row.Controls.Add(off, 2, 0);
                accountsList.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                accountsList.Controls.Add(row, 0, i++);
            }
            accountsList.RowCount = Math.Max(1, i);
            accountsList.ResumeLayout(true);
        }

        Dropdown encoderDd, powerDd;
        Label encoderInfo;
        static readonly string[][] PowerLevels =
        {
            new[] { "100% — максимум", "100" }, new[] { "75%", "75" }, new[] { "50% — тихо", "50" }, new[] { "25% — фоном", "25" },
        };

        Dropdown whisperModeDd, whisperModelDd, whisperLangDd, qualityDd;
        Label whisperInfo;
        Toggle economyCheck;
        bool whisperLoading;
        static readonly string[][] WhisperModes =
        {
            new[] { "Коли немає субтитрів (рекомендовано)", "auto" },
            new[] { "Завжди — точніше за автосубтитри YouTube", "always" },
            new[] { "Ніколи", "off" },
        };
        static readonly string[][] Qualities = { new[] { "Full HD 1080p", "1080" }, new[] { "HD 720p", "720" }, new[] { "480p — швидко", "480" } };

        void ShowWhisperState()
        {
            if (whisperLoading) return;
            var id = Whisper.Models[Math.Max(0, whisperModelDd.SelectedIndex)].Id;
            whisperInfo.Text = Whisper.Installed(id) ? "✓ модель завантажена" : "завантажиться сама при першому розпізнаванні";
        }

        async void DownloadWhisper()
        {
            if (whisperLoading) return;
            whisperLoading = true;
            try
            {
                var id = Whisper.Models[Math.Max(0, whisperModelDd.SelectedIndex)].Id;
                await Whisper.EnsureAsync(id, t => whisperInfo.Text = t, CancellationToken.None);
                whisperLoading = false;
                ShowWhisperState();
            }
            catch (Exception ex) { whisperInfo.Text = "Не вдалося: " + ex.Message; }
            finally { whisperLoading = false; }
        }

        Label benchInfo;
        bool benching;

        async void RunBench()
        {
            if (benching) return;
            if (running) { benchInfo.Text = "Зачекайте, поки закінчиться обробка."; return; }
            benching = true;
            try
            {
                await Tools.EnsureAsync(Log, CancellationToken.None);
                var res = await Encoders.BenchAsync(t => benchInfo.Text = t, CancellationToken.None);
                var cpu = res.First(r => r.Item1 == "libx264").Item2;
                benchInfo.Text = string.Join("\n", res.Where(r => r.Item1 == "libx264" || r.Item2 > 0).Select(r =>
                    Encoders.Label(r.Item1) + ": " + r.Item2.ToString("0") + " кадр/с" +
                    (r.Item1 != "libx264" && cpu > 0 ? " — у " + (r.Item2 / cpu).ToString("0.0") + " раза швидше за процесор" : ""))) +
                    (res.Any(r => r.Item1 != "libx264" && r.Item2 > 0) ? "" : "\nВідеокарта не кодує відео на цьому комп’ютері — працюватиме процесор.");
                DetectEncoderInfo();
                Log("Тест кодувальників: " + benchInfo.Text.Replace("\n", "; "));
            }
            catch (Exception ex) { benchInfo.Text = "Не вдалося: " + ex.Message; }
            finally { benching = false; }
        }

        async void DetectEncoderInfo()
        {
            encoderInfo.Text = "перевіряю відеокарту…";
            try
            {
                if (!File.Exists(Tools.FFmpeg)) { encoderInfo.Text = "перевірю, коли завантажиться FFmpeg"; return; }
                var g = await Encoders.DetectGpuAsync(CancellationToken.None);
                encoderInfo.Text = g == null ? "відеокарта не підтримує кодування — буде процесор" : "знайдено: " + Encoders.Label(g);
            }
            catch (Exception ex) { encoderInfo.Text = ex.Message; }
        }

        void SaveSettings()
        {
            if (maxNum.Value < minNum.Value + 5) maxNum.Value = Math.Min(maxNum.Maximum, minNum.Value + 5);
            settings.ClientId = clientIdBox.Text.Trim();
            settings.ClientSecret = clientSecretBox.Text.Trim();
            settings.OutputFolder = string.IsNullOrWhiteSpace(outputBox.Text) ? new AppSettings().OutputFolder : outputBox.Text.Trim();
            settings.TitleTemplate = titleTplBox.Text;
            settings.DescriptionTemplate = descTplBox.Text;
            settings.TagsTemplate = tagsTplBox.Text;
            settings.MinSeconds = (int)minNum.Value;
            settings.MaxSeconds = (int)maxNum.Value;
            settings.ClipsPerVideo = (int)defClipsNum.Value;
            settings.SubtitleStyle = defStyleCombo.SelectedItem as string ?? settings.SubtitleStyle;
            settings.FaceFraming = faceCheck.Checked;
            settings.HookTitle = hookCheck.Checked;
            settings.UploadCover = coverCheck.Checked;
            settings.Encoder = encoderDd.SelectedIndex == 1 ? "gpu" : encoderDd.SelectedIndex == 2 ? "cpu" : "auto";
            settings.WhisperMode = WhisperModes[Math.Max(0, whisperModeDd.SelectedIndex)][1];
            settings.WhisperModel = Whisper.Models[Math.Max(0, whisperModelDd.SelectedIndex)].Id;
            settings.WhisperLang = Whisper.Languages[Math.Max(0, whisperLangDd.SelectedIndex)][1];
            settings.YouTubeQuality = Qualities[Math.Max(0, qualityDd.SelectedIndex)][1];
            settings.EconomyMode = economyCheck.Checked;
            settings.Power = int.Parse(PowerLevels[Math.Max(0, powerDd.SelectedIndex)][1]);
            Tools.Power = settings.Power;
            try
            {
                Directory.CreateDirectory(settings.OutputFolder);
                settings.Save();
                settings.Recipe.Hook = settings.HookTitle;
                Log("Налаштування збережено.");
                MessageBox.Show("Збережено.", "ViralForge", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "ViralForge", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }
}
