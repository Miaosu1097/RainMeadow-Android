#if MEADOW_STEAM_PROBE
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using SteamKit2;
using SteamKit2.Discovery;
using UnityEngine;
using UnityEngine.Networking;

namespace RainMeadow
{
    /// <summary>
    /// Steam CM 目录查询（只走 443 WebSocket），供“静默登录 / 自动重连”使用。
    /// SteamProbeDialog 里还有一份 Update 轮询式同逻辑实现（带界面状态）。
    /// </summary>
    internal static class SteamServerDirectory
    {
        internal const string DirectoryUrl =
            "https://api.steampowered.com/ISteamDirectory/GetCMListForConnect/v1/?cellid=0&cmtype=websockets&maxcount=8";
        internal const string DirectoryUrlTcp =
            "https://api.steampowered.com/ISteamDirectory/GetCMListForConnect/v1/?cellid=0&cmtype=netfilter&maxcount=10";

        /// <summary>旧协议（原版）的 TCP 兜底端点。</summary>
        internal static readonly string[] FallbackTcpEndpoints =
        {
            "45.121.184.20:27017",
            "45.121.184.21:27017",
            "45.121.184.22:27017",
            "103.28.54.171:27017",
            "103.28.54.185:27017",
        };

        /// <summary>设置里的“首选协议”：是否优先 WebSocket(443)。</summary>
        internal static bool PreferredWebSocket
        {
            get
            {
                try { return RainMeadow.rainMeadowOptions.PeSteamWebSocketLogin.Value; }
                catch { return false; }
            }
        }

        /// <summary>当前这次登录尝试要用的协议（可为 null 则跟随设置）。双协议切换时用。</summary>
        internal static bool? ProtocolOverride;

        /// <summary>当前尝试是否走 WebSocket(443)。</summary>
        internal static bool UseWebSocketLogin => ProtocolOverride ?? PreferredWebSocket;

        internal static readonly string[] FallbackHosts =
        {
            "cmp1-hkg1.steamserver.net",
            "cmp2-hkg1.steamserver.net",
            "cmp3-hkg1.steamserver.net",
            "cmp1-vie1.steamserver.net",
            "cmp2-vie1.steamserver.net",
            "cmp1-fra1.steamserver.net",
            "cmp2-fra1.steamserver.net",
            "cmp1-fra2.steamserver.net",
            "cmp1-tyo3.steamserver.net",
            "cmp2-tyo3.steamserver.net",
            "cmp1-ord1.steamserver.net",
            "cmp2-ord1.steamserver.net",
            "cmp1-atl3.steamserver.net",
            "cmp2-atl3.steamserver.net",
            "cmp1-sea1.steamserver.net",
            "cmp2-sea1.steamserver.net",
            "cmp2-seo1.steamserver.net",
        };

        internal static async Task<ServerRecord[]> LookupAsync(CancellationToken token)
        {
            if (UseWebSocketLogin)
            {
                var hosts = new List<string>();
                for (int attempt = 0; attempt < 2 && hosts.Count == 0 && !token.IsCancellationRequested; attempt++)
                {
                    string text = await FetchTextAsync(DirectoryUrl, 6).ConfigureAwait(false);
                    if (!string.IsNullOrEmpty(text))
                    {
                        try
                        {
                            var arr = JObject.Parse(text)["response"]?["serverlist"] as JArray;
                            if (arr != null)
                            {
                                foreach (var entry in arr)
                                {
                                    string endpoint = (string)entry["endpoint"];
                                    if (string.IsNullOrEmpty(endpoint)) continue;
                                    int colon = endpoint.LastIndexOf(':');
                                    if (colon <= 0) continue;
                                    string host = endpoint.Substring(0, colon);
                                    if (!hosts.Contains(host)) hosts.Add(host);
                                }
                            }
                        }
                        catch { }
                    }
                }
                // 目录有时只返回 tyo 等（本地网络不通的）节点：把内置可用主机（hkg）也追加进候选（去重）
                foreach (var h in FallbackHosts) if (!hosts.Contains(h)) hosts.Add(h);
                return PreferNearby(hosts).Take(4).Select(h => ServerRecord.CreateWebSocketServer(h)).ToArray();
            }
            else
            {
                var list = new List<ServerRecord>();
                for (int attempt = 0; attempt < 2 && list.Count == 0 && !token.IsCancellationRequested; attempt++)
                {
                    string text = await FetchTextAsync(DirectoryUrlTcp, 6).ConfigureAwait(false);
                    if (!string.IsNullOrEmpty(text))
                    {
                        try
                        {
                            var arr = JObject.Parse(text)["response"]?["serverlist"] as JArray;
                            if (arr != null)
                            {
                                foreach (var entry in arr)
                                {
                                    string endpoint = (string)entry["endpoint"];
                                    if (string.IsNullOrEmpty(endpoint)) continue;
                                    if (ServerRecord.TryCreateSocketServer(endpoint, out var rec) && rec != null)
                                        list.Add(rec);
                                }
                            }
                        }
                        catch { }
                    }
                }
                if (list.Count == 0)
                {
                    foreach (var ep in FallbackTcpEndpoints)
                        if (ServerRecord.TryCreateSocketServer(ep, out var rec) && rec != null) list.Add(rec);
                }
                return list.Take(4).ToArray();
            }
        }

        /// <summary>上次成功连上的主机（优先复用）。</summary>
        internal static string LastGoodHost;

        /// <summary>排序：上次成功 > hkg > sea/seo/sgp/osa/sha > tyo（部分网络会超时）> 其他。</summary>
        internal static List<string> PreferNearby(List<string> hosts)
        {
            int Rank(string h)
            {
                if (!string.IsNullOrEmpty(LastGoodHost) && h == LastGoodHost) return 0;
                if (h.Contains("hkg")) return 1;
                if (h.Contains("sea") || h.Contains("seo") || h.Contains("sgp") || h.Contains("osa") || h.Contains("sha")) return 2;
                if (h.Contains("tyo")) return 3;
                return 4;
            }
            return hosts.OrderBy(Rank).ToList();
        }

        private static Task<string> FetchTextAsync(string url, int timeoutSec)
        {
            var tcs = new TaskCompletionSource<string>();
            JavaSteamPump.RunCoroutine(FetchCore(url, timeoutSec, tcs));
            return tcs.Task;
        }

        private static IEnumerator FetchCore(string url, int timeoutSec, TaskCompletionSource<string> tcs)
        {
            UnityWebRequest req = null;
            UnityWebRequestAsyncOperation op = null;
            try
            {
                req = UnityWebRequest.Get(url);
                req.timeout = timeoutSec;
                op = req.SendWebRequest();
            }
            catch { }
            if (req == null || op == null)
            {
                tcs.TrySetResult(null);
                yield break;
            }
            while (!op.isDone) yield return null;
            string text = null;
            try
            {
                if (req.result == UnityWebRequest.Result.Success)
                    text = req.downloadHandler.text;
            }
            catch { }
            tcs.TrySetResult(text);
            try { req.Dispose(); } catch { }
        }
    }
}
#endif
