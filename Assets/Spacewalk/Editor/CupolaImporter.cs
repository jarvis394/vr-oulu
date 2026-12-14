using System.Collections.Generic;
using System.IO;
using UnityEditor.AssetImporters;
using UnityEngine;
using UnityEngine.Rendering;

namespace Spacewalk.Editor
{
    // Blender/cupola.py writes one indexed surface with two Cycles irradiance bakes.
    [ScriptedImporter(1, "cupola")]
    public sealed class CupolaImporter : ScriptedImporter
    {
        public override void OnImportAsset(AssetImportContext context)
        {
            using var input = new BinaryReader(File.OpenRead(context.assetPath));
            int count = input.ReadInt32();
            int indices = input.ReadInt32();
            if (count < 1 || indices < 3 || indices % 3 != 0 ||
                input.BaseStream.Length != 8L + count * 34L + indices * 4L)
                throw new InvalidDataException("Invalid Cupola mesh size");

            var positions = new Vector3[count];
            var normals = new Vector3[count];
            var colors = new Color32[count];
            var surface = new List<Vector4>(count);
            var cabin = new List<Vector3>(count);
            var earth = new List<Vector3>(count);
            var triangles = new int[indices];

            float Decode()
            {
                float value = input.ReadByte() / 255f;
                return value * value * 4f;
            }

            for (int i = 0; i < count; ++i)
            {
                positions[i] = new Vector3(input.ReadSingle(), input.ReadSingle(), input.ReadSingle());
                normals[i] = new Vector3(input.ReadInt16(), input.ReadInt16(), input.ReadInt16()).normalized;
                float u = input.ReadUInt16() / 65535f;
                float v = input.ReadUInt16() / 65535f;
                colors[i] = new Color32(input.ReadByte(), input.ReadByte(), input.ReadByte(), input.ReadByte());
                surface.Add(new Vector4(u, v, input.ReadByte() / 255f, input.ReadByte()));
                cabin.Add(new Vector3(Decode(), Decode(), Decode()));
                earth.Add(new Vector3(Decode(), Decode(), Decode()));
            }
            for (int i = 0; i < indices; ++i)
                triangles[i] = input.ReadInt32();

            var mesh = new Mesh
            {
                name = "ObservationDome",
                indexFormat = count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16,
                vertices = positions,
                normals = normals,
                colors32 = colors,
                triangles = triangles
            };
            mesh.SetUVs(0, surface);
            mesh.SetUVs(1, cabin);
            mesh.SetUVs(2, earth);
            mesh.Optimize();
            mesh.UploadMeshData(true);
            context.AddObjectToAsset("Dome", mesh);
            context.SetMainObject(mesh);
        }
    }
}
