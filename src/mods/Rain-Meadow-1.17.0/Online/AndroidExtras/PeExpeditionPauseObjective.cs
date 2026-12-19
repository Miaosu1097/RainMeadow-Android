using System;
using Menu;
using UnityEngine;
namespace RainMeadow
{
    /// <summary>
    /// PE：联机探险模式中，打开暂停界面时在左上角显示当前任务目标（与开局 HUD 提示一致）。
    /// 2.3.8 使用 MenuLabel 子对象（ProperlyAlignedMenuLabel）加入暂停页 subObjects，
    /// 2.3.9 改为纯 FLabel + 独立 FContainer 挂到暂停页 Container（不进入 MenuObject 体系），
    /// 并在 PauseMenu.ShutDownProcess 时显式移除，避免影响暂停菜单的 Update/GrafUpdate/ShutDownProcess 流程。
    /// 容器先于其他子对象加入（低深度），弹窗（好友面板等）始终在它上面。
    /// </summary>
    internal static class PeExpeditionPauseObjective
    {
        private static bool installed;
        private static FContainer attachedContainer;
        private static PauseMenu attachedMenu;

        internal static void Install()
        {
            if (installed) return;
            installed = true;
            try { On.Menu.PauseMenu.ctor += PauseMenu_ctor; }
            catch (Exception e) { UnityEngine.Debug.LogError("[AndroidExtras] expedition objective ctor hook fail: " + e); }
            try { On.Menu.PauseMenu.ShutDownProcess += PauseMenu_ShutDownProcess; }
            catch (Exception e) { UnityEngine.Debug.LogError("[AndroidExtras] expedition objective shutdown hook fail: " + e); }
        }

        private static void PauseMenu_ctor(On.Menu.PauseMenu.orig_ctor orig, Menu.PauseMenu self, ProcessManager manager, RainWorldGame game)
        {
            orig(self, manager, game);
            try { Detach(); Attach(self); }
            catch (Exception e) { UnityEngine.Debug.LogWarning("[AndroidExtras] expedition objective attach: " + e.Message); }
        }

        private static void PauseMenu_ShutDownProcess(On.Menu.PauseMenu.orig_ShutDownProcess orig, Menu.PauseMenu self)
        {
            try { if (ReferenceEquals(attachedMenu, self)) Detach(); }
            catch { }
            orig(self);
        }

        private static void Detach()
        {
            var c = attachedContainer;
            attachedContainer = null;
            attachedMenu = null;
            if (c != null)
            {
                try { c.RemoveFromContainer(); } catch { }
            }
        }

        private static void Attach(PauseMenu pm)
        {
            if (OnlineManager.lobby == null || OnlineManager.lobby.gameMode is not ExpeditionGameMode) return;
            if (pm.pages == null || pm.pages.Count == 0) return;
            var page = pm.pages[0];
            if (page == null) return;

            string header = Expedition.ChallengeTools.IGT.Translate("Mission");
            bool hasMissionName = false;
            try
            {
                string mission = Expedition.ExpeditionData.activeMission;
                if (!string.IsNullOrEmpty(mission))
                {
                    string name = Expedition.ExpeditionProgression.GetMissionName(mission);
                    if (!string.IsNullOrEmpty(name) && name != "Custom Mission")
                    {
                        header = header + ": " + name;
                        hasMissionName = true;
                    }
                }
            }
            catch { }

            var texts = new System.Collections.Generic.List<string>();
            var colors = new System.Collections.Generic.List<Color>();
            try
            {
                var list = Expedition.ExpeditionData.challengeList;
                if (list != null)
                {
                    for (int i = 0; i < list.Count && i < 8; i++)
                    {
                        var ch = list[i];
                        if (ch == null) continue;
                        string desc = ch.description;
                        if (string.IsNullOrWhiteSpace(desc)) continue;
                        texts.Add(desc);
                        colors.Add(ch.hidden ? new Color(1f, 0.85f, 0.35f) : new Color(0.92f, 0.92f, 0.92f));
                    }
                }
            }
            catch { }
            if (!hasMissionName && texts.Count == 0) return;

            float sh = pm.manager.rainWorld.screenSize.y;
            Vector2 safe = pm.manager.rainWorld.options.SafeScreenOffset;
            float x = 26f + safe.x;
            float y = sh - 40f - safe.y;

            var container = new FContainer();
            try
            {
                FLabel head = MakeLabel(pm, header, x, y, new Color(0.7f, 0.7f, 0.7f));
                if (head != null) container.AddChild(head);
            }
            catch { }
            y -= 26f;
            for (int i = 0; i < texts.Count; i++)
            {
                try
                {
                    FLabel line = MakeLabel(pm, texts[i], x + 6f, y, colors[i]);
                    if (line != null) container.AddChild(line);
                }
                catch { }
                y -= 24f;
            }
            // 先加入（低深度），其它暂停页元素与弹窗都会盖在它上面
            page.Container.AddChild(container);
            attachedContainer = container;
            attachedMenu = pm;
            try { UnityEngine.Debug.Log("[AndroidExtras] expedition pause objective attached at " + x + "," + y + " (" + (texts.Count + 1) + " lines)"); } catch { }
        }

        private static FLabel MakeLabel(PauseMenu pm, string text, float x, float y, Color color)
        {
            if (string.IsNullOrEmpty(text)) return null;
            var label = new FLabel(RWCustom.Custom.GetFont(), text);
            label.anchorX = 0f;
            label.anchorY = 1f;
            label.alignment = FLabelAlignment.Left;
            label.x = x;
            label.y = y;
            label.color = color;
            return label;
        }
    }
}
