using System;
using UnityEngine;

namespace RainMeadow;

internal sealed class AndroidChatButton : MonoBehaviour
{
    // F8：隐藏 / 显示聊天按钮（外接键盘用户）
    private const KeyCode ToggleKey = KeyCode.F8;

    // null = 跟随默认（检测到外接键盘则默认隐藏）；true/false = 用户明确选择
    private static bool? userOverride;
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

    private static bool IsHidden => userOverride ?? false;

    private static bool TouchDown
    {
        get
        {
            for (int i = 0; i < Input.touchCount; i++)
                if (Input.GetTouch(i).phase == TouchPhase.Began) return true;
            return false;
        }
    }

    private static Rect Bounds
    {
        get
        {
            Rect area = Screen.safeArea;
            float height = area.height * 0.055f;
            float width = height * 2.6f;
            return new Rect(area.center.x - width / 2, Screen.height - area.yMin - height * 1.35f, width, height);
        }
    }

    private void OnGUI()
    {
        if (!chat.CanOpenAndroidChat || IsHidden || Event.current.type != EventType.Repaint) return;
        Rect bounds = Bounds;
        style ??= new GUIStyle(GUI.skin.button);
        style.fontSize = Mathf.Max(12, Mathf.RoundToInt(bounds.height * 0.38f));
        GUI.Label(bounds, label, style);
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
            userOverride = !IsHidden;
            finger = null;
            RainMeadow.Debug("[AndroidExtras] chat button " + (IsHidden ? "hidden" : "shown"));
            return;
        }

        if (!chat.CanOpenAndroidChat)
        {
            finger = null;
            return;
        }

        // 被隐藏时：手指/鼠标随便点一下屏幕就恢复显示
        if (IsHidden)
        {
            if (TouchDownOnly ? TouchDown : (TouchDown || Input.GetMouseButtonDown(0)))
                userOverride = false;
            finger = null;
            return;
        }

        Rect bounds = Bounds;

        // The OS can drop the captured finger without delivering Ended or Canceled.
        // Pick a new press only when the previous gesture is no longer present.
        int? nextFinger = null;
        for (int i = 0; i < Input.touchCount; i++)
        {
            Touch touch = Input.GetTouch(i);
            bool overButton = bounds.Contains(new Vector2(touch.position.x, Screen.height - touch.position.y));
            if (touch.phase == TouchPhase.Began)
            {
                if (overButton && nextFinger == null) nextFinger = touch.fingerId;
            }
            else if (finger == touch.fingerId)
            {
                if (touch.phase == TouchPhase.Ended && overButton)
                    chat.OpenAndroidChat();
                nextFinger = touch.phase is TouchPhase.Ended or TouchPhase.Canceled ? null : finger;
                break;
            }
        }
        finger = nextFinger;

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