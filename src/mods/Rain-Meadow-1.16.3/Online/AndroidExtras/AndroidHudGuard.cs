using System;

namespace RainMeadow
{
    /// <summary>
    /// 联机时打开地图，玩家或房间数据可能尚未就绪。
    /// </summary>
    internal static class AndroidHudGuard
    {
        private static bool installed;
        private static int errors;

        internal static void Install()
        {
            if (installed || UnityEngine.Application.platform != UnityEngine.RuntimePlatform.Android) return;
            installed = true;
            try
            {
                On.HUD.Map.Draw += MapDraw;
                UnityEngine.Debug.Log("[AndroidExtras] hudguard: HUD.Map.Draw guarded");
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogError("[AndroidExtras] hudguard install failed: " + e);
            }
        }

        private static void MapDraw(On.HUD.Map.orig_Draw orig, HUD.Map self, float timeStacker)
        {
            try
            {
                orig(self, timeStacker);
            }
            catch (NullReferenceException e) when (OnlineManager.lobby != null)
            {
                if (errors++ < 10)
                    UnityEngine.Debug.LogError("[AndroidExtras] HUD.Map.Draw guarded: "
                        + e.GetType().Name + " " + e.Message);
            }
        }
    }
}
