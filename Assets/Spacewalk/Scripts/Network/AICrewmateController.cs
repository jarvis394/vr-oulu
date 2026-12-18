using UnityEngine;

namespace Spacewalk
{
    /// <summary>
    /// Deterministic AI astronaut crewmate filling whichever role (Holder or Wrench) is open.
    /// Supports all 4 EVA chores, Whipple shield cover during orbital debris warnings,
    /// and automatic handrail anchor repositioning to stay beside the human partner.
    /// </summary>
    public class AICrewmateController : MonoBehaviour
    {
        private float aiYaw;
        private float aiPitch = -6f;
        private float aiRoll;
        private float twistCooldown;
        private int twistSeq;

        public PlayerPosePacket EvaluateAI(
            EVARole aiRole,
            float dt,
            float missionTime,
            int activeAnchorIndex,
            EVATaskBase activeTask,
            Vector3 aiEyePos,
            Quaternion aiBaseRot,
            Vector3 aiShieldPos,
            bool debrisImminent,
            in SpacewalkStatePacket currentState)
        {
            Vector3 targetWorld = aiEyePos + (aiBaseRot * Vector3.forward) * 2f;
            bool isHolding = false;
            bool isAimingTool = false;
            bool isCovered = false;
            int twistDir = 0;
            string targetId = "";
            bool aiUsesTwist = activeTask != null && (aiRole == EVARole.Wrench || (aiRole == EVARole.Holder && activeTask.HolderUsesTwistTool));

            if (debrisImminent)
            {
                targetWorld = aiShieldPos;
                isCovered = true;
            }
            else if (activeTask != null)
            {
                if (aiRole == EVARole.Holder)
                {
                    targetWorld = activeTask.GetHolderTargetWorldPosition();
                    isHolding = !activeTask.HolderUsesTwistTool;
                    isAimingTool = activeTask.HolderUsesTwistTool;
                    targetId = activeTask.GetHolderTargetId();
                }
                else if (aiRole == EVARole.Wrench)
                {
                    targetWorld = activeTask.GetToolTargetWorldPosition();
                    isAimingTool = true;
                    targetId = activeTask.GetToolTargetId();
                }
            }

            // Smooth natural head rotation toward target (in anchor-local space to match AstronautAvatar.headPivot)
            Vector3 worldDir = targetWorld - aiEyePos;
            if (worldDir.sqrMagnitude > 0.0001f)
            {
                Vector3 localDir = (Quaternion.Inverse(aiBaseRot) * worldDir).normalized;
                float wantYaw = Mathf.Atan2(localDir.x, localDir.z) * Mathf.Rad2Deg;
                float wantPitch = -Mathf.Asin(Mathf.Clamp(localDir.y, -1f, 1f)) * Mathf.Rad2Deg;

                wantYaw += Mathf.Sin(missionTime * 1.7f) * 1.4f;
                wantPitch += Mathf.Sin(missionTime * 2.3f) * 1.0f;

                float k = 1f - Mathf.Exp(-dt * 5.5f);
                aiYaw = Mathf.LerpAngle(aiYaw, wantYaw, k);
                aiPitch = Mathf.Lerp(aiPitch, wantPitch, k);
            }

            // Determine head twist pulses when AI operates a TwistTool (Wrench, or Holder on dual-wing Solar Deploy)
            float rollTarget = 0f;
            twistCooldown = Mathf.Max(0f, twistCooldown - dt);

            if (aiUsesTwist && !debrisImminent && activeTask != null && !activeTask.IsCompleted)
            {
                int desiredTwist = aiRole == EVARole.Holder
                    ? activeTask.GetRecommendedAIHolderTwistDirection(in currentState)
                    : activeTask.GetRecommendedAIWrenchTwistDirection(in currentState);
                if (desiredTwist != 0)
                {
                    rollTarget = desiredTwist * 32f * Mathf.Max(0f, Mathf.Sin(missionTime * Mathf.PI * 1.6f));
                    if (twistCooldown <= 0f)
                    {
                        twistCooldown = 1.05f;
                        twistSeq++;
                        twistDir = desiredTwist;
                    }
                }
            }

            aiRoll = Mathf.Lerp(aiRoll, rollTarget, 1f - Mathf.Exp(-dt * 9f));

            return new PlayerPosePacket
            {
                role = (int)aiRole,
                anchorIndex = activeAnchorIndex,
                yaw = aiYaw,
                pitch = aiPitch,
                roll = aiRoll,
                isHolding = isHolding ? 1 : 0,
                isAimingTool = isAimingTool ? 1 : 0,
                isCovered = isCovered ? 1 : 0,
                twistSeq = twistSeq,
                twistDir = twistDir,
                targetId = targetId
            };
        }

        public void ResetAI()
        {
            aiYaw = 0f;
            aiPitch = -6f;
            aiRoll = 0f;
            twistCooldown = 0.7f;
            twistSeq = 0;
        }
    }
}
