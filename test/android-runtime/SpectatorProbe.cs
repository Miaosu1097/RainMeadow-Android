// source: OnlineUIComponents/SpectatorOverlay.cs
using System;
using System.Collections.Generic;
using System.Linq;
class OnlinePlayer { public bool isMe; }
class OnlineCreature { public OnlinePlayer owner; public bool isMine; public OnlineCreature FindEntity(bool quiet)=>this; public OnlineCreature GetOnlineObject()=>this; }
class Lobby { public Dictionary<int,OnlineCreature> playerAvatars=new(); public bool isOwner=true; }
class OnlineManager { public static Lobby lobby=new(); public static List<OnlinePlayer> players=new(); }
enum TouchPhase { Began }
class Touch { public TouchPhase phase=>TouchPhase.Began; }
enum KeyCode { F7 }
class Input { public static bool Tap, F7; public static bool GetMouseButtonDown(int n)=>Tap; public static int touchCount=>0; public static Touch GetTouch(int i)=>new(); public static bool GetKeyDown(KeyCode k)=>F7; }
class Time { public static int frameCount; }
struct Vector2 {
  public float x, y;
  public Vector2(float x,float y) {this.x=x; this.y=y;}
}
struct Rect {
  readonly float x1,y1,x2,y2;
  public Rect(float x,float y,float width,float height){x1=x;y1=y;x2=x+width;y2=y+height;}
  public bool Contains(Vector2 v)=>v.x>=x1&&v.x<x2&&v.y>=y1&&v.y<y2;
}
class Selectable {
  public bool knobHover;
  public virtual bool IsMouseOverMe {get=>knobHover;set=>knobHover=value;}
}
class Slider:Selectable {
  public bool mouseDragged;
  public Vector2 RelativeAnchorPoint=new(75,100),size=new(30,120);
  public float length=120, ExtraLengthAtEnd=20;
  public override bool IsMouseOverMe { get=>!mouseDragged&&knobHover; set=>knobHover=value; }
  public float DrawX(float _) => RelativeAnchorPoint.x;
}
class Page { public List<Selectable> selectables=new(); }
class Manager { public bool menuesMouseMode; }
class TouchSample { public bool HasPointer, Began, Canceled; public void Sample() {} }
class MockMenu {
  public readonly TouchSample TouchInput=new();
  public bool Active=true, FreezeMenuFunctions, pressButton, holdButton, mouseDown, downDuringPageUpdate;
  public Vector2 mousePosition; public Manager manager=new(); public Page[] pages={new()}; public int currentPage;
  public bool forceNonMouseSelectFreeze; public Selectable selectedObject; public int baseTicks;
  public virtual void Update(){baseTicks++; downDuringPageUpdate=mouseDown; selectedObject=pages[0].selectables.FirstOrDefault(s=>s.IsMouseOverMe);}
}
class Behavior {public bool greyedOut;}
class PlayerButton: Selectable {
 public PlayerButton(Overlay overlay,Scroller sc,OnlinePlayer p,List<OnlineCreature> a,int pos,bool canKick){player=p;avatars=a;}
 public OnlinePlayer player; public List<OnlineCreature> avatars; public bool toggled; public Behavior buttonBehav=new();
 public IEnumerable<OnlineCreature> GetSpectableAvatars()=>avatars;
}
class Scroller {
 public Slider scrollSlider=new(); public List<PlayerButton> buttons=new(); public void RemoveButton(PlayerButton b,bool constrain)=>buttons.Remove(b);
 public void AddButtons(PlayerButton b)=>buttons.Add(b); public void ConstrainScroll(){} public int PositionOfObject(int i)=>i;
}
partial class Overlay : MockMenu {
 public Scroller playerScroller=new(); public List<PlayerButton> PlayerButtons=>new(playerScroller.buttons);
 public OnlineCreature spectatee {get;set;} public int cycles; public void CycleSpectate(int step)=>cycles++;
}
class Probe {
 static void Check(bool t,string label){if(!t)throw new Exception(label);Console.WriteLine(label);}
 static void Main(){
  var p=new OnlinePlayer(); var q=new OnlinePlayer(); var o=new Overlay(); OnlineManager.players.Add(p);
  o.Update(); var first=o.PlayerButtons.Single(); Check(first.buttonBehav.greyedOut,"unavailable avatar disabled");
  OnlineManager.lobby.playerAvatars[1]=new OnlineCreature{owner=p}; o.Update();
  Check(first==o.PlayerButtons.Single() && !first.buttonBehav.greyedOut && first.avatars.Count==1,"late avatar available without roster resize");
  OnlineManager.players[0]=q; o.Update(); Check(o.PlayerButtons.Single().player==q,"same-size player replacement");
  var row=o.PlayerButtons.Single(); o.pages[0].selectables.Add(row); row.IsMouseOverMe=true;
  Input.Tap=true; o.Update(); Check(o.cycles==0 && o.selectedObject==row,"row hit preserves normal click dispatch");
  row.IsMouseOverMe=false; Time.frameCount++; o.Update();o.Update(); Check(o.cycles==1,"blank tap cycles once per frame");
  Input.Tap=false; Input.F7=true;Time.frameCount++;o.Update(); Check(o.cycles==2 && o.baseTicks==7,"F7 and one base update per tick");
  Input.F7=false; Input.Tap=true;
  var slider=o.playerScroller.scrollSlider; o.pages[0].selectables.Add(slider);
  slider.IsMouseOverMe=true;
  o.mousePosition=new(90,170); Time.frameCount++; o.Update();
  Check(o.cycles==2,"knob hit suppresses blank cycle");
  slider.IsMouseOverMe=false;
  o.mousePosition=new(90,102); Time.frameCount++; o.Update();
  bool bottom=o.cycles==2;
  var previous=o.cycles;
  o.mousePosition=new(90,233); Time.frameCount++; o.Update();
  bool extra=o.cycles==previous;
  previous=o.cycles;
  slider.mouseDragged=true; o.mousePosition=new(20,80); Time.frameCount++; o.Update();
  bool dragging=o.cycles==previous;
  slider.mouseDragged=false; previous=o.cycles; Time.frameCount++; o.Update();
  Check(o.cycles==previous+1,"genuine blank after release cycles");
  o.TouchInput.HasPointer=o.TouchInput.Canceled=true;
  o.mouseDown=true; Time.frameCount++; o.Update();
  Check(!o.downDuringPageUpdate,"canceled drag releases before the slider page update");
  Console.WriteLine($"track={bottom} extra_end={extra} drag={dragging}");
  Check(bottom && extra && dragging,"track, extra track length, and active drag suppress blank cycle");
 }
}

partial class Overlay : MockMenu {
    private int lastCycleInputFrame = -1;
// method: UpdateList
// method: Update
// optional-method: IsOnScrollBar
}
