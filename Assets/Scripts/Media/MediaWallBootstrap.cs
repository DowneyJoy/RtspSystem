using UnityEngine;

namespace RtspSubsystem
{
    /// <summary>
    /// 媒体总控入口：进 Play 自动创建 MediaWallApp（默认 Idle 静态界面），
    /// 通过 UDP 命令 / 快捷键 1-5 切换五种模式。
    /// </summary>
    public static class MediaWallBootstrap
    {
        public static bool Enabled = true;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (!Enabled) return;
            if (Object.FindObjectOfType<MediaWallApp>() != null) return;

            var go = new GameObject("Media Wall");
            Object.DontDestroyOnLoad(go);
            go.AddComponent<MediaWallApp>();
        }
    }
}
