using UnityEngine;

namespace Spacewalk
{
    /// <summary>
    /// Marks any exterior space station object as gaze-interactable for Spacewalk EVA controls.
    /// </summary>
    public class EVAInteractable : MonoBehaviour
    {
        public string interactableId = "";
        public EVAInteractKind interactKind = EVAInteractKind.HoldHandle;
        public EVARole allowedRole = EVARole.None; // None = any role can interact
        public string promptLabel = "INTERACT";
        [TextArea(2, 4)]
        public string scienceInfoText = "";
        public int iconIndex = 0; // 0=Hand, 1=Wrench, 2=Anchor, 3=Shield
        public float dwellDuration = 1.05f;
        public bool isInteractable = true;

        [Header("Visual Feedback")]
        public Renderer highlightRenderer;
        public Color idleEmission = new Color(0.08f, 0.06f, 0.01f);
        public Color hoverEmission = new Color(0.45f, 0.32f, 0.04f);

        private MaterialPropertyBlock propBlock;
        private bool isHovered;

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

            if (interactKind == EVAInteractKind.TwistTool ||
                interactKind == EVAInteractKind.HandrailAnchor ||
                interactKind == EVAInteractKind.SciencePlacard)
            {
                var bridge = GetComponent<CardboardInteractiveBridge>();
                if (bridge == null) bridge = gameObject.AddComponent<CardboardInteractiveBridge>();
                bridge.BindEVAInteractable(this);
            }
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
