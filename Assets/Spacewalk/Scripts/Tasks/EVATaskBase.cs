using UnityEngine;

namespace Spacewalk
{
    public struct TaskStepResult
    {
        public bool clickOccurred;
        public bool stepCompleted;
        public bool taskCompleted;
        public bool recoilTriggered;
        public int pointsAwarded;
    }

    /// <summary>
    /// Base class for each cooperative EVA workstation chore on the exterior hull.
    /// </summary>
    public abstract class EVATaskBase : MonoBehaviour
    {
        [Header("Station Metadata")]
        public EVATaskKind taskKind;
        public int anchorIndex;
        public string displayTitle = "EVA TASK";
        [TextArea(2, 4)]
        public string physicsTakeaway = "";

        public bool IsCompleted { get; protected set; }

        public abstract void ResetTask(ref SpacewalkStatePacket state);

        public abstract TaskStepResult SimulateAuthoritative(
            float dt,
            ref SpacewalkStatePacket state,
            bool holderActive,
            bool wrenchAiming,
            int wrenchTwistDir,
            bool isTaskActive);

        public abstract void ApplyVisuals(in SpacewalkStatePacket state, bool isTaskActive);

        public abstract Vector3 GetHolderTargetWorldPosition();
        public abstract Vector3 GetToolTargetWorldPosition();
        public abstract string GetHolderTargetId();
        public abstract string GetToolTargetId();

        public abstract string GetHolderObjective(in SpacewalkStatePacket state);
        public abstract string GetWrenchObjective(in SpacewalkStatePacket state);
        public abstract string GetProgressBadge(in SpacewalkStatePacket state);
        public abstract string GetGaugeLabel();

        public virtual bool HolderUsesTwistTool => false;

        public virtual TaskStepResult SimulateAuthoritativeDual(
            float dt,
            ref SpacewalkStatePacket state,
            bool holderHolding,
            bool holderAimingTool,
            int holderTwistDir,
            bool wrenchAimingTool,
            int wrenchTwistDir,
            bool isTaskActive)
        {
            return SimulateAuthoritative(dt, ref state, holderHolding, wrenchAimingTool, wrenchTwistDir, isTaskActive);
        }

        public virtual int GetRecommendedAITwistDirection(float currentStability)
        {
            return currentStability >= SpacewalkConstants.SteadyThreshold ? 1 : 0;
        }

        public virtual int GetRecommendedAIHolderTwistDirection(in SpacewalkStatePacket state)
        {
            return 0;
        }

        public virtual int GetRecommendedAIWrenchTwistDirection(in SpacewalkStatePacket state)
        {
            return GetRecommendedAITwistDirection(state.taskStability);
        }
    }
}
