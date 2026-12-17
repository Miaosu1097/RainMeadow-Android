#if MEADOW_STEAM_PROBE
using System;
using UnityEngine;

namespace RainMeadow
{
    /// <summary>
    /// 静音循环播放（音量 0、不抢音频焦点、优先级最低）。
    /// 目的：Android 会把“正在播放音频”的进程算作 perceptible（不会被冻结、也不易被回收），
    /// 在 mod 没权限建前台服务的前提下，等于加一层轻量保活。
    /// </summary>
    internal static class AndroidKeepAliveAudio
    {
        private static AudioSource source;

        internal static void Start()
        {
            try
            {
                if (source != null)
                {
                    if (!source.isPlaying) source.Play();
                    return;
                }
                var go = new GameObject("RainMeadowKeepAliveAudio");
                UnityEngine.Object.DontDestroyOnLoad(go);
                const int rate = 8000;
                var data = new float[rate]; // 1 秒全静音
                var clip = AudioClip.Create("rm-silence", data.Length, 1, rate, false);
                clip.SetData(data, 0);
                source = go.AddComponent<AudioSource>();
                source.clip = clip;
                source.loop = true;
                source.volume = 0f;
                source.playOnAwake = false;
                source.spatialBlend = 0f;
                source.ignoreListenerPause = true;
                source.priority = 255; // 最低优先级，不影响其他音效
                source.Play();
                UnityEngine.Debug.Log("[SteamAuto] keepalive audio started");
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[SteamAuto] keepalive audio fail: " + e.GetType().Name + ": " + e.Message);
            }
        }

        internal static void Stop()
        {
            try
            {
                if (source != null)
                {
                    source.Stop();
                    UnityEngine.Object.Destroy(source.gameObject);
                    source = null;
                }
            }
            catch { }
        }
    }
}
#endif
