using System.Collections.Generic;
using UnityEngine;

namespace Spacewalk
{
    /// <summary>
    /// Marks any exterior space station object as gaze-interactable for Spacewalk EVA controls.
    /// </summary>
    public class EVAInteractable : MonoBehaviour
    {
        private static readonly List<EVAInteractable> ActiveInstances = new List<EVAInteractable>();
        private static EVARole activeLocalRole = EVARole.None;

        public static EVARole ActiveLocalRole
        {
            get => activeLocalRole;
            set
            {
                if (activeLocalRole == value) return;
                activeLocalRole = value;
                for (int i = 0; i < ActiveInstances.Count; i++)
                {
                    if (ActiveInstances[i] != null)
                        ActiveInstances[i].SyncRoleAndActiveColliders();
                }
            }
        }

        public string interactableId = "";
        public EVAInteractKind interactKind = EVAInteractKind.HoldHandle;
        public EVARole allowedRole = EVARole.None; // None = any role can interact
        public string promptLabel = "INTERACT";
        [TextArea(2, 4)]
        public string scienceInfoText = "";
        public int iconIndex = 0; // 0=Hand, 1=Wrench, 2=Anchor, 3=Shield
        public float dwellDuration = 1.05f;
        public bool isInteractable = true;

        public bool IsAllowedForLocalRole =>
            allowedRole == EVARole.None || ActiveLocalRole == EVARole.None || allowedRole == ActiveLocalRole;

        public bool IsSelectableForLocalPlayer =>
            isInteractable && isActiveAndEnabled && IsAllowedForLocalRole;

        [Header("Gaze Safe Area")]
        [Tooltip("Minimum world-space spherical gaze radius for TwistTool screws, bolts, clamps, valves, and dials.")]
        public float twistSafeAreaRadius = 0.28f;

        [Header("Visual Feedback")]
        public Renderer highlightRenderer;
        public Color idleEmission = new Color(0.08f, 0.06f, 0.01f);
        public Color hoverEmission = new Color(0.45f, 0.32f, 0.04f);

        private MaterialPropertyBlock propBlock;
        private bool isHovered;
        private Collider[] cachedColliders;

        private void Awake()
        {
            if (interactKind == EVAInteractKind.HandrailAnchor)
            {
                dwellDuration = 1.05f;
            }
            else if (interactKind == EVAInteractKind.SciencePlacard)
            {
                dwellDuration = 0.95f;
            }
            else if (interactKind == EVAInteractKind.TwistTool)
            {
                EnsureTwistSafeAreaCollider();
            }

            cachedColliders = GetComponents<Collider>();

            if (interactKind == EVAInteractKind.TwistTool ||
                interactKind == EVAInteractKind.HandrailAnchor ||
                interactKind == EVAInteractKind.SciencePlacard)
            {
                var bridge = GetComponent<CardboardInteractiveBridge>();
                if (bridge == null) bridge = gameObject.AddComponent<CardboardInteractiveBridge>();
                bridge.BindEVAInteractable(this);
            }

            SyncRoleAndActiveColliders();
        }

        private void OnEnable()
        {
            if (!ActiveInstances.Contains(this)) ActiveInstances.Add(this);
            if (cachedColliders == null || cachedColliders.Length == 0)
            {
                cachedColliders = GetComponents<Collider>();
            }
            SyncRoleAndActiveColliders();
        }

        private void OnDisable()
        {
            ActiveInstances.Remove(this);
        }

        public void SetInteractable(bool value)
        {
            if (isInteractable == value) return;
            isInteractable = value;
            SyncRoleAndActiveColliders();
        }

        public void SyncRoleAndActiveColliders()
        {
            if (interactKind == EVAInteractKind.WhippleShield) return;
            if (cachedColliders == null || cachedColliders.Length == 0) return;

            bool shouldEnable = IsSelectableForLocalPlayer;
            for (int i = 0; i < cachedColliders.Length; i++)
            {
                var col = cachedColliders[i];
                if (col != null && col.enabled != shouldEnable)
                {
                    col.enabled = shouldEnable;
                }
            }

            if (!shouldEnable && isHovered)
            {
                SetHovered(false);
            }
        }

        /// <summary>
        /// Adds a generous world-space spherical safe-area collider around TwistTool fasteners/dials/cranks
        /// so head-tilt twisting stays locked without micro-jitter dropping gaze.
        /// </summary>
        private void EnsureTwistSafeAreaCollider()
        {
            if (twistSafeAreaRadius <= 0.01f) return;

            Vector3 s = transform.lossyScale;
            float maxScale = Mathf.Max(0.001f, Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));
            float requiredLocalRadius = twistSafeAreaRadius / maxScale;

            var existingSphere = GetComponent<SphereCollider>();
            if (existingSphere != null)
            {
                if (existingSphere.radius < requiredLocalRadius)
                {
                    existingSphere.radius = requiredLocalRadius;
                }
                return;
            }

            var safeSphere = gameObject.AddComponent<SphereCollider>();
            safeSphere.isTrigger = true;
            safeSphere.center = Vector3.zero;
            safeSphere.radius = requiredLocalRadius;
        }

        public void SetHovered(bool hovered)
        {
            if (isHovered == hovered) return;
            isHovered = hovered;
            ApplyEmission();
        }

        public void SetCustomEmission(Color emission)
        {
            idleEmission = emission;
            ApplyEmission();
        }

        private void ApplyEmission()
        {
            if (highlightRenderer == null) return;
            if (propBlock == null) propBlock = new MaterialPropertyBlock();
            highlightRenderer.GetPropertyBlock(propBlock);
            propBlock.SetColor("_EmissionColor", isHovered ? hoverEmission : idleEmission);
            highlightRenderer.SetPropertyBlock(propBlock);
        }
    }
}
