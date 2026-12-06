using System.Collections.Generic;
using System.IO;
using System.Text;
using MemoriStudios.TJBake.Editor;
using MemoriStudios.TJBake.Format;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace MemoriStudios.TJBake.Tests
{
    /// <summary>
    /// Bones packed into 2 texels draw what their matrices draw, only when a host asks, and a bone that can't pack
    /// keeps the whole visual on its matrices.
    /// </summary>
    public class TJBakeBonePackingTests
    {
        // The sampler tests' two-bone rig and its temp folder.
        private TJBakeSamplerTests _rig;
        private readonly List<Object> _owned = new();

        [SetUp]
        public void SetUp()
        {
            _rig = new TJBakeSamplerTests();
            _rig.SetUp();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (Object o in _owned) if (o != null) Object.DestroyImmediate(o);
            _owned.Clear();
            _rig.TearDown();
        }

        private byte[] Texels(float3x4[] matrices, int bones)
        {
            string path = Path.Combine(_rig.Dir, "packing.bin");
            AnimBin.Write(path, bones, matrices.Length / bones, matrices);
            return AnimBin.Read(File.ReadAllBytes(path), out _, out _);
        }

        private static float3x4 Trs(float3 translation, quaternion rotation, float3 scale)
        {
            float4x4 m = float4x4.TRS(translation, rotation, scale);
            return new float3x4(m.c0.xyz, m.c1.xyz, m.c2.xyz, m.c3.xyz);
        }

        private static float EntryError(float3x4 a, float3x4 b) =>
            math.cmax(math.max(math.max(math.abs(a.c0 - b.c0), math.abs(a.c1 - b.c1)), math.max(math.abs(a.c2 - b.c2), math.abs(a.c3 - b.c3))));

        private string BakeRig(System.Action<GameObject> change = null)
        {
            GameObject root = _rig.Rig(out Transform bone1, out AnimationClip clip);
            change?.Invoke(root);
            var report = new StringBuilder();
            TJBakeSampler.Bake(_rig.RiderRequest(root, clip, bone1), report);
            return report.ToString();
        }

        [Test]
        public void Pack_KeepsRotationTranslationAndEvenScale()
        {
            const int count = 20000;
            var random = new Unity.Mathematics.Random(7);
            var matrices = new float3x4[count];
            for (int i = 0; i < count; i++)
                matrices[i] = Trs(random.NextFloat3(-3f, 3f), random.NextQuaternionRotation(), new float3(i % 4 == 0 ? random.NextFloat(0.25f, 2f) : 1f));
            byte[] texels = Texels(matrices, 4);

            var watch = System.Diagnostics.Stopwatch.StartNew();
            byte[] packed = TJBakeBonePacking.Pack(texels, out int unpackable);
            watch.Stop();
            Assert.That(packed, Is.Not.Null, $"matrix {unpackable} did not pack");
            Assert.That(unpackable, Is.EqualTo(-1));
            Assert.That(packed.Length, Is.EqualTo(count * TJBakeBonePacking.BytesPerBone));

            // Against the halves the matrix path reads, at scale 1: a vertex a metre from the model's origin moves by
            // at most about the entry error times the square root of three.
            float worst = 0f, worstMove = 0f;
            double sum = 0, sumMove = 0;
            int plain = 0;
            for (int i = 0; i < count; i++)
            {
                float3x4 matrix = TJBakeBonePacking.Matrix(texels, i), back = TJBakeBonePacking.Unpack(packed, i);
                Assert.That(back.c3.Equals(matrix.c3), $"translation {i} is not bit for bit");
                if (i % 4 == 0) continue;
                float error = EntryError(matrix, back);
                worst = math.max(worst, error);
                sum += error;
                var point = new float4(random.NextFloat3Direction(), 1f);
                float move = math.distance(math.mul(matrix, point), math.mul(back, point));
                worstMove = math.max(worstMove, move);
                sumMove += move;
                plain++;
            }
            Debug.Log($"[tjbake] packed bones: entry error worst {worst:E2}, mean {sum / plain:E2}; a point 1 m out moves worst {worstMove * 1000f:F3} mm, mean {sumMove / plain * 1000.0:F3} mm; packing {count} matrices took {watch.Elapsed.TotalMilliseconds:F1} ms");
            Assert.That(worst, Is.LessThan(TJBakeBonePacking.Tolerance * 0.5f), "half-float quaternions alone must stay well inside the tolerance");
            Assert.That(worstMove, Is.LessThan(0.0015f));
        }

        [Test]
        public void Pack_RefusesUnevenShearedAndMirroredScale()
        {
            float3x4 Plain(int i) => Trs(new float3(i, 0, 0), quaternion.RotateY(i * 0.3f), new float3(1f));
            var matrices = new float3x4[8];
            for (int i = 0; i < matrices.Length; i++) matrices[i] = Plain(i);

            matrices[5] = Trs(float3.zero, quaternion.RotateX(0.4f), new float3(1f, 1.02f, 1f));
            Assert.That(TJBakeBonePacking.Pack(Texels(matrices, 2), out int uneven), Is.Null);
            Assert.That(uneven, Is.EqualTo(5));

            matrices[5] = Plain(5);
            matrices[3] = Trs(float3.zero, quaternion.identity, new float3(-1f, 1f, 1f));
            Assert.That(TJBakeBonePacking.Pack(Texels(matrices, 2), out int mirrored), Is.Null);
            Assert.That(mirrored, Is.EqualTo(3));

            // A turned child of an unevenly scaled parent: its axes are no longer square to each other.
            matrices[3] = Plain(3);
            float4x4 sheared = math.mul(float4x4.Scale(1f, 1.5f, 1f), float4x4.RotateZ(0.6f));
            matrices[6] = new float3x4(sheared.c0.xyz, sheared.c1.xyz, sheared.c2.xyz, sheared.c3.xyz);
            Assert.That(TJBakeBonePacking.Pack(Texels(matrices, 2), out int shear), Is.Null);
            Assert.That(shear, Is.EqualTo(6));
        }

        [Test]
        public void Pack_KeepsABoneScaledToNothing()
        {
            var matrices = new[] { Trs(new float3(1, 2, 3), quaternion.identity, new float3(1f)), Trs(new float3(0.5f, 0, 0), quaternion.RotateY(1f), float3.zero) };
            byte[] texels = Texels(matrices, 1);
            byte[] packed = TJBakeBonePacking.Pack(texels, out _);
            Assert.That(packed, Is.Not.Null);
            Assert.That(EntryError(TJBakeBonePacking.Unpack(packed, 1), TJBakeBonePacking.Matrix(texels, 1)), Is.EqualTo(0f));
        }

        [Test]
        public void Load_PacksOnlyWhenAsked()
        {
            BakeRig();
            TJBakeVisual plain = TJBakeVisualLoader.Load(_rig.Dir, _owned, true);
            Assert.That(plain.BonesPacked, Is.False);
            Assert.That(plain.BoneTexture.width, Is.EqualTo(plain.BoneCount * 3));
            Assert.That(plain.SkinnedMaterials[0].IsKeywordEnabled(TJBakeBonePacking.Keyword), Is.False);

            TJBakeVisual packed = TJBakeVisualLoader.Load(_rig.Dir, _owned, true, packBones: true);
            Assert.That(packed.BonesPacked, Is.True);
            Assert.That(packed.BoneTexture.width, Is.EqualTo(packed.BoneCount * TJBakeBonePacking.TexelsPerBone));
            Assert.That(packed.BoneTexture.height, Is.EqualTo(plain.BoneTexture.height));
            Assert.That(packed.SkinnedMaterials[0].IsKeywordEnabled(TJBakeBonePacking.Keyword), Is.True);
            Assert.That(packed.RigidMaterials[0].IsKeywordEnabled(TJBakeBonePacking.Keyword), Is.False);
        }

        [Test]
        public void Load_KeepsTheMatricesWhenABoneCannotPack()
        {
            string report = BakeRig(root => root.transform.Find("Bone0").localScale = new Vector3(1f, 2f, 1f));
            StringAssert.Contains("bone Bone0 is scaled unevenly", report);

            TJBakeVisual visual = TJBakeVisualLoader.Load(_rig.Dir, _owned, true, packBones: true);
            Assert.That(visual.BonesPacked, Is.False);
            Assert.That(visual.BoneTexture.width, Is.EqualTo(visual.BoneCount * 3));
            Assert.That(visual.SkinnedMaterials[0].IsKeywordEnabled(TJBakeBonePacking.Keyword), Is.False);
        }

        [Test]
        public void Bake_SaysNothingWhenEveryBonePacks()
        {
            StringAssert.DoesNotContain("scaled unevenly", BakeRig());
        }

        [Test]
        public void PackedBones_KeepTheRigsVerticesWithinAMillimetreAndAHalf()
        {
            BakeRig();
            byte[] texels = AnimBin.Read(File.ReadAllBytes(Path.Combine(_rig.Dir, "anim.bin")), out int bones, out int frames);
            byte[] packed = TJBakeBonePacking.Pack(texels, out _);
            Assert.That(packed, Is.Not.Null);
            UnitJson json = JsonUtility.FromJson<UnitJson>(File.ReadAllText(Path.Combine(_rig.Dir, TJBakeVisualLoader.ManifestName)));
            string file = json.variants[0].lods[0].meshes[0].file;
            MeshBinData body = MeshBin.Read(File.ReadAllBytes(Path.Combine(_rig.Dir, file)), file, bones);

            float worst = 0f;
            for (int f = 0; f < frames; f++)
                for (int v = 0; v < body.Positions.Length; v++)
                {
                    float3 a = float3.zero, b = float3.zero;
                    for (int k = 0; k < 4; k++)
                    {
                        int index = f * bones + (int)body.BoneIndices[v][k];
                        var p = new float4(body.Positions[v], 1f);
                        a += body.BoneWeights[v][k] * math.mul(TJBakeBonePacking.Matrix(texels, index), p);
                        b += body.BoneWeights[v][k] * math.mul(TJBakeBonePacking.Unpack(packed, index), p);
                    }
                    worst = math.max(worst, math.distance(a, b));
                }
            Debug.Log($"[tjbake] packed bones move the 2 m test rig's vertices by at most {worst * 1000f:F4} mm");
            Assert.That(worst, Is.LessThan(0.0015f));
        }

        [Test]
        public void PackedBones_DrawTheSamePictureAtAFixedTime()
        {
            if (GraphicsSettings.currentRenderPipeline == null || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("needs URP and a graphics device");
            BakeRig();
            Color32[] plain = Draw(false, out int covered);
            Color32[] packed = Draw(true, out int coveredPacked);
            Assert.That(covered, Is.GreaterThan(500), "the rig is in the picture");

            // A step or two of 255 is shading rounded the other way; more is an edge that moved.
            int differing = 0, clearly = 0, worst = 0;
            for (int i = 0; i < plain.Length; i++)
            {
                int d = math.max(math.abs(plain[i].r - packed[i].r), math.max(math.abs(plain[i].g - packed[i].g), math.abs(plain[i].b - packed[i].b)));
                if (d > 0) differing++;
                if (d > 2) clearly++;
                worst = math.max(worst, d);
            }
            Debug.Log($"[tjbake] packed against matrix bones, {PictureSize}x{PictureSize} at a fixed time: {covered} and {coveredPacked} pixels covered, {differing} differ at all, {clearly} by more than 2 of 255, worst {worst}");
            Assert.That(clearly, Is.LessThanOrEqualTo(covered / 100), "at most a pixel in a hundred of the rig's may clearly differ");
        }

        private const int PictureSize = 512;

        // The baked rig mid-bend, between two frames, on the preview player. Returns the picture and how much of it the rig covers.
        private Color32[] Draw(bool packBones, out int covered)
        {
            var owned = new List<Object>();
            var scene = new List<GameObject>();
            RenderTexture target = RenderTexture.GetTemporary(PictureSize, PictureSize, 24, RenderTextureFormat.ARGB32);
            var image = new Texture2D(PictureSize, PictureSize, TextureFormat.RGBA32, false);
            try
            {
                TJBakeVisual visual = TJBakeVisualLoader.Load(_rig.Dir, owned, true, packBones: packBones);
                Assert.That(visual.BonesPacked, Is.EqualTo(packBones));
                foreach (Material m in visual.SkinnedMaterials) m.SetFloat("_Cull", (float)CullMode.Off);

                var playerObject = new GameObject("Packing preview") { hideFlags = HideFlags.DontSave };
                scene.Add(playerObject);
                var player = playerObject.AddComponent<TJBakePreviewPlayer>();
                player.Show(visual);
                player.Play(2, 0f);
                player.Tick(0.517f);

                var lightObject = new GameObject("Packing light") { hideFlags = HideFlags.DontSave };
                scene.Add(lightObject);
                lightObject.AddComponent<Light>().type = LightType.Directional;
                lightObject.transform.rotation = Quaternion.Euler(40f, 160f, 0f);

                var cameraObject = new GameObject("Packing camera") { hideFlags = HideFlags.DontSave };
                scene.Add(cameraObject);
                var camera = cameraObject.AddComponent<Camera>();
                camera.enabled = false;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.black;
                camera.orthographic = true;
                camera.orthographicSize = 1.2f;
                camera.nearClipPlane = 0.1f;
                camera.farClipPlane = 20f;
                // From the side and a little above, so the bend shows.
                cameraObject.transform.position = new Vector3(4f, 2f, 3f);
                cameraObject.transform.LookAt(new Vector3(0f, 1f, 0.3f));
                camera.targetTexture = target;
                camera.Render();
                camera.targetTexture = null;

                RenderTexture active = RenderTexture.active;
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, PictureSize, PictureSize), 0, 0);
                RenderTexture.active = active;
                Color32[] pixels = image.GetPixels32();
                covered = 0;
                foreach (Color32 c in pixels) if (c.r + c.g + c.b > 0) covered++;
                string shots = System.Environment.GetEnvironmentVariable("TJBAKE_TEST_SHOTS");
                if (!string.IsNullOrEmpty(shots)) File.WriteAllBytes(Path.Combine(shots, packBones ? "rig-packed.png" : "rig-matrix.png"), image.EncodeToPNG());
                return pixels;
            }
            finally
            {
                foreach (GameObject go in scene) Object.DestroyImmediate(go);
                foreach (Object o in owned) if (o != null) Object.DestroyImmediate(o);
                Object.DestroyImmediate(image);
                RenderTexture.ReleaseTemporary(target);
            }
        }
    }
}
