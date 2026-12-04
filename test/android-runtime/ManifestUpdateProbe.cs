using System;
using System.IO;
using System.Text;
using Newtonsoft.Json.Linq;
using RainMeadow;

internal static class ManifestUpdateProbe
{
    private const string Extra = "data/extra.txt";
    private const string Metadata = "modinfo.json";
    private const string Work = ".rainmeadow-delta";

    private static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);
    private static string Hash(string text) => DeltaPackage.Digest(new MemoryStream(Bytes(text)));
    private static string PathAt(string root, string name) => Path.Combine(root, name);
    private static void Write(string root, string name, string value)
    {
        string path = PathAt(root, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllBytes(path, Bytes(value));
    }
    private static void Check(bool success, string description)
    {
        if (!success) throw new Exception(description);
    }
    private static void Equal(string root, string name, string expected)
    {
        Check(File.ReadAllText(PathAt(root, name)) == expected, name + " does not match " + expected);
    }
    private static void RemovedWork(string root)
    {
        Check(!Directory.Exists(PathAt(root, Work)), "update work was not discarded");
    }
    private static string Fixture(string parent, string scenario)
    {
        string root = Path.Combine(parent, scenario);
        Write(root, DeltaPackage.Plugin, "original-plugin");
        Write(root, Metadata, "original-metadata");
        return root;
    }
    private static void Record<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new Exception("expected " + typeof(T).Name);
    }
    private static void Download(ManifestFileUpdate update, string name, string content, string expected)
    {
        File.WriteAllBytes(update.DownloadPath(name, Hash(expected)), Bytes(content));
    }
    private static void Success(string parent)
    {
        string root = Fixture(parent, "successful");
        using (var update = new ManifestFileUpdate(root))
        {
            Download(update, Metadata, "new-metadata", "new-metadata");
            Download(update, DeltaPackage.Plugin, "new-plugin", "new-plugin");
            Download(update, Extra, "new-file", "new-file");
            Equal(root, Metadata, "original-metadata");
            Equal(root, DeltaPackage.Plugin, "original-plugin");
            Check(!File.Exists(PathAt(root, Extra)), "staging wrote an installed file");
            update.Install();
        }
        Equal(root, Metadata, "new-metadata");
        Equal(root, DeltaPackage.Plugin, "new-plugin");
        Equal(root, Extra, "new-file");
        RemovedWork(root);
    }
    private static void FailedSecondDownload(string parent, string scenario, string body)
    {
        string root = Fixture(parent, scenario);
        using (var update = new ManifestFileUpdate(root))
        {
            Download(update, Metadata, "new-metadata", "new-metadata");
            Download(update, DeltaPackage.Plugin, body, "new-plugin");
            Record<InvalidDataException>(() => update.Install());
        }
        Equal(root, Metadata, "original-metadata");
        Equal(root, DeltaPackage.Plugin, "original-plugin");
        RemovedWork(root);
    }
    private static void SameVersion(string parent)
    {
        string root = Fixture(parent, "same-version");
        string plugin = PathAt(root, DeltaPackage.Plugin);
        File.SetLastWriteTimeUtc(plugin, new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        var originalTimestamp = File.GetLastWriteTimeUtc(plugin);
        using (var update = new ManifestFileUpdate(root))
        {
            Download(update, DeltaPackage.Plugin, "original-plugin", "original-plugin");
            update.Install();
        }
        Check(File.GetLastWriteTimeUtc(plugin) == originalTimestamp, "same bytes caused plugin replacement");
        RemovedWork(root);
    }
    private static (DeltaPackage, string) Prepare(string root)
    {
        string work = DeltaPackage.BeginDownload(root);
        var before = new JObject { [Metadata] = Hash("original-metadata"), [DeltaPackage.Plugin] = Hash("original-plugin") };
        var after = new JObject { [Metadata] = Hash("new-metadata"), [DeltaPackage.Plugin] = Hash("new-plugin") };
        var manifest = new JObject
        {
            ["schema"] = 1, ["base_tag"] = "base", ["target_tag"] = "target", ["game_revision"] = "android",
            ["base_files"] = before, ["target_files"] = after
        };
        var package = new DeltaPackage(manifest);
        package.Prepare(root, manifest, name => new MemoryStream(Bytes(name == Metadata ? "new-metadata" : "new-plugin")));
        return (package, work);
    }
    private static void FailedSecondWrite(string parent, bool missing)
    {
        string root = Fixture(parent, missing ? "missing-second-write" : "failed-second-write");
        var (package, work) = Prepare(root);
        // modinfo is applied first; corruption of new-1 exercises rollback after replacing it.
        if (missing)
        {
            File.Delete(PathAt(work, "new-1"));
            Record<FileNotFoundException>(() => package.Apply(root));
        }
        else
        {
            Write(work, "new-1", "wrong-plugin");
            Record<InvalidDataException>(() => package.Apply(root));
        }
        Equal(root, Metadata, "original-metadata");
        Equal(root, DeltaPackage.Plugin, "original-plugin");
        RemovedWork(root);
    }
    private static void StageInterruption(string parent)
    {
        string root = Fixture(parent, "interruption-unapproved");
        Prepare(root);
        foreach (bool completed in new[] { false, true })
        {
            root = Fixture(parent, completed ? "interruption-complete" : "interruption-partial");
            var (_, work) = Prepare(root);
            using (var marker = File.Create(PathAt(work, "approved"))) marker.Flush(true);
            File.Replace(PathAt(work, "new-0"), PathAt(root, Metadata), null);
            if (completed) File.Replace(PathAt(work, "new-1"), PathAt(root, DeltaPackage.Plugin), null);
        }
    }
    private static void RecoverInterruption(string parent)
    {
        foreach (string scenario in new[] { "unapproved", "partial", "complete" })
        {
            string root = Path.Combine(parent, "interruption-" + scenario);
            DeltaPackage.Recover(root);
            DeltaPackage.Recover(root);
            string version = scenario == "complete" ? "new" : "original";
            Equal(root, Metadata, version + "-metadata");
            Equal(root, DeltaPackage.Plugin, version + "-plugin");
            RemovedWork(root);
        }
    }
    private static void Main(string[] args)
    {
        if (args[0] == "recover")
        {
            RecoverInterruption(args[1]);
            Console.WriteLine("restart recovery of unapproved, partially applied, and completely applied installs");
            return;
        }
        Success(args[1]);
        FailedSecondDownload(args[1], "bad-second-download", "wrong-download");
        FailedSecondDownload(args[1], "empty-second-download", "");
        SameVersion(args[1]);
        FailedSecondWrite(args[1], missing: false);
        FailedSecondWrite(args[1], missing: true);
        StageInterruption(args[1]);
        Console.WriteLine("multi-file apply, second download failure, second write rollback, and same bytes");
    }
}
