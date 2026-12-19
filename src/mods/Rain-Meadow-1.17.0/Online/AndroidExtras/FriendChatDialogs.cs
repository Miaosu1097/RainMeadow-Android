#if MEADOW_STEAM_PROBE
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Menu;
using RainMeadow.UI;
using RainMeadow.UI.Menus;
using SteamKit2;
using UnityEngine;

namespace RainMeadow
{
    /// <summary>好友消息全局调度：收消息 → 游戏内聊天提示 / 主界面弹窗。</summary>
    internal static class FriendChatService
    {
        internal static bool SuppressPopups;
        internal static ulong ChatOpenPeer;
        private static FriendChatMessage? pendingPopup;
        private static string pendingPopupName = "";
        private static bool hooked;
        private static readonly object QueueLock = new object();
        private static readonly List<FriendChatMessage> Queue = new List<FriendChatMessage>();

        internal static SteamLobbySession? Session()
        {
            try
            {
                var s = SteamLobbySession.Latest;
                if (s != null && s.IsConnected) return s;
                return ManagedSteamGameplay.CurrentSession ?? ManagedSteamGameplay.BrowserSession ?? SteamInviteService.LastSession;
            }
            catch { return null; }
        }

        internal static void RememberSession(SteamLobbySession? s)
        {
            // Latest 已是全局最新会话；此方法保留为回调里标记“已经来过消息”的钩子
            if (s != null) _ = s.IsConnected;
        }
        internal static bool PauseOpenedByFriend;
        private static float lastUiToggleAt = -10f;
        internal static void OpenFriendUI(ProcessManager pm, RainWorldGame? game)
        {
            try
            {
                if (pm == null) return;
                // 同一次触摸有时会同时产生 touch 与模拟鼠标事件，忽略 350ms 内的重复切换
                if (Time.unscaledTime - lastUiToggleAt < 0.35f) return;
                lastUiToggleAt = Time.unscaledTime;
                var cur = pm.dialog;
                if (cur is FriendListDialog || cur is FriendChatDialog || cur is SteamProfileDialog || cur is FriendRequestDialog) { CloseFriendUI(pm); return; }
                if (cur != null || pm.upcomingProcess != null) return;
                if (game != null && game.pauseMenu == null)
                {
                    try { game.pauseMenu = new PauseMenu(pm, game); PauseOpenedByFriend = true; }
                    catch { PauseOpenedByFriend = false; }
                }
                pm.ShowDialog(new FriendListDialog(pm));
            }
            catch { }
        }
        internal static void CloseFriendUI(ProcessManager pm)
        {
            try
            {
                var cur = pm?.dialog;
                if (cur is FriendListDialog || cur is FriendChatDialog || cur is SteamProfileDialog || cur is FriendRequestDialog)
                {
                    try { pm!.StopSideProcess(cur); } catch { }
                }
                if (PauseOpenedByFriend)
                {
                    PauseOpenedByFriend = false;
                    try
                    {
                        var g = pm?.currentMainLoop as RainWorldGame;
                        if (g?.pauseMenu != null)
                        {
                            try { g.pauseMenu.ShutDownProcess(); } catch { }
                            g.pauseMenu = null;
                        }
                    }
                    catch { }
                }
            }
            catch { }
        }

        internal static string NameOf(ulong peer, string fallback = "")
        {
            string n = "";
            try { n = Session()?.FriendPersonaName(new SteamID(peer)) ?? ""; } catch { }
            if (string.IsNullOrEmpty(n)) n = fallback;
            if (string.IsNullOrEmpty(n)) n = peer.ToString();
            return n;
        }

        private static void EnsureHooked()
        {
            if (hooked) return;
            hooked = true;
            FriendChatStore.Added += OnAdded;
        }

        private static void OnAdded(FriendChatMessage m)
        {
            if (m == null || m.Outgoing) return;
            lock (QueueLock) Queue.Add(m);
        }

        private static bool IsPopupScreen(MainLoopProcess? loop)
            => loop is Menu.MainMenu || loop is LobbySelectMenu || loop is LobbyCreateMenu
               || loop is StoryOnlineMenu || loop is ArenaOnlineLobbyMenu;

        internal static void Tick(ProcessManager? pm)
        {
            EnsureHooked();
            bool popupOn = true, gameOn = true, enabled = true;
            try
            {
                var o = RainMeadow.rainMeadowOptions;
                if (o != null) { enabled = o.FriendChatEnabled.Value; popupOn = o.FriendChatPopup.Value; gameOn = o.FriendChatGameNotify.Value; FriendChatStore.HistoryEnabled = o.FriendChatHistory.Value; FriendChatStore.CacheEnabled = o.FriendChatCache.Value; }
                if (o != null && !o.FriendChatCache.Value) FriendChatStore.ClearCache();
            }
            catch { }
            if (!FriendChatStore.HistoryEnabled)
            {
                try { string fp = System.IO.Path.Combine(Application.persistentDataPath, "friend_chat.json"); if (System.IO.File.Exists(fp)) System.IO.File.Delete(fp); } catch { }
            }
            if (!enabled) { lock (QueueLock) Queue.Clear(); pendingPopup = null; }
            List<FriendChatMessage> batch = null;
            lock (QueueLock)
            {
                if (Queue.Count > 0) { batch = new List<FriendChatMessage>(Queue); Queue.Clear(); }
            }
            bool inGame = false;
            try { inGame = pm != null && pm.currentMainLoop is RainWorldGame; } catch { }
            if (batch != null)
            {
                foreach (var m in batch)
                {
                    ulong peer = (ulong)m.Peer;
                    if (ChatOpenPeer == peer) { FriendChatStore.MarkRead(peer); continue; }
                    string name = NameOf(peer);
                    if (inGame && gameOn && enabled)
                    {
                        try { ChatLogManager.LogSystemMessage("【" + name + "】" + m.Text, ChatLogManager.SystemMessageType.System); } catch { }
                    }
                    else if (!SuppressPopups && popupOn && enabled)
                    {
                        pendingPopup = m;
                        pendingPopupName = name;
                    }
                }
            }
            if (enabled && inGame && pm != null && pm.upcomingProcess == null)
            {
                try
                {
                    var o2 = RainMeadow.rainMeadowOptions;
                    if (o2 != null && Input.GetKeyDown(o2.FriendChatKey.Value))
                        OpenFriendUI(pm, pm.currentMainLoop as RainWorldGame);
                }
                catch { }
            }
            if (pendingPopup != null)
            {
                if (SuppressPopups) { pendingPopup = null; }
                else if (pm != null && pm.dialog == null && pm.upcomingProcess == null && IsPopupScreen(pm.currentMainLoop))
                {
                    var m = pendingPopup;
                    string name = pendingPopupName;
                    pendingPopup = null;
                    pm.ShowDialog(new FriendMessageNotifyDialog(pm, (ulong)m.Peer, name, m.Text));
                }
            }
        }
    }

    /// <summary>主界面新消息通知弹窗：回复 / 本次忽略 / 不再提示。</summary>
    internal sealed class FriendMessageNotifyDialog : Dialog
    {
        private static readonly Color CWhite = new Color(0.95f, 0.95f, 0.95f);
        private static readonly Color CGreen = new Color(0.45f, 0.95f, 0.45f);
        private readonly ulong peer;
        private readonly string peerName;

        internal FriendMessageNotifyDialog(ProcessManager manager, ulong peer, string peerName, string text)
            : base("", new Vector2(620f, 320f), manager)
        {
            this.peer = peer;
            this.peerName = peerName;
            AddCentered(Translate("Message notification"), 272f, true, CWhite);
            AddCentered(peerName + " " + Translate("sent you a message"), 222f, false, CGreen);
            if (text.Length > 34) text = text.Substring(0, 34) + "…";
            AddCentered(text, 170f, false, CWhite);
            AddButton(Translate("Reply"), "REPLY", 40f, 60f, 150f);
            AddButton(Translate("Ignore"), "IGNORE", 235f, 60f, 150f);
            AddButton(Translate("Don't show again"), "MUTE", 430f, 60f, 150f);
        }

        private void AddCentered(string text, float y, bool big, Color color)
        {
            var label = new MenuLabel(this, dialogPage, text, pos + new Vector2(size.x / 2f, y), Vector2.zero, big);
            label.label.color = color;
            dialogPage.subObjects.Add(label);
        }

        private void AddButton(string text, string signal, float x, float y, float width)
        {
            var button = new SimpleButton(this, dialogPage, text, signal, pos + new Vector2(x, y), new Vector2(width, 34f));
            dialogPage.subObjects.Add(button);
            dialogPage.selectables.Add(button);
        }

        public override void Singal(MenuObject sender, string message)
        {
            if (message == "REPLY")
            {
                try { manager.StopSideProcess(this); } catch { }
                try { manager.ShowDialog(new FriendChatDialog(manager, peer, peerName)); } catch { }
                return;
            }
            if (message == "MUTE") FriendChatService.SuppressPopups = true;
            if (message == "IGNORE" || message == "MUTE" || message == "CLOSE")
            {
                try { manager.StopSideProcess(this); } catch { }
            }
        }
    }

    /// <summary>好友消息悬浮窗：列出在线好友（并集表），未读置顶黄色 + 数量，可滚动；游戏内每行多一个邀请按钮。</summary>
    internal sealed class FriendListDialog : Dialog
    {
        private string lastSig = "";
        private float lastSigAt = -10f;
        private static readonly Color ColTitle = new Color(0.96f, 0.96f, 0.99f);
        private static readonly Color ColCount = new Color(0.42f, 0.86f, 0.45f);
        private static readonly Color ColWhite = new Color(0.96f, 0.96f, 0.99f);
        private static readonly Color ColYellow = new Color(1f, 0.90f, 0.35f);
        private static readonly Color ColDim = new Color(0.62f, 0.62f, 0.68f);
        private static readonly Color ColHint = new Color(0.70f, 0.70f, 0.76f);
        private static readonly Color ColGreen = new Color(0.42f, 0.86f, 0.45f);
        private static readonly Color ColCyan = new Color(0.42f, 0.86f, 0.88f);
        private static readonly Color ColRed = new Color(0.95f, 0.42f, 0.42f);

        private float refreshDeadline;
        private int shownSec = -1;
        private const float W = 860f;
        private const float H = 560f;
        private const float PadX = 28f;
        private const float PadY = 24f;
        private const float RowH = 38f;
        private const float ButtonW = 92f;
        private const float ButtonH = 26f;

        private readonly SteamLobbySession? session;
        private readonly bool inGame;
        private readonly ulong roomId;
        private readonly HashSet<ulong> invitedIds = new HashSet<ulong>();

        private readonly List<SteamLobbySession.SteamFriendInfo> friendList = new List<SteamLobbySession.SteamFriendInfo>();
        private readonly List<(MenuLabel name, MenuLabel unread, MenuLabel state, MenuLabel last, SimpleButton? chat, SimpleButton? invite, FSprite sep)> rows
            = new List<(MenuLabel, MenuLabel, MenuLabel, MenuLabel, SimpleButton?, SimpleButton?, FSprite)>();

        private MenuLabel? countLabel;
        private MenuLabel? hintLabel;
        private SimpleButton? reqButton;
        private int lastReqCount = -1;
        private float listTop, listBottom;
        private int visibleRows = 1;
        private int scrollIndex;
        private float rowStartY;
        private bool pageDirty = true;
        private volatile bool refreshing;
        private volatile bool refreshDone;
        private string statusText = "";
        private float dragAccum;
        private static bool wheelAxisOk = true;

        internal FriendListDialog(ProcessManager manager)
            : base("", new Vector2(W, H), manager)
        {
            try { inGame = manager.currentMainLoop is RainWorldGame; } catch { }
            session = FriendChatService.Session();
            try { if (inGame) roomId = ManagedSteamGameplay.CurrentRoomId; } catch { roomId = 0; }

            float top = pos.y + size.y - PadY;
            var title = NewLabel(Translate("Friend messages"), 1.85f, ColTitle);
            title.label.alignment = FLabelAlignment.Center;
            title.label.anchorX = 0.5f;
            float th = title.label.textRect.height * title.label.scale;
            title.pos = new Vector2(pos.x + size.x / 2f, top - th / 2f);
            dialogPage.subObjects.Add(title);
            top -= th + 12f;

            countLabel = NewLabel(Translate("Loading..."), 1.2f, ColCount);
            countLabel.label.alignment = FLabelAlignment.Center;
            countLabel.label.anchorX = 0.5f;
            float ch = countLabel.label.textRect.height * countLabel.label.scale;
            countLabel.pos = new Vector2(pos.x + size.x / 2f, top - ch / 2f);
            dialogPage.subObjects.Add(countLabel);
            top -= ch + 10f;

            hintLabel = NewLabel("", 0.95f, ColHint);
            hintLabel.label.alignment = FLabelAlignment.Center;
            hintLabel.label.anchorX = 0.5f;
            float hh = Mathf.Max(20f, hintLabel.label.textRect.height * hintLabel.label.scale);
            hintLabel.pos = new Vector2(pos.x + size.x / 2f, top - hh / 2f);
            dialogPage.subObjects.Add(hintLabel);
            top -= hh + 14f;

            var line = new FSprite("pixel", true);
            line.color = new Color(0.72f, 0.72f, 0.78f);
            line.alpha = 0.5f;
            line.scaleX = size.x - PadX * 2f;
            line.scaleY = 2f;
            line.SetPosition(new Vector2(pos.x + size.x / 2f, top));
            (dialogPage as MenuObject).Container.AddChild(line);
            top -= 14f;

            listTop = top;
            listBottom = pos.y + PadY + 52f;
            float listH = Mathf.Max(RowH, listTop - listBottom);
            visibleRows = Mathf.Max(1, Mathf.FloorToInt(listH / RowH));
            rowStartY = listTop - RowH / 2f - 2f;

            var refreshPos = new Vector2(pos.x + PadX, pos.y + PadY + 2f);
            var refreshButton = new SimpleButton(this, dialogPage, Translate("Refresh"),
                "FCL_REFRESH", refreshPos, new Vector2(150f, 30f));
            refreshButton.lastPos = refreshPos;
            dialogPage.subObjects.Add(refreshButton);
            var closePos = new Vector2(pos.x + size.x - PadX - 150f, pos.y + PadY + 2f);
            var closeButton = new SimpleButton(this, dialogPage, Translate("Close"),
                "FCL_CLOSE", closePos, new Vector2(150f, 30f));
            closeButton.lastPos = closePos;
            dialogPage.subObjects.Add(closeButton);
            var reqPos = new Vector2(pos.x + size.x / 2f - 95f, pos.y + PadY + 2f);
            reqButton = new SimpleButton(this, dialogPage, Translate("Friend requests"),
                "FCL_REQ", reqPos, new Vector2(190f, 30f));
            reqButton.lastPos = reqPos;
            reqButton.labelColor = new HSLColor(48f, 0.85f, 0.55f);
            dialogPage.subObjects.Add(reqButton);
            UpdateRequestButton(true);

            RebuildList();
            StartRefresh();
        }

        private void RebuildList()
        {
            friendList.Clear();
            try
            {
                if (session != null && session.IsConnected)
                    friendList.AddRange(session.GetFriendsUnion());
            }
            catch { }
            friendList.Sort((a, b) =>
            {
                // 排序：有未读优先 > 正在游玩雨世界 > 其他（离线靠后 > 按名字）
                int ua = FriendChatStore.GetUnread(a.Id), ub = FriendChatStore.GetUnread(b.Id);
                if (ua != ub) return ub.CompareTo(ua);
                bool wa = a.AppId == SteamLobbySession.RainWorldAppId, wb = b.AppId == SteamLobbySession.RainWorldAppId;
                if (wa != wb) return wa ? -1 : 1;
                bool oa = a.State == EPersonaState.Offline, ob = b.State == EPersonaState.Offline;
                if (oa != ob) return oa ? 1 : -1;
                return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            pageDirty = true;
        }

        private float lastRefreshAt = -10f;
        private static float lastNetRefreshAt = -100f;
        private void StartRefresh()
        {
            if (refreshing) return;
            if (Time.realtimeSinceStartup - lastRefreshAt < 1.2f) return;
            lastRefreshAt = Time.realtimeSinceStartup;
            if (Time.realtimeSinceStartup - lastNetRefreshAt < 5f)
            {
                // 刚刷新过：直接用缓存重建，并给出提示（不轰炸 Steam）
                RebuildList();
                statusText = Translate("Just refreshed. Please wait a moment.");
                shownSec = -1;
                pageDirty = true;
                return;
            }
            lastNetRefreshAt = Time.realtimeSinceStartup;
            if (session == null)
            {
                statusText = Translate("Steam is not signed in.");
                pageDirty = true;
                RebuildList();
                return;
            }
            refreshing = true;
            refreshDone = false;
            statusText = Translate("Refreshing...");
            shownSec = -1;
            refreshDeadline = Time.realtimeSinceStartup + 3.5f;
            pageDirty = true;
            _ = DoRefreshAsync(session);
        }

        private async Task DoRefreshAsync(SteamLobbySession s)
        {
            try
            {
                using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(6f)))
                    await s.RefreshFriendStatesAsync(cts.Token, true, 3f).ConfigureAwait(false);
            }
            catch { }
            refreshDone = true;
        }

        private void ClearRows()
        {
            foreach (var r in rows)
            {
                RemoveNode(r.name); RemoveNode(r.unread); RemoveNode(r.state); RemoveNode(r.last);
                if (r.chat != null) RemoveNode(r.chat);
                if (r.invite != null) RemoveNode(r.invite);
                try { r.sep.RemoveFromContainer(); } catch { }
            }
            rows.Clear();
        }

        private void RemoveNode(MenuObject o)
        {
            try
            {
                dialogPage.subObjects.Remove(o);
                if (o is SelectableMenuObject sel) { try { dialogPage.selectables.Remove(sel); } catch { } }
                o.RemoveSprites();
            }
            catch { }
        }

        private void BuildPage()
        {
            ClearRows();
            int totalUnread = FriendChatStore.TotalUnread;
            if (countLabel != null)
            {
                countLabel.label.text = (friendList.Count == 0 ? Translate("No friends") : Translate("Friends") + " " + friendList.Count)
                    + "  ┃  " + Translate("Unread") + " " + totalUnread;
            }
            if (hintLabel != null) hintLabel.label.text = statusText;

            int max = Mathf.Max(0, friendList.Count - visibleRows);
            scrollIndex = Mathf.Clamp(scrollIndex, 0, max);

            float left = pos.x + PadX;
            float width = size.x - PadX * 2f;
            for (int i = 0; i < visibleRows; i++)
            {
                int idx = scrollIndex + i;
                if (idx >= friendList.Count) break;
                var f = friendList[idx];
                float y = rowStartY - i * RowH;
                int unread = FriendChatStore.GetUnread(f.Id);
                bool offline = f.State == EPersonaState.Offline;
                Color nameCol = unread > 0 ? ColYellow : (offline ? ColDim : ColWhite);

                var name = NewLabel(f.Name, 1.02f, nameCol);
                Setup(name, new Vector2(left + 4f, y));
                dialogPage.subObjects.Add(name);

                var unreadLab = NewLabel(unread > 0 ? "×" + unread : "", 1.02f, ColYellow);
                Setup(unreadLab, new Vector2(left + 190f, y));
                dialogPage.subObjects.Add(unreadLab);

                string stateText; Color stateCol;
                if (unread > 0) { stateText = Translate("Unread"); stateCol = ColYellow; }
                else if (f.AppId == SteamLobbySession.RainWorldAppId) { stateText = Translate("In Rain World"); stateCol = ColCyan; }
                else if (offline) { stateText = Translate("Offline"); stateCol = ColDim; }
                else
                {
                    switch (f.State)
                    {
                        case EPersonaState.Away: stateText = Translate("Away"); stateCol = ColRed; break;
                        case EPersonaState.Snooze: stateText = Translate("Snooze"); stateCol = ColCyan; break;
                        case EPersonaState.Busy: stateText = Translate("Busy"); stateCol = ColYellow; break;
                        default: stateText = Translate("Online"); stateCol = ColGreen; break;
                    }
                }
                var state = NewLabel(stateText, 0.96f, stateCol);
                Setup(state, new Vector2(left + 250f, y));
                dialogPage.subObjects.Add(state);

                string lastText = "";
                try
                {
                    var msgs = FriendChatStore.GetMessages(f.Id);
                    if (msgs.Count > 0)
                    {
                        var lm = msgs[msgs.Count - 1];
                        string body0 = lm.Text ?? "";
                        if (body0.Length > 8) body0 = body0.Substring(0, 8) + "…";
                        lastText = (lm.Outgoing ? Translate("FriendChatSelf") + ": " : "") + body0 + " · " + Ago(lm.TimeMs);
                    }
                }
                catch { }
                var lastLab = NewLabel(lastText, 0.88f, ColHint);
                Setup(lastLab, new Vector2(left + 410f, y));
                dialogPage.subObjects.Add(lastLab);

                float chatX = left + width - ButtonW - 4f;
                var chatPos = new Vector2(chatX, y - ButtonH / 2f);
                var chatBtn = new SimpleButton(this, dialogPage, Translate("Chat"),
                    "FCL_CHAT_" + idx, chatPos, new Vector2(ButtonW, ButtonH));
                chatBtn.lastPos = chatPos;
                dialogPage.subObjects.Add(chatBtn);

                SimpleButton? invBtn = null;
                if (inGame && roomId != 0)
                {
                    bool invited = invitedIds.Contains(f.Id);
                    var invPos = new Vector2(chatX - ButtonW - 8f, y - ButtonH / 2f);
                    invBtn = new SimpleButton(this, dialogPage, Translate(invited ? "Invited" : "Invite"),
                        "FCL_INV_" + idx, invPos, new Vector2(ButtonW, ButtonH));
                    invBtn.lastPos = invPos;
                    if (invited) invBtn.labelColor = new HSLColor(0f, 0f, 0.45f);
                    dialogPage.subObjects.Add(invBtn);
                }

                var sep = new FSprite("pixel", true);
                sep.color = new Color(0.55f, 0.55f, 0.62f);
                sep.alpha = 0.22f;
                sep.scaleX = width - 8f;
                sep.scaleY = 1f;
                sep.SetPosition(new Vector2(pos.x + size.x / 2f, y - RowH / 2f + 1f));
                (dialogPage as MenuObject).Container.AddChild(sep);

                rows.Add((name, unreadLab, state, lastLab, chatBtn, invBtn, sep));
            }
            if (hintLabel != null && string.IsNullOrEmpty(statusText) && friendList.Count > visibleRows)
                hintLabel.label.text = (scrollIndex + 1) + "-" + Mathf.Min(scrollIndex + visibleRows, friendList.Count) + " / " + friendList.Count;
            if (friendList.Count == 0 && hintLabel != null && string.IsNullOrEmpty(statusText))
                hintLabel.label.text = Translate("No friends online");
        }

        private void Setup(MenuLabel label, Vector2 p)
        {
            label.label.alignment = FLabelAlignment.Left;
            label.label.anchorX = 0f;
            label.label.anchorY = 0.5f;
            label.pos = p;
            label.lastPos = p;
        }

        private string Ago(long timeMs)
        {
            var d = DateTimeOffset.UtcNow - DateTimeOffset.FromUnixTimeMilliseconds(timeMs);
            if (d.TotalSeconds < 60) return Translate("just now");
            if (d.TotalMinutes < 60) return string.Format(Translate("{0} minutes ago"), (int)d.TotalMinutes);
            if (d.TotalHours < 24) return string.Format(Translate("{0} hours ago"), (int)d.TotalHours);
            return string.Format(Translate("{0} days ago"), (int)d.TotalDays);
        }

        private MenuLabel NewLabel(string text, float scale, Color color)
        {
            var label = new MenuLabel(this, dialogPage, text ?? "", Vector2.zero, new Vector2(0f, 0f), false, null);
            label.label.scale = scale;
            label.label.color = color;
            label.label.anchorX = 0f;
            label.label.anchorY = 0.5f;
            return label;
        }

        public override void Update()
        {
            PeDialogTouch.Tick(this, dialogPage);
            if (manager.currentMainLoop is RainWorldGame)
            {
                if (Input.GetKeyDown(KeyCode.Escape)) { FriendChatService.CloseFriendUI(manager); return; }
                mouseDown = Input.GetMouseButton(0);
                lastMouseDown = mouseDown;
                holdButton = false;
                lastHoldButton = false;
            }
            base.Update();
            if (manager.currentMainLoop is RainWorldGame)
            {
                mouseDown = false;
                lastMouseDown = true;
                holdButton = false;
                lastHoldButton = false;
            }
            try
            {
                UpdateRequestButton(false);
                if (refreshing && hintLabel != null)
                {
                    int remain = Mathf.Max(0, Mathf.CeilToInt(refreshDeadline - Time.realtimeSinceStartup));
                    if (remain != shownSec)
                    {
                        shownSec = remain;
                        hintLabel.label.text = Translate("Refreshing...") + " " + remain + "s";
                    }
                }
                if (refreshDone)
                {
                    refreshDone = false;
                    refreshing = false;
                    statusText = "";
                    RebuildList();
                }
                else if (refreshing && Time.realtimeSinceStartup > refreshDeadline + 1.5f)
                {
                    // 看门狗：避免刷新状态卡死导致之后按刷新键没反应
                    refreshing = false;
                    statusText = "";
                    RebuildList();
                }
                if (pageDirty) { pageDirty = false; BuildPage(); }

                if (friendList.Count <= visibleRows) return;
                float step = 0f;
                if (Input.touchCount > 0)
                {
                    var t = Input.GetTouch(0);
                    if (t.phase == TouchPhase.Moved) dragAccum += t.deltaPosition.y;
                    else if (t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled) dragAccum = 0f;
                    if (Mathf.Abs(dragAccum) > 48f) { step += dragAccum > 0 ? 1 : -1; dragAccum = 0f; }
                }
                if (wheelAxisOk)
                {
                    try
                    {
                        float wheel = Input.GetAxis("Mouse ScrollWheel");
                        if (Mathf.Abs(wheel) > 0.001f) step -= wheel > 0 ? 1 : -1;
                    }
                    catch { wheelAxisOk = false; }
                }
                if (Input.GetKeyDown(KeyCode.UpArrow)) step -= 1;
                if (Input.GetKeyDown(KeyCode.DownArrow)) step += 1;
                if (step != 0f)
                {
                    int max = Mathf.Max(0, friendList.Count - visibleRows);
                    int next = Mathf.Clamp(scrollIndex + (step > 0 ? 1 : -1), 0, max);
                    if (next != scrollIndex) { scrollIndex = next; BuildPage(); }
                }
            }
            catch { }
        }

        private void UpdateRequestButton(bool force)
        {
            if (reqButton == null) return;
            int pc = FriendRequestStore.PendingCount;
            if (!force && pc == lastReqCount) return;
            lastReqCount = pc;
            reqButton.menuLabel.label.text = Translate("Friend requests") + (pc > 0 ? " (" + pc + ")" : "");
            reqButton.labelColor = pc > 0 ? new HSLColor(48f, 0.90f, 0.55f) : new HSLColor(0f, 0f, 0.55f);
        }

        public override void Singal(MenuObject sender, string message)
        {
            if (message == lastSig && Time.unscaledTime - lastSigAt < 0.25f) return;
            lastSig = message; lastSigAt = Time.unscaledTime;
            if (message == "FCL_REFRESH") { StartRefresh(); return; }
            if (message == "FCL_REQ")
            {
                try { manager.StopSideProcess(this); } catch { }
                try { manager.ShowDialog(new FriendRequestDialog(manager)); } catch { }
                return;
            }
            if (message == "FCL_CLOSE")
            {
                FriendChatService.CloseFriendUI(manager);
                return;
            }
            if (message.StartsWith("FCL_CHAT_", StringComparison.Ordinal))
            {
                int idx;
                if (int.TryParse(message.Substring("FCL_CHAT_".Length), out idx) && idx >= 0 && idx < friendList.Count)
                {
                    var f = friendList[idx];
                    try { manager.StopSideProcess(this); } catch { }
                    try { manager.ShowDialog(new FriendChatDialog(manager, f.Id, f.Name)); } catch { }
                }
                return;
            }
            if (message.StartsWith("FCL_INV_", StringComparison.Ordinal))
            {
                int idx;
                if (int.TryParse(message.Substring("FCL_INV_".Length), out idx) && idx >= 0 && idx < friendList.Count
                    && session != null && roomId != 0)
                {
                    var f = friendList[idx];
                    bool ok = false;
                    try { ok = session.InviteToLobby(roomId, f.Id); } catch { }
                    invitedIds.Add(f.Id);
                    statusText = ok ? Translate("Invite sent") + ": " + f.Name : Translate("Invite failed");
                    if (hintLabel != null) hintLabel.label.text = statusText;
                    BuildPage();
                }
                return;
            }
            base.Singal(sender, message);
        }
    }

    /// <summary>会话页：历史消息（可滚动）+ 纯文本输入回复 + 刷新/关闭。</summary>
    internal sealed class FriendChatDialog : Dialog
    {
        private string lastSig = "";
        private float lastSigAt = -10f;
        private static readonly Color ColTitle = new Color(0.96f, 0.96f, 0.99f);
        private static readonly Color ColWhite = new Color(0.95f, 0.95f, 0.95f);
        private static readonly Color ColCyan = new Color(0.42f, 0.86f, 0.88f);
        private static readonly Color ColYellow = new Color(1f, 0.90f, 0.35f);
        private static readonly Color ColHint = new Color(0.70f, 0.70f, 0.76f);
        private static readonly Color ColGreen = new Color(0.42f, 0.86f, 0.45f);
        private static readonly Color ColRed = new Color(0.95f, 0.42f, 0.42f);

        private const float W = 860f;
        private const float H = 620f;
        private const float PadX = 28f;
        private const float PadY = 16f;
        private const float RowH = 32f;
        private const float MsgScale = 1.0f;

        private sealed class Seg
        {
            internal string Text = "";
            internal Color Color;
            internal Seg(string t, Color c) { Text = t; Color = c; }
        }

        private readonly ulong peer;
        private readonly string peerName;
        private readonly SteamLobbySession? session;
        private readonly List<List<Seg>> lines = new List<List<Seg>>();
        private readonly List<MenuLabel> rowLabels = new List<MenuLabel>();
        private int scrollIndex;
        private int visibleRows = 1;
        private float rowStartY;
        private bool pageDirty = true;
        private string reply = "";
        private string statusText = "";
        private AndroidTextEditor? editor;
        private float chatRefreshDeadline;
        private int ticks;
        private int lastMsgCount = -1;
        private MenuLabel? replyLabel;
        private MenuLabel? peerStatusLabel;
        private MenuLabel? hintLabel;
        private float dragAccum;
        private static bool wheelAxisOk = true;
        private string lastPeerStatus = "";
        private SimpleButton? sendButton;
        private static bool DirectSendEnabled
        {
            get { try { return RainMeadow.rainMeadowOptions?.FriendChatDirectSend?.Value ?? false; } catch { return false; } }
        }

        internal FriendChatDialog(ProcessManager manager, ulong peer, string peerName)
            : base("", new Vector2(W, H), manager)
        {
            this.peer = peer;
            this.peerName = string.IsNullOrEmpty(peerName) ? FriendChatService.NameOf(peer) : peerName;
            session = FriendChatService.Session();
            FriendChatService.ChatOpenPeer = peer;
            FriendChatStore.MarkRead(peer);

            float top = pos.y + size.y - PadY;
            var title = NewLabel(string.Format(Translate("Chat with {0}"), this.peerName), 1.5f, ColTitle);
            title.label.alignment = FLabelAlignment.Center;
            title.label.anchorX = 0.5f;
            float th = title.label.textRect.height * title.label.scale;
            title.pos = new Vector2(pos.x + size.x / 2f, top - th / 2f);
            dialogPage.subObjects.Add(title);
            top -= th + 2f;

            peerStatusLabel = NewLabel("", 1.0f, ColHint);
            peerStatusLabel.label.alignment = FLabelAlignment.Center;
            peerStatusLabel.label.anchorX = 0.5f;
            float sh = Mathf.Max(22f, peerStatusLabel.label.textRect.height * peerStatusLabel.label.scale);
            peerStatusLabel.pos = new Vector2(pos.x + size.x / 2f, top - sh / 2f);
            dialogPage.subObjects.Add(peerStatusLabel);
            top -= sh + 4f;

            hintLabel = NewLabel("", 0.92f, ColHint);
            hintLabel.label.alignment = FLabelAlignment.Center;
            hintLabel.label.anchorX = 0.5f;
            float hh = Mathf.Max(18f, hintLabel.label.textRect.height * hintLabel.label.scale);
            hintLabel.pos = new Vector2(pos.x + size.x / 2f, top - hh / 2f);
            dialogPage.subObjects.Add(hintLabel);
            top -= hh + 8f;

            var line = new FSprite("pixel", true);
            line.color = new Color(0.72f, 0.72f, 0.78f);
            line.alpha = 0.5f;
            line.scaleX = size.x - PadX * 2f;
            line.scaleY = 2f;
            line.SetPosition(new Vector2(pos.x + size.x / 2f, top));
            (dialogPage as MenuObject).Container.AddChild(line);
            top -= 12f;

            float btnY = pos.y + PadY + 2f;
            float btnW = 140f;
            float gap = (size.x - PadX * 2f - btnW * 4f) / 3f;
            AddButton(Translate("Type reply…"), "FCD_TYPE", PadX, btnY, btnW);
            sendButton = AddButton(Translate("Send"), "FCD_SEND", PadX + (btnW + gap), btnY, btnW);
            if (sendButton != null) sendButton.buttonBehav.greyedOut = DirectSendEnabled;
            AddButton(Translate("Refresh"), "FCD_REFRESH", PadX + (btnW + gap) * 2f, btnY, btnW);
            AddButton(Translate("Back"), "FCD_CLOSE", PadX + (btnW + gap) * 3f, btnY, btnW);

            replyLabel = NewLabel("", MsgScale, ColHint);
            replyLabel.label.anchorX = 0f;
            replyLabel.pos = new Vector2(pos.x + PadX + 4f, btnY + 52f);
            replyLabel.lastPos = replyLabel.pos;
            dialogPage.subObjects.Add(replyLabel);
            UpdateReplyLabel();

            float listTop = top;
            float listBottom = btnY + 64f;
            float listH = Mathf.Max(RowH, listTop - listBottom);
            visibleRows = Mathf.Max(1, Mathf.FloorToInt(listH / RowH));
            rowStartY = listTop - RowH / 2f;

            UpdatePeerStatus();
            RequestHistory();
            RebuildLines();
        }

        private void UpdateReplyLabel()
        {
            if (replyLabel == null) return;
            if (string.IsNullOrEmpty(reply))
            {
                replyLabel.text = Translate("FriendChatPreviewHint");
                replyLabel.label.color = ColHint;
            }
            else
            {
                replyLabel.text = reply;
                replyLabel.label.color = ColWhite;
            }
        }

        private void UpdatePeerStatus()
        {
            if (peerStatusLabel == null) return;
            string text = Translate("Offline");
            Color col = ColHint;
            try
            {
                if (session != null && session.IsConnected)
                {
                    foreach (var f in session.GetFriendsUnion())
                    {
                        if (f.Id != peer) continue;
                        if (f.AppId == SteamLobbySession.RainWorldAppId) { text = Translate("In Rain World"); col = ColCyan; }
                        else if (f.State == EPersonaState.Offline) { text = Translate("Offline"); col = ColHint; }
                        else if (f.State == EPersonaState.Away) { text = Translate("Away"); col = ColRed; }
                        else if (f.State == EPersonaState.Snooze) { text = Translate("Snooze"); col = ColCyan; }
                        else if (f.State == EPersonaState.Busy) { text = Translate("Busy"); col = ColYellow; }
                        else { text = Translate("Online"); col = ColGreen; }
                        break;
                    }
                }
            }
            catch { }
            lastPeerStatus = text;
            peerStatusLabel.text = text;
            peerStatusLabel.label.color = col;
        }

        private void RequestHistory()
        {
            try { session?.RequestFriendMessageHistory(peer); } catch { }
        }

        private string Ago(long timeMs)
        {
            var d = DateTimeOffset.UtcNow - DateTimeOffset.FromUnixTimeMilliseconds(timeMs);
            if (d.TotalSeconds < 60) return Translate("just now");
            if (d.TotalMinutes < 60) return string.Format(Translate("{0} minutes ago"), (int)d.TotalMinutes);
            if (d.TotalHours < 24) return string.Format(Translate("{0} hours ago"), (int)d.TotalHours);
            return string.Format(Translate("{0} days ago"), (int)d.TotalDays);
        }

        private void RebuildLines()
        {
            lines.Clear();
            var msgs = FriendChatStore.GetMessages(peer);
            foreach (var m in msgs)
            {
                long ts = m.TimeMs;
                string time;
                try { time = DateTimeOffset.FromUnixTimeMilliseconds(ts).ToLocalTime().ToString("MM-dd HH:mm"); }
                catch { time = "--:--"; }
                string agoStr = " (" + Ago(ts) + ")";
                string body = (m.Text ?? "").Trim();
                bool invitedGame = body.Equals("invited you to play a game!", StringComparison.OrdinalIgnoreCase)
                                   || body.Equals("invited you to play a game", StringComparison.OrdinalIgnoreCase);
                if (invitedGame) body = Translate("FriendChatInvitedGame");
                bool outgoing = m.Outgoing;
                Color mainCol = outgoing ? ColCyan : ColWhite;
                const int perLine = 28;
                int idx = 0;
                bool first = true;
                do
                {
                    int take = Math.Min(perLine, body.Length - idx);
                    string part = body.Substring(idx, take);
                    var segs = new List<Seg>();
                    if (first)
                    {
                        if (invitedGame)
                        {
                            segs.Add(new Seg("[" + time + "]" + agoStr + " " + peerName + ": " + part, ColYellow));
                        }
                        else
                        {
                            segs.Add(new Seg("[" + time + "]", ColYellow));
                            segs.Add(new Seg(agoStr, ColYellow));
                            segs.Add(new Seg(" " + (outgoing ? Translate("FriendChatSelf") : peerName) + ": ", mainCol));
                            segs.Add(new Seg(part, mainCol));
                        }
                    }
                    else
                    {
                        segs.Add(new Seg("    " + part, mainCol));
                    }
                    lines.Add(segs);
                    first = false;
                    idx += Math.Max(1, take);
                } while (idx < body.Length);
            }
            if (lines.Count == 0)
            {
                var empty = new List<Seg>();
                empty.Add(new Seg(Translate("(No messages)"), ColHint));
                lines.Add(empty);
            }
            scrollIndex = Mathf.Max(0, lines.Count - visibleRows);
            pageDirty = true;
        }

        private void ClearRows()
        {
            foreach (var l in rowLabels)
            {
                try
                {
                    dialogPage.subObjects.Remove(l);
                    l.RemoveSprites();
                }
                catch { }
            }
            rowLabels.Clear();
        }

        private void BuildPage()
        {
            ClearRows();
            int max = Mathf.Max(0, lines.Count - visibleRows);
            scrollIndex = Mathf.Clamp(scrollIndex, 0, max);
            float left = pos.x + PadX + 4f;
            for (int i = 0; i < visibleRows; i++)
            {
                int idx = scrollIndex + i;
                if (idx >= lines.Count) break;
                float y = rowStartY - i * RowH;
                float x = left;
                foreach (var seg in lines[idx])
                {
                    var label = NewLabel(seg.Text, MsgScale, seg.Color);
                    label.label.alignment = FLabelAlignment.Left;
                    label.label.anchorX = 0f;
                    label.label.anchorY = 0.5f;
                    label.pos = new Vector2(x, y);
                    label.lastPos = label.pos;
                    dialogPage.subObjects.Add(label);
                    rowLabels.Add(label);
                    x += label.label.textRect.width * MsgScale;
                }
            }
            if (hintLabel != null)
            {
                if (!string.IsNullOrEmpty(statusText)) hintLabel.label.text = statusText;
                else if (lines.Count > visibleRows)
                    hintLabel.label.text = (scrollIndex + 1) + "-" + Mathf.Min(scrollIndex + visibleRows, lines.Count) + " / " + lines.Count;
                else hintLabel.label.text = "";
            }
        }

        private MenuLabel NewLabel(string text, float scale, Color color)
        {
            var label = new MenuLabel(this, dialogPage, text ?? "", Vector2.zero, new Vector2(0f, 0f), false, null);
            label.label.scale = scale;
            label.label.color = color;
            label.label.anchorX = 0f;
            label.label.anchorY = 0.5f;
            return label;
        }

        private SimpleButton AddButton(string text, string signal, float x, float y, float width)
        {
            var pos0 = new Vector2(pos.x + x, y);
            var button = new SimpleButton(this, dialogPage, text, signal, pos0, new Vector2(width, 32f));
            button.lastPos = pos0;
            dialogPage.subObjects.Add(button);
            return button;
        }
        private void SendReplyText(string text)
        {
            if (string.IsNullOrEmpty(text)) { statusText = Translate("Message is empty"); pageDirty = true; return; }
            bool ok = false;
            try { ok = session != null && session.SendFriendChat(peer, text); } catch { }
            if (ok)
            {
                FriendChatStore.Add(peer, true, text);
                reply = "";
                UpdateReplyLabel();
                statusText = "";
                RebuildLines();
            }
            else
            {
                statusText = Translate("Send failed");
                pageDirty = true;
            }
        }

        public override void Update()
        {
            PeDialogTouch.Tick(this, dialogPage);
            base.Update();
            try
            {
                editor?.Update();
                if (sendButton != null)
                {
                    bool grey = DirectSendEnabled;
                    if (sendButton.buttonBehav.greyedOut != grey) sendButton.buttonBehav.greyedOut = grey;
                }
                if (chatRefreshDeadline > 0f)
                {
                    int remain = Mathf.Max(0, Mathf.CeilToInt(chatRefreshDeadline - Time.realtimeSinceStartup));
                    if (remain <= 0) { chatRefreshDeadline = 0f; statusText = ""; pageDirty = true; }
                    else { string st = Translate("Refreshing...") + " " + remain + "s"; if (statusText != st) { statusText = st; pageDirty = true; } }
                }
                if (++ticks % 30 == 0)
                {
                    int cnt = FriendChatStore.GetMessages(peer).Count;
                    if (cnt != lastMsgCount) { lastMsgCount = cnt; RebuildLines(); }
                }
                if (ticks % 120 == 0 && peerStatusLabel != null)
                {
                    string before = lastPeerStatus;
                    UpdatePeerStatus();
                    if (before == lastPeerStatus) { }
                }
                if (pageDirty) { pageDirty = false; BuildPage(); }
                if (lines.Count > visibleRows)
                {
                    float step = 0f;
                    if (Input.touchCount > 0)
                    {
                        var t = Input.GetTouch(0);
                        if (t.phase == TouchPhase.Moved) dragAccum += t.deltaPosition.y;
                        else if (t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled) dragAccum = 0f;
                        if (Mathf.Abs(dragAccum) > 48f) { step += dragAccum > 0 ? 1 : -1; dragAccum = 0f; }
                    }
                    if (wheelAxisOk)
                    {
                        try
                        {
                            float wheel = Input.GetAxis("Mouse ScrollWheel");
                            if (Mathf.Abs(wheel) > 0.001f) step -= wheel > 0 ? 1 : -1;
                        }
                        catch { wheelAxisOk = false; }
                    }
                    if (Input.GetKeyDown(KeyCode.UpArrow)) step -= 1;
                    if (Input.GetKeyDown(KeyCode.DownArrow)) step += 1;
                    if (step != 0f)
                    {
                        int max = Mathf.Max(0, lines.Count - visibleRows);
                        int next = Mathf.Clamp(scrollIndex + (step > 0 ? 1 : -1), 0, max);
                        if (next != scrollIndex) { scrollIndex = next; BuildPage(); }
                    }
                }
            }
            catch { }
        }

        public override void Singal(MenuObject sender, string message)
        {
            if (message == lastSig && Time.unscaledTime - lastSigAt < 0.25f) return;
            lastSig = message; lastSigAt = Time.unscaledTime;
            switch (message)
            {
                case "FCD_TYPE":
                    try
                    {
                        editor = AndroidTextEditor.TryOpen(Translate("Type reply…"), reply, false,
                            TouchScreenKeyboardType.Default, 0, text =>
                            {
                                editor = null;
                                string t = (text ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
                                if (DirectSendEnabled)
                                {
                                    if (!string.IsNullOrEmpty(t)) SendReplyText(t);
                                }
                                else
                                {
                                    reply = t;
                                    UpdateReplyLabel();
                                }
                            });
                    }
                    catch { }
                    return;
                case "FCD_SEND":
                    if (DirectSendEnabled) return;
                    SendReplyText(reply);
                    return;
                case "FCD_REFRESH":
                    RequestHistory();
                    RebuildLines();
                    statusText = Translate("Refreshing...");
                    chatRefreshDeadline = Time.realtimeSinceStartup + 2.5f;
                    pageDirty = true;
                    return;
                case "FCD_CLOSE":
                    try { editor?.Dispose(); editor = null; } catch { }
                    FriendChatService.ChatOpenPeer = 0;
                    try { manager.StopSideProcess(this); } catch { }
                    try { manager.ShowDialog(new FriendListDialog(manager)); } catch { }
                    return;
            }
            base.Singal(sender, message);
        }
    }
}

internal static class PeDialogTouch
{
    private static int? finger;
    private static Vector2 startPx;
    private static bool moved;
    private static Rect ToRect(SimpleButton o, Vector2 fallback)
    {
        Vector2 p = o.pos;
        Rect r = new Rect(p.x, p.y, o.size.x, o.size.y);
        if (r.Contains(fallback)) return r;
        try
        {
            Vector2 lp = o.lastPos;
            if (lp != p)
            {
                Rect r2 = new Rect(lp.x, lp.y, o.size.x, o.size.y);
                if (r2.Contains(fallback)) return r2;
            }
        }
        catch { }
        return r;
    }
    private static Vector2 lastFut;
    internal static void Tick(Dialog dlg, Page page)
    {
        try
        {
            if (!(dlg.manager.currentMainLoop is RainWorldGame)) { finger = null; return; }
            if (Input.touchCount == 0)
            {
                if (finger != null) { finger = null; if (!moved) Click(page, lastFut); }
                return;
            }
            Rect area = Screen.safeArea;
            if (area.width <= 1f || area.height <= 1f) area = new Rect(0f, 0f, Screen.width, Screen.height);
            bool found = false;
            for (int i = 0; i < Input.touchCount; i++)
            {
                Touch t = Input.GetTouch(i);
                var pos = new Vector2(
                    (t.position.x - area.xMin) * Futile.screen.pixelWidth / area.width,
                    (t.position.y - area.yMin) * Futile.screen.pixelHeight / area.height);
                if (finger == null && t.phase == TouchPhase.Began)
                {
                    finger = t.fingerId;
                    startPx = t.position;
                    lastFut = pos;
                    moved = false;
                    found = true;
                }
                else if (finger == t.fingerId)
                {
                    found = true;
                    lastFut = pos;
                    if (t.phase == TouchPhase.Moved && (t.position - startPx).sqrMagnitude > 18f * 18f) moved = true;
                    if (t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled)
                    {
                        finger = null;
                        if (t.phase == TouchPhase.Ended && !moved) Click(page, pos);
                    }
                }
            }
            if (finger != null && !found)
            {
                // 触摸帧丢失（没收到 Ended）：直接当作抬手
                finger = null;
                if (!moved) Click(page, lastFut);
            }
        }
        catch { }
    }
    private static void Click(Page page, Vector2 p)
    {
        if (page == null) return;
        for (int i = page.subObjects.Count - 1; i >= 0; i--)
        {
            var o = page.subObjects[i];
            if (o == null) continue;
            if (o is SimpleButton sb)
            {
                if (ToRect(sb, p).Contains(p)) { sb.Clicked(); return; }
            }
            else
            {
                // 嵌套容器里的按钮
                try
                {
                    if (o.subObjects != null)
                    {
                        for (int j = o.subObjects.Count - 1; j >= 0; j--)
                        {
                            var s = o.subObjects[j];
                            if (s is SimpleButton sb2 && ToRect(sb2, p).Contains(p)) { sb2.Clicked(); return; }
                        }
                    }
                }
                catch { }
            }
        }
    }
}
#endif
