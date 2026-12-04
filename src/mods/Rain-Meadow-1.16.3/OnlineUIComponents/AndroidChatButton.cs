using UnityEngine;

namespace RainMeadow;

internal sealed class AndroidChatButton : MonoBehaviour
{
    private const KeyCode ToggleKey = KeyCode.F8;
    private static bool hidden;

    private ChatHud chat = null!;
    private string label = "";
    private GUIStyle? style;
    private int? finger;

    internal void Initialize(ChatHud chatHud, string text)
    {
        chat = chatHud;
        label = text;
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
        if (!chat.CanOpenAndroidChat || hidden || Event.current.type != EventType.Repaint) return;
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
        if (Input.GetKeyDown(ToggleKey))
        {
            hidden = !hidden;
            finger = null;
            RainMeadow.Debug("[AndroidExtras] chat button " + (hidden ? "hidden" : "shown"));
            return;
        }

        if (!chat.CanOpenAndroidChat)
        {
            finger = null;
            return;
        }

        if (hidden)
        {
            if (TouchDown) hidden = false;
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

        if (Input.touchCount == 0 && Input.GetMouseButtonDown(0))
        {
            var mouse = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
            if (bounds.Contains(mouse))
                chat.OpenAndroidChat();
        }
    }

}
