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
    /// Checks for player announcements and updates.
    ///
    /// Reads version.json from the repository.
    ///
    /// The manifest has two independent sections:
    ///   notice: Show a notice if its identifier differs from the locally recorded one.
    ///   release: Show an update if release.latest is newer than MeadowVersionStr.
    ///   If both apply, combine them in one dialog.
    ///
    /// Recovery:
    ///   If the fetch fails, show a dialog and retry every 20 seconds.
    ///   Retry immediately when network reachability changes to online.
    /// </summary>
    internal static partial class UpdateChecker
    {
        /// <summary>
        /// Try the manifest sources in order and use the first valid JSON response.
        ///
        /// The order reflects availability observed during network testing.
        /// The first source uses a proxy for GitHub's raw content.
        /// The remaining sources provide fallbacks.
        /// </summary>
        private static readonly string[] VersionUrls =
        {
            "https://gh-proxy.com/https://raw.githubusercontent.com/Miaosu1097/RainMeadow-Android/main/version.json",
            "https://api.github.com/repos/Miaosu1097/RainMeadow-Android/contents/version.json",
            "https://raw.githubusercontent.com/Miaosu1097/RainMeadow-Android/main/version.json",
            "https://cdn.jsdelivr.net/gh/Miaosu1097/RainMeadow-Android@main/version.json",
            "https://ghfast.top/https://raw.githubusercontent.com/Miaosu1097/RainMeadow-Android/main/version.json",
        };
        private const string RepoUrl =
            "https://github.com/Miaosu1097/RainMeadow-Android/releases/latest";

        private const float RetrySeconds = 20f;

        private static readonly string StatePath =
            Path.Combine(Paths.ConfigPath, "RainMeadow.android.state.txt");

        private static readonly Vector2 NoticeSize = new Vector2(820f, 560f);

        private enum Phase { NotStarted, Checking, Failed, Done }

        private static Phase phase = Phase.NotStarted;
        private static RainWorld host;
        private static bool installed;

        private static float nextRetryAt;
        private static NetworkReachability lastReachability = NetworkReachability.NotReachable;

        private static bool failureDialogShown;
        private static bool contentDialogShown;

        private static bool hasRelease;
        private static string relLatest;
        private static string relTitle;
        private static string relNotes;
        private static string relDownload;
        private static bool relForce;
        /// <summary>Announcement id carried by the release block. Empty when unset.</summary>
        private static string relVersionId;
        /// <summary>
        /// True when a forced update is pending. The dialog then offers no persistent
        /// close; a session-only escape is granted after repeated download failures.
        /// </summary>
        private static bool hardUpdate;
        /// <summary>Set when the player chose a session-only close. Reset on every launch.</summary>
        private static bool noticeDismissedThisSession;
        /// <summary>Consecutive failed download attempts for the pending update.</summary>
        private static int downloadFailStreak;
        /// <summary>Set once the staged files were applied so the dialog can offer a quit.</summary>
        private static bool updateApplied;
        /// <summary>Shows the update button on an announcement that has no newer version.</summary>
        private static bool noticeWantsUpdate;
        /// <summary>Dedicated announcement id (noticeVersion) so it can be bumped without touching release.latest.</summary>
        private static string noticeOwnVersion;
        /// <summary>A file to replace in an update. See ParseTargets for supported formats.</summary>
        private sealed class TargetSpec
        {
            internal string path;     // Path relative to the mod root.
            internal string url;      // Falls back to release.download when empty.
            internal string sha256;   // Optional SHA-256 checksum.
        }

        private static readonly List<TargetSpec> relTargets = new List<TargetSpec>();

        private static readonly List<string> noticeImages = new List<string>();
        private static float noticeFps = 8f;

        private static bool hasNotice;
        private static string noticeTitle;
        private static string noticeMessage;
        private static string noticeSubtitle;
        private static string noticeVersion;
        private static string noticeReadKey = "";
        private static List<AnnoncementDialog.ButtonSpec> noticeButtons =
            new List<AnnoncementDialog.ButtonSpec>();

        internal static void Install(RainWorld self)
        {
            if (installed) return;
            installed = true;
            host = self;
            On.RainWorld.Update += Tick;
            UnityEngine.Debug.Log("[AndroidExtras] update checker installed, platform=" + Application.platform
                      + " sources=" + VersionUrls.Length);
        }

        // ============ Apply staged files on startup ============

        internal static void ApplyPendingUpdate()
        {
            try
            {
                string root = ModRoot();
                if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
                {
                    UnityEngine.Debug.LogWarning("[AndroidExtras] mod root not found");
                    return;
                }

                foreach (var newFile in Directory.GetFiles(root, "*.new", SearchOption.AllDirectories))
                {
                    string target = newFile.Substring(0, newFile.Length - 4);
                    try
                    {
                        if (File.Exists(target))
                        {
                            try { File.Copy(target, target + ".bak", true); } catch { }
                            File.Delete(target);
                        }
                        File.Move(newFile, target);
                        UnityEngine.Debug.Log("[AndroidExtras] applied: " + Relative(root, target));
                    }
                    catch (Exception e)
                    {
                        UnityEngine.Debug.LogError("[AndroidExtras] apply failed: " + Relative(root, target) + " / " + e.Message);
                    }
                }
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogError("[AndroidExtras] apply pending error: " + e.Message);
            }
        }

        private static string Relative(string root, string full)
        {
            try { return full.Substring(root.Length).TrimStart('/', '\\'); }
            catch { return full; }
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

                switch (phase)
                {
                    case Phase.NotStarted:
                        StartCheck();
                        break;

                    case Phase.Failed:
                        if (!failureDialogShown)
                        {
                            failureDialogShown = true;
                            ShowFailure(self);
                        }
                        TryRecover();
                        break;

                    case Phase.Done:
                        if ((hasNotice || hasRelease) && !contentDialogShown && !noticeDismissedThisSession)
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
        /// This applies to image, download, and targets[].url values from the manifest.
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
            JObject root = null;
            string usedUrl = null;

            // A source succeeds only if it returns valid JSON.
            for (int i = 0; i < VersionUrls.Length; i++)
            {
                string url = VersionUrls[i];
                string body = null;

                using (var req = UnityWebRequest.Get(url))
                {
                    req.timeout = 15;
                    yield return req.SendWebRequest();
                    if (req.result == UnityWebRequest.Result.Success)
                        body = req.downloadHandler.text;
                    else
                        UnityEngine.Debug.LogWarning("[AndroidExtras] source " + (i + 1) + "/" + VersionUrls.Length
                                         + " failed (" + req.result + "): " + url);
                }

                if (string.IsNullOrEmpty(body)) continue;

                try
                {
                    root = JObject.Parse(body);

                    // The GitHub Contents API wraps files in a base64-encoded content property.
                    // Decode that property to obtain the manifest.
                    if (url.IndexOf("api.github.com", StringComparison.Ordinal) >= 0)
                    {
                        var contentToken = root["content"];
                        if (contentToken != null)
                        {
                            string b64 = contentToken.ToString()
                                .Replace("\n", "").Replace("\r", "");
                            byte[] raw = Convert.FromBase64String(b64);
                            root = JObject.Parse(Encoding.UTF8.GetString(raw));
                        }
                    }

                    usedUrl = url;
                    UnityEngine.Debug.Log("[AndroidExtras] source " + (i + 1) + "/" + VersionUrls.Length + " OK: " + url);
                    break;
                }
                catch (Exception e)
                {
                    UnityEngine.Debug.LogWarning("[AndroidExtras] source " + (i + 1) + "/" + VersionUrls.Length
                                     + " bad json (" + e.Message + "): " + url);
                }
            }

            if (root == null)
            {
                UnityEngine.Debug.LogError("[AndroidExtras] all " + VersionUrls.Length + " sources failed");
                phase = Phase.Failed;
                nextRetryAt = Time.realtimeSinceStartup + RetrySeconds;
                yield break;
            }

            var relObj = root.Value<JObject>("release");
            // release is parsed first so an announcement carried there can reuse the
            // targets it declares. A legacy notice block, when present, wins for text.
            ParseRelease(relObj);
            var noticeObj = root.Value<JObject>("notice");
            if (noticeObj != null) ParseNotice(noticeObj);
            else ParseNotice(relObj, fromRelease: true);

            phase = Phase.Done;
            UnityEngine.Debug.Log("[AndroidExtras] done via " + usedUrl
                      + " : notice=" + hasNotice + " release=" + hasRelease
                      + " noticeVersion=" + (hasNotice ? noticeVersion : "-"));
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

        /// <summary>
        /// Parses an announcement. Accepts both the legacy top-level notice block and
        /// the release block; release uses notes/notes_en where notice uses message/message_en.
        /// </summary>
        private static void ParseNotice(JObject o, bool fromRelease = false)
        {
            if (o == null) return;

            // The announcement may carry its own id (noticeVersion) so it can change
            // independently of release.latest, which must stay pinned for networking.
            string v = o.Value<string>("version");
            string own = o.Value<string>("noticeVersion");
            if (string.IsNullOrWhiteSpace(v) && fromRelease) v = own;
            if (string.IsNullOrWhiteSpace(v)) return;
            if (!string.IsNullOrWhiteSpace(own)) noticeOwnVersion = own.Trim();
            bool en = PreferEnglish();
            // De-duplicate on the dedicated id when present.
            string dedupe = string.IsNullOrEmpty(noticeOwnVersion) ? v : noticeOwnVersion;
            string readKey = dedupe + (en ? ":en" : ":zh");
            string seen = ReadState("notice");
            if (seen == readKey || (en && seen == dedupe)) return;

            noticeReadKey = readKey;
            noticeVersion = v;
            noticeTitle = PickLang(o, "title", "title_en", en) ?? (en ? "Notice" : "公告");
            string bodyText = PickLang(o, "message", "message_en", en);
            if (string.IsNullOrWhiteSpace(bodyText)) bodyText = PickLang(o, "notes", "notes_en", en);
            noticeMessage = bodyText ?? "";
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

            hasNotice = true;
        }

        /// <summary>
        /// True when every target already on disk matches the sha256 declared in the
        /// manifest. Used to suppress a prompt after the fix has been installed.
        /// </summary>
        /// <summary>Matches the language suffix used by the announcement read key.</summary>
        private static string ModuleSuffix() => PreferEnglish() ? ":en" : ":zh";

        private static bool LocalTargetsMatch()
        {
            try
            {
                string root = ModRoot();
                if (string.IsNullOrEmpty(root)) return false;
                int checkedCount = 0;
                foreach (var spec in relTargets)
                {
                    if (string.IsNullOrWhiteSpace(spec.sha256)) continue;
                    string full = Path.Combine(root, spec.path.Replace('/', Path.DirectorySeparatorChar));
                    if (!File.Exists(full)) return false;
                    if (!string.Equals(Sha256Hex(File.ReadAllBytes(full)), spec.sha256.Trim(),
                                       StringComparison.OrdinalIgnoreCase)) return false;
                    checkedCount++;
                }
                if (checkedCount > 0)
                {
                    UnityEngine.Debug.Log("[AndroidExtras] local targets already match manifest (" + checkedCount + ")");
                    return true;
                }
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[AndroidExtras] local target check failed: " + e.Message);
            }
            return false;
        }

        private static void ParseRelease(JObject o)
        {
            if (o == null) return;

            string v = o.Value<string>("latest");
            if (string.IsNullOrWhiteSpace(v)) return;

            // Targets, download and force are always parsed so an announcement can drive a
            // file update without bumping latest above the running build. Only the
            // new-version prompt depends on the version comparison.
            bool newer = global::RainMeadow.RainMeadow.IsNewerVersion(v, global::RainMeadow.RainMeadow.MeadowVersionStr);
            relLatest = v;
            relTitle = o.Value<string>("title") ?? "";
            relNotes = o.Value<string>("notes") ?? "";
            relDownload = o.Value<string>("download") ?? "";
            relForce = o.Value<bool?>("force") ?? false;
            relVersionId = o.Value<string>("version");

            ParseTargets(o.Value<JArray>("targets"));

            // A newer latest still honours the already-prompted marker; an announcement
            // driven update is de-duplicated by its own version id instead.
            if (newer && ReadState("release") == v) return;

            bool hasTargets = relTargets.Count > 0;

            // A target whose local file already matches its sha256 means this build is
            // current. Record the announcement as handled so nothing re-prompts on the
            // next launch even though the dialog was never shown this session.
            if (hasTargets && LocalTargetsMatch())
            {
                if (!string.IsNullOrEmpty(relVersionId)) WriteState("notice", relVersionId + ModuleSuffix());
                WriteState("release", relLatest);
                return;
            }

            // force alone is enough: the manifest may keep latest unchanged and still
            // require every client to pull a fixed file.
            if (relForce) hardUpdate = true;
            hasRelease = hasTargets && (newer || relForce);

            UnityEngine.Debug.Log("[AndroidExtras] release " + v + " newer=" + newer
                                  + " force=" + relForce + " hard=" + hardUpdate
                                  + " targets=" + relTargets.Count);
        }

        /// <summary>
        /// Parses targets in either of two formats:
        ///
        ///   1) A string array, with each file using the content at release.download.
        ///      "targets": ["plugins/Rain Meadow.dll", "text/text_chi/strings.txt"]
        ///
        ///   2) An object array with a URL and optional SHA-256 per target.
        ///      "targets": [
        ///        { "path": "plugins/Rain Meadow.dll", "url": "https://...", "sha256": "..." },
        ///        { "path": "world/cl/world_cl.txt",  "url": "https://..." }
        ///      ]
        ///
        /// All paths are relative to the mod root, which contains the plugins directory.
        /// </summary>
        private static void ParseTargets(JArray arr)
        {
            relTargets.Clear();

            if (arr != null)
            {
                foreach (var t in arr)
                {
                    if (t == null) continue;

                    // String target.
                    if (t.Type == JTokenType.String)
                    {
                        var s = t.ToString();
                        if (!string.IsNullOrWhiteSpace(s))
                            relTargets.Add(new TargetSpec { path = s.Trim() });
                        continue;
                    }

                    // Object target.
                    if (t.Type == JTokenType.Object)
                    {
                        var path = t.Value<string>("path");
                        if (string.IsNullOrWhiteSpace(path)) continue;

                        relTargets.Add(new TargetSpec
                        {
                            path = path.Trim(),
                            url = t.Value<string>("url"),
                            sha256 = t.Value<string>("sha256"),
                        });
                    }
                }
            }

            if (relTargets.Count == 0)
                relTargets.Add(new TargetSpec { path = "plugins/Rain Meadow.dll" });
        }

        // ============ Dialogs ============

        private static void ShowFailure(RainWorld self)
        {
            try
            {
                var pm = self.processManager;
                if (pm == null) return;
                string body = PreferEnglish()
                    ? "Could not reach the update server.\n\n" +
                      "Possible causes:\n" +
                      "· Device is offline\n" +
                      "· Network restricted (campus / ISP / blocked domains)\n\n" +
                      "Tap Cancel to start the game as usual.\n" +
                      "It will re-check automatically once the network is back."
                    : "无法连接到更新服务器。\n\n" +
                      "可能原因：\n" +
                      "· 设备当前未联网\n" +
                      "· 网络受限（校园网、部分地区域名屏蔽）\n\n" +
                      "点击「取消」可以直接开始游戏，不影响正常游玩。\n" +
                      "网络恢复后会自动重新检查。";
                pm.ShowDialog(new DialogNotify(body, NoticeSize, pm, () => { }));
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogError("[AndroidExtras] failure dialog: " + e.Message);
            }
        }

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

                string title;
                string subtitle;
                string body;
                var buttons = new List<AnnoncementDialog.ButtonSpec>();
                bool en = PreferEnglish();

                if (hasNotice)
                {
                    title = noticeTitle;
                    subtitle = noticeSubtitle;
                    body = noticeMessage;
                    buttons.AddRange(noticeButtons);
                }
                else
                {
                    title = string.IsNullOrEmpty(relTitle) ? ((en ? "New version " : "新版本 ") + relLatest) : relTitle;
                    subtitle = (en ? "Version " : "版本 ") + relLatest + "    " + DateTime.Now.ToString("yyyy-MM-dd HH:mm");
                    body = relNotes;
                }

                // An announcement can also drive the download when the manifest asks for it.
                // Any parsed target means there is something to download, whether or not
                // the build is newer and whether or not the update is forced.
                bool wantUpdate = relTargets.Count > 0;
                if (wantUpdate)
                {
                    buttons.Add(new AnnoncementDialog.ButtonSpec
                    {
                        text = hardUpdate ? (en ? "Update now" : "立即更新") : (en ? "Update" : "更新"),
                        isUpdate = true,
                    });
                }

                // A forced update intentionally offers no way out. The single exception is
                // the session escape granted after repeated download failures.
                if (!hardUpdate && downloadFailStreak < 3)
                {
                    if (wantUpdate)
                    {
                        // Ignore this launch only: the prompt returns next start.
                        buttons.Add(new AnnoncementDialog.ButtonSpec
                        {
                            text = en ? "Ignore" : "忽略",
                            action = "close_session",
                        });
                    }
                    // Stop the announcement for good.
                    buttons.Add(new AnnoncementDialog.ButtonSpec
                    {
                        text = en ? "Don't show again" : "不再提示",
                        action = "close",
                    });
                }
                else
                {
                    // Reached either for a forced update after three failures, or for a
                    // normal announcement whose download keeps failing.
                    buttons.Add(new AnnoncementDialog.ButtonSpec
                    {
                        text = hardUpdate ? (en ? "Continue (offline)" : "离线继续")
                                          : (en ? "Continue without updating" : "暂不更新"),
                        action = "close_session",
                    });
                }

                string versionLine = (PreferEnglish() ? "Rain Meadow " : "雨甸 ")
                                            + global::RainMeadow.RainMeadow.MeadowVersionStr;

                UnityEngine.Debug.Log("[AndroidExtras] show dialog: hasNotice=" + hasNotice
                                      + " hasRelease=" + hasRelease
                                      + " buttons=" + buttons.Count
                                      + " images=" + noticeImages.Count);

                // Download any images before showing the dialog and recording the read state.
                if (noticeImages.Count > 0 && host != null && hasNotice)
                {
                    host.StartCoroutine(DownloadImagesThenShow(pm, title, subtitle, body, versionLine, buttons));
                    return;
                }

                var dlg = new AnnoncementDialog(pm, title, subtitle, body, versionLine, buttons, BeginUpdate, OnDismiss);
                pm.ShowDialog(dlg);

                if (!dlg.Build())
                {
                    UnityEngine.Debug.LogError("[AndroidExtras] dialog build failed; notice NOT marked as read");
                    return;
                }

                // The read marker is written by the button the player actually presses,
                // so a session-only close can leave the announcement pending.
                UnityEngine.Debug.Log("[AndroidExtras] dialog shown: " + noticeVersion);
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogError("[AndroidExtras] content dialog: " + e.Message);
            }
        }

        // ============ Announcement images ============

        private static IEnumerator DownloadImagesThenShow(ProcessManager pm, string title, string subtitle,
                                                          string body, string versionLine,
                                                          List<AnnoncementDialog.ButtonSpec> buttons)
        {
            var textures = new List<Texture2D>();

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

                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (tex.LoadImage(data)) textures.Add(tex);
                else UnityEngine.Debug.LogWarning("[AndroidExtras] image decode failed: " + url);
            }

            try
            {
                var dlg = new AnnoncementDialog(pm, title, subtitle, body, versionLine,
                                                buttons, BeginUpdate, OnDismiss, textures, noticeFps);
                pm.ShowDialog(dlg);

                if (!dlg.Build())
                {
                    UnityEngine.Debug.LogError("[AndroidExtras] image dialog build failed; notice NOT marked as read");
                    yield break;
                }

                if (hasNotice)
                {
                    // Track image failures so a broken image URL cannot pin the dialog forever.
                    bool imgWanted = noticeImages.Count > 0;
                    bool imgGot = textures.Count > 0;
                    if (!imgWanted || imgGot)
                    {
                        WriteState("notice_img_fail", "0");
                    }
                    else
                    {
                        int fails;
                        int.TryParse(ReadState("notice_img_fail"), out fails);
                        fails++;
                        WriteState("notice_img_fail", fails.ToString());
                        UnityEngine.Debug.LogWarning("[AndroidExtras] notice image missing (fail=" + fails + "/3)");
                    }
                }
                UnityEngine.Debug.Log("[AndroidExtras] dialog shown (with images): " + noticeVersion);
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogError("[AndroidExtras] image dialog failed: " + e);
            }
        }

        // ============ Download targets ============

        /// <summary>
        /// Handles a non-link, non-update button press.
        /// A persistent close records the announcement as read; a session close only
        /// suppresses the dialog until the next launch.
        /// </summary>
        private static void OnDismiss(string action)
        {
            bool session = string.Equals(action, "close_session", StringComparison.OrdinalIgnoreCase);
            if (session)
            {
                noticeDismissedThisSession = true;
                UnityEngine.Debug.Log("[AndroidExtras] dismissed for this session");
                return;
            }

            // Persistent dismissal.
            noticeDismissedThisSession = true;
            if (hasNotice && !string.IsNullOrEmpty(noticeReadKey)) WriteState("notice", noticeReadKey);
            if (hasRelease && !relForce) WriteState("release", relLatest);
            UnityEngine.Debug.Log("[AndroidExtras] dismissed permanently: " + noticeVersion);
        }

        private static DialogNotify downloadingNotice;
        private static string downloadingText = "";

        /// <summary>
        /// Keeps a "downloading" notice on screen with the current percentage.
        /// The dialog is created once and its label refreshed as the transfer advances.
        /// </summary>
        private static void ShowDownloading(float ratio, int index, int total)
        {
            try
            {
                if (host == null) return;
                var pm = host.processManager;
                if (pm == null) return;
                bool en = PreferEnglish();
                int pct = Mathf.RoundToInt(Mathf.Clamp01(ratio) * 100f);
                string text = en
                    ? "Downloading update " + index + "/" + total + "  " + pct + "%"
                    : "正在下载更新 " + index + "/" + total + "  " + pct + "%";
                if (text == downloadingText) return;
                downloadingText = text;

                // DialogNotify exposes no label handle, so replace it when the percentage
                // changes. Steps are coarse to keep dialog churn low.
                if (downloadingNotice != null)
                {
                    try { pm.StopSideProcess(downloadingNotice); } catch { }
                    downloadingNotice = null;
                }
                downloadingNotice = new DialogNotify(text, NoticeSize, pm, () => { });
                pm.ShowDialog(downloadingNotice);
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogError("[AndroidExtras] downloading notice: " + e.Message);
            }
        }

        private static void CloseDownloading()
        {
            try
            {
                if (downloadingNotice != null)
                {
                    host?.processManager?.StopSideProcess(downloadingNotice);
                }
            }
            catch { }
            downloadingNotice = null;
            downloadingText = "";
        }

        /// <summary>
        /// Entry point for the dialog update button. Prefers the differential plan when
        /// the release check produced one, otherwise falls back to manifest targets.
        /// </summary>
        private static void BeginUpdate()
        {
            if (updatePlan != null) { BeginDownload(); return; }
            BeginManifestDownload();
        }

        /// <summary>Downloads the files listed in version.json targets.</summary>
        private static void BeginManifestDownload()
        {
            if (string.IsNullOrEmpty(relDownload)) { OpenUrl(RepoUrl); return; }
            if (host == null) { OpenUrl(relDownload); return; }

            // The player chose to update: record the announcement as handled now so a
            // failed or slow download cannot make the prompt reappear on every launch.
            if (hasNotice && !string.IsNullOrEmpty(noticeReadKey)) WriteState("notice", noticeReadKey);
            WriteState("release", relLatest);

            host.StartCoroutine(Download());
        }

        private static IEnumerator Download()
        {
            string root = ModRoot();
            if (string.IsNullOrEmpty(root)) { OpenUrl(relDownload); yield break; }

            int ok = 0;
            int fail = 0;

            int index = 0;
            foreach (var spec in relTargets)
            {
                index++;
                string url = string.IsNullOrWhiteSpace(spec.url) ? relDownload : spec.url;
                if (string.IsNullOrWhiteSpace(url))
                {
                    UnityEngine.Debug.LogError("[AndroidExtras] no url for " + spec.path);
                    fail++;
                    continue;
                }

                byte[] data = null;
                using (var req = UnityWebRequest.Get(Proxyify(url)))
                {
                    req.timeout = 180;
                    var op = req.SendWebRequest();
                    // Keep the loading notice fresh while the transfer runs.
                    while (!op.isDone)
                    {
                        ShowDownloading(req.downloadProgress, index, relTargets.Count);
                        yield return null;
                    }
                    if (req.result == UnityWebRequest.Result.Success)
                        data = req.downloadHandler.data;
                    else
                        UnityEngine.Debug.LogError("[AndroidExtras] download failed (" + spec.path + "): " + req.result);
                }

                if (data == null || data.Length == 0) { fail++; continue; }

                if (!string.IsNullOrWhiteSpace(spec.sha256))
                {
                    string actual = Sha256Hex(data);
                    if (!string.Equals(actual, spec.sha256.Trim(), StringComparison.OrdinalIgnoreCase))
                    {
                        UnityEngine.Debug.LogError("[AndroidExtras] sha256 mismatch for " + spec.path
                                       + " expect " + spec.sha256.Trim() + " actual " + actual);
                        fail++;
                        continue;
                    }
                }

                try
                {
                    string full = Path.Combine(root, spec.path.Replace('/', Path.DirectorySeparatorChar));
                    string dir = Path.GetDirectoryName(full);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                    File.WriteAllBytes(full + ".new", data);
                    ok++;
                    UnityEngine.Debug.Log("[AndroidExtras] staged: " + spec.path + " (" + data.Length + " bytes)");
                }
                catch (Exception e)
                {
                    UnityEngine.Debug.LogError("[AndroidExtras] stage failed: " + spec.path + " / " + e.Message);
                    fail++;
                }
            }

            if (ok == 0)
            {
                // Nothing downloaded. Count the failure so a forced update can grant a
                // session escape after three attempts, and let the prompt reappear.
                downloadFailStreak++;
                contentDialogShown = false;
                UnityEngine.Debug.LogWarning("[AndroidExtras] download failed, streak=" + downloadFailStreak);
                if (downloadFailStreak < 3) OpenUrl(relDownload);
                yield break;
            }

            // At least one file staged: clear the streak so the next launch starts fresh.
            downloadFailStreak = 0;
            ShowRestart(ok, fail);
        }

        private static string Sha256Hex(byte[] data)
        {
            try
            {
                using (var sha = System.Security.Cryptography.SHA256.Create())
                {
                    var hash = sha.ComputeHash(data);
                    var sb = new System.Text.StringBuilder(hash.Length * 2);
                    foreach (var b in hash) sb.Append(b.ToString("x2"));
                    return sb.ToString();
                }
            }
            catch { return ""; }
        }

        private static void ShowRestart(int ok, int fail)
        {
            try
            {
                CloseDownloading();
                var pm = host?.processManager;
                if (pm == null) return;
                bool en = PreferEnglish();
                string body = en
                    ? "Downloaded " + ok + " file(s)"
                    : "\u5df2\u4e0b\u8f7d " + ok + " \u4e2a\u6587\u4ef6";
                if (fail > 0) body += en ? (", " + fail + " failed") : ("\uff0c" + fail + " \u4e2a\u5931\u8d25");
                body += en
                    ? ".\n\nThe game will now close so the update can be applied.\nOpen the game again to finish."
                    : "\u3002\n\n\u6e38\u620f\u5c06\u81ea\u52a8\u5173\u95ed\u4ee5\u5e94\u7528\u66f4\u65b0\u3002\n\u8bf7\u91cd\u65b0\u6253\u5f00\u6e38\u620f\u5b8c\u6210\u66f4\u65b0\u3002";

                // Quitting from the dialog callback applies the staged files on relaunch.
                pm.ShowDialog(new DialogNotify(body, NoticeSize, pm, () =>
                {
                    try
                    {
                        UnityEngine.Debug.Log("[AndroidExtras] quitting to apply update");
                        Application.Quit();
                    }
                    catch (Exception e)
                    {
                        UnityEngine.Debug.LogError("[AndroidExtras] quit failed: " + e.Message);
                    }
                }));
            }
            catch (Exception e) { UnityEngine.Debug.LogError("[AndroidExtras] restart: " + e.Message); }
        }

        // ============ Utilities ============

        private static void OpenUrl(string url)
        {
            try { Application.OpenURL(string.IsNullOrEmpty(url) ? RepoUrl : url); }
            catch (Exception e) { UnityEngine.Debug.LogError("[AndroidExtras] open url: " + e.Message); }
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