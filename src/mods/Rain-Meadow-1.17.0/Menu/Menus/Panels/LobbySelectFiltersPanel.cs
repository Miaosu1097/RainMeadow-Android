using System.Collections.Generic;
using System.Linq;
using Menu;
using Menu.Remix;
using Menu.Remix.MixedUI;
using RainMeadow.UI.Components;
using RainMeadow.UI.Components.Patched;
using UnityEngine;

namespace RainMeadow.UI.Menus.Panels;

class LobbySelectFiltersPanel : PositionedMenuObject, CheckBox.IOwnCheckBox
{
    public delegate void OnFilterUpdateHandler(
        bool publicOnly,
        bool privateOnly,
        int maxPlayers,
        string gamemode,
        string mods,
        bool friendsOnTop,
        bool showFriendMarkers
    );

    public MenuTabWrapper tabWrapper;
    public MenuLabel gamemodeFilterLabel,
        sizeFilterLabel,
        modFilterLabel;
    public OpComboBox2 gamemodeFilterComboBox,
        modFilterComboBox;
    public OpUpdown sizeFilterTextBox;
    public RestorableCheckbox publicLobbiesOnlyCheckBox;
    public RestorableCheckbox privateLobbiesOnlyCheckBox;
    public RestorableCheckbox friendsLobbiesOnTopCheckBox;
    public RestorableCheckbox showFriendMarkersCheckBox;
    public RestorableCheckbox persistFiltersCheckBox;
    public RestorableCheckbox persistCreateConfigCheckBox;
    private bool resetting;

    public event OnFilterUpdateHandler? OnFilterUpdated;

    public int maxLobbySize;
    public bool publicOnly;
    public bool privateOnly;
    public bool friendsOnTop;
    public bool showFriendMarkers;

    public const string PUBLIC_FILTER = "public_lobbies_only";
    public const string PRIVATE_FILTER = "private_lobbies_only";
    public const string FRIENDS_TOP_FILTER = "friends_lobbies_on_top";
    public const string SHOW_FRIEND_MARKERS_FILTER = "show_friend_markers";
    public const string PERSIST_CREATE_FILTER = "persist_lobby_create_config";
    public const string PERSIST_FILTER = "persist_lobby_filters";

    public LobbySelectFiltersPanel(Menu.Menu menu, MenuObject owner, Vector2 pos)
        : base(menu, owner, pos)
    {
        bool persist = PePrefs.PersistLobbyFilters;
        publicOnly = persist && PePrefs.PublicLobbiesOnly;
        privateOnly = persist && PePrefs.PrivateLobbiesOnly;
        if (publicOnly && privateOnly) privateOnly = false;
        friendsOnTop = persist && PePrefs.FriendsLobbiesOnTop;
        showFriendMarkers = !persist || PePrefs.ShowFriendMarkers;
        tabWrapper = new(menu, this);
        int textSpacing = 130; // I'm not even joking this number might not even matter cause this UI keeps doing whatever it wants
        Vector2 positioner = new(145, 450);

        publicLobbiesOnlyCheckBox = new RestorableCheckbox(
            menu,
            this,
            this,
            positioner + new Vector2(58, 0),
            181,
            menu.Translate("Public Lobbies Only"),
            PUBLIC_FILTER,
            description: menu.Translate("Filter for only public lobbies")
        );

        positioner.y -= 40;
        privateLobbiesOnlyCheckBox = new RestorableCheckbox(
            menu,
            this,
            this,
            positioner + new Vector2(58, 0),
            181,
            menu.Translate("Private Lobbies Only"),
            PRIVATE_FILTER,
            description: menu.Translate("Filter for only private lobbies")
        );
        positioner.y -= 40;
        int startMaxPlayers = persist ? PePrefs.LobbyFilterMaxPlayers : 99;
        sizeFilterTextBox = new OpUpdown(
            new Configurable<int>(startMaxPlayers, new ConfigAcceptableRange<int>(0, 99)),
            positioner + new Vector2(40, -5),
            60
        )
        {
            description = menu.Translate("Filter for a maximum lobby size"),
            accept = OpTextBox.Accept.Int,
            maxLength = 2,
        };
        sizeFilterTextBox.OnChange += () =>
        {
            if (maxLobbySize == sizeFilterTextBox.valueInt)
                return;
            maxLobbySize = sizeFilterTextBox.valueInt;
            if (PePrefs.PersistLobbyFilters) PePrefs.LobbyFilterMaxPlayers = maxLobbySize;
            OnFilterChange();
        };
        new PatchedUIelementWrapper(tabWrapper, sizeFilterTextBox);
        maxLobbySize = startMaxPlayers;

        sizeFilterLabel = new MenuLabel(
            menu,
            this,
            menu.Translate("Max Lobby Size"),
            sizeFilterTextBox.pos + new Vector2(textSpacing * -1.5f - 37.5f, 3),
            new Vector2(textSpacing, 20),
            false
        );
        sizeFilterLabel.label.alignment = FLabelAlignment.Left;
        positioner.y -= 40;

        List<ListItem> filterEnumNames =
        [
            .. OpResourceSelector
                .GetEnumNames(null, typeof(OnlineGameMode.OnlineGameModeType))
                .Select(gamemode =>
                {
                    gamemode.displayName = menu.Translate(gamemode.displayName);
                    return gamemode;
                }),
        ];
        filterEnumNames.Add(new ListItem("__any", menu.Translate("Any")));

        string startGamemode = persist ? PePrefs.LobbyFilterGamemode : "__any";
        if (!filterEnumNames.Any(li => li.name == startGamemode)) startGamemode = "__any";
        gamemodeFilterComboBox = new OpComboBox2(
            new Configurable<string>(startGamemode),
            positioner,
            140f,
            filterEnumNames
        )
        {
            description = menu.Translate("Filter for a specific lobby gamemode"),
        };
        gamemodeFilterComboBox.OnChange += () =>
        {
            if (!resetting && PePrefs.PersistLobbyFilters) PePrefs.LobbyFilterGamemode = gamemodeFilterComboBox.value;
            OnFilterChange();
        };

        gamemodeFilterLabel = new(
            menu,
            this,
            menu.Translate("Lobby Gamemode"),
            gamemodeFilterComboBox.pos + new Vector2(textSpacing * -1.5f + 7.5f, 3),
            new Vector2(textSpacing, 20),
            false
        );
        gamemodeFilterLabel.label.alignment = FLabelAlignment.Left;

        positioner.y -= 40;

        List<ListItem> requiredModsList =
        [
            new("Any", menu.Translate("Unfiltered"), 0),
            new("MSC", menu.Translate("MSC"), 1),
            new("Watcher", menu.Translate("Watcher"), 2),
            new("MSC + Watcher", menu.Translate("MSC + Watcher"), 3),
            new("Exact", menu.Translate("Exact order"), 4),
            new("All", menu.Translate("Any order"), int.MaxValue),
        ];

        string[] requiredModIDs = RainMeadowModManager.GetRequiredMods();
        foreach (string id in requiredModIDs)
        {
            if (id == "henpemaz_rainmeadow")
                continue;
            requiredModsList.Add(
                new ListItem(id, "+" + RainMeadowModManager.ModIdToName(id), requiredModsList.Count)
            );
        }

        string startMods = persist ? PePrefs.LobbyFilterMods : "Any";
        if (!requiredModsList.Any(li => li.name == startMods)) startMods = "Any";
        modFilterComboBox = new OpComboBox2(
            new Configurable<string>(startMods),
            positioner,
            140f,
            requiredModsList
        )
        {
            description = menu.Translate("Filter lobbies for specific mods"),
        };
        modFilterComboBox.OnChange += () =>
        {
            if (!resetting && PePrefs.PersistLobbyFilters) PePrefs.LobbyFilterMods = modFilterComboBox.value;
            OnFilterChange();
        };

        modFilterLabel = new MenuLabel(
            menu,
            this,
            menu.Translate("Lobby Mods"),
            modFilterComboBox.pos + new Vector2(-textSpacing - 25, 3), // yeah idk what this positioning is anymore
            new Vector2(textSpacing, 20),
            false
        );
        sizeFilterLabel.label.alignment = FLabelAlignment.Left;

        positioner.y -= 40;
        friendsLobbiesOnTopCheckBox = new RestorableCheckbox(
            menu,
            this,
            this,
            positioner + new Vector2(58, 0),
            181,
            menu.Translate("Friends' lobbies on top"),
            FRIENDS_TOP_FILTER,
            description: menu.Translate("Pin lobbies hosted by Steam friends to the top (other filters still apply)")
        );
        positioner.y -= 40;
        showFriendMarkersCheckBox = new RestorableCheckbox(
            menu,
            this,
            this,
            positioner + new Vector2(58, 0),
            181,
            menu.Translate("Show friend markers"),
            SHOW_FRIEND_MARKERS_FILTER,
            description: menu.Translate("Show the (Friend created) / (Friend joined) markers on lobby cards")
        );
        positioner.y -= 40;
        persistFiltersCheckBox = new RestorableCheckbox(
            menu,
            this,
            this,
            positioner + new Vector2(58, 0),
            181,
            menu.Translate("Persist lobby filters"),
            PERSIST_FILTER,
            description: menu.Translate("Save lobby filter settings (public lobbies only, lobby gamemode, lobby mods) across restarts. Turning this off resets them to defaults and stops saving changes.")
        );
        positioner.y -= 40;
        persistCreateConfigCheckBox = new RestorableCheckbox(
            menu,
            this,
            this,
            positioner + new Vector2(58, 0),
            181,
            menu.Translate("Persist lobby create settings"),
            PERSIST_CREATE_FILTER,
            description: menu.Translate("Save the lobby creation settings (mode, max players, visibility, password, cheats) and reuse them next time")
        );

        new PatchedUIelementWrapper(tabWrapper, gamemodeFilterComboBox);
        new PatchedUIelementWrapper(tabWrapper, modFilterComboBox);
        this.SafeAddSubobjects(
            tabWrapper,
            publicLobbiesOnlyCheckBox,
            privateLobbiesOnlyCheckBox,
            friendsLobbiesOnTopCheckBox,
            showFriendMarkersCheckBox,
            persistFiltersCheckBox,
            persistCreateConfigCheckBox,
            gamemodeFilterLabel,
            sizeFilterLabel,
            modFilterLabel
        );
    }

    public void OnFilterChange() =>
        OnFilterUpdated?.Invoke(
            publicOnly,
            privateOnly,
            sizeFilterTextBox.valueInt,
            gamemodeFilterComboBox.value,
            modFilterComboBox.value,
            friendsOnTop,
            showFriendMarkers
        );

    public override void GrafUpdate(float timeStacker)
    {
        base.GrafUpdate(timeStacker);
        gamemodeFilterLabel.label.color = gamemodeFilterComboBox.colorEdge;
        sizeFilterLabel.label.color = sizeFilterTextBox.rect.colorEdge;
        modFilterLabel.label.color = modFilterComboBox.colorEdge;
    }

    public bool GetChecked(CheckBox box)
    {
        if (box.IDString == PUBLIC_FILTER)
            return publicOnly;
        else if (box.IDString == PRIVATE_FILTER)
            return privateOnly;
        else if (box.IDString == FRIENDS_TOP_FILTER)
            return friendsOnTop;
        else if (box.IDString == SHOW_FRIEND_MARKERS_FILTER)
            return showFriendMarkers;
        else if (box.IDString == PERSIST_CREATE_FILTER)
            return PePrefs.PersistLobbyCreateConfig;
        else if (box.IDString == PERSIST_FILTER)
            return PePrefs.PersistLobbyFilters;
        else
            return false;
    }

    public void SetChecked(CheckBox box, bool c)
    {
        if (box.IDString == PUBLIC_FILTER)
        {
            publicOnly = c;
            if (c) privateOnly = false;
            if (PePrefs.PersistLobbyFilters)
            {
                PePrefs.PublicLobbiesOnly = publicOnly;
                PePrefs.PrivateLobbiesOnly = privateOnly;
            }
        }
        else if (box.IDString == PRIVATE_FILTER)
        {
            privateOnly = c;
            if (c) publicOnly = false;
            if (PePrefs.PersistLobbyFilters)
            {
                PePrefs.PublicLobbiesOnly = publicOnly;
                PePrefs.PrivateLobbiesOnly = privateOnly;
            }
        }
        else if (box.IDString == FRIENDS_TOP_FILTER)
        {
            friendsOnTop = c;
            if (PePrefs.PersistLobbyFilters) PePrefs.FriendsLobbiesOnTop = c;
        }
        else if (box.IDString == SHOW_FRIEND_MARKERS_FILTER)
        {
            showFriendMarkers = c;
            if (PePrefs.PersistLobbyFilters) PePrefs.ShowFriendMarkers = c;
        }
        else if (box.IDString == PERSIST_CREATE_FILTER)
        {
            PePrefs.PersistLobbyCreateConfig = c;
        }
        else if (box.IDString == PERSIST_FILTER)
        {
            PePrefs.PersistLobbyFilters = c;
            if (!c)
            {
                PePrefs.ResetLobbyFilters();
                resetting = true;
                try
                {
                    publicOnly = false;
                    privateOnly = false;
                    friendsOnTop = false;
                    showFriendMarkers = true;
                    sizeFilterTextBox.valueInt = 99;
                    gamemodeFilterComboBox.value = "__any";
                    modFilterComboBox.value = "Any";
                }
                catch { }
                finally { resetting = false; }
            }
            OnFilterChange();
            return;
        }
        OnFilterChange();
    }
}
