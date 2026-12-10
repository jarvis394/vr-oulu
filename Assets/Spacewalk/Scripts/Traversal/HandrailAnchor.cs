using UnityEngine;

namespace Spacewalk
{
    /// <summary>
    /// Exterior handrail snap point with dual astronaut foot restraints and personal Whipple debris shields.
    /// </summary>
    public class HandrailAnchor : MonoBehaviour
    {
        public int anchorIndex;
        public string stationName = "TRUSS ANCHOR";
        public bool isScenicLookout;

        [Header("Foot Restraint Eye Positions")]
        public Transform holderEyeSlot;
        public Transform wrenchEyeSlot;
        public Transform spectatorCameraSlot;

        [Header("Personal Whipple Shields (Look Down to Cover)")]
        public Transform holderShieldTransform;
        public Transform wrenchShieldTransform;

        [Header("Anchor Selection")]
        public EVAInteractable snapInteractable;
        public Renderer beaconRingRenderer;
        public Material idleBeaconMat;
        public Material activeBeaconMat;

        public Vector3 GetEyePosition(EVARole role)
        {
            if (role == EVARole.Holder && holderEyeSlot != null) return holderEyeSlot.position;
            if (role == EVARole.Wrench && wrenchEyeSlot != null) return wrenchEyeSlot.position;
            return holderEyeSlot != null ? holderEyeSlot.position : transform.position + Vector3.up * 1.5f;
        }

        public Quaternion GetBaseFacingRotation(EVARole role)
        {
            if (role == EVARole.Holder && holderEyeSlot != null) return holderEyeSlot.rotation;
            if (role == EVARole.Wrench && wrenchEyeSlot != null) return wrenchEyeSlot.rotation;
            return transform.rotation;
        }

        public Vector3 GetShieldPosition(EVARole role)
        {
            if (role == EVARole.Holder && holderShieldTransform != null) return holderShieldTransform.position;
            if (role == EVARole.Wrench && wrenchShieldTransform != null) return wrenchShieldTransform.position;
            return GetEyePosition(role) + Vector3.down * 1.1f + transform.forward * 0.45f;
        }

        public void SetOccupiedByLocal(bool occupied, bool isMissionTarget)
        {
            if (snapInteractable != null)
            {
                // Don't allow snapping to the anchor you are already locked into
                snapInteractable.isInteractable = !occupied;
            }
            if (beaconRingRenderer != null)
            {
                beaconRingRenderer.enabled = !occupied;
                if (isMissionTarget && activeBeaconMat != null)
                    beaconRingRenderer.sharedMaterial = activeBeaconMat;
                else if (idleBeaconMat != null)
                    beaconRingRenderer.sharedMaterial = idleBeaconMat;
            }
        }
    }
}
