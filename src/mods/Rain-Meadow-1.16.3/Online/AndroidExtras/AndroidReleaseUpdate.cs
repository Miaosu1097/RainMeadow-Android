using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace RainMeadow
{
    internal sealed class AndroidReleaseUpdate
    {
        internal const string TagMetadata = "RainMeadowAndroidRelease";
        internal const string GameMetadata = "RainMeadowAndroidGame";
        internal const string FullZip = "RainMeadow-android.zip";

        private static readonly Regex TagPattern =
            new(@"\Av[0-9]+(?:\.[0-9]+){2,3}-android\.([1-9][0-9]{0,9})\z", RegexOptions.CultureInvariant);

        private static string? Metadata(string key) =>
            typeof(AndroidReleaseUpdate).Assembly.GetCustomAttributes(typeof(AssemblyMetadataAttribute), false)
                .OfType<AssemblyMetadataAttribute>().FirstOrDefault(attribute => attribute.Key == key)?.Value;

        internal static readonly string? InstalledTag = Metadata(TagMetadata);
        internal static readonly string? GameRevision = Metadata(GameMetadata);

        internal string Tag { get; }
        internal int Build { get; }
        internal string? PreviousTag { get; }
        internal Dictionary<string, string> Files { get; }
        internal Dictionary<string, string>? PreviousFiles { get; }
        internal Dictionary<string, long> Sizes { get; }
        internal long FullSize { get; }
        internal long DeltaSize { get; }
        internal string? DeltaHash { get; }

        internal static string ManifestName(string revision) => $"RainMeadow-android-update-{revision}.json";

        internal static bool TryBuild(string? tag, out int build)
        {
            var match = TagPattern.Match(tag ?? "");
            build = 0;
            return match.Success && int.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out build);
        }

        internal static bool IsNewerTarget(JObject? notice)
        {
            return notice != null && GameRevision != null && notice.Value<string>("game_revision") == GameRevision
                && TryBuild(InstalledTag, out int current)
                && TryBuild(notice.Value<string>("tag"), out int target) && target > current;
        }

        internal AndroidReleaseUpdate(JObject manifest, string tag, string revision)
        {
            if (manifest.Value<int>("schema") != 2 || manifest.Value<string>("tag") != tag
                || manifest.Value<string>("game_revision") != revision || !TryBuild(tag, out int build))
                throw new InvalidDataException("Update manifest does not match the Android release.");
            Tag = tag;
            Build = build;
            Files = DeltaPackage.ReadFiles(manifest.Value<JObject>("files"));
            Sizes = ReadSizes(manifest.Value<JObject>("sizes"), Files);
            (FullSize, _) = ReadAsset(manifest.Value<JObject>("full"));

            if (manifest.Value<JObject>("previous") is not JObject previous) return;
            PreviousTag = previous.Value<string>("tag");
            if (!TryBuild(PreviousTag, out int previousBuild) || previousBuild >= Build)
                throw new InvalidDataException("The previous Android release must have a lower build number.");
            PreviousFiles = DeltaPackage.ReadFiles(previous.Value<JObject>("files"));
            if (previous.Value<JObject>("delta") is JObject asset)
                (DeltaSize, DeltaHash) = ReadAsset(asset);
            if ((DeltaHash != null) != Files.Any(file => !Matches(PreviousFiles, file.Key, file.Value)))
                throw new InvalidDataException("The delta asset does not match the changed files.");
        }

        private static Dictionary<string, long> ReadSizes(JObject? sizes, Dictionary<string, string> files)
        {
            var result = new Dictionary<string, long>(StringComparer.Ordinal);
            if (sizes == null) return result;
            foreach (var property in sizes.Properties())
            {
                if (!files.ContainsKey(property.Name)) continue;
                if (property.Value.Type != JTokenType.Integer) throw new InvalidDataException("Invalid file size in update manifest.");
                long size = property.Value.Value<long>();
                if (size < 0) throw new InvalidDataException("Invalid file size in update manifest.");
                result[property.Name] = size;
            }
            return result;
        }

        private static (long size, string sha256) ReadAsset(JObject? asset)
        {
            long size = asset?.Value<long?>("size") ?? 0;
            if (size <= 0 || asset?.Value<string>("sha256") is not string hash || !DeltaPackage.ValidHash(hash))
                throw new InvalidDataException("Invalid Android release asset.");
            return (size, hash);
        }

        internal static bool Matches(Dictionary<string, string> files, string path, string hash) =>
            files.TryGetValue(path, out var current) && current == hash;

        internal static bool SameFiles(Dictionary<string, string> left, Dictionary<string, string> right) =>
            left.Count == right.Count && left.All(file => Matches(right, file.Key, file.Value));
    }

    internal sealed class AndroidUpdatePlan
    {
        private readonly Dictionary<string, AndroidReleaseUpdate> changes = new(StringComparer.Ordinal);
        private readonly JObject transaction;
        private readonly DeltaPackage installer;
        internal IReadOnlyList<AndroidReleaseUpdate> Downloads { get; }
        internal long DownloadSize { get; }

        internal AndroidUpdatePlan(string installationTag, string revision, IReadOnlyList<AndroidReleaseUpdate> steps)
        {
            if (steps.Count == 0 || steps[0].PreviousFiles is not Dictionary<string, string> installed)
                throw new InvalidDataException("The Android release history has no starting file list.");

            string previousTag = installationTag;
            var previousFiles = installed;
            foreach (var step in steps)
            {
                if (step.PreviousTag != previousTag || step.PreviousFiles == null
                    || !AndroidReleaseUpdate.SameFiles(step.PreviousFiles, previousFiles))
                    throw new InvalidDataException("The Android release history has a missing or inconsistent step.");

                foreach (string deleted in previousFiles.Keys.Except(step.Files.Keys))
                    changes.Remove(deleted);
                foreach (var file in step.Files)
                    if (!AndroidReleaseUpdate.Matches(previousFiles, file.Key, file.Value))
                        changes[file.Key] = step;

                previousTag = step.Tag;
                previousFiles = step.Files;
            }

            foreach (var file in installed)
                if (AndroidReleaseUpdate.Matches(previousFiles, file.Key, file.Value))
                    changes.Remove(file.Key);

            Downloads = changes.Values.Distinct().OrderBy(step => step.Build).ToArray();
            DownloadSize = Downloads.Sum(step => step.DeltaSize);
            transaction = new JObject
            {
                ["schema"] = 1,
                ["game_revision"] = revision,
                ["base_tag"] = installationTag,
                ["target_tag"] = previousTag,
                ["base_files"] = JObject.FromObject(installed),
                ["target_files"] = JObject.FromObject(previousFiles),
            };
            installer = new DeltaPackage(transaction);
        }

        internal bool CanInstall(string root) => installer.IsBase(root);

        internal static string DownloadPath(string work, AndroidReleaseUpdate release) =>
            Path.Combine(work, release.Tag + ".zip");

        internal void Prepare(string root, string work)
        {
            var archives = new Dictionary<AndroidReleaseUpdate, ZipArchive>();
            try
            {
                foreach (var release in Downloads)
                {
                    string path = DownloadPath(work, release);
                    if (new FileInfo(path).Length != release.DeltaSize || DeltaPackage.FileHash(path) != release.DeltaHash)
                        throw new InvalidDataException("A downloaded difference ZIP failed verification.");
                    archives.Add(release, ZipFile.OpenRead(path));
                }

                installer.Prepare(root, transaction, path =>
                    archives[changes[path]].GetEntry(path)?.Open()
                    ?? throw new InvalidDataException("A difference ZIP is missing a planned file."));
            }
            finally
            {
                foreach (var archive in archives.Values)
                    archive.Dispose();
            }

            foreach (var release in Downloads)
                File.Delete(DownloadPath(work, release));
        }

        internal void Install(string root) => installer.Apply(root);
    }
}
