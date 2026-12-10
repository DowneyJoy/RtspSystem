using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

namespace RtspSubsystem
{
    /// <summary>
    /// 全屏视频播放模块（UGUI）：VideoPlayer → RenderTexture → RawImage 显示。
    /// 两种模式：
    ///   SingleHoldLastFrame —— 单个视频播放，播完暂停停留在最后一帧；
    ///   LoopList           —— 视频列表（1 个或多个）顺序循环播放。
    /// 提供播放 / 暂停 / 停止 / 重播 / 音量控制。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class VideoPlaybackController : MonoBehaviour
    {
        private VideoPlayer _player;
        private AudioSource _audio;
        private RawImage _raw;
        private RenderTexture _rt;
        private readonly List<string> _urls = new List<string>();
        private int _index = -1;
        private VideoPlayMode _mode = VideoPlayMode.SingleHoldLastFrame;
        private float _volume = 1f;

        public VideoPlayMode Mode => _mode;
        public int Index => _index;
        public int Count => _urls.Count;
        public bool IsPlaying => _player != null && _player.isPlaying;
        public float Volume => _volume;

        /// <summary>播放状态变化（供 UI 显示）。</summary>
        public event Action StateChanged;

        private void Awake()
        {
            _audio = gameObject.GetComponent<AudioSource>();
            if (_audio == null) _audio = gameObject.AddComponent<AudioSource>();
            _audio.playOnAwake = false;
            _audio.loop = false;
            _audio.volume = _volume;

            _player = gameObject.GetComponent<VideoPlayer>();
            if (_player == null) _player = gameObject.AddComponent<VideoPlayer>();
            _player.playOnAwake = false;
            _player.isLooping = false;
            _player.skipOnDrop = true;
            _player.renderMode = VideoRenderMode.RenderTexture;
            _player.audioOutputMode = VideoAudioOutputMode.AudioSource;
            _player.SetTargetAudioSource(0, _audio);
            _player.loopPointReached += OnLoopPointReached;
            _player.errorReceived += OnErrorReceived;
            _player.prepareCompleted += OnPrepareCompleted;

            _rt = new RenderTexture(1920, 1080, 0, RenderTextureFormat.ARGB32)
            {
                name = "VideoRT",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                useMipMap = false,
                autoGenerateMips = false
            };
            _rt.Create();
            _player.targetTexture = _rt;
        }

        /// <summary>绑定到 UGUI 显示区域（RawImage 全屏铺满）。</summary>
        public void BindDisplay(RectTransform area)
        {
            if (_raw == null)
            {
                var rt = UiFactory.NewRect("VideoDisplay", area);
                UiFactory.Stretch(rt);
                _raw = rt.gameObject.AddComponent<RawImage>();
                _raw.color = Color.white;
                _raw.raycastTarget = false;
            }
            _raw.texture = _rt;
        }

        /// <summary>加载播放列表并开始播放。</summary>
        /// <param name="urls">视频绝对路径列表</param>
        /// <param name="mode">SingleHoldLastFrame / LoopList</param>
        public void PlayList(IList<string> urls, VideoPlayMode mode)
        {
            _urls.Clear();
            if (urls != null)
            {
                foreach (var u in urls)
                    if (!string.IsNullOrEmpty(u)) _urls.Add(u);
            }
            if (_urls.Count == 0)
            {
                Debug.LogError("[Video] 播放列表为空");
                return;
            }

            _mode = mode;
            _index = 0;
            _player.isLooping = false; // 最后一帧暂停 / 列表切换都由 loopPointReached 处理
            StartCurrent();
        }

        private void StartCurrent()
        {
            if (_index < 0 || _index >= _urls.Count) return;
            _player.Stop();
            _player.url = _urls[_index];
            // 异步prepare，完成后在回调里 Play（直接 Play 在部分编码器上会停在 paused）
            _player.Prepare();
            _audio.volume = _volume;
            Debug.Log($"[Video] 加载 {(_index + 1)}/{_urls.Count}: {_urls[_index]}");
        }

        private void OnPrepareCompleted(VideoPlayer source)
        {
            if (_raw != null) _raw.texture = _rt; // Stop 后 texture 被清空，恢复播放时挂回
            source.Play();
            Raise();
            Debug.Log($"[Video] 开始播放 {(_index + 1)}/{_urls.Count}");
        }

        public void Play()
        {
            if (_urls.Count == 0) return;
            if (_player.isPlaying) return;
            if (_player.isPrepared) { _player.Play(); Raise(); }
            else StartCurrent();
        }

        public void Pause()
        {
            if (_player.isPlaying)
            {
                _player.Pause();
                Raise();
            }
        }

        public void TogglePlay()
        {
            if (IsPlaying) Pause(); else Play();
        }

        /// <summary>停止：停帧并清空画面。</summary>
        public void Stop()
        {
            _player.Stop();
            if (_raw != null) _raw.texture = null;
            Raise();
        }

        /// <summary>重播：从头播放当前视频。</summary>
        public void Replay()
        {
            if (_urls.Count == 0) return;
            StartCurrent();
        }

        public void SetVolume(float v)
        {
            _volume = Mathf.Clamp01(v);
            _audio.volume = _volume;
            Raise();
        }

        private void OnLoopPointReached(VideoPlayer source)
        {
            if (_mode == VideoPlayMode.SingleHoldLastFrame)
            {
                // 播放完成：停在最后一帧（不 Stop，画面保留）
                source.Pause();
                Raise();
                Debug.Log("[Video] 单视频播放完成，停留在最后一帧");
            }
            else
            {
                // 列表循环：切下一个，到末尾回到第一个
                _index = (_index + 1) % _urls.Count;
                StartCurrent();
            }
        }

        private void OnErrorReceived(VideoPlayer source, string message)
        {
            Debug.LogError($"[Video] 播放错误: {message} url={source.url}");
            Raise();
        }

        private void Raise()
        {
            StateChanged?.Invoke();
        }

        private void OnDestroy()
        {
            if (_player != null)
            {
                _player.loopPointReached -= OnLoopPointReached;
                _player.errorReceived -= OnErrorReceived;
                _player.prepareCompleted -= OnPrepareCompleted;
                _player.Stop();
            }
            if (_rt != null)
            {
                _rt.Release();
                Destroy(_rt);
                _rt = null;
            }
        }
    }

    public enum VideoPlayMode
    {
        SingleHoldLastFrame,
        LoopList
    }
}
