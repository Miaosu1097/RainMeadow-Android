using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace RainMeadow
{
    /// <summary>
    /// 游玩时长统计（仅本机，持久化）。
    ///
    /// 设计要点：
    ///   1. 只累计"雨甸加载之后"的时间，用 Time.unscaledDeltaTime，与系统时钟无关；
    ///   2. 每 30 秒原子落盘一次，崩溃最多丢 30 秒；
    ///   3. 双副本：BepInEx/config（随游戏数据） + /sdcard/Documents 私有目录（卸载也在）；
    ///      读取时两份都试，取较大值（防回档）；
    ///   4. 二进制 + 魔数 + 校验和 + XOR 掩码，手改一个字节即校验失败，自动回退另一份；
    ///   5. 公共目录不可写时自动降级，只保留主副本。
    ///
    /// 文件名故意伪装成缓存/索引类文件，避免被一眼认出。
    /// </summary>
    internal static class PlaytimeTracker
    {
        private const uint Magic = 0x48434D52;      // "RMCH"
        private const ushort Schema = 1;
        private const string FileName = ".cache_index.bin";
        private const float FlushInterval = 30f;    // 秒

        private static readonly byte[] Mask = { 0x5B, 0xA7, 0x31, 0xD2, 0x7E, 0x18, 0xC4, 0x6F };

        private static double seconds;
        private static double pending;
        private static float flushTimer;
        private static bool installed;
        private static bool mirrorUsable = true;
        private static string lastError;

        /// <summary>已累计的游玩秒数。</summary>
        internal static double Seconds => seconds;

        /// <summary>左下角显示用的文本（小时，两位小数，数字与单位之间有空格）。</summary>
        internal static string FormattedHours => (seconds / 3600.0).ToString("0.00") + " h";

        #region 路径

        private static string PrimaryPath => Path.Combine(BepInEx.Paths.ConfigPath, FileName);

        private static string MirrorDir
        {
            get
            {
                try
                {
                    // 公共目录：卸载重装后依然存在
                    return Path.Combine("/sdcard/Documents", ".sysmedia_index");
                }
                catch { return null; }
            }
        }

        private static string MirrorPath
        {
            get
            {
                var dir = MirrorDir;
                return string.IsNullOrEmpty(dir) ? null : Path.Combine(dir, FileName);
            }
        }

        #endregion

        #region 编码 / 解码

        private static void Encode(long totalSeconds, out byte[] data)
        {
            data = new byte[4 + 2 + 8 + 4];
            int i = 0;
            BitConverter.GetBytes(Magic).CopyTo(data, i); i += 4;
            BitConverter.GetBytes(Schema).CopyTo(data, i); i += 2;

            long v = totalSeconds;
            for (int b = 0; b < 8; b++)
            {
                data[i + b] = (byte)(((v >> (b * 8)) & 0xFF) ^ Mask[b]);
            }
            i += 8;

            // 校验和：前面所有字节的和 ^ 固定盐
            uint sum = 0x9E3779B1;
            for (int b = 0; b < i; b++) sum = sum * 31 + data[b];
            BitConverter.GetBytes(sum).CopyTo(data, i);
        }

        private static bool Decode(byte[] data, out long totalSeconds)
        {
            totalSeconds = 0;
            if (data == null || data.Length != 18) return false;
            if (BitConverter.ToUInt32(data, 0) != Magic) return false;
            if (BitConverter.ToUInt16(data, 4) != Schema) return false;

            long v = 0;
            for (int b = 0; b < 8; b++)
                v |= (long)(data[6 + b] ^ Mask[b]) << (b * 8);
            if (v < 0) return false;

            uint sum = 0x9E3779B1;
            for (int b = 0; b < 14; b++) sum = sum * 31 + data[b];
            if (BitConverter.ToUInt32(data, 14) != sum) return false;

            totalSeconds = v;
            return true;
        }

        #endregion

        #region 读写

        private static bool TryRead(string path, out long totalSeconds)
        {
            totalSeconds = 0;
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
                byte[] data = File.ReadAllBytes(path);
                if (!Decode(data, out totalSeconds)) return false;
                return true;
            }
            catch { return false; }
        }

        /// <summary>原子写：先写 .tmp，再替换；失败回退普通写入。</summary>
        private static bool TryWrite(string path, long totalSeconds)
        {
            if (string.IsNullOrEmpty(path)) return false;
            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);

                byte[] data;
                Encode(totalSeconds, out data);

                string tmp = path + ".tmp";
                File.WriteAllBytes(tmp, data);
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
                return true;
            }
            catch (Exception e)
            {
                lastError = e.GetType().Name + ": " + e.Message;
                return false;
            }
        }

        #endregion

        #region 生命周期

        internal static void Install()
        {
            if (installed) return;
            installed = true;
            try
            {
                long best = 0;
                long v;
                bool any = false;

                if (TryRead(PrimaryPath, out v)) { any = true; if (v > best) best = v; }
                if (TryRead(PrimaryPath + ".bak", out v)) { any = true; if (v > best) best = v; }
                if (TryRead(MirrorPath, out v)) { any = true; if (v > best) best = v; }

                seconds = best;
                On.RainWorld.Update += Tick;
                Application.quitting += Flush;

                UnityEngine.Debug.Log("[AndroidExtras] playtime loaded " + FormattedHours
                                      + " from=" + (any ? "disk" : "fresh")
                                      + " mirror=" + (mirrorUsable ? "on" : "off"));
                // 首次落盘（把镜像目录建起来，验证可写）
                Flush();
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogError("[AndroidExtras] playtime install failed: " + e);
            }
        }

        private static void Tick(On.RainWorld.orig_Update orig, RainWorld self)
        {
            orig(self);
            try
            {
                float dt = Time.unscaledDeltaTime;
                // 过滤异常大的帧间隔（切场景/断点），避免误加
                if (dt <= 0f || dt > 5f) return;
                pending += dt;
                flushTimer += dt;
                if (flushTimer >= FlushInterval)
                {
                    flushTimer = 0f;
                    Flush();      // 落盘（内部会先 Commit 增量）
                }
            }
            catch { }
        }

        /// <summary>把内存里的增量并入总数。</summary>
        private static void Commit()
        {
            if (pending <= 0d) return;
            seconds += pending;
            pending = 0d;
        }

        /// <summary>落盘（含增量）。</summary>
        internal static void Flush()
        {
            try
            {
                Commit();
                long total = (long)Math.Round(seconds);
                if (total < 0) total = 0;

                // 主副本：先备份上一份，再写
                try
                {
                    if (File.Exists(PrimaryPath))
                    {
                        string bak = PrimaryPath + ".bak";
                        try { if (File.Exists(bak)) File.Delete(bak); } catch { }
                        try { File.Copy(PrimaryPath, bak, true); } catch { }
                    }
                }
                catch { }

                bool okPrimary = TryWrite(PrimaryPath, total);

                if (mirrorUsable)
                {
                    bool okMirror = TryWrite(MirrorPath, total);
                    if (!okMirror)
                    {
                        mirrorUsable = false;
                        UnityEngine.Debug.LogWarning("[AndroidExtras] playtime mirror unavailable ("
                            + (lastError ?? "unknown") + "), falling back to config only");
                    }
                }

                if (!okPrimary && !mirrorUsable)
                    UnityEngine.Debug.LogWarning("[AndroidExtras] playtime save failed: " + lastError);
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[AndroidExtras] playtime flush: " + e.Message);
            }
        }

        #endregion
    }
}