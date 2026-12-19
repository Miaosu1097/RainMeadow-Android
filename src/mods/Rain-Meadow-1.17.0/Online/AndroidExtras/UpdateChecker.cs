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

        private static string VersionRequestUrl(string url)
        {
            try
            {
                return url + (url.Contains("?") ? "&" : "?") + "nocache="
                    + DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            }
            catch { return url; }
        }

        private static readonly string[] VersionUrls =
        {
            // 顺序按"国内实测能通"排：代理 → GitHub API → raw → jsdelivr → ghfast
            // 2026-12 实测：raw / ghfast / jsdelivr / ghproxy.net 均被阻断，gh-proxy 约 2.1s，api 约 0.7s
            "https://gh-proxy.com/" + VersionRawUrl,
            VersionApiUrl,
            VersionRawUrl,
            // jsdelivr 有约 12 小时缓存，放后面：能连通时可用，但公告可能不是最新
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
        private static float noticeDialogShownAt = -1f;
        // 玩家主动点"公告"按钮时为 true：忽略"已读/不再显示"，强制弹一次
        private static bool forceShow;
        private static Menu.Dialog forceDialog;
        private static float forceDeadline;
        // 公告内容正在准备（下图片）时为 true：等待窗保持显示，避免"关了窗干等"
        private static bool contentPending;
        // 等待窗被取消/超时后为 true：迟到的公告结果直接丢弃
        private static bool suppressShow;
        // 图片阶段的单独时限
        private static float contentDeadline;
        private static int lastCaptionSecond = -1;
        // ── 手动"公告"专用拉取状态（与进游戏自动拉取完全独立，互不影响）──
        private enum ForceStage { Idle, Fetching, Done, Failed }
        private static ForceStage forceStage = ForceStage.Idle;
        private static int forceSourceIndex;          // 1 起，用于显示"1号"
        private static float forceSourceDeadline;     // 当前源的截止时间
        private static string forceSourceHost = "";
        /// <summary>手动拉取时每个源最多等 15 秒，失败立刻换下一个。</summary>
        private const float ForceSourceTimeoutSeconds = 15f;
        private const float ForceTimeoutSeconds = 25f;
        private const float ImageTimeoutSeconds = 15f;
        private static string noticeTitle;
        private static string noticeMessage;
        private static string noticeSubtitle;
        /// <summary>副标题右侧的"手机雨甸最新版本：X（状态）"。</summary>
        private static string noticeSubtitleNote = "";
        /// <summary>右侧版本提示的颜色状态：1=公告更新(绿) 0=相同(白) 2=本地更新(红)。</summary>
        private static int noticeSubtitleNoteState;
        /// <summary>
        /// 本次公告是否为"强制更新"：有更新按钮，且没有任何关闭/忽略类按钮。
        /// 强制更新时下载进度窗不提供"取消"，避免玩家点更新后取消继续用旧版。
        /// （允许同时存在"我要反馈"这类非关闭按钮）
        /// </summary>
        private static bool noticeForced;
        /// <summary>本地模拟"强制更新公告"的开关文件（存在即视为强制，仅测试用）。</summary>
        private static string ForceNoticeFlagPath =>
            Path.Combine(Paths.ConfigPath, "RainMeadow.pe.force-notice.txt");

        /// <summary>当前是否还欠着一个强制更新（用于拦截联机入口）。</summary>
        internal static bool MandatoryUpdatePending() => noticeForced && hasNotice;

        /// <summary>被强制更新拦下时给玩家看的提示。</summary>
        internal static void ShowMandatoryBlockDialog(Menu.Menu menu)
        {
            try
            {
                var pm = menu?.manager;
                if (pm == null) return;
                bool en = PreferEnglish();
                pm.ShowDialog(new DialogNotify(
                    en ? "This update is mandatory. Please install it before playing online."
                       : "这是强制更新，请先完成更新再联机。",
                    new Vector2(700f, 240f), pm, () => { }));
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[AndroidExtras] mandatory block dialog: " + e.Message);
            }
        }
        private static string noticeReadKey = "";
        private static string? noticeUpdateTag;
        /// <summary>A file the announcement can install without going through a Release.</summary>
        private sealed class ManifestTarget
        {
            internal string path;
            internal string url;
            internal string sha256;
            internal long size;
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
                      + " pe=" + AndroidBuildInfo.PeVersion
                      + " self=" + SelfFingerprint());
            // 单独一行，便于在日志里一眼搜到"到底加载的是哪个手机版"
            UnityEngine.Debug.Log("[AndroidExtras] PE build = " + AndroidBuildInfo.PeVersion
                                  + " (Rain Meadow " + global::RainMeadow.RainMeadow.MeadowVersionStr + ")");
            // 游玩时长统计（持久化，公共目录不可写时自动降级）
            PlaytimeTracker.Install();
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

        /// <summary>
        /// 玩家点"公告"按钮：先弹等待窗（带动画），拉到就关窗并立刻显示公告；
        /// 超过 25 秒没拉到则关窗并提示网络错误。无视"已读 / 永久忽略"。
        /// </summary>
        internal static void ForceShowNotice(Menu.Menu menu)
        {
            try
            {
                if (host == null || menu == null) return;
                if (forceShow) return;
                if (menu.manager.dialog != null) return;   // 已有弹窗，避免叠加

                forceShow = true;
                contentPending = false;
                suppressShow = false;
                lastCaptionSecond = -1;
                hasNotice = false;
                contentDialogShown = false;
                // 手动拉取：每个源 15 秒，最多跑完所有源（+20 秒兜底），而不是原来固定的 25 秒
                forceDeadline = Time.realtimeSinceStartup
                                + ForceSourceTimeoutSeconds * (VersionUrls.Length + 1);
                forceStage = ForceStage.Fetching;
                forceSourceIndex = 0;
                forceSourceHost = "";
                forceSourceDeadline = Time.realtimeSinceStartup + ForceSourceTimeoutSeconds;

                try
                {
                    // 带"取消"按钮的等待窗：拉不到也不会卡住玩家
                    forceDialog = new AndroidCancelDialog(menu,
                        AndroidTranslations.T("Fetching announcement..."),
                        AndroidTranslations.IsChineseNow() ? "取消" : "Cancel",
                        CancelForceNotice);
                    menu.manager.ShowDialog(forceDialog);
                }
                catch (Exception e)
                {
                    UnityEngine.Debug.LogWarning("[AndroidExtras] wait dialog failed: " + e.Message);
                }

                UnityEngine.Debug.Log("[AndroidExtras] forced notice refresh requested");
                // 手动拉取走独立协程，绝不复用/干扰进游戏那次自动检查
                if (host != null) host.StartCoroutine(ForceFetch());
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogError("[AndroidExtras] forced notice failed: " + e);
            }
        }

        /// <summary>等待窗上点了"取消"：停止等待，迟到的结果不再弹。</summary>
        private static void CancelForceNotice()
        {
            forceShow = false;
            contentPending = false;
            suppressShow = true;   // 迟到的公告结果直接丢弃
            contentDialogShown = true;
            forceStage = ForceStage.Idle;
            forceDialog = null;   // 对话框由它自己关闭
            UnityEngine.Debug.Log("[AndroidExtras] forced notice cancelled by user");
        }

        private static void CloseForceDialog()
        {
            try
            {
                var dialog = forceDialog;
                forceDialog = null;
                if (dialog == null) return;
                var pm = host != null ? host.processManager : dialog.manager;
                pm?.StopSideProcess(dialog);
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[AndroidExtras] close wait dialog: " + e.Message);
            }
        }

        /// <summary>把等待窗标题更新成"…还剩 Ns"，同一秒内不重复设置。</summary>
        private static void SetForceCountdown(float deadline, string key)
        {
            try
            {
                int remain = Mathf.Max(0, Mathf.CeilToInt(deadline - Time.realtimeSinceStartup));
                if (remain == lastCaptionSecond) return;
                lastCaptionSecond = remain;
                (forceDialog as AndroidCancelDialog)?.SetCaption(
                    AndroidTranslations.T(key) + " " + remain + "s");
            }
            catch { }
        }

        /// <summary>等待超时：关等待窗、弹网络错误，并把迟到的公告结果屏蔽掉。</summary>
        private static void FailForcedNotice(RainWorld self)
        {
            suppressShow = true;
            contentPending = false;
            forceShow = false;
            contentDialogShown = true;
            forceStage = ForceStage.Idle;
            CloseForceDialog();
            ShowForceFailure(self);
        }

        /// <summary>更新等待窗标题（例如图片加载阶段），不重建窗口。</summary>
        private static void SetForceCaption(string key)
        {
            try
            {
                if (forceDialog is AndroidCancelDialog dialog)
                    dialog.SetCaption(AndroidTranslations.T(key));
            }
            catch { }
        }

        /// <summary>取 URL 里显示用的主机名（代理源显示代理域名，方便玩家看是哪个源）。</summary>
        private static string HostOf(string url)
        {
            try { return new Uri(url).Host; }
            catch { return url; }
        }

        /// <summary>
        /// 手动"公告"等待窗的两行标题：
        ///   正在获取公告...12s
        ///   （当前获取源：1号-gh-proxy.com）
        /// 同一秒内不重复刷新，避免每帧重建文字。
        /// </summary>
        private static void SetForceFetchCaption()
        {
            try
            {
                int remain = Mathf.Max(0, Mathf.CeilToInt(forceSourceDeadline - Time.realtimeSinceStartup));
                if (remain == lastCaptionSecond) return;
                lastCaptionSecond = remain;
                bool zh = AndroidTranslations.IsChineseNow();
                string line1 = AndroidTranslations.T("Fetching announcement...") + " " + remain + "s";
                string line2 = forceSourceIndex > 0
                    ? (zh ? "（当前获取源：" + forceSourceIndex + "号-" + forceSourceHost + "）"
                          : "(source " + forceSourceIndex + ": " + forceSourceHost + ")")
                    : (zh ? "（正在准备…）" : "(preparing...)");
                (forceDialog as AndroidCancelDialog)?.SetCaption(line1 + "\n" + line2);
            }
            catch { }
        }

        /// <summary>
        /// 手动"公告"的专用拉取：每个源最多等 15 秒，失败立刻换下一个；
        /// 全部失败才判失败。与进游戏那次自动检查（Fetch）完全独立，互不影响。
        /// </summary>
        private static IEnumerator ForceFetch()
        {
            for (int i = 0; i < VersionUrls.Length; i++)
            {
                if (!forceShow || suppressShow) yield break;   // 玩家已取消
                string url = VersionRequestUrl(VersionUrls[i]);
                forceSourceIndex = i + 1;
                forceSourceHost = HostOf(url);
                forceSourceDeadline = Time.realtimeSinceStartup + ForceSourceTimeoutSeconds;
                lastCaptionSecond = -1;   // 换源后立刻刷新标题
                string body = null;
                float t0 = Time.realtimeSinceStartup;
                using (var req = UnityWebRequest.Get(url))
                {
                    req.timeout = (int)ForceSourceTimeoutSeconds;
                    yield return req.SendWebRequest();
                    float ms = (Time.realtimeSinceStartup - t0) * 1000f;
                    if (req.result != UnityWebRequest.Result.Success)
                    {
                        UnityEngine.Debug.LogWarning("[AndroidExtras] forced source failed (" + (i + 1) + "): "
                                                     + req.result + " " + (int)ms + "ms");
                        continue;
                    }
                    body = req.downloadHandler.text;
                    UnityEngine.Debug.Log("[AndroidExtras] forced source ok: #" + (i + 1) + " " + (int)ms + "ms");
                }
                try
                {
                    var candidate = JObject.Parse(body);
                    if (url == VersionApiUrl)
                    {
                        string encoded = candidate.Value<string>("content")
                                         ?? throw new InvalidDataException("Missing contents.");
                        candidate = JObject.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(encoded)));
                    }
                    if (!candidate.TryGetValue("notice", out var notice)
                        || (notice.Type != JTokenType.Null && notice is not JObject))
                        throw new InvalidDataException("Invalid announcement field.");
                    if (notice is JObject data) ParseNotice(data);
                    if (forceShow && !suppressShow) forceStage = ForceStage.Done;
                    yield break;
                }
                catch (Exception error)
                {
                    UnityEngine.Debug.LogWarning("[AndroidExtras] forced invalid notice: " + error.Message);
                }
            }
            if (forceShow && !suppressShow) forceStage = ForceStage.Failed;
        }

        private static void ShowForceFailure(RainWorld self)
        {
            try
            {
                var pm = self.processManager;
                if (pm == null) return;
                // 用真正的模态 Dialog（DialogNotify）而不是 SimpleDialogBoxNotify：
                // 后者只是挂在菜单上的 MenuObject，点"确定"不会吃掉输入，
                // 点击会穿透到背后的房间列表卡片，触发选房/加入等意外操作。
                pm.ShowDialog(new DialogNotify(
                    AndroidTranslations.T("Network error: failed to fetch the announcement."),
                    new Vector2(680f, 260f), pm, () => { }));
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogError("[AndroidExtras] force failure dialog: " + e);
            }
        }


        private static void Tick(On.RainWorld.orig_Update orig, RainWorld self)
        {
            orig(self);
            try
            {
#if MEADOW_STEAM_PROBE
                try { StartupSilentLogin.Tick(self); } catch { }
#endif
                try { PeVanillaModBypass.Tick(); } catch { }
                if (!IsMenuReady(self)) return;
                // ── 主动"公告"：等待窗一直保持到公告真正弹出（含图片下载阶段）──
                if (forceShow)
                {
                    if (!contentPending)
                    {
                        if (forceStage == ForceStage.Done && hasNotice)
                        {
                            contentPending = true;
                            contentDeadline = Time.realtimeSinceStartup + ImageTimeoutSeconds;
                            ShowContent(self);   // ShowNoticeDialog 里才会关等待窗
                            return;
                        }
                        // 所有源都失败 / 兜底时限到了 / 服务器上没有公告 → 提示网络错误
                        if (forceStage == ForceStage.Failed
                            || (forceStage == ForceStage.Done && !hasNotice)
                            || Time.realtimeSinceStartup > forceDeadline)
                        {
                            FailForcedNotice(self);
                            return;
                        }
                        SetForceFetchCaption();
                        return;
                    }
                    // 图片阶段：也有独立时限，标题带剩余秒数
                    if (Time.realtimeSinceStartup > contentDeadline)
                    {
                        FailForcedNotice(self);
                        return;
                    }
                    SetForceCountdown(contentDeadline, "Loading announcement images...");
                    return;
                }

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
                        if (hasNotice && !contentDialogShown && !contentPending)
                        {
                            contentPending = true;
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
            {
                if (!url.Contains("nocache="))
                    url += (url.Contains("?") ? "&" : "?") + "nocache="
                        + DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                return "https://gh-proxy.com/" + url;
            }
            // Release 资产（releases/download/<tag>/<file>）同样走代理，国内才拉得到。
            // 这样公告的 targets 可以直接指向"某个 tag 的 release 资产"，产物不可变、可寻址。
            const string gh = "https://github.com/";
            if (url.StartsWith(gh, StringComparison.OrdinalIgnoreCase)
                && url.IndexOf("/releases/download/", StringComparison.OrdinalIgnoreCase) > 0)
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
                string url = VersionRequestUrl(VersionUrls[i]);
                string body;
                float t0 = Time.realtimeSinceStartup;
                using (var req = UnityWebRequest.Get(url))
                {
                    // 单源超时 10 秒：实测 gh-proxy 冷启动可达 6.4s（见日志 "notice source ok: #0 6377ms"），
                    // 之前 4 秒会把这个唯一能通的源直接误杀，这才是"很难拉到"的真正原因。
                    req.timeout = 10;
                    yield return req.SendWebRequest();
                    float ms = (Time.realtimeSinceStartup - t0) * 1000f;
                    if (req.result != UnityWebRequest.Result.Success)
                    {
                        UnityEngine.Debug.LogWarning("[AndroidExtras] Notice source failed (" + i + "): "
                                                     + req.result + " " + (int)ms + "ms");
                        continue;
                    }
                    body = req.downloadHandler.text;
                    UnityEngine.Debug.Log("[AndroidExtras] notice source ok: #" + i + " " + (int)ms + "ms");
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
            // 玩家主动点"公告"时无视已读标记，强制再弹一次
            if (!forceShow && (seen == readKey || (en && seen == v))) return;

            noticeReadKey = readKey;
            noticeTitle = PickLang(o, "title", "title_en", en) ?? (en ? "Notice" : "公告");
            noticeMessage = PickLang(o, "message", "message_en", en) ?? "";
            string updated = o.Value<string>("updated") ?? "";
            noticeSubtitle = (en ? "Notice #" : "公告 #") + v + (string.IsNullOrEmpty(updated) ? "" : "    " + updated);

            // 副标题右侧：公告带来的"手机雨甸最新版本"，与当前 DLL 的版本号比较后给出提示
            //   显示形如：手机雨甸最新版本：(本地)2.0.0 --> 2.0.2（可更新！）
            //   notice.pe_version 缺失（旧公告）→ 不显示，避免误导
            string noticePe = o.Value<string>("pe_version");
            if (!string.IsNullOrWhiteSpace(noticePe))
            {
                string head = en ? "Latest Rain Meadow PE build: " : "雨甸PE最新版本：";
                string arrow = en ? " --> " : " --> ";
                string localPart = (en ? "(local)" : "(本地)") + AndroidBuildInfo.PeVersion;
                int cmp = AndroidBuildInfo.Compare(noticePe, AndroidBuildInfo.PeVersion);
                string state = cmp > 0
                    ? (en ? " (update available!)" : "（可更新！）")
                    : cmp == 0
                        ? (en ? " (current)" : "（当前版本）")
                        : (en ? " (will downgrade!)" : "（回退！）");
                noticeSubtitleNote = head + localPart + arrow + noticePe.Trim() + state;
                noticeSubtitleNoteState = cmp > 0 ? 1 : (cmp == 0 ? 0 : 2);
            }
            else
            {
                noticeSubtitleNote = "";
                noticeSubtitleNoteState = 0;
            }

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
                        size = entry.Value<long?>("size") ?? 0,
                    });
                }
            }
            if (noticeTargets.Count == 0 && !string.IsNullOrWhiteSpace(o.Value<string>("download")))
                noticeTargets.Add(new ManifestTarget { path = "plugins/Rain Meadow.dll" });
            noticeDownloadUrl = o.Value<string>("download");


            // ── 判定"强制更新"：有更新按钮，且没有任何 close / close_session 按钮 ──
            //    允许同时带"我要反馈"这类 url 按钮，不算关闭。
            //    必须在按钮与 release.tag 都解析完之后再算。
            bool hasUpdateButton = noticeUpdateTag != null;
            bool hasCloseButton = noticeButtons.Count == 0;   // 无按钮时 ShowContent 会自动补"关闭"
            foreach (var b in noticeButtons)
            {
                if (b.isUpdate || string.Equals(b.action, "update", StringComparison.OrdinalIgnoreCase))
                    hasUpdateButton = true;
                if (string.Equals(b.action, "close", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(b.action, "close_session", StringComparison.OrdinalIgnoreCase)
                    || string.IsNullOrWhiteSpace(b.action))     // 无 action 的按钮默认就是关闭
                    hasCloseButton = true;
            }
            noticeForced = hasUpdateButton && !hasCloseButton;
            // 本地模拟开关：存在这个文件时，无论公告怎么写都按"强制更新"处理（仅本地测试用）
            try
            {
                if (File.Exists(ForceNoticeFlagPath))
                {
                    noticeForced = true;
                    UnityEngine.Debug.Log("[AndroidExtras] force-notice flag file found, treating notice as mandatory");
                }
            }
            catch { }
            UnityEngine.Debug.Log("[AndroidExtras] notice forced=" + noticeForced
                                  + " (update=" + hasUpdateButton + " close=" + hasCloseButton + ")");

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
                // 强制更新：把"关闭/永久忽略"类按钮直接剔除，避免用户点到它导致弹窗关不掉、输入卡死
                // 注意：只删"纯关闭"按钮——带 url 的（例如"我要反馈"）即使没有 action 也要保留
                if (noticeForced)
                {
                    int removed = buttons.RemoveAll(b =>
                        string.Equals(b.action, "close", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(b.action, "close_session", StringComparison.OrdinalIgnoreCase)
                        || (string.IsNullOrWhiteSpace(b.action)
                            && string.IsNullOrWhiteSpace(b.url)
                            && !b.isUpdate));
                    if (removed > 0)
                        UnityEngine.Debug.Log("[AndroidExtras] mandatory notice: removed " + removed + " close button(s)");
                }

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
            if (suppressShow)
            {
                // 等待窗已被取消/超时：迟到的结果直接丢弃（避免"关了又冒出来"）
                suppressShow = false;
                contentPending = false;
                CloseForceDialog();
                DestroyNoticeTextures(textures);
                return;
            }

            // ⚠ 必须在 ShowDialog(公告) 之前关掉等待窗：
            //   若先弹公告，等待窗会被 ProcessManager 压进 dialogStack；
            //   之后 StopSideProcess(等待窗) 不会清 dialog，公告关闭时 ShowNextDialog()
            //   会把已销毁的等待窗重新弹出来 → 整个菜单输入被吞（返回键也失效）。
            CloseForceDialog();

            AnnoncementDialog? dialog = null;
            bool shown = false;
            try
            {
                dialog = new AnnoncementDialog(pm, noticeTitle, noticeSubtitle, noticeMessage, versionLine,
                    buttons, BeginDownload, OnNoticeDismissed, textures, noticeFps, noticeSubtitleNote, noticeSubtitleNoteState,
                    noticeForced);
                if (!dialog.Build()) return;
                pm.ShowDialog(dialog);
                noticeDialogShownAt = Time.realtimeSinceStartup;
                shown = true;
                // 公告真正弹出了，这时才收尾
                contentDialogShown = true;
                contentPending = false;
                forceShow = false;
            }
            finally
            {
                if (!shown)
                {
                    if (dialog != null) dialog.ShutDownProcess();
                    else DestroyNoticeTextures(textures);
                    // 构建失败也不要卡在等待窗
                    contentPending = false;
                    forceShow = false;
                    contentDialogShown = true;
                    CloseForceDialog();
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
                    // 图片阶段也保持等待窗可见，并把标题换成"加载图片"
                    SetForceCaption("Loading announcement images...");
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