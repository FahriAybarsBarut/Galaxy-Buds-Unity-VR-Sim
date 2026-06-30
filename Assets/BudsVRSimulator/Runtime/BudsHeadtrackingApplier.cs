using UnityEngine;

namespace Archura.BudsVRSimulator
{
    public enum BudsRotationMode
    {
        FullRotation,
        YawOnly,
        PitchYawOnly,
        RollDisabled
    }

    public enum BudsRotationApplyMode
    {
        ReplaceRotation,
        AddToInitialRotation,
        AddToParentRotation,
        XRHeadPoseSimulation
    }

    /// <summary>
    /// Applies received head-tracking orientation to a Camera, XR camera, or custom Transform.
    /// </summary>
    public class BudsHeadtrackingApplier : MonoBehaviour
    {
        public BudsHeadtrackingReceiver receiver;
        public Transform target;
        public bool autoFindTarget = true;
        public bool applyInLateUpdate = true;
        public bool useLocalRotation = true;
        public BudsRotationApplyMode applyMode = BudsRotationApplyMode.AddToInitialRotation;
        public BudsRotationMode rotationMode = BudsRotationMode.FullRotation;
        public KeyCode recenterKey = KeyCode.R;
        public bool recenterYawOnly;
        [Range(0.0f, 3.0f)] public float sensitivity = 1.0f;
        public bool invertPitch;
        public bool invertYaw;
        public bool invertRoll;
        public Vector3 eulerOffset;
        public BudsSmoothingFilter smoothing = new BudsSmoothingFilter();
        public bool warnWhenTargetMissing = true;

        [SerializeField] private BudsRecenter recenter = new BudsRecenter();

        private Quaternion initialLocalRotation = Quaternion.identity;
        private Quaternion initialWorldRotation = Quaternion.identity;
        private Quaternion latestRawRotation = Quaternion.identity;
        private bool hasLatestRotation;
        private bool initialRotationCaptured;
        private float nextMissingTargetWarningAt;

        public Quaternion LastRawRotation
        {
            get { return latestRawRotation; }
        }

        public Quaternion LastProcessedRotation { get; private set; } = Quaternion.identity;
        public Vector3 LastProcessedEuler { get; private set; }
        public bool HasTarget
        {
            get { return target != null; }
        }

        private void OnEnable()
        {
            ResolveDependencies();
            CaptureInitialRotation();

            if (receiver != null)
            {
                receiver.OnTrackingDataReceived += HandleTrackingData;
            }
        }

        private void Update()
        {
            if (Input.GetKeyDown(recenterKey))
            {
                Recenter();
            }

            if (target == null)
            {
                ResolveTarget();
            }

            if (!applyInLateUpdate)
            {
                ApplyLatestRotation();
            }
        }

        private void LateUpdate()
        {
            if (applyInLateUpdate)
            {
                ApplyLatestRotation();
            }
        }

        private void OnDisable()
        {
            if (receiver != null)
            {
                receiver.OnTrackingDataReceived -= HandleTrackingData;
            }
        }

        public void Recenter()
        {
            if (!hasLatestRotation)
            {
                return;
            }

            Quaternion mappedRotation = MapRotation(latestRawRotation);
            recenter.Capture(mappedRotation, recenterYawOnly);
            smoothing.Clear();
        }

        public void ResetRecenter()
        {
            recenter.Reset();
            smoothing.Clear();
        }

        public void ResetInitialRotation()
        {
            initialRotationCaptured = false;
            CaptureInitialRotation();
        }

        private void HandleTrackingData(BudsHeadtrackingData data)
        {
            if (!data.isValid)
            {
                return;
            }

            latestRawRotation = data.unityQuaternion;
            hasLatestRotation = true;
        }

        private void ApplyLatestRotation()
        {
            if (!hasLatestRotation)
            {
                return;
            }

            if (target == null)
            {
                WarnMissingTarget();
                return;
            }

            if (!initialRotationCaptured)
            {
                CaptureInitialRotation();
            }

            Quaternion mappedRotation = MapRotation(latestRawRotation);
            Quaternion centeredRotation = recenter.Apply(mappedRotation);
            Quaternion processedRotation = smoothing.Apply(centeredRotation, Time.deltaTime);
            LastProcessedRotation = processedRotation;
            LastProcessedEuler = BudsHeadtrackingData.ToSignedEuler(processedRotation.eulerAngles);

            Quaternion finalRotation = ComposeFinalRotation(processedRotation);
            if (useLocalRotation)
            {
                target.localRotation = finalRotation;
            }
            else
            {
                target.rotation = finalRotation;
            }
        }

        private Quaternion MapRotation(Quaternion rawRotation)
        {
            Vector3 euler = BudsHeadtrackingData.ToSignedEuler(rawRotation.eulerAngles);
            euler.x = invertPitch ? -euler.x : euler.x;
            euler.y = invertYaw ? -euler.y : euler.y;
            euler.z = invertRoll ? -euler.z : euler.z;

            switch (rotationMode)
            {
                case BudsRotationMode.YawOnly:
                    euler.x = 0.0f;
                    euler.z = 0.0f;
                    break;
                case BudsRotationMode.PitchYawOnly:
                case BudsRotationMode.RollDisabled:
                    euler.z = 0.0f;
                    break;
            }

            euler *= sensitivity;
            euler += eulerOffset;
            return Quaternion.Euler(euler);
        }

        private Quaternion ComposeFinalRotation(Quaternion processedRotation)
        {
            switch (applyMode)
            {
                case BudsRotationApplyMode.ReplaceRotation:
                    return processedRotation;
                case BudsRotationApplyMode.AddToParentRotation:
                    if (!useLocalRotation && target.parent != null)
                    {
                        return target.parent.rotation * processedRotation;
                    }

                    return initialLocalRotation * processedRotation;
                case BudsRotationApplyMode.XRHeadPoseSimulation:
                case BudsRotationApplyMode.AddToInitialRotation:
                default:
                    return useLocalRotation ? initialLocalRotation * processedRotation : initialWorldRotation * processedRotation;
            }
        }

        private void ResolveDependencies()
        {
            if (receiver == null)
            {
                receiver = FindObjectOfType<BudsHeadtrackingReceiver>();
            }

            ResolveTarget();
        }

        private void ResolveTarget()
        {
            if (!autoFindTarget || target != null)
            {
                return;
            }

            Camera mainCamera = Camera.main;
            if (mainCamera != null)
            {
                target = mainCamera.transform;
                CaptureInitialRotation();
            }
        }

        private void CaptureInitialRotation()
        {
            if (target == null)
            {
                return;
            }

            initialLocalRotation = target.localRotation;
            initialWorldRotation = target.rotation;
            initialRotationCaptured = true;
        }

        private void WarnMissingTarget()
        {
            if (!warnWhenTargetMissing || Time.realtimeSinceStartup < nextMissingTargetWarningAt)
            {
                return;
            }

            nextMissingTargetWarningAt = Time.realtimeSinceStartup + 2.0f;
            Debug.LogWarning("[BudsVR] BudsHeadtrackingApplier target is not assigned. Assign a Camera, XR Camera, or custom Transform.");
        }
    }
}
