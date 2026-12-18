using UnityEngine;

namespace Spacewalk
{
    /// <summary>
    /// Full PBR Astronaut partner avatar (rigged from astronaut_3d_model.obj) with animated gaze indicator
    /// and procedural arm/torso animation so the partner physically reaches for, holds, and turns EVA parts.
    /// </summary>
    public class AstronautAvatar : MonoBehaviour
    {
        public EVARole assignedRole = EVARole.Holder;
        public Transform headPivot;
        public GameObject gazeBeamObject;
        public GameObject gazeDotObject;

        [Header("Rigged Partner Suit Bones")]
        public Transform suitRoot;
        public Transform torsoBone;
        public Transform shoulderL;
        public Transform elbowL;
        public Transform wristL;
        public Transform shoulderR;
        public Transform elbowR;
        public Transform wristR;

        private Vector3 targetPos;
        private Quaternion targetBaseRot;
        private Quaternion targetHeadLocalRot = Quaternion.identity;
        private bool initialized;

        private bool partnerHolding;
        private bool partnerAimingTool;
        private bool partnerCovered;
        private bool partnerTwoHandedHold;
        private bool hasInteractTarget;
        private Vector3 interactTargetWorld;
        private float partnerRollDeg;

        private float holdBlend;
        private float toolBlend;
        private float coverBlend;
        private float smoothedRoll;
        private Vector3 smoothedTargetLocal = new Vector3(0f, 2.2f, 1.4f);

        private static readonly Vector3 IdleShoulderL = new Vector3(-42f, 18f, -10f);
        private static readonly Vector3 IdleElbowL    = new Vector3(-34f, 10f, 0f);
        private static readonly Vector3 IdleWristL    = new Vector3(8f, 0f, 0f);
        private static readonly Vector3 IdleShoulderR = new Vector3(-42f, -18f, 10f);
        private static readonly Vector3 IdleElbowR    = new Vector3(-34f, -10f, 0f);
        private static readonly Vector3 IdleWristR    = new Vector3(8f, 0f, 0f);

        public void SetPose(Vector3 worldEyePos, Quaternion anchorBaseRot, float yawDeg, float pitchDeg, float rollDeg, bool showGazeBeam)
        {
            if (!gameObject.activeSelf) gameObject.SetActive(true);

            targetPos = worldEyePos;
            targetBaseRot = anchorBaseRot;
            targetHeadLocalRot = Quaternion.Euler(pitchDeg, yawDeg, -rollDeg);
            partnerRollDeg = rollDeg;

            if (!initialized)
            {
                transform.position = targetPos;
                transform.rotation = targetBaseRot;
                if (headPivot != null) headPivot.localRotation = targetHeadLocalRot;
                initialized = true;
            }

            if (gazeBeamObject != null) gazeBeamObject.SetActive(showGazeBeam);
            if (gazeDotObject != null) gazeDotObject.SetActive(showGazeBeam);
        }

        public void SetInteractionState(bool isHolding, bool isAimingTool, bool isCovered, bool twoHandedHold, bool hasTarget, Vector3 targetWorldPos)
        {
            partnerHolding = isHolding;
            partnerAimingTool = isAimingTool;
            partnerCovered = isCovered;
            partnerTwoHandedHold = twoHandedHold;
            hasInteractTarget = hasTarget;
            if (hasTarget)
            {
                interactTargetWorld = targetWorldPos;
            }
        }

        public void Hide()
        {
            if (gameObject.activeSelf) gameObject.SetActive(false);
            initialized = false;
            partnerHolding = false;
            partnerAimingTool = false;
            partnerCovered = false;
            hasInteractTarget = false;
            holdBlend = 0f;
            toolBlend = 0f;
            coverBlend = 0f;
        }

        private void Update()
        {
            if (!initialized) return;
            float dt = Mathf.Min(0.05f, Time.deltaTime);
            float k = 1f - Mathf.Exp(-dt * 10f);
            transform.position = Vector3.Lerp(transform.position, targetPos, k);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetBaseRot, k);
            if (headPivot != null)
            {
                headPivot.localRotation = Quaternion.Slerp(headPivot.localRotation, targetHeadLocalRot, 1f - Mathf.Exp(-dt * 14f));
            }

            UpdateRiggedArms(dt);
        }

        private void UpdateRiggedArms(float dt)
        {
            if (shoulderL == null || shoulderR == null) return;

            float blendK = 1f - Mathf.Exp(-dt * 7.5f);
            holdBlend  = Mathf.Lerp(holdBlend,  (partnerHolding && !partnerCovered) ? 1f : 0f, blendK);
            toolBlend  = Mathf.Lerp(toolBlend,  (partnerAimingTool && !partnerCovered && !partnerHolding) ? 1f : 0f, blendK);
            coverBlend = Mathf.Lerp(coverBlend, partnerCovered ? 1f : 0f, blendK);
            smoothedRoll = Mathf.Lerp(smoothedRoll, Mathf.Clamp(partnerRollDeg, -42f, 42f), 1f - Mathf.Exp(-dt * 11f));

            float t = Time.time + (assignedRole == EVARole.Holder ? 0f : 1.7f);
            float swayA = Mathf.Sin(t * 1.45f);
            float swayB = Mathf.Cos(t * 1.12f);

            Transform refSpace = torsoBone != null ? torsoBone : (suitRoot != null ? suitRoot : transform);
            Vector3 desiredTargetLocal = new Vector3(0f, 2.15f, 1.5f);
            if (hasInteractTarget)
            {
                desiredTargetLocal = refSpace.InverseTransformPoint(interactTargetWorld);
            }
            smoothedTargetLocal = Vector3.Lerp(smoothedTargetLocal, desiredTargetLocal, 1f - Mathf.Exp(-dt * 10f));

            // Subtle upper-body lean toward the object being held/operated, or crouch when taking debris cover
            if (torsoBone != null)
            {
                float activeWeight = Mathf.Clamp01(holdBlend + toolBlend);
                float leanYaw = Mathf.Clamp(Mathf.Atan2(smoothedTargetLocal.x, Mathf.Max(0.4f, smoothedTargetLocal.z)) * Mathf.Rad2Deg * 0.28f, -18f, 18f) * activeWeight;
                float leanPitch = (6f * activeWeight) + (18f * coverBlend) + swayA * 1.2f;
                float leanRoll = -smoothedRoll * 0.10f * toolBlend + swayB * 1.0f;
                torsoBone.localRotation = Quaternion.Slerp(
                    torsoBone.localRotation,
                    Quaternion.Euler(leanPitch, leanYaw, leanRoll),
                    1f - Mathf.Exp(-dt * 8f));
            }

            // Compute idle arm pose
            Vector3 sL = IdleShoulderL + new Vector3(swayA * 2.2f, swayB * 1.8f, 0f);
            Vector3 eL = IdleElbowL + new Vector3(swayB * 2.0f, 0f, 0f);
            Vector3 wL = IdleWristL;

            Vector3 sR = IdleShoulderR + new Vector3(swayB * 2.2f, -swayA * 1.8f, 0f);
            Vector3 eR = IdleElbowR + new Vector3(swayA * 2.0f, 0f, 0f);
            Vector3 wR = IdleWristR;

            // Blend Holding pose (Holder pressing swinging Thermal Patch with both hands, or pulling Coolant Bleed Lever)
            if (holdBlend > 0.005f)
            {
                float handSpan = partnerTwoHandedHold ? 0.36f : 0.14f;
                Vector3 holdTargetL = smoothedTargetLocal + new Vector3(-handSpan, swayA * 0.03f, 0f);
                Vector3 holdTargetR = smoothedTargetLocal + new Vector3(handSpan, swayB * 0.03f, 0f);

                ComputeReachArmAngles(shoulderL.localPosition, holdTargetL, isLeft: true, bendDeg: 18f, out Vector3 hSL, out Vector3 hEL);
                ComputeReachArmAngles(shoulderR.localPosition, holdTargetR, isLeft: false, bendDeg: 18f, out Vector3 hSR, out Vector3 hER);

                float leftWeight = partnerTwoHandedHold ? holdBlend : holdBlend * 0.92f;
                float rightWeight = partnerTwoHandedHold ? holdBlend : holdBlend * 0.45f;

                sL = Vector3.Lerp(sL, hSL, leftWeight);
                eL = Vector3.Lerp(eL, hEL, leftWeight);
                wL = Vector3.Lerp(wL, new Vector3(14f, 6f, swayA * 4f), leftWeight);

                sR = Vector3.Lerp(sR, hSR, rightWeight);
                eR = Vector3.Lerp(eR, hER, rightWeight);
                wR = Vector3.Lerp(wR, new Vector3(14f, -6f, swayB * 4f), rightWeight);
            }

            // Blend Twist-Tool pose (Wrench on clamps/wheel/dial/crank, or Holder on crank/dial)
            if (toolBlend > 0.005f)
            {
                ComputeReachArmAngles(shoulderR.localPosition, smoothedTargetLocal, isLeft: false, bendDeg: 22f, out Vector3 tSR, out Vector3 tER);
                sR = Vector3.Lerp(sR, tSR, toolBlend);
                eR = Vector3.Lerp(eR, tER + new Vector3(0f, 0f, -smoothedRoll * 0.45f), toolBlend);
                wR = Vector3.Lerp(wR, new Vector3(8f, 0f, -smoothedRoll * 0.85f), toolBlend);

                // Off-hand braces forward gently while turning the tool
                Vector3 braceSL = new Vector3(-56f, 24f, -14f);
                Vector3 braceEL = new Vector3(-42f, 16f, 0f);
                sL = Vector3.Lerp(sL, braceSL, toolBlend * 0.65f);
                eL = Vector3.Lerp(eL, braceEL, toolBlend * 0.65f);
            }

            // Blend Debris Cover pose (both arms pull in defensively over the Whipple shield)
            if (coverBlend > 0.005f)
            {
                sL = Vector3.Lerp(sL, new Vector3(-68f, 34f, -22f), coverBlend);
                eL = Vector3.Lerp(eL, new Vector3(-62f, 18f, 0f), coverBlend);
                sR = Vector3.Lerp(sR, new Vector3(-68f, -34f, 22f), coverBlend);
                eR = Vector3.Lerp(eR, new Vector3(-62f, -18f, 0f), coverBlend);
            }

            shoulderL.localRotation = Quaternion.Euler(sL);
            if (elbowL != null) elbowL.localRotation = Quaternion.Euler(eL);
            if (wristL != null) wristL.localRotation = Quaternion.Euler(wL);

            shoulderR.localRotation = Quaternion.Euler(sR);
            if (elbowR != null) elbowR.localRotation = Quaternion.Euler(eR);
            if (wristR != null) wristR.localRotation = Quaternion.Euler(wR);
        }

        private static void ComputeReachArmAngles(
            Vector3 shoulderLocalPos,
            Vector3 targetLocalPos,
            bool isLeft,
            float bendDeg,
            out Vector3 shoulderEuler,
            out Vector3 elbowEuler)
        {
            Vector3 delta = targetLocalPos - shoulderLocalPos;
            float fwd = Mathf.Max(0.20f, delta.z);
            float aimYaw = Mathf.Clamp(Mathf.Atan2(delta.x, fwd) * Mathf.Rad2Deg, -56f, 56f);
            float horiz = Mathf.Max(0.20f, Mathf.Sqrt(delta.x * delta.x + fwd * fwd));
            float aimElev = Mathf.Clamp(Mathf.Atan2(delta.y, horiz) * Mathf.Rad2Deg, -48f, 54f);

            // Extend straighter when the swinging target drifts further out; bend slightly more when close
            float dist = delta.magnitude;
            float effectiveBend = Mathf.Lerp(bendDeg + 14f, Mathf.Max(8f, bendDeg - 6f), Mathf.InverseLerp(0.75f, 2.4f, dist));

            float shoulderPitch = Mathf.Clamp(-90f - aimElev + effectiveBend * 0.45f, -138f, -30f);
            float splayRoll = isLeft ? -18f : 18f;

            shoulderEuler = new Vector3(shoulderPitch, aimYaw, splayRoll);
            elbowEuler = new Vector3(-effectiveBend, isLeft ? 8f : -8f, 0f);
        }
    }
}
