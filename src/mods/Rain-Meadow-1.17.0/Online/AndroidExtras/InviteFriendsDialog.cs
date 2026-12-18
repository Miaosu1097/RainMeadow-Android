#if MEADOW_STEAM_PROBE
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Menu;
using SteamKit2;
using UnityEngine;

namespace RainMeadow
{
    /// <summary>
    /// 邀请好友面板：标题（白）/ 在线人数（绿）/ 可滚动好友列表 + 刷新/关闭按钮。
    /// 列表按行分页显示（每步一行），不依赖裁剪，避免越界渲染。
    /// </summary>
    internal sealed class InviteFriendsDialog : Dialog
    {
        private static readonly Color ColTitle = new Color(0.96f, 0.96f, 0.99f);
        private static readonly Color ColCount = new Color(0.42f, 0.86f, 0.45f);   // 绿
        private static readonly Color ColName = new Color(0.96f, 0.96f, 0.99f);    // 白
        private static readonly Color ColGame = new Color(0.42f, 0.86f, 0.88f);    // 青
        private static readonly Color ColOnline = new Color(0.42f, 0.86f, 0.45f);  // 绿
        private static readonly Color ColAway = new Color(0.95f, 0.42f, 0.42f);    // 红
        private static readonly Color ColSnooze = new Color(0.42f, 0.86f, 0.88f);  // 青（闲暇）
        private static readonly Color ColBusy = new Color(0.95f, 0.85f, 0.40f);    // 黄（忙碌）
        private static readonly Color ColHint = new Color(0.70f, 0.70f, 0.76f);

        private const float W = 780f;
        private const float H = 580f;
        private const float PadX = 28f;
        private const float PadY = 24f;
        private const float RowH = 34f;
        private const float ButtonW = 96f;
        private const float ButtonH = 26f;
        private const float LabelScale = 0.86f;
        /// <summary>刷新等待秒数：读模组配置（默认 5，范围 2~30）。</summary>
        private static float RefreshSeconds
        {
            get
            {
                try
                {
                    var opt = RainMeadow.rainMeadowOptions;
                    if (opt != null) return Mathf.Clamp(opt.InviteRefreshSeconds.Value, 2, 30);
                }
                catch { }
                return 5f;
            }
        }

        private readonly SteamLobbySession session;
        private readonly ulong lobbyId;

        private float listTop, listBottom, listH;
        private int visibleRows = 1;
        private int scrollIndex;
        private bool loading = true;
        private float refreshDeadline;
        private int shownSecond = -1;
        private string statusText = "";
        private volatile bool loadedResult;
        private List<SteamLobbySession.SteamFriendInfo> friendList = new List<SteamLobbySession.SteamFriendInfo>();
        private readonly HashSet<ulong> invitedIds = new HashSet<ulong>();

        private MenuLabel? countLabel;
        private MenuLabel? hintLabel;
        private float titleY, countY, hintY;
        private float rowStartY;

        private sealed class Row
        {
            internal MenuLabel name;
            internal MenuLabel game;
            internal MenuLabel state;
            internal SimpleButton button;
            internal FSprite sep;
        }

        private readonly List<Row> rows = new List<Row>();

        private static bool wheelAxisOk = true;
        private float dragAccum;

        internal InviteFriendsDialog(Menu.Menu menu, SteamLobbySession session, ulong lobbyId)
            : base("", new Vector2(W, H), menu.manager)
        {
            this.session = session;
            this.lobbyId = lobbyId;

            float top = pos.y + size.y - PadY;

            // 标题（白）
            var title = NewLabel(AndroidTranslations.T("Invite Friends"), 1.55f, ColTitle);
            title.label.alignment = FLabelAlignment.Center;
            title.label.anchorX = 0.5f;
            title.label.anchorY = 0.5f;
            float th = title.label.textRect.height * title.label.scale;
            titleY = top - th / 2f;
            title.pos = new Vector2(pos.x + size.x / 2f, titleY);
            Add(title);
            top -= th + 12f;

            // 在线人数（绿）
            countLabel = NewLabel(AndroidTranslations.T("Fetching friends..."), 1.0f, ColCount);
            countLabel.label.alignment = FLabelAlignment.Center;
            countLabel.label.anchorX = 0.5f;
            countLabel.label.anchorY = 0.5f;
            float ch = countLabel.label.textRect.height * countLabel.label.scale;
            countY = top - ch / 2f;
            countLabel.pos = new Vector2(pos.x + size.x / 2f, countY);
            Add(countLabel);
            top -= ch + 10f;

            // 提示（灰）
            hintLabel = NewLabel("", 0.82f, ColHint);
            hintLabel.label.alignment = FLabelAlignment.Center;
            hintLabel.label.anchorX = 0.5f;
            hintLabel.label.anchorY = 0.5f;
            // 空文本时 textRect 高度为 0，会跟上一行重叠：固定一个行高
            float hh = Mathf.Max(20f, hintLabel.label.textRect.height * hintLabel.label.scale);
            hintY = top - hh / 2f;
            hintLabel.pos = new Vector2(pos.x + size.x / 2f, hintY);
            Add(hintLabel);
            top -= hh + 14f;

            // 分隔线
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
            listH = Mathf.Max(RowH, listTop - listBottom);
            visibleRows = Mathf.Max(1, Mathf.FloorToInt(listH / RowH));
            rowStartY = listTop - RowH / 2f - 2f;

            // 底部：刷新 / 关闭
            var refreshPos = new Vector2(pos.x + PadX, pos.y + PadY + 2f);
            var refreshButton = new SimpleButton(this, dialogPage, AndroidTranslations.T("Refresh"),
                "RMF_REFRESH", refreshPos, new Vector2(150f, 30f));
            refreshButton.lastPos = refreshPos;
            dialogPage.subObjects.Add(refreshButton);
            var closePos = new Vector2(pos.x + size.x - PadX - 150f, pos.y + PadY + 2f);
            var closeButton = new SimpleButton(this, dialogPage, AndroidTranslations.T("Close"),
                "RMF_CLOSE", closePos, new Vector2(150f, 30f));
            closeButton.lastPos = closePos;
            dialogPage.subObjects.Add(closeButton);

            StartRefresh();
        }

        private void StartRefresh()
        {
            loading = true;
            shownSecond = -1;
            scrollIndex = 0;
            refreshDeadline = Time.realtimeSinceStartup + RefreshSeconds;
            statusText = "";
            invitedIds.Clear();
            if (hintLabel != null) hintLabel.label.text = "";
            _ = LoadAsync();
        }

        private async Task LoadAsync()
        {
            var list = new List<SteamLobbySession.SteamFriendInfo>();
            try
            {
                float window = RefreshSeconds;
                using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(window + 1f)))
                    // 手动刷新：强制重拉所有好友，并把等待窗口填满 window 秒（持续收包）
                    await session.RefreshFriendStatesAsync(cts.Token, true, window).ConfigureAwait(false);
                list = session.GetOnlineFriends();
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[AndroidExtras] invite dialog load: " + e.Message);
            }
            try
            {
                UnityEngine.Debug.Log("[AndroidExtras] invite dialog: total=" + session.FriendCount()
                                      + " online=" + list.Count + " (wait=" + RefreshSeconds + "s)");
            }
            catch { }
            friendList = list;
            loadedResult = true;
        }

        private string StateText(EPersonaState state)
        {
            switch (state)
            {
                case EPersonaState.Online: return AndroidTranslations.T("Online");
                case EPersonaState.Away: return AndroidTranslations.T("Away");
                case EPersonaState.Snooze: return AndroidTranslations.T("Snooze");
                case EPersonaState.Busy: return AndroidTranslations.T("Busy");
                default: return AndroidTranslations.T("Online");
            }
        }

        private Color StateColor(EPersonaState state)
        {
            switch (state)
            {
                case EPersonaState.Away: return ColAway;
                case EPersonaState.Snooze: return ColSnooze;
                case EPersonaState.Busy: return ColBusy;
                default: return ColOnline;
            }
        }

        private string GameText(SteamLobbySession.SteamFriendInfo f)
        {
            if (f.AppId == SteamLobbySession.RainWorldAppId) return AndroidTranslations.T("In Rain World");
            return AndroidTranslations.T("Not in game");
        }

        private void ClearRows()
        {
            for (int i = 0; i < rows.Count; i++)
            {
                RemoveNode(rows[i].name);
                RemoveNode(rows[i].game);
                RemoveNode(rows[i].state);
                RemoveNode(rows[i].button);
                try { rows[i].sep.RemoveFromContainer(); } catch { }
            }
            rows.Clear();
        }

        private void RemoveNode(MenuObject o)
        {
            try
            {
                dialogPage.subObjects.Remove(o);
                if (o is SelectableMenuObject sel)
                {
                    try { dialogPage.selectables.Remove(sel); } catch { }
                }
                o.RemoveSprites();
            }
            catch { }
        }

        private void BuildPage()
        {
            ClearRows();

            if (countLabel != null)
            {
                string head = friendList.Count == 0
                    ? AndroidTranslations.T("No friends online")
                    : AndroidTranslations.T("Online") + " " + friendList.Count + " " + AndroidTranslations.T("friends");
                countLabel.label.text = head + "  ┃ " + AndroidTranslations.T("Swipe the list to scroll");
            }
            if (hintLabel != null && !string.IsNullOrEmpty(statusText))
                hintLabel.label.text = statusText;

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

                var name = NewLabel(f.Name, LabelScale, ColName);
                Setup(name, new Vector2(left + 4f, y));
                Add(name);

                bool inGame = f.AppId == SteamLobbySession.RainWorldAppId;
                var game = NewLabel(GameText(f), LabelScale, inGame ? ColGame : ColHint);
                Setup(game, new Vector2(left + 250f, y));
                Add(game);

                var state = NewLabel(StateText(f.State), LabelScale, StateColor(f.State));
                Setup(state, new Vector2(left + 400f, y));
                Add(state);

                // SimpleButton 的 pos 是左下角：把 y 换算成以行为中心的左下角
                var btnPos = new Vector2(left + width - ButtonW - 4f, y - ButtonH / 2f);
                bool invited = invitedIds.Contains(f.Id);
                var btn = new SimpleButton(this, dialogPage,
                    AndroidTranslations.T(invited ? "Invited" : "Invite"),
                    "RMF_INV_" + idx, btnPos, new Vector2(ButtonW, ButtonH));
                btn.lastPos = btnPos;
                if (invited) btn.labelColor = new HSLColor(0f, 0f, 0.45f); // 深灰=已邀请
                dialogPage.subObjects.Add(btn);

                var sep = new FSprite("pixel", true);
                sep.color = new Color(0.55f, 0.55f, 0.62f);
                sep.alpha = 0.22f;
                sep.scaleX = width - 8f;
                sep.scaleY = 1f;
                sep.SetPosition(new Vector2(pos.x + size.x / 2f, y - RowH / 2f + 1f));
                (dialogPage as MenuObject).Container.AddChild(sep);

                rows.Add(new Row { name = name, game = game, state = state, button = btn, sep = sep });
            }

            // 分页指示（写在提示行）
            if (hintLabel != null && string.IsNullOrEmpty(statusText) && friendList.Count > visibleRows)
                hintLabel.label.text = (scrollIndex + 1) + "-" +
                                       Mathf.Min(scrollIndex + visibleRows, friendList.Count) + " / " + friendList.Count;
        }


        private int lastHover = -2;

        /// <summary>悬停到某行的邀请按钮时，提示行显示“邀请 → 名字”，方便确认邀请的是谁。</summary>
        private void UpdateHoverHint()
        {
            if (hintLabel == null) return;
            int hover = -1;
            try
            {
                Vector2 mouse = mousePosition;
                for (int i = 0; i < rows.Count; i++)
                {
                    var b = rows[i].button;
                    Vector2 p = b.ScreenPos;
                    if (mouse.x >= p.x && mouse.x <= p.x + ButtonW && mouse.y >= p.y && mouse.y <= p.y + ButtonH)
                    {
                        hover = scrollIndex + i;
                        break;
                    }
                }
            }
            catch { }
            if (hover == lastHover) return;
            lastHover = hover;
            if (hover >= 0 && hover < friendList.Count)
                hintLabel.label.text = AndroidTranslations.T("Invite") + " → " + friendList[hover].Name;
            else if (!string.IsNullOrEmpty(statusText))
                hintLabel.label.text = statusText;
            else if (friendList.Count > visibleRows)
                hintLabel.label.text = (scrollIndex + 1) + "-" +
                    Mathf.Min(scrollIndex + visibleRows, friendList.Count) + " / " + friendList.Count;
            else
                hintLabel.label.text = "";
        }

        private void Setup(MenuLabel label, Vector2 p)
        {
            label.label.alignment = FLabelAlignment.Left;
            label.label.anchorX = 0f;
            label.label.anchorY = 0.5f;
            label.pos = p;
            label.lastPos = p;      // 同步插值起点，避免新标签从 (0,0) 闪一下
        }

        private void ScrollBy(int rowsDelta)
        {
            int max = Mathf.Max(0, friendList.Count - visibleRows);
            int next = Mathf.Clamp(scrollIndex + rowsDelta, 0, max);
            if (next == scrollIndex) return;
            scrollIndex = next;
            BuildPage();
        }

        public override void Update()
        {
            base.Update();
            try
            {
                session.Pump();

                if (loadedResult)
                {
                    loadedResult = false;
                    loading = false;
                    BuildPage();
                }

                // 倒计时
                float remainF = refreshDeadline - Time.realtimeSinceStartup;
                int remain = Mathf.Max(0, Mathf.CeilToInt(remainF));
                if (loading && remain != shownSecond)
                {
                    shownSecond = remain;
                    if (countLabel != null)
                        countLabel.label.text = AndroidTranslations.T("Fetching friends...") + " " + remain + "s";
                }

                // 鼠标/手指悬停在邀请按钮上时，底部提示“邀请 → 某某”
                UpdateHoverHint();

                if (friendList.Count <= visibleRows) return;

                float step = 0f;
                if (Input.touchCount > 0)
                {
                    var t = Input.GetTouch(0);
                    if (t.phase == TouchPhase.Moved) dragAccum += t.deltaPosition.y;
                    else if (t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled) dragAccum = 0f;
                    if (Mathf.Abs(dragAccum) > 48f)
                    {
                        step += dragAccum > 0 ? 1 : -1;
                        dragAccum = 0f;
                    }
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
                if (step != 0f) ScrollBy(step > 0 ? 1 : -1);
            }
            catch { }
        }

        public override void Singal(MenuObject sender, string message)
        {
            if (message == "RMF_REFRESH")
            {
                if (!loading)
                {
                    UnityEngine.Debug.Log("[AndroidExtras] invite refresh clicked, timeout=" + RefreshSeconds + "s");
                    StartRefresh();
                }
                return;
            }
            if (message == "RMF_CLOSE")
            {
                try { manager.StopSideProcess(this); } catch { }
                return;
            }
            if (!string.IsNullOrEmpty(message) && message.StartsWith("RMF_INV_", StringComparison.Ordinal))
            {
                int idx;
                if (int.TryParse(message.Substring("RMF_INV_".Length), out idx)
                    && idx >= 0 && idx < friendList.Count)
                {
                    var f = friendList[idx];
                    bool ok = session.InviteToLobby(lobbyId, f.Id);
                    UnityEngine.Debug.Log("[AndroidExtras] invite click idx=" + idx + " name=" + f.Name
                                          + " lobby=" + lobbyId + " ok=" + ok);
                    invitedIds.Add(f.Id);
                    BuildPage();
                    statusText = ok ? (AndroidTranslations.T("Invite sent") + ": " + f.Name)
                                    : AndroidTranslations.T("Invite failed");
                    if (hintLabel != null) hintLabel.label.text = statusText;
                }
                return;
            }
            base.Singal(sender, message);
        }

        /// <summary>打开邀请面板（入口：原来的「Invite Friends」按钮）。</summary>
        internal static void Open(Menu.Menu menu)
        {
            try
            {
                if (menu == null || menu.manager == null) return;
                var session = ManagedSteamGameplay.CurrentSession ?? ManagedSteamGameplay.BrowserSession;
                ulong room = ManagedSteamGameplay.CurrentRoomId;
                if (session == null || !session.IsConnected)
                {
                    menu.manager.ShowDialog(new DialogNotify(
                        AndroidTranslations.T("Steam is not signed in."),
                        new Vector2(620f, 220f), menu.manager, () => { }));
                    return;
                }
                if (room == 0)
                {
                    menu.manager.ShowDialog(new DialogNotify(
                        AndroidTranslations.T("You are not in a room."),
                        new Vector2(620f, 220f), menu.manager, () => { }));
                    return;
                }
                menu.manager.ShowDialog(new InviteFriendsDialog(menu, session, room));
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[AndroidExtras] invite dialog open: " + e.Message);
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

        private void Add(MenuObject obj)
        {
            dialogPage.subObjects.Add(obj);
        }
    }
}
#endif