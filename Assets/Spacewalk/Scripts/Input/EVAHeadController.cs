using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
#if !UNITY_EDITOR
using Google.XR.Cardboard;
using UnityEngine.XR;
#endif

namespace Spacewalk
{
    /// <summary>
    /// Head pose & Cardboard trigger controller:
    /// - Production builds: Cardboard XR head tracking via TrackedPoseDriver (+ XRNode.Head fallback)
    ///   and Cardboard trigger input only. No desktop/flat simulation in production.
    /// - Unity Editor Play Mode: Desktop preview controls (Drag or Right-Click Lock Mouse to look,
    ///   Hold E/Q to head-twist, Space or Left-Click for Cardboard trigger, R to recenter).
    /// </summary>
    public class EVAHeadController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private Transform headCameraTransform;
        [SerializeField] private Transform rigRootTransform;

        [Header("Editor Look Tuning")]
        [SerializeField] private float mouseSensitivity = 0.16f;
        [SerializeField] private float editorRollTargetDeg = 35f;
        [SerializeField] private float editorRollSmooth = 10f;

        private TrackedPoseDriver trackedPoseDriver;
        private float shakeIntensity;
        private Vector3 baseLocalCamPos;

#if UNITY_EDITOR
        private float editorYaw;
        private float editorPitch = -6f;
        private float editorRoll;
        private bool pointerLocked;
        private bool allowLookInput = true;
#endif

        public float HeadYaw { get; private set; }
        public float HeadPitch { get; private set; }
        public float HeadRollDeg { get; private set; } // Positive = clockwise tilt (head tilted right)
        public bool TriggerPressedThisFrame { get; private set; }
        public bool TriggerHeld { get; private set; }

        public Transform HeadTransform => headCameraTransform != null ? headCameraTransform : transform;
        public Transform RigRoot => rigRootTransform != null ? rigRootTransform : transform.parent;

        public Ray GazeRay => new Ray(HeadTransform.position, HeadTransform.forward);

        public void Configure(Transform rigRoot, Transform headCam)
        {
            rigRootTransform = rigRoot;
            headCameraTransform = headCam;
            if (headCameraTransform != null)
            {
                baseLocalCamPos = headCameraTransform.localPosition;
            }
        }

        public void SetLookInputEnabled(bool enabled)
        {
#if UNITY_EDITOR
            allowLookInput = enabled;
            if (!enabled)
            {
                SetPointerLock(false);
            }
#endif
        }

        public void SetFacing(float yawDeg, float pitchDeg = -6f)
        {
#if UNITY_EDITOR
            editorYaw = yawDeg;
            editorPitch = Mathf.Clamp(pitchDeg, -82f, 82f);
            editorRoll = 0f;
            HeadTransform.localRotation = Quaternion.Euler(editorPitch, editorYaw, -editorRoll);
#endif
        }

        public void TriggerShake(float intensity)
        {
            shakeIntensity = Mathf.Max(shakeIntensity, Mathf.Clamp01(intensity));
        }

        private void Awake()
        {
            if (headCameraTransform == null)
            {
                var cam = Camera.main;
                headCameraTransform = cam != null ? cam.transform : transform;
            }
            baseLocalCamPos = headCameraTransform.localPosition;

            ConfigureHeadTrackingComponent();
        }

        private void ConfigureHeadTrackingComponent()
        {
            Transform head = HeadTransform;
            if (head == null) return;

            trackedPoseDriver = head.GetComponent<TrackedPoseDriver>();

#if UNITY_EDITOR
            // In Unity Editor Play Mode, disable TrackedPoseDriver so desktop mouse/keyboard controls work.
            if (trackedPoseDriver != null)
            {
                trackedPoseDriver.enabled = false;
            }
#else
            // In production builds, guarantee TrackedPoseDriver is attached and bound to Cardboard HMD rotation.
            if (trackedPoseDriver == null)
            {
                trackedPoseDriver = head.gameObject.AddComponent<TrackedPoseDriver>();
            }

            trackedPoseDriver.trackingType = TrackedPoseDriver.TrackingType.RotationOnly;
            trackedPoseDriver.updateType = TrackedPoseDriver.UpdateType.UpdateAndBeforeRender;
            trackedPoseDriver.ignoreTrackingState = true;

            if (trackedPoseDriver.rotationInput.action == null || trackedPoseDriver.rotationInput.action.bindings.Count == 0)
            {
                var rotAction = new InputAction(
                    "Rotation Input",
                    InputActionType.Value,
                    "<XRHMD>/centerEyeRotation",
                    expectedControlType: "Quaternion");
                trackedPoseDriver.rotationInput = new InputActionProperty(rotAction);
            }

            if (trackedPoseDriver.positionInput.action == null || trackedPoseDriver.positionInput.action.bindings.Count == 0)
            {
                var posAction = new InputAction(
                    "Position Input",
                    InputActionType.Value,
                    "<XRHMD>/centerEyePosition",
                    expectedControlType: "Vector3");
                trackedPoseDriver.positionInput = new InputActionProperty(posAction);
            }

            trackedPoseDriver.enabled = true;
#endif
        }

        private void Update()
        {
            UpdateTriggerInput();

#if UNITY_EDITOR
            if (allowLookInput)
            {
                UpdateSimulatedLookAndTwist();
            }
#else
            // Fallback to UnityEngine.XR.InputDevices if InputSystem XRHMD control isn't bound yet.
            bool tpdHasControls = trackedPoseDriver != null &&
                                  trackedPoseDriver.enabled &&
                                  trackedPoseDriver.rotationInput.action != null &&
                                  trackedPoseDriver.rotationInput.action.controls.Count > 0;
            if (!tpdHasControls)
            {
                var headDevice = InputDevices.GetDeviceAtXRNode(XRNode.Head);
                if (headDevice.isValid &&
                    headDevice.TryGetFeatureValue(UnityEngine.XR.CommonUsages.deviceRotation, out Quaternion xrRot))
                {
                    HeadTransform.localRotation = xrRot;
                }
            }
#endif

            // Read effective pose (works identically for Cardboard XR gyro & Editor desktop preview)
            Vector3 localEuler = HeadTransform.localRotation.eulerAngles;
            HeadPitch = NormalizeSignedAngle(localEuler.x);
            HeadYaw = NormalizeSignedAngle(localEuler.y);
            // Unity local Z negative = clockwise roll (tilting head to right shoulder)
            HeadRollDeg = -NormalizeSignedAngle(localEuler.z);

            // Apply debris hit / recoil camera shake
            if (shakeIntensity > 0.001f)
            {
                shakeIntensity *= Mathf.Exp(-Time.deltaTime * 5f);
                Vector3 offset = new Vector3(
                    (Random.value - 0.5f) * 0.045f * shakeIntensity,
                    (Random.value - 0.5f) * 0.045f * shakeIntensity,
                    0f);
                HeadTransform.localPosition = baseLocalCamPos + offset;
            }
            else if (HeadTransform.localPosition != baseLocalCamPos)
            {
                HeadTransform.localPosition = baseLocalCamPos;
            }
        }

        private void UpdateTriggerInput()
        {
            TriggerPressedThisFrame = false;
            TriggerHeld = false;

#if UNITY_EDITOR
            if (Keyboard.current != null)
            {
                if (Keyboard.current.spaceKey.isPressed) TriggerHeld = true;
                if (Keyboard.current.spaceKey.wasPressedThisFrame) TriggerPressedThisFrame = true;
                if (Keyboard.current.escapeKey.wasPressedThisFrame) SetPointerLock(false);
            }
#else
            // Production Cardboard VR trigger: Api.IsTriggerPressed automatically ignores Close & Gear buttons.
            TriggerPressedThisFrame = Api.IsTriggerPressed;

            Touchscreen touchScreen = Touchscreen.current;
            if (touchScreen != null)
            {
                if (!touchScreen.enabled)
                {
                    InputSystem.EnableDevice(touchScreen);
                }

                if (touchScreen.primaryTouch.press.isPressed)
                {
                    Vector2Int touchPos = Vector2Int.RoundToInt(touchScreen.primaryTouch.position.ReadValue());
                    if (!Widget.CloseButtonRect.Contains(touchPos) && !Widget.GearButtonRect.Contains(touchPos))
                    {
                        TriggerHeld = true;
                    }
                }
            }
#endif
        }

#if UNITY_EDITOR
        private void UpdateSimulatedLookAndTwist()
        {
            if (Mouse.current != null)
            {
                if (Mouse.current.rightButton.wasPressedThisFrame)
                {
                    SetPointerLock(!pointerLocked);
                }

                bool dragLook = Mouse.current.leftButton.isPressed && !pointerLocked;
                if (pointerLocked || dragLook)
                {
                    Vector2 delta = Mouse.current.delta.ReadValue();
                    editorYaw += delta.x * mouseSensitivity;
                    editorPitch = Mathf.Clamp(editorPitch - delta.y * mouseSensitivity, -82f, 82f);
                }
            }

            float rollTarget = 0f;
            if (Keyboard.current != null)
            {
                if (Keyboard.current.eKey.isPressed) rollTarget = editorRollTargetDeg;
                else if (Keyboard.current.qKey.isPressed) rollTarget = -editorRollTargetDeg;
                else if (Keyboard.current.rKey.wasPressedThisFrame)
                {
                    editorYaw = 0f;
                    editorPitch = -6f;
                }
            }

            float k = 1f - Mathf.Exp(-Time.deltaTime * editorRollSmooth);
            editorRoll = Mathf.Lerp(editorRoll, rollTarget, k);

            HeadTransform.localRotation = Quaternion.Euler(editorPitch, editorYaw, -editorRoll);
        }

        private void SetPointerLock(bool locked)
        {
            pointerLocked = locked;
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }
#endif

        public static float NormalizeSignedAngle(float deg)
        {
            deg %= 360f;
            if (deg > 180f) deg -= 360f;
            if (deg < -180f) deg += 360f;
            return deg;
        }
    }
}
