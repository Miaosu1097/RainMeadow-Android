#if MEADOW_STEAM_PROBE
using System;
using System.Threading;
using System.Threading.Tasks;

namespace RainMeadow
{
    /// <summary>
    /// 静默登录 / 自动重连：用本地保存的 refresh token（SteamSavedLogin）直接连 Steam，不弹对话框。
    /// 触发时机：进入联机大厅时、或者在联机大厅里掉线后（例如切后台被 Steam 踢）。
    /// </summary>
    internal static class SteamSilentSignIn
    {
        private static bool running;
        private static int failures;
        // 注意：不要用 Environment.TickCount（Mono 是 32 位，会回绕成负数，导致 CanTry 永远 false）
        private static long nextAllowedMs; // DateTime.UtcNow 毫秒
        private static long NowMs => DateTime.UtcNow.Ticks / 10000;

        internal static bool HasSavedLogin
        {
            get
            {
                try { return SteamSavedLogin.Load() != null; }
                catch (Exception e)
                {
                    UnityEngine.Debug.LogWarning("[SteamAuto] HasSavedLogin exc: " + e.GetType().Name + ": " + e.Message);
                    return false;
                }
            }
        }

        internal static bool CanTry => !running && NowMs >= nextAllowedMs;

        internal static void ResetBackoff() { failures = 0; nextAllowedMs = 0; }

        internal static async Task<SteamLobbySession?> TryAsync(string reason)
        {
            UnityEngine.Debug.Log("[SteamAuto] TryAsync enter: " + reason + " running=" + running + " waitMs=" + (nextAllowedMs - NowMs));
            if (running) return null;
            if (NowMs < nextAllowedMs) return null;
            var ticket = SteamSavedLogin.Load();
            if (ticket == null) return null;
            running = true;
            UnityEngine.Debug.Log("[SteamAuto] 静默登录开始: " + reason);
            try
            {
                AndroidJavaSteamConn.Install(); // 确保主线程泵与连接 hook 已装好（静默路径可能还没开过对话框）
                var servers = await SteamServerDirectory.LookupAsync(CancellationToken.None).ConfigureAwait(false);
                var session = await SteamLobbyProbe.RunWithSavedLoginAsync(_ => { }, ticket, CancellationToken.None, servers).ConfigureAwait(false);
                if (session != null)
                {
                    failures = 0;
                    nextAllowedMs = 0;
                    UnityEngine.Debug.Log("[SteamAuto] 静默登录成功: " + reason);
                    return session;
                }
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[SteamAuto] 静默登录失败: " + e.GetType().Name + ": " + e.Message);
            }
            finally { running = false; }
            failures++;
            nextAllowedMs = NowMs + Math.Min(60000, 5000 * failures);
            return null;
        }
    }

    /// <summary>退出联机大厅后仍保留的“浏览器会话”（下次进大厅直接复用，不再重新登录/等待）。</summary>
    internal static class SteamBrowserSession
    {
        internal static SteamLobbySession? Current;
    }
}
#endif
