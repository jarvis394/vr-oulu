using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public enum InteractMode
{
    None = 0,
    Dwell,
    Twist,
    Press, //added
    Hold //added
}

public class CameraInteract : MonoBehaviour
{
    [SerializeField] InteractMode defaultInteractionMode = InteractMode.Twist;
    [SerializeField] float defaultDwellTimer = 1.5f;
    [SerializeField] float defaultTwistMultiplier = 6f;
    [SerializeField] float maxInteractDistance = 30f;
    [SerializeField] float twistSafeCastRadius = 0.085f;
    [SerializeField] float twistGraceDuration = 0.28f;
    [SerializeField] float playerHeight = 1.7f;
    [SerializeField] LayerMask interactLayer = ~0;
    [SerializeField] GameObject dwellCircle;
    [SerializeField] GameObject twistCrosshair;
    [SerializeField] GameObject reticle;
    [SerializeField] Material otherCrosshair;
    [SerializeField] Transform player;
    static CameraInteract instance;
    public static Interactive selected = null;
    static RaycastHit hit;
    readonly RaycastHit[] castHits = new RaycastHit[16];
    InteractMode lastMode = InteractMode.Twist;
    public static float dwellTimer = 1.5f;
    public static float twistMultiplier = 6f;
    public static float CurrentDwellProgress { get; private set; }
    float timer = 0;
    float startAngle = 0;
    int twistVisual = 0;
    bool rollReset = true;
    float twistLostTimer = 0f;

    public static RaycastHit GetLatestHit() { return hit; }
    public static Transform GetPlayerTransform()
    {
        return instance.player ? instance.player : Camera.main.transform.parent;
    }
    public static float GetPlayerHeight() {  return instance.playerHeight; }

    private void Start()
    {
        instance = this;
    }

    void Update()
    {
        Interactive hitInteractive = null;
        float bestDist = float.MaxValue;
        int directHits = Physics.RaycastNonAlloc(transform.position, transform.forward, castHits, maxInteractDistance, interactLayer, QueryTriggerInteraction.Collide);
        for (int i = 0; i < directHits; i++)
        {
            var col = castHits[i].collider;
            if (col == null) continue;
            var candidate = col.GetComponent<Interactive>();
            if (candidate != null && candidate.gameObject.activeInHierarchy && castHits[i].distance < bestDist)
            {
                bestDist = castHits[i].distance;
                hit = castHits[i];
                hitInteractive = candidate;
            }
        }

        // Forgiving SphereCast fallback for Twist targets (screws, bolts, valves, dials) so head-tilt wobble doesn't miss
        if (hitInteractive == null && twistSafeCastRadius > 0.001f)
        {
            bestDist = float.MaxValue;
            int sphereHits = Physics.SphereCastNonAlloc(transform.position, twistSafeCastRadius, transform.forward, castHits, maxInteractDistance, interactLayer, QueryTriggerInteraction.Collide);
            for (int i = 0; i < sphereHits; i++)
            {
                var col = castHits[i].collider;
                if (col == null) continue;
                var candidate = col.GetComponent<Interactive>();
                if (candidate != null && candidate.gameObject.activeInHierarchy &&
                    (candidate.interactModeOverride == InteractMode.Twist ||
                     (candidate.interactModeOverride == InteractMode.None && defaultInteractionMode == InteractMode.Twist)) &&
                    castHits[i].distance < bestDist)
                {
                    bestDist = castHits[i].distance;
                    hit = castHits[i];
                    hitInteractive = candidate;
                }
            }
        }

        if (hitInteractive != null)
        {
            twistLostTimer = 0f;
            if (!selected || hitInteractive.gameObject != selected.gameObject)
            {
                selected = hitInteractive;
                lastMode = selected.interactModeOverride;
                dwellTimer = selected.dwellTimerOverride;
                twistMultiplier = selected.twistMultiplierOverride;
                if(lastMode == InteractMode.None)
                    lastMode = defaultInteractionMode;
                if(dwellTimer <= 0)
                    dwellTimer = defaultDwellTimer;
                if(twistMultiplier <= 0)
                    twistMultiplier = defaultTwistMultiplier;
                timer = Time.time;
                startAngle = transform.rotation.eulerAngles.z > 180 ? transform.rotation.eulerAngles.z - 360 : transform.rotation.eulerAngles.z;
            }
        }
        else if (selected)
        {
            // Keep Twist targets locked briefly during head-roll wobble so mid-twist gestures don't reset
            if (lastMode == InteractMode.Twist && selected.isActiveAndEnabled && twistLostTimer < twistGraceDuration)
            {
                twistLostTimer += Time.deltaTime;
            }
            else
            {
                selected = null;
                twistLostTimer = 0f;
            }
        }

        reticle.SetActive(selected && lastMode == InteractMode.Dwell);

        dwellCircle.SetActive(selected && lastMode == InteractMode.Dwell && Time.time - timer < dwellTimer);
        if(selected && lastMode == InteractMode.Dwell)
        {
            if(Time.time-timer > dwellTimer && timer > 0)
            {
                CurrentDwellProgress = 0f;
                selected.SendMessage("Interact");
                timer = 0;
            }
            else if (timer > 0 && dwellTimer > 0.01f)
            {
                float delay = Mathf.Min(0.15f, dwellTimer * 0.25f);
                float fillSpan = Mathf.Max(0.05f, dwellTimer - delay);
                CurrentDwellProgress = Mathf.Clamp01((Time.time - timer - delay) / fillSpan);
            }
            else
            {
                CurrentDwellProgress = 0f;
            }
            dwellCircle.GetComponent<Renderer>().sharedMaterial.SetFloat("_Cutoff", Mathf.Clamp(1.15f - (Time.time - timer) / dwellTimer * 1.15f, 0.0f, 1.0f));
        }
        else
        {
            CurrentDwellProgress = 0f;
        }

        dwellCircle.GetComponent<Renderer>().sharedMaterial.SetTextureOffset("_MainTex", Vector2.up * 0.27f);
        dwellCircle.GetComponent<Renderer>().sharedMaterial.SetTextureScale("_MainTex", Vector2.one);

        twistCrosshair.SetActive(selected && lastMode == InteractMode.Twist && twistVisual == 0);
        if(lastMode == InteractMode.Twist)
        {
            Quaternion straightRot = Quaternion.LookRotation(transform.forward, Vector3.left);
            Vector3 crosshairEuler = new Vector3(0, -90, 90);
            crosshairEuler.x = transform.rotation.eulerAngles.z;
            crosshairEuler.x = crosshairEuler.x > 180 ? crosshairEuler.x-360 : crosshairEuler.x;
            float angdiff = (crosshairEuler.x-startAngle)*twistMultiplier;
            crosshairEuler.x = Mathf.Clamp(angdiff, -45f, 45f);

            otherCrosshair.color = rollReset ? Color.green : Color.red;

            if(angdiff < 0 && selected)
            {
                dwellCircle.GetComponent<Renderer>().sharedMaterial.SetTextureOffset("_MainTex", Vector2.up * 0.72f);
                dwellCircle.GetComponent<Renderer>().sharedMaterial.SetTextureScale("_MainTex", new Vector2(1, -1));
            }

            if (Mathf.Abs(angdiff) > 5f && selected)
            {
                dwellCircle.SetActive(twistVisual == 1 && rollReset);
                dwellCircle.GetComponent<Renderer>().sharedMaterial.SetFloat("_Cutoff", 1f - (Mathf.Abs(angdiff)-5) / 40f);
            }

            twistCrosshair.transform.GetChild(0).localRotation = Quaternion.Euler(crosshairEuler);
            if ((angdiff <= -45f || angdiff >= 45f) && rollReset && selected)
            {
                selected.SendMessage("Interact");
                timer = 0;
                rollReset = false;
            }
            if (angdiff > -30f && angdiff < 30f)
                rollReset = true;
        }
    }
}
