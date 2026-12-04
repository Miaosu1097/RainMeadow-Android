// source: OnlineUIComponents/AndroidChatButton.cs
using System;

enum KeyCode { F8 }
enum TouchPhase { Began, Ended, Canceled }
struct Vector2(float x, float y) { public float x=x,y=y; }
class Rect {
    public bool Contains(Vector2 p) => p.x >= 0 && p.x <= 100 && p.y >= 0 && p.y <= 100;
}
struct Touch(TouchPhase phase, Vector2 position) { public TouchPhase phase=phase; public Vector2 position=position; public int fingerId=1; }
static class Screen { public const int height = 100; }
static class Input {
    public static Touch? Touch;
    public static bool MouseDown, ToggleDown;
    public static Vector2 mousePosition = new(50, 50);
    public static int touchCount => Touch.HasValue ? 1 : 0;
    public static Touch GetTouch(int _) => Touch.Value;
    public static bool GetKeyDown(KeyCode _) => ToggleDown;
    public static bool GetMouseButtonDown(int _) => MouseDown;
}
static class RainMeadow { public static void Debug(string _) {} }
class ChatHud {
    public int opens;
    public bool CanOpenAndroidChat => true;
    public void OpenAndroidChat() => opens++;
}

class AndroidChatButton {
    const KeyCode ToggleKey=KeyCode.F8;
    static bool hidden;
    static bool TouchDown=>Input.Touch?.phase==TouchPhase.Began;
    static Rect Bounds=>new();
    readonly ChatHud chat=new();
    int? finger;

// method: Update

    static int Main() {
        var button=new AndroidChatButton();
        Input.Touch=new(TouchPhase.Began,new(50,50));
        Input.MouseDown=true;
        button.Update();
        if(button.chat.opens!=0) return Fail("simulated mouse opened on touch down");
        Input.MouseDown=false;
        Input.Touch=new(TouchPhase.Ended,new(150,50));
        button.Update();
        if(button.chat.opens!=0) return Fail("release outside opened chat");
        Input.Touch=new(TouchPhase.Began,new(50,50));
        button.Update();
        Input.Touch=new(TouchPhase.Canceled,new(50,50));
        button.Update();
        if(button.chat.opens!=0) return Fail("cancel opened chat");
        Input.Touch=new(TouchPhase.Began,new(50,50));
        button.Update();
        Input.Touch=new(TouchPhase.Ended,new(50,50));
        button.Update();
        if(button.chat.opens!=1) return Fail("completed touch should open once");
        Input.Touch=null;
        Input.MouseDown=true;
        button.Update();
        if(button.chat.opens!=2) return Fail("physical mouse did not open chat");
        Input.MouseDown=false;
        Input.Touch=new(TouchPhase.Began,new(50,50));
        button.Update();
        Input.Touch=null;
        button.Update();
        Input.Touch=new Touch(TouchPhase.Began,new(50,50)) { fingerId=2 };
        button.Update();
        Input.Touch=new Touch(TouchPhase.Ended,new(50,50)) { fingerId=2 };
        button.Update();
        if (button.chat.opens != 3) return Fail("missing touch blocked the next finger");

        Input.Touch = null;
        Input.ToggleDown = true;
        button.Update();
        Input.ToggleDown = false;
        Input.MouseDown = true;
        button.Update();
        if (button.chat.opens != 3) return Fail("mouse reopened hidden chat");
        Input.MouseDown = false;
        Input.Touch = new(TouchPhase.Began, new(50, 50));
        button.Update();
        Input.Touch = new(TouchPhase.Ended, new(50, 50));
        button.Update();
        if (button.chat.opens != 3) return Fail("restoring chat opened the input box");
        Input.Touch = null;
        Input.MouseDown = true;
        button.Update();
        return button.chat.opens == 4 ? 0 : Fail("touch did not restore the button");
    }
    static int Fail(string message) {
        Console.WriteLine(message);
        return 1;
    }
}
