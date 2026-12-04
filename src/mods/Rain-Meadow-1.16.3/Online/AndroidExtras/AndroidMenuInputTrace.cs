using System.Runtime.CompilerServices;
using System.Text;
using Menu;
using UnityEngine;

namespace RainMeadow
{
    internal static class AndroidMenuInputTrace
    {
        private static Configurable<RainMeadow.LogLevel>? logLevel;
        private static bool enabled;
        private static ConditionalWeakTable<Menu.Menu, Sample> samples = new();

        private sealed class Sample
        {
            internal (MenuObject target, bool mouseMode, bool switching, bool down, bool press,
                bool hold, bool grey, bool armed, bool active) previous;
            internal int frame = -1;
            internal bool? unityLeft;
        }

        internal static void Install()
        {
            if (Application.platform != RuntimePlatform.Android) return;
            var setting = RainMeadow.rainMeadowOptions.CurrentLogLevel;
            if (logLevel == setting) return;
            if (logLevel != null) logLevel.OnChange -= ApplyLogLevel;
            logLevel = setting;
            setting.OnChange += ApplyLogLevel;
            ApplyLogLevel();
        }

        private static void ApplyLogLevel()
        {
            bool debug = logLevel?.Value == RainMeadow.LogLevel.Debug;
            if (debug == enabled) return;
            enabled = debug;
            if (debug)
            {
                On.RainWorld.Update += Frame;
                On.Menu.Menu.Update += MenuTick;
                On.Menu.SimpleButton.Clicked += Clicked;
                On.Menu.PauseMenu.Singal += PauseSignal;
                On.Menu.SleepAndDeathScreen.Singal += SleepSignal;
                Trace("Enabled for pause and sleep/death menus");
            }
            else
            {
                On.RainWorld.Update -= Frame;
                On.Menu.Menu.Update -= MenuTick;
                On.Menu.SimpleButton.Clicked -= Clicked;
                On.Menu.PauseMenu.Singal -= PauseSignal;
                On.Menu.SleepAndDeathScreen.Singal -= SleepSignal;
                samples = new();
            }
        }

        private static void Trace(string line) => RainMeadow.Debug("[RMMenuInput] " + line);

        private static bool IsTarget(Menu.Menu menu) => menu is PauseMenu || menu is SleepAndDeathScreen;

        private static bool HasEdge()
        {
            if (Input.GetMouseButtonDown(0) || Input.GetMouseButtonUp(0)) return true;
            for (int i = 0; i < Input.touchCount; ++i)
            {
                var phase = Input.GetTouch(i).phase;
                if (phase == TouchPhase.Began || phase == TouchPhase.Ended || phase == TouchPhase.Canceled) return true;
            }
            return false;
        }

        private static string Raw()
        {
            var text = new StringBuilder($"present={Input.mousePresent} raw={Input.mousePosition}");
            text.Append($" left={Input.GetMouseButton(0)} down={Input.GetMouseButtonDown(0)} up={Input.GetMouseButtonUp(0)}");
            text.Append($" simulate={Input.simulateMouseWithTouches} touches={Input.touchCount}");
            for (int i = 0; i < Input.touchCount; ++i)
            {
                var touch = Input.GetTouch(i);
                text.Append($" {touch.fingerId}:{touch.phase}@{touch.position}");
            }
            return text.ToString();
        }

        // A Unity button edge can occur between two Menu.Update ticks.
        private static void Frame(On.RainWorld.orig_Update orig, RainWorld self)
        {
            var loop = self.processManager?.currentMainLoop;
            Menu.Menu? menu = loop is RainWorldGame game ? game.pauseMenu : loop as SleepAndDeathScreen;
            if (menu != null)
            {
                var sample = samples.GetOrCreateValue(menu);
                bool left = Input.GetMouseButton(0);
                if (sample.unityLeft != left || HasEdge())
                    Trace($"f={Time.frameCount} {menu.GetType().Name} unity {Raw()}");
                sample.unityLeft = left;
            }
            orig(self);
        }

        private static void MenuTick(On.Menu.Menu.orig_Update orig, Menu.Menu self)
        {
            orig(self);
            if (!IsTarget(self)) return;

            var behavior = (self.selectedObject as ButtonTemplate)?.buttonBehav;
            var state = (self.selectedObject, self.manager.menuesMouseMode, self.modeSwitch, self.mouseDown,
                self.pressButton, self.holdButton, behavior?.greyedOut ?? false, behavior?.clicked ?? false, self.Active);
            var sample = samples.GetOrCreateValue(self);
            if (sample.frame >= 0 && sample.previous == state && (sample.frame == Time.frameCount || !HasEdge())) return;
            sample.frame = Time.frameCount;
            sample.previous = state;
            Trace($"f={sample.frame} {self.GetType().Name} menu {Raw()} menuPos={self.mousePosition}" +
                $" target={Name(self.selectedObject)} active={self.Active} mouseMode={self.manager.menuesMouseMode}" +
                $" switch={self.modeSwitch} menuDown={self.mouseDown} press={self.pressButton} hold={self.holdButton}" +
                $" grey={behavior?.greyedOut} armed={behavior?.clicked} fade={self.manager.fadeToBlack:F2}" +
                $" dialog={self.manager.dialog?.GetType().Name} ui=({self.input.x},{self.input.y},jmp={self.input.jmp},map={self.input.mp})");
        }

        private static string Name(MenuObject target) => target is SimpleButton button
            ? $"{button.GetType().Name}[{button.signalText}/{button.menuLabel?.text}]"
            : target?.GetType().Name ?? "-";

        private static void Dispatch(Menu.Menu menu, MenuObject sender, string stage, string message)
        {
            Trace($"f={Time.frameCount} {menu.GetType().Name} {stage} sender={Name(sender)} message={message}");
        }

        private static void PauseSignal(On.Menu.PauseMenu.orig_Singal orig, PauseMenu self, MenuObject sender, string message)
        {
            Dispatch(self, sender, "Singal", message);
            orig(self, sender, message);
        }

        private static void SleepSignal(On.Menu.SleepAndDeathScreen.orig_Singal orig, SleepAndDeathScreen self, MenuObject sender, string message)
        {
            Dispatch(self, sender, "Singal", message);
            orig(self, sender, message);
        }

        private static void Clicked(On.Menu.SimpleButton.orig_Clicked orig, SimpleButton self)
        {
            if (IsTarget(self.menu)) Dispatch(self.menu, self, "Clicked", self.signalText);
            orig(self);
        }
    }
}
