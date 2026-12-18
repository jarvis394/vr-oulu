using System;
using UnityEngine;

namespace Spacewalk
{
    /// <summary>
    /// Spacewalk gaze + head-twist + dwell + look-down cover interactor.
    /// Prioritizes Oculus VRGazeButtons (VR Lobby, Left Hand Plane, Teleportation Menu)
    /// cleanly over 3D world interactables so Cardboard/Frugal VR selection feels crisp and reliable.
    /// </summary>
    public class EVAGazeInteractor : MonoBehaviour
    {
        public static EVAGazeInteractor Instance { get; private set; }
        public const float DefaultDwellStartDelay = 0.15f;

        [SerializeField] private EVAHeadController headController;
        [SerializeField] private float maxRayDistance = 24f;
        [SerializeField] private LayerMask interactMask = ~0;
        [SerializeField] private float coverPitchThresholdDeg = 46f; // Looking sharply down at gold shield
        [SerializeField] private float dwellStartDelay = DefaultDwellStartDelay; // 150ms grace period before selection progress starts filling

        private EVAInteractable currentTarget;
        private VRGazeButton currentButton;
        private float dwellTimer;
        private float buttonDwellTimer;
        private bool dwellFiredForCurrent;
        private bool buttonFiredForCurrent;
        private bool twistArmed = true;
        private float twistGraceTimer;
        private const float TwistGraceDuration = 0.28f;
        private float holdGraceTimer;
        private const float HoldGraceDuration = 0.14f;
        private CameraInteract cardboardCameraInteract;
        private bool searchedCardboardOnce;
        private Interactive lastCardboardSelected;
        private VRGazeButton lastCardboardSelectedBtn;

        private readonly RaycastHit[] uiHitBuffer = new RaycastHit[16];
        private readonly RaycastHit[] worldHitBuffer = new RaycastHit[16];

        public bool UsingCardboardInteractor => cardboardCameraInteract != null && cardboardCameraInteract.isActiveAndEnabled;
        public float DwellStartDelay => dwellStartDelay;

        public EVAInteractable CurrentTarget => currentButton != null ? null : currentTarget;
        public VRGazeButton CurrentVRButton => currentButton;
        public bool IsHoveringVRButton => currentButton != null;
        public bool IsHoveringHandUI => currentButton != null && currentButton.isHandUiButton;

        public float DwellProgress
        {
            get
            {
                if (UsingCardboardInteractor && CameraInteract.selected != null)
                {
                    if (currentButton != null && currentButton.interactable &&
                        CameraInteract.selected.gameObject == currentButton.gameObject)
                    {
                        return CameraInteract.CurrentDwellProgress;
                    }

                    if (currentTarget != null &&
                        CameraInteract.selected.gameObject == currentTarget.gameObject &&
                        (currentTarget.interactKind == EVAInteractKind.HandrailAnchor ||
                         currentTarget.interactKind == EVAInteractKind.SciencePlacard))
                    {
                        return CameraInteract.CurrentDwellProgress;
                    }
                }

                if (currentButton != null && currentButton.interactable && currentButton.dwellDuration > 0.01f)
                    return Mathf.Clamp01((buttonDwellTimer - dwellStartDelay) / currentButton.dwellDuration);

                if (currentTarget != null && currentTarget.dwellDuration > 0.01f)
                    return Mathf.Clamp01((dwellTimer - dwellStartDelay) / currentTarget.dwellDuration);

                return 0f;
            }
        }

        public bool IsHoldingHandle =>
            currentButton == null &&
            currentTarget != null && currentTarget.IsSelectableForLocalPlayer && currentTarget.interactKind == EVAInteractKind.HoldHandle;

        public bool IsAimingTool =>
            currentButton == null &&
            currentTarget != null && currentTarget.IsSelectableForLocalPlayer && currentTarget.interactKind == EVAInteractKind.TwistTool;

        public bool IsCoveredByShield
        {
            get
            {
                if (currentButton != null) return false;
                if (currentTarget != null && currentTarget.interactKind == EVAInteractKind.WhippleShield)
                    return true;
                return headController != null && headController.HeadPitch >= coverPitchThresholdDeg;
            }
        }

        public int TwistSequence { get; private set; }
        public int LastTwistDirection { get; private set; }

        public event Action<EVAInteractable, int> OnHeadTwistAction;     // +1 clockwise, -1 counter-clockwise
        public event Action<EVAInteractable> OnDwellOrTriggerActivated;

        public void Configure(EVAHeadController head)
        {
            headController = head;
        }

        private void Awake()
        {
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Start()
        {
            cardboardCameraInteract = FindAnyObjectByType<CameraInteract>();
            searchedCardboardOnce = true;
        }

        private void Update()
        {
            if (headController == null) return;
            if (!searchedCardboardOnce && cardboardCameraInteract == null)
            {
                cardboardCameraInteract = FindAnyObjectByType<CameraInteract>();
                searchedCardboardOnce = true;
            }

            UpdateVRButtonRaycast();
            UpdateWorldRaycast();
            if (!UsingCardboardInteractor)
            {
                UpdateHeadTwist();
            }
            UpdateDwellAndTrigger();
        }

        /// <summary>
        /// Called by CardboardInteractiveBridge when CameraInteract finishes a Twist gesture.
        /// </summary>
        public void TriggerCardboardTwist(EVAInteractable target)
        {
            if (target == null || !target.IsSelectableForLocalPlayer || headController == null) return;
            int dir = headController.HeadRollDeg >= 0f ? 1 : -1;
            TwistSequence++;
            LastTwistDirection = dir;
            if (target.interactKind == EVAInteractKind.TwistTool)
            {
                OnHeadTwistAction?.Invoke(target, dir);
            }
        }

        /// <summary>
        /// Called by CardboardInteractiveBridge when CameraInteract finishes a Dwell gesture on a world object.
        /// </summary>
        public void TriggerCardboardDwell(EVAInteractable target)
        {
            if (target == null || !target.IsSelectableForLocalPlayer) return;
            if (currentTarget == target)
            {
                dwellFiredForCurrent = true;
            }
            OnDwellOrTriggerActivated?.Invoke(target);
        }

        /// <summary>
        /// Called by CardboardInteractiveBridge when CameraInteract finishes a Dwell gesture on a VRGazeButton,
        /// keeping EVAGazeInteractor's blue fill state cleanly reset and avoiding residual fill after click.
        /// </summary>
        public void NotifyCardboardButtonClicked(VRGazeButton button)
        {
            if (button != null && currentButton == button)
            {
                buttonFiredForCurrent = true;
                buttonDwellTimer = 0f;
            }
        }

        private void UpdateVRButtonRaycast()
        {
            VRGazeButton bestBtn = null;

            // When CardboardInteract's CameraInteract is active, stay 100% locked to its selected VRGazeButton
            // so hover highlight, Oculus Blue fill, and circular progress never diverge from selection.
            if (UsingCardboardInteractor && CameraInteract.selected != null)
            {
                if (CameraInteract.selected != lastCardboardSelected)
                {
                    lastCardboardSelected = CameraInteract.selected;
                    lastCardboardSelectedBtn = lastCardboardSelected.GetComponent<VRGazeButton>();
                }
                if (lastCardboardSelectedBtn != null && lastCardboardSelectedBtn.isActiveAndEnabled)
                {
                    bestBtn = lastCardboardSelectedBtn;
                }
            }
            else if (lastCardboardSelected != null)
            {
                lastCardboardSelected = null;
                lastCardboardSelectedBtn = null;
            }

            if (bestBtn == null)
            {
                Ray ray = headController.GazeRay;
                float bestDist = float.MaxValue;

                // Tight raycast first so adjacent buttons on the Left Hand & VR Lobby never mis-select
                int hitCount = Physics.RaycastNonAlloc(ray, uiHitBuffer, 12f, interactMask, QueryTriggerInteraction.Collide);
                for (int i = 0; i < hitCount; i++)
                {
                    var col = uiHitBuffer[i].collider;
                    if (col == null) continue;
                    var btn = col.GetComponent<VRGazeButton>();
                    if (btn != null && btn.isActiveAndEnabled && uiHitBuffer[i].distance < bestDist)
                    {
                        bestDist = uiHitBuffer[i].distance;
                        bestBtn = btn;
                    }
                }
            }

            if (bestBtn != currentButton)
            {
                if (currentButton != null)
                {
                    currentButton.SetHovered(false);
                    currentButton.SetDwellProgress(0f);
                }

                currentButton = bestBtn;
                buttonDwellTimer = 0f;
                buttonFiredForCurrent = false;

                if (currentButton != null)
                {
                    currentButton.SetHovered(true);
                }
            }
            else if (currentButton != null && (!currentButton.isActiveAndEnabled || !currentButton.interactable))
            {
                currentButton.SetHovered(false);
                currentButton.SetDwellProgress(0f);
                buttonDwellTimer = 0f;
                buttonFiredForCurrent = false;
            }
        }

        private void UpdateWorldRaycast()
        {
            if (currentButton != null)
            {
                if (currentTarget != null)
                {
                    currentTarget.SetHovered(false);
                    currentTarget = null;
                }
                dwellTimer = 0f;
                dwellFiredForCurrent = false;
                return;
            }

            Ray ray = headController.GazeRay;
            EVAInteractable next = null;
            float bestDist = float.MaxValue;

            // Direct raycast first so aiming directly at a screw/clamp/dial always selects it cleanly
            int directCount = Physics.RaycastNonAlloc(ray, worldHitBuffer, maxRayDistance, interactMask, QueryTriggerInteraction.Collide);
            for (int i = 0; i < directCount; i++)
            {
                var col = worldHitBuffer[i].collider;
                if (col == null) continue;
                var found = col.GetComponentInParent<EVAInteractable>();
                if (found != null && found.IsSelectableForLocalPlayer && worldHitBuffer[i].distance < bestDist)
                {
                    bestDist = worldHitBuffer[i].distance;
                    next = found;
                }
            }

            // Forgiving SphereCast fallback for thin handrails & bolts on Cardboard VR, skipping ineligible roles
            if (next == null)
            {
                bestDist = float.MaxValue;
                int sphereCount = Physics.SphereCastNonAlloc(ray, 0.09f, worldHitBuffer, maxRayDistance, interactMask, QueryTriggerInteraction.Collide);
                for (int i = 0; i < sphereCount; i++)
                {
                    var col = worldHitBuffer[i].collider;
                    if (col == null) continue;
                    var found = col.GetComponentInParent<EVAInteractable>();
                    if (found != null && found.IsSelectableForLocalPlayer && worldHitBuffer[i].distance < bestDist)
                    {
                        bestDist = worldHitBuffer[i].distance;
                        next = found;
                    }
                }
            }

            // Hold TwistTool lock briefly during head-roll wobble so twisting bolts/dials doesn't drop mid-turn,
            // and give HoldHandle a short anti-jitter grace while tracking swinging objects in Cardboard VR.
            if (next == null &&
                currentTarget != null &&
                currentTarget.IsSelectableForLocalPlayer &&
                currentTarget.interactKind == EVAInteractKind.TwistTool &&
                twistGraceTimer < TwistGraceDuration)
            {
                twistGraceTimer += Time.deltaTime;
                next = currentTarget;
            }
            else if (next == null &&
                currentTarget != null &&
                currentTarget.IsSelectableForLocalPlayer &&
                currentTarget.interactKind == EVAInteractKind.HoldHandle &&
                holdGraceTimer < HoldGraceDuration)
            {
                holdGraceTimer += Time.deltaTime;
                next = currentTarget;
            }
            else if (next != null)
            {
                twistGraceTimer = 0f;
                holdGraceTimer = 0f;
            }

            if (next != currentTarget)
            {
                if (currentTarget != null) currentTarget.SetHovered(false);
                currentTarget = next;
                dwellTimer = 0f;
                dwellFiredForCurrent = false;
                twistGraceTimer = 0f;
                holdGraceTimer = 0f;
                if (currentTarget != null) currentTarget.SetHovered(true);
            }
        }

        private void UpdateHeadTwist()
        {
            float roll = headController.HeadRollDeg;

            if (Mathf.Abs(roll) < SpacewalkConstants.TwistResetDeg)
            {
                twistArmed = true;
            }

            if (twistArmed && Mathf.Abs(roll) >= SpacewalkConstants.TwistTriggerDeg)
            {
                int dir = roll > 0f ? 1 : -1;
                twistArmed = false;
                TwistSequence++;
                LastTwistDirection = dir;

                if (currentButton == null && currentTarget != null &&
                    currentTarget.IsSelectableForLocalPlayer &&
                    currentTarget.interactKind == EVAInteractKind.TwistTool)
                {
                    OnHeadTwistAction?.Invoke(currentTarget, dir);
                }
            }
        }

        private void UpdateDwellAndTrigger()
        {
            if (currentButton != null)
            {
                if (!currentButton.interactable) return;

                if (headController.TriggerPressedThisFrame)
                {
                    buttonFiredForCurrent = true;
                    buttonDwellTimer = 0f;
                    currentButton.TriggerClick();
                    return;
                }

                if (UsingCardboardInteractor)
                {
                    bool cardboardTracksButton = CameraInteract.selected != null &&
                                                 CameraInteract.selected.gameObject == currentButton.gameObject;
                    currentButton.SetDwellProgress(cardboardTracksButton ? CameraInteract.CurrentDwellProgress : 0f);
                    return;
                }

                if (!buttonFiredForCurrent && currentButton.dwellDuration > 0.01f)
                {
                    buttonDwellTimer += Time.deltaTime;
                    float activeElapsed = Mathf.Max(0f, buttonDwellTimer - dwellStartDelay);
                    currentButton.SetDwellProgress(activeElapsed / currentButton.dwellDuration);
                    if (activeElapsed >= currentButton.dwellDuration)
                    {
                        buttonFiredForCurrent = true;
                        currentButton.TriggerClick();
                    }
                }
                return;
            }

            if (currentTarget == null) return;

            bool supportsDwellOrTrigger =
                currentTarget.interactKind == EVAInteractKind.HandrailAnchor ||
                currentTarget.interactKind == EVAInteractKind.SciencePlacard;

            if (!supportsDwellOrTrigger) return;

            if (headController.TriggerPressedThisFrame)
            {
                dwellFiredForCurrent = true;
                dwellTimer = dwellStartDelay + currentTarget.dwellDuration;
                OnDwellOrTriggerActivated?.Invoke(currentTarget);
                return;
            }

            if (!UsingCardboardInteractor && !dwellFiredForCurrent)
            {
                dwellTimer += Time.deltaTime;
                if (dwellTimer >= dwellStartDelay + currentTarget.dwellDuration)
                {
                    dwellFiredForCurrent = true;
                    OnDwellOrTriggerActivated?.Invoke(currentTarget);
                }
            }
        }
    }
}
