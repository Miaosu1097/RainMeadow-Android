using System;
using UnityEngine;

namespace RainMeadow;

public static class RippleDeathAccessibility
{
    public static void Apply()
    {
        On.Watcher.RippleDeathEffect.InitiateSprites += RippleDeathEffect_InitiateSprites;
    }

    static bool Enabled => RainMeadow.rainMeadowOptions != null && RainMeadow.rainMeadowOptions.ReduceScreenDistortion.Value;

    static void RippleDeathEffect_InitiateSprites(On.Watcher.RippleDeathEffect.orig_InitiateSprites orig, Watcher.RippleDeathEffect self, RoomCamera.SpriteLeaser sLeaser, RoomCamera rCam)
    {
        orig(self, sLeaser, rCam);
        if (!Enabled || sLeaser.sprites == null || sLeaser.sprites.Length == 0)
        {
            return;
        }
        if (rCam.game.rainWorld.Shaders.TryGetValue("RippleDeathNoDistort", out var rippleDeathShader))
            sLeaser.sprites[0].shader = rippleDeathShader;
        // 安卓兼容：旧版 Android assetbundle 可能没有新 Shader，保留原 Shader 避免 KeyNotFound 崩溃
    }
}
