using System;
using UnityEngine;

namespace Archura.BudsVRSimulator
{
    public enum BudsSmoothingMode
    {
        None,
        Slerp,
        Exponential,
        LowPass
    }

    /// <summary>
    /// Lightweight quaternion smoothing and spike rejection for head rotation.
    /// </summary>
    [Serializable]
    public class BudsSmoothingFilter
    {
        public BudsSmoothingMode mode = BudsSmoothingMode.Slerp;
        [Range(0.0f, 1.0f)] public float smoothing = 0.1f;
        [Min(0.0f)] public float deadzoneDegrees = 0.2f;
        [Min(1.0f)] public float maxAngularSpeedDegrees = 720.0f;
        public bool rejectSpikes = true;
        [Min(1.0f)] public float spikeThresholdDegrees = 90.0f;

        private bool hasLastRotation;
        private Quaternion lastRotation = Quaternion.identity;

        public void Clear()
        {
            hasLastRotation = false;
            lastRotation = Quaternion.identity;
        }

        public void Reset(Quaternion rotation)
        {
            lastRotation = BudsHeadtrackingData.NormalizeSafe(rotation);
            hasLastRotation = true;
        }

        public Quaternion Apply(Quaternion target, float deltaTime)
        {
            target = BudsHeadtrackingData.NormalizeSafe(target);

            if (!hasLastRotation || mode == BudsSmoothingMode.None)
            {
                lastRotation = target;
                hasLastRotation = true;
                return target;
            }

            float angle = Quaternion.Angle(lastRotation, target);
            if (angle <= deadzoneDegrees)
            {
                return lastRotation;
            }

            if (rejectSpikes && angle >= spikeThresholdDegrees && deltaTime < 0.25f)
            {
                return lastRotation;
            }

            if (maxAngularSpeedDegrees > 0.0f && deltaTime > 0.0f)
            {
                float maxStep = maxAngularSpeedDegrees * deltaTime;
                if (angle > maxStep)
                {
                    target = Quaternion.Slerp(lastRotation, target, Mathf.Clamp01(maxStep / angle));
                    angle = Quaternion.Angle(lastRotation, target);
                }
            }

            float t = CalculateBlend(deltaTime);
            lastRotation = Quaternion.Slerp(lastRotation, target, t);
            return lastRotation;
        }

        private float CalculateBlend(float deltaTime)
        {
            float clampedSmoothing = Mathf.Clamp01(smoothing);
            switch (mode)
            {
                case BudsSmoothingMode.Slerp:
                    return Mathf.Clamp01(1.0f - clampedSmoothing);
                case BudsSmoothingMode.Exponential:
                    return 1.0f - Mathf.Exp(-Mathf.Lerp(30.0f, 2.0f, clampedSmoothing) * Mathf.Max(deltaTime, 0.0001f));
                case BudsSmoothingMode.LowPass:
                    return 1.0f - Mathf.Exp(-Mathf.Lerp(18.0f, 0.75f, clampedSmoothing) * Mathf.Max(deltaTime, 0.0001f));
                default:
                    return 1.0f;
            }
        }
    }
}
