using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Menu;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;

namespace RainMeadow
{
    internal static partial class UpdateChecker
    {
        private const string FileAssetPrefix = "RainMeadow-file-";

        internal static string FileAssetName(string sha256) => FileAssetPrefix + sha256 + ".bin";

        private sealed class UpdateFileEntry
        {
            internal string path;
            internal string sha256;
            internal long size;
            internal string assetTag;
            internal string url;
        }

        private sealed class UpdateOffer
        {
            internal readonly List<UpdateFileEntry> all = new();
            internal readonly List<UpdateFileEntry> changed = new();
            internal long allSize;
            internal long changedSize;
            internal string targetTag;
            internal string revision;
        }

        private static UpdateOffer pendingUpdateOffer;
        private static DeltaPackage stagedSelectedPackage;
        private static string stagedSelectedRoot;
        private static UpdateOffer retryOffer;
        private static bool retryUseAll;
        private static bool retryForced;

        private static string UpdateLoc(string key, string chinese)
        {
            try
            {
                string translated = RWCustom.Custom.rainWorld?.inGameTranslator?.Translate(key);
                if (!string.IsNullOrEmpty(translated) && translated != key)
                    return translated;
            }
            catch { }
            return PreferEnglish() ? key : chinese;
        }

        private static string FormatUpdateSize(long bytes)
        {
            if (bytes <= 0) return "0.00 MB";
            if (bytes >= 1024L * 1024L)
                return (bytes / (1024.0 * 1024.0)).ToString("0.00", CultureInfo.InvariantCulture) + " MB";
            if (bytes >= 1024L)
                return (bytes / 1024.0).ToString("0.00", CultureInfo.InvariantCulture) + " KB";
            return bytes + " B";
        }

        /// <summary>Show mandatory-update failure: only a retry prompt, returning to the mandatory announcement.</summary>
        private static void ShowForcedUpdateRetry(string reason)
        {
            try
            {
                var pm = host?.processManager;
                if (pm == null) return;
                bool en = PreferEnglish();
                string again = en
                    ? "This update is mandatory. Please check your network and tap the update button again."
                    : "这是强制更新，请检查网络后重新点击“强制更新”重试。";
                pm.ShowDialog(new DialogNotify(
                    (reason ?? "") + "\n" + again,
                    new Vector2(720f, 320f), pm,
                    () =>
                    {
                        contentDialogShown = false;
                        if (host != null) ShowContent(host);
                    }));
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[AndroidExtras] forced retry dialog: " + e.Message);
            }
        }

        private static void FailSelectedUpdate(string message, bool forced)
        {
            string kind = ClassifyFailure(message);
            deltaFailKind = kind;
            deltaFailReason = FailureText(kind, PreferEnglish());
            UnityEngine.Debug.LogWarning("[AndroidExtras] update failed (" + kind + "): " + message);
            if (forced) ShowForcedUpdateRetry(deltaFailReason);
            else deltaFailed = true;
        }

        private static UpdateOffer BuildUpdateOffer(string root, List<AndroidReleaseUpdate> steps, string revision)
        {
            var target = steps[steps.Count - 1];
            var provider = new Dictionary<string, AndroidReleaseUpdate>(StringComparer.Ordinal);
            foreach (var step in steps)
            {
                if (step.PreviousFiles == null) continue;
                foreach (var file in step.Files)
                {
                    if (!step.PreviousFiles.TryGetValue(file.Key, out var oldSha) || oldSha != file.Value)
                        provider[file.Key] = step;
                }
            }

            var offer = new UpdateOffer { targetTag = target.Tag, revision = revision };
            foreach (var file in target.Files)
            {
                if (!provider.TryGetValue(file.Key, out var step)) continue;

                long size = 0;
                if (!target.Sizes.TryGetValue(file.Key, out size) && !step.Sizes.TryGetValue(file.Key, out size))
                    size = 0;

                var entry = new UpdateFileEntry
                {
                    path = file.Key,
                    sha256 = file.Value,
                    size = size,
                    assetTag = step.Tag,
                };
                offer.all.Add(entry);
                offer.allSize += size;

                string localPath = DeltaPackage.Resolve(root, file.Key);
                string localHash = File.Exists(localPath) ? DeltaPackage.FileHash(localPath) : null;
                if (!string.Equals(localHash, file.Value, StringComparison.OrdinalIgnoreCase))
                {
                    offer.changed.Add(entry);
                    offer.changedSize += size;
                }
            }

            offer.all.Sort((a, b) => string.CompareOrdinal(a.path, b.path));
            offer.changed.Sort((a, b) => string.CompareOrdinal(a.path, b.path));
            return offer;
        }

        private static UpdateOffer BuildManifestOffer(string root, List<ManifestTarget> targets)
        {
            var offer = new UpdateOffer();
            foreach (var target in targets)
            {
                if (string.IsNullOrWhiteSpace(target.path) || string.IsNullOrWhiteSpace(target.url)
                    || !DeltaPackage.ValidHash(target.sha256 ?? ""))
                    throw new InvalidDataException("Invalid update target in announcement.");
                long size = target.size > 0 ? target.size : 0;
                var entry = new UpdateFileEntry
                {
                    path = target.path,
                    sha256 = target.sha256,
                    size = size,
                    url = target.url,
                };
                offer.all.Add(entry);
                offer.allSize += size;
                string localPath = DeltaPackage.Resolve(root, target.path);
                string localHash = File.Exists(localPath) ? DeltaPackage.FileHash(localPath) : null;
                if (!string.Equals(localHash, target.sha256, StringComparison.OrdinalIgnoreCase))
                {
                    offer.changed.Add(entry);
                    offer.changedSize += size;
                }
            }
            offer.all.Sort((a, b) => string.CompareOrdinal(a.path, b.path));
            offer.changed.Sort((a, b) => string.CompareOrdinal(a.path, b.path));
            return offer;
        }

        private static IEnumerator PrepareManifestUpdateComparison(string root)
        {
            bool forced = noticeForced;
            var targets = new List<ManifestTarget>(noticeTargets);
            Task<UpdateOffer> task;
            try { task = Task.Run(() => BuildManifestOffer(root, targets)); }
            catch (Exception error)
            {
                deltaPreparing = false;
                FailSelectedUpdate(error.Message, forced);
                yield break;
            }
            while (!task.IsCompleted) yield return null;
            if (task.IsFaulted || task.IsCanceled || task.Result == null)
            {
                deltaPreparing = false;
                FailSelectedUpdate(task.Exception?.GetBaseException().Message ?? "Could not compare update files.", forced);
                yield break;
            }
            var offer = task.Result;
            UnityEngine.Debug.Log("[AndroidExtras] target update compare: all=" + offer.all.Count
                + " allSize=" + offer.allSize + " changed=" + offer.changed.Count
                + " changedSize=" + offer.changedSize + " forced=" + forced);
            if (offer.all.Count == 0)
            {
                deltaPreparing = false;
                FailSelectedUpdate("No files in this update.", forced);
                yield break;
            }
            deltaPreparing = false;
            pendingUpdateOffer = offer;
            if (forced)
            {
                pendingUpdateOffer = null;
                StartSelectedFileUpdate(offer, true, true);
                yield break;
            }
            ShowUpdateChoiceDialog(host?.processManager, offer);
        }

        private static IEnumerator PrepareAnnouncedUpdateComparison(string root, string target,
            string installedTag, string revision)
        {
            bool forced = noticeForced;
            var steps = new List<AndroidReleaseUpdate>();
            string next = target;
            int guard = 0;
            while (next != installedTag && guard++ < 64)
            {
                AndroidReleaseUpdate step = null;
                yield return ReadReleaseIndex(next, revision, value => step = value);
                if (step?.PreviousTag is not string previous || !AndroidReleaseUpdate.TryBuild(previous, out int previousBuild))
                {
                    deltaPreparing = false;
                    FailSelectedUpdate("Could not read the update manifest chain.", forced);
                    yield break;
                }
                steps.Add(step);
                next = previous;
            }
            if (next != installedTag)
            {
                deltaPreparing = false;
                FailSelectedUpdate("The update manifest chain does not reach the installed version.", forced);
                yield break;
            }
            steps.Reverse();

            Task<UpdateOffer> task;
            try { task = Task.Run(() => BuildUpdateOffer(root, steps, revision)); }
            catch (Exception error)
            {
                deltaPreparing = false;
                FailSelectedUpdate(error.Message, forced);
                yield break;
            }
            while (!task.IsCompleted) yield return null;
            if (task.IsFaulted || task.IsCanceled || task.Result == null)
            {
                deltaPreparing = false;
                FailSelectedUpdate(task.Exception?.GetBaseException().Message ?? "Could not compare update files.", forced);
                yield break;
            }

            var offer = task.Result;
            UnityEngine.Debug.Log("[AndroidExtras] update compare: all=" + offer.all.Count
                + " allSize=" + offer.allSize + " changed=" + offer.changed.Count
                + " changedSize=" + offer.changedSize + " forced=" + forced);
            if (offer.all.Count == 0)
            {
                deltaPreparing = false;
                FailSelectedUpdate("No files in this update.", forced);
                yield break;
            }

            deltaPreparing = false;
            pendingUpdateOffer = offer;
            if (forced)
            {
                pendingUpdateOffer = null;
                StartSelectedFileUpdate(offer, true, true);
                yield break;
            }
            ShowUpdateChoiceDialog(host?.processManager, offer);
        }

        private static void ShowUpdateChoiceDialog(ProcessManager pm, UpdateOffer offer)
        {
            if (pm == null)
            {
                pendingUpdateOffer = null;
                return;
            }
            bool same = offer.changed.Count == 0;
            string body;
            string[] labels;
            Action[] actions;
            if (same)
            {
                string size = "[yellow]" + FormatUpdateSize(offer.allSize) + "[/yellow]";
                body = UpdateLoc("Local files match the update files!", "本地和更新的文件没有任何差异！")
                    + "<LINE>" + UpdateLoc("Update anyway?", "是否还要覆盖更新？")
                    + "<LINE>" + string.Format(UpdateLoc("Estimated total size: {0}", "总大小预计为 {0}"), size);
                labels = new[] { UpdateLoc("Overwrite all", "全部覆盖更新"), UpdateLoc("Cancel", "取消") };
                actions = new Action[]
                {
                    () => StartSelectedFileUpdate(offer, true, false),
                    () => { pendingUpdateOffer = null; },
                };
            }
            else
            {
                string allFiles = "[yellow]" + string.Format(
                    UpdateLoc("{0} files", "{0}个文件"), offer.all.Count) + "[/yellow]";
                string allSize = "[yellow]" + FormatUpdateSize(offer.allSize) + "[/yellow]";
                string diffItems = "[cyan]" + string.Format(
                    UpdateLoc("{0} items", "{0}项"), offer.changed.Count) + "[/cyan]";
                string diffSize = "[cyan]" + FormatUpdateSize(offer.changedSize) + "[/cyan]";
                body = string.Format(UpdateLoc("Total download: {0}", "全部更新共计下载：{0}"), allFiles)
                    + "<LINE>" + string.Format(UpdateLoc("Total size: {0}", "累计大小：{0}"), allSize)
                    + "<LINE><LINE>" + string.Format(UpdateLoc("Files different from local: {0}", "其中与本地有区别的共计 {0}"), diffItems)
                    + "<LINE>" + string.Format(UpdateLoc("Estimated download: {0}", "预计大小：{0}"), diffSize);
                labels = new[]
                {
                    UpdateLoc("Update all", "全部更新"),
                    UpdateLoc("Update changed files only", "只更新改动文件"),
                    UpdateLoc("Cancel", "取消"),
                };
                actions = new Action[]
                {
                    () => StartSelectedFileUpdate(offer, true, false),
                    () => StartSelectedFileUpdate(offer, false, false),
                    () => { pendingUpdateOffer = null; },
                };
            }
            var dialog = new UpdateChoiceDialog(pm, UpdateLoc("Update", "更新"), body, labels, actions);
            pm.ShowDialog(dialog);
        }

        private static void RetryFailedUpdate()
        {
            if (deltaPreparing || deltaConfirm) return;
            if (host == null || ModRoot() is not string root) return;
            if (retryOffer != null)
            {
                var selected = retryUseAll ? retryOffer.all : retryOffer.changed;
                if (selected != null && selected.Count > 0)
                {
                    UnityEngine.Debug.Log("[AndroidExtras] file update retry: files=" + selected.Count
                        + " all=" + retryUseAll + " forced=" + retryForced);
                    deltaPreparing = true;
                    manifestCancel = false;
                    manifestRequest = null;
                    host.StartCoroutine(DownloadSelectedUpdateFiles(root, selected, retryForced));
                    return;
                }
            }
            if (noticeUpdateTag != null || noticeTargets.Count > 0) BeginDownload();
        }

        private static void StartSelectedFileUpdate(UpdateOffer offer, bool all, bool forced)
        {
            if (deltaPreparing || offer == null) return;
            if (host == null || ModRoot() is not string root) return;
            var selected = all ? offer.all : offer.changed;
            if (selected.Count == 0) return;
            pendingUpdateOffer = null;
            retryOffer = offer;
            retryUseAll = all;
            retryForced = forced;

            deltaPreparing = true;
            manifestCancel = false;
            manifestRequest = null;
            UnityEngine.Debug.Log("[AndroidExtras] file update start: files=" + selected.Count
                + " all=" + all + " forced=" + forced);
            host.StartCoroutine(DownloadSelectedUpdateFiles(root, selected, forced));
        }

        private static IEnumerator DownloadSelectedUpdateFiles(string root,
            List<UpdateFileEntry> selected, bool forced)
        {
            bool en = PreferEnglish();
            string work = null;
            string error = null;
            DeltaPackage package = null;
            var tempPaths = new Dictionary<string, string>(StringComparer.Ordinal);
            manifestCancel = false;
            manifestRequest = null;

            try
            {
                try { work = DeltaPackage.BeginDownload(root); }
                catch (Exception e) { error = e.Message; }

                for (int i = 0; error == null && !manifestCancel && i < selected.Count; i++)
                {
                    var entry = selected[i];
                    string tempPath = Path.Combine(work, "dl-" + i);
                    tempPaths[entry.path] = tempPath;

                    UnityWebRequest request = null;
                    UnityWebRequestAsyncOperation operation = null;
                    try
                    {
                        string targetUrl = !string.IsNullOrWhiteSpace(entry.url)
                            ? entry.url
                            : ReleaseAsset(entry.assetTag, FileAssetName(entry.sha256));
                        request = new UnityWebRequest(
                            Proxyify(targetUrl),
                            "GET",
                            new DownloadHandlerFile(tempPath) { removeFileOnAbort = true },
                            null);
                        request.timeout = 180;
                        operation = request.SendWebRequest();
                        manifestRequest = request;
                    }
                    catch (Exception e)
                    {
                        error = e.Message;
                    }

                    using (request)
                    {
                        if (error != null) break;
                        while (!operation.isDone)
                        {
                            if (manifestCancel)
                            {
                                try { request.Abort(); } catch { }
                                break;
                            }
                            float progress = ((float)i + Mathf.Clamp01(request.downloadProgress)) / selected.Count;
                            int pct = Mathf.RoundToInt(100f * progress);
                            ShowManifestProgress(en ? "Downloading update " + pct + "%" : "正在下载更新 " + pct + "%");
                            yield return null;
                        }
                        manifestRequest = null;
                        if (manifestCancel) break;
                        if (request.result != UnityWebRequest.Result.Success)
                        {
                            error = "HTTP " + request.responseCode + ": " + request.error;
                            break;
                        }
                    }
                    if (error != null) break;
                    if (!File.Exists(tempPath))
                    {
                        error = "Empty update file: " + entry.path;
                        break;
                    }
                    try
                    {
                        long length = new FileInfo(tempPath).Length;
                        if (entry.size > 0 && length != entry.size)
                            throw new IOException("Checksum size mismatch: " + entry.path);
                        string hash = DeltaPackage.FileHash(tempPath);
                        if (!string.Equals(hash, entry.sha256, StringComparison.OrdinalIgnoreCase))
                            throw new IOException("Checksum mismatch: " + entry.path);
                    }
                    catch (Exception e)
                    {
                        error = e.Message;
                        break;
                    }
                }

                if (error == null && !manifestCancel)
                {
                    var manifest = new JObject();
                    var before = new JObject();
                    var after = new JObject();
                    try
                    {
                        foreach (var entry in selected)
                        {
                            after[entry.path] = entry.sha256;
                            string targetPath = DeltaPackage.Resolve(root, entry.path);
                            if (File.Exists(targetPath))
                                before[entry.path] = DeltaPackage.FileHash(targetPath);
                        }
                        manifest["schema"] = 1;
                        manifest["optional_core"] = true;
                        manifest["base_tag"] = "installed";
                        manifest["target_tag"] = "notice";
                        manifest["game_revision"] = "android";
                        var forcedFiles = new JArray();
                        foreach (var entry in selected) forcedFiles.Add(entry.path);
                        manifest["force_files"] = forcedFiles;
                        manifest["base_files"] = before;
                        manifest["target_files"] = after;
                        package = new DeltaPackage(manifest);
                    }
                    catch (Exception e) { error = e.Message; }

                    if (error == null)
                    {
                        Task preparation = null;
                        try
                        {
                            preparation = Task.Run(() =>
                                package.Prepare(root, manifest, name => File.OpenRead(tempPaths[name])));
                        }
                        catch (Exception e) { error = e.Message; }
                        while (preparation != null && !preparation.IsCompleted) yield return null;
                        if (preparation != null && (preparation.IsFaulted || preparation.IsCanceled))
                            error = preparation.Exception?.GetBaseException().Message ?? "Preparation failed";
                    }
                }
            }
            finally
            {
                CloseManifestProgress();
                manifestRequest = null;
                if (error == null && !manifestCancel && package != null)
                {
                    foreach (string temp in tempPaths.Values)
                    {
                        try { if (File.Exists(temp)) File.Delete(temp); }
                        catch { }
                    }
                }
            }

            if (manifestCancel)
            {
                manifestCancel = false;
                if (work != null) TryDiscardDelta(root);
                deltaPreparing = false;
                UnityEngine.Debug.Log("[AndroidExtras] file update cancelled; staged files removed");
                yield break;
            }
            if (error != null || package == null)
            {
                if (work != null) TryDiscardDelta(root);
                deltaPreparing = false;
                FailSelectedUpdate(error ?? "Update preparation failed", forced);
                yield break;
            }

            stagedSelectedPackage = package;
            stagedSelectedRoot = root;
            UnityEngine.Debug.Log("[AndroidExtras] file update staged: files=" + selected.Count
                + " forced=" + forced);
            deltaPreparing = false;
            if (forced)
            {
                ApplyDelta();
            }
            else
            {
                deltaConfirm = true;
            }
        }
    }
}