using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;

namespace RainMeadow
{
    internal static partial class UpdateChecker
    {
        private const string VersionApiUrl =
            "https://api.github.com/repos/Miaosu1097/RainMeadow-Android/contents/version.json";
        private const string VersionRawUrl =
            "https://raw.githubusercontent.com/Miaosu1097/RainMeadow-Android/main/version.json";
        private const string ReleaseApiUrl =
            "https://api.github.com/repos/Miaosu1097/RainMeadow-Android/releases";
        private const string ReleaseRoot = "https://github.com/Miaosu1097/RainMeadow-Android/releases";

        private sealed class PublishedRelease
        {
            internal string Tag { get; }
            internal int Build { get; }
            internal string Title { get; }
            internal string Notes { get; }
            internal string Page => ReleaseRoot + "/tag/" + Tag;

            internal PublishedRelease(JObject entry, string tag, int build)
            {
                Tag = tag;
                Build = build;
                Title = entry.Value<string>("name") ?? "";
                Notes = entry.Value<string>("body") ?? "";
            }
        }

        private static PublishedRelease? availableRelease;
        private static AndroidUpdatePlan? updatePlan;
        private static bool releaseCheckSucceeded;
        private static bool deltaPreparing;
        private static bool deltaConfirm;
        private static bool deltaFailed;

        private static string ReleaseAsset(string tag, string asset) =>
            ReleaseRoot + "/download/" + tag + "/" + Uri.EscapeDataString(asset);

        private static IEnumerator CheckRelease(string installedTag, int installedBuild, string revision)
        {
            releaseCheckSucceeded = false;
            availableRelease = null;
            updatePlan = null;
            string manifest = AndroidReleaseUpdate.ManifestName(revision);
            PublishedRelease? latest = null;

            for (int page = 1; ; page++)
            {
                using var request = UnityWebRequest.Get(ReleaseApiUrl + "?per_page=100&page=" + page.ToString(CultureInfo.InvariantCulture));
                request.timeout = 12;
                yield return request.SendWebRequest();
                if (request.result != UnityWebRequest.Result.Success)
                {
                    UnityEngine.Debug.LogWarning("[AndroidExtras] Release lookup failed: " + request.result);
                    yield break;
                }

                int count;
                try
                {
                    var entries = JArray.Parse(request.downloadHandler.text);
                    foreach (var entry in entries.OfType<JObject>())
                    {
                        if (entry.Value<bool?>("draft") != false || entry.Value<bool?>("prerelease") != false
                            || entry.Value<string>("published_at") == null
                            || entry.Value<string>("tag_name") is not string tag
                            || !AndroidReleaseUpdate.TryBuild(tag, out int build) || build <= installedBuild
                            || entry.Value<JArray>("assets") is not JArray assets)
                            continue;

                        bool hasManifest = false;
                        bool hasFullZip = false;
                        foreach (var asset in assets.OfType<JObject>())
                        {
                            string? name = asset.Value<string>("name");
                            hasManifest |= name == manifest;
                            hasFullZip |= name == AndroidReleaseUpdate.FullZip;
                        }
                        if (hasManifest && hasFullZip && (latest == null || build > latest.Build))
                            latest = new PublishedRelease(entry, tag, build);
                    }
                    count = entries.Count;
                }
                catch (Exception error)
                {
                    UnityEngine.Debug.LogWarning("[AndroidExtras] Invalid release list: " + error.Message);
                    yield break;
                }
                if (count < 100) break;
            }

            releaseCheckSucceeded = true;
            if (latest == null) yield break;
            availableRelease = latest;

            var steps = new List<AndroidReleaseUpdate>();
            string next = latest.Tag;
            while (next != installedTag)
            {
                AndroidReleaseUpdate? step = null;
                yield return ReadReleaseIndex(next, revision, value => step = value);
                if (step?.PreviousTag is not string previous || !AndroidReleaseUpdate.TryBuild(previous, out int previousBuild)
                    || previousBuild < installedBuild)
                    yield break;

                steps.Add(step);
                next = previous;
            }

            string root = ModRoot();
            if (string.IsNullOrEmpty(root)) yield break;
            var plan = Task.Run(() =>
            {
                steps.Reverse();
                var candidate = new AndroidUpdatePlan(installedTag, revision, steps);
                return candidate.DownloadSize < steps[steps.Count - 1].FullSize && candidate.CanInstall(root)
                    ? candidate : null;
            });
            while (!plan.IsCompleted) yield return null;
            if (plan.IsFaulted)
            {
                UnityEngine.Debug.LogWarning("[AndroidExtras] Could not build the update plan: " + plan.Exception?.GetBaseException().Message);
                yield break;
            }
            updatePlan = plan.Result;
        }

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
            if (updatePlan == null || host == null || ModRoot() is not string root)
            {
                OpenUrl(availableRelease?.Page ?? RepoUrl);
                return;
            }

            if (deltaPreparing || deltaConfirm) return;
            string work;
            try { work = DeltaPackage.BeginDownload(root); }
            catch (Exception error)
            {
                UnityEngine.Debug.LogWarning("[AndroidExtras] Could not start the delta download: " + error.Message);
                deltaFailed = true;
                return;
            }
            deltaPreparing = true;
            host.StartCoroutine(PrepareDelta(root, work, updatePlan));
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
                availableRelease?.Tag ?? "",
                en ? "Install the verified update, then reopen the game."
                   : "安装已校验的更新后，请重新打开游戏。",
                "", buttons, ApplyDelta);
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
                    url = availableRelease?.Page ?? RepoUrl,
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
