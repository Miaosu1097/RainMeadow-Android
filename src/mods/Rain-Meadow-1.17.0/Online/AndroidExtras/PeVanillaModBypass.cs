using System;
using System.Linq;
namespace RainMeadow
{
    /// <summary>
    /// PE独有：绕开禁用原版模组检测。
    /// 进入未启用原版模组（重制/更多蛞蝓猫/观望者/探险/惬意合作）的房间时，
    /// 不关闭模组也不重启游戏，而是在大厅期间把 ModManager 对应标志临时置 false；
    /// 进入有该模组的房间则保持 true；离开大厅（或关闭开关）后恢复为本地真实状态。
    /// </summary>
    internal static class PeVanillaModBypass
    {
        internal static readonly string[] OfficialModIds =
        {
            MoreSlugcats.MMF.MOD_ID,
            MoreSlugcats.MoreSlugcats.MOD_ID,
            Watcher.Watcher.MOD_ID,
            Expedition.Expedition.MOD_ID,
            JollyCoop.JollyCoop.MOD_ID,
        };

        internal static bool IsOfficialMod(string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            for (int i = 0; i < OfficialModIds.Length; i++)
                if (OfficialModIds[i] == id) return true;
            return false;
        }

        internal static bool Enabled
        {
            get
            {
                try { return RainMeadow.rainMeadowOptions != null && RainMeadow.rainMeadowOptions.PeBypassVanillaModCheck.Value; }
                catch { return false; }
            }
        }

        private static bool IsActive(string id)
        {
            try { return ModManager.ActiveMods.Any(mod => mod.id == id); }
            catch { return false; }
        }

        internal static void Tick()
        {
            try
            {
                Lobby lobby = OnlineManager.lobby;
                string[] required = null;
                if (Enabled && lobby != null && lobby.modsChecked && lobby.requiredmods != null)
                    required = lobby.requiredmods;

                bool realMmf = IsActive(MoreSlugcats.MMF.MOD_ID);
                bool realMsc = IsActive(MoreSlugcats.MoreSlugcats.MOD_ID);
                bool realWatcher = IsActive(Watcher.Watcher.MOD_ID);
                bool realExpedition = IsActive(Expedition.Expedition.MOD_ID);
                bool realJolly = IsActive(JollyCoop.JollyCoop.MOD_ID);

                bool wantMmf = realMmf && (required == null || required.Contains(MoreSlugcats.MMF.MOD_ID));
                bool wantMsc = realMsc && (required == null || required.Contains(MoreSlugcats.MoreSlugcats.MOD_ID));
                bool wantWatcher = realWatcher && (required == null || required.Contains(Watcher.Watcher.MOD_ID));
                bool wantExpedition = realExpedition && (required == null || required.Contains(Expedition.Expedition.MOD_ID));
                bool wantJolly = realJolly && (required == null || required.Contains(JollyCoop.JollyCoop.MOD_ID));

                if (ModManager.MMF != wantMmf) ModManager.MMF = wantMmf;
                if (ModManager.MSC != wantMsc) ModManager.MSC = wantMsc;
                if (ModManager.Watcher != wantWatcher) ModManager.Watcher = wantWatcher;
                if (ModManager.Expedition != wantExpedition) ModManager.Expedition = wantExpedition;
                if (ModManager.JollyCoop != wantJolly) ModManager.JollyCoop = wantJolly;
                if (ModManager.CoopAvailable != wantJolly) ModManager.CoopAvailable = wantJolly;
            }
            catch (Exception e)
            {
                try { UnityEngine.Debug.LogWarning("[AndroidExtras] vanilla mod bypass tick failed: " + e.Message); } catch { }
            }
        }
    }
}
