using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine {
    public struct Vector2(float x, float y) { public float x=x,y=y; }
    static class Mathf {
        public static float Max(float a,float b)=>Math.Max(a,b);
    }
    static class Object { public static void Destroy(Texture2D t) { if(++t.destroyed!=1) throw new Exception("double destroy"); } }
    static class Debug { public static void LogError(string _) {} }
    public class Texture2D { public int width=30,height=15,destroyed; }
}
class Container { public void AddChild(FSprite sprite) {} }
class MenuObject { public Container Container=new(); }
class FSprite(object element) {
    public object Element=element;
    public float scaleX,scaleY;
    public void SetPosition(Vector2 _) {}
    public void RemoveFromContainer() { Removed=true; }
    public bool Removed;
}
class FAtlas(string name,Texture2D texture) {
    public string name=name;
    public Texture2D texture=texture;
    public List<object> elements=new(){texture};
}
class FAtlasManager {
    public int calls,failAt=-1;
    public Dictionary<string,FAtlas> atlases=new();
    public FAtlas LoadAtlasFromTexture(string name,Texture2D texture,bool fromAsset) {
        if(atlases.TryGetValue(name,out var atlas)) return atlas;
        if(calls++==failAt) throw new InvalidOperationException("simulated registration failure");
        return atlases[name]=new FAtlas(name,texture);
    }
    public void UnloadAtlas(string name) {
        UnityEngine.Object.Destroy(atlases[name].texture);
        atlases.Remove(name);
    }
}
static class Futile { public static FAtlasManager atlasManager=new(); }
class Dialog { public virtual void ShutDownProcess() {} }

class AnnoncementDialog : Dialog {
    const float PadX=36;
    Vector2 size=new(900,580),pos;
    MenuObject dialogPage=new();
    List<Texture2D> frames;
    FAtlas[] frameAtlases;
    FSprite imageSprite;
    AnnoncementDialog(List<Texture2D> frames){this.frames=frames;}
    // FIELD
    // METHODS

    static int Main() {
        var first=new Texture2D(); var second=new Texture2D();
        var dialogA=new AnnoncementDialog(new(){first});
        var dialogB=new AnnoncementDialog(new(){second});
        dialogA.PlaceImage(100);
        dialogB.PlaceImage(100);
        bool fresh=ReferenceEquals(dialogB.imageSprite.Element,second);
        var spriteA=dialogA.imageSprite;
        dialogA.ShutDownProcess();
        dialogA.ShutDownProcess();
        bool releaseA=first.destroyed==1&&second.destroyed==0&&spriteA.Removed;
        dialogB.ShutDownProcess();
        bool releaseB=second.destroyed==1&&Futile.atlasManager.atlases.Count==0;
        Console.WriteLine($"fresh={fresh} A={releaseA} B={releaseB}");

        Futile.atlasManager=new(){failAt=1};
        var a=new Texture2D(); var b=new Texture2D(); var c=new Texture2D();
        var failure=new AnnoncementDialog(new(){a,b,c});
        failure.PlaceImage(100);
        bool rollback=a.destroyed==1&&b.destroyed==1&&c.destroyed==1&&Futile.atlasManager.atlases.Count==0;
        failure.ShutDownProcess();
        Console.WriteLine($"partial-create-clean={rollback}");
        return fresh&&releaseA&&releaseB&&rollback?0:1;
    }
}
