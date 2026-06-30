using System;
using UnityEngine;

namespace Archura.BudsVRSimulator
{
    /// <summary>
    /// Stores the neutral headset orientation and applies it as a rotation offset.
    /// </summary>
    [Serializable]
    public class BudsRecenter
    {
        [SerializeField] private Quaternion offset = Quaternion.identity;

        public Quaternion Offset
        {
            get { return offset; }
        }

        public bool HasOffset
        {
            get { return offset != Quaternion.identity; }
        }

        public void Capture(Quaternion currentRotation, bool yawOnly)
        {
            currentRotation = BudsHeadtrackingData.NormalizeSafe(currentRotation);
            if (yawOnly)
            {
                Vector3 euler = BudsHeadtrackingData.ToSignedEuler(currentRotation.eulerAngles);
                currentRotation = Quaternion.Euler(0.0f, euler.y, 0.0f);
            }

            offset = Quaternion.Inverse(currentRotation);
        }

        public Quaternion Apply(Quaternion rotation)
        {
            return BudsHeadtrackingData.NormalizeSafe(offset * rotation);
        }

        public void Reset()
        {
            offset = Quaternion.identity;
        }
    }
}
