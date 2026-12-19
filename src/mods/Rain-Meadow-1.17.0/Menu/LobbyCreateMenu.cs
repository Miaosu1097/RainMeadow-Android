// HACK
using BepInEx;
using Menu;
using Menu.Remix;
using Menu.Remix.MixedUI;
using RainMeadow.UI.Components;
using RWCustom;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Menu.Remix.MixedUI.ValueTypes;

namespace RainMeadow;

public class LobbyCreateMenu : SmartMenu
{
    private OpComboBox2 visibilityDropDown;
    private OpTextBox lobbyLimitNumberTextBox;
    private int maxPlayerCount;
    private OpCheckBox? lobbyCheats;
    private OpCheckBox? lobbyPinnedCheckBox;
    private OpCheckBox? lobbyEventGags;

    private OpComboBox2 meadowTimelineDropdown;

    private SimplerButton createButton;
    private OpComboBox2 modeDropDown;
    private ProperlyAlignedMenuLabel modeDescriptionLabel;
    private ProperlyAlignedMenuLabel timelineDescription;
    private OpTypeBox passwordInputBox;
    private MenuDialogBox? popupDialog;
#if MEADOW_STEAM_GAMEPLAY
    private readonly ManagedSteamGameplay? managedSteam;
#endif
    public override MenuScene.SceneID GetScene => ModManager.MMF ? manager.rainWorld.options.subBackground : MenuScene.SceneID.Landscape_SU;

    public string? meadowTimeline;
    public LobbyCreateMenu(ProcessManager manager) : base(manager, RainMeadow.Ext_ProcessID.LobbyCreateMenu)
    {
#if MEADOW_STEAM_GAMEPLAY
        managedSteam = MatchmakingManager.currentInstance as ManagedSteamGameplay;
#endif
        bool persistCreate = PePrefs.PersistLobbyCreateConfig;
        var startMode = OnlineGameMode.OnlineGameModeType.Meadow;
        if (persistCreate)
        {
            try
            {
                var m = new OnlineGameMode.OnlineGameModeType(PePrefs.CreateLobbyMode, false);
                if (OnlineGameMode.gamemodes.ContainsKey(m)) startMode = m;
            }
            catch { }
        }
        var startVisibility = MatchmakingManager.LobbyVisibility.Public;
        if (persistCreate)
        {
            try
            {
                if (Enum.TryParse<MatchmakingManager.LobbyVisibility>(PePrefs.CreateLobbyVisibility, out var v)) startVisibility = v;
            }
            catch { }
        }
        string startPassword = persistCreate ? PePrefs.CreateLobbyPassword : "";
        int startMaxPlayers = persistCreate ? PePrefs.CreateLobbyMaxPlayers : 4;
        bool startCheats = persistCreate && PePrefs.CreateLobbyCheats;
        // title at the top
        this.scene.AddIllustration(new MenuIllustration(this, this.scene, "illustrations/rainmeadowtitle", Utils.GetMeadowTitleFileName(true), new Vector2(-2.99f, 265.01f), true, false));
        this.scene.AddIllustration(new MenuIllustration(this, this.scene, "illustrations/rainmeadowtitle", Utils.GetMeadowTitleFileName(false), new Vector2(-2.99f, 265.01f), true, false));
        this.scene.flatIllustrations[this.scene.flatIllustrations.Count - 1].sprite.shader = this.manager.rainWorld.Shaders["MenuText"];

        // creation button in bottom right
        createButton = new SimplerButton(this, mainPage, Translate("CREATE!"), new Vector2(1056f, 50f), new Vector2(110f, 30f));
        createButton.OnClick += CreateLobby;
        mainPage.subObjects.Add(createButton);

        // game mode selection in top center
        var where = new Vector2(523f, 550);
        var modeLabel = new ProperlyAlignedMenuLabel(this, mainPage, Translate("Mode:"), where, new Vector2(200, 20f), false);
        mainPage.subObjects.Add(modeLabel);
        where.x += 80;
        modeDropDown = new OpComboBox2(new Configurable<OnlineGameMode.OnlineGameModeType>(startMode), where, 160, OpResourceSelector.GetEnumNames(null, typeof(OnlineGameMode.OnlineGameModeType)).Select(li => { li.displayName = Translate(li.displayName); return li; }).ToList()) { colorEdge = MenuColorEffect.rgbWhite };
        modeDropDown.OnChanged += UpdateModeDescription;
        new UIelementWrapper(this.tabWrapper, modeDropDown);
        where.x -= 80;
        where.y -= 35;
        modeDescriptionLabel = new ProperlyAlignedMenuLabel(this, mainPage, "", where, new Vector2(0, 20f), false);
        mainPage.subObjects.Add(modeDescriptionLabel);

        // visibility setting in upper center
        where.y -= 45;
        var visibilityLabel = new ProperlyAlignedMenuLabel(this, mainPage, Translate("Visibility:"), where, new Vector2(200, 20f), false);
        mainPage.subObjects.Add(visibilityLabel);
        where.x += 80;
        visibilityDropDown = new OpComboBox2(new Configurable<MatchmakingManager.LobbyVisibility>(startVisibility), where, 160, OpResourceSelector.GetEnumNames(null, typeof(MatchmakingManager.LobbyVisibility)).Select(li => { li.displayName = Translate(li.displayName); return li; }).ToList()) { colorEdge = MenuColorEffect.rgbWhite };
        new UIelementWrapper(this.tabWrapper, visibilityDropDown);


        where.y -= 45;
        where.x -= 80;
        mainPage.subObjects.Add(
            new ProperlyAlignedMenuLabel(this, mainPage, Translate("Password:"), where, new Vector2(200, 20f), false)
        );
        where.x += 160;
        passwordInputBox = new OpTypeBox(new Configurable<string>(startPassword), where, 160f)
        {
            accept = OpTextBox.Accept.StringASCII,
            allowSpace = true,
            defaultValue = "",
            description = Utils.Translate("Lobby Password"),
            password = RainMeadow.rainMeadowOptions.StreamerMode.Value == RainMeadowOptions.StreamMode.Me || RainMeadow.rainMeadowOptions.StreamerMode.Value == RainMeadowOptions.StreamMode.Everyone,
        };
        passwordInputBox.PosX = modeDropDown.pos.x;
        passwordInputBox.label.text = Utils.Translate("Password");
        new UIelementWrapper(this.tabWrapper, passwordInputBox);
        if (!string.IsNullOrEmpty(startPassword)) passwordInputBox.value = startPassword;

        // lobby limit setting in bottom center
        where.x -= 160;
        where.y -= 45;
        var limitNumberLabel = new ProperlyAlignedMenuLabel(this, mainPage, Translate("Player max:"), where, new Vector2(400, 20f), false);
        mainPage.subObjects.Add(limitNumberLabel);
        where.x += 80;
        where.y -= 5;
        lobbyLimitNumberTextBox = new OpTextBox(new Configurable<int>(maxPlayerCount = startMaxPlayers), where, 160f)
        {
            accept = OpTextBox.Accept.Int,
            maxLength = 2,
            description = Utils.Translate("Maximum number of players that can be in the lobby (up to 32)"),
        };
        new UIelementWrapper(this.tabWrapper, lobbyLimitNumberTextBox);
        where.y += 5;
        where.x += 80;

        //Timeline selection dropdown
        where.x -= 160;
        where.y -= 45;
        timelineDescription = new ProperlyAlignedMenuLabel(this, mainPage, Translate("Timeline:"), where, new Vector2(200, 20f), false);
        mainPage.subObjects.Add(timelineDescription);
        where.x += 80;
        where.y -= 5;
        meadowTimeline = SlugcatStats.Name.White.value;

        var filteredList = OpResourceSelector.GetEnumNames(null, typeof(SlugcatStats.Name))
            .Where(li =>
            {
                var name = (SlugcatStats.Name)ExtEnumBase.Parse(typeof(SlugcatStats.Name), li.name, false);
                // Include eg boi
                return !SlugcatStats.HiddenOrUnplayableSlugcat(name) || (ModManager.MSC && name == MoreSlugcats.MoreSlugcatsEnums.SlugcatStatsName.Sofanthiel);
            })
            .Select(li =>
            {
                li.displayName = Translate(li.displayName);
                return li;
            })
            .ToList();

        meadowTimelineDropdown = new OpComboBox2(
            new Configurable<string>(meadowTimeline),
            where,
            160,
            filteredList
        )
        { colorEdge = MenuColorEffect.rgbWhite };
        meadowTimelineDropdown.OnChanged += UpdateMeadowTimeline;
        new UIelementWrapper(this.tabWrapper, meadowTimelineDropdown);

        where.x -= 80;
        where.y -= 45;
        mainPage.subObjects.Add(new ProperlyAlignedMenuLabel(this, mainPage, Translate("Cheats:"), where, new Vector2(400, 20f), false));
        where.x += 80;
        where.y -= 5;
        lobbyCheats = new OpCheckBox(new Configurable<bool>(startCheats), where)
        {
            description = Utils.Translate("If enabled, players will be allowed to use most Dev Tools cheats. Use with caution."),
        };
        new UIelementWrapper(this.tabWrapper, lobbyCheats);
        where.y += 5;

        if (MatchmakingManager.currentInstance.IsTrustedCommunity(OnlineManager.mePlayer.id))
        {
            where.x -= 80;
            where.y -= 45;
            mainPage.subObjects.Add(new ProperlyAlignedMenuLabel(this, mainPage, Translate("Pinned:"), where, new Vector2(400, 20f), false));
            where.x += 80;
            where.y -= 5;
            lobbyPinnedCheckBox = new OpCheckBox(new Configurable<bool>(false), where);
            new UIelementWrapper(this.tabWrapper, lobbyPinnedCheckBox);
            where.y += 5;
        }
        if (SpecialEvents.IsSpecialEvent)
        {
            where.x -= 80;
            where.y -= 45;
            mainPage.subObjects.Add(new ProperlyAlignedMenuLabel(this, mainPage, Translate("Events:"), where, new Vector2(400, 20f), false));
            where.x += 80;
            where.y -= 5;
            lobbyEventGags = new OpCheckBox(new Configurable<bool>(false), where)
            {
                description = Translate("If enabled, special events & actions will occur in the lobby"),
                colorEdge = RainWorld.SaturatedGold,
                colorFill = Color.Lerp(RainWorld.SaturatedGold, Color.black, 0.5f)
            };
            new UIelementWrapper(this.tabWrapper, lobbyEventGags);
            where.y += 5;
        }



        // display version
        MenuLabel versionLabel = new MenuLabel(this, pages[0], $"{Utils.Translate("Rain Meadow Version:")} {RainMeadow.MeadowVersionStr}", new Vector2((1336f - manager.rainWorld.screenSize.x) / 2f + 20f, manager.rainWorld.screenSize.y - 768f), new Vector2(200f, 20f), false, null);
        versionLabel.size = new Vector2(versionLabel.label.textRect.width, versionLabel.size.y);
        mainPage.subObjects.Add(versionLabel);

        if (backObject is SimplerButton backButton) backButton.menuLabel.text = Utils.Translate("CANCEL");

        UpdateModeDescription();
        CreateElementBindings();


        MatchmakingManager.OnLobbyJoined += OnLobbyJoined;
    }

    public void OnLobbyJoined(bool ok, string error = "")
    {
        if (popupDialog is not DialogBoxAsyncWait)
            return;

        if (!ok)
        {
            ShowErrorDialog(error);
        }
        else
        {
            OnlineManager.lobby.cheats = lobbyCheats?.GetValueBool() ?? false;
            OnlineManager.lobby.eventGags = lobbyEventGags?.GetValueBool() ?? false;
            OnlineManager.lobby.meadowTimeline = this.meadowTimeline;

            MatchmakingManager.currentInstance.UpdateLobbyCampaign(meadowTimeline ?? "");
        }
    }

    public override void Init()
    {
        base.Init();
        selectedObject = modeDropDown.wrapper;
    }

    private void UpdateModeDescription()
    {
        modeDescriptionLabel.text = Custom.ReplaceLineDelimeters(Translate(OnlineGameMode.OnlineGameModeType.descriptions[new OnlineGameMode.OnlineGameModeType(modeDropDown.value)]));
        if (modeDropDown.value == OnlineGameMode.OnlineGameModeType.Meadow.value)
        {
            meadowTimelineDropdown.greyedOut = false;
        }
        else
        {
            meadowTimelineDropdown.greyedOut = true;
            meadowTimeline = "";
        }

        if (modeDropDown.value == OnlineGameMode.OnlineGameModeType.Expedition.value && !ModManager.Expedition)
        {
            if (!createButton.buttonBehav.greyedOut)
            {
                visibilityDropDown.greyedOut = true;
                passwordInputBox.greyedOut = true;
                lobbyLimitNumberTextBox.greyedOut = true;
                lobbyCheats.greyedOut = true;
                createButton.buttonBehav.greyedOut = true;

                ShowErrorDialog(Utils.Translate("Expedition mod needs to be enabled on remix")); // needs a better text
            }
        }
        else
        {
            if (createButton.buttonBehav.greyedOut)
            {
                visibilityDropDown.greyedOut = false;
                passwordInputBox.greyedOut = false;
                lobbyLimitNumberTextBox.greyedOut = false;
                lobbyCheats.greyedOut = false;
                createButton.buttonBehav.greyedOut = false;
            }
        }
    }

    private void UpdateMeadowTimeline()
    {
        meadowTimeline = SlugcatStats.SlugcatToTimeline(new SlugcatStats.Name(meadowTimelineDropdown.value)).value;
        RainMeadow.Debug($"Selected Meadow Timeline: {meadowTimeline}");
    }
    public void CreateElementBindings()
    {
        //Column; enforce element order, and fix/adjust left/right binds.
        List<MenuObject> VerticalElements = [modeDropDown.wrapper, visibilityDropDown.wrapper, passwordInputBox.wrapper, lobbyLimitNumberTextBox.wrapper, meadowTimelineDropdown.wrapper];
        if (lobbyCheats != null) { VerticalElements.Add(lobbyCheats.wrapper); }
        if (lobbyPinnedCheckBox != null) { VerticalElements.Add(lobbyPinnedCheckBox.wrapper); }
        if (lobbyEventGags != null) { VerticalElements.Add(lobbyEventGags.wrapper); }
        Extensions.TrySequentialMutualBind(this, VerticalElements, bottomTop: true, loopLastIndex: true, reverseList: true);
        Extensions.TryMassBind(VerticalElements, backObject, left: true);
        Extensions.TryMassBind(VerticalElements, createButton, right: true);
        //Bottom row; enforce element order and fix/adjust up/down binds.
        List<MenuObject> BottomRowElements = [backObject, createButton];
        Extensions.TryMassBind(BottomRowElements, VerticalElements.Last(), top: true);
        Extensions.TryMassBind(BottomRowElements, VerticalElements.First(), bottom: true);
        Extensions.TryMutualBind(this, backObject, createButton, leftRight: true);
    }

    private bool ManagedSteamUsable()
    {
#if MEADOW_STEAM_GAMEPLAY
        try
        {
            if (managedSteam == null) return false;
            if (!MatchmakingManager.instances.TryGetValue(MatchmakingManager.currentDomain, out var inst)) return false;
            return ReferenceEquals(inst, managedSteam) && managedSteam.Session.IsConnected;
        }
        catch { return false; }
#else
        return false;
#endif
    }
    private void CreateLobby(SimplerButton obj)
    {
        if (popupDialog != null)
            return;
#if MEADOW_STEAM_GAMEPLAY
        if (ManagedSteamUsable() && managedSteam!.HasPendingRoomOperation == true)
            return;
#endif

        ShowLoadingDialog("Creating lobby...");
        ApplyLobbyLimit();
        try
        {
            if (PePrefs.PersistLobbyCreateConfig)
            {
                PePrefs.CreateLobbyMode = modeDropDown.value;
                PePrefs.CreateLobbyVisibility = visibilityDropDown.value;
                PePrefs.CreateLobbyPassword = passwordInputBox.value ?? "";
                PePrefs.CreateLobbyMaxPlayers = maxPlayerCount;
                PePrefs.CreateLobbyCheats = lobbyCheats?.GetValueBool() ?? false;
            }
        }
        catch { }
        RainMeadow.Debug($"Creating a lobby with a max player limit of {maxPlayerCount}");
        RequestLobbyCreate();
    }

    private void ApplyLobbyLimit()
    {
        maxPlayerCount = Mathf.Clamp(lobbyLimitNumberTextBox.valueInt, 2, 32);
        lobbyLimitNumberTextBox.valueInt = maxPlayerCount;
    }

    private void RequestLobbyCreate()
    {
        RainMeadow.DebugMe();
        Enum.TryParse<MatchmakingManager.LobbyVisibility>(visibilityDropDown.value, out var value);
        string? password = passwordInputBox.value.IsNullOrWhiteSpace() ? null : passwordInputBox.value;
        bool pinned = lobbyPinnedCheckBox?.GetValueBool() ?? false;
#if MEADOW_STEAM_GAMEPLAY
        if (ManagedSteamUsable())
        {
            managedSteam!.CreateHostedLobby(value, modeDropDown.value, password, maxPlayerCount, pinned, meadowTimeline);
            return;
        }
        // Steam 未登录或中途掉线：回退到局域网创建
        try
        {
            if (MatchmakingManager.currentDomain == MatchmakingManager.MatchMakingDomain.Steam)
                MatchmakingManager.currentDomain = MatchmakingManager.MatchMakingDomain.LAN;
        }
        catch { }
        if (MatchmakingManager.instances.TryGetValue(MatchmakingManager.MatchMakingDomain.LAN, out var lanManager) && lanManager != null)
        {
            lanManager.CreateLobby(value, modeDropDown.value, password, maxPlayerCount, pinned);
            return;
        }
#endif
        MatchmakingManager.currentInstance.CreateLobby(value, modeDropDown.value, password, maxPlayerCount, pinned);
    }

    private void ShowLoadingDialog(string text)
    {
        if (popupDialog != null) HideDialog();

        text = Utils.Translate(text);

        popupDialog = new DialogBoxAsyncWait(this, mainPage, text, new Vector2(manager.rainWorld.options.ScreenSize.x / 2f - 240f + (1366f - manager.rainWorld.options.ScreenSize.x) / 2f, 224f), new Vector2(480f, 320f));
        mainPage.subObjects.Add(popupDialog);
    }

    private void ShowErrorDialog(string error)
    {
        if (popupDialog != null) HideDialog();
        try { string t = Utils.Translate(error); if (!string.IsNullOrEmpty(t)) error = t; } catch { }

        popupDialog = new DialogBoxNotify(this, mainPage, error, "HIDE_DIALOG", new Vector2(manager.rainWorld.options.ScreenSize.x / 2f - 240f + (1366f - manager.rainWorld.options.ScreenSize.x) / 2f, 224f), new Vector2(480f, 320f));
        mainPage.subObjects.Add(popupDialog);
    }

    private void HideDialog()
    {
        if (popupDialog == null) return;

        mainPage.RemoveSubObject(popupDialog);
        popupDialog.RemoveSprites();
        popupDialog = null;
    }

    public override void Singal(MenuObject sender, string message)
    {
        base.Singal(sender, message);
        if (message == "HIDE_DIALOG") HideDialog();
    }

#if MEADOW_STEAM_GAMEPLAY
    public override void OnBack(SimplerButton obj)
    {
        managedSteam?.CancelPendingCreation();
        base.OnBack(obj);
    }
#endif

    public override void ShutDownProcess()
    {
#if MEADOW_STEAM_GAMEPLAY
        managedSteam?.CancelPendingCreation();
#endif
        base.ShutDownProcess();
        MatchmakingManager.OnLobbyJoined -= OnLobbyJoined;
    }
}
