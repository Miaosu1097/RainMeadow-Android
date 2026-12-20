using System;
using System.Linq;
using UnityEngine;
using RWCustom;
namespace RainMeadow;
/// <summary>PE 独有：屏幕浮动按钮基类（名称 / 旁观），与聊天按钮同风格。</summary>
internal abstract class AndroidHudButtonBase : MonoBehaviour
{
    private RainWorldGame game = null!;
    private string label = "";
    private GUIStyle? style;
    private int? finger;
    private float ignoreMouseUntil;
    private bool hidden;
    private bool hiddenLoaded;
    private string HiddenPrefKey => "hud_hidden_" + GetType().Name;
    private Func<bool>? activeCheck;
    protected abstract int XPct { get; }
    protected abstract int YPct { get; }
    protected abstract int ScalePct { get; }
    protected abstract int AlphaPct { get; }
    protected abstract KeyCode ToggleKey { get; }
    protected abstract bool Enabled { get; }
    protected abstract bool PassThrough { get; }
    protected static bool FlickerOnPress { get { try { return RainMeadow.rainMeadowOptions?.ButtonFlickerOnPress?.Value ?? true; } catch { return true; } } }
    protected abstract void OnPressed();
    internal void Bind(Func<bool> active) { activeCheck = active; }
    private void LoadHiddenState()
    {
        if (hiddenLoaded) return;
        hiddenLoaded = true;
        try { hidden = PePrefs.GetString(HiddenPrefKey, "0") == "1"; } catch { hidden = false; }
    }
    private void SaveHiddenState()
    {
        hiddenLoaded = true;
        try { PePrefs.SetString(HiddenPrefKey, hidden ? "1" : "0"); } catch { }
    }
    private bool SafeActive()
    {
        try { return activeCheck == null || activeCheck(); }
        catch { return false; }
    }
    internal void Initialize(RainWorldGame g, string text)
    {
        game = g;
        label = text;
    }
    private Rect Bounds
    {
        get
        {
            Rect area = Screen.safeArea;
            float height = Mathf.Max(8f, area.height * 0.055f * Mathf.Clamp(ScalePct, 20, 250) / 100f);
            float width = height * 2.6f;
            float cx = area.xMin + area.width * Mathf.Clamp(XPct, 0, 100) / 100f;
            cx = Mathf.Clamp(cx, area.xMin + width / 2f, area.xMax - width / 2f);
            float travel = Mathf.Max(0f, area.height - height);
            float y = Screen.height - area.yMin - height - travel * Mathf.Clamp(YPct, 0, 100) / 100f;
            return new Rect(cx - width / 2f, y, width, height);
        }
    }
    private static bool InGame
    {
        get
        {
            try { return Custom.rainWorld?.processManager?.currentMainLoop is RainWorldGame; }
            catch { return false; }
        }
    }
    private void OnGUI()
    {
        LoadHiddenState();
        if (hidden || !Enabled || !InGame || !SafeActive()) return;
        if (FlickerOnPress && finger != null) return;
        if (!PassThrough) { if (Event.current.type == EventType.Repaint) Draw(); return; }
        if (Event.current.type == EventType.MouseDown || Event.current.type == EventType.MouseUp || Event.current.type == EventType.MouseDrag || Event.current.type == EventType.Repaint)
        {
            var m = Event.current.mousePosition;
            if (Bounds.Contains(new Vector2(m.x, m.y))) Event.current.Use();
        }
        if (Event.current.type != EventType.Repaint) return;
        Draw();
    }
    private void Draw()
    {
        Rect b = Bounds;
        style ??= new GUIStyle(GUI.skin.button);
        style.fontSize = Mathf.Max(12, Mathf.RoundToInt(b.height * 0.38f));
        Color old = GUI.color;
        GUI.color = new Color(1f, 1f, 1f, Mathf.Clamp(AlphaPct, 0, 100) / 100f);
        GUI.Label(b, label, style);
        GUI.color = old;
    }
    private void OnApplicationPause(bool paused)
    {
        if (paused) finger = null;
    }
    private void Update()
    {
        if (game == null) return;
        LoadHiddenState();
        if (!InGame)
        {
            if (Input.touchCount == 0 && !Input.GetMouseButton(0)) UnityEngine.Object.Destroy(this);
            return;
        }
        if (!SafeActive() || !Enabled) { finger = null; return; }
        if (Input.GetKeyDown(ToggleKey))
        {
            hidden = !hidden;
            SaveHiddenState();
            finger = null;
            RainMeadow.Debug("[AndroidExtras] hud button " + label + (hidden ? " hidden" : " shown"));
            return;
        }
        if (hidden) return;
        Rect b = Bounds;
        for (int i = 0; i < Input.touchCount; i++)
        {
            Touch touch = Input.GetTouch(i);
            bool over = b.Contains(new Vector2(touch.position.x, Screen.height - touch.position.y));
            if (finger == null && touch.phase == TouchPhase.Began && over)
                finger = touch.fingerId;
            else if (finger == touch.fingerId && touch.phase is TouchPhase.Ended or TouchPhase.Canceled)
            {
                finger = null;
                if (touch.phase == TouchPhase.Ended && over)
                {
                    ignoreMouseUntil = Time.unscaledTime + 0.4f;
                    OnPressed();
                }
                break;
            }
        }
        if (Input.touchCount == 0 && Input.GetMouseButtonDown(0) && Time.unscaledTime >= ignoreMouseUntil)
        {
            var mouse = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
            if (b.Contains(mouse)) OnPressed();
        }
    }
}
internal sealed class AndroidNameButton : AndroidHudButtonBase
{
    private static RainMeadowOptions? Opt => RainMeadow.rainMeadowOptions;
    protected override int XPct => Opt?.NameButtonXPct.Value ?? 50;
    protected override int YPct => Opt?.NameButtonYPct.Value ?? 100;
    protected override int ScalePct => Opt?.NameButtonScalePct.Value ?? 100;
    protected override int AlphaPct => Opt?.NameButtonAlphaPct.Value ?? 100;
    protected override KeyCode ToggleKey => Opt?.NameButtonToggleKey.Value ?? KeyCode.F7;
    protected override bool Enabled => Opt?.NameButtonEnabled.Value ?? true;
    protected override bool PassThrough => Opt?.NameButtonPassThrough.Value ?? true;
    protected override void OnPressed()
    {
        try
        {
            var opt = Opt;
            if (opt == null) return;
            if (!opt.FriendViewClickToActivate.Value) opt.FriendViewClickToActivate.Value = true;
            opt.ShowFriends.Value = !opt.ShowFriends.Value;
        }
        catch (Exception e) { RainMeadow.Debug("[AndroidExtras] name button: " + e.GetType().Name); }
    }
}
internal sealed class AndroidSpectateButton : AndroidHudButtonBase
{
    private RainWorldGame? gameRef;
    private static RainMeadowOptions? Opt => RainMeadow.rainMeadowOptions;
    protected override int XPct => Opt?.SpecButtonXPct.Value ?? 8;
    protected override int YPct => Opt?.SpecButtonYPct.Value ?? 100;
    protected override int ScalePct => Opt?.SpecButtonScalePct.Value ?? 100;
    protected override int AlphaPct => Opt?.SpecButtonAlphaPct.Value ?? 100;
    protected override KeyCode ToggleKey => Opt?.SpecButtonToggleKey.Value ?? KeyCode.F6;
    protected override bool Enabled => Opt?.SpecButtonEnabled.Value ?? true;
    protected override bool PassThrough => Opt?.SpecButtonPassThrough.Value ?? true;
    internal new void Initialize(RainWorldGame g, string text)
    {
        gameRef = g;
        base.Initialize(g, text);
    }
    protected override void OnPressed()
    {
        try
        {
            if (gameRef == null) return;
            var hud = gameRef.cameras != null && gameRef.cameras.Length > 0 ? gameRef.cameras[0]?.hud : null;
            if (hud == null) return;
            var sp = hud.parts.OfType<SpectatorHud>().FirstOrDefault();
            if (sp == null) return;
            sp.ToggleSpectator();
        }
        catch (Exception e) { RainMeadow.Debug("[AndroidExtras] spectate button: " + e.GetType().Name); }
    }
}

internal sealed class AndroidFriendButton : AndroidHudButtonBase
{
    private RainWorldGame? gameRef;
    private static RainMeadowOptions? Opt => RainMeadow.rainMeadowOptions;
    protected override int XPct => Opt?.FriendButtonXPct.Value ?? 92;
    protected override int YPct => Opt?.FriendButtonYPct.Value ?? 100;
    protected override int ScalePct => Opt?.FriendButtonScalePct.Value ?? 100;
    protected override int AlphaPct => Opt?.FriendButtonAlphaPct.Value ?? 100;
    protected override KeyCode ToggleKey => Opt?.FriendButtonToggleKey.Value ?? KeyCode.F5;
    protected override bool Enabled => Opt?.FriendButtonEnabled.Value ?? true;
    protected override bool PassThrough => Opt?.FriendButtonPassThrough.Value ?? true;
    internal new void Initialize(RainWorldGame g, string text)
    {
        gameRef = g;
        base.Initialize(g, text);
    }
    protected override void OnPressed()
    {
        try
        {
            if (gameRef == null) return;
            var mgr = gameRef.manager;
            var cur = mgr.dialog;
            if (cur is FriendListDialog || cur is FriendChatDialog)
            {
                FriendChatService.CloseFriendUI(mgr);
                return;
            }
            if (cur == null && mgr.upcomingProcess == null)
                FriendChatService.OpenFriendUI(mgr, gameRef);
        }
        catch (Exception e) { RainMeadow.Debug("[AndroidExtras] friend button: " + e.GetType().Name); }
    }
}

internal sealed class AndroidTranslateButton : AndroidHudButtonBase
{
    private RainWorldGame? gameRef;
    private static RainMeadowOptions? Opt => RainMeadow.rainMeadowOptions;
    protected override int XPct => Opt?.TranslateButtonXPct.Value ?? 58;
    protected override int YPct => Opt?.TranslateButtonYPct.Value ?? 100;
    protected override int ScalePct => Opt?.TranslateButtonScalePct.Value ?? 100;
    protected override int AlphaPct => Opt?.TranslateButtonAlphaPct.Value ?? 100;
    protected override KeyCode ToggleKey => Opt?.TranslateButtonToggleKey.Value ?? KeyCode.F4;
    protected override bool Enabled => Opt?.TranslateButtonEnabled.Value ?? true;
    protected override bool PassThrough => Opt?.TranslateButtonPassThrough.Value ?? true;
    internal new void Initialize(RainWorldGame g, string text)
    {
        gameRef = g;
        base.Initialize(g, text);
    }
    private static string Tr(string key)
    {
        try
        {
            var rw = RWCustom.Custom.rainWorld;
            if (rw != null && rw.inGameTranslator != null)
            {
                string t = rw.inGameTranslator.Translate(key);
                if (!string.IsNullOrEmpty(t)) return t;
            }
        }
        catch { }
        return AndroidTranslations.T(key);
    }
    protected override void OnPressed()
    {
        try
        {
            var opt = Opt;
            if (opt == null) return;
            if (!ChatTranslationService.ApiConfigured)
            {
                ChatLogManager.LogSystemMessage(Tr("No translation API configured. Please configure it in the Mod menu's Translation tab!"));
                return;
            }
            bool newVal = !opt.AutoTranslateEnabled.Value;
            opt.AutoTranslateEnabled.Value = newVal;
            try { opt._SaveConfigFile(); } catch { }
            ChatLogManager.LogSystemMessage(Tr(newVal ? "Translation enabled" : "Translation disabled"));
            RainMeadow.Debug("[AndroidExtras] translate button toggled: " + newVal);
        }
        catch (Exception e) { RainMeadow.Debug("[AndroidExtras] translate button: " + e.GetType().Name); }
    }
}
