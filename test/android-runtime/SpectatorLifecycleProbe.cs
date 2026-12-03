// source: OnlineUIComponents/SpectatorHud.cs
using System;
class Overlay { public void ShutDownProcess(){} }
class FakeGame { public object pauseMenu,arenaOverlay; public Manager manager=new Manager(); }
class Manager { public object upcomingProcess; }
class Camera { public Hud hud; }
class Hud { public Map map; }
class Map { public bool visible; }
class RainMeadow {
  public static bool isStoryMode(out int x){x=0;return true;}
  public static bool isArenaMode(out int x){x=0;return false;}
  public static void Debug(string log){}
}
class SpectatorHud {
  readonly FakeGame game=new FakeGame();
  readonly Camera camera=new Camera();
  Overlay spectatorOverlay=new Overlay(),holidayStoreOverlay=new Overlay();
  bool isActive=true;
  void Update() {
// branch: if \(RainMeadow.isStoryMode\(out _\).*?return;\s+}\s+}
  }
  static int Main() {
    var hud=new SpectatorHud();
    hud.camera.hud=new Hud {map=new Map {visible=true}};
    hud.Update();
    if(hud.spectatorOverlay==null && !hud.isActive) return 0;
    Console.WriteLine("system overlay closed menu but local movement remains blocked");
    return 1;
  }
}
