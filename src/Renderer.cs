using System;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ViralForge
{
    static class Renderer
    {
        static string F(double v) { return v.ToString("0.###", CultureInfo.InvariantCulture); }

        public static async Task<Size> ProbeSizeAsync(string video, CancellationToken ct)
        {
            var r = await Tools.RunAsync(Tools.FFprobe,
                "-v error -select_streams v:0 -show_entries stream=width,height -of csv=p=0:s=x " + Tools.Q(video), null, null, ct);
            var line = (r.Output ?? "").Trim().Split('\n')[0].Trim();
            var p = line.Split('x');
            int w, h;
            if (p.Length >= 2 && int.TryParse(p[0], out w) && int.TryParse(p[1], out h)) return new Size(w, h);
            return new Size(1920, 1080);
        }

        public static async Task<double> ProbeDurationAsync(string video, CancellationToken ct)
        {
            var r = await Tools.RunAsync(Tools.FFprobe, "-v error -show_entries format=duration -of csv=p=0 " + Tools.Q(video), null, null, ct);
            double d;
            double.TryParse((r.Output ?? "").Trim().Split('\n')[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out d);
            return d;
        }

        public static async Task<List<string>> ExtractFramesAsync(string video, double start, double dur, string dir, CancellationToken ct, double step = 0, int width = 480)
        {
            Directory.CreateDirectory(dir);
            foreach (var f in Directory.GetFiles(dir, "f_*.jpg")) { try { File.Delete(f); } catch { } }
            if (step <= 0) step = Math.Max(1, dur / 30);
            var args = "-v error -ss " + F(start) + " -t " + F(dur) + " -i " + Tools.Q(video) +
                       " -vf \"fps=1/" + F(step) + ",scale=" + width + ":-2\" -q:v 4 " + Tools.Q(Path.Combine(dir, "f_%03d.jpg"));
            await Tools.RunAsync(Tools.FFmpeg, args, null, null, ct);
            return Directory.GetFiles(dir, "f_*.jpg").OrderBy(x => x).ToList();
        }

        static int Even(double v) { return Math.Max(2, (int)Math.Round(v / 2) * 2); }

        /// <summary>Кадр під потрібний формат: вирізаємо за обличчям (або по центру), а якщо не можна — ціле відео на розмитому фоні.</summary>
        static string CropFilter(Size src, Size outSz, double faceX, string facePath = null, double zoom = 1)
        {
            int W = outSz.Width, H = outSz.Height;
            string scale = ",scale=" + W + ":" + H + ",setsar=1";
            // наближення (з ViralCut2): менший шматок кадру того ж співвідношення, по вертикалі — по центру
            zoom = Math.Max(1, Math.Min(2.5, zoom));
            int cropHz = Even(src.Height / zoom);
            int yOff = Even((src.Height - cropHz) / 2.0);
            int cropW = Even(cropHz * (double)W / H);
            if (cropW <= src.Width && !string.IsNullOrEmpty(facePath))
            {
                // кадр рухається за обличчям: кусково-лінійна траєкторія x(t)
                var pts = new List<double[]>();
                foreach (var part in facePath.Split(';'))
                {
                    var kv = part.Split(':');
                    double t, x;
                    if (kv.Length == 2 && double.TryParse(kv[0], NumberStyles.Float, CultureInfo.InvariantCulture, out t) &&
                        double.TryParse(kv[1], NumberStyles.Float, CultureInfo.InvariantCulture, out x))
                        pts.Add(new[] { t, Math.Max(0, Math.Min(src.Width - cropW, Math.Round(x * src.Width - cropW / 2.0))) });
                }
                if (pts.Count >= 2)
                {
                    string expr = Num(pts[pts.Count - 1][1]);
                    for (int i = pts.Count - 2; i >= 0; i--)
                    {
                        double t0 = pts[i][0], x0 = pts[i][1], t1 = pts[i + 1][0], x1 = pts[i + 1][1];
                        string seg = Math.Abs(x1 - x0) < 0.5 ? Num(x0) : Num(x0) + "+" + Num(x1 - x0) + "*(t-" + Num(t0) + ")/" + Num(Math.Max(0.01, t1 - t0));
                        expr = "if(lt(t," + Num(t1) + ")," + seg + "," + expr + ")";
                    }
                    return "crop=" + cropW + ":" + cropHz + ":x='" + expr + "':y=" + yOff + scale;
                }
            }
            if (cropW <= src.Width)
            {
                double cx = faceX >= 0 ? faceX : 0.5;
                int x = (int)Math.Round(cx * src.Width - cropW / 2.0);
                x = Math.Max(0, Math.Min(src.Width - cropW, x));
                return "crop=" + cropW + ":" + cropHz + ":" + x + ":" + yOff + scale;
            }
            // відео вужче за потрібний формат (вертикальне → квадрат): ріжемо по висоті, якщо втрачаємо не більше половини
            int cropH = Even(src.Width * (double)H / W);
            if (cropH <= src.Height && cropH >= src.Height * 0.5)
                return "crop=" + src.Width + ":" + cropH + ":0:" + Even((src.Height - cropH) / 2.0) + scale;
            return FitFilter(outSz);
        }

        static string FitFilter(Size o)
        {
            string wh = o.Width + ":" + o.Height;
            return "split[a][b];[a]scale=" + wh + ":force_original_aspect_ratio=increase,crop=" + wh + ",boxblur=24:2,eq=brightness=-0.08[bg];" +
                   "[b]scale=" + wh + ":force_original_aspect_ratio=decrease[fg];[bg][fg]overlay=(W-w)/2:(H-h)/2,setsar=1";
        }

        /// <summary>
        /// Макет для стрімів (з ViralCut): зверху вікно камери стримера, знизу гра чи екран.
        /// cam — прямокутник камери у вихідному кадрі.
        /// </summary>
        static string StreamFilter(Size src, Size o, Rectangle cam)
        {
            int W = o.Width, H = o.Height;
            int camH = Even(H * 0.38), gameH = H - camH;
            // камера → під пропорцію W:camH, розширюючи прямокутник навколо центру
            double ar = (double)W / camH;
            double cx = cam.X + cam.Width / 2.0, cy = cam.Y + cam.Height / 2.0;
            double cw = cam.Width, ch = cam.Height;
            if (cw / ch > ar) ch = cw / ar; else cw = ch * ar;
            if (cw > src.Width) { cw = src.Width; ch = cw / ar; }
            if (ch > src.Height) { ch = src.Height; cw = ch * ar; }
            int icw = Even(cw), ich = Even(ch);
            int icx = (int)Math.Max(0, Math.Min(src.Width - icw, cx - icw / 2.0));
            int icy = (int)Math.Max(0, Math.Min(src.Height - ich, cy - ich / 2.0));
            // гра: центр кадру під пропорцію W:gameH
            int gw = Even(src.Height * (double)W / gameH);
            string game;
            if (gw <= src.Width)
                game = "crop=" + gw + ":" + src.Height + ":" + Even((src.Width - gw) / 2.0) + ":0,scale=" + W + ":" + gameH;
            else
                game = "scale=" + W + ":" + gameH + ":force_original_aspect_ratio=decrease,pad=" + W + ":" + gameH + ":(ow-iw)/2:(oh-ih)/2";
            return "split[g0][c0];[c0]crop=" + icw + ":" + ich + ":" + icx + ":" + icy + ",scale=" + W + ":" + camH + ",setsar=1[cam];" +
                   "[g0]" + game + ",setsar=1[game];[cam][game]vstack=inputs=2,setsar=1";
        }

        public static bool StreamFits(Size o) { return o.Width < o.Height * 0.9; }

        /// <summary>Місце для другого відео в режимі «картинка в картинці»: праворуч, над субтитрами.</summary>
        static Rectangle PipRect(Size o)
        {
            bool tall = o.Height > o.Width;
            int w = Even(tall ? o.Width / 3.0 : o.Width * 0.28);
            int h = Even(tall ? w * 4 / 3.0 : w * 9 / 16.0);
            int m = Even(o.Width * 0.04);
            int y = tall ? Even(o.Height * 0.62 - h) : m;
            return new Rectangle(o.Width - w - m, Math.Max(m, y), w, h);
        }

        static readonly Dictionary<string, bool> audioCache = new Dictionary<string, bool>();

        /// <summary>Чи є у файлі звукова доріжка.</summary>
        public static async Task<bool> HasAudioAsync(string video, CancellationToken ct)
        {
            bool has;
            lock (audioCache) if (audioCache.TryGetValue(video, out has)) return has;
            var r = await Tools.RunAsync(Tools.FFprobe, "-v error -select_streams a -show_entries stream=index -of csv=p=0 " + Tools.Q(video), null, null, ct);
            has = r.ExitCode != 0 || !string.IsNullOrWhiteSpace(r.Output);
            lock (audioCache) audioCache[video] = has;
            return has;
        }

        static string Num(double v) { return v.ToString("0.###", CultureInfo.InvariantCulture); }

        static readonly Regex MeanVolRx = new Regex(@"mean_volume:\s*(-?[\d\.]+) dB");
        static readonly Regex SilStartRx = new Regex(@"silence_start:\s*(-?[\d\.]+)");
        static readonly Regex SilEndRx = new Regex(@"silence_end:\s*(-?[\d\.]+)");

        /// <summary>
        /// Паузи всередині кліпу (як silence_gaps у ViralCut): тихіше за середню гучність кліпу на 10 дБ довше 0.45 с.
        /// Повертає план склейки (час відносно початку кліпу) або null, якщо вирізати нічого.
        /// </summary>
        public static async Task<List<Smart.Span>> PauseSpansAsync(string video, double start, double dur, CancellationToken ct)
        {
            var common = "-hide_banner -nostats -ss " + F(start) + " -t " + F(dur) + " -i " + Tools.Q(video) + " -vn -sn -dn ";
            var r1 = await Tools.RunAsync(Tools.FFmpeg, common + "-af volumedetect -f null -", null, null, ct);
            var mv = MeanVolRx.Match((r1.Error ?? "") + (r1.Output ?? ""));
            double mean;
            if (!mv.Success || !double.TryParse(mv.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out mean) || mean < -70) return null;
            double noise = Math.Max(-60, mean - 10);
            var r2 = await Tools.RunAsync(Tools.FFmpeg, common + "-af silencedetect=noise=" + Num(noise) + "dB:d=0.45 -f null -", null, null, ct);
            var text = (r2.Error ?? "") + (r2.Output ?? "");
            var starts = SilStartRx.Matches(text).Cast<Match>().Select(m => double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)).ToList();
            var ends = SilEndRx.Matches(text).Cast<Match>().Select(m => double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)).ToList();
            var gaps = new List<Smart.Span>();
            for (int i = 0; i < starts.Count; i++)
                gaps.Add(new Smart.Span { Start = Math.Max(0, starts[i]), End = i < ends.Count ? Math.Min(dur, ends[i]) : dur });
            // паузи на самих краях кліпу не чіпаємо — межі вже стоять на паузах між реченнями
            gaps = gaps.Where(g => g.End - g.Start >= 0.45 && g.Start > 0.3 && g.End < dur - 0.3).ToList();
            if (gaps.Count == 0) return null;
            var plan = Smart.CutPlan(0, dur, gaps);
            double kept = plan.Sum(x => x.Length);
            if (plan.Count < 2 || dur - kept < 0.4) return null;
            return plan;
        }

        // Автонаближення: кожне друге речення трохи ближче — як ручний монтаж «jump zoom»
        static string ZoomFilter(List<Word> words, double duration, Size o)
        {
            var segs = new List<string>();
            double segStart = 0;
            int n = 0;
            for (int i = 0; i < words.Count; i++)
            {
                bool end = i == words.Count - 1 || Captions.EndsSentence(words[i].Text) || words[i + 1].Start - words[i].End > 0.5;
                if (!end) continue;
                double segEnd = i + 1 < words.Count ? words[i + 1].Start : duration;
                if (n % 2 == 1 && segEnd - segStart > 0.6) segs.Add("between(it," + Num(segStart) + "," + Num(segEnd) + ")");
                segStart = segEnd;
                n++;
                if (segs.Count >= 24) break;
            }
            if (segs.Count == 0)
            {
                for (double t = 4; t < duration && segs.Count < 24; t += 8) segs.Add("between(it," + Num(t) + "," + Num(Math.Min(duration, t + 4)) + ")");
            }
            return "zoompan=z='if(" + string.Join("+", segs) + ",1.12,1)':x='iw/2-(iw/zoom/2)':y='ih/2-(ih/zoom/2)':d=1:s=" + o.Width + "x" + o.Height + ":fps=30";
        }

        static string LogoOverlay(string pos)
        {
            switch (pos)
            {
                case "Ліворуч угорі": return "overlay=48:64";
                case "Ліворуч унизу": return "overlay=48:H-h-260";
                case "Праворуч унизу": return "overlay=W-w-48:H-h-260";
                default: return "overlay=W-w-48:64";
            }
        }

        public static async Task RenderAsync(string video, Size src, ClipItem clip, List<Word> clipWords, SubStyle style,
                                             Recipe recipe, string outPath, Action<int> progress, CancellationToken ct,
                                             string encoder = null, Rectangle cam = default(Rectangle))
        {
            if (recipe == null) recipe = new Recipe();
            var o = Recipe.OutSize(recipe.Aspect);
            if (encoder == null) encoder = "libx264";
            var dir = Path.GetDirectoryName(outPath);
            Directory.CreateDirectory(dir);
            var assName = Path.GetFileNameWithoutExtension(outPath) + ".ass";

            // вирізання пауз (з ViralCut): план склейки й слова під новий час
            List<Smart.Span> spans = null;
            if (recipe.CutPauses)
            {
                try { spans = await PauseSpansAsync(video, clip.Start, clip.Duration, ct); }
                catch (OperationCanceledException) { throw; }
                catch { spans = null; }
            }
            double outDur = spans == null ? clip.Duration : spans.Sum(x => x.Length);
            clip.OutDuration = outDur;
            var words = spans == null ? clipWords : Smart.RemapWords(clipWords, spans);

            // шрифт (з ViralCut): копіюємо файл поруч, щоб libass його знайшов
            string fontsArg = "";
            var font = Fonts.Find(recipe.FontName);
            if (font != null)
            {
                try
                {
                    var fp = await Fonts.EnsureAsync(font, ct);
                    var fdir = Path.Combine(dir, "fonts");
                    Directory.CreateDirectory(fdir);
                    var dst = Path.Combine(fdir, font.File);
                    if (!File.Exists(dst)) File.Copy(fp, dst, true);
                    style = style.With(font.Family, font.Bold);
                    fontsArg = ":fontsdir=fonts";
                }
                catch (OperationCanceledException) { throw; }
                catch { }
            }

            // швидкість (з ViralCut2): 0.8–1.5×, субтитри стискаються разом з відео
            double speed = recipe.Speed >= 0.8 && recipe.Speed <= 1.5 ? recipe.Speed : 1.0;
            bool fast = Math.Abs(speed - 1) >= 0.005;
            double finalDur = outDur / speed;
            clip.OutDuration = finalDur;
            var subWords = !fast ? words : words.Select(w => new Word(w.Start / speed, w.End / speed, w.Text)).ToList();

            var keywords = new HashSet<string>(Metadata.Keywords(clip.Text, 6));
            var capWords = recipe.Captions ? subWords : new List<Word>();
            var hook = recipe.Hook ? clip.Hook : null;
            bool dualLayout = recipe.Layout == "dual" && !string.IsNullOrEmpty(recipe.SecondVideo) && File.Exists(recipe.SecondVideo);
            // у Split 50/50 субтитри внизу закрили б друге відео — ставимо їх на стик половин
            style = style.Placed(dualLayout && (recipe.SubPosition ?? "Низ") == "Низ" ? "Центр" : recipe.SubPosition, recipe.SubSize, o);
            var ass = SubtitleStyles.BuildAss(capWords, style, hook, finalDur, keywords, recipe.HookStyle, o);
            File.WriteAllText(Path.Combine(dir, assName), ass, new UTF8Encoding(false));
            // SRT поруч із кліпом — для TikTok/Reels/YouTube, якщо хочеться субтитри окремим файлом
            try { File.WriteAllText(Path.ChangeExtension(outPath, ".srt"), Captions.ToSrt(subWords), new UTF8Encoding(false)); } catch { }

            // композиція (з ViralCut2): друге відео знизу (Split 50/50) або в куті (картинка в картинці)
            bool second = (recipe.Layout == "dual" || recipe.Layout == "pip") && !string.IsNullOrEmpty(recipe.SecondVideo) && File.Exists(recipe.SecondVideo);
            bool dual = second && dualLayout;
            var mainSize = dual ? new Size(o.Width, Even(o.Height / 2.0)) : o;
            bool logo = !string.IsNullOrEmpty(recipe.LogoPath) && File.Exists(recipe.LogoPath);
            string musicFile = null;
            if (!string.IsNullOrEmpty(recipe.MusicPath))
            {
                try { musicFile = await Music.ResolveAsync(recipe.MusicPath, ct); }
                catch (OperationCanceledException) { throw; }
                catch { musicFile = null; }
            }
            bool hasAudio = await HasAudioAsync(video, ct);

            string frame;
            if (recipe.Layout == "stream" && cam.Width > 0 && StreamFits(o)) frame = StreamFilter(src, o, cam);
            else if (recipe.Layout == "fit") frame = FitFilter(mainSize);
            else frame = CropFilter(src, mainSize, clip.FaceX, recipe.TrackFace ? clip.FacePath : null, clip.Zoom > 0 ? clip.Zoom : 1);
            if (recipe.ColorBoost) frame += ",eq=contrast=1.07:saturation=1.2:brightness=0.015:gamma=0.98,unsharp=5:5:0.45:5:5:0";

            // входи: 0 — відео, далі друге відео, логотип, музика
            var inputs = new StringBuilder(" -ss " + F(clip.Start) + " -t " + F(clip.Duration) + " -i " + Tools.Q(video));
            int next = 1, secIdx = -1, logoIdx = -1, musIdx = -1;
            string lim = " -t " + F(finalDur + 1);   // зациклене друге відео й музика — рівно на довжину кліпу, інакше FFmpeg накопичує кадри в пам'яті
            if (second) { inputs.Append(" -stream_loop -1").Append(lim).Append(" -i ").Append(Tools.Q(recipe.SecondVideo)); secIdx = next++; }
            if (logo) { inputs.Append(" -i ").Append(Tools.Q(recipe.LogoPath)); logoIdx = next++; }
            if (musicFile != null) { inputs.Append(" -stream_loop -1").Append(lim).Append(" -i ").Append(Tools.Q(musicFile)); musIdx = next++; }

            var g = new StringBuilder();
            string v, a = hasAudio ? "0:a" : null;
            if (spans != null)
            {
                // кадр → розрізати на відрізки → склеїти разом зі звуком
                int n = spans.Count;
                g.Append("[0:v]").Append(frame).Append(",split=").Append(n);
                for (int i = 0; i < n; i++) g.Append("[cs").Append(i).Append("]");
                if (a != null)
                {
                    g.Append(";[0:a]asplit=").Append(n);
                    for (int i = 0; i < n; i++) g.Append("[ca").Append(i).Append("]");
                }
                for (int i = 0; i < n; i++)
                {
                    g.Append(";[cs").Append(i).Append("]trim=").Append(Num(spans[i].Start)).Append(":").Append(Num(spans[i].End)).Append(",setpts=PTS-STARTPTS[cv").Append(i).Append("]");
                    if (a != null) g.Append(";[ca").Append(i).Append("]atrim=").Append(Num(spans[i].Start)).Append(":").Append(Num(spans[i].End)).Append(",asetpts=PTS-STARTPTS[cx").Append(i).Append("]");
                }
                g.Append(";");
                for (int i = 0; i < n; i++) { g.Append("[cv").Append(i).Append("]"); if (a != null) g.Append("[cx").Append(i).Append("]"); }
                g.Append("concat=n=").Append(n).Append(":v=1:a=").Append(a != null ? 1 : 0).Append("[vcat]").Append(a != null ? "[acat]" : "");
                v = "vcat"; if (a != null) a = "acat";
            }
            else
            {
                g.Append("[0:v]").Append(frame).Append("[vbase]");
                v = "vbase";
            }
            Action<string, string> chain = (filter, label) => { g.Append(";[").Append(v).Append("]").Append(filter).Append("[").Append(label).Append("]"); v = label; };
            // швидкість — до наближення: zoompan сам розставляє час кадрів і після нього setpts ламає синхронізацію
            if (fast) chain("setpts=PTS/" + Num(speed) + ",fps=30", "vspd");
            if (recipe.AutoZoom) chain(ZoomFilter(subWords, finalDur, mainSize), "vzoom");
            if (second)
            {
                if (dual)
                {
                    int bh = o.Height - mainSize.Height;
                    g.Append(";[").Append(secIdx).Append(":v]scale=").Append(o.Width).Append(":").Append(bh).Append(":force_original_aspect_ratio=increase,crop=")
                     .Append(o.Width).Append(":").Append(bh).Append(",setsar=1,fps=30[sec]");
                    g.Append(";[").Append(v).Append("][sec]vstack=inputs=2,setsar=1[vcomp]");
                }
                else
                {
                    var pr = PipRect(o);
                    g.Append(";[").Append(secIdx).Append(":v]scale=").Append(pr.Width).Append(":").Append(pr.Height).Append(":force_original_aspect_ratio=increase,crop=")
                     .Append(pr.Width).Append(":").Append(pr.Height).Append(",setsar=1,fps=30[sec]");
                    g.Append(";[").Append(v).Append("][sec]overlay=").Append(pr.X).Append(":").Append(pr.Y).Append(":eof_action=repeat:shortest=0[vcomp]");
                }
                v = "vcomp";
            }
            if (logo)
            {
                int lw = Even(o.Width * Math.Max(5, Math.Min(95, recipe.LogoScale > 0 ? recipe.LogoScale : 20)) / 100.0);
                g.Append(";[").Append(logoIdx).Append(":v]scale=").Append(lw).Append(":-1,format=rgba,colorchannelmixer=aa=0.9[lg]");
                g.Append(";[").Append(v).Append("][lg]").Append(LogoOverlay(recipe.LogoPos)).Append("[vlogo]");
                v = "vlogo";
            }
            if (capWords.Count > 0 || hook != null) chain("subtitles=" + assName + fontsArg, "vsub");
            if (recipe.Fades) chain("fade=t=in:st=0:d=0.25,fade=t=out:st=" + Num(Math.Max(0, finalDur - 0.35)) + ":d=0.35", "vfade");
            chain("format=yuv420p", "v");

            // звук: репліки → швидкість → чистий звук → музика з приглушенням → згасання
            string audioMap;
            var voice = new List<string>();
            if (fast) voice.Add("atempo=" + Num(speed));
            if (recipe.EnhanceAudio) voice.Add("highpass=f=70,afftdn=nf=-25,loudnorm=I=-14:TP=-1.5:LRA=11");
            voice.Add("aformat=sample_rates=48000:channel_layouts=stereo");
            var tail = recipe.Fades ? "afade=t=in:st=0:d=0.2,afade=t=out:st=" + Num(Math.Max(0, finalDur - 0.35)) + ":d=0.35" : "anull";
            if (a != null || musIdx >= 0)
            {
                double vol = Math.Max(1, Math.Min(100, recipe.MusicVolume > 0 ? recipe.MusicVolume : 15)) / 100.0;
                if (a != null)
                {
                    g.Append(";[").Append(a).Append("]").Append(string.Join(",", voice));
                    if (musIdx >= 0)
                    {
                        g.Append(recipe.MusicDuck ? ",asplit=2[voice][sc]" : "[voice]");
                        g.Append(";[").Append(musIdx).Append(":a]aformat=sample_rates=48000:channel_layouts=stereo,volume=").Append(Num(vol)).Append("[bgm]");
                        if (recipe.MusicDuck)
                            g.Append(";[bgm][sc]sidechaincompress=threshold=0.025:ratio=6:attack=25:release=320[duck];[voice][duck]");
                        else g.Append(";[voice][bgm]");
                        g.Append("amix=inputs=2:duration=first:dropout_transition=0:normalize=0,").Append(tail).Append("[aout]");
                    }
                    else g.Append(",").Append(tail).Append("[aout]");
                }
                else
                {
                    g.Append(";[").Append(musIdx).Append(":a]aformat=sample_rates=48000:channel_layouts=stereo,volume=").Append(Num(vol))
                     .Append(",atrim=0:").Append(Num(finalDur)).Append(",asetpts=PTS-STARTPTS,").Append(tail).Append("[aout]");
                }
                audioMap = " -map \"[aout]\" -c:a aac -b:a 160k -ar 48000";
            }
            else audioMap = " -an";
            string vf = g.ToString();
            var tmp = outPath + ".tmp.mp4";
            Func<string, string> argsFor = enc => "-y -v error -nostats -progress pipe:1 -filter_threads " + Tools.Threads +
                       inputs + " -filter_complex \"" + vf + "\" -map \"[v]\"" + audioMap + " -sn -dn -t " + F(finalDur) +
                       " " + Encoders.Args(enc) + " -r 30 -movflags +faststart " + Tools.Q(tmp);
            double total = finalDur;
            Action<string> onLine = line =>
            {
                if (line.StartsWith("out_time_ms=") && progress != null)
                {
                    long us;
                    if (long.TryParse(line.Substring(12), out us) && total > 0)
                        progress((int)Math.Min(100, us / 1e6 / total * 100));
                }
            };
            var r = await Tools.RunAsync(Tools.FFmpeg, argsFor(encoder), dir, onLine, ct);
            if ((r.ExitCode != 0 || !File.Exists(tmp)) && encoder != "libx264")
            {
                // відеокарта не впоралась (драйвер, зайнята, стара) — робимо на процесорі
                Encoders.Disable();
                try { File.Delete(tmp); } catch { }
                r = await Tools.RunAsync(Tools.FFmpeg, argsFor("libx264"), dir, onLine, ct);
            }
            if (r.ExitCode != 0 || !File.Exists(tmp))
                throw new Exception("FFmpeg не зміг зробити кліп: " + r.Tail(500));
            if (File.Exists(outPath)) File.Delete(outPath);
            File.Move(tmp, outPath);
        }

        /// <summary>Найяскравіший контрастний кадр.</summary>
        public static int BrightestFrame(List<string> frames)
        {
            int best = -1; double bestScore = -1;
            for (int i = 0; i < frames.Count; i++)
            {
                try
                {
                    using (var bmp = new Bitmap(frames[i]))
                    {
                        double sum = 0, sum2 = 0; int n = 0;
                        for (int y = 0; y < bmp.Height; y += 6)
                            for (int x = 0; x < bmp.Width; x += 6)
                            {
                                var c = bmp.GetPixel(x, y);
                                double l = 0.299 * c.R + 0.587 * c.G + 0.114 * c.B;
                                sum += l; sum2 += l * l; n++;
                            }
                        if (n == 0) continue;
                        double mean = sum / n;
                        double sd = Math.Sqrt(Math.Max(0, sum2 / n - mean * mean));
                        double score = mean * (1 - Math.Max(0, mean - 200) / 55.0) + sd * 0.8;
                        if (score > bestScore) { bestScore = score; best = i; }
                    }
                }
                catch { }
            }
            return best;
        }

        public static async Task MakeCoverAsync(string video, Size src, ClipItem clip, double atSecond, string title, string outPath, CancellationToken ct,
                                                Recipe recipe = null, Rectangle cam = default(Rectangle))
        {
            var raw = outPath + ".raw.jpg";
            var o = Recipe.OutSize(recipe != null ? recipe.Aspect : null);
            string vf;
            if (recipe != null && recipe.Layout == "stream" && cam.Width > 0 && StreamFits(o)) vf = StreamFilter(src, o, cam);
            else if (recipe != null && recipe.Layout == "fit") vf = FitFilter(o);
            else vf = CropFilter(src, o, clip.FaceX, null, clip.Zoom > 0 ? clip.Zoom : 1);
            var args = "-y -v error -ss " + F(clip.Start + atSecond) + " -i " + Tools.Q(video) +
                       " -frames:v 1 -filter_complex \"" + vf + "\" -q:v 2 " + Tools.Q(raw);
            var r = await Tools.RunAsync(Tools.FFmpeg, args, null, null, ct);
            if (!File.Exists(raw)) throw new Exception("Не вдалося зробити обкладинку: " + r.Tail(300));
            await Task.Run(() => DrawTitle(raw, title, outPath));
            try { File.Delete(raw); } catch { }
        }

        static void DrawTitle(string rawPath, string title, string outPath)
        {
            using (var img = Image.FromFile(rawPath))
            using (var bmp = new Bitmap(img.Width, img.Height))
            using (var g = Graphics.FromImage(bmp))
            {
                int W = img.Width, H = img.Height;
                float k = Math.Min(W / 1080f, H / 1920f * 1.6f);   // текст під розмір кадру
                k = Math.Max(0.55f, Math.Min(1.4f, k));
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(img, 0, 0, W, H);
                int shadeH = (int)(H * 0.47);
                using (var shade = new LinearGradientBrush(new Rectangle(0, 0, W, shadeH), Color.FromArgb(170, 0, 0, 0), Color.FromArgb(0, 0, 0, 0), 90f))
                    g.FillRectangle(shade, 0, 0, W, shadeH);

                var text = (title ?? "").Replace("#shorts", "").Trim().ToUpperInvariant();
                if (text.Length > 0)
                {
                    var family = FontFamily.Families.Any(f => f.Name == "Arial Black") ? new FontFamily("Arial Black") : FontFamily.GenericSansSerif;
                    float size = 104 * k;
                    var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Near };
                    var area = new RectangleF(W * 0.055f, H * 0.115f, W * 0.89f, H * 0.47f);
                    var style = family.IsStyleAvailable(FontStyle.Bold) ? FontStyle.Bold : FontStyle.Regular;
                    // зменшуємо, поки текст не влізе
                    while (size > 50 * k)
                    {
                        using (var f = new Font(family, size, style, GraphicsUnit.Pixel))
                        {
                            var m = g.MeasureString(text, f, (int)area.Width, fmt);
                            if (m.Height <= H * 0.32f) break;
                        }
                        size -= 6 * k;
                    }
                    using (var path = new GraphicsPath())
                    {
                        path.AddString(text, family, (int)style, size, area, fmt);
                        using (var pen = new Pen(Color.Black, 16 * k) { LineJoin = LineJoin.Round })
                            g.DrawPath(pen, path);
                        using (var fill = new SolidBrush(Color.FromArgb(255, 255, 229, 0)))
                            g.FillPath(fill, path);
                    }
                }
                var enc = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);
                using (var ps = new EncoderParameters(1))
                {
                    ps.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 90L);
                    bmp.Save(outPath, enc, ps);
                }
            }
        }
    }
}
