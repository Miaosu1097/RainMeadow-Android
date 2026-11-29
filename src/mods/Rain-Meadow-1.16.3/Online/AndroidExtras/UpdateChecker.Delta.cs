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
        private static bool deltaConfirm;
        private static bool deltaFailed;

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
            if (deltaPreparing || deltaConfirm) return;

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
            host.StartCoroutine(DownloadAnnouncedUpdate(root, noticeUpdateTag!, installedTag!,
                installedBuild, revision!));
        }

        /// <summary>
        /// Downloads the manifest target list and stages each file as *.new so the
        /// existing startup hook installs them on the next launch.
        /// </summary>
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

        private static void BeginManifestDownload()
        {
            if (noticeTargets.Count == 0) return;
            // The player chose to update, so the announcement is handled. Recording it
            // here stops the dialog from reappearing after the staged files are applied.
            MarkNoticeRead();
            if (host == null || ModRoot() is not string root) return;
            host.StartCoroutine(DownloadManifestTargets(root));
        }

        private static DialogNotify? manifestNotice;
        private static string manifestNoticeText = "";

        private static void ShowManifestProgress(string text)
        {
            try
            {
                if (host?.processManager == null) return;
                if (text == manifestNoticeText) return;
                manifestNoticeText = text;
                var pm = host.processManager;
                if (manifestNotice != null)
                {
                    try { pm.StopSideProcess(manifestNotice); } catch { }
                    manifestNotice = null;
                }
                manifestNotice = new DialogNotify(text, new Vector2(700f, 260f), pm, () => { });
                pm.ShowDialog(manifestNotice);
            }
            catch { }
        }

        private static void CloseManifestProgress()
        {
            try
            {
                if (manifestNotice != null && host?.processManager != null)
                    host.processManager.StopSideProcess(manifestNotice);
            }
            catch { }
            manifestNotice = null;
            manifestNoticeText = "";
        }

        private static IEnumerator DownloadManifestTargets(string root)
        {
            bool en = PreferEnglish();
            int ok = 0;
            int fail = 0;
            ShowManifestProgress(en ? "Downloading update 0%" : "正在下载更新 0%");

            for (int i = 0; i < noticeTargets.Count; i++)
            {
                var spec = noticeTargets[i];
                string url = string.IsNullOrWhiteSpace(spec.url) ? noticeDownloadUrl : spec.url;
                if (string.IsNullOrWhiteSpace(url)) { fail++; continue; }

                byte[]? data = null;
                using (var req = UnityWebRequest.Get(Proxyify(url)))
                {
                    req.timeout = 180;
                    var op = req.SendWebRequest();
                    while (!op.isDone)
                    {
                        int pct = Mathf.RoundToInt(Mathf.Clamp01(req.downloadProgress) * 100f);
                        ShowManifestProgress(en
                            ? "Downloading update " + pct + "%"
                            : "正在下载更新 " + pct + "%");
                        yield return null;
                    }
                    if (req.result == UnityWebRequest.Result.Success) data = req.downloadHandler.data;
                    else UnityEngine.Debug.LogError("[AndroidExtras] download failed (" + spec.path + "): " + req.result);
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

            CloseManifestProgress();

            if (ok == 0)
            {
                if (host?.processManager != null)
                    host.processManager.ShowDialog(new DialogNotify(
                        en ? "Update failed. Check your connection and try again."
                           : "更新失败，请检查网络后重试。",
                        new Vector2(700f, 260f), host.processManager, () => { }));
                yield break;
            }

            if (host?.processManager != null)
                host.processManager.ShowDialog(new DialogNotify(
                    en ? ("Downloaded " + ok + " file(s). Restart the game to apply the update.")
                       : ("Downloaded " + ok + " file(s). Restart the game to apply the update."),
                    new Vector2(700f, 260f), host.processManager, () =>
                    {
                        try { Application.Quit(); } catch { }
                    }));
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
            bool en = PreferEnglish();
            var buttons = new List<AnnoncementDialog.ButtonSpec>
            {
                new AnnoncementDialog.ButtonSpec { isUpdate = true, text = en ? "Install and quit" : "安装并退出" },
                new AnnoncementDialog.ButtonSpec { text = en ? "Cancel" : "取消" },
            };
            var dialog = new AnnoncementDialog(pm, en ? "Android update ready" : "安卓更新已就绪",
                noticeUpdateTag ?? "",
                en ? "Install the verified update, then reopen the game."
                   : "安装已校验的更新后，请重新打开游戏。",
                "", buttons, ApplyDelta, _ =>
                {
                    if (ModRoot() is string root) TryDiscardDelta(root);
                    updatePlan = null;
                });
            pm.ShowDialog(dialog);
            dialog.Build();
        }

        private static void ApplyDelta()
        {
            try
            {
                if (ModRoot() is not string root || updatePlan == null)
                    throw new IOException("Could not find the staged update.");
                updatePlan.Install(root);
                MarkNoticeRead();
                Application.Quit();
            }
            catch (Exception error)
            {
                deltaFailed = true;
                UnityEngine.Debug.LogError("[AndroidExtras] Delta update failed: " + error.Message);
            }
        }

        private static void ShowDeltaFailure(ProcessManager pm)
        {
            deltaFailed = false;
            bool en = PreferEnglish();
            var buttons = new List<AnnoncementDialog.ButtonSpec>
            {
                new AnnoncementDialog.ButtonSpec
                {
                    url = ReleaseRoot + "/tag/" + noticeUpdateTag,
                    text = en ? "Full download" : "下载完整包",
                },
                new AnnoncementDialog.ButtonSpec { text = en ? "Close" : "关闭" },
            };
            var dialog = new AnnoncementDialog(pm, en ? "Android update failed" : "安卓更新失败", "",
                en ? "Download the full package to update this installation."
                   : "请下载完整安装包更新当前安装。",
                "", buttons, () => { });
            pm.ShowDialog(dialog);
            dialog.Build();
        }
    }
}
