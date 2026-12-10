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

        private Vector3 patchBasePos;
        private bool captured;

        private void Awake()
        {
            taskKind = EVATaskKind.ThermalPatch;
            displayTitle = "Hull Thermal Patch";
            physicsTakeaway = "Orbital Debris: Even a 1-gram bolt at 7.8 km/s carries huge kinetic energy (Ek = 1/2 mv^2).";
            Capture();
        }

        private void Capture()
        {
            if (!captured && patchPivot != null)
            {
                patchBasePos = patchPivot.localPosition;
                captured = true;
            }
        }

        public override void ResetTask(ref SpacewalkStatePacket state)
        {
            Capture();
            IsCompleted = false;
            state.taskStability = 0.2f;
            state.taskStep = 0;
            state.taskSubProgress = 0;
            state.taskAuxA = 0f;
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

            state.taskStability = Mathf.Clamp01(state.taskStability + (holderActive ? 0.58f : -0.45f) * dt);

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
                    res.recoilTriggered = true;
                }
            }

            return res;
        }

        public override void ApplyVisuals(in SpacewalkStatePacket state, bool isTaskActive)
        {
            Capture();
            bool done = (state.completedMask & (1 << (int)EVATaskKind.ThermalPatch)) != 0;
            IsCompleted = done;

            float stab = done ? 1f : (isTaskActive ? state.taskStability : 0.1f);
            if (patchPivot != null)
            {
                // Patch lifts slightly away from hull if Holder isn't pressing it flat
                float lift = (1f - stab) * 0.22f;
                float flutter = (1f - stab) * 0.04f * Mathf.Sin(state.missionTime * 5.2f);
                patchPivot.localPosition = patchBasePos + new Vector3(flutter, 0f, -lift);
            }

            if (patchHoldInteractable != null) patchHoldInteractable.isInteractable = isTaskActive && !done;

            int curClamp = done ? ClampCount : (isTaskActive ? state.taskStep : 0);
            if (clampInteractables != null)
            {
                for (int i = 0; i < clampInteractables.Length; i++)
                {
                    bool isCur = isTaskActive && !done && i == curClamp;
                    if (clampInteractables[i] != null)
                    {
                        clampInteractables[i].isInteractable = isCur;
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
