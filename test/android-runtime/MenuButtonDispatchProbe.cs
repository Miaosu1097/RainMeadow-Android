// Starts after Menu.Update has sampled the input and selected a button.
// Exercise the game's ButtonBehavior and the signal sent by the real button.
using System;
using System.Collections.Generic;
using System.Runtime.Serialization;
using Menu;
using RainMeadow;

internal static class MenuButtonDispatchProbe
{
    private sealed class Pause : PauseMenu
    {
        private Pause() : base(null, null) { }
        public override void Singal(MenuObject sender, string message) => signals.Add(message);
    }

    private sealed class Sleep : SleepAndDeathScreen
    {
        private Sleep() : base(null, null) { }
        public override void Singal(MenuObject sender, string message) => signals.Add(message);
    }

    private static readonly List<string> signals = new();
    private static T Bare<T>() => (T)FormatterServices.GetUninitializedObject(typeof(T));

    private static void Check(Menu.Menu menu, string message, bool restart = false)
    {
        menu.manager = Bare<ProcessManager>();
        menu.manager.menuesMouseMode = true;
        int callbacks = 0;
        SimpleButton button;
        if (restart)
        {
            var restartButton = Bare<SimplerButton>();
            restartButton.OnClick += _ => callbacks++;
            button = restartButton;
        }
        else button = Bare<SimpleButton>();

        button.signalText = restart ? "" : message;
        button.menu = menu;
        menu.selectedObject = button;
        var behavior = new ButtonBehavior(button);
        void Step(bool press, bool hold)
        {
            menu.pressButton = press;
            menu.holdButton = hold;
            behavior.Update();
        }

        signals.Clear();
        Step(true, true);
        Step(false, true);
        if (signals.Count != 0 || callbacks != 0) throw new Exception("Activated before release");
        Step(false, false);
        Step(false, false);
        if (signals.Count != 1 || signals[0] != button.signalText || callbacks != (restart ? 1 : 0))
            throw new Exception("Unexpected dispatch on release: " + message);

        signals.Clear();
        behavior.greyedOut = true;
        Step(true, true);
        Step(false, false);
        if (signals.Count != 0 || callbacks != (restart ? 1 : 0))
            throw new Exception("Disabled button activated: " + message);
        Console.WriteLine("PASS " + menu.GetType().Name + " " + message + " release and disabled");
    }

    public static void Main()
    {
        var pause = Bare<Pause>();
        var sleep = Bare<Sleep>();
        Check(pause, "EXIT");
        Check(pause, "CONTINUE");
        Check(pause, "RESTART", restart: true);
        Check(sleep, "EXIT");
        Check(sleep, "CONTINUE");
    }
}
