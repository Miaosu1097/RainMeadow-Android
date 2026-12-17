#if MEADOW_STEAM_PROBE
using System;
using System.Collections.Generic;
using Menu;
using Menu.Remix;
using Menu.Remix.MixedUI;
using RainMeadow.UI;
using UnityEngine;

namespace RainMeadow
{
    /// <summary>收到好友邀请时的弹窗：多色文字 + 回复输入框 + 确定/拒绝。</summary>
    internal sealed class SteamInviteDialog : Dialog
    {
        private static readonly Color CWhite = new Color(0.95f, 0.95f, 0.95f);
        private static readonly Color CGreen = new Color(0.45f, 0.95f, 0.45f);
        private static readonly Color CCyan = new Color(0.40f, 0.88f, 1f);
        private static readonly Color CYellow = new Color(1f, 0.90f, 0.35f);

        private readonly SteamInvite inv;
        private string reply = "";
        private AndroidTextEditor? editor;
        private MenuLabel? replyLabel;

        internal SteamInviteDialog(ProcessManager manager, SteamInvite inv)
            : base("", new Vector2(660f, 400f), manager)
        {
            this.inv = inv;
            var center = UIUtils.ScreenCenter(manager);

            AddCentered(Translate("You received an invite from a friend!"), 352f, true, CWhite);
            AddSegments(305f, (Translate("From friend "), CWhite), (inv.FriendName, CGreen));
            string host = string.IsNullOrWhiteSpace(inv.HostName) ? "?" : inv.HostName;
            string mode = string.IsNullOrWhiteSpace(inv.Mode) ? "?" : AndroidTranslations.T(inv.Mode);
            string pl = inv.DetailsLoaded ? inv.Players.ToString() : "-";
            string cap = inv.DetailsLoaded ? inv.Capacity.ToString() : "-";
            if (inv.DetailsLoaded)
            {
                AddSegments(270f,
                    (Translate("invites you to join "), CWhite), (host, CCyan),
                    (Translate("'s "), CWhite), (mode, CYellow),
                    (Translate(" room "), CWhite),
                    (pl, CGreen), ("/", CWhite), (cap, CGreen));
            }
            else
            {
                AddCentered(Translate("Room info unavailable"), 270f, false, CWhite);
            }
            AddCentered(Translate("If declining, reply:"), 232f, false, CWhite);
            replyLabel = new MenuLabel(this, dialogPage, "-", pos + new Vector2(size.x / 2f, 204f), Vector2.zero, false);
            replyLabel.label.color = CWhite;
            dialogPage.subObjects.Add(replyLabel);
            AddButton(Translate("Type reply…"), "REPLY", size.x / 2f - 80f, 26f, 160f);

            AddButton(Translate("Confirm"), "CONFIRM", 40f, 26f, 140f);
            AddButton(Translate("Decline"), "DECLINE", size.x - 180f, 26f, 140f);
        }

        private void AddCentered(string text, float y, bool big, Color color)
        {
            var label = new MenuLabel(this, dialogPage, text, pos + new Vector2(size.x / 2f, y), Vector2.zero, big);
            label.label.color = color;
            dialogPage.subObjects.Add(label);
        }

        private void AddSegments(float y, params (string text, Color color)[] parts)
        {
            float total = 0f;
            foreach (var p in parts) total += LabelTest.GetWidth(p.text);
            float x = size.x / 2f - total / 2f;
            foreach (var p in parts)
            {
                if (string.IsNullOrEmpty(p.text)) continue;
                float w = LabelTest.GetWidth(p.text);
                var label = new MenuLabel(this, dialogPage, p.text, pos + new Vector2(x + w / 2f, y), Vector2.zero, false);
                label.label.color = p.color;
                dialogPage.subObjects.Add(label);
                x += w;
            }
        }

        private void AddButton(string text, string signal, float x, float y, float width)
        {
            var button = new SimpleButton(this, dialogPage, text, signal, pos + new Vector2(x, y), new Vector2(width, 34f));
            dialogPage.subObjects.Add(button);
            dialogPage.selectables.Add(button);
        }

        public override void Update()
        {
            base.Update();
            try { editor?.Update(); } catch { }
        }
        public override void Singal(MenuObject sender, string message)
        {
            switch (message)
            {
                case "CONFIRM":
                    try { editor?.Dispose(); editor = null; } catch { }
                    try { manager.StopSideProcess(this); } catch { }
                    SteamInviteService.RequestAccept(inv);
                    break;
                case "REPLY":
                    try
                    {
                        editor = AndroidTextEditor.TryOpen(Translate("If declining, reply:"), reply, false,
                            TouchScreenKeyboardType.Default, 0, text =>
                            {
                                editor = null;
                                reply = text ?? "";
                                if (replyLabel != null) replyLabel.text = string.IsNullOrEmpty(reply) ? "-" : reply;
                            });
                    }
                    catch { }
                    break;
                case "DECLINE":
                    try { editor?.Dispose(); editor = null; } catch { }
                    string text = reply;
                    try { manager.StopSideProcess(this); } catch { }
                    SteamInviteService.Decline(inv, text, Translate("From mobile: "));
                    break;
                case "CLOSE":
                    try { editor?.Dispose(); editor = null; } catch { }
                    try { manager.StopSideProcess(this); } catch { }
                    break;
            }
        }
    }

    /// <summary>“查看收到的邀请”：会话内历史列表（本次启动累计）。</summary>
    internal sealed class SteamInviteHistoryDialog : Dialog
    {
        private static readonly Color CHdr = new Color(0.62f, 0.62f, 0.62f);
        private static readonly Color CWhite = new Color(0.95f, 0.95f, 0.95f);
        private static readonly Color CDim = new Color(0.70f, 0.70f, 0.70f);
        private readonly List<SteamInvite> shown;
        private static float DialogHeight()
        {
            SteamInviteService.LoadTestInvites();
            int n = Math.Min(10, SteamInviteService.History.Count);
            if (n <= 0) return 230f;
            return Mathf.Clamp(190f + n * 42f, 340f, 600f);
        }
        internal SteamInviteHistoryDialog(ProcessManager manager)
            : base("", new Vector2(920f, DialogHeight()), manager)
        {
            SteamInviteService.LoadTestInvites();
            var all = SteamInviteService.History;
            shown = all.Count > 10 ? all.GetRange(0, 10) : all;
            float top = size.y;
            var title = new MenuLabel(this, dialogPage, Translate("Received invites"),
                pos + new Vector2(size.x / 2f, top - 52f), Vector2.zero, true);
            dialogPage.subObjects.Add(title);
            AddCol(Translate("Invites this session") + " " + shown.Count, size.x / 2f, top - 84f, false, CHdr);
            if (all.Count > 10) AddCol(Translate("Showing latest 10") + " (" + all.Count + ")", size.x / 2f, top - 108f, false, CDim);
            if (shown.Count == 0)
            {
                AddCol(Translate("No invites received yet."), size.x / 2f, top - 150f, false, CDim);
            }
            else
            {
                AddCol(Translate("Invite Friend"), 140f, top - 116f, false, CHdr);
                AddCol(Translate("Invite Time"), 400f, top - 116f, false, CHdr);
                AddCol(Translate("Invite Room"), 650f, top - 116f, false, CHdr);
                AddCol(Translate("Invite Action"), size.x - 62f, top - 116f, false, CHdr);
                Line(top - 132f);
                for (int i = 0; i < shown.Count; i++)
                {
                    var inv = shown[i];
                    float y = top - 150f - i * 40f;
                    Color col = i % 2 == 1 ? CDim : CWhite;
                    AddCol(inv.FriendName, 140f, y, false, col);
                    AddCol(inv.ReceivedAt.ToString("HH:mm:ss") + " · " + Ago(inv.ReceivedAt), 400f, y, false, col);
                    string room = (string.IsNullOrWhiteSpace(inv.HostName) ? "?" : inv.HostName)
                        + "·" + (string.IsNullOrWhiteSpace(inv.Mode) ? "?" : AndroidTranslations.T(inv.Mode));
                    AddCol(room, 650f, y, false, col);
                    AddButton(Translate("Go"), "GO" + i, size.x - 104f, y - 17f, 84f);
                    Line(y - 22f);
                }
            }
            AddButton(Translate("Close"), "CLOSE", size.x / 2f - 60f, 26f, 120f);
        }
        private void Line(float y)
        {
            var l = new MenuLabel(this, dialogPage, new string('─', 150),
                pos + new Vector2(size.x / 2f, y), Vector2.zero, false);
            l.label.color = new Color(0.30f, 0.30f, 0.30f);
            dialogPage.subObjects.Add(l);
        }
        private void AddCol(string text, float x, float y, bool big, Color color)
        {
            var label = new MenuLabel(this, dialogPage, text,
                pos + new Vector2(x, y), Vector2.zero, big);
            label.label.color = color;
            dialogPage.subObjects.Add(label);
        }
        private void AddButton(string text, string signal, float x, float y, float width)
        {
            var button = new SimpleButton(this, dialogPage, text, signal, pos + new Vector2(x, y), new Vector2(width, 30f));
            dialogPage.subObjects.Add(button);
            dialogPage.selectables.Add(button);
        }
        private string Ago(DateTime t)
        {
            var d = DateTime.Now - t;
            if (d.TotalSeconds < 60) return Translate("just now");
            if (d.TotalMinutes < 60) return string.Format(Translate("{0} minutes ago"), (int)d.TotalMinutes);
            if (d.TotalHours < 24) return string.Format(Translate("{0} hours ago"), (int)d.TotalHours);
            return string.Format(Translate("{0} days ago"), (int)d.TotalDays);
        }
        public override void Singal(MenuObject sender, string message)
        {
            if (message == "CLOSE")
            {
                try { manager.StopSideProcess(this); } catch { }
                return;
            }
            if (message.StartsWith("GO"))
            {
                int idx;
                if (!int.TryParse(message.Substring(2), out idx) || idx < 0 || idx >= shown.Count) return;
                var inv = shown[idx];
                try { manager.StopSideProcess(this); } catch { }
                SteamInviteService.RequestAccept(inv);
            }
        }
    }
}
#endif
