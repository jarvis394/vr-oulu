using System;
using UnityEngine;
using UnityEngine.UI;

namespace Spacewalk
{
    /// <summary>
    /// Oculus-styled World-Space VR button selectable via Cardboard/Frugal VR gaze dwell,
    /// Cardboard trigger / Space / mouse click, or Unity UI Button click.
    /// Features a smooth 300ms gaze highlight transition and full-button left-to-right dwell fill.
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public class VRGazeButton : MonoBehaviour
    {
        public Image backgroundImage;
        public Image dwellFillImage;
        public float dwellDuration = 1.00f;
        public float hoverTransitionDuration = 0.30f; // 300ms smooth highlight transition
        public bool interactable = true;
        public bool selected;
        public bool isHandUiButton;

        public Color idleColor = PixelFontFactory.OculusTileIdle;
        public Color hoverColor = PixelFontFactory.OculusTileHover;
        public Color selectedColor = PixelFontFactory.OculusTileActive;
        public Color disabledColor = PixelFontFactory.OculusTileDisabled;

        public Action onClick;

        private bool isHovered;
        private float dwellProgress;
        private BoxCollider boxCollider;

        private Color currentBgColor;
        private Color transitionStartColor;
        private Color targetBgColor;
        private float transitionElapsed = 1f;
        private bool colorInitialized;

        public bool IsHovered => isHovered;
        public float DwellProgress => dwellProgress;

        public void Configure(
            Image bg,
            Image dwellFill,
            Action clickHandler,
            float dwellSec = 1.00f,
            bool handUi = false,
            float colliderExtraPadding = 6f)
        {
            backgroundImage = bg;
            dwellFillImage = dwellFill;
            onClick = clickHandler;
            dwellDuration = dwellSec;
            isHandUiButton = handUi;

            var btn = GetComponent<Button>();
            if (btn != null)
            {
                btn.onClick.RemoveAllListeners();
                btn.enabled = false;
            }

            SyncCollider(colliderExtraPadding);
            var bridge = GetComponent<CardboardInteractiveBridge>();
            if (bridge == null) bridge = gameObject.AddComponent<CardboardInteractiveBridge>();
            bridge.BindButton(this, dwellDuration);

            colorInitialized = false;
            RefreshVisual(true);
        }

        public void SyncCollider(float extraPadding = 6f)
        {
            var rt = GetComponent<RectTransform>();
            if (rt == null) return;

            if (boxCollider == null) boxCollider = GetComponent<BoxCollider>();
            if (boxCollider == null) boxCollider = gameObject.AddComponent<BoxCollider>();

            Vector2 size = rt.rect.size;
            if (size.x < 1f || size.y < 1f) size = rt.sizeDelta;
            Vector2 pivotOffset = new Vector2((0.5f - rt.pivot.x) * size.x, (0.5f - rt.pivot.y) * size.y);

            boxCollider.isTrigger = true;
            boxCollider.center = new Vector3(pivotOffset.x, pivotOffset.y, 0f);
            boxCollider.size = new Vector3(size.x + extraPadding * 2f, size.y + extraPadding * 2f, 12f);
        }

        public void SetColors(Color idle, Color hover, Color active)
        {
            idleColor = idle;
            hoverColor = hover;
            selectedColor = active;
            RefreshVisual(true);
        }

        public void SetSelected(bool isSelected)
        {
            if (selected == isSelected && colorInitialized) return;
            selected = isSelected;
            RefreshVisual(false);
        }

        public void SetInteractable(bool canInteract)
        {
            interactable = canInteract;
            if (!interactable)
            {
                isHovered = false;
                dwellProgress = 0f;
            }
            if (boxCollider != null) boxCollider.enabled = interactable;
            RefreshVisual(false);
        }

        public void SetHovered(bool hovered)
        {
            bool nextHover = hovered && interactable;
            if (isHovered == nextHover && colorInitialized) return;
            isHovered = nextHover;
            if (!isHovered) dwellProgress = 0f;
            RefreshVisual(false);
        }

        private bool dwellLayoutInitialized;

        public void SetDwellProgress(float progress)
        {
            float clamped = interactable ? Mathf.Clamp01(progress) : 0f;
            bool shouldEnable = interactable && clamped > 0.005f;
            if (dwellLayoutInitialized &&
                Mathf.Abs(clamped - dwellProgress) < 0.001f &&
                (dwellFillImage == null || dwellFillImage.enabled == shouldEnable))
            {
                return;
            }
            dwellProgress = clamped;
            UpdateDwellFillVisual();
        }

        public void TriggerClick()
        {
            if (!interactable) return;
            dwellProgress = 0f;
            UpdateDwellFillVisual();
            onClick?.Invoke();
        }

        private void Update()
        {
            if (backgroundImage == null || !colorInitialized) return;

            if (transitionElapsed < hoverTransitionDuration)
            {
                transitionElapsed += Time.deltaTime;
                float u = hoverTransitionDuration > 0.001f ? Mathf.Clamp01(transitionElapsed / hoverTransitionDuration) : 1f;
                // Smooth cubic ease-out for silky Oculus highlight feel
                float ease = 1f - (1f - u) * (1f - u) * (1f - u);
                currentBgColor = Color.Lerp(transitionStartColor, targetBgColor, ease);
                backgroundImage.color = currentBgColor;
            }
        }

        private void OnEnable()
        {
            RefreshVisual(true);
        }

        private void OnDisable()
        {
            isHovered = false;
            dwellProgress = 0f;
            UpdateDwellFillVisual();
        }

        private Color ComputeTargetColor()
        {
            if (!interactable) return disabledColor;
            if (selected) return isHovered ? Color.Lerp(selectedColor, Color.white, 0.16f) : selectedColor;
            return isHovered ? hoverColor : idleColor;
        }

        private void RefreshVisual(bool immediate)
        {
            if (backgroundImage == null) return;

            Color nextTarget = ComputeTargetColor();
            if (immediate || !colorInitialized || !isActiveAndEnabled)
            {
                currentBgColor = nextTarget;
                transitionStartColor = nextTarget;
                targetBgColor = nextTarget;
                transitionElapsed = hoverTransitionDuration;
                colorInitialized = true;
                backgroundImage.color = currentBgColor;
            }
            else if (nextTarget != targetBgColor)
            {
                transitionStartColor = currentBgColor;
                targetBgColor = nextTarget;
                transitionElapsed = 0f;
            }

            UpdateDwellFillVisual();
        }

        private void UpdateDwellFillVisual()
        {
            if (dwellFillImage == null) return;
            bool shouldEnable = interactable && dwellProgress > 0.005f;
            if (dwellFillImage.type == Image.Type.Filled)
            {
                if (!dwellLayoutInitialized)
                {
                    var frt = dwellFillImage.rectTransform;
                    frt.anchorMin = Vector2.zero;
                    frt.anchorMax = Vector2.one;
                    frt.offsetMin = Vector2.zero;
                    frt.offsetMax = Vector2.zero;
                }
                if (Mathf.Abs(dwellFillImage.fillAmount - dwellProgress) > 0.001f)
                {
                    dwellFillImage.fillAmount = dwellProgress;
                }
            }
            else
            {
                var frt = dwellFillImage.rectTransform;
                if (!dwellLayoutInitialized)
                {
                    frt.anchorMin = Vector2.zero;
                    frt.offsetMin = Vector2.zero;
                    frt.offsetMax = Vector2.zero;
                }
                Vector2 nextMax = new Vector2(dwellProgress, 1f);
                if ((frt.anchorMax - nextMax).sqrMagnitude > 1e-6f)
                {
                    frt.anchorMax = nextMax;
                }
            }
            // Bright Oculus Blue sweep on slate buttons; crisp translucent white sweep on already-blue selected buttons
            Color targetColor = selected
                ? new Color(1f, 1f, 1f, 0.34f)
                : new Color(0.106f, 0.455f, 0.894f, 0.78f);
            if (dwellFillImage.color != targetColor)
            {
                dwellFillImage.color = targetColor;
            }
            if (dwellFillImage.enabled != shouldEnable)
            {
                dwellFillImage.enabled = shouldEnable;
            }
            dwellLayoutInitialized = true;
        }
    }
}
