using UnityEngine;

namespace Spacewalk
{
    /// <summary>
    /// Chore 4: Micrometeoroid Hull Thermal Patch — teaches Orbital Debris Kinetic Energy (Ek = 1/2 mv^2).
    /// Holder gazes at the golden MLI patch grip to press it flat over the puncture while Wrench seals 3 magnetic clamps.
    /// </summary>
    public class ThermalPatchTask : EVATaskBase
    {
        public const int ClampCount = 3;
        public const int ClicksPerClamp = 3;

        [Header("Scene References")]
        public Transform patchPivot;
        public EVAInteractable patchHoldInteractable;
        public EVAInteractable[] clampInteractables;
        public Renderer[] clampRenderers;
        public Material clampTodoMat;
        public Material clampCurrentMat;
        public Material clampDoneMat;

        [Header("Zero-G Swing & Hold Physics")]
        [Tooltip("Maximum lateral (local X) swing radius when the patch is loose in microgravity.")]
        public float looseSwingRadiusX = 0.42f;
        [Tooltip("Maximum longitudinal (local Y) swing radius along the hull when loose.")]
        public float looseSwingRadiusY = 0.24f;
        [Tooltip("Base lift height off the hull (local -Z) when loose, clearing the saddle rim.")]
        public float looseLiftHeight = 0.36f;
        [Tooltip("Extra upward arc clearance at the outer edges of the swing so the patch never clips the ISS.")]
        public float swingArcClearance = 0.14f;
        [Tooltip("Tiny micro-shake amplitude (meters) while the Holder is actively holding the patch in place.")]
        public float heldShakeAmplitude = 0.0045f;
        [Tooltip("Tiny micro-shake angular tremor (degrees) while the Holder is holding the patch.")]
        public float heldShakeAngleDeg = 1.1f;

        private Vector3 patchBasePos;
        private Quaternion patchBaseRot = Quaternion.identity;
        private bool captured;
        private Vector3 smoothedLocalPos;
        private Quaternion smoothedLocalRot = Quaternion.identity;
        private bool motionInitialized;
        private int lastObservedClickSeq = -1;
        private float clampPulseTimer;
        private Vector2 clampPulseDir;

        private static readonly Vector2[] ClampLocalAnchors =
        {
            new Vector2(0f, 0.42f),
            new Vector2(0.54f, -0.28f),
            new Vector2(-0.54f, -0.28f)
        };

        private void Awake()
        {
            taskKind = EVATaskKind.ThermalPatch;
            displayTitle = "Hull Thermal Patch";
            physicsTakeaway = "Orbital Debris: Even a 1-gram bolt at 7.8 km/s carries huge kinetic energy (Ek = 1/2 mv^2).";
            Capture();
            EnsureComfortableHoldCollider();
        }

        private void Capture()
        {
            if (!captured && patchPivot != null)
            {
                patchBasePos = patchPivot.localPosition;
                patchBaseRot = patchPivot.localRotation;
                smoothedLocalPos = patchBasePos;
                smoothedLocalRot = patchBaseRot;
                captured = true;
            }
        }

        private void EnsureComfortableHoldCollider()
        {
            if (patchHoldInteractable == null) return;
            var box = patchHoldInteractable.GetComponent<BoxCollider>();
            if (box != null)
            {
                Vector3 sz = box.size;
                box.size = new Vector3(
                    Mathf.Max(sz.x, 1.14f),
                    Mathf.Max(sz.y, 0.78f),
                    Mathf.Max(sz.z, 0.26f));
            }
        }

        public override void ResetTask(ref SpacewalkStatePacket state)
        {
            Capture();
            IsCompleted = false;
            motionInitialized = false;
            lastObservedClickSeq = state.clickSeq;
            clampPulseTimer = 0f;
            clampPulseDir = Vector2.zero;

            state.taskStability = 0.08f;
            state.taskStep = 0;
            state.taskSubProgress = 0;
            state.taskAuxA = 0f; // Synced active Holder grip blend (0..1)
            state.taskAuxB = 1f; // Synced loose swing energy (0..1)
        }

        public override TaskStepResult SimulateAuthoritative(
            float dt,
            ref SpacewalkStatePacket state,
            bool holderActive,
            bool wrenchAiming,
            int wrenchTwistDir,
            bool isTaskActive)
        {
            var res = new TaskStepResult();
            if (!isTaskActive || IsCompleted) return res;

            state.taskStability = Mathf.Clamp01(state.taskStability + (holderActive ? 0.48f : -0.46f) * dt);

            // Synced Holder grip pressure (ramps smoothly when held, releases rapidly when let go)
            state.taskAuxA = Mathf.MoveTowards(state.taskAuxA, holderActive ? 1f : 0f, dt * (holderActive ? 2.8f : 2.1f));

            // Swing energy builds back up whenever released so the blanket sweeps dramatically across the full zone
            float targetSwingEnergy = holderActive ? 0.28f : 1f;
            state.taskAuxB = Mathf.MoveTowards(state.taskAuxB, targetSwingEnergy, dt * (holderActive ? 1.1f : 1.85f));

            if (wrenchAiming && wrenchTwistDir > 0)
            {
                if (state.taskStability >= SpacewalkConstants.SteadyThreshold)
                {
                    state.taskSubProgress++;
                    state.clickSeq++;
                    res.clickOccurred = true;
                    res.pointsAwarded += 30;

                    if (state.taskSubProgress >= ClicksPerClamp)
                    {
                        state.taskSubProgress = 0;
                        state.taskStep++;
                        state.stepCompleteSeq++;
                        res.stepCompleted = true;
                        res.pointsAwarded += 120;

                        if (state.taskStep >= ClampCount)
                        {
                            IsCompleted = true;
                            res.taskCompleted = true;
                            res.pointsAwarded += 300;
                        }
                    }
                }
                else
                {
                    state.recoilSeq++;
                    state.taskAuxB = 1f; // Failed clamp attempt kicks the loose blanket outward
                    res.recoilTriggered = true;
                }
            }

            return res;
        }

        public override void ApplyVisuals(in SpacewalkStatePacket state, bool isTaskActive)
        {
            Capture();
            float dt = Mathf.Min(0.05f, Time.deltaTime);
            bool done = (state.completedMask & (1 << (int)EVATaskKind.ThermalPatch)) != 0;
            IsCompleted = done;

            int curClamp = done ? ClampCount : (isTaskActive ? Mathf.Clamp(state.taskStep, 0, ClampCount) : 0);

            if (isTaskActive && !done && lastObservedClickSeq >= 0 && state.clickSeq > lastObservedClickSeq)
            {
                clampPulseTimer = 0.34f;
                int pulseClampIdx = Mathf.Clamp(curClamp, 0, ClampLocalAnchors.Length - 1);
                clampPulseDir = ClampLocalAnchors[pulseClampIdx];
            }
            lastObservedClickSeq = state.clickSeq;
            if (clampPulseTimer > 0f) clampPulseTimer = Mathf.Max(0f, clampPulseTimer - dt);

            float stab = done ? 1f : (isTaskActive ? Mathf.Clamp01(state.taskStability) : 0.12f);
            float grip = done ? 0f : (isTaskActive ? Mathf.Clamp01(state.taskAuxA) : 0f);
            float swingEnergy = done ? 0f : (isTaskActive ? Mathf.Clamp(state.taskAuxB, 0.2f, 1f) : 0.85f);

            if (patchPivot != null)
            {
                Vector3 targetLocalPos = patchBasePos;
                Quaternion targetLocalRot = patchBaseRot;

                if (!done)
                {
                    float t = isTaskActive ? state.missionTime : Time.time;

                    // Remaining swing freedom decreases progressively as each of the 3 clamps pins a corner down
                    float clampFreedom = curClamp == 0 ? 1.0f : (curClamp == 1 ? 0.70f : 0.45f);

                    // Smooth multi-frequency zero-G swing when unheld (kept clear above Harmony & ISS modules)
                    float waveX = 0.68f * Mathf.Sin(t * 0.72f + 0.35f) + 0.32f * Mathf.Sin(t * 1.34f + 1.95f);
                    float waveY = 0.64f * Mathf.Cos(t * 0.56f + 0.75f) + 0.36f * Mathf.Sin(t * 1.16f + 2.45f);
                    float waveZ = 0.5f + 0.5f * Mathf.Sin(t * 0.90f + 0.50f);

                    // Loose swing vanishes cleanly as the Holder steadies and holds the patch flush
                    float looseFactor = Mathf.Pow(1f - stab, 1.1f) * clampFreedom * Mathf.Lerp(0.8f, 1.05f, swingEnergy);
                    float looseX = waveX * looseSwingRadiusX * looseFactor;
                    float looseY = waveY * looseSwingRadiusY * looseFactor;

                    // Corner-pinning bias when loose after clamps 1 or 2 are locked
                    float hingeBiasX = 0f;
                    float hingeBiasY = 0f;
                    if (curClamp == 1)
                    {
                        hingeBiasY = -0.07f * looseFactor;
                    }
                    else if (curClamp == 2)
                    {
                        hingeBiasX = -0.08f * looseFactor;
                        hingeBiasY = -0.06f * looseFactor;
                    }

                    // When held, keep the patch locked in place on the breach and only apply a tiny hand-hold micro-shake
                    float heldSteadyWeight = grip * stab * clampFreedom;
                    float shakeTime = Time.time;
                    float shakeX = heldSteadyWeight * heldShakeAmplitude * (0.65f * Mathf.Sin(shakeTime * 19.3f) + 0.35f * Mathf.Cos(shakeTime * 31.7f));
                    float shakeY = heldSteadyWeight * heldShakeAmplitude * (0.65f * Mathf.Cos(shakeTime * 22.1f) + 0.35f * Mathf.Sin(shakeTime * 27.9f));
                    float shakeZ = heldSteadyWeight * (heldShakeAmplitude * 0.45f) * (0.5f + 0.5f * Mathf.Sin(shakeTime * 25.4f));

                    float offX = looseX + hingeBiasX + shakeX;
                    float offY = looseY + hingeBiasY + shakeY;

                    // Subtle tactile tremor when Wrench clicks a fastener
                    float pulseFrac = clampPulseTimer / 0.34f;
                    float pulseTiltX = 0f;
                    float pulseTiltY = 0f;
                    if (pulseFrac > 0.001f)
                    {
                        float buzz = Mathf.Sin(Time.time * 46f) * pulseFrac;
                        pulseTiltX = clampPulseDir.y * pulseFrac * 2.0f + buzz * 1.0f;
                        pulseTiltY = -clampPulseDir.x * pulseFrac * 2.0f + buzz * 0.9f;
                    }

                    // Moderate zero-G tilt when loose; only tiny hand-hold tremor when held
                    float pitchDeg = (waveY * 13f + Mathf.Sin(t * 1.65f) * 3.5f) * looseFactor
                                   + heldSteadyWeight * heldShakeAngleDeg * Mathf.Sin(shakeTime * 17.8f)
                                   + pulseTiltX;
                    float yawDeg   = (waveX * 14f + Mathf.Cos(t * 1.15f) * 3.0f) * looseFactor
                                   + heldSteadyWeight * heldShakeAngleDeg * Mathf.Cos(shakeTime * 20.5f)
                                   + pulseTiltY;
                    float rollDeg  = (-waveX * 12f + Mathf.Cos(t * 1.42f) * 4.0f) * looseFactor
                                   + heldSteadyWeight * heldShakeAngleDeg * Mathf.Sin(shakeTime * 23.2f);

                    // Lift off the hull (-Z = world +Y). Enforce geometric clearance above the Harmony saddle rim
                    // and worst-case tilted corner drop so the blanket never clips into the ISS or saddle.
                    float lateralDist = Mathf.Sqrt(offX * offX + offY * offY);
                    float radialNorm = Mathf.Clamp01(Mathf.Sqrt(
                        (offX / Mathf.Max(0.1f, looseSwingRadiusX)) * (offX / Mathf.Max(0.1f, looseSwingRadiusX)) +
                        (offY / Mathf.Max(0.1f, looseSwingRadiusY)) * (offY / Mathf.Max(0.1f, looseSwingRadiusY))));
                    float baseLift = looseFactor * (looseLiftHeight * (0.72f + 0.28f * waveZ));
                    float arcLift = radialNorm * radialNorm * swingArcClearance * looseFactor;
                    float cornerDropZ = 0.53f * Mathf.Abs(Mathf.Sin(yawDeg * Mathf.Deg2Rad))
                                      + 0.346f * Mathf.Abs(Mathf.Sin(pitchDeg * Mathf.Deg2Rad));
                    float rimClearance = Mathf.Clamp01((lateralDist - 0.02f) / 0.12f) * 0.14f;
                    float totalLift = Mathf.Max(baseLift + arcLift + shakeZ, cornerDropZ + rimClearance);

                    targetLocalPos = patchBasePos + new Vector3(offX, offY, -totalLift);
                    targetLocalRot = patchBaseRot * Quaternion.Euler(pitchDeg, yawDeg, rollDeg);
                }

                if (!motionInitialized || dt <= 0f)
                {
                    smoothedLocalPos = targetLocalPos;
                    smoothedLocalRot = targetLocalRot;
                    motionInitialized = true;
                }
                else
                {
                    // Pull briskly into flush position when gripped; drift smoothly when released
                    float posRate = grip > 0.5f ? 11.5f : 5.8f;
                    float rotRate = grip > 0.5f ? 12.5f : 6.2f;
                    smoothedLocalPos = Vector3.Lerp(smoothedLocalPos, targetLocalPos, 1f - Mathf.Exp(-dt * posRate));
                    smoothedLocalRot = Quaternion.Slerp(smoothedLocalRot, targetLocalRot, 1f - Mathf.Exp(-dt * rotRate));
                }

                patchPivot.localPosition = smoothedLocalPos;
                patchPivot.localRotation = smoothedLocalRot;
            }

            if (patchHoldInteractable != null) patchHoldInteractable.SetInteractable(isTaskActive && !done);

            if (clampInteractables != null)
            {
                for (int i = 0; i < clampInteractables.Length; i++)
                {
                    bool isCur = isTaskActive && !done && i == curClamp;
                    if (clampInteractables[i] != null)
                    {
                        clampInteractables[i].SetInteractable(isCur);
                    }
                    if (clampRenderers != null && i < clampRenderers.Length && clampRenderers[i] != null)
                    {
                        if (i < curClamp && clampDoneMat != null) clampRenderers[i].sharedMaterial = clampDoneMat;
                        else if (isCur && clampCurrentMat != null) clampRenderers[i].sharedMaterial = clampCurrentMat;
                        else if (clampTodoMat != null) clampRenderers[i].sharedMaterial = clampTodoMat;
                    }
                }
            }
        }

        public override Vector3 GetHolderTargetWorldPosition() =>
            patchHoldInteractable != null ? patchHoldInteractable.transform.position : transform.position;

        public override Vector3 GetToolTargetWorldPosition()
        {
            if (clampInteractables != null && clampInteractables.Length > 0)
            {
                for (int i = 0; i < clampInteractables.Length; i++)
                {
                    if (clampInteractables[i] != null && clampInteractables[i].isInteractable)
                        return clampInteractables[i].transform.position;
                }
                return clampInteractables[0].transform.position;
            }
            return transform.position;
        }

        public override string GetHolderTargetId() => patchHoldInteractable != null ? patchHoldInteractable.interactableId : "patch_hold";
        public override string GetToolTargetId() => "patch_clamp";

        public override string GetHolderObjective(in SpacewalkStatePacket state)
        {
            return state.taskStability >= SpacewalkConstants.SteadyThreshold
                ? "Patch flush! Keep gazing at golden foil grip."
                : "Look at golden patch to press it over the breach.";
        }

        public override string GetWrenchObjective(in SpacewalkStatePacket state)
        {
            if (state.taskStability < SpacewalkConstants.SteadyThreshold)
                return "Patch floating! Wait for partner to press it down.";
            return $"Look at clamp {state.taskStep + 1}/{ClampCount} and twist head right.";
        }

        public override string GetProgressBadge(in SpacewalkStatePacket state) => $"Clamps {state.taskStep}/{ClampCount}";
        public override string GetGaugeLabel() => SpacewalkLocalization.T("Patch", "Paikka");
    }
}
