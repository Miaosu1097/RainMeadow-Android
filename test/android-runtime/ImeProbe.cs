// include: Online/AndroidExtras/AndroidImeFix.cs
using System;
using Menu.Remix.MixedUI;
using BoxHooks = On.Menu.Remix.MixedUI.OpTextBox;
using UnityEngine;
namespace BepInEx.Bootstrap {
    public static class Chainloader {
        public static System.Collections.Generic.Dictionary<string, Info> PluginInfos = new();
    }
    public class Info { public Plugin Instance = new(); }
    public class Plugin {
        public bool isActiveAndEnabled;
        private bool initialized;
        public void Install() { initialized = true; isActiveAndEnabled = true; }
    }
}
namespace UnityEngine {
    public enum RuntimePlatform { Android }
    public class Application { public static RuntimePlatform platform; }
    public enum KeyCode { Escape }
    public class Input { public static bool Escape; public static bool GetKeyDown(KeyCode _) => Escape; }
    public class Debug { public static void LogError(string msg) { throw new Exception(msg); } }
    public enum TouchScreenKeyboardType { Default, NumberPad, NumbersAndPunctuation, DecimalPad, ASCIICapable }
    public class TouchScreenKeyboard {
        public enum Status { Visible, Done, Canceled, LostFocus }
        public string text; public Status status; public bool active; public TouchScreenKeyboardType type; public bool secure;
        public static TouchScreenKeyboard Last; public static bool Available = true;
        public static TouchScreenKeyboard Open(string text,TouchScreenKeyboardType type,bool autocorrection,bool multiline,bool secure,bool alert,string textPlaceholder,int characterLimit)
            => Last = Available ? new TouchScreenKeyboard { text=text, active=true, type=type, secure=secure } : null;
    }
}
namespace Menu.Remix.MixedUI {
    public class OpTextBox {
        protected bool _KeyboardOn { get; set; }
        public bool Edit {get=>_KeyboardOn; set=>_KeyboardOn=value;}
        public enum Accept { Int, Float, StringEng, StringASCII }
        public Accept accept = Accept.StringASCII;
        public bool password; public string value=""; public int maxLength=12;
    }
}
namespace On.Menu.Remix.MixedUI {
    using Box = global::Menu.Remix.MixedUI.OpTextBox;
    public class OpTextBox {
        public delegate void orig_Update(Box b);
        public delegate void orig_KeyboardAccept(Box b,char c);
        public static Action<orig_Update,Box> Update, Unload, Deactivate;
        public static Action<orig_KeyboardAccept,Box,char> KeyboardAccept;
    }
}
class ImeProbe {
    static void Check(bool value,string name) { if (!value) throw new Exception(name); Console.WriteLine(name); }
    static void Frame(OpTextBox b) => BoxHooks.Update(_=>{},b);
    static void Key(OpTextBox b,char c) => BoxHooks.KeyboardAccept((x,k)=>{if (x.Edit) x.value+=k;},b,c);
    static void Open(OpTextBox b) => BoxHooks.Update(x=>x.Edit=true,b);
    static void Main() {
        RainMeadow.AndroidImeFix.Install();
        var b=new OpTextBox(); Open(b); var k=TouchScreenKeyboard.Last;
        k.text="abab"; Key(b,'a'); Frame(b); Key(b,'b');
        Check(b.value=="abab","valid repeated text, raw callbacks before/after update");
        k.text=""; Frame(b); Check(b.value=="","delete all");
        k.text="11"; k.status=TouchScreenKeyboard.Status.Done; Key(b,'1'); Frame(b); Key(b,'1');
        Check(b.value=="11" && !b.Edit && !k.active,"Done with late duplicate input");
        Open(b); k=TouchScreenKeyboard.Last;
        k.status=TouchScreenKeyboard.Status.Done; k.text="2222";
        string submitted=null;
        BoxHooks.Update(x=>{ submitted=x.value; x.Edit=false; },b);
        Check(submitted=="2222" && b.value=="2222" && !k.active,
            "Done commits final text before the game closes the field");
        b.value="11";
        Open(b); k=TouchScreenKeyboard.Last; k.text="123"; Frame(b); k.status=TouchScreenKeyboard.Status.Canceled; Frame(b);
        Check(b.value=="11" && !b.Edit,"cancel restores original");
        Open(b); k=TouchScreenKeyboard.Last; var second=new OpTextBox {password=true}; Open(second);
        Check(!b.Edit && !k.active && TouchScreenKeyboard.Last.active && TouchScreenKeyboard.Last.secure,"move to secure password field");
        var active=TouchScreenKeyboard.Last; BoxHooks.Unload(x=>x.Edit=false,second);
        Check(!active.active,"unload releases keyboard");
        b.value="31"; Open(b); k=TouchScreenKeyboard.Last;
        k.text="42"; Frame(b);
        k.status=TouchScreenKeyboard.Status.Canceled;
        BoxHooks.Update(x=>x.Edit=false,b);
        bool lateCancel = b.value=="31" && !k.active;
        b.value="11";
        bool numericLayout = true;
        foreach(var kind in new[] {OpTextBox.Accept.Int, OpTextBox.Accept.Float}) {
            b.accept=kind; Open(b); k=TouchScreenKeyboard.Last;
            numericLayout &= k.type!=TouchScreenKeyboardType.Default;
            BoxHooks.Deactivate(x=>x.Edit=false,b);
        }
        b.accept=OpTextBox.Accept.StringASCII;
        var plugin = new BepInEx.Bootstrap.Info();
        BepInEx.Bootstrap.Chainloader.PluginInfos["rwandroid.ime"] = plugin;
        plugin.Instance.Install();
        var beforeStandalone = TouchScreenKeyboard.Last;
        Open(b);
        Check(ReferenceEquals(beforeStandalone, TouchScreenKeyboard.Last), "standalone Remix editor owns the field");
        b.Edit=false;
        plugin.Instance.isActiveAndEnabled=false;
        Open(b);
        Check(!ReferenceEquals(beforeStandalone, TouchScreenKeyboard.Last), "disabled standalone permits Unity keyboard");
        BoxHooks.Unload(x=>x.Edit=false,b);
        TouchScreenKeyboard.Available=false; Open(b); Key(b,'3'); Check(b.value=="113","keyboard unavailable, ordinary typing");
        Check(lateCancel,"explicit cancellation wins after original closes editor");
        Check(numericLayout,"numeric boxes request numeric keyboard layouts");
    }
}
