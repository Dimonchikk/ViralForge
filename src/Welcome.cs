using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ViralForge
{
    /// <summary>Майстер першого запуску: три кроки і три зрозумілі кнопки. F1 — відкрити знову.</summary>
    class WelcomeDialog : Form
    {
        public int Choice; // 0 — посилання, 1 — підключити YouTube, 2 — файл

        static readonly string[][] Steps =
        {
            new[] { "Вставте посилання", "YouTube, Twitch, TikTok, Instagram… або просто перетягніть свій відеофайл у вікно." },
            new[] { "Виберіть, що за відео", "Подкаст, стрім, лекція чи влог — програма сама налаштує кадр, субтитри, звук і ефекти." },
            new[] { "Перегляньте й опублікуйте", "Найкращі кліпи — першими. Поправте текст чи кадр і викладіть на YouTube у найкращий для каналу час." },
        };

        public WelcomeDialog(Font font, Icon icon)
        {
            Text = "Вітаємо у ViralForge";
            Font = font;
            Icon = icon;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(30, 26, 30, 22);
            HandleCreated += (s, e) => Theme.StyleWindow(this);

            int w = (int)(560 * Theme.Dpi);
            var t = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, Dock = DockStyle.Fill, BackColor = Theme.Bg };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, w));

            var logo = new Panel { Width = w, Height = (int)(54 * Theme.Dpi), Margin = new Padding(0, 0, 0, 6) };
            logo.Paint += (s, e) =>
            {
                var g = e.Graphics; Theme.Smooth(g);
                int sz = logo.Height - 6;
                var r = new Rectangle(0, 3, sz, sz);
                using (var p = Theme.Round(r, sz * 0.28f))
                using (var br = new LinearGradientBrush(r, Color.FromArgb(255, 140, 26), Color.FromArgb(214, 40, 160), 45f)) g.FillPath(br, p);
                var ic = Theme.Icons(sz * 0.34f);
                if (ic != null) TextRenderer.DrawText(g, Glyphs.Sparkle, ic, r, Color.White, Theme.Center);
                TextRenderer.DrawText(g, "Вітаємо у ViralForge", Theme.Semi(17F), new Rectangle(sz + 16, 0, logo.Width - sz - 16, logo.Height / 2 + 6), Theme.Text, TextFormatFlags.Left | TextFormatFlags.Bottom | TextFormatFlags.NoPadding);
                TextRenderer.DrawText(g, "Довгі відео — у шортси за три кроки", Theme.F(10F), new Rectangle(sz + 16, logo.Height / 2 + 6, logo.Width - sz - 16, logo.Height / 2), Theme.Secondary, TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPadding);
            };
            t.Controls.Add(logo);

            for (int i = 0; i < Steps.Length; i++)
            {
                int n = i + 1;
                var st = Steps[i];
                var row = new Panel { Width = w, Height = (int)(70 * Theme.Dpi), Margin = new Padding(0, 10, 0, 0) };
                row.Paint += (s, e) =>
                {
                    var g = e.Graphics; Theme.Smooth(g);
                    var card = new Rectangle(0, 0, row.Width - 1, row.Height - 1);
                    Theme.FillRound(g, Theme.Card, card, 14 * Theme.Dpi);
                    int d = (int)(34 * Theme.Dpi);
                    var c = new Rectangle((int)(16 * Theme.Dpi), (row.Height - d) / 2, d, d);
                    using (var b = new SolidBrush(Theme.AccentSoft)) g.FillEllipse(b, c);
                    TextRenderer.DrawText(g, n.ToString(), Theme.Semi(12F), c, Theme.Accent, Theme.Center);
                    int x = c.Right + (int)(14 * Theme.Dpi);
                    TextRenderer.DrawText(g, st[0], Theme.Semi(11F), new Rectangle(x, (int)(12 * Theme.Dpi), row.Width - x - 12, Font.Height + 6), Theme.Text, TextFormatFlags.Left | TextFormatFlags.NoPadding);
                    TextRenderer.DrawText(g, st[1], Theme.F(9.25F), new Rectangle(x, (int)(34 * Theme.Dpi), row.Width - x - 16, row.Height - (int)(36 * Theme.Dpi)), Theme.Secondary, TextFormatFlags.Left | TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
                };
                t.Controls.Add(row);
            }

            var go = new AButton("Почати — вставити посилання", ButtonKind.Primary) { Glyph = Glyphs.Link, HeightFactor = 2.4f };
            go.Click += (s, e) => { Choice = 0; Close(); };
            var file = new AButton("Вибрати файл", ButtonKind.Secondary) { Glyph = Glyphs.File, HeightFactor = 2.4f };
            file.Click += (s, e) => { Choice = 2; Close(); };
            var yt = new AButton("Підключити YouTube", ButtonKind.Plain) { Glyph = Glyphs.Upload, HeightFactor = 2.4f };
            yt.Click += (s, e) => { Choice = 1; Close(); };
            var btns = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = new Padding(0, 20, 0, 0) };
            foreach (var b in new[] { go, file, yt }) { b.Margin = new Padding(0, 0, 10, 0); btns.Controls.Add(b); }
            t.Controls.Add(btns);

            t.Controls.Add(new Label
            {
                Text = "Без ключів ШІ й реєстрації. YouTube потрібен лише для публікації.\nГарячі клавіші: Ctrl+L — посилання · Ctrl+O — файл · Ctrl+1…7 — розділи · F1 — ця підказка",
                AutoSize = true, MaximumSize = new Size(w, 0), ForeColor = Theme.Tertiary, Font = Theme.F(8.75F), Margin = new Padding(0, 16, 0, 0)
            });
            Controls.Add(t);
            AcceptButton = go;
            CancelButton = go;
        }
    }
}
