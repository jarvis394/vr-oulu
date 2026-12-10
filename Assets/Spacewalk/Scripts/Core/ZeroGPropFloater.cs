using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Spacewalk
{
    /// <summary>
    /// Simulates smooth, authentic microgravity (0-G) floating, tumbling, cabin air-vent drift,
    /// soft elastic bounces off the ISS Cupola interior walls/windows, prop-to-prop collisions,
    /// and a comfort keep-out bubble around the player's head and VR UI menus.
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

        [Header("Cabin Containment (Local Space of Lobby Root)")]
        public float cylinderRadius = 1.48f;
        public float cupolaFrontRadius = 0.86f;
        public float cupolaStartZ = 1.45f;
        public float minZ = -2.15f;
        public float maxZ = 2.28f;
        public float minY = -1.12f;
        public float maxY = 1.38f;

        [Header("Player & UI Comfort Keep-Out Zones (Local Space)")]
        public Vector3 playerHeadLocalPos = new Vector3(0f, 0f, -0.45f);
        public float playerKeepOutRadius = 0.56f;
        public Vector3 leftUiLocalPos = new Vector3(-1.32f, 0.02f, 1.18f);
        public Vector3 rightUiLocalPos = new Vector3(1.32f, 0.02f, 1.18f);
        public float uiKeepOutRadius = 0.48f;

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
            // Walk up to SpacecraftLobbyInterior if nested inside a container
            Transform cur = transform.parent;
            while (cur != null)
            {
                if (cur.name == "SpacecraftLobbyInterior")
                {
                    lobbyRoot = cur;
                    break;
                }
                cur = cur.parent;
            }

            // Deterministic-ish varied seed per prop
            int hash = gameObject.name.GetHashCode() ^ GetEntityId().GetHashCode();
            var rng = new System.Random(hash);
            noiseSeed = (float)(rng.NextDouble() * 1000.0);

            Vector3 dir = new Vector3(
                (float)(rng.NextDouble() * 2.0 - 1.0),
                (float)(rng.NextDouble() * 2.0 - 1.0),
                (float)(rng.NextDouble() * 2.0 - 1.0)).normalized;
            if (dir.sqrMagnitude < 0.01f) dir = Vector3.up;

            float spd = Mathf.Lerp(minSpeed, maxSpeed, (float)rng.NextDouble());
            localVelocity = dir * spd;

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
            Vector3 localPos = lobbyRoot.InverseTransformPoint(transform.position);

            // 1. Subtle ISS cabin air-circulation fan turbulence
            float t = Time.time * 0.35f + noiseSeed;
            Vector3 airAccel = new Vector3(
                Mathf.PerlinNoise(t, 1.3f) - 0.5f,
                Mathf.PerlinNoise(2.7f, t) - 0.5f,
                Mathf.PerlinNoise(t, 4.9f) - 0.5f) * (ventTurbulence * 2f);
            localVelocity += airAccel * dt;

            // Keep speed within pleasant microgravity drift bounds
            float speed = localVelocity.magnitude;
            if (speed < minSpeed && speed > 1e-4f)
            {
                localVelocity = localVelocity * (minSpeed / speed);
            }
            else if (speed > maxSpeed * 2.6f)
            {
                // Smoothly damp back toward natural drift after a player flick
                localVelocity = Vector3.Lerp(localVelocity, localVelocity.normalized * maxSpeed, dt * 1.4f);
            }

            // 2. Integrate position & zero-G tumble rotation
            localPos += localVelocity * dt;
            transform.Rotate(angularVelocity * dt, Space.Self);

            // 3. Soft elastic containment inside the tapered Cupola + rear cylinder cabin
            float allowedR = cylinderRadius - propRadius;
            if (localPos.z > cupolaStartZ)
            {
                float frac = Mathf.Clamp01((localPos.z - cupolaStartZ) / Mathf.Max(0.01f, maxZ - cupolaStartZ));
                allowedR = Mathf.Lerp(cylinderRadius, cupolaFrontRadius, frac) - propRadius;
            }

            Vector2 xy = new Vector2(localPos.x, localPos.y);
            float radialDist = xy.magnitude;
            if (radialDist > allowedR && radialDist > 1e-4f)
            {
                Vector2 n2 = xy / radialDist;
                localPos.x = n2.x * allowedR;
                localPos.y = n2.y * allowedR;
                Vector3 inwardNormal = new Vector3(-n2.x, -n2.y, 0f);
                BounceOffNormal(inwardNormal);
            }

            if (localPos.y < minY + propRadius)
            {
                localPos.y = minY + propRadius;
                BounceOffNormal(Vector3.up);
            }
            else if (localPos.y > maxY - propRadius)
            {
                localPos.y = maxY - propRadius;
                BounceOffNormal(Vector3.down);
            }

            if (localPos.z < minZ + propRadius)
            {
                localPos.z = minZ + propRadius;
                BounceOffNormal(Vector3.forward);
            }
            else if (localPos.z > maxZ - propRadius)
            {
                localPos.z = maxZ - propRadius;
                BounceOffNormal(Vector3.back);
            }

            // 4. Gently deflect away from the player's head and the left/right VR UI mounts
            DeflectFromSphere(ref localPos, playerHeadLocalPos, playerKeepOutRadius + propRadius);
            DeflectFromSphere(ref localPos, leftUiLocalPos, uiKeepOutRadius + propRadius);
            DeflectFromSphere(ref localPos, rightUiLocalPos, uiKeepOutRadius + propRadius);

            // 5. Lightweight sphere-sphere elastic collisions with other floating 0-G props
            for (int i = 0; i < ActiveProps.Count; i++)
            {
                ZeroGPropFloater other = ActiveProps[i];
                if (other == null || other == this || other.lobbyRoot != lobbyRoot) continue;
                Vector3 otherPos = lobbyRoot.InverseTransformPoint(other.transform.position);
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

            transform.position = lobbyRoot.TransformPoint(localPos);

            // 6. Optional interactive flick: clicking/tapping while looking at this prop nudges it away!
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

        private void DeflectFromSphere(ref Vector3 pos, Vector3 center, float radius)
        {
            Vector3 delta = pos - center;
            float sqr = delta.sqrMagnitude;
            if (sqr < radius * radius && sqr > 1e-6f)
            {
                float d = Mathf.Sqrt(sqr);
                Vector3 n = delta / d;
                pos = center + n * radius;
                BounceOffNormal(n);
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
