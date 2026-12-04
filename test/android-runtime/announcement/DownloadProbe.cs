using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;

namespace UnityEngine {
    public enum TextureFormat { RGBA32 }
    public class Texture2D {
        public static List<Texture2D> Created=new();
        public int destroyed;
        public Texture2D(int w,int h,TextureFormat f,bool m) { Created.Add(this); }
        public bool LoadImage(byte[] bytes) {
            if (bytes[0]==2) throw new Exception("decode");
            return bytes[0]==1;
        }
    }
    static class Object { public static void Destroy(Texture2D t) { if(++t.destroyed!=1) throw new Exception("double destroy"); } }
    static class Debug { public static void LogError(string _) {} public static void LogWarning(string _) {} }
}
namespace UnityEngine.Networking {
    class UnityWebRequest : IDisposable {
        public enum Result { Success, ConnectionError }
        public static UnityWebRequest Get(string url)=>new(byte.Parse(url));
        public int timeout;
        public Result result=Result.Success;
        public Handler downloadHandler;
        public UnityWebRequest(byte b) { downloadHandler=new Handler{data=new[]{b}}; }
        public object SendWebRequest()=>null;
        public void Dispose(){}
        public class Handler { public byte[] data; }
    }
}
class ProcessManager {
    public int shown;
    public void ShowDialog(AnnoncementDialog dialog) { shown++; dialog.ShutDownProcess(); }
}
class AnnoncementDialog {
    public class ButtonSpec {}
    public static bool RejectBuild,FailConstructor;
    readonly List<Texture2D> frames;
    public AnnoncementDialog(ProcessManager pm,string a,string b,string c,string d,List<ButtonSpec> buttons,Action update,Action<string> dismiss,List<Texture2D> textures,float fps) {
        if(FailConstructor) throw new Exception("constructor");
        frames=textures;
    }
    public bool Build()=>!RejectBuild;
    public void ShutDownProcess() {
        if(frames==null) return;
        foreach(var f in frames) UnityEngine.Object.Destroy(f);
        frames.Clear();
    }
}
class UpdateChecker {
    static List<string> noticeImages=new();
    static string noticeTitle="",noticeSubtitle="",noticeMessage="";
    static float noticeFps=8;
    static string Proxyify(string url)=>url;
    static void BeginDownload(){}
    static void OnNoticeDismissed(string _){}
    // METHODS

    static ProcessManager Run(bool cancel,params string[] images) {
        Texture2D.Created.Clear();
        noticeImages=new(images);
        var pm=new ProcessManager();
        var iterator=DownloadImagesThenShow(pm,"",new());
        try {
            if(cancel) {
                iterator.MoveNext();
                iterator.MoveNext();
            }
            else while(iterator.MoveNext()) {}
        }
        catch (Exception e) { Console.WriteLine("escaped: " + e.Message); }
        finally { (iterator as IDisposable)?.Dispose(); }
        return pm;
    }
    static bool Released(int count) => Texture2D.Created.Count==count && Texture2D.Created.TrueForAll(t=>t.destroyed==1);
    static int Main() {
        var good=Run(false,"1","0","2");
        bool decode=good.shown==1&&Released(3);
        var cancel=Run(true,"1","1");
        bool cancelled=cancel.shown==0&&Released(1);
        AnnoncementDialog.RejectBuild=true;
        var rejected=Run(false,"1");
        bool build=rejected.shown==0&&Released(1);
        AnnoncementDialog.FailConstructor=true;
        var broken=Run(false,"1");
        bool constructed=broken.shown==0&&Released(1);
        Console.WriteLine($"decode={decode} cancelled={cancelled} build={build} ctor={constructed}");
        return decode&&cancelled&&build&&constructed ? 0 : 1;
    }
}
