using UnityEngine;

namespace RtspSubsystem
{
    /// <summary>
    /// 免场景配置入口：进入 Play（或启动 Player）后自动创建一个承载监控墙的对象。
    /// 场景里已经有 RtspWallApp 就不会重复创建。
    /// </summary>
    public static class RtspWallBootstrap
    {
        // 默认关闭自动创建：由 MediaWallApp 总控按需启用 RTSP 墙，避免非 RTSP 模式下 4 路 ffmpeg 空跑
        public static bool Enabled = false;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            // 媒体总控（MediaWallApp）接管时，由它按需创建/激活 RTSP 墙，避免默认就占用 4 路解码
            if (Object.FindObjectOfType<MediaWallApp>() != null) return;
            if (!Enabled) return;
            if (Object.FindObjectOfType<RtspWallApp>() != null) return;

            var go = new GameObject("RTSP Wall");
            Object.DontDestroyOnLoad(go);
            go.AddComponent<RtspWallApp>();
        }

        /// <summary>供 MediaWallApp 按需创建 RTSP 墙实例。</summary>
        public static RtspWallApp EnsureCreated()
        {
            var existing = Object.FindObjectOfType<RtspWallApp>();
            if (existing != null) return existing;
            var go = new GameObject("RTSP Wall");
            Object.DontDestroyOnLoad(go);
            return go.AddComponent<RtspWallApp>();
        }
    }
}
