// include: OnlineUIComponents/SpectatorTouchInput.cs
using System;
using UnityEngine;
using RainMeadow;

namespace UnityEngine
{
    public readonly struct Vector2(float x, float y) { public readonly float x=x, y=y; }
    public readonly struct Rect(float x,float y,float w,float h) {
        public readonly float xMin=x, yMin=y, width=w, height=h;
        public static Rect MinMaxRect(float x,float y,float right,float top)=>new(x,y,right-x,top-y);
    }
    public enum TouchPhase { Began,Moved,Stationary,Ended,Canceled }
    public readonly struct Touch(int id,TouchPhase phase,Vector2 pos) {
        public readonly int fingerId=id;
        public readonly TouchPhase phase=phase;
        public readonly Vector2 position=pos;
    }
    public struct Vector3 { public float x,y; }
    public enum RenderMode { ScreenSpaceOverlay }
    public enum RuntimePlatform { Android }
    public static class Application { public static RuntimePlatform platform=RuntimePlatform.Android; }
    public static class RectTransformUtility {
        public static Vector2 WorldToScreenPoint(object cam,Vector3 point)=>new(point.x,point.y);
    }
    public class Canvas { public RenderMode renderMode; public object worldCamera; }
    public class Image {
        public readonly Transform rectTransform=new();
        public Canvas canvas;
    }
    public class Transform {
        public void GetWorldCorners(Vector3[] corners) {
            corners[0]=new Vector3{x=100,y=40};
            corners[2]=new Vector3{x=2100,y=1040};
        }
    }
    public static class Time { public static int frameCount; }
    public static class Screen { public static int width=2400,height=1080; }
    public static class Input {
        public static bool simulateMouseWithTouches;
        public static Touch[] touches=[];
        public static int touchCount => touches.Length;
        public static Touch GetTouch(int i)=>touches[i];
    }
}
static class PortDisplay { public static Rect ScreenRect=new(100,40,2000,1000); }
class FScreen { public int pixelWidth=1000,pixelHeight=500; }
class Futile { public static Futile instance=new(); public Image PortCameraImage=new(); public static FScreen screen=new(); }

static class TouchProbe
{
    static void Check(bool t,string name)
    {
        if (!t) throw new Exception(name);
        Console.WriteLine(name);
    }
    static Touch T(int id,TouchPhase phase,float x,float y)=>new(id,phase,new(x,y));
    static void Set(SpectatorTouchInput input,params Touch[] touches)
    {
        Time.frameCount++;
        Input.touches=touches;
        input.Sample();
    }

    static void Main()
    {
        var input=new SpectatorTouchInput();
        Set(input,T(7,TouchPhase.Began,1500,440));
        Check(input.HasPointer && input.Began && input.Held && input.Position.x==700 && input.Position.y==200,"offset scale and raw touch down");
        Set(input,T(8,TouchPhase.Began,200,100),T(7,TouchPhase.Moved,1700,540));
        Check(input.HasPointer && !input.Began && input.Held && input.Position.x==800 && input.Position.y==250,"second finger cannot capture");
        Set(input,T(7,TouchPhase.Ended,1700,540));
        Check(input.HasPointer && !input.Held && !input.Began && !input.Canceled,"release preserves location and drops hold");
        Input.touches=[T(8,TouchPhase.Began,200,100)];
        input.Sample();
        Check(!input.Began && !input.Held,"second update of release frame cannot reacquire");
        Set(input,T(8,TouchPhase.Stationary,200,100));
        Check(!input.HasPointer,"no capture of already-held touch");
        Set(input,T(9,TouchPhase.Began,80,100));
        Check(input.Position.x<0,"letterbox position stays outside menu rather than clamping");
        Set(input,T(9,TouchPhase.Canceled,80,100));
        Check(input.HasPointer && input.Canceled && !input.Held,"cancel propagates");
        Set(input,T(10,TouchPhase.Began,115,100));
        Set(input);
        Check(input.HasPointer && input.Canceled && !input.Held,"lost finger cancels");
        PortDisplay.ScreenRect=new();
        Set(input,T(12,TouchPhase.Began,1500,440));
        Check(input.Position.x==700 && input.Position.y==200,"camera image corner fallback");
        Set(input,T(12,TouchPhase.Ended,1500,440));
        Input.simulateMouseWithTouches=true;
        Set(input,T(11,TouchPhase.Began,1500,440));
        Check(!input.HasPointer && !input.Began,"native mouse simulation takes precedence");
    }
}
