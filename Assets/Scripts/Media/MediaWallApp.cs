using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

namespace RtspSubsystem
{
    /// <summary>
    /// 媒体播放总控：根据 UDP 命令在 5 种界面间切换（全部 UGUI）。
    ///   Video1 —— 单视频「01心肺复苏」，播完停最后一帧
    ///   Video2 —— 视频列表「02海姆立克急救法」循环
    ///   Video3 —— 视频列表「01心肺复苏 + 02海姆立克急救法」循环
    ///   Rtsp  —— 显示已有 RTSP 监控墙
    ///   Idle  —— 静态 Texture/UI界面.png
    /// 视频区带播放 / 暂停 / 停止 / 重播 / 音量控制。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MediaWallApp : MonoBehaviour
    {
        private enum Mode { Idle, Video1, Video2, Video3, Rtsp }

        [Header("资源")]
        [Tooltip("静态 UI 图片（留空自动找 Textures/UI界面.png）")]
        public string idleImagePath = "";
        [Tooltip("视频目录（留空自动找 StreamingAssets/Videos 或 Assets/Videos）")]
        public string videoDir = "";

        [Header("UDP")]
        public int udpPort = 9000;

        [Header("快捷键盘（无服务器时本地验证）")]
        public bool enableHotkeys = true;

        private Canvas _canvas;
        private RectTransform _videoPanel;
        private RectTransform _idlePanelRoot;
        private VideoPlaybackController _video;
        private UdpCommandReceiver _udp;
        private RtspWallApp _rtsp;
        private Text _headerMode;
        private Text _status;
        private Button _btnPlay, _btnPause, _btnStop, _btnReplay;
        private Slider _sliderVolume;
        private RectTransform _controlBar;
        private Mode _mode = Mode.Idle;
        private Font _font;

        private static readonly Color ColBg = new Color32(11, 14, 18, 255);
        private static readonly Color ColBar = new Color32(20, 26, 34, 235);
        private static readonly Color ColText = new Color32(214, 224, 236, 255);
        private static readonly Color ColDim = new Color32(122, 138, 156, 255);
        private static readonly Color ColAccent = new Color32(64, 200, 255, 255);
        private static readonly Color ColBtn = new Color32(38, 48, 62, 255);

        private void Awake()
        {
            Application.runInBackground = true;
            _font = UiFactory.Font;
        }

        private void Start()
        {
            // RTSP 墙按需创建后立即停用（Start 协程不跑，不拉流），切到 Rtsp 模式才激活
            _rtsp = RtspWallBootstrap.EnsureCreated();
            _rtsp.gameObject.SetActive(false);

            BuildUI();

            _udp = gameObject.GetComponent<UdpCommandReceiver>();
            if (_udp == null) _udp = gameObject.AddComponent<UdpCommandReceiver>();
            _udp.port = udpPort;
            _udp.CommandReceived += OnCommand;

            _video.StateChanged += RefreshStatus;

            SwitchTo(Mode.Idle);
            Debug.Log("[Media] 总控就绪，默认 Idle 静态界面");
        }

        // ------------------------------------------------------------------ UI

        private void BuildUI()
        {
            _canvas = UiFactory.CreateCanvas(transform, "MediaWall_Canvas", 200);
            var root = (RectTransform)_canvas.transform;

            var bg = UiFactory.NewRect("Background", root);
            UiFactory.Stretch(bg);
            UiFactory.AddImage(bg, ColBg);

            // 顶栏
            var header = UiFactory.NewRect("Header", root);
            header.anchorMin = new Vector2(0, 1);
            header.anchorMax = new Vector2(1, 1);
            header.pivot = new Vector2(0.5f, 1);
            header.sizeDelta = new Vector2(0, 72);
            header.anchoredPosition = new Vector2(0, -8);
            var headerBar = UiFactory.AddImage(header, ColBar);
            headerBar.raycastTarget = false;

            var modeRt = UiFactory.NewRect("Mode", header);
            modeRt.anchorMin = new Vector2(0, 0);
            modeRt.anchorMax = new Vector2(0, 1);
            modeRt.pivot = new Vector2(0, 0.5f);
            modeRt.sizeDelta = new Vector2(900, 0);
            modeRt.anchoredPosition = new Vector2(24, 0);
            _headerMode = UiFactory.AddText(modeRt, "", 28, TextAnchor.MiddleLeft, ColAccent);
            _headerMode.fontStyle = FontStyle.Bold;

            var statusRt = UiFactory.NewRect("Status", header);
            statusRt.anchorMin = new Vector2(1, 0);
            statusRt.anchorMax = new Vector2(1, 1);
            statusRt.pivot = new Vector2(1, 0.5f);
            statusRt.sizeDelta = new Vector2(980, 0);
            statusRt.anchoredPosition = new Vector2(-24, 0);
            _status = UiFactory.AddText(statusRt, "", 20, TextAnchor.MiddleRight, ColDim);

            // -=视频播放区=-
            _videoPanel = UiFactory.NewRect("VideoPanel", root);
            _videoPanel.anchorMin = Vector2.zero;
            _videoPanel.anchorMax = Vector2.one;
            _videoPanel.offsetMin = new Vector2(0, 80);
            _videoPanel.offsetMax = new Vector2(0, -80);

            var videoObj = new GameObject("VideoPlayer");
            videoObj.transform.SetParent(_videoPanel, false);
            _video = videoObj.AddComponent<VideoPlaybackController>();
            _video.BindDisplay(_videoPanel);

            // 控制条
            _controlBar = UiFactory.NewRect("ControlBar", root);
            _controlBar.anchorMin = new Vector2(0, 0);
            _controlBar.anchorMax = new Vector2(1, 0);
            _controlBar.pivot = new Vector2(0.5f, 0);
            _controlBar.sizeDelta = new Vector2(0, 76);
            _controlBar.anchoredPosition = Vector2.zero;
            var cbg = UiFactory.AddImage(_controlBar, ColBar);
            cbg.raycastTarget = true;

            float btnW = 130f, gap = 16f, x = 24f;
            _btnPlay = MakeButton(_controlBar, "播放", x, ref x, btnW, gap, () => _video.Play());
            _btnPause = MakeButton(_controlBar, "暂停", x, ref x, btnW, gap, () => _video.Pause());
            _btnStop = MakeButton(_controlBar, "停止", x, ref x, btnW, gap, () => _video.Stop());
            _btnReplay = MakeButton(_controlBar, "重播", x, ref x, btnW, gap, () => _video.Replay());

            var volRt = UiFactory.NewRect("Volume", _controlBar);
            volRt.anchorMin = new Vector2(0, 0.5f);
            volRt.anchorMax = new Vector2(0, 0.5f);
            volRt.pivot = new Vector2(0, 0.5f);
            volRt.sizeDelta = new Vector2(300, 40);
            volRt.anchoredPosition = new Vector2(x + 20, 0);
            var volLabel = UiFactory.AddText(volRt, "音量", 20, TextAnchor.MiddleLeft, ColDim);
            volLabel.rectTransform.sizeDelta = new Vector2(60, 40);
            volLabel.rectTransform.anchoredPosition = Vector2.zero;

            var sliderRt = UiFactory.NewRect("Slider", volRt);
            sliderRt.anchorMin = new Vector2(0, 0.5f);
            sliderRt.anchorMax = new Vector2(0, 0.5f);
            sliderRt.pivot = new Vector2(0, 0.5f);
            sliderRt.sizeDelta = new Vector2(220, 36);
            sliderRt.anchoredPosition = new Vector2(72, 0);
            _sliderVolume = sliderRt.gameObject.AddComponent<Slider>();
            var fillArea = UiFactory.NewRect("Fill Area", sliderRt);
            UiFactory.Stretch(fillArea, 6);
            var fill = UiFactory.NewRect("Fill", fillArea);
            UiFactory.Stretch(fill);
            UiFactory.AddImage(fill, ColAccent);
            _sliderVolume.fillRect = (RectTransform)fill;
            var handle = UiFactory.NewRect("Handle", sliderRt);
            handle.sizeDelta = new Vector2(20, 30);
            UiFactory.AddImage(handle, Color.white);
            _sliderVolume.handleRect = handle;
            _sliderVolume.targetGraphic = handle.GetComponent<Image>();
            _sliderVolume.minValue = 0f;
            _sliderVolume.maxValue = 1f;
            _sliderVolume.value = 1f;
            _sliderVolume.onValueChanged.AddListener(v => _video.SetVolume(v));

            var tipRt = UiFactory.NewRect("Tip", _controlBar);
            tipRt.anchorMin = new Vector2(1, 0);
            tipRt.anchorMax = new Vector2(1, 1);
            tipRt.pivot = new Vector2(1, 0.5f);
            tipRt.sizeDelta = new Vector2(700, 0);
            tipRt.anchoredPosition = new Vector2(-24, 0);
            UiFactory.AddText(tipRt, "UDP: Video1 / Video2 / Video3 / Rtsp / Idle    ·    1-5 快捷键", 18, TextAnchor.MiddleRight, ColDim);

            // -=静态 Idle 页面=-（节点必须在 Canvas 下，SetActive 才能正确显隐）
            _idlePanelRoot = UiFactory.NewRect("IdlePanelRoot", root);
            UiFactory.Stretch(_idlePanelRoot);
            var idleGo = new GameObject("IdleView");
            idleGo.transform.SetParent(transform, false);
            var idle = idleGo.AddComponent<IdlePanel>();
            idle.Build(_idlePanelRoot, ResolveIdleImage());
        }

        private Button MakeButton(RectTransform parent, string label, float x, ref float cursor, float w, float gap, UnityEngine.Events.UnityAction onClick)
        {
            var rt = UiFactory.NewRect("Btn_" + label, parent);
            rt.anchorMin = new Vector2(0, 0.5f);
            rt.anchorMax = new Vector2(0, 0.5f);
            rt.pivot = new Vector2(0, 0.5f);
            rt.sizeDelta = new Vector2(w, 44);
            rt.anchoredPosition = new Vector2(x, 0);
            cursor = x + w + gap;
            return UiFactory.AddButton(rt, label, ColBtn, ColText, onClick);
        }

        // ------------------------------------------------------------------ 模式切换

        private void OnCommand(string raw)
        {
            string cmd = UdpCommandReceiver.Normalize(raw);
            switch (cmd)
            {
                case "video1": SwitchTo(Mode.Video1); break;
                case "video2": SwitchTo(Mode.Video2); break;
                case "video3": SwitchTo(Mode.Video3); break;
                case "rtsp": SwitchTo(Mode.Rtsp); break;
                case "idle": SwitchTo(Mode.Idle); break;
                default: Debug.LogWarning($"[Media] 未知命令: {raw}"); break;
            }
        }

        private void Update()
        {
            if (!enableHotkeys) return;
            if (Input.GetKeyDown(KeyCode.Alpha1)) OnCommand("Video1");
            if (Input.GetKeyDown(KeyCode.Alpha2)) OnCommand("Video2");
            if (Input.GetKeyDown(KeyCode.Alpha3)) OnCommand("Video3");
            if (Input.GetKeyDown(KeyCode.Alpha4)) OnCommand("Rtsp");
            if (Input.GetKeyDown(KeyCode.Alpha5)) OnCommand("Idle");
            if (Input.GetKeyDown(KeyCode.Space) && (_mode == Mode.Video1 || _mode == Mode.Video2 || _mode == Mode.Video3))
                _video.TogglePlay();
        }

        private void SwitchTo(Mode mode)
        {
            _mode = mode;
            bool isRtsp = mode == Mode.Rtsp;
            bool isVideo = mode == Mode.Video1 || mode == Mode.Video2 || mode == Mode.Video3;

            // 总控 Canvas 在 RTSP 模式下隐藏（RTSP 墙有自己的 Canvas）
            _canvas.enabled = !isRtsp;
            if (_idlePanelRoot != null) _idlePanelRoot.gameObject.SetActive(mode == Mode.Idle);
            _videoPanel.gameObject.SetActive(isVideo);
            _controlBar.gameObject.SetActive(isVideo);

            if (_rtsp != null) _rtsp.gameObject.SetActive(isRtsp);

            if (mode == Mode.Video1)
                _video.PlayList(new[] { ResolveVideo("01心肺复苏") }, VideoPlayMode.SingleHoldLastFrame);
            else if (mode == Mode.Video2)
                _video.PlayList(new[] { ResolveVideo("02海姆立克急救法") }, VideoPlayMode.LoopList);
            else if (mode == Mode.Video3)
                _video.PlayList(new[] { ResolveVideo("01心肺复苏"), ResolveVideo("02海姆立克急救法") }, VideoPlayMode.LoopList);
            else if (mode == Mode.Idle)
                _video.Stop();

            RefreshStatus();
            Debug.Log($"[Media] 切换到 {mode}");
        }

        private void RefreshStatus()
        {
            if (_headerMode == null) return;
            _headerMode.text = "模式: " + _mode;
            switch (_mode)
            {
                case Mode.Video1:
                case Mode.Video2:
                case Mode.Video3:
                    _status.text = $"{(_video.IsPlaying ? "播放中" : "已暂停")}   ·   视频 {Mathf.Max(0, _video.Index + 1)}/{_video.Count}   ·   音量 {Mathf.RoundToInt(_video.Volume * 100)}%";
                    break;
                case Mode.Rtsp:
                    _status.text = "RTSP 监控墙";
                    break;
                default:
                    _status.text = "静态界面 · 等待 UDP 命令";
                    break;
            }
        }

        // ------------------------------------------------------------------ 资源路径

        private string ResolveIdleImage()
        {
            if (!string.IsNullOrEmpty(idleImagePath)) return idleImagePath;
            string[] candidates =
            {
                Path.Combine(Application.dataPath, "Textures", "UI界面.png"),
                Path.Combine(Application.streamingAssetsPath, "Texture", "UI界面.png"),
            };
            foreach (var p in candidates) if (File.Exists(p)) return p;
            return candidates[0];
        }

        private string ResolveVideo(string name)
        {
            if (!string.IsNullOrEmpty(videoDir)) return Path.Combine(videoDir, name + ".mp4");
            string[] candidates =
            {
                Path.Combine(Application.streamingAssetsPath, "Videos", name + ".mp4"),
                Path.Combine(Application.dataPath, "Videos", name + ".mp4"),
            };
            foreach (var p in candidates) if (File.Exists(p)) return p;
            Debug.LogWarning($"[Media] 未找到视频: {name}");
            return candidates[0];
        }

        private void OnDestroy()
        {
            if (_udp != null) _udp.CommandReceived -= OnCommand;
            if (_video != null) _video.StateChanged -= RefreshStatus;
        }
    }
}
