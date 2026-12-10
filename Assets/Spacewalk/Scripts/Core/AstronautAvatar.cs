using UnityEngine;

namespace Spacewalk
{
    /// <summary>
    /// Full PBR Astronaut partner avatar (using astronaut_3d_model.obj) with animated gaze indicator.
    /// </summary>
    public class AstronautAvatar : MonoBehaviour
    {
        public EVARole assignedRole = EVARole.Holder;
        public Transform headPivot;
        public GameObject gazeBeamObject;
        public GameObject gazeDotObject;

        private Vector3 targetPos;
        private Quaternion targetBaseRot;
        private Quaternion targetHeadLocalRot = Quaternion.identity;
        private bool initialized;

        public void SetPose(Vector3 worldEyePos, Quaternion anchorBaseRot, float yawDeg, float pitchDeg, float rollDeg, bool showGazeBeam)
        {
            if (!gameObject.activeSelf) gameObject.SetActive(true);

            targetPos = worldEyePos;
            targetBaseRot = anchorBaseRot;
            targetHeadLocalRot = Quaternion.Euler(pitchDeg, yawDeg, -rollDeg);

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

        public void Hide()
        {
            if (gameObject.activeSelf) gameObject.SetActive(false);
            initialized = false;
        }

        private void Update()
        {
            if (!initialized) return;
            float k = 1f - Mathf.Exp(-Time.deltaTime * 10f);
            transform.position = Vector3.Lerp(transform.position, targetPos, k);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetBaseRot, k);
            if (headPivot != null)
            {
                headPivot.localRotation = Quaternion.Slerp(headPivot.localRotation, targetHeadLocalRot, 1f - Mathf.Exp(-Time.deltaTime * 14f));
            }
        }
    }
}
