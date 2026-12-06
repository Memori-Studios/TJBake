using System.Collections.Generic;
using UnityEngine;

namespace TJBakeBench.Editor
{
    /// <summary>
    /// A stand-in crowd character built in code, as CONTRIBUTING.md asks: a 21-bone biped of tubes with smooth joint
    /// weights (up to three bones a vertex) and a one-second shambling walk. The vertex count is set by the caller so it
    /// can match whatever character a comparison used.
    /// </summary>
    public static class BenchFigure
    {
        private struct BoneDef
        {
            public string Name;
            public int Parent;
            public Vector3 Head;    // world position at rest
            public float Radius;
        }

        // Rest pose, metres, facing +Z. Tips (bones with no child) end at their Tip offset.
        private static readonly BoneDef[] Bones =
        {
            new() { Name = "Hips", Parent = -1, Head = new Vector3(0f, 0.95f, 0f), Radius = 0.15f },
            new() { Name = "Spine", Parent = 0, Head = new Vector3(0f, 1.08f, 0f), Radius = 0.14f },
            new() { Name = "Chest", Parent = 1, Head = new Vector3(0f, 1.25f, 0f), Radius = 0.17f },
            new() { Name = "Neck", Parent = 2, Head = new Vector3(0f, 1.5f, 0f), Radius = 0.06f },
            new() { Name = "Head", Parent = 3, Head = new Vector3(0f, 1.6f, 0f), Radius = 0.11f },
            new() { Name = "ShoulderL", Parent = 2, Head = new Vector3(0.05f, 1.45f, 0f), Radius = 0.06f },
            new() { Name = "UpperArmL", Parent = 5, Head = new Vector3(0.2f, 1.45f, 0f), Radius = 0.055f },
            new() { Name = "ForearmL", Parent = 6, Head = new Vector3(0.47f, 1.45f, 0f), Radius = 0.045f },
            new() { Name = "HandL", Parent = 7, Head = new Vector3(0.72f, 1.45f, 0f), Radius = 0.04f },
            new() { Name = "ShoulderR", Parent = 2, Head = new Vector3(-0.05f, 1.45f, 0f), Radius = 0.06f },
            new() { Name = "UpperArmR", Parent = 9, Head = new Vector3(-0.2f, 1.45f, 0f), Radius = 0.055f },
            new() { Name = "ForearmR", Parent = 10, Head = new Vector3(-0.47f, 1.45f, 0f), Radius = 0.045f },
            new() { Name = "HandR", Parent = 11, Head = new Vector3(-0.72f, 1.45f, 0f), Radius = 0.04f },
            new() { Name = "ThighL", Parent = 0, Head = new Vector3(0.1f, 0.92f, 0f), Radius = 0.075f },
            new() { Name = "ShinL", Parent = 13, Head = new Vector3(0.1f, 0.5f, 0f), Radius = 0.06f },
            new() { Name = "FootL", Parent = 14, Head = new Vector3(0.1f, 0.08f, 0f), Radius = 0.045f },
            new() { Name = "ToeL", Parent = 15, Head = new Vector3(0.1f, 0.03f, 0.14f), Radius = 0.04f },
            new() { Name = "ThighR", Parent = 0, Head = new Vector3(-0.1f, 0.92f, 0f), Radius = 0.075f },
            new() { Name = "ShinR", Parent = 17, Head = new Vector3(-0.1f, 0.5f, 0f), Radius = 0.06f },
            new() { Name = "FootR", Parent = 18, Head = new Vector3(-0.1f, 0.08f, 0f), Radius = 0.045f },
            new() { Name = "ToeR", Parent = 19, Head = new Vector3(-0.1f, 0.03f, 0.14f), Radius = 0.04f },
        };

        private const int Sides = 16;

        public static int BoneCount => Bones.Length;

        /// <summary>Builds the rig in the open scene: root, bone hierarchy and a SkinnedMeshRenderer named Body.</summary>
        public static GameObject BuildRig(Mesh mesh, Material material, out Transform[] bones)
        {
            var root = new GameObject("Figure");
            bones = new Transform[Bones.Length];
            for (int i = 0; i < Bones.Length; i++)
            {
                var t = new GameObject(Bones[i].Name).transform;
                t.SetParent(Bones[i].Parent < 0 ? root.transform : bones[Bones[i].Parent], false);
                t.position = Bones[i].Head;
                bones[i] = t;
            }
            var smr = new GameObject("Body").AddComponent<SkinnedMeshRenderer>();
            smr.transform.SetParent(root.transform, false);
            smr.sharedMesh = mesh;
            smr.sharedMaterial = material;
            smr.bones = bones;
            smr.rootBone = bones[0];
            smr.localBounds = new Bounds(new Vector3(0f, 0.9f, 0f), new Vector3(1.8f, 2f, 1.2f));
            return root;
        }

        /// <summary>One tube per bone, to about <paramref name="targetVertices"/> vertices in all.</summary>
        public static Mesh BuildMesh(int targetVertices)
        {
            int rings = Mathf.Max(3, targetVertices / (Bones.Length * Sides) - 1);
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var weights = new List<BoneWeight>();
            var triangles = new List<int>();

            var children = new List<int>[Bones.Length];
            for (int i = 0; i < Bones.Length; i++) children[i] = new List<int>();
            for (int i = 0; i < Bones.Length; i++) if (Bones[i].Parent >= 0) children[Bones[i].Parent].Add(i);

            for (int b = 0; b < Bones.Length; b++)
            {
                Vector3 head = Bones[b].Head;
                Vector3 tail = children[b].Count == 1 ? Bones[children[b][0]].Head : head + TipOffset(b);
                Vector3 axis = (tail - head).normalized;
                Vector3 side = Mathf.Abs(Vector3.Dot(axis, Vector3.up)) > 0.9f ? Vector3.right : Vector3.up;
                Vector3 u = Vector3.Cross(axis, side).normalized;
                Vector3 v = Vector3.Cross(axis, u);
                int child = children[b].Count == 1 ? children[b][0] : -1;
                int first = vertices.Count;
                for (int r = 0; r <= rings; r++)
                {
                    float t = r / (float)rings;
                    // Rounded ends so the tubes read as limbs, not pipes.
                    float radius = Bones[b].Radius * Mathf.Lerp(0.75f, 1f, Mathf.Sin(t * Mathf.PI));
                    Vector3 centre = Vector3.Lerp(head, tail, t);
                    for (int s = 0; s < Sides; s++)
                    {
                        float a = s / (float)Sides * Mathf.PI * 2f;
                        Vector3 n = u * Mathf.Cos(a) + v * Mathf.Sin(a);
                        vertices.Add(centre + n * radius);
                        normals.Add(n);
                        uvs.Add(new Vector2(s / (float)Sides, (b + t) / Bones.Length));
                        weights.Add(Weight(b, Bones[b].Parent, child, t));
                    }
                }
                for (int r = 0; r < rings; r++)
                for (int s = 0; s < Sides; s++)
                {
                    int a0 = first + r * Sides + s, a1 = first + r * Sides + (s + 1) % Sides;
                    int b0 = a0 + Sides, b1 = a1 + Sides;
                    triangles.Add(a0); triangles.Add(b0); triangles.Add(a1);
                    triangles.Add(a1); triangles.Add(b0); triangles.Add(b1);
                }
            }

            var mesh = new Mesh { name = "FigureBody", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.boneWeights = weights.ToArray();
            var bindposes = new Matrix4x4[Bones.Length];
            for (int i = 0; i < Bones.Length; i++) bindposes[i] = Matrix4x4.Translate(-Bones[i].Head);
            mesh.bindposes = bindposes;
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Vector3 TipOffset(int b) => Bones[b].Name switch
        {
            "Head" => new Vector3(0f, 0.25f, 0f),
            "HandL" => new Vector3(0.14f, 0f, 0f),
            "HandR" => new Vector3(-0.14f, 0f, 0f),
            "ToeL" or "ToeR" => new Vector3(0f, 0f, 0.08f),
            _ => new Vector3(0f, 0f, 0.15f), // a bone with several children: Hips, Chest
        };

        // Each end of a tube shares weight with the bone it meets, so joints bend smoothly: one to three bones a vertex.
        private static BoneWeight Weight(int bone, int parent, int child, float t)
        {
            float wParent = parent >= 0 && t < 0.25f ? 0.5f * (1f - t / 0.25f) : 0f;
            float wChild = child >= 0 && t > 0.75f ? 0.5f * ((t - 0.75f) / 0.25f) : 0f;
            float wSelf = 1f - wParent - wChild;
            var list = new List<(int index, float weight)> { (bone, wSelf) };
            if (wParent > 0f) list.Add((parent, wParent));
            if (wChild > 0f) list.Add((child, wChild));
            list.Sort((x, y) => y.weight.CompareTo(x.weight));
            var w = new BoneWeight();
            for (int i = 0; i < list.Count; i++)
            {
                switch (i)
                {
                    case 0: w.boneIndex0 = list[i].index; w.weight0 = list[i].weight; break;
                    case 1: w.boneIndex1 = list[i].index; w.weight1 = list[i].weight; break;
                    case 2: w.boneIndex2 = list[i].index; w.weight2 = list[i].weight; break;
                }
            }
            return w;
        }

        /// <summary>A one-second looping shamble: legs swing, arms reach forward and sway, the body bobs.</summary>
        public static AnimationClip BuildWalk(Transform root, Transform[] bones)
        {
            var clip = new AnimationClip { name = "Walk", frameRate = 30f };
            const int keys = 13;
            var rotations = new Dictionary<int, System.Func<float, Quaternion>>
            {
                [1] = p => Quaternion.Euler(4f, 6f * Mathf.Sin(p), 0f),
                [2] = p => Quaternion.Euler(6f, -8f * Mathf.Sin(p), 3f * Mathf.Sin(p)),
                [4] = p => Quaternion.Euler(10f + 6f * Mathf.Sin(2f * p), 15f * Mathf.Sin(p * 0.5f), 8f * Mathf.Sin(p)),
                [6] = p => Quaternion.Euler(0f, -75f + 10f * Mathf.Sin(p), -10f),
                [7] = p => Quaternion.Euler(0f, -10f + 8f * Mathf.Sin(p + 1f), 0f),
                [10] = p => Quaternion.Euler(0f, 75f + 10f * Mathf.Sin(p + Mathf.PI), 10f),
                [11] = p => Quaternion.Euler(0f, 10f + 8f * Mathf.Sin(p + Mathf.PI + 1f), 0f),
                [13] = p => Quaternion.Euler(-30f * Mathf.Sin(p), 0f, 0f),
                [14] = p => Quaternion.Euler(Mathf.Max(0f, 45f * Mathf.Sin(p - 1.2f)), 0f, 0f),
                [15] = p => Quaternion.Euler(10f * Mathf.Sin(p + 0.5f), 0f, 0f),
                [17] = p => Quaternion.Euler(30f * Mathf.Sin(p), 0f, 0f),
                [18] = p => Quaternion.Euler(Mathf.Max(0f, 45f * Mathf.Sin(p + Mathf.PI - 1.2f)), 0f, 0f),
                [19] = p => Quaternion.Euler(-10f * Mathf.Sin(p + 0.5f), 0f, 0f),
            };
            foreach (var pair in rotations)
            {
                string path = PathOf(root, bones[pair.Key]);
                var cx = new AnimationCurve(); var cy = new AnimationCurve(); var cz = new AnimationCurve(); var cw = new AnimationCurve();
                for (int k = 0; k < keys; k++)
                {
                    float time = k / (float)(keys - 1);
                    Quaternion q = pair.Value(time * Mathf.PI * 2f);
                    cx.AddKey(time, q.x); cy.AddKey(time, q.y); cz.AddKey(time, q.z); cw.AddKey(time, q.w);
                }
                clip.SetCurve(path, typeof(Transform), "m_LocalRotation.x", cx);
                clip.SetCurve(path, typeof(Transform), "m_LocalRotation.y", cy);
                clip.SetCurve(path, typeof(Transform), "m_LocalRotation.z", cz);
                clip.SetCurve(path, typeof(Transform), "m_LocalRotation.w", cw);
            }
            // Hips bob twice a cycle.
            string hips = PathOf(root, bones[0]);
            var bob = new AnimationCurve();
            for (int k = 0; k < keys; k++)
            {
                float time = k / (float)(keys - 1);
                bob.AddKey(time, Bones[0].Head.y + 0.03f * Mathf.Cos(time * Mathf.PI * 4f));
            }
            clip.SetCurve(hips, typeof(Transform), "m_LocalPosition.x", AnimationCurve.Constant(0f, 1f, 0f));
            clip.SetCurve(hips, typeof(Transform), "m_LocalPosition.y", bob);
            clip.SetCurve(hips, typeof(Transform), "m_LocalPosition.z", AnimationCurve.Constant(0f, 1f, 0f));
            var settings = UnityEditor.AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = true;
            UnityEditor.AnimationUtility.SetAnimationClipSettings(clip, settings);
            clip.EnsureQuaternionContinuity();
            return clip;
        }

        private static string PathOf(Transform root, Transform t)
        {
            var parts = new List<string>();
            for (Transform c = t; c != null && c != root; c = c.parent) parts.Insert(0, c.name);
            return string.Join("/", parts);
        }
    }
}
