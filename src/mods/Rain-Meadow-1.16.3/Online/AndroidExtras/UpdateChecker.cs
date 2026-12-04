using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using BepInEx;
using Menu;
using Newtonsoft.Json.Linq;

using UnityEngine;
using UnityEngine.Networking;

namespace RainMeadow
{
    /// <summary>
    /// Displays the repository announcement and its optional Android update action.
    /// </summary>
    internal static partial class UpdateChecker
    {
        /// <summary>
        /// Try the manifest sources in order and use the first valid JSON response.
        ///
        /// Prefer the official sources so a cached mirror does not delay a new announcement.
        /// </summary>
        private const string VersionApiUrl =
            "https://api.github.com/repos/Miaosu1097/RainMeadow-Android/contents/version.json";
        private const string VersionRawUrl =
            "https://raw.githubusercontent.com/Miaosu1097/RainMeadow-Android/main/version.json";

        private static readonly string[] VersionUrls =
        {
            VersionRawUrl,
            VersionApiUrl,
            "https://gh-proxy.com/" + VersionRawUrl,
            "https://cdn.jsdelivr.net/gh/Miaosu1097/RainMeadow-Android@main/version.json",
            "https://ghfast.top/https://raw.githubusercontent.com/Miaosu1097/RainMeadow-Android/main/version.json",
        };
        private const float RetrySeconds = 20f;

        private static readonly string StatePath =
            Path.Combine(Paths.ConfigPath, AndroidReleaseUpdate.InstalledTag == null
                ? "RainMeadow.android.test.state.txt" : "RainMeadow.android.state.txt");

        private enum Phase { NotStarted, Checking, Failed, Done }

        private static Phase phase = Phase.NotStarted;
        private static RainWorld host;
        private static bool installed;

        private static float nextRetryAt;
        private static NetworkReachability lastReachability = NetworkReachability.NotReachable;

        private static bool contentDialogShown;

        private static readonly List<string> noticeImages = new List<string>();
        private static float noticeFps = 8f;

        private static bool hasNotice;
        private static string noticeTitle;
        private static string noticeMessage;
        private static string noticeSubtitle;
        private static string noticeReadKey = "";
        private static string? noticeUpdateTag;
        /// <summary>A file the announcement can install without going through a Release.</summary>
        private sealed class ManifestTarget
        {
            internal string path;
            internal string url;
            internal string sha256;
        }
        private static readonly List<ManifestTarget> noticeTargets = new();
        private static string noticeDownloadUrl;
        /// <summary>A file the announcement can install without going through a Release.</summary>
        private static List<AnnoncementDialog.ButtonSpec> noticeButtons =
            new List<AnnoncementDialog.ButtonSpec>();

        // 供发布/联机排查用：报告本 DLL 的文件尺寸 + SHA256 前 8 位，方便确认双方是否同版
        internal static string SelfFingerprint()
        {
            try
            {
                var loc = typeof(UpdateChecker).Assembly.Location;
                if (string.IsNullOrEmpty(loc) || !System.IO.File.Exists(loc)) return "unknown";
                long len = new System.IO.FileInfo(loc).Length;
                byte[] hash;
                using (var fs = System.IO.File.Open(loc, System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.ReadWrite))
                using (var sha = System.Security.Cryptography.SHA256.Create())
                    hash = sha.ComputeHash(fs);
                var sb = new System.Text.StringBuilder();
                for (int i = 0; i < 4; i++) sb.Append(hash[i].ToString("x2"));
                return len + ":" + sb;
            }
            catch { return "unreadable"; }
        }
        internal static void Install(RainWorld self)
        {
            if (installed) return;
            installed = true;
            host = self;
            On.RainWorld.Update += Tick;
            UnityEngine.Debug.Log("[AndroidExtras] update checker installed, platform=" + Application.platform
                      + " sources=" + VersionUrls.Length
                      + " buildmark=parry-safe4"
                      + " self=" + SelfFingerprint());
        }

        // ============ Apply staged files on startup ============

        /// <summary>
        /// Replaces files that were staged as *.new by the manifest downloader.
        /// Keeps a .bak copy so a bad download can be rolled back by hand.
        /// </summary>
        private static void ApplyStagedFiles(string root)
        {
            try
            {
                var staged = Directory.GetFiles(root, "*.new", SearchOption.AllDirectories);
                foreach (var file in staged)
                {
                    // 白名单：只允许“覆盖已存在的文件”，不允许 .new 凭空创建新文件，
                    // 也不允许触碰隐藏目录（.rainmeadow-delta 有自己的 journal 流程）。
                    string rel = file.Substring(root.Length).TrimStart('/', '\\');
                    if (rel.StartsWith(".rainmeadow-delta", StringComparison.OrdinalIgnoreCase))
                    {
                        UnityEngine.Debug.LogWarning("[AndroidExtras] skip staged file inside work dir: " + rel);
                        continue;
                    }
                    string target = file.Substring(0, file.Length - 4);
                    try
                    {
                        if (Directory.Exists(target) || !File.Exists(target))
                        {
                            UnityEngine.Debug.LogWarning("[AndroidExtras] skip staged file without existing target: " + rel);
                            continue;
                        }
                        if (new FileInfo(file).Length == 0)
                        {
                            UnityEngine.Debug.LogWarning("[AndroidExtras] skip empty staged file: " + rel);
                            continue;
                        }
                        File.Replace(file, target, target + ".bak");
                        UnityEngine.Debug.Log("[AndroidExtras] applied: " + rel);
                    }
                    catch (Exception e)
                    {
                        UnityEngine.Debug.LogError("[AndroidExtras] apply failed: " + file + " / " + e.Message);
                    }
                }
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogError("[AndroidExtras] staged scan failed: " + e.Message);
            }
        }

        internal static void ApplyPendingUpdate()
        {
            if (Application.platform != RuntimePlatform.Android) return;
            try
            {
                string root = ModRoot();
                if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
                {
                    UnityEngine.Debug.LogWarning("[AndroidExtras] mod root not found");
                    return;
                }

                // Manifest downloads stage each file next to its target with a .new
                // suffix. Apply them before the delta recovery pass so a simple file
                // update lands on the next launch.
                ApplyStagedFiles(root);
                DeltaPackage.Recover(root);
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogError("[AndroidExtras] apply pending error: " + e.Message);
            }
        }

        private static string PluginDir()
        {
            try
            {
                var loc = typeof(global::RainMeadow.RainMeadow).Assembly.Location;
                if (!string.IsNullOrEmpty(loc))
                {
                    var dir = Path.GetDirectoryName(loc);
                    if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) return dir;
                }
            }
            catch { }
            return null;
        }

        private static string ModRoot()
        {
            var p = PluginDir();
            if (string.IsNullOrEmpty(p)) return null;
            var parent = Path.GetDirectoryName(p);
            return string.IsNullOrEmpty(parent) ? p : parent;
        }

        // ============ Main loop ============

        private static void Tick(On.RainWorld.orig_Update orig, RainWorld self)
        {
            orig(self);
            try
            {
                if (!IsMenuReady(self)) return;
                if (deltaConfirm) ShowDeltaConfirmation(self.processManager);
                if (deltaFailed) ShowDeltaFailure(self.processManager);

                switch (phase)
                {
                    case Phase.NotStarted:
                        StartCheck();
                        break;

                    case Phase.Failed:
                        TryRecover();
                        break;

                    case Phase.Done:
                        if (hasNotice && !contentDialogShown)
                        {
                            contentDialogShown = true;
                            ShowContent(self);
                        }
                        break;
                }
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogError("[AndroidExtras] tick error: " + e.Message);
            }
        }

        private static bool IsMenuReady(RainWorld self)
        {
            var pm = self.processManager;
            return pm != null && pm.currentMainLoop is global::Menu.Menu;
        }

        private static void StartCheck()
        {
            phase = Phase.Checking;
            nextRetryAt = Time.realtimeSinceStartup + RetrySeconds;
            lastReachability = Application.internetReachability;

            UnityEngine.Debug.Log("[AndroidExtras] checking, reachability=" + Application.internetReachability);

            if (host == null) { phase = Phase.Failed; return; }
            host.StartCoroutine(Fetch());
        }

        /// <summary>
        /// Rewrite raw GitHub links through the configured proxy.
        /// This applies to announcement images from the manifest.
        /// The proxy provides access where GitHub's raw host is unreachable.
        /// </summary>
        private static string Proxyify(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return url;
            const string raw = "https://raw.githubusercontent.com/";
            if (url.StartsWith(raw, StringComparison.OrdinalIgnoreCase))
                return "https://gh-proxy.com/" + url;
            return url;
        }

        private static void TryRecover()
        {
            var now = Application.internetReachability;
            bool online = lastReachability == NetworkReachability.NotReachable
                          && now != NetworkReachability.NotReachable;
            lastReachability = now;

            if (online || Time.realtimeSinceStartup >= nextRetryAt)
            {
                UnityEngine.Debug.Log("[AndroidExtras] retry (online=" + online + ")");
                StartCheck();
            }
        }

        // ============ Fetch manifest ============

        private static IEnumerator Fetch()
        {
            for (int i = 0; i < VersionUrls.Length; i++)
            {
                string url = VersionUrls[i];
                string body;
                using (var req = UnityWebRequest.Get(url))
                {
                    req.timeout = 15;
                    yield return req.SendWebRequest();
                    if (req.result != UnityWebRequest.Result.Success)
                    {
                        UnityEngine.Debug.LogWarning("[AndroidExtras] Notice source failed: " + req.result);
                        continue;
                    }
                    body = req.downloadHandler.text;
                }

                try
                {
                    var candidate = JObject.Parse(body);
                    if (url == VersionApiUrl)
                    {
                        string encoded = candidate.Value<string>("content") ?? throw new InvalidDataException("Missing contents.");
                        candidate = JObject.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(encoded)));
                    }

                    if (!candidate.TryGetValue("notice", out var notice)
                        || (notice.Type != JTokenType.Null && notice is not JObject))
                        throw new InvalidDataException("Invalid announcement field.");
                    if (notice is JObject data) ParseNotice(data);
                    phase = Phase.Done;
                    yield break;
                }
                catch (Exception error)
                {
                    UnityEngine.Debug.LogWarning("[AndroidExtras] Invalid notice response: " + error.Message);
                }
            }

            phase = Phase.Failed;
            nextRetryAt = Time.realtimeSinceStartup + RetrySeconds;
        }

        /// <summary>
        /// Determines whether to display English text.
        /// Recognizes the Chinese language identifiers used by the game and Android translations.
        /// </summary>
        private static bool PreferEnglish()
        {
            try
            {
                var rw = RWCustom.Custom.rainWorld;
                string? language = rw?.options?.language?.value ?? rw?.inGameTranslator?.currentLanguage?.value;
                return language?.ToLowerInvariant() switch
                {
                    null or "" or "chinese" or "simplifiedchinese" or "chinesesimplified" or "simpchinese"
                        or "traditionalchinese" or "chinesetraditional" or "tradchinese" => false,
                    _ => true,
                };
            }
            catch
            {
                // Use Chinese if the game language cannot be read.
            }
            return false;
        }

        /// <summary>Prefers keyEn for English and falls back to key when it is missing.</summary>
        private static string PickLang(JToken o, string key, string keyEn, bool en)
        {
            if (o == null) return null;
            if (en)
            {
                var v = o.Value<string>(keyEn);
                if (!string.IsNullOrWhiteSpace(v)) return v;
            }
            return o.Value<string>(key);
        }

        private static void ParseNotice(JObject o)
        {
            if (o == null) return;

            string v = o.Value<string>("version");
            if (string.IsNullOrWhiteSpace(v)) return;
            bool en = PreferEnglish();
            string readKey = v + (en ? ":en" : ":zh");
            string seen = ReadState("notice");
            if (seen == readKey || (en && seen == v)) return;

            noticeReadKey = readKey;
            noticeTitle = PickLang(o, "title", "title_en", en) ?? (en ? "Notice" : "公告");
            noticeMessage = PickLang(o, "message", "message_en", en) ?? "";
            string updated = o.Value<string>("updated") ?? "";
            noticeSubtitle = (en ? "Notice #" : "公告 #") + v + (string.IsNullOrEmpty(updated) ? "" : "    " + updated);

            noticeButtons.Clear();
            var arr = o.Value<JArray>("buttons");
            if (arr != null)
            {
                foreach (var b in arr)
                {
                    if (b == null) continue;
                    noticeButtons.Add(new AnnoncementDialog.ButtonSpec
                    {
                        text = PickLang(b, "text", "text_en", en) ?? (en ? "Link" : "链接"),
                        url = b.Value<string>("url"),
                        action = b.Value<string>("action"),
                    });
                }
            }

            // Accept a single image and an optional list of frames.
            noticeImages.Clear();
            var single = o.Value<string>("image");
            if (!string.IsNullOrWhiteSpace(single)) noticeImages.Add(single.Trim());

            var multi = o.Value<JArray>("images");
            if (multi != null)
            {
                foreach (var it in multi)
                {
                    var s = it?.ToString();
                    if (!string.IsNullOrWhiteSpace(s)) noticeImages.Add(s.Trim());
                }
            }

            noticeFps = o.Value<float?>("fps") ?? 8f;
            var update = o["update"] as JObject;
            if (AndroidReleaseUpdate.IsNewerTarget(update))
                noticeUpdateTag = update!.Value<string>("tag");

            // Announcements may ship a plain file list instead of a Release. Entry points
            // are BeginDownload in the Delta partial, which falls back to this when the
            // Release route is unavailable.
            noticeTargets.Clear();
            var targetArray = o.Value<JArray>("targets");
            if (targetArray != null)
            {
                foreach (var entry in targetArray)
                {
                    if (entry == null) continue;
                    string path = entry.Value<string>("path");
                    if (string.IsNullOrWhiteSpace(path)) continue;
                    noticeTargets.Add(new ManifestTarget
                    {
                        path = path.Trim(),
                        url = entry.Value<string>("url"),
                        sha256 = entry.Value<string>("sha256"),
                    });
                }
            }
            if (noticeTargets.Count == 0 && !string.IsNullOrWhiteSpace(o.Value<string>("download")))
                noticeTargets.Add(new ManifestTarget { path = "plugins/Rain Meadow.dll" });
            noticeDownloadUrl = o.Value<string>("download");


            hasNotice = true;
        }

        // ============ Dialogs ============

        private static void ShowContent(RainWorld self)
        {
            try
            {
                var pm = self.processManager;
                if (pm == null)
                {
                    UnityEngine.Debug.LogError("[AndroidExtras] no ProcessManager, dialog skipped");
                    return;
                }

                bool en = PreferEnglish();
                // A manifest button tagged action="update" is the update trigger, the same
                // role the code-side isUpdate flag plays. Promote it so the dialog wires
                // it to BeginDownload.
                foreach (var button in noticeButtons)
                {
                    if (string.Equals(button.action, "update", StringComparison.OrdinalIgnoreCase))
                        button.isUpdate = true;
                }

                var buttons = new List<AnnoncementDialog.ButtonSpec>(noticeButtons);
                if (noticeUpdateTag != null)
                    buttons.Add(new AnnoncementDialog.ButtonSpec { text = en ? "Update" : "更新", isUpdate = true });
                // Only add the implicit close button when the manifest supplied no buttons.
                // Otherwise it duplicates the manifest's own dismiss button: both end up
                // calling onDismiss with "close" and persist the read marker.
                if (noticeButtons.Count == 0)
                    buttons.Add(new AnnoncementDialog.ButtonSpec { text = en ? "Close" : "关闭" });
                string versionLine = AndroidReleaseUpdate.InstalledTag ??
                    (en ? "Rain Meadow " : "雨甸 ") + global::RainMeadow.RainMeadow.MeadowVersionStr;

                if (noticeImages.Count > 0)
                {
                    host.StartCoroutine(DownloadImagesThenShow(pm, versionLine, buttons));
                    return;
                }

                ShowNoticeDialog(pm, versionLine, buttons);
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogError("[AndroidExtras] content dialog: " + e.Message);
            }
        }

        // ============ Announcement images ============

        private static void ShowNoticeDialog(ProcessManager pm, string versionLine,
            List<AnnoncementDialog.ButtonSpec> buttons, List<Texture2D>? textures = null)
        {
            AnnoncementDialog? dialog = null;
            bool shown = false;
            try
            {
                dialog = new AnnoncementDialog(pm, noticeTitle, noticeSubtitle, noticeMessage, versionLine,
                    buttons, BeginDownload, OnNoticeDismissed, textures, noticeFps);
                if (!dialog.Build()) return;
                pm.ShowDialog(dialog);
                shown = true;
            }
            finally
            {
                if (!shown)
                {
                    if (dialog != null) dialog.ShutDownProcess();
                    else DestroyNoticeTextures(textures);
                }
            }
        }

        private static void DestroyNoticeTextures(List<Texture2D>? textures)
        {
            if (textures == null) return;
            foreach (var texture in textures)
                if (texture != null) UnityEngine.Object.Destroy(texture);
            textures.Clear();
        }

        private static IEnumerator DownloadImagesThenShow(ProcessManager pm, string versionLine,
            List<AnnoncementDialog.ButtonSpec> buttons)
        {
            List<Texture2D>? textures = new();
            try
            {
                foreach (var url in noticeImages)
                {
                    byte[] data = null;
                    using (var req = UnityWebRequest.Get(Proxyify(url)))
                    {
                        req.timeout = 40;
                        yield return req.SendWebRequest();
                        if (req.result == UnityWebRequest.Result.Success) data = req.downloadHandler.data;
                        else UnityEngine.Debug.LogWarning("[AndroidExtras] image failed: " + url + " / " + req.result);
                    }

                    if (data == null || data.Length == 0) continue;
                    Texture2D? texture = null;
                    try
                    {
                        texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                        if (texture.LoadImage(data))
                        {
                            textures.Add(texture);
                            texture = null;
                        }
                        else UnityEngine.Debug.LogWarning("[AndroidExtras] image decode failed: " + url);
                    }
                    catch (Exception error)
                    {
                        UnityEngine.Debug.LogWarning("[AndroidExtras] image decode failed: " + error.Message);
                    }
                    finally
                    {
                        if (texture != null) UnityEngine.Object.Destroy(texture);
                    }
                }

                var ownedByDialog = textures;
                textures = null;
                try
                {
                    ShowNoticeDialog(pm, versionLine, buttons, ownedByDialog);
                }
                catch (Exception error)
                {
                    UnityEngine.Debug.LogError("[AndroidExtras] image dialog failed: " + error.Message);
                }
            }
            finally
            {
                DestroyNoticeTextures(textures);
            }
        }

        /// <summary>
        /// Honours the button's action. close_session only hides the dialog for this
        /// launch, close (the default for buttons without an action) records the
        /// announcement as read so it does not come back.
        /// </summary>
        private static void OnNoticeDismissed(string action)
        {
            if (string.Equals(action, "close_session", StringComparison.OrdinalIgnoreCase))
            {
                UnityEngine.Debug.Log("[AndroidExtras] notice hidden for this session");
                return;
            }
            MarkNoticeRead();
        }

        private static void MarkNoticeRead()
        {
            if (!string.IsNullOrEmpty(noticeReadKey)) WriteState("notice", noticeReadKey);
        }

        private static string ReadState(string key)
        {
            try
            {
                if (!File.Exists(StatePath)) return null;
                foreach (var line in File.ReadAllLines(StatePath))
                {
                    int i = line.IndexOf('=');
                    if (i <= 0) continue;
                    if (line.Substring(0, i) == key) return line.Substring(i + 1).Trim();
                }
            }
            catch { }
            return null;
        }

        private static void WriteState(string key, string value)
        {
            try
            {
                var lines = new List<string>();
                if (File.Exists(StatePath))
                {
                    foreach (var line in File.ReadAllLines(StatePath))
                    {
                        int i = line.IndexOf('=');
                        if (i > 0 && line.Substring(0, i) == key) continue;
                        if (!string.IsNullOrWhiteSpace(line)) lines.Add(line);
                    }
                }
                lines.Add(key + "=" + value);

                Directory.CreateDirectory(Path.GetDirectoryName(StatePath));
                File.WriteAllLines(StatePath, lines);
            }
            catch (Exception e) { UnityEngine.Debug.LogError("[AndroidExtras] write state: " + e.Message); }
        }
    }
}