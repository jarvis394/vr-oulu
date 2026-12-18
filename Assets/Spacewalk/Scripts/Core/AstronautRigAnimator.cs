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

        private bool localHolding;
        private bool localAimingTool;
        private bool localCovered;
        private bool localTwoHandedHold;
        private bool hasLocalTarget;
        private Vector3 localTargetWorld;
        private float holdReachBlend;
        private float toolReachBlend;
        private float coverBlend;
        private Vector2 smoothedAimAngles;

        public void SetInteractionState(bool isHolding, bool isAimingTool, bool isCovered, bool twoHandedHold, bool hasTarget, Vector3 targetWorldPos)
        {
            localHolding = isHolding;
            localAimingTool = isAimingTool;
            localCovered = isCovered;
            localTwoHandedHold = twoHandedHold;
            hasLocalTarget = hasTarget;
            if (hasTarget)
            {
                localTargetWorld = targetWorldPos;
            }
        }

        private void Start()
        {
            if (headController != null) currentBodyYaw = headController.HeadYaw;
            ConfigureNeckRadialMask();
            ApplyPose(0f, 0f, 0f, 0f, 0f);
            OrientWristDisplaysToEye(1f);
            wristDisplaysInitialized = true;
        }

        private void ConfigureNeckRadialMask()
        {
            if (suitBodyRoot == null) return;

            Transform cap = null;
            foreach (Transform t in suitBodyRoot.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "NeckRadialBlurCap")
                {
                    cap = t;
                    break;
                }
            }

            if (cap == null) return;

            // Cover the entire clipped torso + shoulder + oxygen harness opening (including stereo IPD offsets)
            // with a pure-black radial gradient cap while leaving forearms, wrists, and wrist UI unobstructed.
            cap.localPosition = new Vector3(0f, 2.45f, -0.25f);
            cap.localRotation = Quaternion.Euler(90f, 0f, 0f);
            cap.localScale = new Vector3(1.44f, 1.16f, 1f);

            var mr = cap.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                if (mr.sharedMaterial != null && mr.sharedMaterial.HasProperty("_Cull"))
                {
                    mr.sharedMaterial.SetFloat("_Cull", 0f);
                }
            }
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
            float twistGain = localAimingTool ? 0.55f : 0.35f;
            float twistMax = localAimingTool ? 28f : 16f;
            float targetTwist = Mathf.Clamp(headRoll * twistGain, -twistMax, twistMax);
            smoothedToolTwist = Mathf.Lerp(smoothedToolTwist, targetTwist, 1f - Mathf.Exp(-dt * 10f));

            // Blend active reach poses when physically holding a swinging patch / bleed lever or twisting a tool
            bool allowReach = !freezeBodyYaw && !localCovered;
            float reachK = 1f - Mathf.Exp(-dt * 7.5f);
            holdReachBlend = Mathf.Lerp(holdReachBlend, (allowReach && localHolding) ? 1f : 0f, reachK);
            toolReachBlend = Mathf.Lerp(toolReachBlend, (allowReach && localAimingTool && !localHolding) ? 1f : 0f, reachK);
            coverBlend = Mathf.Lerp(coverBlend, (!freezeBodyYaw && localCovered) ? 1f : 0f, reachK);

            Vector2 wantAim = Vector2.zero;
            if (hasLocalTarget && suitBodyRoot != null)
            {
                Vector3 localTgt = suitBodyRoot.InverseTransformPoint(localTargetWorld);
                float fwd = Mathf.Max(0.25f, localTgt.z);
                float aimYaw = Mathf.Clamp(Mathf.Atan2(localTgt.x, fwd) * Mathf.Rad2Deg, -34f, 34f);
                float aimPitch = Mathf.Clamp(Mathf.Atan2(localTgt.y + 0.35f, fwd) * Mathf.Rad2Deg, -24f, 26f);
                wantAim = new Vector2(aimYaw, aimPitch);
            }
            smoothedAimAngles = Vector2.Lerp(smoothedAimAngles, wantAim, 1f - Mathf.Exp(-dt * 9f));

            // Reduce arm sway while actively selecting buttons on the left-hand plane
            float leftSwayScale = freezeBodyYaw ? 0.12f : 1f;
            ApplyPose(sway * leftSwayScale, swayB * leftSwayScale, smoothedToolTwist, leftLookBlend, rightLookBlend);
            OrientWristDisplaysToEye(wristDisplaysInitialized ? (1f - Mathf.Exp(-dt * 16f)) : 1f);
            wristDisplaysInitialized = true;
        }

        private void ApplyPose(float sway, float swayB, float toolTwist, float lLift, float rLift)
        {
            float holdVis = holdReachBlend * (1f - lLift * 0.85f);
            float twoHandL = holdVis * (localTwoHandedHold ? 0.72f : 0.25f);
            float rightReach = Mathf.Clamp01(holdReachBlend + toolReachBlend * 0.75f);
            float aimYaw = smoothedAimAngles.x;
            float aimPitch = smoothedAimAngles.y;

            if (shoulderL != null)
            {
                Vector3 idleL = baseShoulderLEuler + new Vector3(sway * 1.1f - lLift * 14f, lLift * 8f, swayB * 0.8f);
                Vector3 reachL = new Vector3(-72f - aimPitch * 0.55f + sway * 1.4f, 22f + aimYaw * 0.55f, -10f + swayB * 1.0f);
                Vector3 coverL = new Vector3(-62f, 32f, -16f);
                Vector3 finalL = Vector3.Lerp(idleL, reachL, twoHandL);
                finalL = Vector3.Lerp(finalL, coverL, coverBlend);
                shoulderL.localRotation = Quaternion.Euler(finalL);
            }
            if (elbowL != null)
            {
                Vector3 idleEL = baseElbowLEuler + new Vector3(-lLift * 15f, -lLift * 5f, sway * 0.9f);
                Vector3 reachEL = new Vector3(-20f + swayB * 1.6f, 10f, sway * 1.2f);
                Vector3 coverEL = new Vector3(-54f, 14f, 0f);
                Vector3 finalEL = Vector3.Lerp(idleEL, reachEL, twoHandL);
                finalEL = Vector3.Lerp(finalEL, coverEL, coverBlend);
                elbowL.localRotation = Quaternion.Euler(finalEL);
            }
            if (wristL != null)
            {
                Vector3 idleWL = baseWristLEuler + new Vector3(lLift * 8f, 0f, swayB * 1.0f);
                Vector3 reachWL = new Vector3(14f, 4f, swayB * 2.2f);
                wristL.localRotation = Quaternion.Euler(Vector3.Lerp(idleWL, reachWL, twoHandL));
            }

            if (shoulderR != null)
            {
                Vector3 idleR = baseShoulderREuler + new Vector3(swayB * 1.0f - rLift * 12f, -rLift * 5f, -sway * 0.7f);
                float rPitch = holdReachBlend >= toolReachBlend ? (-78f - aimPitch * 0.70f) : (-68f - aimPitch * 0.50f);
                Vector3 reachR = new Vector3(rPitch + swayB * 1.4f, -18f + aimYaw * 0.75f, 12f - sway * 1.0f);
                Vector3 coverR = new Vector3(-62f, -32f, 16f);
                Vector3 finalR = Vector3.Lerp(idleR, reachR, rightReach);
                finalR = Vector3.Lerp(finalR, coverR, coverBlend);
                shoulderR.localRotation = Quaternion.Euler(finalR);
            }
            if (elbowR != null)
            {
                Vector3 idleER = baseElbowREuler + new Vector3(-rLift * 12f, rLift * 4f, -swayB * 0.8f - toolTwist * 0.35f);
                Vector3 reachER = new Vector3(-18f + sway * 1.6f, -8f, -swayB * 1.2f - toolTwist * 0.55f);
                Vector3 coverER = new Vector3(-54f, -14f, 0f);
                Vector3 finalER = Vector3.Lerp(idleER, reachER, rightReach);
                finalER = Vector3.Lerp(finalER, coverER, coverBlend);
                elbowR.localRotation = Quaternion.Euler(finalER);
            }
            if (wristR != null)
            {
                Vector3 idleWR = baseWristREuler + new Vector3(rLift * 6f, 0f, -toolTwist * 0.65f);
                Vector3 reachWR = new Vector3(14f, -4f, -toolTwist * 0.85f + sway * 2.0f * holdReachBlend);
                wristR.localRotation = Quaternion.Euler(Vector3.Lerp(idleWR, reachWR, rightReach));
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

            // Keep the right-wrist telemetry display tucked comfortably to the lower-right while reaching out to hold/twist a part
            if (!isLeftHandPlane)
            {
                float reachTuck = Mathf.Clamp01(holdReachBlend + toolReachBlend * 0.75f);
                if (reachTuck > 0.005f)
                {
                    Vector3 bodyRight = suitBodyRoot != null ? suitBodyRoot.right : Vector3.right;
                    targetPos += bodyRight * (0.15f * reachTuck) - upAxis * (0.12f * reachTuck);
                }
            }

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
