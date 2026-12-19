using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
namespace RainMeadow
{
    /// <summary>PE独有：导出全部日志 + 设备/环境/网络信息到 Download/RainMeadowPE/log.zip，然后调起文件管理器。
    /// 注意：不用 System.IO.Compression（Android 上其 Deflate 依赖 libMonoPosixHelper 会抛 DllNotFoundException），
    /// 改用自带的 STORED（不压缩）ZIP 写入器，纯托管实现。</summary>
    internal static class PeLogExport
    {
        private const string OutDirPublic = "/storage/emulated/0/Download/RainMeadowPE";
        private const string OutDirFallback = "/storage/emulated/0";
        private const string ZipName = "log.zip";

        internal static void Export(Menu.Menu menu)
        {
            try
            {
                string filesDir = Application.persistentDataPath;
                string rootDir = filesDir; // StreamingAssets 与 files 同级（在 files/StreamingAssets）
                string outDir = OutDirPublic;
                try { Directory.CreateDirectory(outDir); }
                catch { outDir = OutDirFallback; }
                string tmp = Path.Combine(outDir, ZipName + ".tmp");
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }

                int added = 0;
                using (var zip = new SimpleZipWriter(tmp))
                {
                    added += AddFile(zip, filesDir, "BepInEx/LogOutput.log", "logs/LogOutput.log");
                    added += AddGlob(zip, filesDir, "BepInEx", "LogOutput_old_*.log", "logs/history");
                    added += AddFile(zip, filesDir, "consoleLog.txt", "logs/consoleLog.txt");
                    added += AddGlob(zip, filesDir, ".", "consoleLog_old_*.txt", "logs/history");
                    added += AddFile(zip, filesDir, "exceptionLog.txt", "logs/exceptionLog.txt");
                    added += AddFile(zip, filesDir, "IL2CPP2MONO.log", "logs/IL2CPP2MONO.log");
                    added += AddFile(zip, filesDir, "pe_trace.log", "logs/pe_trace.log");
                    added += AddFile(zip, filesDir, "rainmeadow_font.log", "logs/rainmeadow_font.log");
                    added += AddFile(zip, filesDir, "zhfont.log", "logs/zhfont.log");

                    added += AddFile(zip, rootDir, "StreamingAssets/ExpLog.txt", "extras/ExpLog.txt");
                    added += AddFile(zip, rootDir, "StreamingAssets/jollyLog.txt", "extras/jollyLog.txt");
                    added += AddFile(zip, rootDir, "StreamingAssets/GameVersion.txt", "extras/GameVersion.txt");
                    added += AddFile(zip, rootDir, "StreamingAssets/enabledMods.txt", "extras/enabledMods.txt");
                    added += AddFile(zip, rootDir, "StreamingAssets/meadow-highimpactmods.txt", "extras/meadow-highimpactmods.txt");
                    added += AddFile(zip, rootDir, "StreamingAssets/meadow-bannedmods.txt", "extras/meadow-bannedmods.txt");
                    added += AddFile(zip, rootDir, "StreamingAssets/meadow-whitelistmods.txt", "extras/meadow-whitelistmods.txt");
                    added += AddFile(zip, rootDir, "StreamingAssets/whitelist.txt", "extras/whitelist.txt");

                    AddText(zip, "device_info.txt", BuildDeviceInfo(filesDir, rootDir));
                    AddText(zip, "README.txt", "Rain Meadow PE log export" + Environment.NewLine + "Generated: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + Environment.NewLine);
                    added += 2;
                    zip.Finish();
                }

                string zipPath = Path.Combine(outDir, ZipName);
                try { if (File.Exists(zipPath)) File.Delete(zipPath); } catch { }
                File.Move(tmp, zipPath);
                long size = 0;
                try { size = new FileInfo(zipPath).Length; } catch { }
                UnityEngine.Debug.Log("[AndroidExtras] logs exported: " + zipPath + " (" + size + " bytes, " + added + " files)");

                bool opened = false;
                try { opened = AndroidFileOpen.TryOpenArchive(menu, zipPath); } catch { }
                if (menu != null)
                {
                    try
                    {
                        string msg = AndroidTranslations.T("Logs exported to:") + Environment.NewLine + zipPath;
                        if (!opened) msg += Environment.NewLine + AndroidTranslations.T("Could not open the file manager. Open it manually.");
                        menu.manager.ShowDialog(new Menu.DialogNotify(msg, new Vector2(860f, 240f), menu.manager, () => { }));
                    }
                    catch { }
                }
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogError("[AndroidExtras] log export failed: " + e);
                try
                {
                    if (menu != null)
                        menu.manager.ShowDialog(new Menu.DialogNotify(
                            AndroidTranslations.T("Log export failed:") + " " + e.Message,
                            new Vector2(760f, 240f), menu.manager, () => { }));
                }
                catch { }
            }
        }

        private static byte[] ReadShared(string path)
        {
            try { return File.ReadAllBytes(path); }
            catch (Exception e1)
            {
                try
                {
                    using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    using (var ms = new MemoryStream())
                    {
                        fs.CopyTo(ms, 81920);
                        return ms.ToArray();
                    }
                }
                catch (Exception e2)
                {
                    throw new Exception(e1.GetType().Name + ":" + e1.Message + " | " + e2.GetType().Name + ":" + e2.Message);
                }
            }
        }

        private static int AddFile(SimpleZipWriter zip, string baseDir, string relPath, string entryName)
        {
            try
            {
                string p = Path.Combine(baseDir, relPath.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(p)) return 0;
                AddEntry(zip, entryName, p);
                return 1;
            }
            catch (Exception e) { UnityEngine.Debug.LogWarning("[AndroidExtras] log add failed: " + relPath + " / " + e.Message); return 0; }
        }

        private static int AddGlob(SimpleZipWriter zip, string baseDir, string subDir, string pattern, string entryDir)
        {
            int n = 0;
            try
            {
                string dir = subDir == "." ? baseDir : Path.Combine(baseDir, subDir.Replace('/', Path.DirectorySeparatorChar));
                if (!Directory.Exists(dir)) return 0;
                string[] files = Directory.GetFiles(dir, pattern);
                Array.Sort(files, StringComparer.Ordinal);
                for (int i = 0; i < files.Length; i++)
                {
                    try { AddEntry(zip, entryDir + "/" + Path.GetFileName(files[i]), files[i]); n++; }
                    catch (Exception e) { UnityEngine.Debug.LogWarning("[AndroidExtras] log entry failed: " + files[i] + " / " + e.Message); }
                }
            }
            catch { }
            return n;
        }

        private static void AddEntry(SimpleZipWriter zip, string entryName, string sourcePath)
        {
            byte[] data = ReadShared(sourcePath);
            zip.Add(entryName, data);
        }

        private static void AddText(SimpleZipWriter zip, string entryName, string text)
        {
            try { zip.Add(entryName, Encoding.UTF8.GetBytes(text ?? "")); }
            catch { }
        }

        private static string ReadSmall(string path)
        {
            try { if (File.Exists(path)) return File.ReadAllText(path).Trim(); } catch { }
            return null;
        }

        private static string BuildDeviceInfo(string filesDir, string rootDir)
        {
            var sb = new StringBuilder();
            void L(string k, string v) => sb.AppendLine(k + ": " + (v ?? "null"));
            sb.AppendLine("=== Rain Meadow PE device / environment info ===");
            L("Time (local)", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + TimeZoneInfo.Local.Id);
            L("Time (utc)", DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss") + "Z");
            L("PE build", AndroidBuildInfo.PeVersion);
            L("Meadow version", global::RainMeadow.RainMeadow.MeadowVersionStr);
            L("DLL fingerprint", UpdateChecker.SelfFingerprint());
            L("GameVersion.txt", ReadSmall(Path.Combine(rootDir, "StreamingAssets", "GameVersion.txt")));
            L("App version", Safe(() => Application.version));
            L("Unity version", Application.unityVersion);
            L("Platform", Application.platform.ToString());
            L("System language", Application.systemLanguage.ToString());
            L("Culture", CultureInfo.CurrentCulture.Name + " / " + CultureInfo.CurrentUICulture.Name);
            L("persistentDataPath", Application.persistentDataPath);
            L("StreamingAssets", Application.streamingAssetsPath);
            L("Screen", Screen.width + "x" + Screen.height + " @" + Screen.dpi + "dpi fullscreen=" + Screen.fullScreen);
            L("SafeArea", Screen.safeArea.ToString());
            L("Device model", SystemInfo.deviceModel);
            L("Device name", SystemInfo.deviceName);
            L("Device type", SystemInfo.deviceType.ToString());
            L("Operating system", SystemInfo.operatingSystem);
            L("Processor", SystemInfo.processorType + " x" + SystemInfo.processorCount + " (" + SystemInfo.processorFrequency + "MHz)");
            L("System memory", SystemInfo.systemMemorySize + " MB");
            L("Graphics", SystemInfo.graphicsDeviceName + " / " + SystemInfo.graphicsDeviceVendor + " / " + SystemInfo.graphicsDeviceVersion);
            L("Graphics memory", SystemInfo.graphicsMemorySize + " MB, maxTexture=" + SystemInfo.maxTextureSize);
            L("Battery", Safe(() => SystemInfo.batteryLevel + " " + SystemInfo.batteryStatus));
            L("Internet reachability", Safe(() => Application.internetReachability.ToString()));
            sb.AppendLine();
            sb.AppendLine("=== Android Build ===");
            try
            {
                using (var build = new AndroidJavaClass("android.os.Build"))
                using (var ver = new AndroidJavaClass("android.os.Build$VERSION"))
                {
                    L("MANUFACTURER", build.GetStatic<string>("MANUFACTURER"));
                    L("BRAND", build.GetStatic<string>("BRAND"));
                    L("MODEL", build.GetStatic<string>("MODEL"));
                    L("DEVICE", build.GetStatic<string>("DEVICE"));
                    L("PRODUCT", build.GetStatic<string>("PRODUCT"));
                    L("BOARD", build.GetStatic<string>("BOARD"));
                    L("HARDWARE", build.GetStatic<string>("HARDWARE"));
                    L("DISPLAY", build.GetStatic<string>("DISPLAY"));
                    L("FINGERPRINT", build.GetStatic<string>("FINGERPRINT"));
                    L("Android release", ver.GetStatic<string>("RELEASE"));
                    L("SDK int", ver.GetStatic<int>("SDK_INT").ToString());
                    try { L("SUPPORTED_ABIS", string.Join(",", build.GetStatic<string[]>("SUPPORTED_ABIS"))); } catch { L("SUPPORTED_ABIS", null); }
                }
            }
            catch (Exception e) { L("Android Build", "error " + e.Message); }
            sb.AppendLine();
            sb.AppendLine("=== Network ===");
            try
            {
                using (var unity = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unity.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var cm = activity.Call<AndroidJavaObject>("getSystemService", "connectivity"))
                {
                    if (cm != null)
                    {
                        try
                        {
                            using (var info = cm.Call<AndroidJavaObject>("getActiveNetworkInfo"))
                            {
                                if (info != null)
                                {
                                    L("Active network type", info.Call<int>("getType").ToString());
                                    L("Active network typeName", info.Call<string>("getTypeName"));
                                    L("Active network state", info.Call<bool>("isConnected") + "/" + info.Call<string>("getState"));
                                    L("Active network extraInfo", Safe(() => info.Call<string>("getExtraInfo")));
                                }
                                else L("Active network", "null");
                            }
                        }
                        catch (Exception e) { L("Active network", "error " + e.Message); }
                        try
                        {
                            using (var all = cm.Call<AndroidJavaObject>("getAllNetworks"))
                                L("Network count", all != null ? all.Call<int>("size").ToString() : "null");
                        }
                        catch (Exception e) { L("Network count", "error " + e.Message); }
                        try
                        {
                            using (var an = cm.Call<AndroidJavaObject>("getActiveNetwork"))
                            using (var props = cm.Call<AndroidJavaObject>("getLinkProperties", an))
                            {
                                if (props != null) L("LinkProperties", Safe(() => props.Call<string>("toString")));
                                else L("LinkProperties", "null");
                            }
                        }
                        catch (Exception e) { L("LinkProperties", "error " + e.Message); }
                    }
                    else L("ConnectivityManager", "null");
                }
            }
            catch (Exception e) { L("Network", "error " + e.Message); }
            sb.AppendLine();
            sb.AppendLine("=== Mods (active) ===");
            try
            {
                foreach (var m in ModManager.ActiveMods)
                    sb.AppendLine("- " + m.id + " | " + m.name + " | " + m.version + " | loadOrder=" + m.loadOrder);
            }
            catch (Exception e) { sb.AppendLine("error " + e.Message); }
            sb.AppendLine();
            sb.AppendLine("=== Mods (installed) ===");
            try
            {
                foreach (var m in ModManager.InstalledMods)
                    sb.AppendLine("- " + m.id + " | " + m.version + " | enabled=" + m.enabled);
            }
            catch (Exception e) { sb.AppendLine("error " + e.Message); }
            return sb.ToString();
        }

        private static string Safe(Func<string> f) { try { return f(); } catch (Exception e) { return "error " + e.Message; } }

        /// <summary>纯托管 STORED(不压缩) ZIP 写入器，避开 Android 上 System.IO.Compression 的 native 依赖。</summary>
        private sealed class SimpleZipWriter : IDisposable
        {
            private sealed class Entry { public string name; public uint crc; public uint size; public uint offset; public ushort time; public ushort date; }
            private static readonly uint[] CrcTable = BuildCrcTable();
            private readonly FileStream fs;
            private readonly BinaryWriter bw;
            private readonly List<Entry> entries = new List<Entry>();
            private bool finished;

            public SimpleZipWriter(string path)
            {
                fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
                bw = new BinaryWriter(fs);
            }

            private static uint[] BuildCrcTable()
            {
                var table = new uint[256];
                for (uint i = 0; i < 256; i++)
                {
                    uint c = i;
                    for (int k = 0; k < 8; k++)
                        c = ((c & 1) != 0) ? (0xEDB88320u ^ (c >> 1)) : (c >> 1);
                    table[i] = c;
                }
                return table;
            }

            private static uint Crc32(byte[] data)
            {
                uint crc = 0xFFFFFFFFu;
                for (int i = 0; i < data.Length; i++)
                    crc = CrcTable[(crc ^ data[i]) & 0xFF] ^ (crc >> 8);
                return crc ^ 0xFFFFFFFFu;
            }

            public void Add(string name, byte[] data)
            {
                if (data == null) data = new byte[0];
                ushort time = 0, date = 0;
                try
                {
                    DateTime now = DateTime.Now;
                    time = (ushort)((now.Hour << 11) | (now.Minute << 5) | (now.Second / 2));
                    date = (ushort)(((now.Year - 1980) << 9) | (now.Month << 5) | now.Day);
                }
                catch { }
                uint crc = Crc32(data);
                uint offset = (uint)fs.Position;
                byte[] nameBytes = Encoding.UTF8.GetBytes(name);
                bw.Write(0x04034b50u);
                bw.Write((ushort)20);
                bw.Write((ushort)0x0800);
                bw.Write((ushort)0);
                bw.Write(time);
                bw.Write(date);
                bw.Write(crc);
                bw.Write((uint)data.Length);
                bw.Write((uint)data.Length);
                bw.Write((ushort)nameBytes.Length);
                bw.Write((ushort)0);
                bw.Write(nameBytes);
                bw.Write(data);
                entries.Add(new Entry { name = name, crc = crc, size = (uint)data.Length, offset = offset, time = time, date = date });
            }

            public void Finish()
            {
                if (finished) return;
                finished = true;
                uint cdStart = (uint)fs.Position;
                for (int i = 0; i < entries.Count; i++)
                {
                    Entry e = entries[i];
                    byte[] nameBytes = Encoding.UTF8.GetBytes(e.name);
                    bw.Write(0x02014b50u);
                    bw.Write((ushort)20);
                    bw.Write((ushort)20);
                    bw.Write((ushort)0x0800);
                    bw.Write((ushort)0);
                    bw.Write(e.time);
                    bw.Write(e.date);
                    bw.Write(e.crc);
                    bw.Write(e.size);
                    bw.Write(e.size);
                    bw.Write((ushort)nameBytes.Length);
                    bw.Write((ushort)0);
                    bw.Write((ushort)0);
                    bw.Write((ushort)0);
                    bw.Write((ushort)0);
                    bw.Write(0u);
                    bw.Write(e.offset);
                    bw.Write(nameBytes);
                }
                uint cdSize = (uint)fs.Position - cdStart;
                bw.Write(0x06054b50u);
                bw.Write((ushort)0);
                bw.Write((ushort)0);
                bw.Write((ushort)entries.Count);
                bw.Write((ushort)entries.Count);
                bw.Write(cdSize);
                bw.Write(cdStart);
                bw.Write((ushort)0);
                bw.Flush();
                fs.Flush();
            }

            public void Dispose()
            {
                try { if (!finished) Finish(); } catch { }
                try { bw.Dispose(); } catch { }
            }
        }
    }
}
