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
        private bool lastHolderBleeding;

        private void Awake()
        {
            taskKind = EVATaskKind.CoolantValve;
            displayTitle = "Coolant Valve Bleed";
            physicsTakeaway = "Balanced Forces: Venting gas in vacuum pushes back with equal and opposite force.";
        }

        public override void ResetTask(ref SpacewalkStatePacket state)
        {
            IsCompleted = false;
            ventJetTimer = 0f;
            state.taskStability = 0.65f; // 1 = safe pressure, 0 = overpressure danger
            state.taskStep = 0;
            state.taskSubProgress = 0;
            state.taskAuxA = 0.35f;      // line pressure (0..1, safe <= 0.62)
            state.taskAuxB = 0f;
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
            lastHolderBleeding = holderActive;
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
            bool done = (state.completedMask & (1 << (int)EVATaskKind.CoolantValve)) != 0;
            IsCompleted = done;

            ventJetTimer = Mathf.Max(0f, ventJetTimer - Time.deltaTime);

            if (bleedLeverInteractable != null) bleedLeverInteractable.isInteractable = isTaskActive && !done;
            if (valveWheelInteractable != null) valveWheelInteractable.isInteractable = isTaskActive && !done;

            int turns = done ? RequiredTurns : (isTaskActive ? state.taskStep : 0);
            if (valveWheelTransform != null)
            {
                float targetRot = -turns * 45f;
                Quaternion want = Quaternion.Euler(0f, 0f, targetRot);
                valveWheelTransform.localRotation = Quaternion.Slerp(valveWheelTransform.localRotation, want, Time.deltaTime * 10f);
            }

            float pressure = isTaskActive ? state.taskAuxA : 0.2f;
            if (pressureNeedleTransform != null)
            {
                float angle = Mathf.Lerp(65f, -65f, pressure);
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

            // Gentle controlled vent mist from left bleed port when Holder is bleeding pressure
            if (bleedVentParticles != null)
            {
                var bEmission = bleedVentParticles.emission;
                bool bleedingNow = isTaskActive && !done && lastHolderBleeding;
                bEmission.rateOverTime = bleedingNow ? 22f : 0f;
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
