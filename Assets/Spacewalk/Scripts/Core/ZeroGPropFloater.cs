using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Spacewalk
{
    /// <summary>
    /// Simulates smooth, authentic microgravity (0-G) floating, tumbling, cabin air-vent drift,
    /// soft elastic bounces off the ISS Cupola interior walls/windows, prop-to-prop collisions,
    /// and clear space for the viewer and VR menus.
    /// Players can also click/tap while looking at a floating prop to flick it in zero-G.
    /// </summary>
    public class ZeroGPropFloater : MonoBehaviour
    {
        private static readonly List<ZeroGPropFloater> ActiveProps = new List<ZeroGPropFloater>();

        [Header("Zero-G Motion")]
        public float propRadius = 0.14f;
        public float minSpeed = 0.025f;
        public float maxSpeed = 0.075f;
        public float tumbleSpeed = 9f;
        public float ventTurbulence = 0.012f;
        public float bounceRestitution = 0.85f;

        [Header("Optional Initial Motion")]
        public bool useInitialVelocity;
        public Vector3 initialLocalVelocity;

        // The group is centered on the viewer. Keep the middle clear for the
        // launcher, info board and forward window, even after a flick.
        private const float ClearHeight = 0.66f;
        private static readonly Vector3 HalfExtents = new Vector3(1.75f, 1.55f, 1.85f);
        private float side;

        private Vector3 localVelocity;
        private Vector3 angularVelocity;
        private float noiseSeed;
        private Transform lobbyRoot;

        private void OnEnable()
        {
            if (!ActiveProps.Contains(this)) ActiveProps.Add(this);
        }

        private void OnDisable()
        {
            ActiveProps.Remove(this);
        }

        private void Start()
        {
            lobbyRoot = transform.parent;
            side = Mathf.Sign(transform.localPosition.y);

            // Deterministic-ish varied seed per prop
            int hash = gameObject.name.GetHashCode() ^ GetEntityId().GetHashCode();
            var rng = new System.Random(hash);
            noiseSeed = (float)(rng.NextDouble() * 1000.0);

            if (useInitialVelocity && initialLocalVelocity.sqrMagnitude > 1e-6f)
            {
                localVelocity = initialLocalVelocity;
            }
            else
            {
                Vector3 dir = new Vector3(
                    (float)(rng.NextDouble() * 2.0 - 1.0),
                    (float)(rng.NextDouble() * 2.0 - 1.0),
                    (float)(rng.NextDouble() * 2.0 - 1.0)).normalized;
                if (dir.sqrMagnitude < 0.01f) dir = Vector3.up;

                float spd = Mathf.Lerp(minSpeed, maxSpeed, (float)rng.NextDouble());
                localVelocity = dir * spd;
            }

            angularVelocity = new Vector3(
                (float)(rng.NextDouble() * 2.0 - 1.0),
                (float)(rng.NextDouble() * 2.0 - 1.0),
                (float)(rng.NextDouble() * 2.0 - 1.0)) * tumbleSpeed;
        }

        private void Update()
        {
            if (lobbyRoot == null || !lobbyRoot.gameObject.activeInHierarchy) return;

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 0f) return;

            // Work in lobbyRoot local space so cabin geometry math stays exact regardless of world position
            Vector3 localPos = transform.localPosition;

            // 1. Subtle ISS cabin air-circulation fan turbulence
            float t = Time.time * 0.35f + noiseSeed;
            Vector3 airAccel = new Vector3(
                Mathf.PerlinNoise(t, 1.3f) - 0.5f,
                Mathf.PerlinNoise(2.7f, t) - 0.5f,
                Mathf.PerlinNoise(t, 4.9f) - 0.5f) * (ventTurbulence * 2f);
            localVelocity += airAccel * dt;

            // Keep speed within pleasant microgravity drift bounds
            float speed = localVelocity.magnitude;
            if (speed < minSpeed)
            {
                localVelocity = speed > 1e-4f ? localVelocity * (minSpeed / speed) : Vector3.right * minSpeed;
            }
            else if (speed > maxSpeed)
            {
                // Smoothly damp back toward natural drift after a player flick
                localVelocity = Vector3.Lerp(localVelocity, localVelocity.normalized * maxSpeed, dt * 1.4f);
            }

            // 2. Integrate position & zero-G tumble rotation
            localPos += localVelocity * dt;
            transform.Rotate(angularVelocity * dt, Space.Self);

            // 3. Lightweight sphere-sphere elastic collisions with other floating 0-G props
            for (int i = 0; i < ActiveProps.Count; i++)
            {
                ZeroGPropFloater other = ActiveProps[i];
                if (other == null || other == this || other.lobbyRoot != lobbyRoot) continue;
                Vector3 otherPos = other.transform.localPosition;
                Vector3 delta = localPos - otherPos;
                float minDist = propRadius + other.propRadius;
                float sqrDist = delta.sqrMagnitude;
                if (sqrDist < minDist * minDist && sqrDist > 1e-6f)
                {
                    float dist = Mathf.Sqrt(sqrDist);
                    Vector3 n = delta / dist;
                    float overlap = (minDist - dist) * 0.52f;
                    localPos += n * overlap;
                    if (Vector3.Dot(localVelocity, n) < 0f)
                    {
                        BounceOffNormal(n);
                    }
                }
            }

            Vector3 limits = HalfExtents - Vector3.one * propRadius;
            Vector3 min = -limits;
            if (side > 0) min.y = ClearHeight + propRadius;
            else limits.y = -ClearHeight - propRadius;
            Vector3 bounded = Vector3.Max(min, Vector3.Min(limits, localPos));
            Vector3 correction = bounded - localPos;
            if (correction.sqrMagnitude > 1e-10f) BounceOffNormal(correction.normalized);
            transform.localPosition = bounded;

            // 4. Optional interactive flick: clicking/tapping while looking at this prop nudges it away!
            CheckPlayerFlick();
        }

        private void BounceOffNormal(Vector3 inwardNormal)
        {
            float vn = Vector3.Dot(localVelocity, inwardNormal);
            if (vn < 0f)
            {
                localVelocity = (localVelocity - 2f * vn * inwardNormal) * bounceRestitution;
                // Add gentle tumble kick from glancing impact
                angularVelocity += Vector3.Cross(inwardNormal, localVelocity) * 18f;
                angularVelocity = Vector3.ClampMagnitude(angularVelocity, tumbleSpeed * 2.0f);
            }
        }

        private void CheckPlayerFlick()
        {
            bool pressed = false;
            if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame) pressed = true;
            if (!pressed && Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasPressedThisFrame) pressed = true;
            if (!pressed) return;

            Camera cam = Camera.main;
            if (cam == null) return;

            Ray ray = new Ray(cam.transform.position, cam.transform.forward);
            Vector3 toProp = transform.position - ray.origin;
            float along = Vector3.Dot(toProp, ray.direction);
            if (along < 0.25f || along > 4.5f) return;

            Vector3 closest = ray.origin + ray.direction * along;
            if (Vector3.Distance(closest, transform.position) <= propRadius + 0.18f)
            {
                Vector3 pushWorld = (ray.direction + Random.insideUnitSphere * 0.25f).normalized;
                Vector3 pushLocal = lobbyRoot.InverseTransformDirection(pushWorld);
                localVelocity = pushLocal * (maxSpeed * 2.3f);
                angularVelocity += Random.onUnitSphere * (tumbleSpeed * 2.0f);
            }
        }
    }
}
