using Menu;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace RainMeadow
{
    public class SpectatorOverlay : Menu.Menu
    {
        public static int MaxVisibleOnList => 8;
        public static float ButtonSpacingOffset => 8;
        public static float ButtonSize => 30;
        public static Vector2 MenuShift => new(-186f, 171f);
        private Vector2 ScreenSize => manager.rainWorld.options.ScreenSize;
        public List<PlayerButton> PlayerButtons => playerScroller.GetSpecificButtons<PlayerButton>();
        public SpectatorOverlay(ProcessManager manager, RainWorldGame game, RoomCamera camera) : base(manager, RainMeadow.Ext_ProcessID.SpectatorMode)
        {
            this.game = game;
            this.camera = camera;
            selectedObject = null;

            playerScroller = null!;
        }
        private void UpdateList()
        {
            if (OnlineManager.lobby == null) return;

            List<PlayerButton> playerButtons = PlayerButtons;
            List<OnlinePlayer> newPlayers = [.. OnlineManager.players.OrderBy(onlineP => onlineP.isMe ? 0 : 1)]; // will keep this logic for LAN
            List<OnlineCreature> realizedPlayers = [.. OnlineManager.lobby.playerAvatars.Select(kv => kv.Value.FindEntity(true)).OfType<OnlineCreature>().OrderBy(opo => opo.isMine ? 0 : 1)];
            bool removed = false;

            for (int i = playerButtons.Count - 1; i >= 0; i--)
            {
                PlayerButton button = playerButtons[i];
                if (newPlayers.Contains(button.player))
                {
                    newPlayers.Remove(button.player);
                    button.avatars.Clear();
                    foreach (var avatar in realizedPlayers)
                        if (avatar.owner == button.player) button.avatars.Add(avatar);
                    continue;
                }
                playerScroller.RemoveButton(button, false);
                removed = true;
            }
            foreach (OnlinePlayer player in newPlayers)
            {
                PlayerButton playerButton = new(this, playerScroller, player, realizedPlayers.Where(x => x.owner == player).ToList(), playerScroller.PositionOfObject(playerScroller.buttons.Count), OnlineManager.lobby.isOwner && !player.isMe);
                playerScroller.AddButtons(playerButton);
            }
            if (removed || newPlayers.Count > 0) playerScroller.ConstrainScroll();
        }
        public override void Init()
        {
            Page page = new(this, null, "spectator", 0);
            pages.Add(page);

            base.Init();

            var pos = new Vector2(ScreenSize.x, ScreenSize.y / 2) + MenuShift - page.pos;

            MenuLabel label = new(this, page, Translate("PLAYERS"), pos, new(110, 30), true);
            page.subObjects.Add(label);

            playerScroller = new(this, page, new(pos.x, pos.y - 38 - ButtonScroller.CalculateHeightBasedOnAmtOfButtons(MaxVisibleOnList, ButtonSize, ButtonSpacingOffset)), MaxVisibleOnList, 200, (ButtonSize, ButtonSpacingOffset));
            page.subObjects.Add(playerScroller);
        }
        internal readonly SpectatorTouchInput TouchInput = new();
        private int lastCycleInputFrame = -1;

        // Called from Menu.Update around its normal page update, hit testing and button dispatch.
        public static void ApplyTouchPosition(Menu.Menu menu)
        {
            if (menu is SpectatorOverlay overlay && overlay.TouchInput.HasPointer)
                menu.mousePosition = overlay.TouchInput.Position;
        }

        public static void ApplyTouchButton(Menu.Menu menu)
        {
            if (menu is SpectatorOverlay overlay && overlay.TouchInput.HasPointer)
                menu.mouseDown = menu.Active && overlay.TouchInput.Held;
        }

        public static bool KeepTouchMouseMode(bool mouseHeld, Menu.Menu menu)
        {
            return mouseHeld || menu is SpectatorOverlay overlay && overlay.TouchInput.HasPointer;
        }

        private bool IsOnScrollBar()
        {
            var slider = playerScroller.scrollSlider;
            var anchor = slider.RelativeAnchorPoint;
            return slider.mouseDragged || (mousePosition.x >= anchor.x && mousePosition.x <= anchor.x + slider.size.x
                && mousePosition.y >= anchor.y && mousePosition.y <= anchor.y + slider.length + slider.ExtraLengthAtEnd);
        }

        public override void Update()
        {
            TouchInput.Sample();
            bool tap = TouchInput.HasPointer ? TouchInput.Began : Input.GetMouseButtonDown(0);
            if (TouchInput.Canceled)
            {
                selectedObject = null;
                mouseDown = pressButton = holdButton = false;
            }
            if (TouchInput.HasPointer || tap) manager.menuesMouseMode = true;
            base.Update(); // Initializes playerScroller on the first update.
            UpdateList();
            foreach (PlayerButton button in PlayerButtons)
            {
                var avatars = button.GetSpectableAvatars();
                button.toggled = avatars.Contains(spectatee?.GetOnlineObject());
                button.buttonBehav.greyedOut = !avatars.Any();
            }

            // Menu.Update has now hit-tested the current pointer. Leave rows and
            // moderation/scroll controls to their regular click handlers.
            if ((Input.GetKeyDown(KeyCode.F7) || (tap && Active && !FreezeMenuFunctions && selectedObject == null && !IsOnScrollBar() && !pages[currentPage].selectables.Any(s => s.IsMouseOverMe)))
                && lastCycleInputFrame != Time.frameCount)
            {
                lastCycleInputFrame = Time.frameCount;
                CycleSpectate(1);
            }
            if (forceNonMouseSelectFreeze && !manager.menuesMouseMode)
            {
                selectedObject = null;

            }
        }
        // SimpleButton 的点击最终走 Singal(sender, signalText)，在这里接住 ◀ / ▶
        public override void Singal(MenuObject sender, string message)
        {
            try
            {
                if (message == "SPECTATE_PREV") { CycleSpectate(-1); return; }
                if (message == "SPECTATE_NEXT") { CycleSpectate(1); return; }
            }
            catch (System.Exception e)
            {
                UnityEngine.Debug.LogError("[SpectatorDbg] singal failed " + e.GetType().Name);
            }
            base.Singal(sender, message);
        }

        // 循环切换观战目标（dir = +1 下一个 / -1 上一个）。
        // F7 与面板上的 ◀ / ▶ 按钮共用这一套逻辑。
        public void CycleSpectate(int dir)
        {
            var all = new List<OnlineCreature>();
            foreach (PlayerButton b in PlayerButtons)
                foreach (var av in b.GetSpectableAvatars())
                    if (!all.Contains(av)) all.Add(av);

            var cur = spectatee?.GetOnlineCreature();
            int idx = cur != null ? all.IndexOf(cur) : -1;
            int n = all.Count;
            var next = n > 0 ? all[((idx + dir) % n + n) % n] : null;
            SpectatePlayer(next?.creature);
            UnityEngine.Debug.Log("[SpectatorDbg] cycle dir=" + dir + " total=" + n
                + " -> " + (next?.creature?.ToString() ?? "null"));
        }

        public override string UpdateInfoText()
        {
            return GetIHaveDescriptionObject(selectedObject)?.Description ?? base.UpdateInfoText();
        }
        public IHaveADescription? GetIHaveDescriptionObject(MenuObject obj)
        {
            MenuObject menuObj = obj;
            while (menuObj != null && menuObj is not IHaveADescription)
            {
                menuObj = menuObj.owner;
            }
            return menuObj as IHaveADescription;
        }
        public void SpectatePlayer(AbstractCreature? aC)
        {
            spectatee = aC;
        }
        public AbstractCreature? spectatee;
        public RainWorldGame game;
        public RoomCamera camera;
        public ButtonScroller playerScroller;
        public bool forceNonMouseSelectFreeze = false;
        public class PlayerButton : ButtonScroller.ScrollerButton //makes sense to just remove the pos property
        {
            public bool BanClickedOnce
            {
                get
                {
                    return banClickedOnce;
                }
                set
                {
                    if (value != banClickedOnce)
                    {
                        forceKickGreyOut = true;
                        banClickedOnce = value;
                        labelColor = banClickedOnce ? MenuColor(MenuColors.DarkRed) : MenuColor(MenuColors.MediumGrey);
                        Description = banClickedOnce ? menu.Translate("Press again to ban player!") : "";
                        menu.infolabelDirty = true;
                        forceKickGreyOut = false;
                    }
                }
            }
            public bool MutePlayer
            {
                get => OnlineManager.lobby.gameMode.mutedPlayers.Contains(player.id.name);
                set
                {
                    string name = player.id.name;
                    if (value != MutePlayer)
                    {
                        if (value)
                        {
                            RainMeadow.Debug($"Added {name} to mute list");
                            OnlineManager.lobby.gameMode.mutedPlayers.Add(name);
                        }
                        else
                        {
                            RainMeadow.Debug($"Removed {name} from mute list");
                            OnlineManager.lobby.gameMode.mutedPlayers.Remove(name);
                        }
                        kickbutton?.UpdateSymbol(ClientMuteSymbol);
                    }
                }
            }
            private string ClientMuteSymbol => MutePlayer ? "FriendA" : "Menu_Symbol_Clear_All";
            public SpectatorOverlay? Overlay
            {
                get => menu as SpectatorOverlay;
            }
            public PlayerButton(SpectatorOverlay menu, MenuObject owner, OnlinePlayer player, List<OnlineCreature> avatars, Vector2 pos, bool canKick = false, Vector2 size = default) : base(menu, owner, player.id.DisplayName, pos, size == default ? new(110, 30) : size)
            {
                this.player = player;
                this.avatars = avatars;
                OnClick += (_) =>
                {
                    try
                    {
                        UnityEngine.Debug.Log(
                            "[SpectatorDbg] click player=" + (player?.id.DisplayName ?? "null")
                            + " avatars=" + (avatars?.Count ?? -1)
                            + " spectatable=" + GetSpectableAvatars().Count());
                    }
                    catch { }
                    OnlineCreature? spectatee = Overlay?.spectatee?.GetOnlineCreature();
                    var spectatable_avatars = GetSpectableAvatars().ToList();
                    if (spectatee is not null)
                    {
                        if (spectatable_avatars.Contains(spectatee))
                        {
                            // iterate to next avatar
                            int index = spectatable_avatars.IndexOf(spectatee);
                            index += 1;
                            index = index % spectatable_avatars.Count;
                            spectatee = spectatable_avatars.ElementAtOrDefault(index);
                        }
                        else
                        {
                            spectatee = spectatable_avatars.FirstOrDefault(x => x.owner == OnlineManager.mePlayer) ?? spectatable_avatars.FirstOrDefault();
                        }
                    }
                    else
                    {
                        spectatee = spectatable_avatars.FirstOrDefault();
                    }

                    if (spectatee is not null)
                    {
                        toggled = true;
                    }

                    Overlay?.SpectatePlayer(spectatee?.creature);
                };
                if (canKick)
                {
                    kickbutton = new(menu, this, "Menu_Symbol_Clear_All", "KICKPLAYER", new(this.size.x + 10, 0));
                    kickbutton.OnClick += (_) =>
                    {
                        if (BanClickedOnce)
                        {
                            BanHammer.BanUser(this.player);
                            menu.PlaySound(SoundID.MENU_Remove_Level);
                            return;
                        }
                        BanClickedOnce = true;
                        menu.PlaySound(SoundID.MENU_Greyed_Out_Button_Clicked);

                    };
                    subObjects.Add(kickbutton);
                }
                if (kickbutton == null && player != OnlineManager.mePlayer)
                {
                    kickbutton = new(menu, this, ClientMuteSymbol, "MUTEPLAYER", new(this.size.x + 10, 0));
                    kickbutton.OnClick += (_) =>
                    {
                        MutePlayer ^= true;
                        menu.PlaySound(MutePlayer ? SoundID.MENU_Checkbox_Check : SoundID.MENU_Checkbox_Uncheck);
                    };
                    subObjects.Add(kickbutton);
                }
                menu.TryMutualBind(this, kickbutton, true);
            }
            public override void RemoveSprites()
            {
                base.RemoveSprites();
                this.ClearMenuObject(ref kickbutton);
            }
            public override void Update()
            {
                base.Update();
                BanClickedOnce = menu.selectedObject == kickbutton && BanClickedOnce;
                if (kickbutton != null)
                    kickbutton.buttonBehav.greyedOut = forceKickGreyOut;
            }

            public bool banClickedOnce, forceKickGreyOut;
            public OnlinePlayer player;

            public IEnumerable<OnlineCreature> GetSpectableAvatars() => avatars.Where(avatar => avatar.isMine || (!avatar.creature.state.dead && (avatar.creature.realizedCreature == null || !avatar.creature.realizedCreature.State.dead)));
            public List<OnlineCreature> avatars;
            public SimplerSymbolButton? kickbutton;
        }
    }
}