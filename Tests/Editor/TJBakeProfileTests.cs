using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using MemoriStudios.TJBake.Editor;
using MemoriStudios.TJBake.Format;
using NUnit.Framework;
using UnityEngine;

namespace MemoriStudios.TJBake.Tests
{
    /// <summary>Profile validation, filling empty slots, and automatic LODs passed from a profile to the sampler.</summary>
    public class TJBakeProfileTests
    {
        private string _dir;
        private readonly List<UnityEngine.Object> _objects = new();

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "tjbake-profile-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (UnityEngine.Object o in _objects) if (o != null) UnityEngine.Object.DestroyImmediate(o);
            _objects.Clear();
            if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
        }

        private T Track<T>(T o) where T : UnityEngine.Object { _objects.Add(o); return o; }

        // A two-bone tube mesh with enough triangles for Mesh LOD simplification to reduce it cleanly.
        private GameObject Rig(out AnimationClip clip, int rings = 12, int segments = 16)
        {
            var root = Track(new GameObject("ProfileTestRig"));
            var bone0 = new GameObject("Bone0").transform;
            bone0.SetParent(root.transform, false);
            var bone1 = new GameObject("Bone1").transform;
            bone1.SetParent(bone0, false);
            bone1.localPosition = new Vector3(0, 1, 0);

            int vertsPerRing = segments + 1;
            var vertices = new Vector3[(rings + 1) * vertsPerRing];
            var uv = new Vector2[vertices.Length];
            var weights = new BoneWeight[vertices.Length];
            for (int r = 0; r <= rings; r++)
            {
                float v = r / (float)rings;
                float y = v * 2f;
                float w1 = Mathf.Clamp01((y - 0.5f));
                for (int s = 0; s <= segments; s++)
                {
                    float u = s / (float)segments;
                    float a = u * Mathf.PI * 2f;
                    int idx = r * vertsPerRing + s;
                    vertices[idx] = new Vector3(Mathf.Cos(a) * 0.25f, y, Mathf.Sin(a) * 0.25f);
                    uv[idx] = new Vector2(u, v);
                    weights[idx] = new BoneWeight { boneIndex0 = 0, weight0 = 1f - w1, boneIndex1 = 1, weight1 = w1 };
                }
            }
            var triangles = new List<int>(rings * segments * 6);
            for (int r = 0; r < rings; r++)
            for (int s = 0; s < segments; s++)
            {
                int a = r * vertsPerRing + s;
                int b = a + 1;
                int c = (r + 1) * vertsPerRing + s;
                int d = c + 1;
                triangles.Add(a); triangles.Add(c); triangles.Add(b);
                triangles.Add(b); triangles.Add(c); triangles.Add(d);
            }

            var mesh = Track(new Mesh { name = "Tube" });
            mesh.vertices = vertices;
            mesh.uv = uv;
            mesh.triangles = triangles.ToArray();
            mesh.boneWeights = weights;
            mesh.bindposes = new[]
            {
                bone0.worldToLocalMatrix * root.transform.localToWorldMatrix,
                bone1.worldToLocalMatrix * root.transform.localToWorldMatrix,
            };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            var smr = new GameObject("Body").AddComponent<SkinnedMeshRenderer>();
            smr.transform.SetParent(root.transform, false);
            smr.sharedMesh = mesh;
            smr.bones = new[] { bone0, bone1 };
            smr.rootBone = bone0;

            clip = MakeClip("Walk");
            return root;
        }

        private AnimationClip MakeClip(string name)
        {
            var clip = Track(new AnimationClip { name = name });
            Quaternion end = Quaternion.AngleAxis(45f, Vector3.right);
            clip.SetCurve("Bone0/Bone1", typeof(Transform), "m_LocalRotation.x", AnimationCurve.Linear(0, 0, 0.5f, end.x));
            clip.SetCurve("Bone0/Bone1", typeof(Transform), "m_LocalRotation.y", AnimationCurve.Linear(0, 0, 0.5f, 0));
            clip.SetCurve("Bone0/Bone1", typeof(Transform), "m_LocalRotation.z", AnimationCurve.Linear(0, 0, 0.5f, 0));
            clip.SetCurve("Bone0/Bone1", typeof(Transform), "m_LocalRotation.w", AnimationCurve.Linear(0, 1, 0.5f, end.w));
            return clip;
        }

        private TJBakeProfile MakeUnitProfile(GameObject rig, AnimationClip clip, string folder)
        {
            var profile = Track(ScriptableObject.CreateInstance<TJBakeProfile>());
            profile.unitName = "TestUnit";
            profile.sourcePrefab = rig;
            profile.outputFolder = folder;
            profile.frameRate = 30;
            profile.slots.Add(new TJBakeProfile.Slot { name = "idle", clip = clip, loop = true });
            return profile;
        }

        [Test]
        public void FillEmptySlots_PadsSingleClipUnitToContractAndBakes()
        {
            GameObject rig = Rig(out AnimationClip walk);
            TJBakeProfile profile = MakeUnitProfile(rig, walk, _dir);

            Assert.That(TJBakeProfileBaker.Check(profile), Has.Some.Contains("13 needed"));

            int filled = TJBakeProfileBaker.FillEmptySlots(profile);
            Assert.That(filled, Is.EqualTo(TJBakeValidation.UnitSlotCount - 1));
            Assert.That(profile.slots.Count, Is.EqualTo(TJBakeValidation.UnitSlotCount));
            for (int i = 0; i < profile.slots.Count; i++)
            {
                Assert.That(profile.slots[i].clip, Is.EqualTo(walk), $"slot {i}");
                Assert.That(profile.slots[i].name, Is.EqualTo(TJBakeContract.SlotName(i, false)));
                TJBakeContract.SlotKind(i, false, out bool loop, out bool returns);
                Assert.That(profile.slots[i].loop, Is.EqualTo(loop), $"slot {i} loop");
                Assert.That(profile.slots[i].returnToIdle, Is.EqualTo(returns), $"slot {i} returnToIdle");
            }
            Assert.That(TJBakeProfileBaker.Check(profile), Is.Empty);

            TJBakeProfileBaker.Bake(profile);
            UnitJson json = TJBakeVisualLoader.ReadManifest(_dir, out string error);
            Assert.That(error, Is.Null, error);
            Assert.That(json.slots.Count, Is.EqualTo(TJBakeValidation.UnitSlotCount));
            Assert.That(json.variants[0].lods.Count, Is.EqualTo(1));
        }

        [Test]
        public void FillEmptySlots_PicksNearestSameKindClipAndFallsBackToSlot0()
        {
            var idle = MakeClip("Idle");
            var walk = MakeClip("Walk");
            var attack = MakeClip("Attack");
            var death = MakeClip("Death");

            var profile = Track(ScriptableObject.CreateInstance<TJBakeProfile>());
            profile.ResetSlotsToContract();
            profile.slots[0].clip = idle;   // loop
            profile.slots[1].clip = walk;   // loop
            profile.slots[4].clip = attack; // returnToIdle
            profile.slots[8].clip = death;  // hold

            int filled = TJBakeProfileBaker.FillEmptySlots(profile);
            Assert.That(filled, Is.EqualTo(TJBakeContract.UnitSlotNames.Length - 4));
            Assert.That(profile.slots[0].clip, Is.EqualTo(idle));
            Assert.That(profile.slots[1].clip, Is.EqualTo(walk));
            Assert.That(profile.slots[2].clip, Is.EqualTo(walk), "run picks nearest loop (walk)");
            Assert.That(profile.slots[3].clip, Is.EqualTo(walk), "meleeStance picks nearest loop (walk)");
            Assert.That(profile.slots[4].clip, Is.EqualTo(attack));
            Assert.That(profile.slots[5].clip, Is.EqualTo(attack), "idleVariant1 picks nearest returnToIdle (attack)");
            Assert.That(profile.slots[8].clip, Is.EqualTo(death));
            Assert.That(profile.slots[9].clip, Is.EqualTo(death), "death2 picks nearest hold (death1)");
            Assert.That(profile.slots[10].clip, Is.EqualTo(death), "death3 picks nearest hold (death1)");
            Assert.That(profile.slots[12].clip, Is.EqualTo(attack), "meleeAttackAlt picks nearest returnToIdle (attack)");
            Assert.That(profile.slots[13].clip, Is.EqualTo(walk), "rangedStance picks nearest loop (walk)");
            Assert.That(profile.slots[14].clip, Is.EqualTo(attack), "rangedAttack picks nearest returnToIdle (attack)");

            // Without any hold clip, death slots fall back to slot 0's clip.
            var noDeath = Track(ScriptableObject.CreateInstance<TJBakeProfile>());
            noDeath.ResetSlotsToContract();
            noDeath.slots[0].clip = idle;
            noDeath.slots[4].clip = attack;
            TJBakeProfileBaker.FillEmptySlots(noDeath);
            Assert.That(noDeath.slots[8].clip, Is.EqualTo(idle), "death1 falls back to slot 0");
            Assert.That(noDeath.slots[9].clip, Is.EqualTo(idle), "death2 falls back to slot 0");

            // When slot 0 itself is empty and only slot 1 has a clip, slot 0 and every other slot receive that clip.
            var onlyWalk = Track(ScriptableObject.CreateInstance<TJBakeProfile>());
            onlyWalk.ResetSlotsToContract();
            onlyWalk.slots[1].clip = walk;
            Assert.That(TJBakeProfileBaker.FillEmptySlots(onlyWalk), Is.EqualTo(TJBakeContract.UnitSlotNames.Length - 1));
            foreach (TJBakeProfile.Slot s in onlyWalk.slots) Assert.That(s.clip, Is.EqualTo(walk));
        }

        [Test]
        public void FillEmptySlots_HandlesEmptyProfileRiderAndAlreadyFilledProfile()
        {
            var empty = Track(ScriptableObject.CreateInstance<TJBakeProfile>());
            Assert.That(TJBakeProfileBaker.FillEmptySlots(empty), Is.EqualTo(0));
            Assert.That(empty.slots.Count, Is.EqualTo(0));

            empty.ResetSlotsToContract();
            Assert.That(TJBakeProfileBaker.FillEmptySlots(empty), Is.EqualTo(0));

            var clip = MakeClip("Ride");
            var rider = Track(ScriptableObject.CreateInstance<TJBakeProfile>());
            rider.isRider = true;
            rider.slots.Add(new TJBakeProfile.Slot { name = "idle", clip = clip, loop = true });
            Assert.That(TJBakeProfileBaker.FillEmptySlots(rider), Is.EqualTo(2));
            Assert.That(rider.slots.Count, Is.EqualTo(TJBakeValidation.RiderSlotCount));
            Assert.That(TJBakeProfileBaker.FillEmptySlots(rider), Is.EqualTo(0));
        }

        [Test]
        public void AutoLods_OffByDefaultLeavesExistingProfileBakesIdentical()
        {
            GameObject rig = Rig(out AnimationClip clip);
            string profileDir = Path.Combine(_dir, "profile");
            string samplerDir = Path.Combine(_dir, "sampler");
            TJBakeProfile profile = MakeUnitProfile(rig, clip, profileDir);
            Assert.That(profile.autoLods, Is.False, "automatic LODs must be opt-in and off by default");
            TJBakeProfileBaker.FillEmptySlots(profile);
            TJBakeProfileBaker.Bake(profile);

            var request = new TJBakeRequest { UnitName = "TestUnit", OutputFolder = samplerDir, Root = rig, Fps = 30 };
            foreach (TJBakeProfile.Slot s in profile.slots)
                request.Slots.Add(new TJBakeSlotRequest { Name = s.name, Clip = s.clip, Loop = s.loop, ReturnToIdle = s.returnToIdle, ReturnAt = s.returnAt });
            TJBakeSampler.Bake(request, new StringBuilder());

            UnitJson profileJson = TJBakeVisualLoader.ReadManifest(profileDir, out string err1);
            UnitJson samplerJson = TJBakeVisualLoader.ReadManifest(samplerDir, out string err2);
            Assert.That(err1, Is.Null, err1);
            Assert.That(err2, Is.Null, err2);
            Assert.That(profileJson.variants[0].lods.Count, Is.EqualTo(1));
            Assert.That(profileJson.lodSwitch.Count, Is.EqualTo(0));
            Assert.That(File.ReadAllBytes(Path.Combine(profileDir, "anim.bin")), Is.EqualTo(File.ReadAllBytes(Path.Combine(samplerDir, "anim.bin"))));
            Assert.That(File.ReadAllBytes(Path.Combine(profileDir, "body_0.mesh.bin")), Is.EqualTo(File.ReadAllBytes(Path.Combine(samplerDir, "body_0.mesh.bin"))));

            // Hand-made LOD prefabs still work as before when autoLods is off.
            GameObject lod1 = Rig(out _, rings: 4, segments: 8);
            string manualDir = Path.Combine(_dir, "manual");
            profile.outputFolder = manualDir;
            profile.lodPrefabs.Add(lod1);
            profile.lodSwitch.Add(0.15f);
            Assert.That(TJBakeProfileBaker.Check(profile), Is.Empty);
            TJBakeProfileBaker.Bake(profile);
            UnitJson manualJson = TJBakeVisualLoader.ReadManifest(manualDir, out string err3);
            Assert.That(err3, Is.Null, err3);
            Assert.That(manualJson.variants[0].lods.Count, Is.EqualTo(2));
            Assert.That(manualJson.lodSwitch, Is.EqualTo(new[] { 0.15f }));
        }

        [Test]
        public void AutoLods_ProfileBakesLod1OnlyWhenLod2VerticesIsZero()
        {
            GameObject rig = Rig(out AnimationClip clip);
            TJBakeProfile profile = MakeUnitProfile(rig, clip, _dir);
            TJBakeProfileBaker.FillEmptySlots(profile);
            profile.autoLods = true;
            profile.autoLodKeep = 0.25f;
            profile.autoLodSwitch = 0.12f;
            profile.autoLodKeepSeams = true;
            profile.autoLod2Vertices = 0;

            Assert.That(TJBakeProfileBaker.Check(profile), Is.Empty);
            TJBakeProfileBaker.Bake(profile);

            UnitJson json = TJBakeVisualLoader.ReadManifest(_dir, out string error);
            Assert.That(error, Is.Null, error);
            Assert.That(json.variants[0].lods.Count, Is.EqualTo(2));
            Assert.That(json.lodSwitch.Count, Is.EqualTo(1));
            Assert.That(json.lodSwitch[0], Is.EqualTo(0.12f).Within(1e-5f));

            MeshBinData lod0 = MeshBin.Read(File.ReadAllBytes(Path.Combine(_dir, json.variants[0].lods[0].meshes[0].file)), "lod0", json.skeleton.boneCount);
            MeshBinData lod1 = MeshBin.Read(File.ReadAllBytes(Path.Combine(_dir, json.variants[0].lods[1].meshes[0].file)), "lod1", json.skeleton.boneCount);
            Assert.That(lod1.Indices.Length, Is.LessThan(lod0.Indices.Length));
        }

        [Test]
        public void AutoLods_ProfileBakesLod1AndLod2MatchingSamplerRequest()
        {
            GameObject rig = Rig(out AnimationClip clip);
            string profileDir = Path.Combine(_dir, "profile");
            string samplerDir = Path.Combine(_dir, "sampler");

            TJBakeProfile profile = MakeUnitProfile(rig, clip, profileDir);
            TJBakeProfileBaker.FillEmptySlots(profile);
            profile.autoLods = true;
            profile.autoLodKeep = 0.3f;
            profile.autoLodSwitch = 0.08f;
            profile.autoLodKeepSeams = true;
            profile.autoLod2Vertices = 40;
            profile.autoLod2Switch = 0.025f;

            Assert.That(TJBakeProfileBaker.Check(profile), Is.Empty);
            TJBakeProfileBaker.Bake(profile);

            var request = new TJBakeRequest
            {
                UnitName = "TestUnit", OutputFolder = samplerDir, Root = rig, Fps = 30,
                AutoLodKeep = 0.3f, AutoLodSwitch = 0.08f, AutoLodKeepSeams = true,
                AutoLod2Vertices = 40, AutoLod2Switch = 0.025f,
            };
            foreach (TJBakeProfile.Slot s in profile.slots)
                request.Slots.Add(new TJBakeSlotRequest { Name = s.name, Clip = s.clip, Loop = s.loop, ReturnToIdle = s.returnToIdle, ReturnAt = s.returnAt });
            TJBakeSampler.Bake(request, new StringBuilder());

            UnitJson json = TJBakeVisualLoader.ReadManifest(profileDir, out string error);
            Assert.That(error, Is.Null, error);
            Assert.That(json.variants[0].lods.Count, Is.EqualTo(3));
            Assert.That(json.lodSwitch.Count, Is.EqualTo(2));
            Assert.That(json.lodSwitch[0], Is.EqualTo(0.08f).Within(1e-5f));
            Assert.That(json.lodSwitch[1], Is.EqualTo(0.025f).Within(1e-5f));

            Assert.That(File.ReadAllBytes(Path.Combine(profileDir, "anim.bin")), Is.EqualTo(File.ReadAllBytes(Path.Combine(samplerDir, "anim.bin"))));
            for (int lod = 0; lod < 3; lod++)
            {
                string file = $"body_{lod}.mesh.bin";
                Assert.That(File.ReadAllBytes(Path.Combine(profileDir, file)), Is.EqualTo(File.ReadAllBytes(Path.Combine(samplerDir, file))), file);
            }
        }

        [Test]
        public void AutoLods_CheckCatchesInvalidConfigurations()
        {
            GameObject rig = Rig(out AnimationClip clip);
            TJBakeProfile profile = MakeUnitProfile(rig, clip, _dir);
            TJBakeProfileBaker.FillEmptySlots(profile);
            profile.autoLods = true;

            Assert.That(TJBakeProfileBaker.Check(profile), Is.Empty);

            profile.isRider = true;
            Assert.That(TJBakeProfileBaker.Check(profile), Has.Some.Contains("rider"));
            profile.isRider = false;

            profile.lodPrefabs.Add(rig);
            Assert.That(TJBakeProfileBaker.Check(profile), Has.Some.Contains("LOD prefabs"));
            profile.lodPrefabs.Clear();

            profile.autoLodKeep = 0f;
            Assert.That(TJBakeProfileBaker.Check(profile), Has.Some.Contains("LOD1 keep"));
            profile.autoLodKeep = 0.25f;

            profile.autoLodSwitch = 1f;
            Assert.That(TJBakeProfileBaker.Check(profile), Has.Some.Contains("LOD1 switch"));
            profile.autoLodSwitch = 0.1f;

            profile.autoLod2Vertices = -1;
            Assert.That(TJBakeProfileBaker.Check(profile), Has.Some.Contains("vertex budget"));

            profile.autoLod2Vertices = 500;
            profile.autoLod2Switch = 0.1f;
            Assert.That(TJBakeProfileBaker.Check(profile), Has.Some.Contains("LOD2 switch"));

            // When LOD2 is disabled (0 vertices), autoLod2Switch is ignored.
            profile.autoLod2Vertices = 0;
            Assert.That(TJBakeProfileBaker.Check(profile), Is.Empty);
        }
    }
}
