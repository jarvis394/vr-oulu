using UnityEngine;

namespace Spacewalk
{
    /// <summary>
    /// Chore 2: Coolant Manifold Valve — teaches Balanced Forces & Gas-Jet Recoil (Newton's 3rd Law).
    /// Holder gazes at the bleed lever to keep ammonia line pressure in the safe green zone;
    /// Wrench twists the handwheel 8 times to seal the manifold. Twisting while overpressurized fires a recoil jet!
    /// </summary>
    public class CoolantValveTask : EVATaskBase
    {
        public const int RequiredTurns = 8;

        [Header("Scene References")]
        public Transform valveWheelTransform;
        public Transform pressureNeedleTransform;
        public Transform ventJetVisual;
        public ParticleSystem leakSmokeParticles;
        public ParticleSystem bleedVentParticles;
        public EVAInteractable bleedLeverInteractable;
        public EVAInteractable valveWheelInteractable;
        public Renderer pressureLightRenderer;
        public Material safeMat;
        public Material warnMat;

        private float ventJetTimer;
        private Vector3 bleedBasePos;
        private Quaternion bleedBaseRot = Quaternion.identity;
        private Vector3 wheelBasePos;
        private bool capturedBases;
        private float smoothedLeverPull;
        private int lastObservedTurns;
        private float wheelTorqueKick;

        private void Awake()
        {
            taskKind = EVATaskKind.CoolantValve;
            displayTitle = "Coolant Valve Bleed";
            physicsTakeaway = "Balanced Forces: Venting gas in vacuum pushes back with equal and opposite force.";
            CaptureBases();
            EnsureComfortableLeverCollider();
        }

        private void CaptureBases()
        {
            if (capturedBases) return;
            if (bleedLeverInteractable != null)
            {
                bleedBasePos = bleedLeverInteractable.transform.localPosition;
                bleedBaseRot = bleedLeverInteractable.transform.localRotation;
            }
            if (valveWheelTransform != null)
            {
                wheelBasePos = valveWheelTransform.localPosition;
            }
            capturedBases = true;
        }

        private void EnsureComfortableLeverCollider()
        {
            if (bleedLeverInteractable == null) return;
            var box = bleedLeverInteractable.GetComponent<BoxCollider>();
            if (box != null)
            {
                Vector3 sz = box.size;
                box.size = new Vector3(
                    Mathf.Max(sz.x, 0.46f),
                    Mathf.Max(sz.y, 0.24f),
                    Mathf.Max(sz.z, 0.18f));
            }
        }

        public override void ResetTask(ref SpacewalkStatePacket state)
        {
            CaptureBases();
            IsCompleted = false;
            ventJetTimer = 0f;
            smoothedLeverPull = 0f;
            lastObservedTurns = 0;
            wheelTorqueKick = 0f;
            state.taskStability = 0.65f; // 1 = safe pressure, 0 = overpressure danger
            state.taskStep = 0;
            state.taskSubProgress = 0;
            state.taskAuxA = 0.35f;      // line pressure (0..1, safe <= 0.62)
            state.taskAuxB = 0f;         // synced Holder bleed-lever pull (0..1)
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

            // Pressure naturally climbs unless Holder bleeds it
            state.taskAuxB = Mathf.MoveTowards(state.taskAuxB, holderActive ? 1f : 0f, dt * (holderActive ? 3.8f : 3.1f));
            float pressure = state.taskAuxA;
            pressure += (holderActive ? -0.34f : 0.24f) * dt;
            pressure = Mathf.Clamp01(pressure);
            state.taskAuxA = pressure;
            state.taskStability = 1f - pressure; // Higher gauge = safer to turn valve

            if (wrenchAiming && wrenchTwistDir > 0)
            {
                if (pressure <= 0.65f)
                {
                    state.taskStep++;
                    state.taskSubProgress = state.taskStep;
                    state.taskAuxA = Mathf.Clamp01(state.taskAuxA + 0.14f); // turning spikes pressure slightly
                    state.clickSeq++;
                    res.clickOccurred = true;
                    res.pointsAwarded += 40;

                    if (state.taskStep >= RequiredTurns)
                    {
                        IsCompleted = true;
                        state.stepCompleteSeq++;
                        res.stepCompleted = true;
                        res.taskCompleted = true;
                        res.pointsAwarded += 250;
                    }
                }
                else
                {
                    // Overpressure blowback jet!
                    state.recoilSeq++;
                    state.taskAuxA = 0.55f;
                    ventJetTimer = 0.7f;
                    res.recoilTriggered = true;
                }
            }

            return res;
        }

        public override void ApplyVisuals(in SpacewalkStatePacket state, bool isTaskActive)
        {
            CaptureBases();
            float dt = Mathf.Min(0.05f, Time.deltaTime);
            bool done = (state.completedMask & (1 << (int)EVATaskKind.CoolantValve)) != 0;
            IsCompleted = done;

            ventJetTimer = Mathf.Max(0f, ventJetTimer - dt);

            if (bleedLeverInteractable != null) bleedLeverInteractable.SetInteractable(isTaskActive && !done);
            if (valveWheelInteractable != null) valveWheelInteractable.SetInteractable(isTaskActive && !done);

            float pressure = isTaskActive ? Mathf.Clamp01(state.taskAuxA) : 0.2f;
            float targetPull = (isTaskActive && !done) ? Mathf.Clamp01(state.taskAuxB) : 0f;
            smoothedLeverPull = Mathf.Lerp(smoothedLeverPull, targetPull, 1f - Mathf.Exp(-dt * 14f));

            // Physically animate the yellow Bleed lever as if gripped and pulled open by the Holder's hand
            if (bleedLeverInteractable != null)
            {
                float t = Time.time;
                float ventShudder = smoothedLeverPull * Mathf.Lerp(0.55f, 1.35f, pressure);
                float overpressureRattle = (isTaskActive && !done && smoothedLeverPull < 0.2f && pressure > 0.55f)
                    ? Mathf.InverseLerp(0.55f, 1f, pressure) : 0f;

                float pullPitchDeg = -38f * smoothedLeverPull
                                   + Mathf.Sin(t * 2.6f) * 2.8f * smoothedLeverPull
                                   + Mathf.Sin(t * 29f) * 2.4f * ventShudder
                                   + Mathf.Sin(t * 36f) * 3.8f * overpressureRattle;
                float pullYawDeg   = -10f * smoothedLeverPull
                                   + Mathf.Cos(t * 2.1f) * 2.0f * smoothedLeverPull;
                float pullRollDeg  = -12f * smoothedLeverPull
                                   + Mathf.Sin(t * 3.1f) * 2.4f * smoothedLeverPull
                                   + Mathf.Cos(t * 33f) * 2.6f * overpressureRattle;

                Vector3 pullOffset = new Vector3(
                    Mathf.Sin(t * 2.4f) * 0.006f * smoothedLeverPull,
                    -0.042f * smoothedLeverPull + Mathf.Sin(t * 31f) * 0.004f * (ventShudder + overpressureRattle),
                    -0.036f * smoothedLeverPull);

                bleedLeverInteractable.transform.localPosition = bleedBasePos + pullOffset;
                bleedLeverInteractable.transform.localRotation = bleedBaseRot * Quaternion.Euler(pullPitchDeg, pullYawDeg, pullRollDeg);
            }

            int turns = done ? RequiredTurns : (isTaskActive ? state.taskStep : 0);
            if (isTaskActive && !done && turns != lastObservedTurns)
            {
                wheelTorqueKick = 1f;
            }
            lastObservedTurns = turns;
            wheelTorqueKick = Mathf.MoveTowards(wheelTorqueKick, 0f, dt * 3.8f);

            if (valveWheelTransform != null)
            {
                float targetRot = -turns * 45f;
                float kickWobble = Mathf.Sin(wheelTorqueKick * Mathf.PI) * 5.5f;
                Quaternion want = Quaternion.Euler(kickWobble * 0.5f, -kickWobble * 0.35f, targetRot);
                valveWheelTransform.localRotation = Quaternion.Slerp(valveWheelTransform.localRotation, want, 1f - Mathf.Exp(-dt * 11f));
                valveWheelTransform.localPosition = wheelBasePos + new Vector3(0f, 0f, Mathf.Sin(wheelTorqueKick * Mathf.PI) * 0.018f);
            }

            if (pressureNeedleTransform != null)
            {
                float needleJitter = isTaskActive && !done
                    ? (Mathf.Sin(Time.time * 24f) * (1.8f + 4.5f * pressure + 3.0f * smoothedLeverPull))
                    : 0f;
                float angle = Mathf.Lerp(65f, -65f, pressure) + needleJitter;
                pressureNeedleTransform.localRotation = Quaternion.Euler(0f, 0f, angle);
            }

            if (pressureLightRenderer != null)
            {
                pressureLightRenderer.sharedMaterial = (pressure <= 0.65f || done) ? safeMat : warnMat;
            }

            if (ventJetVisual != null)
            {
                bool showJet = ventJetTimer > 0.01f;
                ventJetVisual.gameObject.SetActive(showJet);
                if (showJet)
                {
                    float s = 0.6f + 0.5f * Mathf.Sin(Time.time * 40f);
                    ventJetVisual.localScale = new Vector3(0.18f, 0.9f * s, 0.18f);
                }
            }

            // Continuous leaking ammonia smoke plume — heavy when open, visibly shrinks with each valve turn, stops when sealed!
            if (leakSmokeParticles != null)
            {
                var emission = leakSmokeParticles.emission;
                var main = leakSmokeParticles.main;

                if (done)
                {
                    emission.rateOverTime = 0f;
                }
                else
                {
                    float leakRemaining = 1f - Mathf.Clamp01(turns / (float)RequiredTurns);
                    float pressureBoost = Mathf.Lerp(0.85f, 1.55f, pressure);
                    float burstBoost = ventJetTimer > 0.01f ? 2.4f : 1f;

                    emission.rateOverTime = Mathf.Max(6f, 38f * leakRemaining * pressureBoost * burstBoost);
                    main.startSpeed = Mathf.Lerp(0.45f, 1.65f, leakRemaining) * burstBoost;
                    main.startSize = Mathf.Lerp(0.14f, 0.34f, leakRemaining) * (ventJetTimer > 0.01f ? 1.35f : 1f);
                    main.startColor = pressure > 0.65f
                        ? new Color(1.0f, 0.78f, 0.68f, 0.75f)  // warm danger tint when overpressurized
                        : new Color(0.84f, 0.95f, 1.0f, 0.68f); // icy white-blue ammonia vapor

                    if (!leakSmokeParticles.isPlaying) leakSmokeParticles.Play();
                }
            }

            // Gentle controlled vent mist from left bleed port when Holder is pulling the yellow bleed lever
            if (bleedVentParticles != null)
            {
                var bEmission = bleedVentParticles.emission;
                bool bleedingNow = isTaskActive && !done && smoothedLeverPull > 0.18f;
                bEmission.rateOverTime = bleedingNow ? Mathf.Lerp(10f, 28f, smoothedLeverPull) : 0f;
                if (bleedingNow && !bleedVentParticles.isPlaying) bleedVentParticles.Play();
            }
        }

        public override Vector3 GetHolderTargetWorldPosition() =>
            bleedLeverInteractable != null ? bleedLeverInteractable.transform.position : transform.position;

        public override Vector3 GetToolTargetWorldPosition() =>
            valveWheelInteractable != null ? valveWheelInteractable.transform.position : transform.position;

        public override string GetHolderTargetId() => bleedLeverInteractable != null ? bleedLeverInteractable.interactableId : "coolant_bleed";
        public override string GetToolTargetId() => valveWheelInteractable != null ? valveWheelInteractable.interactableId : "coolant_wheel";

        public override string GetHolderObjective(in SpacewalkStatePacket state)
        {
            return state.taskAuxA > 0.55f
                ? "Pressure high! Look at the yellow bleed lever to vent gas."
                : "Hold gaze on the bleed lever so your partner can seal the leak.";
        }

        public override string GetWrenchObjective(in SpacewalkStatePacket state)
        {
            if (state.taskAuxA > 0.65f)
                return "Leak pressure too high! Wait for partner to vent the pipe.";
            return $"Twist the valve wheel to stop the smoke leak ({state.taskStep}/{RequiredTurns}).";
        }

        public override string GetProgressBadge(in SpacewalkStatePacket state) => $"Valve {state.taskStep}/{RequiredTurns}";
        public override string GetGaugeLabel() => SpacewalkLocalization.T("Safe", "Turvallinen");

        public override int GetRecommendedAITwistDirection(float currentStability)
        {
            return currentStability >= 0.4f ? 1 : 0;
        }
    }
}
