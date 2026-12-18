using UnityEngine;

namespace Spacewalk
{
    /// <summary>
    /// Pools and animates streaking micrometeoroid orbital debris clouds across the active workstation.
    /// </summary>
    public class DebrisStormManager : MonoBehaviour
    {
        [SerializeField] private Material debrisMaterial;
        [SerializeField] private int poolSize = 26;

        private struct RockItem
        {
            public Transform tr;
            public Vector3 velocity;
            public Vector3 spin;
            public float life;
            public bool active;
        }

        private RockItem[] pool;

        public void Configure(Material mat)
        {
            debrisMaterial = mat;
        }

        private void Awake()
        {
            BuildPool();
        }

        private void BuildPool()
        {
            if (pool != null) return;
            pool = new RockItem[poolSize];

            for (int i = 0; i < poolSize; i++)
            {
                GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                go.name = "OrbitalDebris_" + i;
                go.transform.SetParent(transform, false);
                var col = go.GetComponent<Collider>();
                if (col != null) Destroy(col);

                var rend = go.GetComponent<Renderer>();
                if (rend != null)
                {
                    if (debrisMaterial != null)
                    {
                        rend.sharedMaterial = debrisMaterial;
                    }
                    rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    rend.receiveShadows = false;
                    rend.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                }

                go.SetActive(false);
                pool[i] = new RockItem { tr = go.transform, active = false };
            }
        }

        public void SpawnWaveNear(Vector3 centerWorldPos, Vector3 rightAxis, Vector3 forwardAxis)
        {
            if (pool == null) BuildPool();

            for (int i = 0; i < pool.Length; i++)
            {
                Vector3 spawnPos = centerWorldPos
                                   - rightAxis * Random.Range(14f, 22f)
                                   + Vector3.up * Random.Range(-0.8f, 1.9f)
                                   + forwardAxis * Random.Range(-1.2f, 2.8f);

                Vector3 vel = rightAxis * Random.Range(26f, 38f)
                              + Vector3.up * Random.Range(-1.2f, 1.2f)
                              + forwardAxis * Random.Range(-1.8f, 1.8f);

                float scale = Random.Range(0.045f, 0.14f);
                pool[i].tr.position = spawnPos;
                pool[i].tr.localScale = new Vector3(scale * 1.4f, scale * 0.85f, scale);
                pool[i].velocity = vel;
                pool[i].spin = new Vector3(Random.Range(180f, 420f), Random.Range(120f, 360f), Random.Range(90f, 280f));
                pool[i].life = 1.45f + i * 0.015f;
                pool[i].active = true;
                pool[i].tr.gameObject.SetActive(true);
            }
        }

        private void Update()
        {
            if (pool == null) return;
            float dt = Time.deltaTime;
            for (int i = 0; i < pool.Length; i++)
            {
                if (!pool[i].active) continue;
                pool[i].life -= dt;
                pool[i].tr.position += pool[i].velocity * dt;
                pool[i].tr.Rotate(pool[i].spin * dt, Space.Self);

                if (pool[i].life <= 0f)
                {
                    pool[i].active = false;
                    pool[i].tr.gameObject.SetActive(false);
                }
            }
        }
    }
}
