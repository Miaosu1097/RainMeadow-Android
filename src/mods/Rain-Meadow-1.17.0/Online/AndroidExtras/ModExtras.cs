using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;
#if MEADOW_STEAM_PROBE
using System.Threading.Tasks;
#endif
namespace RainMeadow
{
    /// <summary>悬浮窗/等待窗里的趣味小提示（配置项 ShowFunTips 控制，默认开；每个窗口打开时随机抽一条，窗内固定）。</summary>
    internal static class FunTips
    {
        private static readonly string[] Tips =
        {
            "2.0这个大版本 我改了100多次",
            "我的创意工坊模组被人说是AI产物，只因用了翻译器",
            "原本雨甸PE 有两位作者，现在只剩我了",
            "蛞蝓猫好可爱!",
            "有任何 bug 请反馈！",
            "我是溪流圣徒派！",
            "感谢你游玩此MOD！",
            "雨甸官方并不知此MOD",
            "蛞蝓的内脏变成了外脏",
            "67",
            "6767 7891 9969",
            "Sex Seven！！！",
            "移动端天堂～",
            "嘿！那是我的蛞蝓猫！",
            "溪流好可爱！",
            "圣徒毛茸茸！",
            "你需要获取蓝果",
            "Wawa~",
            "蛞蝓蛞蝓！",
            "我喜欢他们！",
            "在git仓库上支持我们！",
        };

        internal static bool Enabled
        {
            get
            {
                try
                {
                    var o = RainMeadow.rainMeadowOptions;
                    return o == null || o.ShowFunTips.Value;
                }
                catch { return true; }
            }
        }

        internal static string Pick()
        {
            if (!Enabled) return "";
            try
            {
                string tip = Tips[UnityEngine.Random.Range(0, Tips.Length)];
                try
                {
                    var rw = RWCustom.Custom.rainWorld;
                    if (rw != null && rw.inGameTranslator != null)
                    {
                        string t = rw.inGameTranslator.Translate(tip);
                        if (!string.IsNullOrEmpty(t)) return t;
                    }
                }
                catch { }
                return tip;
            }
            catch { return ""; }
        }
    }

    /// <summary>
    /// 游戏内聊天自动翻译（配置 -> 翻译）。
    /// 仅处理游戏内联机聊天（玩家消息）；Steam 好友私聊不参与。
    /// 收到消息按样式显示；开启“翻译自己发出的消息”后，自己发送时按样式翻译后发送。
    /// </summary>
    internal static class ChatTranslationService
    {
        private static readonly Dictionary<string, string> Cache = new Dictionary<string, string>();
        private const int MaxCache = 600;
        internal static string TestStatus = "";
        internal static bool TestRunning;
        private static string LastError = "";

        private static bool MasterEnabled
        {
            get { try { return RainMeadow.rainMeadowOptions?.AutoTranslateEnabled?.Value == true; } catch { return false; } }
        }
        /// <summary>翻译 API（URL + model）是否已配置，供翻译按钮判断。</summary>
        internal static bool ApiConfigured { get { try { return ApiReady(out _, out _, out _); } catch { return false; } } }
        private static bool ReflectOutgoing
        {
            get { try { return RainMeadow.rainMeadowOptions?.AutoTranslateReflect?.Value == true; } catch { return false; } }
        }
        private static string StyleCode
        {
            get
            {
                try
                {
                    string s = RainMeadow.rainMeadowOptions?.AutoTranslateStyle?.Value ?? "bracket";
                    if (s == "tab" || s == "splice") return "splice";
                    if (s == "bracket" || s == "double" || s == "replace" || s == "custom") return s;
                    return "bracket";
                }
                catch { return "bracket"; }
            }
        }
        private static bool ShowDelay
        {
            get { try { return RainMeadow.rainMeadowOptions?.AutoTranslateShowDelay?.Value == true; } catch { return false; } }
        }
        private static bool ShowMarker
        {
            get { try { return RainMeadow.rainMeadowOptions?.AutoTranslateShowMarker?.Value == true; } catch { return false; } }
        }
        private static string MarkerText
        {
            get { try { return RainMeadow.rainMeadowOptions?.AutoTranslateMarker?.Value ?? ""; } catch { return ""; } }
        }
        private static string CustomFormat
        {
            get
            {
                try
                {
                    string s = RainMeadow.rainMeadowOptions?.AutoTranslateCustomFormat?.Value ?? "";
                    return string.IsNullOrEmpty(s) ? "%a %b" : s;
                }
                catch { return "%a %b"; }
            }
        }
        private static bool Aggressive
        {
            get { try { return RainMeadow.rainMeadowOptions?.AutoTranslateAggressive?.Value == true; } catch { return false; } }
        }
        private static int TimeoutSeconds
        {
            get
            {
                try
                {
                    int v = RainMeadow.rainMeadowOptions?.AutoTranslateTimeoutSeconds?.Value ?? 6;
                    return Mathf.Clamp(v, 1, 60);
                }
                catch { return 6; }
            }
        }
        private static string ReceiveLanguageSetting
        {
            get { try { return RainMeadow.rainMeadowOptions?.AutoTranslateReceiveLanguage?.Value ?? "follow"; } catch { return "follow"; } }
        }
        private static string ReflectLanguageSetting
        {
            get { try { return RainMeadow.rainMeadowOptions?.AutoTranslateTargetLanguage?.Value ?? "eng"; } catch { return "eng"; } }
        }

        private static string CurrentGameLanguage()
        {
            string v = "";
            try { v = RWCustom.Custom.rainWorld?.inGameTranslator?.currentLanguage?.value ?? ""; } catch { }
            v = v.ToLowerInvariant();
            if (v.Contains("chinese") || v.Contains("simpchinese") || v.Contains("tradchinese")) return "chi";
            if (v.Contains("japanese")) return "jap";
            if (v.Contains("korean")) return "kor";
            if (v.Contains("russian")) return "rus";
            if (v.Contains("spanish")) return "spa";
            if (v.Contains("french")) return "fre";
            if (v.Contains("portuguese")) return "por";
            return "eng";
        }

        private static string ReceiveLanguage()
        {
            string code = ReceiveLanguageSetting;
            if (string.IsNullOrEmpty(code) || code == "follow") return CurrentGameLanguage();
            return code;
        }

        private static string ReflectLanguage()
        {
            string code = ReflectLanguageSetting;
            return string.IsNullOrEmpty(code) ? "eng" : code;
        }

        private static string LanguageName(string code)
        {
            switch (code)
            {
                case "chi": return "Simplified Chinese";
                case "jap": return "Japanese";
                case "kor": return "Korean";
                case "rus": return "Russian";
                case "spa": return "Spanish";
                case "fre": return "French";
                case "por": return "Portuguese";
                default: return "English";
            }
        }

        /// <summary>粗粒度判断文本是否已经是目标语言（中日韩俄用字符类型判断，避免多余的翻译请求）。</summary>
        private static bool LooksLikeLanguage(string text, string lang)
        {
            if (string.IsNullOrWhiteSpace(text)) return true;
            int cjk = 0, kana = 0, hangul = 0, cyrillic = 0, latin = 0;
            foreach (char c in text)
            {
                if (c >= 0x4E00 && c <= 0x9FFF) cjk++;
                else if ((c >= 0x3040 && c <= 0x30FF)) kana++;
                else if (c >= 0xAC00 && c <= 0xD7AF) hangul++;
                else if (c >= 0x0400 && c <= 0x04FF) cyrillic++;
                else if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z')) latin++;
            }
            int letters = cjk + kana + hangul + cyrillic + latin;
            if (letters == 0) return false;
            switch (lang)
            {
                case "chi": return cjk > 0 && kana == 0 && hangul == 0 && cjk * 2 >= letters;
                case "jap": return kana > 0;
                case "kor": return hangul > 0;
                case "rus": return cyrillic * 2 >= letters;
                default: return false;
            }
        }

        private static bool SameText(string a, string b)
        {
            if (a == null) a = "";
            if (b == null) b = "";
            var sa = new StringBuilder();
            var sb = new StringBuilder();
            foreach (char c in a) if (char.IsLetterOrDigit(c)) sa.Append(char.ToLowerInvariant(c));
            foreach (char c in b) if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
            return sa.Length > 0 && sa.ToString() == sb.ToString();
        }

        private static string Decorate(string translated, long latencyMs)
        {
            string s = translated ?? "";
            if (ShowMarker)
            {
                string m = MarkerText;
                if (!string.IsNullOrEmpty(m)) s = m + s;
            }
            if (ShowDelay)
            {
                long ms = latencyMs < 0 ? 0 : latencyMs;
                s = s + "(" + ms + "ms)";
            }
            return s;
        }

        private static string ApplyStyle(string original, string decorated, string style)
        {
            switch (style)
            {
                case "replace": return decorated;
                case "splice": return original + decorated;
                case "double": return original;
                case "custom":
                    {
                        string fmt = CustomFormat;
                        var sb = new StringBuilder();
                        for (int i = 0; i < fmt.Length; i++)
                        {
                            char c = fmt[i];
                            if (c == '%' && i + 1 < fmt.Length)
                            {
                                char n = fmt[i + 1];
                                if (n == 'a' || n == 'A') { sb.Append(original); i++; continue; }
                                if (n == 'b' || n == 'B') { sb.Append(decorated); i++; continue; }
                            }
                            sb.Append(c);
                        }
                        string res = sb.ToString();
                        return string.IsNullOrEmpty(res) ? original + "（" + decorated + "）" : res;
                    }
                default:
                    return original + "（" + decorated + "）";
            }
        }

        internal static void RunTest()
        {
            if (TestRunning) return;
            string endpoint, key, model;
            if (!ApiReady(out endpoint, out key, out model))
            {
                LastError = "API URL / model not configured";
                TestStatus = "FAILED: " + LastError;
                return;
            }
            string target = ReceiveLanguage();
            string sample = target == "chi" ? "Hello, this is a translation test." : "你好，这是一次翻译测试。";
            TestRunning = true;
            LastError = "";
            TestStatus = "Testing...";
            Translate(sample, target, (tr, ms) =>
            {
                TestRunning = false;
                if (!string.IsNullOrEmpty(tr)) TestStatus = "OK: " + tr + " (" + ms + "ms)";
                else TestStatus = "FAILED: " + (string.IsNullOrEmpty(LastError) ? "unknown error" : LastError);
                try { Debug.Log("[translate] test result: " + TestStatus); } catch { }
            });
        }

        private static string NormalizeEndpoint(string url)
        {
            url = (url ?? "").Trim();
            if (url.Length == 0) return "";
            if (url.EndsWith("/")) url = url.TrimEnd('/');
            if (url.IndexOf("/chat/completions", StringComparison.OrdinalIgnoreCase) >= 0) return url;
            if (url.EndsWith("/v1")) return url + "/chat/completions";
            return url + "/v1/chat/completions";
        }

        private static bool ApiReady(out string endpoint, out string key, out string model)
        {
            endpoint = ""; key = ""; model = "";
            try
            {
                var o = RainMeadow.rainMeadowOptions;
                if (o == null) return false;
                endpoint = NormalizeEndpoint(o.TranslationApiUrl.Value);
                key = (o.TranslationApiKey.Value ?? "").Trim();
                model = (o.TranslationApiModel.Value ?? "").Trim();
                return endpoint.Length > 0 && model.Length > 0;
            }
            catch { return false; }
        }

        private static bool Run(IEnumerator co)
        {
            try
            {
                var rw = RWCustom.Custom.rainWorld;
                if (rw != null) { rw.StartCoroutine(co); return true; }
            }
            catch { }
            return false;
        }

        private static string CacheKey(string lang, string text) => lang + "|" + text;

        private static bool TryCached(string lang, string text, out string result)
        {
            lock (Cache) return Cache.TryGetValue(CacheKey(lang, text), out result);
        }

        private static void CacheStore(string lang, string text, string result)
        {
            if (string.IsNullOrEmpty(result)) return;
            lock (Cache)
            {
                if (Cache.Count >= MaxCache) Cache.Clear();
                Cache[CacheKey(lang, text)] = result;
            }
        }

        private static void Translate(string text, string targetLang, Action<string?, long> done)
        {
            if (string.IsNullOrWhiteSpace(text)) { done(null, 0); return; }
            string key = CacheKey(targetLang, text);
            lock (Cache)
            {
                if (Cache.TryGetValue(key, out string cached)) { done(cached, 0); return; }
            }
            // 绝不能因为协程没启动/抛异常就把消息卡住：启动失败要立刻回调，让原文照常显示。
            bool started = false;
            try { started = Run(CoTranslate(text, targetLang, done)); }
            catch (Exception e) { Debug.Log("[translate] start fail " + e.GetType().Name); }
            if (!started)
            {
                LastError = "coroutine not started";
                done(null, 0);
            }
        }

        private static bool HasTranslatableLetters(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            for (int i = 0; i < text.Length; i++)
                if (char.IsLetter(text[i])) return true;
            return false;
        }

        private static IEnumerator CoTranslate(string text, string targetLang, Action<string?, long> done)
        {
            string endpoint, key, model;
            if (!ApiReady(out endpoint, out key, out model))
            {
                LastError = "API URL / model not configured";
                done(null, 0);
                yield break;
            }
            LastError = "";
            string langName = LanguageName(targetLang);
            string systemPrompt = Aggressive
                ? "Translate the chat message into " + langName + ". If it is short slang or an abbreviation such as 'afk' or 'lol', translate its actual meaning naturally. Translate EVERY part of the message: never leave English or other foreign words untranslated unless they are proper names, Steam IDs, URLs or numbers. If the whole message is already entirely in " + langName + ", output the original unchanged. Output only the translation."
                : "Translate the chat message into " + langName + ". Translate every part of it: keep only proper names, Steam IDs, URLs and numbers unchanged, and translate everything else. If the whole message is already entirely in " + langName + ", output the original unchanged. Output only the translation.";
            JObject payload = new JObject
            {
                ["model"] = model,
                ["messages"] = new JArray
                {
                    new JObject { ["role"] = "system", ["content"] = systemPrompt },
                    new JObject { ["role"] = "user", ["content"] = text }
                },
                ["temperature"] = 0.1,
                ["max_tokens"] = 160
            };

            string result = null;
            UnityWebRequest req = null;
            float start = Time.realtimeSinceStartup;
            int timeoutSec = TimeoutSeconds;
            try
            {
                byte[] body = Encoding.UTF8.GetBytes(payload.ToString(Formatting.None));
                req = new UnityWebRequest(endpoint, "POST");
                req.uploadHandler = new UploadHandlerRaw(body);
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type", "application/json");
                if (!string.IsNullOrEmpty(key)) req.SetRequestHeader("Authorization", "Bearer " + key);
                req.timeout = timeoutSec;
            }
            catch (Exception e)
            {
                Debug.Log("[translate] request setup fail: " + e.GetType().Name);
                LastError = "request setup failed (" + e.GetType().Name + ")";
                try { req?.Dispose(); } catch { }
                done(null, 0);
                yield break;
            }

            var op = req.SendWebRequest();
            while (!op.isDone && Time.realtimeSinceStartup - start < timeoutSec) yield return null;
            long latency = (long)Math.Round((Time.realtimeSinceStartup - start) * 1000f);

            if (!op.isDone)
            {
                LastError = "timeout after " + timeoutSec + "s";
                Debug.Log("[translate] request timed out after " + timeoutSec + "s, discarding");
                try { req.Abort(); } catch { }
                try { req.Dispose(); } catch { }
                done(null, latency);
                yield break;
            }

            try
            {
                if (req.result == UnityWebRequest.Result.Success)
                {
                    string raw = req.downloadHandler != null ? (req.downloadHandler.text ?? "") : "";
                    try
                    {
                        var obj = JObject.Parse(raw);
                        JToken? tok = obj.SelectToken("choices[0].message.content")
                                      ?? obj.SelectToken("choices[0].text")
                                      ?? obj.SelectToken("output_text");
                        if (tok != null) result = tok.ToString();
                    }
                    catch (Exception e)
                    {
                        LastError = "bad response (" + e.GetType().Name + ")";
                        Debug.Log("[translate] response parse fail: " + e.GetType().Name + " raw=" + (raw.Length > 160 ? raw.Substring(0, 160) : raw));
                    }
                    if (string.IsNullOrEmpty(result) && string.IsNullOrEmpty(LastError)) LastError = "empty response";
                }
                else
                {
                    string raw = req.downloadHandler != null ? (req.downloadHandler.text ?? "") : "";
                    string detail = "";
                    try
                    {
                        var errObj = JObject.Parse(raw);
                        detail = errObj.SelectToken("error.message")?.ToString() ?? "";
                        int cut = detail.IndexOf(" (request_id", StringComparison.Ordinal);
                        if (cut > 0) detail = detail.Substring(0, cut);
                        if (detail.Length > 100) detail = detail.Substring(0, 100);
                    }
                    catch { }
                    LastError = "HTTP " + req.responseCode + (detail.Length > 0 ? ": " + detail : "");
                    string snippet = raw.Length > 200 ? raw.Substring(0, 200) : raw;
                    Debug.Log("[translate] http fail code=" + req.responseCode + " err=" + req.error + " body=" + snippet);
                }
            }
            catch { }
            finally
            {
                try { req.Dispose(); } catch { }
            }

            if (!string.IsNullOrEmpty(result))
            {
                result = result.Trim();
                if (result.Length >= 2 && result[0] == '"' && result[result.Length - 1] == '"')
                    result = result.Substring(1, result.Length - 2).Trim();
                if (!string.IsNullOrEmpty(result)) CacheStore(targetLang, text, result);
            }
            done(string.IsNullOrEmpty(result) ? null : result, latency);
        }

        private static string Limit(string msg)
        {
            try
            {
                if (msg != null && msg.Length > ChatTextBox.textLimit)
                    return msg.Substring(0, ChatTextBox.textLimit);
            }
            catch { }
            return msg ?? "";
        }

        private static void SendNow(string msg)
        {
            try
            {
                var mm = MatchmakingManager.currentInstance;
                if (mm != null) mm.SendChatMessage(msg);
            }
            catch { }
        }

        private static bool ChatPrefixOn
        {
            get { try { return RainMeadow.rainMeadowOptions?.ChatPrefixEnabled?.Value == true; } catch { return false; } }
        }
        private static string ChatPrefixValue
        {
            get { try { return RainMeadow.rainMeadowOptions?.ChatPrefixText?.Value ?? ""; } catch { return ""; } }
        }

        /// <summary>给发言加 PE 发言前缀（配置开启时）。</summary>
        internal static string WithChatPrefix(string message)
        {
            if (!ChatPrefixOn) return message ?? "";
            string p = ChatPrefixValue;
            if (string.IsNullOrEmpty(p)) return message ?? "";
            return p + (message ?? "");
        }

        internal static void SendChatMessage(string original)
        {
            try
            {
                string prefix = ChatPrefixOn ? (ChatPrefixValue ?? "") : "";
                // 纯符号/表情/空白没有可翻译内容：直接原样发送，避免模型对无意义输入产生幻觉翻译。
                if (!HasTranslatableLetters(original)) { SendNow(Limit(prefix + original)); return; }
                if (!MasterEnabled || !ReflectOutgoing) { SendNow(Limit(prefix + original)); return; }
                string endpoint, key, model;
                if (!ApiReady(out endpoint, out key, out model)) { SendNow(Limit(prefix + original)); return; }
                string style = StyleCode;
                string target = ReflectLanguage();
                if (LooksLikeLanguage(original, target)) { SendNow(Limit(prefix + original)); return; }
                string cached;
                if (TryCached(target, original, out cached))
                {
                    string decorated = Decorate(cached, 0);
                    if (style == "double") { SendNow(Limit(prefix + original)); SendNow(Limit(prefix + decorated)); }
                    else SendNow(Limit(prefix + ApplyStyle(original, decorated, style)));
                    return;
                }
                if (style == "double")
                {
                    SendNow(Limit(prefix + original));
                    Translate(original, target, (tr, ms) =>
                    {
                        if (!string.IsNullOrEmpty(tr) && !SameText(tr, original)) SendNow(Limit(prefix + Decorate(tr, ms)));
                    });
                }
                else
                {
                    Translate(original, target, (tr, ms) =>
                    {
                        bool same = string.IsNullOrEmpty(tr) || SameText(tr, original);
                        string finalMsg = same ? original : ApplyStyle(original, Decorate(tr, ms), style);
                        SendNow(Limit(prefix + finalMsg));
                    });
                }
            }
            catch (Exception e)
            {
                Debug.Log("[translate] send fail " + e.GetType().Name);
                SendNow(Limit(WithChatPrefix(original)));
            }
        }

        internal static bool InterceptReceived(OnlinePlayer player, string userName, string message)
        {
            try
            {
                if (!MasterEnabled) return false;
                if (player != null && player.isMe) return false;
                if (string.IsNullOrEmpty(message)) return false;
                // 无字母的消息（表情、纯符号、零宽字符等）不送翻译：直接原样显示，
                // 否则模型可能“翻译”出与原消息毫不相干的内容，而原消息本身又看不出任何字符。
                if (!HasTranslatableLetters(message)) return false;
                if (ChatLogManager.IsUserSystemSignature(userName)) return false;
                string endpoint, key, model;
                if (!ApiReady(out endpoint, out key, out model)) return false;

                string target = ReceiveLanguage();
                if (LooksLikeLanguage(message, target)) return false;
                string style = StyleCode;
                bool doubleSend = style == "double";
                string cached;
                if (TryCached(target, message, out cached))
                {
                    string decorated = Decorate(cached, 0);
                    if (doubleSend)
                    {
                        ChatLogManager.LogMessage(userName, message);
                        ChatLogManager.LogMessage(userName, decorated);
                    }
                    else ChatLogManager.LogMessage(userName, ApplyStyle(message, decorated, style));
                    return true;
                }

                if (doubleSend) ChatLogManager.LogMessage(userName, message);
                Translate(message, target, (tr, ms) =>
                {
                    bool same = string.IsNullOrEmpty(tr) || SameText(tr, message);
                    if (same)
                    {
                        if (!doubleSend) ChatLogManager.LogMessage(userName, message);
                        return;
                    }
                    string decorated = Decorate(tr, ms);
                    if (doubleSend) ChatLogManager.LogMessage(userName, decorated);
                    else ChatLogManager.LogMessage(userName, ApplyStyle(message, decorated, style));
                });
                return true;
            }
            catch (Exception e)
            {
                Debug.Log("[translate] recv fail " + e.GetType().Name);
                return false;
            }
        }
    }

    /// <summary>安卓：优先尝试用第三方文件管理器/文本查看器直接打开游戏数据目录里的真实文件；失败再复制到公共下载目录并重试。</summary>
    internal static class AndroidFileOpen
    {
        private static bool TryLaunchAndroid(string target, string mime = "text/plain")
        {
            try
            {
                try
                {
                    using var strict = new AndroidJavaClass("android.os.StrictMode");
                    strict.CallStatic("disableDeathOnFileUriExposure");
                }
                catch { }
                using var unity = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = unity.GetStatic<AndroidJavaObject>("currentActivity");
                using var fileObj = new AndroidJavaObject("java.io.File", target);
                using var uriClass = new AndroidJavaClass("android.net.Uri");
                using var uri = uriClass.CallStatic<AndroidJavaObject>("fromFile", fileObj);
                using var intent = new AndroidJavaObject("android.content.Intent", new object[] { "android.intent.action.VIEW", uri });
                intent.Call<AndroidJavaObject>("setDataAndType", uri, mime);
                intent.Call<AndroidJavaObject>("addFlags", 1 | 2 | 268435456);
                activity.Call("startActivity", intent);
                return true;
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[AndroidExtras] file open intent failed: " + e.Message);
                return false;
            }
        }

        /// <summary>PE：用文件管理器/压缩查看器打开导出的 zip；失败时尝试打开所在目录。返回是否已发起 Intent。</summary>
        internal static bool TryOpenArchive(Menu.Menu menu, string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
                if (Application.platform != RuntimePlatform.Android)
                {
                    try { System.Diagnostics.Process.Start(path); return true; } catch { return false; }
                }
                if (TryLaunchAndroid(path, "application/zip"))
                {
                    UnityEngine.Debug.Log("[AndroidExtras] archive open intent sent: " + path);
                    return true;
                }
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir) && TryLaunchAndroid(dir, "resource/folder"))
                {
                    UnityEngine.Debug.Log("[AndroidExtras] folder open intent sent: " + dir);
                    return true;
                }
                return false;
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[AndroidExtras] archive open error: " + e.Message);
                return false;
            }
        }
        internal static void TryOpen(Menu.Menu menu, string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path))
                {
                    UnityEngine.Debug.LogWarning("[AndroidExtras] file open: not found " + path);
                    return;
                }
                if (Application.platform != RuntimePlatform.Android)
                {
                    try { System.Diagnostics.Process.Start(path); } catch (Exception e) { UnityEngine.Debug.LogWarning("[AndroidExtras] file open pc fail: " + e.Message); }
                    return;
                }

                // 先尝试直接打开游戏真实数据目录中的文件（若文件管理器有足够权限，改动能直接生效）
                bool opened = TryLaunchAndroid(path);
                if (opened)
                {
                    UnityEngine.Debug.Log("[AndroidExtras] file open intent sent (real path): " + path);
                    return;
                }

                // 失败再复制到公共下载目录并尝试打开副本
                string target = path;
                try
                {
                    string publicDir = "/storage/emulated/0/Download/RainMeadowPE";
                    Directory.CreateDirectory(publicDir);
                    string publicPath = Path.Combine(publicDir, Path.GetFileName(path) ?? "meadow-config.txt");
                    File.Copy(path, publicPath, true);
                    target = publicPath;
                    UnityEngine.Debug.Log("[AndroidExtras] file copied to public: " + target);
                }
                catch (Exception e)
                {
                    UnityEngine.Debug.LogWarning("[AndroidExtras] file copy to public failed: " + e.Message);
                }

                opened = TryLaunchAndroid(target);
                if (opened)
                {
                    UnityEngine.Debug.Log("[AndroidExtras] file open intent sent (copied): " + target);
                    return;
                }

                if (menu != null)
                {
                    try
                    {
                        menu.manager.ShowDialog(new Menu.DialogNotify(
                            menu.Translate("Could not open the file automatically. Copied to:") + "<LINE>" + target,
                            new Vector2(820f, 260f), menu.manager, () => { }));
                    }
                    catch { }
                }
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[AndroidExtras] file open error: " + e.Message);
            }
        }
    }
#if MEADOW_STEAM_PROBE
    /// <summary>加载模组后主菜单空闲时尝试一次静默登录；失败保持安静，进联机大厅时再按原逻辑弹自动登录窗。</summary>
    internal static class StartupSilentLogin
    {
        private static float readyAt = -1f;
        private static bool finished;
        private static bool pending;
        private static volatile bool running;
        internal static bool InProgress => running || pending;

        internal static void Tick(RainWorld rw)
        {
            try
            {
                if (finished || running) return;
                var pm = rw != null ? rw.processManager : null;
                if (pm == null) return;
                if (!(pm.currentMainLoop is Menu.Menu)) return;

                bool enabled = true;
                float delay = 1.5f;
                try
                {
                    var o = RainMeadow.rainMeadowOptions;
                    if (o != null)
                    {
                        enabled = o.StartupSilentLoginEnabled.Value;
                        delay = o.StartupSilentLoginDelaySeconds.Value;
                    }
                }
                catch { }
                if (!enabled)
                {
                    finished = true;
                    pending = false;
                    return;
                }
                if (SteamBrowserSession.Current is SteamLobbySession { IsConnected: true }
                    || ManagedSteamGameplay.BrowserSession is SteamLobbySession { IsConnected: true })
                {
                    finished = true;
                    pending = false;
                    return;
                }
                if (!SteamSilentSignIn.HasSavedLogin)
                {
                    finished = true;
                    pending = false;
                    return;
                }
                if (readyAt < 0f)
                {
                    delay = Mathf.Clamp(delay, 0.1f, 30f);
                    readyAt = Time.realtimeSinceStartup + delay;
                    pending = true;
                    UnityEngine.Debug.Log("[SteamAuto] startup silent login: scheduled in " + delay + "s");
                    return;
                }
                if (Time.realtimeSinceStartup < readyAt) return;
                pending = false;
                finished = true;
                running = true;
                UnityEngine.Debug.Log("[SteamAuto] startup silent login: start");
                _ = RunAsync();
            }
            catch { }
        }

        private static async Task RunAsync()
        {
            try
            {
                var session = await SteamSilentSignIn.TryAsync("startup-silent");
                if (session == null)
                {
                    UnityEngine.Debug.Log("[SteamAuto] startup silent login: failed silently");
                    return;
                }
                if (SteamBrowserSession.Current is SteamLobbySession { IsConnected: true } existing && !ReferenceEquals(existing, session))
                {
                    session.Dispose();
                    return;
                }
                SteamBrowserSession.Current = session;
                try { AndroidOngoingNotice.Show("雨甸 PE", "Steam 已连接 · 后台运行中"); } catch { }
                try { if (RainMeadow.rainMeadowOptions.PeKeepAliveAudio.Value) AndroidKeepAliveAudio.Start(); } catch { }
                UnityEngine.Debug.Log("[SteamAuto] startup silent login: session ready");
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[SteamAuto] startup silent login error: " + e.GetType().Name);
            }
            finally
            {
                running = false;
            }
        }
    }

#endif
}
