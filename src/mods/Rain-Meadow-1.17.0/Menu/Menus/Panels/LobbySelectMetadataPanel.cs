using System;
using System.Collections.Generic;
using System.Linq;
using Menu;
using Menu.Remix;
using RainMeadow.UI.Components;
using RainMeadow.UI.Components.Base;
using UnityEngine;

namespace RainMeadow.UI.Menus.Panels;

public class LobbySelectMetadataPanel : PositionedMenuObject
{
    public MenuTabWrapper tabWrapper;
    public ProperlyAlignedMenuLabel lobbyNameLabel,
        gamemodeLabel,
        hasPasswordLabel,
        playerCountLabel;
    public TextScroller highImpactModsTextScroller;
    public PositionedSprite separator;
    public PositionedSlugIcon timelineIcon;

    public event Action? OnAlbumClicked;
    public string? albumFile;
    public AlbumButton? albumButton;
    public List<ProperlyAlignedMenuLabel> albumLabels = [];
    public SimplerButton? albumPrevButton, albumPlayPauseButton, albumNextButton;
    public ProperlyAlignedMenuLabel? nowPlayingLabel;
    private readonly List<MenuLabel> tipLabels = new();
    private string? tipText;
    private float albumRowY = 150f;
    public event Action? OnAlbumPrev;
    public event Action? OnAlbumNext;
    public event Action? OnAlbumPlayPause;
    private bool albumPlaying = true;

    public LobbySelectMetadataPanel(
        Menu.Menu menu,
        MenuObject owner,
        Vector2 pos,
        string? albumFile = null
    )
        : base(menu, owner, pos)
    {
        this.albumFile = albumFile;

        ProperlyAlignedMenuLabel EmptyLabel() =>
            new(menu, this, "", Vector2.zero, Vector2.zero, false);

        tabWrapper = new MenuTabWrapper(menu, this);

        highImpactModsTextScroller = new TextScroller(
            menu,
            this,
            Vector2.zero,
            new Vector2(250, 198),
            sliderSizeYOffset: -5
        )
        {
            greyOutWhenNoScroll = true,
        };
        highImpactModsTextScroller.Container.isVisible = false;

        lobbyNameLabel = new ProperlyAlignedMenuLabel(
            menu,
            this,
            menu.Translate("No Lobby Selected"),
            new Vector2(20, 460),
            Vector2.zero,
            true
        );
        gamemodeLabel = EmptyLabel();
        hasPasswordLabel = EmptyLabel();
        playerCountLabel = EmptyLabel();

        timelineIcon = new PositionedSlugIcon(menu, this, Vector2.zero, "");

        separator = new PositionedSprite(
            menu,
            this,
            new Vector2(10, 405),
            new FSprite("pixel")
            {
                alpha = 0,
                color = Menu.Menu.MenuRGB(Menu.Menu.MenuColors.DarkGrey),
                scaleY = 2,
                scaleX = 280,
            }
        );

        subObjects.AddRange([
            tabWrapper,
            lobbyNameLabel,
            gamemodeLabel,
            hasPasswordLabel,
            playerCountLabel,
            timelineIcon,
            separator,
            highImpactModsTextScroller,
        ]);

        ShowAlbum();
    }

    public void ShowAlbum()
    {
        if (albumFile == null || albumButton != null)
            return;

        string[] captionLines = MenuHelpers.SmartSplitIntoStrings(
            menu.Translate("Listen to the official Rain Meadow album while waiting for your friends!"),
            240,
            false
        );
        const float CaptionTopY = 430f;
        const float CaptionLineHeight = 15f;
        const float CaptionToButtonGap = 15f;
        for (int i = 0; i < captionLines.Length; i++)
        {
            ProperlyAlignedMenuLabel line = new(
                menu,
                this,
                captionLines[i].TrimEnd(),
                new Vector2(20, CaptionTopY - CaptionLineHeight * i),
                Vector2.zero,
                false
            );
            albumLabels.Add(line);
            subObjects.Add(line);
        }

        albumButton = new AlbumButton(
            menu,
            this,
            new Vector2(50, 0),
            200f,
            albumFile,
            menu.Translate("Listen to the Rain Meadow soundtrack")
        );
        float captionBottomY =
            CaptionTopY - CaptionLineHeight * Math.Max(captionLines.Length - 1, 0) - CaptionLineHeight / 2f;
        albumButton.pos.y = captionBottomY - CaptionToButtonGap - albumButton.size.y;
        albumButton.OnClick += _ => OnAlbumClicked?.Invoke();
        subObjects.Add(albumButton);

        // 唱片下方：上一首 / 播放暂停 / 下一首
        float rowY = albumButton.pos.y - 84f;
        float buttonW = 64f, buttonH = 26f, gap = 6f;
        float rowW = buttonW * 3f + gap * 2f;
        float startX = albumButton.pos.x + (albumButton.size.x - rowW) / 2f;
        albumPrevButton = new SimplerButton(menu, this, menu.Translate("Prev"), new Vector2(startX, rowY), new Vector2(buttonW, buttonH));
        albumPrevButton.OnClick += _ => OnAlbumPrev?.Invoke();
        albumPlayPauseButton = new SimplerButton(menu, this, menu.Translate(albumPlaying ? "Pause" : "Play"), new Vector2(startX + buttonW + gap, rowY), new Vector2(buttonW, buttonH));
        albumPlayPauseButton.OnClick += _ => OnAlbumPlayPause?.Invoke();
        albumNextButton = new SimplerButton(menu, this, menu.Translate("Next"), new Vector2(startX + (buttonW + gap) * 2f, rowY), new Vector2(buttonW, buttonH));
        albumNextButton.OnClick += _ => OnAlbumNext?.Invoke();
        subObjects.AddRange([albumPrevButton, albumPlayPauseButton, albumNextButton]);
        nowPlayingLabel = new ProperlyAlignedMenuLabel(menu, this, "", new Vector2(20, rowY - 26f), new Vector2(250, 20), false);
        subObjects.Add(nowPlayingLabel);
        albumRowY = rowY;
        RebuildTipLabels();
        albumButton.Paused = !albumPlaying;
    }

    public void SetAlbumFile(string? newFile)
    {
        if (string.IsNullOrEmpty(newFile)) return;
        if (newFile == albumFile) return;
        albumFile = newFile;
        if (albumButton == null) return;
        try
        {
            albumButton.SetNewImage("", newFile);
            albumButton.spin = 0f;
            albumButton.lastSpin = 0f;
            albumButton.Paused = !albumPlaying;
        }
        catch (Exception e)
        {
            RainMeadow.Warn("album image swap failed: " + e.Message);
            ReplaceAlbumButton();
        }
    }

    public void SetTip(string? text)
    {
        tipText = text ?? "";
        RebuildTipLabels();
    }

    private void ClearTipLabels()
    {
        for (int i = 0; i < tipLabels.Count; i++)
        {
            tipLabels[i].RemoveSprites();
            RemoveSubObject(tipLabels[i]);
        }
        tipLabels.Clear();
    }

    private void RebuildTipLabels()
    {
        ClearTipLabels();
        if (string.IsNullOrEmpty(tipText)) return;
        const float MaxWidth = 244f;
        const int MaxLines = 3;
        var lines = new List<string>();
        var cur = new System.Text.StringBuilder();
        for (int i = 0; i < tipText!.Length; i++)
        {
            char c = tipText[i];
            if (c == '\n') { lines.Add(cur.ToString()); cur.Length = 0; continue; }
            string test = cur.ToString() + c;
            float w;
            try { w = Menu.Remix.MixedUI.LabelTest.GetWidth(test, false); }
            catch { w = test.Length * 12f; }
            if (cur.Length > 0 && w > MaxWidth) { lines.Add(cur.ToString()); cur.Length = 0; }
            cur.Append(c);
        }
        if (cur.Length > 0) lines.Add(cur.ToString());
        int count = Math.Min(lines.Count, MaxLines);
        for (int i = 0; i < count; i++)
        {
            string line = lines[i];
            if (i == MaxLines - 1 && lines.Count > MaxLines) line += "...";
            var lbl = new MenuLabel(menu, this, line, new Vector2(150f, albumRowY - 50f - 17f * i), Vector2.zero, false);
            lbl.label.alignment = FLabelAlignment.Center;
            lbl.label.color = new Color(0.7f, 0.7f, 0.7f);
            subObjects.Add(lbl);
            tipLabels.Add(lbl);
        }
    }

    private void ReplaceAlbumButton()
    {
        if (albumButton == null) return;
        Vector2 oldPos = albumButton.pos;
        if (menu.selectedObject == albumButton) menu.selectedObject = null;
        albumButton.RemoveSprites();
        RemoveSubObject(albumButton);
        albumButton = null;
        albumButton = new AlbumButton(menu, this, oldPos, 200f, albumFile, menu.Translate("Listen to the Rain Meadow soundtrack"));
        albumButton.OnClick += _ => OnAlbumClicked?.Invoke();
        albumButton.Paused = !albumPlaying;
        subObjects.Add(albumButton);
    }

    public void SetNowPlaying(string? songName, bool paused)
    {
        if (nowPlayingLabel == null) return;
        string name = string.IsNullOrEmpty(songName) ? menu.Translate("None") : songName;
        string text = menu.Translate("Now playing:") + " " + name;
        if (paused) text += " [" + menu.Translate("Pause") + "]";
        if (nowPlayingLabel.text != text) nowPlayingLabel.text = text;
    }

    public void SetAlbumPlaying(bool playing)
    {
        if (albumPlaying == playing) return;
        albumPlaying = playing;
        if (albumPlayPauseButton != null) albumPlayPauseButton.menuLabel.text = menu.Translate(playing ? "Pause" : "Play");
        if (albumButton != null) albumButton.Paused = !playing;
    }

    public void HideAlbum()
    {
        if (albumButton != null)
        {
            if (menu.selectedObject == albumButton)
                menu.selectedObject = null;
            albumButton.RemoveSprites();
            RemoveSubObject(albumButton);
            albumButton = null;
        }
        foreach (ProperlyAlignedMenuLabel line in albumLabels)
        {
            line.RemoveSprites();
            RemoveSubObject(line);
        }
        albumLabels.Clear();
        foreach (SimplerButton? btn in new[] { albumPrevButton, albumPlayPauseButton, albumNextButton })
        {
            if (btn == null) continue;
            if (menu.selectedObject == btn) menu.selectedObject = null;
            btn.RemoveSprites();
            RemoveSubObject(btn);
        }
        albumPrevButton = albumPlayPauseButton = albumNextButton = null;
        if (nowPlayingLabel != null)
        {
            nowPlayingLabel.RemoveSprites();
            RemoveSubObject(nowPlayingLabel);
            nowPlayingLabel = null;
        }
        ClearTipLabels();
    }

    public void UpdateLobbyInfo(LobbyInfo lobbyInfo)
    {
        HideAlbum();
        string[] splitName = MenuHelpers.SmartSplitIntoStrings(lobbyInfo.name, 260, true);
        int nameLineCountSpacingMultiplier = Math.Min(splitName.Length, 3) - 1;
        string name = "";
        for (int i = 0; i <= nameLineCountSpacingMultiplier; i++)
        {
            if (i == 2 && splitName.Length > 3)
                name += splitName[i] + "...";
            else
                name += splitName[i] + "\n";
        }

        Vector2 positioner = new(20, 460 - 30 * nameLineCountSpacingMultiplier);
        Vector2 spacing = new(0, -15);

        lobbyNameLabel.text = name;
        lobbyNameLabel.pos = positioner;

        gamemodeLabel.text = AndroidTranslations.T(lobbyInfo.mode);
if (lobbyInfo.activeTimeline != "")
                gamemodeLabel.text +=
                    $" - {AndroidTranslations.T(SlugcatStats.getSlugcatName(new SlugcatStats.Name(lobbyInfo.activeTimeline)))}";
        gamemodeLabel.pos = positioner + spacing;

        hasPasswordLabel.text = menu.Translate(lobbyInfo.hasPassword ? "Private" : "Public");
        hasPasswordLabel.pos = positioner + spacing * 2;

        playerCountLabel.text = menu.Translate("<PLAYER_COUNT>/<MAX_PLAYERS> Players")
            .Replace("<PLAYER_COUNT>", lobbyInfo.playerCount.ToString())
            .Replace("<MAX_PLAYERS>", lobbyInfo.maxPlayerCount.ToString());
        playerCountLabel.pos = positioner + spacing * 3;

        timelineIcon.pos = positioner + spacing * 3 + new Vector2(235, 0);
        timelineIcon.DrawScugSprites(lobbyInfo.activeTimeline);

        separator.pos = new Vector2(10, 405 - 30 * nameLineCountSpacingMultiplier);
        separator.Sprite.alpha = 1;

        highImpactModsTextScroller.pos = new Vector2(30, 180 - 30 * nameLineCountSpacingMultiplier);

        UpdateModTextSections(lobbyInfo.requiredMods.Split('\n'), lobbyInfo.bannedMods.Split('\n'), lobbyInfo.WhitelistModArray);
    }

    public void UpdateModTextSections(string[] requiredMods, string[] bannedMods, string[] whitelistMods)
    {
        highImpactModsTextScroller.RemoveAllButtons();

        if (whitelistMods.Length == 0 &&requiredMods.Length == 1 && requiredMods.Contains("henpemaz_rainmeadow"))
        {
            highImpactModsTextScroller.Container.isVisible = false;
            return;
        }

        highImpactModsTextScroller.Container.isVisible = true;

        List<string> modIdsToEnable = RainMeadowModManager.ModsToEnable(requiredMods);
        List<string> modIdsToDisable = RainMeadowModManager.ModsToDisable(requiredMods, bannedMods, whitelistMods);

        modIdsToEnable.RemoveAll(string.IsNullOrEmpty);
        modIdsToDisable.RemoveAll(string.IsNullOrEmpty);

        List<bool> modsEnabledByIndex = ModManager.InstalledMods.ConvertAll(mod => mod.enabled);
        List<string> modNamesToEnable = [],
            modNamesToDisable = [],
            modsToInstall = [],
            missingDLCs = [];

        foreach (string id in modIdsToEnable)
        {
            int index = ModManager.InstalledMods.FindIndex(mod => mod.id == id);
            if (index == -1)
            {
                modsToInstall.Add(id);
                continue;
            }
            modsEnabledByIndex[index] = true;
            modNamesToEnable.Add(ModManager.InstalledMods[index].LocalizedName);
        }

        RainMeadowModManager.AddDisabledDependents(modIdsToDisable);

        // this has to be paranoia
        modIdsToDisable.RemoveAll(string.IsNullOrEmpty);

        foreach (string id in modIdsToDisable)
        {
            int index = ModManager.InstalledMods.FindIndex(mod => mod.id == id);
            if (index == -1)
            {
                RainMeadow.Debug($"Couldn't find instance of {id} in InstalledMods??");
                continue;
            }

            modsEnabledByIndex[index] = false;
            modNamesToDisable.Add(ModManager.InstalledMods[index].LocalizedName);
        }

        // there's checking, there's redundancy, and then there's whatever this is
        modNamesToEnable.RemoveAll(string.IsNullOrEmpty);
        modNamesToDisable.RemoveAll(string.IsNullOrEmpty);
        modsToInstall.RemoveAll(string.IsNullOrEmpty);

        for (int i = 0; i < modsEnabledByIndex.Count; i++)
            if (modsEnabledByIndex[i] && ModManager.InstalledMods[i].DLCMissing)
                missingDLCs.Add(ModManager.InstalledMods[i].LocalizedName);

        void AddModTextSection(List<string> modNames, string headerText)
        {
            if (modNames.Count == 0)
                return;
            highImpactModsTextScroller.AddText(menu.Translate(headerText), true);
            highImpactModsTextScroller.AddText(modNames);
            highImpactModsTextScroller.AddBlankLine();
        }

        AddModTextSection(missingDLCs, "Missing DLCs");
        AddModTextSection(modsToInstall, "Mods to Install");
        AddModTextSection(modNamesToEnable, "Mods to Enable");
        AddModTextSection(modNamesToDisable, "Mods to Disable");

        List<string> installedModIds = ModManager.InstalledMods.ConvertAll(mod => mod.id);

        highImpactModsTextScroller.AddText(menu.Translate("Lobby Mods"), true);
        highImpactModsTextScroller.AddText(
            requiredMods
                .SkipWhile(string.IsNullOrEmpty)
                .Select(id =>
                    ModManager.InstalledMods.FirstOrDefault(mod => mod.id == id)?.LocalizedName
                    ?? id
                )
        );
    }

    public void ClearLobbyInfo()
    {
        lobbyNameLabel.text = menu.Translate("No Lobby Selected");
        lobbyNameLabel.pos.y = 460;
        gamemodeLabel.text = "";
        hasPasswordLabel.text = "";
        playerCountLabel.text = "";
        timelineIcon.ClearSprites();
        separator.Sprite.alpha = 0;
        highImpactModsTextScroller.RemoveAllButtons();
        highImpactModsTextScroller.Container.isVisible = false;
        ShowAlbum();
    }
}
