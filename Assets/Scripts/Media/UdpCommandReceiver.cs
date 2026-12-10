using System;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;

namespace RtspSubsystem
{
    /// <summary>
    /// UDP 命令接收：后台线程监听，主线程队列消费（Unity API 不能跨线程调用）。
    /// 服务器发来的文本如 "Video1" / "【Video1】" / "Idle" / "Rtsp" 均可识别。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class UdpCommandReceiver : MonoBehaviour
    {
        [Tooltip("UDP 监听端口（服务器往这个端口发命令）")]
        public int port = 9000;

        public event Action<string> CommandReceived;

        private readonly ConcurrentQueue<string> _queue = new ConcurrentQueue<string>();
        private UdpClient _client;
        private Thread _thread;
        private volatile bool _running;

        private void Start()
        {
            StartListen();
        }

        private void StartListen()
        {
            try
            {
                _client = new UdpClient(new IPEndPoint(IPAddress.Any, port));
                _client.Client.ReceiveTimeout = 1000;
                _running = true;
                _thread = new Thread(ReceiveLoop) { IsBackground = true, Name = "UdpCommandReceiver" };
                _thread.Start();
                Debug.Log($"[UDP] 开始监听 0.0.0.0:{port}");
            }
            catch (Exception e)
            {
                Debug.LogError($"[UDP] 监听端口 {port} 失败: {e.Message}");
            }
        }

        private void ReceiveLoop()
        {
            var endpoint = new IPEndPoint(IPAddress.Any, 0);
            while (_running)
            {
                try
                {
                    var data = _client.Receive(ref endpoint);
                    string cmd = Encoding.UTF8.GetString(data).Trim();
                    if (!string.IsNullOrEmpty(cmd)) _queue.Enqueue(cmd);
                }
                catch (SocketException) { /* 超时，继续轮询 _running */ }
                catch (ObjectDisposedException) { break; }
                catch (Exception e)
                {
                    Debug.LogWarning($"[UDP] 接收异常: {e.Message}");
                    break;
                }
            }
        }

        private void Update()
        {
            while (_queue.TryDequeue(out var cmd))
            {
                Debug.Log($"[UDP] 收到命令: {cmd}");
                CommandReceived?.Invoke(cmd);
            }
        }

        /// <summary>规范化命令：去括号/空白，统一小写，取核心标识。</summary>
        public static string Normalize(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string s = raw.Trim().Trim('【', '】', '[', ']', '（', '）', '(', ')').Trim();
            return s.ToLowerInvariant();
        }

        private void OnDestroy()
        {
            _running = false;
            try { _client?.Close(); } catch { }
            if (_thread != null && _thread.IsAlive)
            {
                try { _thread.Join(500); } catch { }
            }
        }
    }
}
