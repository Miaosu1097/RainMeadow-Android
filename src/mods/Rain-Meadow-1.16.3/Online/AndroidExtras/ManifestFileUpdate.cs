using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;

namespace RainMeadow
{
    // Reuse the delta installer's journal and rollback for untagged notice downloads.
    internal sealed class ManifestFileUpdate : IDisposable
    {
        private readonly string root;
        private readonly string work;
        private readonly Dictionary<string, (string path, string? hash)> files = new(StringComparer.OrdinalIgnoreCase);

        internal ManifestFileUpdate(string root)
        {
            this.root = root;
            work = DeltaPackage.BeginDownload(root);
        }

        internal string DownloadPath(string name, string? expectedHash)
        {
            DeltaPackage.Resolve(root, name);
            if (name.EndsWith(".new", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Reserved manifest target: " + name);
            string path = Path.Combine(work, "download-" + files.Count);
            files.Add(name, (path, expectedHash?.Trim()));
            return path;
        }

        internal void Install()
        {
            var before = new JObject();
            foreach (string name in new[] { DeltaPackage.Plugin, "modinfo.json" })
                before[name] = DeltaPackage.FileHash(DeltaPackage.Resolve(root, name));
            var after = (JObject)before.DeepClone();
            foreach (var file in files)
            {
                string installed = DeltaPackage.Resolve(root, file.Key);
                if (File.Exists(installed))
                    before[file.Key] = DeltaPackage.FileHash(installed);
                if (new FileInfo(file.Value.path).Length == 0)
                    throw new InvalidDataException("Empty update file: " + file.Key);
                string hash = DeltaPackage.FileHash(file.Value.path);
                if (!string.IsNullOrWhiteSpace(file.Value.hash)
                    && !string.Equals(hash, file.Value.hash, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Checksum mismatch: " + file.Key);
                after[file.Key] = hash;
            }
            if (JToken.DeepEquals(before, after)) return;
            var manifest = new JObject
            {
                ["schema"] = 1, ["base_tag"] = "installed", ["target_tag"] = "notice",
                ["game_revision"] = "android", ["base_files"] = before, ["target_files"] = after
            };
            var package = new DeltaPackage(manifest);
            package.Prepare(root, manifest, name => File.OpenRead(files[name].path));
            package.Apply(root);
        }

        public void Dispose() => DeltaPackage.Discard(root);
    }
}
