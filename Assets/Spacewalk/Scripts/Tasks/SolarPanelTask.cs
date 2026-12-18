using UnityEngine;

namespace Spacewalk
{
    /// <summary>
    /// Chore 2: Zarya Dual Solar Array Deployment.
    /// BOTH astronauts deploy their own wing of Zarya simultaneously!
    /// - Holder deploys the Port wing (panel_01_p..04_p & hinge_01_p..04_p)
    /// - Wrench deploys the Starboard wing (panel_01_s..04_s & hinge_01_s..04_s)
    /// If one astronaut finishes first, they wait for their partner. Task completes when BOTH wings are 100% open!
    /// </summary>
    public class SolarPanelTask : EVATaskBase
    {
        public const int RequiredTurns = 8;

        [Header("Port Wing (Holder) — Real ISS_stationary.glb")]
        public Transform[] portPanels;
        public Transform[] portHinges;
        public Vector3 portOutwardDir = Vector3.left;
        public Transform portCrankPivot;
        public EVAInteractable portCrankInteractable;
        public Renderer portCrankRenderer;
        public Renderer[] portTickRenderers;

        [Header("Starboard Wing (Wrench) — Real ISS_stationary.glb")]
        public Transform[] stbdPanels;
        public Transform[] stbdHinges;
        public Vector3 stbdOutwardDir = Vector3.right;
        public Transform stbdCrankPivot;
        public EVAInteractable stbdCrankInteractable;
        public Renderer stbdCrankRenderer;
        public Renderer[] stbdTickRenderers;

        [Header("Unfolding Tuning")]
        public float panelDeployedSpacing = 2.45f;
        public float maxUnfoldYawDeg = 86f;

        [Header("Materials")]
        public Material boltTodoMat;
        public Material boltCurrentMat;
        public Material boltDoneMat;

        private struct WingRigState
        {
            public Vector3 outwardDir;
            public Vector3 originWorld;
            public Vector3[] panelInitPos;
            public Quaternion[] panelInitRot;
            public Vector3[] panelCenterOffsetLocal;
            public float[] panelInitOutwardDist;

            public Vector3[] hingeInitPos;
            public Vector3[] hingeInitScale;
            public float[] hingeInitOutwardDist;

            public float smoothedDeploy;
            public float deployVelocity;
            public float smoothedCrankDeg;
            public Vector3 crankInitLocalPos;
            public bool crankPosCaptured;
            public int lastTurns;
            public float crankPressKick;
        }

        private WingRigState portRig;
        private WingRigState stbdRig;
        private bool capturedBasePos;

        public override bool HolderUsesTwistTool => true;

        private void Awake()
        {
            taskKind = EVATaskKind.SolarPanel;
            displayTitle = "Solar Wings Deploy";
            physicsTakeaway = "Teamwork in Orbit: Both Zarya solar wings must deploy symmetrically to keep the station balanced and powered.";
            CaptureBase();
        }

        private void CaptureBase()
        {
            if (capturedBasePos) return;
            CaptureWing(portPanels, portHinges, portOutwardDir, ref portRig);
            CaptureWing(stbdPanels, stbdHinges, stbdOutwardDir, ref stbdRig);
            capturedBasePos = true;
        }

        private static void CaptureWing(Transform[] panels, Transform[] hinges, Vector3 outDirRaw, ref WingRigState rig)
        {
            Vector3 outDir = outDirRaw.sqrMagnitude > 0.001f ? outDirRaw.normalized : Vector3.right;
            rig.outwardDir = outDir;

            if (panels != null && panels.Length > 0)
            {
                int n = panels.Length;
                rig.panelInitPos = new Vector3[n];
                rig.panelInitRot = new Quaternion[n];
                rig.panelCenterOffsetLocal = new Vector3[n];
                rig.panelInitOutwardDist = new float[n];
                rig.originWorld = GetTransformCenter(panels[0]);

                for (int i = 0; i < n; i++)
                {
                    Transform p = panels[i];
                    if (p == null) continue;
                    rig.panelInitPos[i] = p.position;
                    rig.panelInitRot[i] = p.rotation;
                    Vector3 centerW = GetTransformCenter(p);
                    rig.panelCenterOffsetLocal[i] = Quaternion.Inverse(p.rotation) * (centerW - p.position);
                    rig.panelInitOutwardDist[i] = Vector3.Dot(centerW - rig.originWorld, outDir);
                }
            }

            if (hinges != null && hinges.Length > 0)
            {
                int h = hinges.Length;
                rig.hingeInitPos = new Vector3[h];
                rig.hingeInitScale = new Vector3[h];
                rig.hingeInitOutwardDist = new float[h];

                for (int i = 0; i < h; i++)
                {
                    Transform hg = hinges[i];
                    if (hg == null) continue;
                    rig.hingeInitPos[i] = hg.position;
                    rig.hingeInitScale[i] = hg.localScale;
                    Vector3 centerW = GetTransformCenter(hg);
                    rig.hingeInitOutwardDist[i] = Vector3.Dot(centerW - rig.originWorld, outDir);
                }
            }
        }

        private static Vector3 GetTransformCenter(Transform t)
        {
            if (t == null) return Vector3.zero;
            var r = t.GetComponent<Renderer>();
            return r != null ? r.bounds.center : t.position;
        }

        public override void ResetTask(ref SpacewalkStatePacket state)
        {
            CaptureBase();
            IsCompleted = false;
            portRig.smoothedDeploy = 0f;
            portRig.deployVelocity = 0f;
            portRig.smoothedCrankDeg = 0f;
            portRig.lastTurns = 0;
            portRig.crankPressKick = 0f;
            stbdRig.smoothedDeploy = 0f;
            stbdRig.deployVelocity = 0f;
            stbdRig.smoothedCrankDeg = 0f;
            stbdRig.lastTurns = 0;
            stbdRig.crankPressKick = 0f;

            state.taskStability = 0f;    // combined 0..1 progress of both wings
            state.taskStep = 0;          // Port wing turns (Holder)
            state.taskSubProgress = 0;   // Starboard wing turns (Wrench)
            state.taskAuxA = 0f;         // Port wing 0..1
            state.taskAuxB = 0f;         // Starboard wing 0..1
        }

        public override TaskStepResult SimulateAuthoritative(
            float dt,
            ref SpacewalkStatePacket state,
            bool holderActive,
            bool wrenchAiming,
            int wrenchTwistDir,
            bool isTaskActive)
        {
            return SimulateAuthoritativeDual(dt, ref state, holderActive, false, 0, wrenchAiming, wrenchTwistDir, isTaskActive);
        }

        public override TaskStepResult SimulateAuthoritativeDual(
            float dt,
            ref SpacewalkStatePacket state,
            bool holderHolding,
            bool holderAimingTool,
            int holderTwistDir,
            bool wrenchAimingTool,
            int wrenchTwistDir,
            bool isTaskActive)
        {
            var res = new TaskStepResult();
            if (!isTaskActive || IsCompleted) return res;

            // Holder deploys Port wing (state.taskStep)
            if (holderAimingTool && holderTwistDir != 0 && state.taskStep < RequiredTurns)
            {
                state.taskStep++;
                state.clickSeq++;
                res.clickOccurred = true;
                res.pointsAwarded += 30;

                if (state.taskStep >= RequiredTurns)
                {
                    state.stepCompleteSeq++;
                    res.stepCompleted = true;
                    res.pointsAwarded += 100;
                }
            }

            // Wrench deploys Starboard wing (state.taskSubProgress)
            if (wrenchAimingTool && wrenchTwistDir != 0 && state.taskSubProgress < RequiredTurns)
            {
                state.taskSubProgress++;
                state.clickSeq++;
                res.clickOccurred = true;
                res.pointsAwarded += 30;

                if (state.taskSubProgress >= RequiredTurns)
                {
                    state.stepCompleteSeq++;
                    res.stepCompleted = true;
                    res.pointsAwarded += 100;
                }
            }

            state.taskAuxA = Mathf.Clamp01(state.taskStep / (float)RequiredTurns);
            state.taskAuxB = Mathf.Clamp01(state.taskSubProgress / (float)RequiredTurns);
            state.taskStability = 0.5f * (state.taskAuxA + state.taskAuxB);

            if (state.taskStep >= RequiredTurns && state.taskSubProgress >= RequiredTurns)
            {
                IsCompleted = true;
                res.taskCompleted = true;
                res.pointsAwarded += 250;
            }

            return res;
        }

        public override void ApplyVisuals(in SpacewalkStatePacket state, bool isTaskActive)
        {
            CaptureBase();
            float dt = Mathf.Min(0.05f, Time.deltaTime);

            bool done = (state.completedMask & (1 << (int)EVATaskKind.SolarPanel)) != 0;
            IsCompleted = done;

            int portTurns = done ? RequiredTurns : (isTaskActive ? state.taskStep : 0);
            int stbdTurns = done ? RequiredTurns : (isTaskActive ? state.taskSubProgress : 0);

            bool portDone = done || portTurns >= RequiredTurns;
            bool stbdDone = done || stbdTurns >= RequiredTurns;

            AnimateWing(dt, portPanels, portHinges, ref portRig, portTurns, portCrankPivot, portCrankInteractable, portCrankRenderer, portTickRenderers, isTaskActive, portDone);
            AnimateWing(dt, stbdPanels, stbdHinges, ref stbdRig, stbdTurns, stbdCrankPivot, stbdCrankInteractable, stbdCrankRenderer, stbdTickRenderers, isTaskActive, stbdDone);
        }

        private void AnimateWing(
            float dt,
            Transform[] panels,
            Transform[] hinges,
            ref WingRigState rig,
            int turns,
            Transform crankPivot,
            EVAInteractable crankInteractable,
            Renderer crankRenderer,
            Renderer[] tickRenderers,
            bool isTaskActive,
            bool wingDone)
        {
            float targetDeploy = wingDone ? 1f : Mathf.Clamp01(turns / (float)RequiredTurns);
            rig.smoothedDeploy = Mathf.SmoothDamp(rig.smoothedDeploy, targetDeploy, ref rig.deployVelocity, 0.36f, 3.2f, dt);

            if (panels != null && rig.panelInitPos != null)
            {
                for (int i = 0; i < panels.Length; i++)
                {
                    Transform p = panels[i];
                    if (p == null) continue;

                    float dirSign = (i % 2 == 0) ? 1f : -1f;
                    float yawDeg = dirSign * maxUnfoldYawDeg * rig.smoothedDeploy;
                    Quaternion newRot = Quaternion.AngleAxis(yawDeg, Vector3.up) * rig.panelInitRot[i];

                    float targetOutward = i * panelDeployedSpacing;
                    float extraShift = Mathf.Lerp(0f, Mathf.Max(0f, targetOutward - rig.panelInitOutwardDist[i]), rig.smoothedDeploy);

                    Vector3 origCenter = rig.panelInitPos[i] + rig.panelInitRot[i] * rig.panelCenterOffsetLocal[i];
                    Vector3 newCenter = origCenter + rig.outwardDir * extraShift;
                    Vector3 newPos = newCenter - newRot * rig.panelCenterOffsetLocal[i];

                    p.SetPositionAndRotation(newPos, newRot);
                }
            }

            if (hinges != null && rig.hingeInitPos != null)
            {
                for (int i = 0; i < hinges.Length; i++)
                {
                    Transform hg = hinges[i];
                    if (hg == null) continue;

                    float targetOutward = i * panelDeployedSpacing;
                    float extraShift = Mathf.Lerp(0f, Mathf.Max(0f, targetOutward - rig.hingeInitOutwardDist[i]), rig.smoothedDeploy);
                    hg.position = rig.hingeInitPos[i] + rig.outwardDir * extraShift;

                    Vector3 s = rig.hingeInitScale[i];
                    s.x = rig.hingeInitScale[i].x * Mathf.Lerp(1f, 1.85f, rig.smoothedDeploy);
                    hg.localScale = s;
                }
            }

            if (crankPivot != null)
            {
                if (!rig.crankPosCaptured)
                {
                    rig.crankInitLocalPos = crankPivot.localPosition;
                    rig.crankPosCaptured = true;
                }
                if (isTaskActive && !wingDone && turns != rig.lastTurns)
                {
                    rig.crankPressKick = 1f;
                }
                rig.lastTurns = turns;
                rig.crankPressKick = Mathf.MoveTowards(rig.crankPressKick, 0f, dt * 4.2f);

                float targetCrankDeg = -turns * 90f;
                rig.smoothedCrankDeg = Mathf.Lerp(rig.smoothedCrankDeg, targetCrankDeg, 1f - Mathf.Exp(-dt * 12f));
                float pressEnv = Mathf.Sin(rig.crankPressKick * Mathf.PI);
                crankPivot.localRotation = Quaternion.Euler(pressEnv * 4.5f, -pressEnv * 3.5f, rig.smoothedCrankDeg);
                crankPivot.localPosition = rig.crankInitLocalPos + new Vector3(0f, 0f, pressEnv * 0.022f);
            }

            if (crankInteractable != null)
            {
                crankInteractable.SetInteractable(isTaskActive && !wingDone);
            }

            if (crankRenderer != null)
            {
                if (wingDone && boltDoneMat != null) crankRenderer.sharedMaterial = boltDoneMat;
                else if (isTaskActive && boltCurrentMat != null) crankRenderer.sharedMaterial = boltCurrentMat;
                else if (boltTodoMat != null) crankRenderer.sharedMaterial = boltTodoMat;
            }

            if (tickRenderers != null)
            {
                int litCount = Mathf.RoundToInt(targetDeploy * tickRenderers.Length);
                for (int i = 0; i < tickRenderers.Length; i++)
                {
                    if (tickRenderers[i] == null) continue;
                    tickRenderers[i].sharedMaterial = i < litCount ? boltDoneMat : boltTodoMat;
                }
            }
        }

        public override Vector3 GetHolderTargetWorldPosition() =>
            portCrankInteractable != null ? portCrankInteractable.transform.position : transform.position;

        public override Vector3 GetToolTargetWorldPosition() =>
            stbdCrankInteractable != null ? stbdCrankInteractable.transform.position : transform.position;

        public override string GetHolderTargetId() => portCrankInteractable != null ? portCrankInteractable.interactableId : "solar_crank_port";
        public override string GetToolTargetId() => stbdCrankInteractable != null ? stbdCrankInteractable.interactableId : "solar_crank_stbd";

        public override string GetHolderObjective(in SpacewalkStatePacket state)
        {
            if (state.taskStep >= RequiredTurns)
                return "Your wing is open! Waiting for your partner's wing...";
            int pct = Mathf.RoundToInt(Mathf.Clamp01(state.taskStep / (float)RequiredTurns) * 100f);
            return $"Look at your solar crank and twist to open ({pct}%).";
        }

        public override string GetWrenchObjective(in SpacewalkStatePacket state)
        {
            if (state.taskSubProgress >= RequiredTurns)
                return "Your wing is open! Waiting for your partner's wing...";
            int pct = Mathf.RoundToInt(Mathf.Clamp01(state.taskSubProgress / (float)RequiredTurns) * 100f);
            return $"Look at your solar crank and twist to open ({pct}%).";
        }

        public override string GetProgressBadge(in SpacewalkStatePacket state)
        {
            int pct = Mathf.RoundToInt(Mathf.Clamp01(0.5f * ((state.taskStep + state.taskSubProgress) / (float)RequiredTurns)) * 100f);
            return $"Wings {pct}%";
        }

        public override string GetGaugeLabel() => SpacewalkLocalization.T("Wings", "Siivet");

        public override int GetRecommendedAITwistDirection(float currentStability) => 1;

        public override int GetRecommendedAIHolderTwistDirection(in SpacewalkStatePacket state)
        {
            return state.taskStep < RequiredTurns ? 1 : 0;
        }
    }
}
