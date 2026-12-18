using System;
using System.Collections;
using UnityEngine;

namespace Spacewalk
{
    /// <summary>
    /// Handles VR-safe movement between exterior station handrail anchors using either
    /// Tether-Glide (short smooth motion with dark visor comfort tunnel) or Fade-Snap (micro-fade teleport).
    /// </summary>
    public class HandrailNavigator : MonoBehaviour
    {
        [SerializeField] private Transform playerRigRoot;
        [SerializeField] private EVAHeadController headController;
        [SerializeField] private HandrailAnchor[] anchors;
        [SerializeField] private float glideDuration = 0.58f;
        [SerializeField] private float fadeDuration = 0.40f;
        [SerializeField] private float fadeHoldBlackDuration = 0.22f;

        private Coroutine moveCoroutine;
        private EVAComfortMode comfortMode = EVAComfortMode.FadeSnap;

        public int CurrentAnchorIndex { get; private set; }
        public bool IsTransitioning { get; private set; }
        public float ComfortTunnelAlpha { get; private set; }
        public float ScreenFadeAlpha { get; private set; }
        public HandrailAnchor[] Anchors => anchors;

        public event Action<int> OnAnchorReached;

        public void Configure(Transform rigRoot, EVAHeadController head, HandrailAnchor[] allAnchors)
        {
            playerRigRoot = rigRoot;
            headController = head;
            anchors = allAnchors;
        }

        public void SetComfortMode(EVAComfortMode mode)
        {
            comfortMode = mode;
        }

        public HandrailAnchor GetAnchor(int index)
        {
            if (anchors == null || anchors.Length == 0) return null;
            return anchors[Mathf.Clamp(index, 0, anchors.Length - 1)];
        }

        public void CancelTransition()
        {
            if (moveCoroutine != null)
            {
                StopCoroutine(moveCoroutine);
                moveCoroutine = null;
            }

            IsTransitioning = false;
            ComfortTunnelAlpha = 0f;
            ScreenFadeAlpha = 0f;
        }

        public void SnapImmediate(int anchorIndex, EVARole role)
        {
            CancelTransition();

            var anchor = GetAnchor(anchorIndex);
            if (anchor == null || playerRigRoot == null) return;

            CurrentAnchorIndex = anchor.anchorIndex;
            playerRigRoot.position = anchor.GetEyePosition(role);
            playerRigRoot.rotation = anchor.GetBaseFacingRotation(role);
            OnAnchorReached?.Invoke(CurrentAnchorIndex);
        }

        public void TravelToAnchor(int anchorIndex, EVARole role)
        {
            var target = GetAnchor(anchorIndex);
            if (target == null || playerRigRoot == null) return;
            if (IsTransitioning && anchorIndex == CurrentAnchorIndex) return;

            if (moveCoroutine != null) StopCoroutine(moveCoroutine);
            moveCoroutine = StartCoroutine(comfortMode == EVAComfortMode.FadeSnap
                ? FadeSnapRoutine(target, role)
                : TetherGlideRoutine(target, role));
        }

        public void RefreshAnchorVisuals(int missionHighlightAnchor)
        {
            if (anchors == null) return;
            for (int i = 0; i < anchors.Length; i++)
            {
                if (anchors[i] == null) continue;
                bool occupied = anchors[i].anchorIndex == CurrentAnchorIndex;
                bool highlight = anchors[i].anchorIndex == missionHighlightAnchor;
                anchors[i].SetOccupiedByLocal(occupied, highlight);
            }
        }

        private IEnumerator TetherGlideRoutine(HandrailAnchor target, EVARole role)
        {
            IsTransitioning = true;
            Vector3 startPos = playerRigRoot.position;
            Quaternion startRot = playerRigRoot.rotation;
            Vector3 endPos = target.GetEyePosition(role);
            Quaternion endRot = target.GetBaseFacingRotation(role);

            float elapsed = 0f;
            while (elapsed < glideDuration)
            {
                elapsed += Time.deltaTime;
                float u = Mathf.Clamp01(elapsed / glideDuration);
                float ease = u * u * (3f - 2f * u);

                // Arc gently along hull + tighten peripheral visor comfort tunnel during motion
                Vector3 pos = Vector3.Lerp(startPos, endPos, ease);
                pos += Vector3.up * (Mathf.Sin(u * Mathf.PI) * 0.28f);

                playerRigRoot.position = pos;
                playerRigRoot.rotation = Quaternion.Slerp(startRot, endRot, ease);
                ComfortTunnelAlpha = Mathf.Sin(u * Mathf.PI) * 0.85f;
                yield return null;
            }

            playerRigRoot.position = endPos;
            playerRigRoot.rotation = endRot;
            ComfortTunnelAlpha = 0f;
            CurrentAnchorIndex = target.anchorIndex;
            IsTransitioning = false;
            moveCoroutine = null;
            OnAnchorReached?.Invoke(CurrentAnchorIndex);
        }

        private IEnumerator FadeSnapRoutine(HandrailAnchor target, EVARole role)
        {
            IsTransitioning = true;
            float fadeDur = Mathf.Max(0.05f, fadeDuration);
            float t = 0f;
            while (t < fadeDur)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / fadeDur);
                ScreenFadeAlpha = u * u * (3f - 2f * u);
                yield return null;
            }
            ScreenFadeAlpha = 1f;

            playerRigRoot.position = target.GetEyePosition(role);
            playerRigRoot.rotation = target.GetBaseFacingRotation(role);
            CurrentAnchorIndex = target.anchorIndex;

            if (fadeHoldBlackDuration > 0f)
            {
                yield return new WaitForSeconds(fadeHoldBlackDuration);
            }

            t = 0f;
            while (t < fadeDur)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / fadeDur);
                ScreenFadeAlpha = 1f - (u * u * (3f - 2f * u));
                yield return null;
            }

            ScreenFadeAlpha = 0f;
            IsTransitioning = false;
            moveCoroutine = null;
            OnAnchorReached?.Invoke(CurrentAnchorIndex);
        }
    }
}
