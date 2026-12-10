using UnityEngine;

namespace Spacewalk
{
    /// <summary>
    /// Bridges Spacewalk's VRGazeButton and EVAInteractable objects with the course's
    /// CardboardInteract (CameraInteract / TriggerInteract) system so Twist Crosshair,
    /// Dwell Circle, and Press/Hold interactions work natively in Frugal VR.
    /// </summary>
    public class CardboardInteractiveBridge : Interactive
    {
        private VRGazeButton gazeButton;
        private EVAInteractable evaInteractable;
        private Collider[] cachedColliders;
        private bool managesColliderActiveState;

        public void BindButton(VRGazeButton button, float dwellSeconds)
        {
            gazeButton = button;
            evaInteractable = null;
            managesColliderActiveState = false;
            enabled = false;
            interactModeOverride = InteractMode.Dwell;
            // Include the grace delay so CameraInteract's LoadCircle and trigger fire
            // in exact lockstep with VRGazeButton's Oculus Blue left-to-right fill bar.
            float startDelay = ResolveDwellStartDelay();
            dwellTimerOverride = startDelay + Mathf.Max(0.25f, dwellSeconds);
            twistMultiplierOverride = 0f;
        }

        public void BindEVAInteractable(EVAInteractable target)
        {
            evaInteractable = target;
            gazeButton = null;
            cachedColliders = GetComponents<Collider>();

            if (target == null) return;

            if (target.interactKind == EVAInteractKind.TwistTool)
            {
                interactModeOverride = InteractMode.Twist;
                // CameraInteract triggers at +/-45 deg after multiplier => 2.0f triggers around +/-22.5 deg head roll
                twistMultiplierOverride = 2.0f;
                dwellTimerOverride = 0f;
                managesColliderActiveState = true;
            }
            else if (target.interactKind == EVAInteractKind.HandrailAnchor ||
                     target.interactKind == EVAInteractKind.SciencePlacard)
            {
                interactModeOverride = InteractMode.Dwell;
                float startDelay = ResolveDwellStartDelay();
                dwellTimerOverride = startDelay + Mathf.Max(0.40f, target.dwellDuration);
                twistMultiplierOverride = 0f;
                managesColliderActiveState = true;
            }

            SyncColliderState();
            enabled = managesColliderActiveState;
        }

        private static float ResolveDwellStartDelay()
        {
            var interactor = EVAGazeInteractor.Instance ?? FindAnyObjectByType<EVAGazeInteractor>();
            return interactor != null ? interactor.DwellStartDelay : EVAGazeInteractor.DefaultDwellStartDelay;
        }

        private void LateUpdate()
        {
            if (managesColliderActiveState)
            {
                SyncColliderState();
            }
        }

        private void SyncColliderState()
        {
            if (evaInteractable == null || cachedColliders == null || cachedColliders.Length == 0) return;
            bool shouldEnable = evaInteractable.isInteractable && evaInteractable.isActiveAndEnabled;
            for (int i = 0; i < cachedColliders.Length; i++)
            {
                var col = cachedColliders[i];
                if (col != null && col.enabled != shouldEnable)
                {
                    col.enabled = shouldEnable;
                }
            }
        }

        /// <summary>
        /// Invoked by CameraInteract / TriggerInteract via SendMessage("Interact").
        /// </summary>
        public new void Interact()
        {
            if (gazeButton != null)
            {
                if (gazeButton.interactable && gazeButton.isActiveAndEnabled)
                {
                    (EVAGazeInteractor.Instance ?? FindAnyObjectByType<EVAGazeInteractor>())?.NotifyCardboardButtonClicked(gazeButton);
                    gazeButton.TriggerClick();
                }
                return;
            }

            if (evaInteractable != null && evaInteractable.isInteractable && evaInteractable.isActiveAndEnabled)
            {
                var interactor = EVAGazeInteractor.Instance ?? FindAnyObjectByType<EVAGazeInteractor>();
                if (interactor == null) return;

                if (evaInteractable.interactKind == EVAInteractKind.TwistTool)
                {
                    interactor.TriggerCardboardTwist(evaInteractable);
                }
                else if (evaInteractable.interactKind == EVAInteractKind.HandrailAnchor ||
                         evaInteractable.interactKind == EVAInteractKind.SciencePlacard)
                {
                    interactor.TriggerCardboardDwell(evaInteractable);
                }
            }
        }
    }
}
