#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Spacewalk.Editor
{
    internal static class SpacewalkCupolaLobbyBuilder
    {
        public static void BuildZeroGFloatingProps(Transform lobbyRoot, Material material, Material mugMaterial = null)
        {
            var group = new GameObject("ZeroG_FloatingItems").transform;
            group.SetParent(lobbyRoot, false);

            Add("Globe", new Vector3(.78f, .84f, 1.39f), new Vector3(-17, 26, 12), .12f, .055f, 9, material);
            Add("Juice", new Vector3(-.91f, .89f, 1.49f), new Vector3(-16, -24, -17), .15f, .065f, 10, material);
            Add("Spanner", new Vector3(-1.31f, -.91f, .62f), new Vector3(24, -50, 35), .17f, .060f, 11, material);
            Add("Tablet", new Vector3(.52f, -.86f, 1.46f), new Vector3(18, 18, -14), .17f, .045f, 6, material);
            Add("Camera", new Vector3(1.39f, .91f, -.51f), new Vector3(-12, 86, 13), .16f, .05f, 7, material);
            Add("Headset", new Vector3(-.71f, .95f, -1.02f), new Vector3(-12, -120, 18), .17f, .055f, 8, material);

            if (mugMaterial != null)
            {
                var mugPos = new Vector3(.86f, -.77f, 1.54f);
                var mugAngles = Quaternion.LookRotation(mugPos, Vector3.up).eulerAngles;
                var mugFloater = Add("Mug", mugPos, mugAngles, .105f, .065f, 4.5f, mugMaterial);
                mugFloater.useInitialVelocity = true;
                mugFloater.initialLocalVelocity = new Vector3(.010f, -.055f, -.006f);
            }

            ZeroGPropFloater Add(string name, Vector3 position, Vector3 angles, float radius, float speed, float tumble, Material propMat)
            {
                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>($"Assets/Spacewalk/Models/Crew/{name}.obj");
                if (!mesh) throw new System.IO.IOException($"Missing floating prop mesh: {name}");
                var prop = new GameObject("ZeroG_" + name);
                prop.transform.SetParent(group, false);
                prop.transform.SetLocalPositionAndRotation(position, Quaternion.Euler(angles));
                prop.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = prop.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = propMat;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                var floater = prop.AddComponent<ZeroGPropFloater>();
                floater.propRadius = radius;
                floater.minSpeed = speed * .55f;
                floater.maxSpeed = speed;
                floater.tumbleSpeed = tumble;
                return floater;
            }
        }
    }
}
#endif
