using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Menu;
using UnityEngine;
using UnityEngine.Networking;

namespace RainMeadow
{
    internal static partial class UpdateChecker
    {
        private const string ReleaseRoot = "https://github.com/Miaosu1097/RainMeadow-Android/releases";

        private static AndroidUpdatePlan? updatePlan;
        private static bool deltaPreparing;
        private static Task? manifestInstall;
        private static bool deltaConfirm;
        private static bool deltaFailed;
        // 失败原因（分类后的用户可读文案），供失败对话框使用
        private static string deltaFailReason;
        private static string deltaFailKind = "unknown";
        private static string ClassifyFailure(string? message)
        {
            string m = message ?? "";
            if (m.Length == 0) return "unknown";
            if (m.Contains("checksum", StringComparison.OrdinalIgnoreCase)
                || m.Contains("Empty update file", StringComparison.OrdinalIgnoreCase)
                || m.Contains("Modified staged file", StringComparison.OrdinalIgnoreCase))
                return "checksum";
            if (m.Contains("Installed mod files changed", StringComparison.OrdinalIgnoreCase)
                || m.Contains("do not match the target release", StringComparison.OrdinalIgnoreCase)
                || m.Contains("changed during download", StringComparison.OrdinalIgnoreCase))
                return "base";
            if (m.Contains("ENOSPC", StringComparison.OrdinalIgnoreCase)
                || m.Contains("No space left", StringComparison.OrdinalIgnoreCase)
                || m.Contains("space", StringComparison.OrdinalIgnoreCase))
                return "space";
            if (m.Contains("Unauthorized", StringComparison.OrdinalIgnoreCase)
                || m.Contains("denied", StringComparison.OrdinalIgnoreCase)
                || m.Contains("Permission", StringComparison.OrdinalIgnoreCase)
                || m.Contains("EACCES", StringComparison.OrdinalIgnoreCase)
                || m.Contains("Read-only", StringComparison.OrdinalIgnoreCase))
                return "permission";
            if (m.Contains("IOException", StringComparison.OrdinalIgnoreCase)
                || m.Contains("being used", StringComparison.OrdinalIgnoreCase)
                || m.Contains("sharing violation", StringComparison.OrdinalIgnoreCase)
                || m.Contains("locked", StringComparison.OrdinalIgnoreCase))
                return "write";
            if (m.Contains("Unsafe", StringComparison.OrdinalIgnoreCase)
                || m.Contains("Reserved manifest target", StringComparison.OrdinalIgnoreCase)
                || m.Contains("already staged", StringComparison.OrdinalIgnoreCase))
                return "unknown";
            if (m.Contains("Connect", StringComparison.OrdinalIgnoreCase)
                || m.Contains("timeout", StringComparison.OrdinalIgnoreCase)
                || m.Contains("Network", StringComparison.OrdinalIgnoreCase)
                || m.Contains("Cannot resolve", StringComparison.OrdinalIgnoreCase)
                || m.Contains("HTTP", StringComparison.OrdinalIgnoreCase))
                return "network";
            return "unknown";
        }
        private static string FailureText(string kind, bool en)
        {
            switch (kind)
            {
                case "checksum":
                    return en ? "The downloaded update failed verification. Retry or download the full package."
                              : "更新文件校验失败：下载可能已损坏，请重试或下载完整安装包。";
                case "base":
                    return en ? "Local mod files were modified, so the incremental update cannot be applied. Download the full package."
                              : "本地模组文件已被改动，无法增量更新，请下载完整安装包。";
                case "space":
                    return en ? "Not enough free storage space to install the update. Free some space and retry."
                              : "存储空间不足，无法安装更新。请清理空间后重试。";
                case "permission":
                    return en ? "No write permission for an update folder or file. Check mod folder permissions and retry."
                              : "更新目录或文件没有写入权限，请检查模组目录权限后重试。";
                case "write":
                    return en ? "Could not write the update files. A file may be in use or the folder cannot be written; restart and retry."
                              : "写入更新文件失败：文件可能被占用或目录不可写，请重启后重试。";
                case "network":
                    return en ? "Could not download the update. Check the network connection, restart and retry."
                              : "更新下载失败：请检查网络连接，重启后重试。";
                default:
                    return en ? "Update failed. Restart and retry, or download the full package."
                              : "更新失败：请重启后重试，或下载完整安装包。";
            }
        }

        private static string ReleaseAsset(string tag, string asset) =>
            ReleaseRoot + "/download/" + tag + "/" + Uri.EscapeDataString(asset);

        private static IEnumerator ReadReleaseIndex(string tag, string revision, Action<AndroidReleaseUpdate> receive)
        {
            using var request = UnityWebRequest.Get(ReleaseAsset(tag, AndroidReleaseUpdate.ManifestName(revision)));
            request.timeout = 12;
            yield return request.SendWebRequest();
            if (request.result != UnityWebRequest.Result.Success || request.downloadedBytes > 1024 * 1024)
            {
                UnityEngine.Debug.LogWarning("[AndroidExtras] Could not read the update manifest for " + tag);
                yield break;
            }
            try
            {
                receive(new AndroidReleaseUpdate(JObject.Parse(request.downloadHandler.text), tag, revision));
            }
            catch (Exception error)
            {
                UnityEngine.Debug.LogWarning("[AndroidExtras] Invalid update manifest for " + tag + ": " + error.Message);
            }
        }

        private static void BeginDownload()
        {
            retryOffer = null;
            if (noticeDialogShownAt > 0f && Time.realtimeSinceStartup - noticeDialogShownAt < 0.75f)
            {
                UnityEngine.Debug.Log("[AndroidExtras] update tap ignored: notice dialog just opened");
                return;
            }
            if (deltaPreparing || deltaConfirm || manifestInstall is { IsCompleted: false }) return;

            string? installedTag = AndroidReleaseUpdate.InstalledTag;
            string? revision = AndroidReleaseUpdate.GameRevision;
            int installedBuild = 0;
            bool deltaPossible = noticeUpdateTag != null && installedTag != null && revision != null
                && AndroidReleaseUpdate.TryBuild(installedTag, out installedBuild);

            if (!deltaPossible)
            {
                // No Release metadata on this build, so fall back to the file list the
                // announcement carries. Without this an updated manifest would silently
                // do nothing when Update is pressed.
                BeginManifestDownload();
                return;
            }

            if (host == null || ModRoot() is not string root)
            {
                deltaFailed = true;
                return;
            }
            deltaPreparing = true;
            updatePlan = null;
            pendingUpdateOffer = null;
            host.StartCoroutine(PrepareAnnouncedUpdateComparison(root, noticeUpdateTag!, installedTag!, revision!));
        }

        private static void BeginManifestDownload()
        {
            // 原实现在这里直接 return，玩家点“更新”会毫无反应。
            // 现在改为给出明确失败提示（走统一的失败对话框）。
            if (noticeTargets.Count == 0 || host == null || ModRoot() is not string root)
            {
                deltaFailKind = "unknown";
                deltaFailReason = PreferEnglish()
                    ? "This announcement carries no file list and this build has no release metadata. Download the full package instead."
                    : "此公告没有提供文件清单，当前版本也缺少发布信息，无法自动更新，请下载完整安装包。";
                UnityEngine.Debug.LogWarning("[AndroidExtras] update request has no install path: targets="
                    + noticeTargets.Count + " host=" + (host != null) + " root=" + (ModRoot() ?? "null"));
                deltaFailed = true;
                return;
            }
            deltaPreparing = true;
            pendingUpdateOffer = null;
            host.StartCoroutine(PrepareManifestUpdateComparison(root));
        }

        private static AndroidCancelDialog? manifestDialog;
        private static string manifestNoticeText = "";
        // 用户在"取消更新"上点了按：下载循环会尽快退出，并把已下载的暂存文件全部删掉
        private static volatile bool manifestCancel;
        private static UnityWebRequest? manifestRequest;

        private static void ShowManifestProgress(string text)
        {
            try
            {
                if (host?.processManager == null) return;

                // 已经开着等待窗：只更新标题，绝不重建（旧实现每次百分比都重建弹窗）
                if (manifestDialog != null)
                {
                    if (text != manifestNoticeText)
                    {
                        manifestNoticeText = text;
                        manifestDialog.SetCaption(text);
                    }
                    return;
                }

                var menu = host.processManager.currentMainLoop as Menu.Menu;
                if (menu == null) return;

                manifestNoticeText = text;
                manifestDialog = new AndroidCancelDialog(menu, text,
                    PreferEnglish() ? "Cancel update" : "取消更新",
                    CancelManifestDownload,
                    allowCancel: !noticeForced);
                host.processManager.ShowDialog(manifestDialog);
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[AndroidExtras] progress dialog: " + e.Message);
            }
        }

        /// <summary>"取消更新"被点击：标记取消 + 立刻中断当前请求。文件清理由协程 finally 负责。</summary>
        private static void CancelManifestDownload()
        {
            manifestCancel = true;
            try { manifestRequest?.Abort(); } catch { }
            UnityEngine.Debug.Log("[AndroidExtras] update cancelled by user");
        }

        private static void CloseManifestProgress()
        {
            try
            {
                var dialog = manifestDialog;
                manifestDialog = null;
                if (dialog != null && host?.processManager != null)
                    host.processManager.StopSideProcess(dialog);
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[AndroidExtras] close progress dialog: " + e.Message);
            }
            manifestNoticeText = "";
        }

        private static IEnumerator DownloadManifestTargets(string root)
        {
            bool en = PreferEnglish();
            ManifestFileUpdate? update = null;
            string? failure = null;
            // 本次下载会话的取消状态
            manifestCancel = false;
            manifestRequest = null;
            try
            {
                try { update = new ManifestFileUpdate(root); }
                catch (Exception error) { failure = error.Message; }
                for (int i = 0; failure == null && !manifestCancel && i < noticeTargets.Count; i++)
                {
                    var spec = noticeTargets[i];
                    string url = string.IsNullOrWhiteSpace(spec.url) ? noticeDownloadUrl : spec.url;
                    UnityWebRequest? request = null;
                    UnityWebRequestAsyncOperation? operation = null;
                    try
                    {
                        string path = update!.DownloadPath(spec.path, spec.sha256);
                        request = new UnityWebRequest(Proxyify(url), "GET",
                            new DownloadHandlerFile(path) { removeFileOnAbort = true }, null);
                        request.timeout = 180;
                        operation = request.SendWebRequest();
                        manifestRequest = request;
                    }
                    catch (Exception error) { failure = error.Message; }
                    using (request)
                    {
                        if (failure != null) break;
                        while (!operation!.isDone)
                        {
                            // 用户点了"取消更新"：立刻中断
                            if (manifestCancel)
                            {
                                try { request!.Abort(); } catch { }
                                break;
                            }
                            int pct = Mathf.RoundToInt(100f * (i + Mathf.Clamp01(request!.downloadProgress)) / noticeTargets.Count);
                            ShowManifestProgress(en ? $"Downloading update {pct}%" : $"正在下载更新 {pct}%");
                            yield return null;
                        }
                        if (manifestCancel) break;
                        if (request!.result != UnityWebRequest.Result.Success)
                        {
                            failure = spec.path + ": " + request.result;
                            break;
                        }
                    }
                    manifestRequest = null;
                }

                if (!manifestCancel && failure == null)
                {
                    // The worker owns the journal even if Unity disposes this coroutine.
                    var downloaded = update!;
                    var install = Task.Run(() =>
                    {
                        using (downloaded) downloaded.Install();
                    });
                    manifestInstall = install;
                    update = null;
                    while (!install.IsCompleted) yield return null;
                    if (install.IsFaulted || install.IsCanceled)
                        failure = install.Exception?.GetBaseException().Message ?? "Installation canceled";
                }
            }
            finally
            {
                deltaPreparing = false;
                CloseManifestProgress();
                try { update?.Dispose(); }
                catch (Exception error) { UnityEngine.Debug.LogWarning("[AndroidExtras] cleanup: " + error.Message); }
            }
// 用户取消：暂存文件已被 update.Dispose()（DeltaPackage.Discard）清掉，
            // 不弹失败框、不弹重启框；重启后仍会因为版本旧而再次看到公告。
            if (manifestCancel)
            {
                manifestCancel = false;
                manifestRequest = null;
                deltaPreparing = false;
                UnityEngine.Debug.Log("[AndroidExtras] update cancelled; staged files removed");
                yield break;
            }

            if (failure != null)
            {
                deltaFailKind = ClassifyFailure(failure);
                deltaFailReason = FailureText(deltaFailKind, en);
                UnityEngine.Debug.LogError("[AndroidExtras] manifest update failed (" + deltaFailKind + "): " + failure);
                if (host?.processManager != null)
                {
                    if (noticeForced)
                    {
                        // 强制更新：失败后回到公告，让玩家再次点"强制更新"重试（不能就这样跳过）
                        string again = en
                            ? "This update is mandatory. Please check your network and tap the update button again."
                            : "这是强制更新，请检查网络后重新点击“强制更新”重试。";
                        host.processManager.ShowDialog(new DialogNotify(
                            deltaFailReason + "\n" + again,
                            new Vector2(720f, 320f), host.processManager,
                            () =>
                            {
                                contentDialogShown = false;
                                if (host != null) ShowContent(host);
                            }));
                    }
                    else
                    {
                        host.processManager.ShowDialog(new DialogNotify(
                            deltaFailReason,
                            new Vector2(700f, 260f), host.processManager, () => { }));
                    }
                }
                yield break;
            }

            MarkNoticeRead();
            if (host?.processManager != null)
                host.processManager.ShowDialog(new DialogNotify(
                    en ? "Update installed. Quit and reopen the game." : "更新已安装，请退出并重新打开游戏。",
                    new Vector2(700f, 260f), host.processManager, () => Application.Quit()));
        }

        private static IEnumerator DownloadAnnouncedUpdate(string root, string target, string installedTag,
            int installedBuild, string revision)
        {
            var steps = new List<AndroidReleaseUpdate>();
            string next = target;
            while (next != installedTag)
            {
                AndroidReleaseUpdate? step = null;
                yield return ReadReleaseIndex(next, revision, value => step = value);
                if (step?.PreviousTag is not string previous || !AndroidReleaseUpdate.TryBuild(previous, out int previousBuild)
                    || previousBuild < installedBuild)
                {
                    deltaPreparing = false;
                    deltaFailed = true;
                    yield break;
                }

                steps.Add(step);
                next = previous;
            }

            var plan = Task.Run(() =>
            {
                steps.Reverse();
                var candidate = new AndroidUpdatePlan(installedTag, revision, steps);
                return candidate.DownloadSize < steps[steps.Count - 1].FullSize && candidate.CanInstall(root)
                    ? candidate : null;
            });
            while (!plan.IsCompleted) yield return null;
            if (plan.IsFaulted || plan.IsCanceled || plan.Result == null)
            {
                if (plan.IsFaulted)
                    UnityEngine.Debug.LogWarning("[AndroidExtras] Could not build the update plan: " + plan.Exception?.GetBaseException().Message);
                deltaPreparing = false;
                deltaFailed = true;
                yield break;
            }
            updatePlan = plan.Result;

            string work;
            try { work = DeltaPackage.BeginDownload(root); }
            catch (Exception error)
            {
                UnityEngine.Debug.LogWarning("[AndroidExtras] Could not start the delta download: " + error.Message);
                deltaPreparing = false;
                deltaFailed = true;
                yield break;
            }
            yield return PrepareDelta(root, work, updatePlan);
        }

        private static IEnumerator PrepareDelta(string root, string work, AndroidUpdatePlan plan)
        {
            bool downloaded = true;
            foreach (var release in plan.Downloads)
            {
                UnityWebRequest? request = null;
                try
                {
                    request = new UnityWebRequest(ReleaseAsset(release.Tag, DeltaPackage.ArchiveName), "GET",
                        new DownloadHandlerFile(AndroidUpdatePlan.DownloadPath(work, release)) { removeFileOnAbort = true }, null);
                }
                catch (Exception error)
                {
                    UnityEngine.Debug.LogWarning("[AndroidExtras] Could not open the delta download: " + error.Message);
                }
                if (request == null)
                {
                    downloaded = false;
                    break;
                }
                using (request)
                {
                    request.timeout = 180;
                    yield return request.SendWebRequest();
                    if (request.result != UnityWebRequest.Result.Success)
                    {
                        downloaded = false;
                        break;
                    }
                }
            }

            if (downloaded)
            {
                var preparation = Task.Run(() => plan.Prepare(root, work));
                while (!preparation.IsCompleted) yield return null;
                if (!preparation.IsFaulted && !preparation.IsCanceled)
                {
                    deltaPreparing = false;
                    deltaConfirm = true;
                    yield break;
                }
                UnityEngine.Debug.LogWarning("[AndroidExtras] Unable to prepare delta: " + preparation.Exception);
            }

            TryDiscardDelta(root);
            deltaPreparing = false;
            deltaFailed = true;
        }

        private static void TryDiscardDelta(string root)
        {
            try { DeltaPackage.Discard(root); }
            catch (Exception error)
            {
                UnityEngine.Debug.LogWarning("[AndroidExtras] Could not clear the staged delta: " + error.Message);
            }
        }

        private static void ShowDeltaConfirmation(ProcessManager pm)
        {
            deltaConfirm = false;
            if (pm == null) return;
            string title = UpdateLoc("Update ready", "更新已就绪");
            string body = UpdateLoc("Install the verified update, then reopen the game.",
                "安装已校验的更新后，请重新打开游戏。");
            string[] labels =
            {
                UpdateLoc("Install and quit", "安装并退出"),
                UpdateLoc("Cancel", "取消"),
            };
            Action[] actions =
            {
                ApplyDelta,
                () =>
                {
                    if (ModRoot() is string root) TryDiscardDelta(root);
                    updatePlan = null;
                    stagedSelectedPackage = null;
                    stagedSelectedRoot = null;
                },
            };
            pm.ShowDialog(new UpdateChoiceDialog(pm, title, body, labels, actions));
        }
        private static void ApplyDelta()
        {
            try
            {
                if (ModRoot() is not string root || (updatePlan == null && stagedSelectedPackage == null))
                    throw new IOException("Could not find the staged update.");
                if (stagedSelectedPackage != null)
                {
                    stagedSelectedPackage.Apply(root);
                    stagedSelectedPackage = null;
                    stagedSelectedRoot = null;
                }
                else
                {
                    updatePlan.Install(root);
                }
                MarkNoticeRead();
                Application.Quit();
            }
            catch (Exception error)
            {
                deltaFailKind = ClassifyFailure(error.GetType().Name + ": " + error.Message);
                deltaFailReason = FailureText(deltaFailKind, PreferEnglish());
                UnityEngine.Debug.LogError("[AndroidExtras] Delta update failed (" + deltaFailKind + "): " + error.Message);
                if (noticeForced)
                {
                    stagedSelectedPackage = null;
                    stagedSelectedRoot = null;
                    ShowForcedUpdateRetry(deltaFailReason);
                }
                else
                {
                    deltaFailed = true;
                }
            }
        }

        private static void ShowDeltaFailure(ProcessManager pm)
        {
            deltaFailed = false;
            if (pm == null) return;
            string title = UpdateLoc("Update failed", "更新失败");
            string body = string.IsNullOrEmpty(deltaFailReason)
                ? FailureText(deltaFailKind, PreferEnglish())
                : deltaFailReason;
            string[] labels =
            {
                UpdateLoc("Retry", "重试"),
                UpdateLoc("Full download", "下载完整包"),
                UpdateLoc("Close", "关闭"),
            };
            string url = ReleaseRoot;
            Action[] actions =
            {
                RetryFailedUpdate,
                () => { try { Application.OpenURL(url); } catch { } },
                () => { },
            };
            pm.ShowDialog(new UpdateChoiceDialog(pm, title, body, labels, actions));
        }
    }
}
