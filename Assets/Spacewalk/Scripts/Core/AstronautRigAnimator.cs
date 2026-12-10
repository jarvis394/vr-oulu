using UnityEngine;

namespace Spacewalk
{
    /// <summary>
    /// Animates the procedurally rigged first-person astronaut spacesuit with a generous Frugal VR safe zone:
    /// - Wide ±68° deadzone + automatic yaw lock when looking down at hands, hovering left-hand buttons,
    ///   or interacting with the Teleportation Menu so buttons never drift away inside Cardboard VR.
    /// </summary>
    public class AstronautRigAnimator : MonoBehaviour
    {
        public EVAHeadController headController;

        [Header("Body Yaw Follow (Generous Frugal VR Safe Area)")]
        public Transform suitBodyRoot;
        public float bodyTurnSpeed = 3.2f;
        public float yawDeadzoneDeg = 68f;
        public bool freezeBodyYaw;

        [Header("Rigged Arm Bones")]
        public Transform shoulderL;
        public Transform elbowL;
        public Transform wristL;
        public Transform shoulderR;
        public Transform elbowR;
        public Transform wristR;

        [Header("Base EVA Pose Euler Angles (Comfortably Lowered Hands)")]
        public Vector3 baseShoulderLEuler = new Vector3(-46f, 20f, 0f);
        public Vector3 baseElbowLEuler    = new Vector3(-32f, 12f, 0f);
        public Vector3 baseWristLEuler    = new Vector3(6f, 0f, 0f);

        public Vector3 baseShoulderREuler = new Vector3(-46f, -20f, 0f);
        public Vector3 baseElbowREuler    = new Vector3(-32f, -12f, 0f);
        public Vector3 baseWristREuler    = new Vector3(6f, 0f, 0f);

        [Header("Wrist Display Mounts")]
        public Transform leftWristDisplayPivot;
        public Transform rightWristDisplayPivot;
        public Transform eyeCamera;
        public float wristDisplayHeightOffset = 0.135f;
        public float wristBackTowardElbow = 0.34f;
        public float wristTowardEyeOffset = 0.065f;

        private float currentBodyYaw;
        private float leftLookBlend;
        private float rightLookBlend;
        private float smoothedToolTwist;
        private bool wristDisplaysInitialized;

        private void Start()
        {
            if (headController != null) currentBodyYaw = headController.HeadYaw;
            ApplyPose(0f, 0f, 0f, 0f, 0f);
            OrientWristDisplaysToEye(1f);
            wristDisplaysInitialized = true;
        }

        public void SyncBodyYawToHead()
        {
            if (headController != null)
            {
                currentBodyYaw = headController.HeadYaw;
                if (suitBodyRoot != null)
                    suitBodyRoot.localRotation = Quaternion.Euler(0f, currentBodyYaw, 0f);
            }
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            float t = Time.time;
            float sway = Mathf.Sin(t * 1.15f);
            float swayB = Mathf.Cos(t * 0.85f);

            float headYaw = headController != null ? headController.HeadYaw : 0f;
            float headPitch = headController != null ? headController.HeadPitch : 0f;
            float headRoll = headController != null ? headController.HeadRollDeg : 0f;

            // Generous safe zone: pause suit yaw follow whenever looking toward hands OR interacting with left-hand UI
            float yawDelta = Mathf.DeltaAngle(currentBodyYaw, headYaw);
            bool inHandSafeZone = headPitch > 6f && Mathf.Abs(yawDelta) < 88f;
            if (!freezeBodyYaw && !inHandSafeZone && Mathf.Abs(yawDelta) > yawDeadzoneDeg)
            {
                float targetYaw = headYaw - Mathf.Sign(yawDelta) * yawDeadzoneDeg;
                currentBodyYaw = Mathf.LerpAngle(currentBodyYaw, targetYaw, 1f - Mathf.Exp(-dt * bodyTurnSpeed));
            }

            if (suitBodyRoot != null)
            {
                suitBodyRoot.localRotation = Quaternion.Euler(0f, currentBodyYaw, 0f);
            }

            float relYaw = Mathf.DeltaAngle(currentBodyYaw, headYaw);
            float leftTarget = freezeBodyYaw
                ? 1f
                : Mathf.InverseLerp(8f, 22f, headPitch) * Mathf.InverseLerp(4f, -14f, relYaw);
            float rightTarget = freezeBodyYaw
                ? 0f
                : Mathf.InverseLerp(10f, 24f, headPitch) * Mathf.InverseLerp(4f, 22f, relYaw);

            float k = 1f - Mathf.Exp(-dt * 6.0f);
            leftLookBlend = Mathf.Lerp(leftLookBlend, leftTarget, k);
            rightLookBlend = Mathf.Lerp(rightLookBlend, rightTarget, k);

            // Smoothly damp wrist roll so the skinned right-hand cuff never snaps or shears
            float targetTwist = Mathf.Clamp(headRoll * 0.35f, -16f, 16f);
            smoothedToolTwist = Mathf.Lerp(smoothedToolTwist, targetTwist, 1f - Mathf.Exp(-dt * 10f));

            // Reduce arm sway while actively selecting buttons on the left-hand plane
            float leftSwayScale = freezeBodyYaw ? 0.12f : 1f;
            ApplyPose(sway * leftSwayScale, swayB * leftSwayScale, smoothedToolTwist, leftLookBlend, rightLookBlend);
            OrientWristDisplaysToEye(wristDisplaysInitialized ? (1f - Mathf.Exp(-dt * 16f)) : 1f);
            wristDisplaysInitialized = true;
        }

        private void ApplyPose(float sway, float swayB, float toolTwist, float lLift, float rLift)
        {
            if (shoulderL != null)
            {
                shoulderL.localRotation = Quaternion.Euler(
                    baseShoulderLEuler + new Vector3(sway * 1.1f - lLift * 14f, lLift * 8f, swayB * 0.8f));
            }
            if (elbowL != null)
            {
                elbowL.localRotation = Quaternion.Euler(
                    baseElbowLEuler + new Vector3(-lLift * 15f, -lLift * 5f, sway * 0.9f));
            }
            if (wristL != null)
            {
                wristL.localRotation = Quaternion.Euler(
                    baseWristLEuler + new Vector3(lLift * 8f, 0f, swayB * 1.0f));
            }

            if (shoulderR != null)
            {
                shoulderR.localRotation = Quaternion.Euler(
                    baseShoulderREuler + new Vector3(swayB * 1.0f - rLift * 12f, -rLift * 5f, -sway * 0.7f));
            }
            if (elbowR != null)
            {
                elbowR.localRotation = Quaternion.Euler(
                    baseElbowREuler + new Vector3(-rLift * 12f, rLift * 4f, -swayB * 0.8f - toolTwist * 0.35f));
            }
            if (wristR != null)
            {
                wristR.localRotation = Quaternion.Euler(
                    baseWristREuler + new Vector3(rLift * 6f, 0f, -toolTwist * 0.65f));
            }
        }

        private void OrientWristDisplaysToEye(float blend)
        {
            Vector3 eyePos = eyeCamera != null ? eyeCamera.position : transform.position;
            Vector3 upAxis = suitBodyRoot != null ? suitBodyRoot.up : Vector3.up;
            Vector3 bodyFwd = suitBodyRoot != null ? suitBodyRoot.forward : Vector3.forward;

            PositionWristDisplay(leftWristDisplayPivot, wristL, elbowL, eyePos, upAxis, bodyFwd, true, blend);
            PositionWristDisplay(rightWristDisplayPivot, wristR, elbowR, eyePos, upAxis, bodyFwd, false, blend);
        }

        private void PositionWristDisplay(
            Transform displayPivot,
            Transform wristBone,
            Transform elbowBone,
            Vector3 eyePos,
            Vector3 upAxis,
            Vector3 bodyFwd,
            bool isLeftHandPlane,
            float blend)
        {
            if (displayPivot == null || wristBone == null) return;

            Vector3 cuffPos = elbowBone != null
                ? Vector3.Lerp(wristBone.position, elbowBone.position, wristBackTowardElbow)
                : wristBone.position;

            Vector3 toEye = (eyePos - cuffPos).normalized;
            float heightOff = isLeftHandPlane ? wristDisplayHeightOffset + 0.020f : wristDisplayHeightOffset + 0.048f;
            float eyeOff = isLeftHandPlane ? wristTowardEyeOffset + 0.025f : wristTowardEyeOffset + 0.032f;
            Vector3 targetPos = cuffPos + upAxis * heightOff + toEye * eyeOff;

            displayPivot.position = blend >= 0.99f ? targetPos : Vector3.Lerp(displayPivot.position, targetPos, blend);

            Vector3 lookDir = displayPivot.position - eyePos;
            if (lookDir.sqrMagnitude > 0.0001f)
            {
                Vector3 lookNorm = lookDir.normalized;
                // Prevent gimbal-lock 180° upside-down flips when looking steeply down at wrists:
                // smoothly transition 'up' from world up to bodyFwd (pointing away from chest) as view pitches down.
                Vector3 projUp = Vector3.ProjectOnPlane(upAxis, lookNorm);
                Vector3 projFwd = Vector3.ProjectOnPlane(bodyFwd, lookNorm);
                if (projFwd.sqrMagnitude < 0.001f) projFwd = Vector3.forward;
                else projFwd.Normalize();

                float steepDown = Mathf.Clamp01((-Vector3.Dot(lookNorm, upAxis) - 0.50f) / 0.35f);
                Vector3 stableUp = projUp.sqrMagnitude < 0.02f
                    ? projFwd
                    : Vector3.Slerp(projUp.normalized, projFwd, steepDown);

                Quaternion targetRot = Quaternion.LookRotation(lookNorm, stableUp);
                displayPivot.rotation = blend >= 0.99f ? targetRot : Quaternion.Slerp(displayPivot.rotation, targetRot, blend);
            }
        }
    }
}
