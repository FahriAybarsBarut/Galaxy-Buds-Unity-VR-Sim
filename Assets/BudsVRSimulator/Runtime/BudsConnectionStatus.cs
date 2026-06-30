using System;

namespace Archura.BudsVRSimulator
{
    public enum BudsConnectionState
    {
        Stopped,
        Listening,
        Connected,
        Tracking,
        Mock,
        Lost,
        Error
    }

    /// <summary>
    /// Runtime diagnostics for the current bridge/receiver connection.
    /// </summary>
    [Serializable]
    public class BudsConnectionStatus
    {
        public BudsConnectionState state = BudsConnectionState.Stopped;
        public string message = "Stopped";
        public double lastPacketTimestamp;
        public float lastPacketAgeSeconds;
        public float packetRateHz;
        public float latencyMs;
        public int lastSequence = -1;
        public int estimatedLostPackets;

        public BudsConnectionStatus Clone()
        {
            return (BudsConnectionStatus)MemberwiseClone();
        }
    }
}
