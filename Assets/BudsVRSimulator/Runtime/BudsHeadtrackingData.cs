using System;
using UnityEngine;

namespace Archura.BudsVRSimulator
{
    /// <summary>
    /// A single head-tracking packet after validation and Unity-side normalization.
    /// </summary>
    [Serializable]
    public struct BudsHeadtrackingData
    {
        public Quaternion rawQuaternion;
        public Quaternion unityQuaternion;
        public double timestamp;
        public int sequence;
        public bool isValid;
        public float latencyMs;
        public Vector3 eulerDegrees;
        public string sourceStatus;

        public static BudsHeadtrackingData Create(
            Quaternion rawQuaternion,
            double timestamp,
            int sequence,
            float latencyMs,
            string sourceStatus)
        {
            Quaternion normalized = NormalizeSafe(rawQuaternion);
            return new BudsHeadtrackingData
            {
                rawQuaternion = normalized,
                unityQuaternion = normalized,
                timestamp = timestamp,
                sequence = sequence,
                isValid = IsFinite(normalized),
                latencyMs = latencyMs,
                eulerDegrees = ToSignedEuler(normalized.eulerAngles),
                sourceStatus = sourceStatus
            };
        }

        public static Quaternion NormalizeSafe(Quaternion rotation)
        {
            float length = Mathf.Sqrt(
                rotation.x * rotation.x +
                rotation.y * rotation.y +
                rotation.z * rotation.z +
                rotation.w * rotation.w);

            if (length <= 0.000001f || float.IsNaN(length) || float.IsInfinity(length))
            {
                return Quaternion.identity;
            }

            float inverse = 1.0f / length;
            return new Quaternion(rotation.x * inverse, rotation.y * inverse, rotation.z * inverse, rotation.w * inverse);
        }

        public static bool IsFinite(Quaternion rotation)
        {
            return IsFinite(rotation.x) && IsFinite(rotation.y) && IsFinite(rotation.z) && IsFinite(rotation.w);
        }

        public static Vector3 ToSignedEuler(Vector3 euler)
        {
            return new Vector3(ToSignedAngle(euler.x), ToSignedAngle(euler.y), ToSignedAngle(euler.z));
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static float ToSignedAngle(float angle)
        {
            angle %= 360.0f;
            if (angle > 180.0f)
            {
                angle -= 360.0f;
            }
            else if (angle < -180.0f)
            {
                angle += 360.0f;
            }

            return angle;
        }
    }
}
