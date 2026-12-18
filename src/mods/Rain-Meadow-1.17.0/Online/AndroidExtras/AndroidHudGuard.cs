using System;

namespace RainMeadow
{
    /// <summary>
    /// 兜住 HUD.Map.Draw（地图界面）抛出的空引用。
    /// 联机时玩家/房间数据尚未就绪的情况下打开地图，原版会在 HUD.Map.Draw 里空引用，
    /// 每帧抛异常 → 卡死/闪退。这里只吞异常并限次记录，不影响其它 HUD。
    /// </summary>
    internal static class AndroidHudGuard
    {
        private static bool installed;
        private static int errors;

        internal static void Install()
        {
            if (installed) return;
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
            catch (Exception e)
            {
                if (errors++ < 10)
                    UnityEngine.Debug.LogError("[AndroidExtras] HUD.Map.Draw guarded: "
                        + e.GetType().Name + " " + e.Message);
            }
        }
    }
}
