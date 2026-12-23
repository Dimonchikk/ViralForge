using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace ViralForge
{
    /// <summary>
    /// ШІ-помічник (з ViralCut 1.6): чат, який не лише радить, а й виконує дії з білого списку.
    /// Працює з локальною моделлю (Ollama, LM Studio), будь-яким OpenAI-сумісним сервісом за ключем,
    /// або взагалі без моделі — вбудованими правилами.
    /// </summary>
    static class Assistant
    {
        public class Provider
        {
            public string Id, Label, Base, Model, KeyUrl;
            public bool Keyless;
            public Provider(string id, string label, string b, string m, bool keyless, string keyUrl) { Id = id; Label = label; Base = b; Model = m; Keyless = keyless; KeyUrl = keyUrl; }
        }

        public static readonly Provider[] Providers =
        {
            new Provider("rules", "Без моделі — вбудовані правила", "", "", true, null),
            new Provider("ollama", "Ollama (локально, без ключа)", "http://127.0.0.1:11434/v1", "qwen2.5:7b", true, "https://ollama.com/download"),
            new Provider("lmstudio", "LM Studio (локально, без ключа)", "http://127.0.0.1:1234/v1", "", true, "https://lmstudio.ai"),
            new Provider("deepseek", "DeepSeek (ключ)", "https://api.deepseek.com/v1", "deepseek-chat", false, "https://platform.deepseek.com/api_keys"),
            new Provider("openai", "OpenAI (ключ)", "https://api.openai.com/v1", "gpt-4o-mini", false, "https://platform.openai.com/api-keys"),
            new Provider("custom", "Свій OpenAI-сумісний сервер", "", "", false, null),
        };

        public static Provider Find(string id) { return Providers.FirstOrDefault(p => p.Id == id) ?? Providers[0]; }

        public class Action
        {
            public string Type;
            public Dictionary<string, object> Args = new Dictionary<string, object>();
            public string Str(string k) { object v; return Args.TryGetValue(k, out v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : null; }
            public double? Num(string k)
            {
                var s = Str(k); double d;
                return s != null && double.TryParse(s.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : (double?)null;
            }
            public bool? Bool(string k)
            {
                object v; if (!Args.TryGetValue(k, out v) || v == null) return null;
                if (v is bool) return (bool)v;
                var s = v.ToString().ToLowerInvariant();
                return s == "true" || s == "1" || s == "так" || s == "yes" ? true : s == "false" || s == "0" || s == "ні" || s == "no" ? false : (bool?)null;
            }
            public override string ToString() { return Type + (Args.Count > 0 ? " " + Json.Serialize(Args) : ""); }
        }

        public static readonly HashSet<string> Allowed = new HashSet<string>
        {
            "set_recipe", "set_settings", "start_cut", "rerender_clip", "get_clip", "list_clips", "list_projects", "advice", "open_page", "undo"
        };

        public const string ActionsSpec = @"Ти — помічник програми ViralForge, яка нарізає довгі відео на вертикальні шортси й публікує їх на YouTube.
Відповідай коротко українською. Якщо користувач просить щось зробити — виконай дією з цього списку й коротко підтверди.
Доступні дії (лише ці):
{""type"":""set_recipe"",""aspect"":""9:16|4:5|1:1|3:4|2:3|4:3|16:9|21:9"",""layout"":""crop|fit|stream|dual|pip"",""captions"":true|false,
 ""cut_pauses"":true|false,""skip_ads"":true|false,""hook"":true|false,""music"":""off|lofi|synth|phonk|ambient|piano"",""music_volume"":5-60,
 ""speed"":0.8-1.5,""sub_position"":""bottom|middle|top"",""sub_size"":80-140,""font"":""назва шрифту"",""style"":""назва стилю субтитрів"",
 ""clips"":1-200,""min_len"":10-120,""max_len"":15-180,""zoom"":true|false,""colors"":true|false,""clean_audio"":true|false}
{""type"":""set_settings"",""power"":25-100,""encoder"":""auto|gpu|cpu"",""whisper"":""auto|always|off"",""quality"":""1080|720|480"",""economy"":true|false}
{""type"":""start_cut"",""url"":""посилання"",""clips"":1-200,""aspect"":""..."",""prompt"":""що шукати у відео (ШІ-режим)""}
{""type"":""rerender_clip"",""clip_number"":1-200,""style"":""..."",""text"":""повний виправлений текст субтитрів"",""start"":секунди,""end"":секунди}
{""type"":""get_clip"",""clip_number"":1-200}
{""type"":""list_clips""}
{""type"":""list_projects""}
{""type"":""advice""}
{""type"":""open_page"",""page"":""home|clips|calendar|stats|channels|log|settings""}
{""type"":""undo""}
Перед правкою тексту виклич get_clip. «Перший кліп» — clip_number=1 у поточному проєкті.
Якщо дія не потрібна — не додавай її. Наприкінці відповіді додай ОДИН блок:
```json
{""actions"":[{""type"":""..."", ...}]}
```";

        // ---------- розбір дій ----------

        /// <summary>Дії з відповіді моделі: блок ```json …``` або останній JSON з ключем actions.</summary>
        public static List<Action> ParseActions(string text)
        {
            var res = new List<Action>();
            if (string.IsNullOrEmpty(text)) return res;
            var blocks = Regex.Matches(text, @"```(?:json)?\s*(\{[\s\S]*?\})\s*```").Cast<Match>().Select(m => m.Groups[1].Value).ToList();
            if (blocks.Count == 0)
            {
                int i = text.LastIndexOf("{\"actions\"", StringComparison.Ordinal);
                if (i >= 0) blocks.Add(text.Substring(i));
            }
            foreach (var b in blocks)
            {
                object root;
                try { root = Json.Parse(b); } catch { continue; }
                foreach (var a in Json.Arr(root, "actions"))
                {
                    var d = a as Dictionary<string, object>;
                    if (d == null) continue;
                    var type = Json.Str(d, "type");
                    if (type == null || !Allowed.Contains(type)) continue;
                    var act = new Action { Type = type };
                    foreach (var kv in d) if (kv.Key != "type") act.Args[kv.Key] = kv.Value;
                    res.Add(act);
                }
            }
            return res;
        }

        /// <summary>Текст відповіді без службового блоку дій.</summary>
        public static string StripActions(string text)
        {
            if (text == null) return "";
            var t = Regex.Replace(text, @"```(?:json)?\s*\{[\s\S]*?\}\s*```", "").Trim();
            int i = t.LastIndexOf("{\"actions\"", StringComparison.Ordinal);
            if (i >= 0) t = t.Substring(0, i).Trim();
            return t;
        }

        // ---------- без моделі ----------

        static int? Number(string t)
        {
            var m = Regex.Match(t, @"(\d{1,3})");
            if (m.Success) return int.Parse(m.Groups[1].Value);
            var words = new[] { new[] { "двісті|двести", "200" }, new[] { "сто\\b", "100" }, new[] { "п.?ятдесят|пятьдесят", "50" }, new[] { "сорок", "40" }, new[] { "тридцят|тридцать", "30" },
                                new[] { "двадцят|двадцать", "20" }, new[] { "п.?ятнадцят|пятнадцать", "15" }, new[] { "десят", "10" }, new[] { "п.?ят|пять", "5" }, new[] { "три", "3" } };
            foreach (var w in words) if (Regex.IsMatch(t, w[0])) return int.Parse(w[1]);
            return null;
        }

        /// <summary>Розбір частих прохань українською та російською, коли модель не підключено.</summary>
        public static List<Action> ParseLocal(string q)
        {
            var t = (q ?? "").ToLowerInvariant();
            var res = new List<Action>();
            if (t.Trim().Length == 0) return res;
            Func<string, Action> A = type => { var a = new Action { Type = type }; res.Add(a); return a; };

            if (Regex.IsMatch(t, @"(відміни|скасуй|поверни як було|отмени|верни как было)")) { A("undo"); return res; }
            if (Regex.IsMatch(t, @"(покажи|список|які|какие).*(кліп|клип|таймкод)")) { A("list_clips"); return res; }
            if (Regex.IsMatch(t, @"(порад|совет|що краще|что лучше|коли публік|когда публик)")) { A("advice"); return res; }

            var clipNo = Regex.Match(t, @"(\d{1,3})\s*(?:-?(?:й|ий|ій|го|му))?\s*(?:кліп|клип)|(?:кліп|клип)\w*\s*(?:№|номер)?\s*(\d{1,3})");
            int? cn = null;
            if (clipNo.Success) cn = int.Parse(clipNo.Groups[1].Success && clipNo.Groups[1].Value.Length > 0 ? clipNo.Groups[1].Value : clipNo.Groups[2].Value);
            else if (Regex.IsMatch(t, @"(перш|перв)\w*\s+(кліп|клип)")) cn = 1;
            else if (Regex.IsMatch(t, @"(друг|втор)\w*\s+(кліп|клип)")) cn = 2;
            else if (Regex.IsMatch(t, @"(трет)\w*\s+(кліп|клип)")) cn = 3;

            var rec = new Action { Type = "set_recipe" };
            var asp = Regex.Match(t, @"\b(9:16|4:5|1:1|3:4|2:3|4:3|16:9|21:9)\b");
            if (asp.Success) rec.Args["aspect"] = asp.Groups[1].Value;
            if (Regex.IsMatch(t, @"(без пауз|виріж\w* пауз|вырежи пауз|убери пауз|прибер\w* пауз)")) rec.Args["cut_pauses"] = true;
            if (Regex.IsMatch(t, @"(з паузами|с паузами|не вирізай пауз)")) rec.Args["cut_pauses"] = false;
            if (Regex.IsMatch(t, @"(без реклам)")) rec.Args["skip_ads"] = true;
            if (Regex.IsMatch(t, @"(без субтитр)")) rec.Args["captions"] = false;
            else if (Regex.IsMatch(t, @"(з субтитр|с субтитр|увімкни субтитр|включи субтитр)")) rec.Args["captions"] = true;
            if (Regex.IsMatch(t, @"(без музик)")) rec.Args["music"] = "off";
            else if (Regex.IsMatch(t, @"(фонк|phonk)")) rec.Args["music"] = "phonk";
            else if (Regex.IsMatch(t, @"(піаніно|пианино)")) rec.Args["music"] = "piano";
            else if (Regex.IsMatch(t, @"(лоу?-?фай|lo-?fi)")) rec.Args["music"] = "lofi";
            else if (Regex.IsMatch(t, @"(ембієнт|эмбиент|ambient)")) rec.Args["music"] = "ambient";
            else if (Regex.IsMatch(t, @"(музик)")) rec.Args["music"] = "lofi";
            var sp = Regex.Match(t, @"(?:швидк|скорост|прискор|ускор)\w*\s*(?:на|до|в)?\s*(\d[.,]\d+|\d)\s*(?:x|х|×)?");
            if (sp.Success) { double v; if (double.TryParse(sp.Groups[1].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) rec.Args["speed"] = Math.Max(0.8, Math.Min(1.5, v)); }
            if (Regex.IsMatch(t, @"(split|50/50|гра знизу|игра снизу|геймплей)")) rec.Args["layout"] = "dual";
            if (Regex.IsMatch(t, @"(картинка в картинці|картинка в картинке|\bpip\b)")) rec.Args["layout"] = "pip";
            if (Regex.IsMatch(t, @"(розмит|размыт)")) rec.Args["layout"] = "fit";
            if (Regex.IsMatch(t, @"(субтитр\w* (по )?центр|посередин)")) rec.Args["sub_position"] = "middle";
            if (Regex.IsMatch(t, @"(субтитр\w* (з)?верх|сверху)")) rec.Args["sub_position"] = "top";
            if (Regex.IsMatch(t, @"(більш\w* субтитр|крупн\w* субтитр|великі субтитр|больше субтитр)")) rec.Args["sub_size"] = 130;
            if (Regex.IsMatch(t, @"(менш\w* субтитр|дрібн\w* субтитр|меньше субтитр)")) rec.Args["sub_size"] = 85;
            foreach (var st in SubtitleStyles.All)
                if (t.Contains(st.Name.ToLowerInvariant())) { rec.Args["style"] = st.Name; break; }
            if (!rec.Args.ContainsKey("style"))
            {
                if (Regex.IsMatch(t, @"(жовт|желт)")) rec.Args["style"] = "Жовтий акцент";
                else if (Regex.IsMatch(t, @"(зелен|зелён)")) rec.Args["style"] = "Опус (зелений)";
                else if (Regex.IsMatch(t, @"(плашк)")) rec.Args["style"] = "Плашка";
                else if (Regex.IsMatch(t, @"(мінімал|минимал)")) rec.Args["style"] = "Мінімал";
                else if (Regex.IsMatch(t, @"(караоке)")) rec.Args["style"] = "Караоке-заливка";
            }
            if (cn.HasValue && Regex.IsMatch(t, @"(виправ|исправ|зміни|измени|перероб|передел|перерендер|зроби|сделай)"))
            {
                var rr = A("rerender_clip");
                rr.Args["clip_number"] = cn.Value;
                if (rec.Args.ContainsKey("style")) rr.Args["style"] = rec.Args["style"];
                return res;
            }

            var cut = Regex.IsMatch(t, @"(наріж|нарез|поріж|порежь|зроби \d* ?кліп|сделай \d* ?клип)");
            var count = Regex.Match(t, @"(\d{1,3})\s*(кліп|клип|шорт|штук|нарізок|нарезок)");
            if (count.Success) rec.Args["clips"] = Math.Max(1, Math.Min(200, int.Parse(count.Groups[1].Value)));
            if (rec.Args.Count > 0) res.Add(rec);

            var set = new Action { Type = "set_settings" };
            if (Regex.IsMatch(t, @"(потужн|мощност|ліміт|лимит)") && Number(t).HasValue) set.Args["power"] = Math.Max(25, Math.Min(100, Number(t).Value));
            if (Regex.IsMatch(t, @"(відеокарт|видеокарт|gpu)") && !Regex.IsMatch(t, @"(без|не )")) set.Args["encoder"] = "gpu";
            if (Regex.IsMatch(t, @"(процесор|процессор|cpu)") && Regex.IsMatch(t, @"(кодуй|кодируй|лише|только)")) set.Args["encoder"] = "cpu";
            if (Regex.IsMatch(t, @"(економн|экономн)")) set.Args["economy"] = !Regex.IsMatch(t, @"(вимкни|выключи|без)");
            var q2 = Regex.Match(t, @"\b(1080|720|480)\s*p?\b");
            if (q2.Success) set.Args["quality"] = q2.Groups[1].Value;
            if (set.Args.Count > 0) res.Add(set);

            if (cut)
            {
                var sc = A("start_cut");
                var link = Regex.Match(q ?? "", @"https?://\S+");
                if (link.Success) sc.Args["url"] = link.Value.TrimEnd('.', ',', ')');
                if (rec.Args.ContainsKey("clips")) sc.Args["clips"] = rec.Args["clips"];
            }
            var page = Regex.Match(t, @"(відкрий|открой|покажи)\s+(налаштуван|настройк|календар|статистик|канал|журнал|кліпи|клипы|головн)");
            if (page.Success)
            {
                var w = page.Groups[2].Value;
                A("open_page").Args["page"] = w.StartsWith("нала") || w.StartsWith("наст") ? "settings" : w.StartsWith("кал") ? "calendar" : w.StartsWith("стат") ? "stats" :
                    w.StartsWith("кан") ? "channels" : w.StartsWith("жур") ? "log" : w.StartsWith("кл") ? "clips" : "home";
            }
            return res;
        }

        // ---------- модель ----------

        public class Config { public string Base, Model, Key; public bool Rules; }

        public static Config ConfigOf(AppSettings s)
        {
            var p = Find(s.AiProvider);
            return new Config
            {
                Rules = p.Id == "rules",
                Base = !string.IsNullOrWhiteSpace(s.AiBase) ? s.AiBase.Trim().TrimEnd('/') : p.Base,
                Model = !string.IsNullOrWhiteSpace(s.AiModel) ? s.AiModel.Trim() : p.Model,
                Key = string.IsNullOrEmpty(s.AiKeyProtected) ? null : AppSettings.Unprotect(s.AiKeyProtected),
            };
        }

        public static async Task<string> ChatAsync(Config c, List<KeyValuePair<string, string>> messages, CancellationToken ct, double temperature = 0.3)
        {
            if (c.Rules) throw new Exception("Модель не підключена.");
            if (string.IsNullOrEmpty(c.Base)) throw new Exception("Вкажіть адресу сервера моделі.");
            var payload = new Dictionary<string, object>
            {
                { "model", string.IsNullOrEmpty(c.Model) ? "default" : c.Model },
                { "temperature", temperature },
                { "messages", messages.Select(m => new Dictionary<string, object> { { "role", m.Key }, { "content", m.Value } }).ToList() },
            };
            using (var req = new HttpRequestMessage(HttpMethod.Post, c.Base + "/chat/completions"))
            {
                req.Content = new StringContent(Json.Serialize(payload), Encoding.UTF8, "application/json");
                if (!string.IsNullOrEmpty(c.Key)) req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + c.Key);
                using (var cts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    cts.CancelAfter(TimeSpan.FromMinutes(3));
                    HttpResponseMessage resp;
                    try { resp = await Net.Client.SendAsync(req, cts.Token); }
                    catch (TaskCanceledException) { if (ct.IsCancellationRequested) throw; throw new Exception("Модель не відповіла за 3 хвилини."); }
                    catch (HttpRequestException ex) { throw new Exception("Немає з’єднання з " + c.Base + " — " + (ex.InnerException != null ? ex.InnerException.Message : ex.Message)); }
                    using (resp)
                    {
                        var body = await resp.Content.ReadAsStringAsync();
                        if (!resp.IsSuccessStatusCode)
                        {
                            string msg = null;
                            try { msg = Json.Str(Json.Get(Json.Parse(body), "error"), "message"); } catch { }
                            throw new Exception("Модель: " + (int)resp.StatusCode + " " + (msg ?? body.Substring(0, Math.Min(200, body.Length))));
                        }
                        var o = Json.Parse(body);
                        var choice = Json.Arr(o, "choices").FirstOrDefault();
                        return Json.Str(Json.Get(choice, "message"), "content") ?? "";
                    }
                }
            }
        }

        /// <summary>Шукає запущену локальну модель (Ollama, LM Studio) і повертає її адресу та список моделей.</summary>
        public static async Task<Tuple<string, List<string>>> FindLocalAsync(CancellationToken ct)
        {
            foreach (var b in new[] { "http://127.0.0.1:11434/v1", "http://127.0.0.1:1234/v1" })
            {
                try
                {
                    using (var cts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                    {
                        cts.CancelAfter(TimeSpan.FromSeconds(3));
                        using (var resp = await Net.Client.GetAsync(b + "/models", cts.Token))
                        {
                            if (!resp.IsSuccessStatusCode) continue;
                            var o = Json.Parse(await resp.Content.ReadAsStringAsync());
                            var list = Json.Arr(o, "data").Select(m => Json.Str(m, "id")).Where(x => !string.IsNullOrEmpty(x)).ToList();
                            return Tuple.Create(b, list);
                        }
                    }
                }
                catch (OperationCanceledException) { if (ct.IsCancellationRequested) throw; }
                catch { }
            }
            return null;
        }

        /// <summary>
        /// ШІ-режим нарізки (з ViralCut 1.6): модель читає репліки з часом і обирає моменти за описом користувача.
        /// Повертає кліпи або null, якщо модель не впоралась (тоді працює звичайний пошук).
        /// </summary>
        public static async Task<List<ClipItem>> PlanClipsAsync(Config c, List<Word> words, string prompt, int count, int minLen, int maxLen,
                                                              double rangeStart, double rangeEnd, CancellationToken ct)
        {
            if (c.Rules || words.Count < 20) return null;
            var sents = Smart.Sentences(words).Where(s => s.End > rangeStart && (rangeEnd <= 0 || s.Start < rangeEnd)).ToList();
            // ~12 тис. символів, щоб влізло навіть у невелику локальну модель
            var sb = new StringBuilder();
            int stride = Math.Max(1, (int)Math.Ceiling(sents.Sum(s => s.Text.Length + 12) / 12000.0));
            for (int i = 0; i < sents.Count; i += stride)
                sb.Append('[').Append(((int)sents[i].Start).ToString()).Append("] ").Append(sents[i].Text).Append('\n');
            var sys = "Ти монтажер вертикальних кліпів. Обери найкращі самодостатні моменти з транскрипту за запитом користувача. " +
                      "Відповідай ЛИШЕ JSON-масивом: [{\"start\":сек,\"end\":сек,\"title\":\"гачок до 60 символів\",\"reason\":\"чому\"}]. " +
                      "Кожен кліп " + minLen + "–" + maxLen + " с, без перетинів, рівно " + count + " або менше, якщо гідних менше.";
            var user = "Запит: " + (string.IsNullOrWhiteSpace(prompt) ? "найвірусніші моменти" : prompt) + "\n\nТранскрипт (у дужках — секунда початку):\n" + sb;
            string answer;
            try { answer = await ChatAsync(c, new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("system", sys), new KeyValuePair<string, string>("user", user) }, ct, 0.2); }
            catch (OperationCanceledException) { throw; }
            catch { return null; }
            var m = Regex.Match(answer ?? "", @"\[[\s\S]*\]");
            if (!m.Success) return null;
            object arr;
            try { arr = Json.Parse(m.Value); } catch { return null; }
            var list = arr as object[];
            if (list == null && arr is System.Collections.ArrayList) list = ((System.Collections.ArrayList)arr).ToArray();
            if (list == null) return null;
            var res = new List<ClipItem>();
            foreach (var it in list)
            {
                double s = Json.Num(it, "start", -1), e = Json.Num(it, "end", -1);
                if (s < 0 || e <= s) continue;
                if (e - s < minLen) e = s + minLen;
                if (e - s > maxLen) e = s + maxLen;
                // межі — на краях слів, щоб не різати посеред слова
                var first = words.FirstOrDefault(w => w.Start >= s - 0.6);
                var last = words.LastOrDefault(w => w.End <= e + 0.6);
                if (first != null) s = Math.Max(0, first.Start - 0.15);
                if (last != null && last.End > s + minLen * 0.8) e = last.End + 0.25;
                if (res.Any(x => s < x.End && e > x.Start)) continue;
                res.Add(new ClipItem { Start = s, End = e, Hook = Json.Str(it, "title"), Reason = "ШІ: " + (Json.Str(it, "reason") ?? "за запитом"), Score = 1 });
                if (res.Count >= count) break;
            }
            if (res.Count == 0) return null;
            res = res.OrderBy(x => x.Start).ToList();
            for (int i = 0; i < res.Count; i++) { res[i].Index = i + 1; res[i].Virality = Math.Max(70, 95 - i * 2); }
            return res;
        }
    }
}
