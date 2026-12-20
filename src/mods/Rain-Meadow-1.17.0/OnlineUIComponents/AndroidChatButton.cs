using System;
using UnityEngine;

namespace RainMeadow;

internal sealed class AndroidChatButton : MonoBehaviour
{
    // 隐藏 / 显示聊天按钮的热键：改为配置项（默认 F8，可在「PE 设置」里重绑）
    private static KeyCode ToggleKey
    {
        get
        {
            try
            {
                var opt = RainMeadow.rainMeadowOptions;
                if (opt != null) return opt.ChatButtonToggleKey.Value;
            }
            catch { }
            return KeyCode.F8;
        }
    }

    // PE：隐藏状态写入 PePrefs，跨对局/重启保持；只有再次按热键才会显示。
    private const string HiddenPrefKey = "hud_hidden_AndroidChatButton";
    private static bool hasPhysicalKeyboard;
    private static bool detectedKeyboard;

    private ChatHud chat = null!;
    private string label = "";
    private GUIStyle? style;
    private int? finger;

    internal void Initialize(ChatHud chatHud, string text)
    {
        chat = chatHud;
        label = text;
    }

    // TouchDownOnly：只用真实触摸恢复显示（鼠标点击不再恢复，避免键盘+鼠标用户按 F8 后被一键抵消）
    private const bool TouchDownOnly = true;

    private static bool IsHidden
    {
        get { try { return PePrefs.GetString(HiddenPrefKey, "0") == "1"; } catch { return false; } }
        set { try { PePrefs.SetString(HiddenPrefKey, value ? "1" : "0"); } catch { } }
    }

    private static bool TouchDown
    {
        get
        {
            for (int i = 0; i < Input.touchCount; i++)
                if (Input.GetTouch(i).phase == TouchPhase.Began) return true;
            return false;
        }
    }

    private static bool Enabled { get { try { return RainMeadow.rainMeadowOptions?.ChatButtonEnabled?.Value ?? true; } catch { return true; } } }
    private static bool FlickerOnPress { get { try { return RainMeadow.rainMeadowOptions?.ButtonFlickerOnPress?.Value ?? true; } catch { return true; } } }
    private static float ScalePct
    {
        get
        {
            try
            {
                var opt = RainMeadow.rainMeadowOptions;
                if (opt != null) return Mathf.Clamp(opt.ChatButtonScalePct.Value, 20, 250) / 100f;
            }
            catch { }
            return 1f;
        }
    }

    private static float AlphaPct
    {
        get
        {
            try
            {
                var opt = RainMeadow.rainMeadowOptions;
                if (opt != null) return Mathf.Clamp(opt.ChatButtonAlphaPct.Value, 0, 100) / 100f;
            }
            catch { }
            return 1f;
        }
    }

    /// <summary>水平位置（0~100，50 = 居中）</summary>
    private static float XPct
    {
        get
        {
            try
            {
                var opt = RainMeadow.rainMeadowOptions;
                if (opt != null) return Mathf.Clamp(opt.ChatButtonXPct.Value, 0, 100) / 100f;
            }
            catch { }
            return 0.5f;
        }
    }

    /// <summary>垂直位置（0~100，0 = 屏幕最下方）</summary>
    private static float YPct
    {
        get
        {
            try
            {
                var opt = RainMeadow.rainMeadowOptions;
                if (opt != null) return Mathf.Clamp(opt.ChatButtonYPct.Value, 0, 100) / 100f;
            }
            catch { }
            return 0f;
        }
    }

    private static Rect Bounds
    {
        get
        {
            Rect area = Screen.safeArea;
            float height = Mathf.Max(8f, area.height * 0.055f * ScalePct);
            float width = height * 2.6f;

            // X：按钮中心在安全区内按百分比摆放（0=左、50=居中、100=右）
            float cx = area.xMin + area.width * XPct;
            // 但要让按钮整体留在屏幕内
            cx = Mathf.Clamp(cx, area.xMin + width / 2f, area.xMax - width / 2f);
            float x = cx - width / 2f;

            // Y：0 = 贴着安全区底边，100 = 贴顶边
            float travel = Mathf.Max(0f, area.height - height);
            float yFromBottom = travel * YPct;
            float y = Screen.height - area.yMin - height - yFromBottom;
            return new Rect(x, y, width, height);
        }
    }

    private void OnGUI()
    {
        if (!chat.CanOpenAndroidChat || IsHidden || !Enabled || (FlickerOnPress && finger != null) || Event.current.type != EventType.Repaint) return;
        Rect bounds = Bounds;
        style ??= new GUIStyle(GUI.skin.button);
        style.fontSize = Mathf.Max(12, Mathf.RoundToInt(bounds.height * 0.38f));
        // 透明度（0 = 完全透明但保留点击区域）
        Color old = GUI.color;
        GUI.color = new Color(1f, 1f, 1f, AlphaPct);
        GUI.Label(bounds, label, style);
        GUI.color = old;
    }

    private void OnApplicationPause(bool paused)
    {
        if (paused) finger = null;
    }

    private void Update()
    {
        // 开关键：始终响应（隐藏状态下也能按出来）
        if (Input.GetKeyDown(ToggleKey))
        {
            IsHidden = !IsHidden;
            finger = null;
            RainMeadow.Debug("[AndroidExtras] chat button " + (IsHidden ? "hidden" : "shown"));
            return;
        }

        if (!chat.CanOpenAndroidChat || !Enabled)
        {
            finger = null;
            return;
        }

        // 被隐藏时：只有再次按热键才会显示，触摸屏幕不再自动恢复。
        if (IsHidden)
        {
            finger = null;
            return;
        }

        Rect bounds = Bounds;

        // 触屏
        for (int i = 0; i < Input.touchCount; i++)
        {
            Touch touch = Input.GetTouch(i);
            bool overButton = bounds.Contains(new Vector2(touch.position.x, Screen.height - touch.position.y));
            if (finger == null && touch.phase == TouchPhase.Began && overButton)
                finger = touch.fingerId;
            else if (finger == touch.fingerId && touch.phase is TouchPhase.Ended or TouchPhase.Canceled)
            {
                finger = null;
                if (touch.phase == TouchPhase.Ended && overButton)
                    chat.OpenAndroidChat();
                break;
            }
        }

        // 鼠标 / 外接键盘模式（原版只处理 touchCount，导致鼠标永远点不到）
        if (Input.touchCount == 0 && Input.GetMouseButtonDown(0))
        {
            var mouse = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
            if (bounds.Contains(mouse))
                chat.OpenAndroidChat();
        }
    }

    /// <summary>
    /// 读取安卓 Configuration 判断是否接了物理键盘（官方判断方式）：
    ///   keyboard != KEYBOARD_NOKEYS(0) 且 hardKeyboardHidden == KEYBOARDHIDDEN_NO(2)
    /// </summary>
    private static void DetectPhysicalKeyboard()
    {
        if (detectedKeyboard) return;
        detectedKeyboard = true;
        try
        {
            if (Application.platform != RuntimePlatform.Android) return;

            using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
            using var resources = activity.Call<AndroidJavaObject>("getResources");
            using var config = resources.Call<AndroidJavaObject>("getConfiguration");
            int keyboard = config.Get<int>("keyboard");
            int hardHidden = config.Get<int>("hardKeyboardHidden");
            hasPhysicalKeyboard = keyboard != 0 && hardHidden == 2;
            RainMeadow.Debug($"[AndroidExtras] chat button: keyboard={keyboard} hardHidden={hardHidden} physical={hasPhysicalKeyboard} default={IsHidden}");
        }
        catch (Exception e)
        {
            RainMeadow.Debug("[AndroidExtras] chat button: keyboard detect failed " + e.GetType().Name);
        }
    }
}