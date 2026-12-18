#if MEADOW_STEAM_PROBE
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SteamKit2;
using UnityEngine;

namespace RainMeadow
{
    [Serializable]
    internal sealed class FriendChatMessage
    {
        public long Peer;
        public bool Outgoing;
        public string Text = "";
        public long TimeMs;
    }

    [Serializable]
    internal sealed class FriendChatFile
    {
        public List<FriendChatMessage> messages = new List<FriendChatMessage>();
    }

    /// <summary>好友私聊历史（本地落盘 friend_chat.json）+ 未读计数（仅内存）。</summary>
    internal static class FriendChatStore
    {
        private const int MaxPerPeer = 200;
        private const int MaxPeers = 200;
        private static readonly object Lock = new object();
        private static readonly Dictionary<ulong, List<FriendChatMessage>> Map = new Dictionary<ulong, List<FriendChatMessage>>();
        private static readonly Dictionary<ulong, int> Unread = new Dictionary<ulong, int>();
        private static bool loaded;
        internal static bool CacheEnabled = true;
        private static readonly Dictionary<ulong, List<FriendChatMessage>> Cache = new Dictionary<ulong, List<FriendChatMessage>>();
        internal static void ClearCache() { lock (Lock) Cache.Clear(); }

        /// <summary>是否保留历史聊天记录（配置项，默认 true）。关闭后不读不写文件，仅保留本次内存。</summary>
        internal static bool HistoryEnabled = true;

        internal static event Action<FriendChatMessage>? Added;
        internal static event Action<ulong>? UnreadChanged;

        private static string FilePath => Path.Combine(Application.persistentDataPath, "friend_chat.json");

        private static void EnsureLoaded()
        {
            if (loaded) return;
            loaded = true;
            if (!HistoryEnabled) return;
            try
            {
                if (!File.Exists(FilePath)) return;
                var file = JsonUtility.FromJson<FriendChatFile>(File.ReadAllText(FilePath));
                if (file?.messages == null) return;
                foreach (var m in file.messages)
                {
                    if (m == null || m.Peer == 0 || string.IsNullOrEmpty(m.Text)) continue;
                    ulong peer = (ulong)m.Peer;
                    if (!Map.TryGetValue(peer, out var list)) Map[peer] = list = new List<FriendChatMessage>();
                    list.Add(m);
                }
                foreach (var list in Map.Values)
                {
                    list.Sort((a, b) => a.TimeMs.CompareTo(b.TimeMs));
                    if (list.Count > MaxPerPeer) list.RemoveRange(0, list.Count - MaxPerPeer);
                }
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[AndroidExtras] friend_chat load: " + e.GetType().Name);
            }
        }

        private static void Save()
        {
            if (!HistoryEnabled) return;
            try
            {
                var file = new FriendChatFile();
                foreach (var kv in Map)
                {
                    // 超量时丢最旧的好友
                    if (Map.Count > MaxPeers && kv.Value.Count == 0) continue;
                    file.messages.AddRange(kv.Value);
                }
                File.WriteAllText(FilePath, JsonUtility.ToJson(file));
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[AndroidExtras] friend_chat save: " + e.GetType().Name);
            }
        }

        internal static void Add(ulong peer, bool outgoing, string text)
            => AddAt(peer, outgoing, text, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), false, true);

        internal static bool IsText(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return false;
            string low = s.ToLowerInvariant();
            if (low.Contains("http://") || low.Contains("https://") || low.Contains("steam://")) return false;
            if (low.Contains("invited you to play") || low.Contains("invite you to")) return false;
            if (low.Contains("邀请你加入") || low.Contains("邀請你加入")) return false;
            if (low.Contains("te invita") || low.Contains("t'invite") || low.Contains("invita a") || low.Contains("convida") || low.Contains("приглашает") || low.Contains("ludet ein") || low.Contains("einladung")) return false;
            foreach (char c in s)
            {
                if (c == (char)0xFFFD) return false;
                if (c < 0x20 && c != 0x0A && c != 0x09) return false;
            }
            return true;
        }

        internal static void AddAt(ulong peer, bool outgoing, string text, long timeMs, bool dedupe, bool notify = true)
        {
            if (peer == 0 || string.IsNullOrEmpty(text)) return;
            FriendChatMessage? msg = null;
            lock (Lock)
            {
                EnsureLoaded();
                if (!Map.TryGetValue(peer, out var list)) Map[peer] = list = new List<FriendChatMessage>();
                if (dedupe)
                {
                    foreach (var old in list)
                        if (old.Outgoing == outgoing && old.Text == text && Math.Abs(old.TimeMs - timeMs) < 60000) return;
                }
                msg = new FriendChatMessage { Peer = (long)peer, Outgoing = outgoing, Text = text, TimeMs = timeMs };
                list.Add(msg);
                list.Sort((a, b) => a.TimeMs.CompareTo(b.TimeMs));
                if (list.Count > MaxPerPeer) list.RemoveRange(0, list.Count - MaxPerPeer);
                if (!outgoing && notify)
                {
                    Unread.TryGetValue(peer, out int u);
                    Unread[peer] = u + 1;
                }
                Save();
                if (CacheEnabled) Cache[peer] = new List<FriendChatMessage>(list);
            }
            if (notify)
            {
                try { Added?.Invoke(msg); } catch { }
                try { UnreadChanged?.Invoke(peer); } catch { }
            }
        }

        internal static bool HasRecentIncoming(ulong peer, string text, int withinMs)
        {
            lock (Lock)
            {
                EnsureLoaded();
                if (!Map.TryGetValue(peer, out var list)) return false;
                long cutoff = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - withinMs;
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    var m = list[i];
                    if (m.TimeMs < cutoff) break;
                    if (!m.Outgoing && m.Text == text) return true;
                }
                return false;
            }
        }
        internal static bool HasRecentOutgoing(ulong peer, string text, int withinMs)
        {
            lock (Lock)
            {
                EnsureLoaded();
                if (!Map.TryGetValue(peer, out var list)) return false;
                long cutoff = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - withinMs;
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    var m = list[i];
                    if (m.TimeMs < cutoff) break;
                    if (m.Outgoing && m.Text == text) return true;
                }
                return false;
            }
        }

        internal static List<FriendChatMessage> GetMessages(ulong peer)
        {
            lock (Lock)
            {
                EnsureLoaded();
                if (Map.TryGetValue(peer, out var list)) return new List<FriendChatMessage>(list);
                if (CacheEnabled && Cache.TryGetValue(peer, out var cached)) return new List<FriendChatMessage>(cached);
                return new List<FriendChatMessage>();
            }
        }

        internal static int GetUnread(ulong peer)
        {
            lock (Lock) { EnsureLoaded(); Unread.TryGetValue(peer, out int u); return u; }
        }

        internal static int TotalUnread
        {
            get { lock (Lock) { EnsureLoaded(); int s = 0; foreach (var v in Unread.Values) s += v; return s; } }
        }

        internal static void MarkRead(ulong peer)
        {
            bool changed;
            lock (Lock)
            {
                EnsureLoaded();
                changed = Unread.Remove(peer);
            }
            if (changed) try { UnreadChanged?.Invoke(peer); } catch { }
        }

        /// <summary>有未读或消息的好友 SteamID（列表 UI 用）。</summary>
        internal static List<ulong> Peers()
        {
            lock (Lock)
            {
                EnsureLoaded();
                return Map.Keys.Concat(Unread.Keys).Distinct().ToList();
            }
        }
    }

    /// <summary>SteamKit 回调 → FriendChatStore 的桥。</summary>
    internal static class FriendChatSteam
    {
        internal static void OnIncoming(SteamLobbySession session, SteamFriends.FriendMsgCallback cb)
        {
            try
            {
                try { UnityEngine.Debug.Log("[AndroidExtras] friendchat cb entry=" + cb.EntryType + " from=" + cb.Sender.ConvertToUInt64() + " len=" + ((cb.Message ?? "").Length)); } catch { }
                { var o0 = RainMeadow.rainMeadowOptions; if (o0 != null && !o0.FriendChatEnabled.Value) return; }
                if (cb.EntryType != EChatEntryType.ChatMsg) return;
                ulong peer = cb.Sender.ConvertToUInt64();
                string text = cb.Message ?? "";
                if (!FriendChatStore.IsText(text)) return;
                if (FriendChatStore.HasRecentIncoming(peer, text, 4000)) return;
                FriendChatService.RememberSession(session);
                bool backlog = session != null && (DateTime.UtcNow - session.CreatedUtc).TotalSeconds < 15.0;
                if (backlog)
                {
                    FriendChatStore.AddAt(peer, false, text, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), false, false);
                    UnityEngine.Debug.Log("[AndroidExtras] friendchat backlog " + peer + ": " + text);
                    return;
                }
                FriendChatStore.Add(peer, false, text);
                UnityEngine.Debug.Log("[AndroidExtras] friendchat recv " + peer + ": " + text);
            }
            catch { }
        }

        internal static void OnEcho(SteamFriends.FriendMsgEchoCallback cb)
        {
            try
            {
                { var o0 = RainMeadow.rainMeadowOptions; if (o0 != null && !o0.FriendChatEnabled.Value) return; }
                if (cb.EntryType != EChatEntryType.ChatMsg) return;
                ulong peer = cb.Recipient.ConvertToUInt64();
                string text = cb.Message ?? "";
                if (text.Length == 0) return;
                if (!FriendChatStore.IsText(text)) return;
                if (FriendChatStore.HasRecentOutgoing(peer, text, 6000)) return;
                FriendChatStore.Add(peer, true, text);
            }
            catch { }
        }

        internal static void OnHistory(SteamLobbySession session, SteamFriends.FriendMsgHistoryCallback cb)
        {
            try
            {
                { var o0 = RainMeadow.rainMeadowOptions; if (o0 != null && !o0.FriendChatEnabled.Value) return; }
                if (cb.Result != EResult.OK || cb.Messages == null) return;
                FriendChatService.RememberSession(session);
                ulong peer = cb.SteamID.ConvertToUInt64();
                ulong self = session.SteamAccountId;
                long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                foreach (var m in cb.Messages)
                {
                    if (m == null || !FriendChatStore.IsText(m.Message)) continue;
                    bool outgoing = m.SteamID != null && m.SteamID.ConvertToUInt64() == self;
                    var ts = m.Timestamp;
                    if (ts.Kind == DateTimeKind.Unspecified) ts = DateTime.SpecifyKind(ts, DateTimeKind.Utc);
                    long ms = new DateTimeOffset(ts.ToUniversalTime()).ToUnixTimeMilliseconds();
                    bool recent = (nowMs - ms) < 300000;
                    FriendChatStore.AddAt(peer, outgoing, m.Message, ms, true, recent);
                }
            }
            catch { }
        }
    }
}
#endif
