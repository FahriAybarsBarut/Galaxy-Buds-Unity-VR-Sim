using System;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;

namespace Archura.BudsVRSimulator
{
    /// <summary>
    /// Receives BudsVR JSON packets over UDP on a background thread and emits
    /// validated tracking data on Unity's main thread.
    /// </summary>
    public class BudsHeadtrackingReceiver : MonoBehaviour
    {
        public int port = 7777;
        public string listenAddress = "127.0.0.1";
        public bool autoStart = true;
        public bool logPackets;
        public float connectionTimeout = 1.0f;
        public bool useLatestOnly = true;

        public event Action<BudsHeadtrackingData> OnTrackingDataReceived;
        public event Action<BudsConnectionStatus> OnStatusChanged;
        public event Action OnConnectionLost;
        public event Action OnConnectionRestored;

        private readonly ConcurrentQueue<string> packetQueue = new ConcurrentQueue<string>();
        private readonly object latestPacketLock = new object();
        private readonly BudsConnectionStatus status = new BudsConnectionStatus();

        private UdpClient udpClient;
        private Thread receiveThread;
        private volatile bool running;
        private string latestPacket;
        private bool latestPacketPending;
        private float lastPacketRealtime = -1.0f;
        private float rateWindowStartedAt;
        private int rateWindowPackets;
        private int lastSequence = -1;
        private bool connectionLostNotified;

        public BudsConnectionStatus Status
        {
            get { return status.Clone(); }
        }

        public BudsHeadtrackingData LastData { get; private set; }
        public string LastJsonPacket { get; private set; }
        public bool IsRunning
        {
            get { return running; }
        }

        private void OnEnable()
        {
            rateWindowStartedAt = Time.realtimeSinceStartup;
            if (autoStart)
            {
                StartReceiver();
            }
        }

        private void Update()
        {
            ProcessPendingPackets();
            UpdateTimeoutState();
        }

        private void OnDisable()
        {
            StopReceiver();
        }

        private void OnDestroy()
        {
            StopReceiver();
        }

        private void OnApplicationQuit()
        {
            StopReceiver();
        }

        public void StartReceiver()
        {
            if (running)
            {
                return;
            }

            try
            {
                IPAddress address = ResolveListenAddress(listenAddress);
                udpClient = new UdpClient();
                udpClient.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                udpClient.Client.ReceiveTimeout = 100;
                udpClient.Client.Bind(new IPEndPoint(address, port));

                running = true;
                receiveThread = new Thread(ReceiveLoop)
                {
                    IsBackground = true,
                    Name = "BudsVR UDP Receiver"
                };
                receiveThread.Start();

                SetStatus(BudsConnectionState.Listening, "Listening for BudsVR UDP packets");
            }
            catch (Exception ex)
            {
                running = false;
                CleanupSocket();
                SetStatus(BudsConnectionState.Error, "Could not start UDP receiver: " + ex.Message);
                Debug.LogError("[BudsVR] Could not start UDP receiver: " + ex);
            }
        }

        public void StopReceiver()
        {
            if (!running && udpClient == null)
            {
                SetStatus(BudsConnectionState.Stopped, "Stopped");
                return;
            }

            running = false;
            CleanupSocket();

            if (receiveThread != null && receiveThread.IsAlive)
            {
                receiveThread.Join(250);
            }

            receiveThread = null;
            SetStatus(BudsConnectionState.Stopped, "Stopped");
        }

        private void ReceiveLoop()
        {
            IPEndPoint remoteEndPoint = new IPEndPoint(IPAddress.Any, 0);

            while (running)
            {
                try
                {
                    byte[] bytes = udpClient.Receive(ref remoteEndPoint);
                    string json = Encoding.UTF8.GetString(bytes);
                    if (useLatestOnly)
                    {
                        lock (latestPacketLock)
                        {
                            latestPacket = json;
                            latestPacketPending = true;
                        }
                    }
                    else
                    {
                        packetQueue.Enqueue(json);
                    }
                }
                catch (SocketException ex)
                {
                    if (ex.SocketErrorCode != SocketError.TimedOut && running)
                    {
                        packetQueue.Enqueue(CreateReceiverErrorJson("UDP_RECEIVE_FAILED", ex.Message));
                    }
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    if (running)
                    {
                        packetQueue.Enqueue(CreateReceiverErrorJson("UDP_RECEIVE_FAILED", ex.Message));
                    }
                }
            }
        }

        private void ProcessPendingPackets()
        {
            if (useLatestOnly)
            {
                string packet = null;
                lock (latestPacketLock)
                {
                    if (latestPacketPending)
                    {
                        packet = latestPacket;
                        latestPacketPending = false;
                    }
                }

                if (!string.IsNullOrEmpty(packet))
                {
                    ProcessJsonPacket(packet);
                }
            }
            else
            {
                string packet;
                while (packetQueue.TryDequeue(out packet))
                {
                    ProcessJsonPacket(packet);
                }
            }

            string queuedPacket;
            while (packetQueue.TryDequeue(out queuedPacket))
            {
                ProcessJsonPacket(queuedPacket);
            }
        }

        private void ProcessJsonPacket(string json)
        {
            LastJsonPacket = json;

            if (logPackets)
            {
                Debug.Log("[BudsVR] UDP packet: " + json);
            }

            BridgePacket packet;
            try
            {
                packet = JsonUtility.FromJson<BridgePacket>(json);
            }
            catch (Exception ex)
            {
                SetStatus(BudsConnectionState.Error, "JSON parse error: " + ex.Message);
                return;
            }

            if (packet == null || string.IsNullOrEmpty(packet.type))
            {
                SetStatus(BudsConnectionState.Error, "Received an empty or invalid packet");
                return;
            }

            if (packet.type == "buds_headtracking")
            {
                ProcessTrackingPacket(packet);
            }
            else if (packet.type == "buds_status")
            {
                ProcessStatusPacket(packet);
            }
            else if (packet.type == "buds_error")
            {
                SetStatus(BudsConnectionState.Error, packet.code + ": " + packet.message);
            }
        }

        private void ProcessTrackingPacket(BridgePacket packet)
        {
            BridgeQuaternion packetQuaternion = packet.quaternion != null ? packet.quaternion : packet.raw;
            if (packetQuaternion == null)
            {
                SetStatus(BudsConnectionState.Error, "Tracking packet did not include a quaternion");
                return;
            }

            Quaternion raw = new Quaternion(packetQuaternion.x, packetQuaternion.y, packetQuaternion.z, packetQuaternion.w);
            Quaternion normalized = BudsHeadtrackingData.NormalizeSafe(raw);
            if (!BudsHeadtrackingData.IsFinite(raw) || normalized == Quaternion.identity && Mathf.Abs(raw.w) < 0.000001f)
            {
                SetStatus(BudsConnectionState.Error, "Invalid quaternion received");
                return;
            }

            float latencyMs = CalculateLatencyMs(packet.timestamp);
            BudsHeadtrackingData data = BudsHeadtrackingData.Create(normalized, packet.timestamp, packet.sequence, latencyMs, packet.status);
            LastData = data;

            UpdatePacketRate();
            UpdateLostPacketEstimate(packet.sequence);
            lastPacketRealtime = Time.realtimeSinceStartup;
            connectionLostNotified = false;

            BudsConnectionState newState = packet.status == "mock" ? BudsConnectionState.Mock : BudsConnectionState.Tracking;
            SetStatus(newState, "Tracking");
            OnTrackingDataReceived?.Invoke(data);
        }

        private void ProcessStatusPacket(BridgePacket packet)
        {
            BudsConnectionState newState = BudsConnectionState.Connected;
            string message = packet.status;

            if (packet.status == "disconnected")
            {
                newState = BudsConnectionState.Lost;
                message = "Bridge disconnected";
            }
            else if (packet.status == "connected")
            {
                message = "Bridge connected: " + packet.device;
            }

            SetStatus(newState, message);
        }

        private void UpdatePacketRate()
        {
            rateWindowPackets++;
            float now = Time.realtimeSinceStartup;
            float elapsed = now - rateWindowStartedAt;
            if (elapsed >= 1.0f)
            {
                status.packetRateHz = rateWindowPackets / elapsed;
                rateWindowPackets = 0;
                rateWindowStartedAt = now;
            }
        }

        private void UpdateLostPacketEstimate(int sequence)
        {
            if (lastSequence >= 0 && sequence > lastSequence + 1)
            {
                status.estimatedLostPackets += sequence - lastSequence - 1;
            }

            lastSequence = sequence;
            status.lastSequence = sequence;
        }

        private void UpdateTimeoutState()
        {
            if (!running || lastPacketRealtime < 0.0f)
            {
                return;
            }

            status.lastPacketAgeSeconds = Time.realtimeSinceStartup - lastPacketRealtime;
            if (status.lastPacketAgeSeconds > connectionTimeout && !connectionLostNotified)
            {
                connectionLostNotified = true;
                SetStatus(BudsConnectionState.Lost, "Tracking timeout");
                OnConnectionLost?.Invoke();
            }
        }

        private void SetStatus(BudsConnectionState state, string message)
        {
            BudsConnectionState previous = status.state;
            status.state = state;
            status.message = message;
            status.lastPacketTimestamp = LastData.timestamp;
            status.latencyMs = LastData.latencyMs;

            if (previous == BudsConnectionState.Lost &&
                (state == BudsConnectionState.Tracking || state == BudsConnectionState.Mock || state == BudsConnectionState.Connected))
            {
                OnConnectionRestored?.Invoke();
            }

            OnStatusChanged?.Invoke(status.Clone());
        }

        private void CleanupSocket()
        {
            if (udpClient != null)
            {
                udpClient.Close();
                udpClient = null;
            }
        }

        private static IPAddress ResolveListenAddress(string address)
        {
            if (string.IsNullOrWhiteSpace(address) || address == "*" || address == "0.0.0.0")
            {
                return IPAddress.Any;
            }

            if (address.Equals("localhost", StringComparison.OrdinalIgnoreCase))
            {
                return IPAddress.Loopback;
            }

            return IPAddress.Parse(address);
        }

        private static float CalculateLatencyMs(double packetTimestamp)
        {
            if (packetTimestamp <= 0.0)
            {
                return 0.0f;
            }

            double now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;
            return Mathf.Max(0.0f, (float)((now - packetTimestamp) * 1000.0));
        }

        private static string CreateReceiverErrorJson(string code, string message)
        {
            return "{\"type\":\"buds_error\",\"code\":\"" + code + "\",\"message\":\"" + message.Replace("\"", "'") + "\"}";
        }

        [Serializable]
        private class BridgePacket
        {
            public string type;
            public double timestamp;
            public int sequence;
            public BridgeQuaternion quaternion;
            public BridgeQuaternion raw;
            public string status;
            public string device;
            public string mac;
            public string code;
            public string message;
        }

        [Serializable]
        private class BridgeQuaternion
        {
            public float x;
            public float y;
            public float z;
            public float w;
        }
    }
}
