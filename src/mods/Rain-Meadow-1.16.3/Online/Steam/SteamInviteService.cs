#if MEADOW_STEAM_PROBE
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using SteamKit2;
using UnityEngine;
using RWCustom;
using RainMeadow.UI;
using RainMeadow.UI.Menus;

namespace RainMeadow
{
    internal sealed class SteamInvite
    {
        internal ulong LobbyId;
        internal ulong PatronId;
        internal string FriendName = "";
        internal string HostName = "";
        internal string Mode = "";
        internal int Players;
        internal int Capacity;
        internal bool HasPassword;
        internal bool DetailsLoaded;
        internal bool DetailsFailed;
        internal DateTime ReceivedAt = DateTime.Now;
        internal SteamLobbySession? Session;
        internal int RetryCount;
    }

    /// <summary>
    /// 收到 Steam 好友的room邀请：记录会话内历史、弹窗、以及“前往/拒绝”的执行。
    /// </summary>
    internal static class SteamInviteService
    {
        private static readonly BepInEx.Logging.ManualLogSource Log =
            BepInEx.Logging.Logger.CreateLogSource("Rain Meadow Steam");

        internal static readonly List<SteamInvite> History = new List<SteamInvite>();
        internal static SteamInvite? PendingPopup;
        internal static SteamInvite? PendingAccept;
        internal static SteamLobbySession? LastSession;
        // 游戏内收到的邀请（等进入稳定游戏后逐个发到聊天框）
        internal static readonly List<SteamInvite> ChatQueue = new List<SteamInvite>();

        internal static void OnChatInvite(SteamLobbySession session, SteamFriends.ChatInviteCallback cb)
        {
            try
            {
                if (cb.ChatRoomType != EChatRoomType.Lobby) return;
                try { var o = RainMeadow.rainMeadowOptions; if (o != null && !o.FriendChatEnabled.Value) return; } catch { }
                if (cb.GameID.AppID != 0 && cb.GameID.AppID != SteamLobbySession.RainWorldAppId) return;
                ulong lobbyId = cb.ChatRoomID.ConvertToUInt64();
                if (lobbyId == 0) return;
                // Steam 在重连/刷新时会把同一封邀请重复推送 → 60 秒内同好友+同房间只算一次
                for (int i = 0; i < History.Count; i++)
                {
                    var prev = History[i];
                    if (prev.LobbyId == lobbyId && prev.PatronId == cb.PatronID.ConvertToUInt64()
                        && (DateTime.Now - prev.ReceivedAt).TotalSeconds < 60) return;
                }
                LastSession = session;
                string friendName = session.FriendPersonaName(cb.PatronID);
                if (string.IsNullOrEmpty(friendName)) friendName = "Steam";
                var inv = new SteamInvite
                {
                    LobbyId = lobbyId,
                    PatronId = cb.PatronID.ConvertToUInt64(),
                    FriendName = friendName,
                    HostName = cb.ChatRoomName ?? "",
                    ReceivedAt = DateTime.Now,
                    Session = session,
                };
                History.Insert(0, inv);
                bool popupOn = true, gameOn = true;
                try { var opt = RainMeadow.rainMeadowOptions; if (opt != null) { popupOn = opt.InvitePopup.Value; gameOn = opt.InviteGameNotify.Value; } } catch { }
                if (popupOn) PendingPopup = inv;
                try
                {
                    var loop = Custom.rainWorld?.processManager?.currentMainLoop;
                    if (loop is RainWorldGame && gameOn) ChatQueue.Add(inv);
                }
                catch { }
                Log.LogInfo("invite received from " + friendName + " lobby=" + lobbyId);
                _ = ResolveAsync(session, inv);
            }
            catch (Exception e) { Log.LogWarning("invite receive: " + e.GetType().Name + ": " + e.Message); }
        }

        private static async Task ResolveAsync(SteamLobbySession session, SteamInvite inv)
        {
            try
            {
                var info = await session.GetLobbyInfoAsync(inv.LobbyId, CancellationToken.None).ConfigureAwait(false);
                if (!info.HasValue) { inv.DetailsFailed = true; return; }
                var s = info.Value;
                inv.HostName = s.Name;
                inv.Mode = s.Mode;
                inv.Players = s.Players;
                inv.Capacity = s.Capacity;
                inv.HasPassword = s.HasPassword;
                inv.DetailsLoaded = true;
            }
            catch { inv.DetailsFailed = true; }
        }

        private static bool IsPopupScreen(MainLoopProcess? loop)
            => loop is Menu.MainMenu || loop is LobbySelectMenu || loop is LobbyCreateMenu
               || loop is StoryOnlineMenu || loop is ArenaOnlineLobbyMenu;

        /// <summary>每帧（ProcessManager.Update 后）调用：显示待弹窗 / 执行待接受的邀请。</summary>
        private static bool testLoaded;
        internal static void LoadTestInvites()
        {
            if (testLoaded) return;
            testLoaded = true;
            try
            {
                string path = null;
                string[] candidates = new string[]
                {
                    Path.Combine(Application.persistentDataPath, "pe_test_invites.txt"),
                    "/storage/emulated/0/Android/data/io.github.belmantegu.rainworld/files/pe_test_invites.txt",
                };
                foreach (var c in candidates) { if (File.Exists(c)) { path = c; break; } }
                if (path == null) return;
                var now = DateTime.Now;
                foreach (var rawLine in File.ReadAllLines(path))
                {
                    var line = rawLine.Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;
                    var p = line.Split('|');
                    if (p.Length < 6) continue;
                    DateTime when;
                    if (!DateTime.TryParseExact(p[0], "HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out when)) when = now;
                    var dt = new DateTime(now.Year, now.Month, now.Day, when.Hour, when.Minute, when.Second);
                    if (dt > now) dt = dt.AddDays(-1);
                    int pl, cap;
                    int.TryParse(p[4], out pl);
                    int.TryParse(p[5], out cap);
                    History.Add(new SteamInvite
                    {
                        LobbyId = 0, PatronId = 0,
                        FriendName = p[1], HostName = p[2], Mode = p[3],
                        Players = pl, Capacity = cap,
                        DetailsLoaded = true, ReceivedAt = dt
                    });
                }
                History.Sort((a, b) => b.ReceivedAt.CompareTo(a.ReceivedAt));
                Log.LogInfo("loaded test invites: " + History.Count + " from " + path);
            }
            catch (Exception e) { Log.LogWarning("test invites: " + e.GetType().Name + ": " + e.Message); }
        }
        internal static void Tick(ProcessManager pm)
        {
            LoadTestInvites();
            FriendChatService.Tick(pm);
            EncounterTracker.Tick();
            try
            {
                if (PendingPopup != null && pm != null && pm.dialog == null && pm.upcomingProcess == null
                    && IsPopupScreen(pm.currentMainLoop))
                {
                    var inv = PendingPopup;
                    bool fresh = (DateTime.Now - inv.ReceivedAt).TotalSeconds < 4.0;
                    if (!inv.DetailsLoaded && fresh && inv.DetailsFailed && inv.RetryCount < 3 && inv.Session != null)
                    {
                        inv.RetryCount++;
                        inv.DetailsFailed = false;
                        _ = ResolveAsync(inv.Session, inv);
                    }
                    else if (!inv.DetailsLoaded && fresh && !inv.DetailsFailed)
                    {
                        // 正在解析房间信息，稍等
                    }
                    else
                    {
                        PendingPopup = null;
                        pm.ShowDialog(new SteamInviteDialog(pm, inv));
                    }
                }
                if (ChatQueue.Count > 0 && pm != null && pm.currentMainLoop is RainWorldGame
                    && pm.upcomingProcess == null)
                {
                    var remain = new System.Collections.Generic.List<SteamInvite>();
                    for (int i = 0; i < ChatQueue.Count; i++)
                    {
                        var ci = ChatQueue[i];
                        bool ciFresh = (DateTime.Now - ci.ReceivedAt).TotalSeconds < 4.0;
                        if (!ci.DetailsLoaded && ciFresh)
                        {
                            if (ci.DetailsFailed && ci.RetryCount < 3 && ci.Session != null)
                            {
                                ci.RetryCount++;
                                ci.DetailsFailed = false;
                                _ = ResolveAsync(ci.Session, ci);
                            }
                            remain.Add(ci);
                            continue;
                        }
                        string host = string.IsNullOrWhiteSpace(ci.HostName) ? "?" : ci.HostName;
                        string mode = string.IsNullOrWhiteSpace(ci.Mode) ? "?" : AndroidTranslations.T(ci.Mode);
                        string line = "【Steam邀请】" + ci.FriendName + " 邀请你加入 " + host + " 的 "
                            + mode + " " + (ci.DetailsLoaded ? ci.Players + "/" + ci.Capacity : "-/-");
                        try { ChatLogManager.LogSystemMessage(line, ChatLogManager.SystemMessageType.System); } catch { }
                    }
                    UnityEngine.Debug.Log("[SteamInvite] chat notify, remain=" + remain.Count);
                    ChatQueue.Clear();
                    ChatQueue.AddRange(remain);
                }
                if (PendingAccept != null && pm?.currentMainLoop is LobbySelectMenu menu)
                {
                    if (TryAccept(menu, PendingAccept)) PendingAccept = null;
                }
            }
            catch (Exception e) { Log.LogWarning("invite tick: " + e.GetType().Name + ": " + e.Message); }
        }

        /// <summary>点“确定/前往”：若已在大厅界面则直接尝试加入，否则切到大厅再试。</summary>
        internal static void RequestAccept(SteamInvite inv)
        {
            try
            {
                var pm = Custom.rainWorld?.processManager;
                if (pm == null) return;
                if (pm.currentMainLoop is LobbySelectMenu menu)
                {
                    if (!TryAccept(menu, inv)) PendingAccept = inv;
                    return;
                }
                PendingAccept = inv;
                pm.RequestMainProcessSwitch(RainMeadow.Ext_ProcessID.LobbySelectMenu);
            }
            catch (Exception e) { Log.LogWarning("invite accept: " + e.GetType().Name + ": " + e.Message); }
        }

        private static bool TryAccept(LobbySelectMenu menu, SteamInvite inv)
        {
            var session = menu.SteamSession;
            if (session == null || !session.IsConnected) return false;
            _ = AcceptAsync(menu, session, inv);
            return true;
        }

        private static async Task AcceptAsync(LobbySelectMenu menu, SteamLobbySession session, SteamInvite inv)
        {
            try
            {
                var info = await session.GetLobbyInfoAsync(inv.LobbyId, CancellationToken.None).ConfigureAwait(false);
                if (!info.HasValue) { menu.Notify("That room no longer exists."); return; }
                inv.DetailsLoaded = true;
                var s = info.Value;
                inv.HostName = s.Name; inv.Mode = s.Mode; inv.Players = s.Players;
                inv.Capacity = s.Capacity; inv.HasPassword = s.HasPassword;
                menu.JoinLobbyChecks(new ManagedSteamLobbyInfo(s));
            }
            catch (Exception e) { Log.LogWarning("invite accept async: " + e.GetType().Name + ": " + e.Message); }
        }

        /// <summary>点“拒绝”：如果输入框非空，则给邀请人发 Steam 聊天（带前缀）。</summary>
        internal static void Decline(SteamInvite inv, string? text, string mobilePrefix)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(text)) return;
                var session = LastSession;
                if (session == null || !session.IsConnected) return;
                session.SendFriendChat(inv.PatronId, mobilePrefix + text);
            }
            catch (Exception e) { Log.LogWarning("invite decline: " + e.GetType().Name + ": " + e.Message); }
        }
    }
}
#endif
