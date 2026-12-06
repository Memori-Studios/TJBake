using System.Collections.Generic;
using MemoriStudios.TJBake.Entities;
using NUnit.Framework;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.Rendering;

namespace MemoriStudios.TJBake.Tests
{
    public class TJBakeEntityPlaybackTests
    {
        [Test]
        public void EntityOptions_CastShadowsTogglesRenderDescriptionWithoutTouchingOtherSettings()
        {
            var options = new TJBakeEntityOptions();
            Assert.That(options.CastShadows, Is.True, "shadows are on by default");
            Assert.That(options.Render.FilterSettings.ShadowCastingMode, Is.EqualTo(ShadowCastingMode.On));

            options.CastShadows = false;
            Assert.That(options.CastShadows, Is.False);
            Assert.That(options.Render.FilterSettings.ShadowCastingMode, Is.EqualTo(ShadowCastingMode.Off));
            Assert.That(options.Render.FilterSettings.ReceiveShadows, Is.True);
            Assert.That(options.Render.FilterSettings.MotionMode, Is.EqualTo(MotionVectorGenerationMode.Object));
            Assert.That(options.Render.FilterSettings.Layer, Is.EqualTo(0));
            Assert.That(options.Render.FilterSettings.RenderingLayerMask, Is.EqualTo(1u));

            options.CastShadows = true;
            Assert.That(options.CastShadows, Is.True);
            Assert.That(options.Render.FilterSettings.ShadowCastingMode, Is.EqualTo(ShadowCastingMode.On));
        }

        [Test]
        public void PlaybackSystem_PlaysTheRequestedSlotAndHandsBackToIdle()
        {
            using var world = new World("TJBake playback test");
            SystemHandle playback = world.GetOrCreateSystem<TJBakePlaybackSystem>();
            EntityManager em = world.EntityManager;
            Entity e = em.CreateEntity();
            em.AddComponentData(e, TJBakeControl.Default);
            em.AddComponentData(e, new TJBakeRestart());
            em.AddComponentData(e, TJBakeAnimState.Default);
            DynamicBuffer<TJBakeSlotElement> slots = em.AddBuffer<TJBakeSlotElement>(e);
            slots.Add(new TJBakeSlotElement { Clip = new TJBakeClip { Start = 0, Count = 10, Fps = 10, Loop = true } });
            slots.Add(new TJBakeSlotElement { Clip = new TJBakeClip { Start = 10, Count = 11, Fps = 10, ReturnToIdle = true, ReturnAt = 0.5f } });

            Tick(world, playback, 0.1f);
            Assert.That(em.GetComponentData<TJBakeAnimState>(e).Playback.CurrentSlot, Is.EqualTo(0));

            TJBakeControl control = em.GetComponentData<TJBakeControl>(e);
            control.Slot = 1;
            em.SetComponentData(e, control);
            Tick(world, playback, 0.1f);
            Assert.That(em.GetComponentData<TJBakeAnimState>(e).Playback.CurrentFrame, Is.EqualTo(11f).Within(1e-4f));

            for (int i = 0; i < 4; i++) Tick(world, playback, 0.1f);
            TJBakePlaybackState state = em.GetComponentData<TJBakeAnimState>(e).Playback;
            Assert.That(state.CurrentSlot, Is.EqualTo(0), "the one-shot hands back at returnAt");
            Assert.That(state.Previous.w, Is.GreaterThan(0f), "and blends out of it");
            Assert.That(em.GetComponentData<TJBakeControl>(e).Slot, Is.EqualTo(0), "the control reads back the idle");
        }

        [Test]
        public void MaterialSystem_WritesTheRowsOnARootThatDrawsAndOnItsChildMeshes()
        {
            using var world = new World("TJBake material test");
            SystemHandle material = world.GetOrCreateSystem<TJBakeMaterialSystem>();
            EntityManager em = world.EntityManager;
            var state = TJBakeAnimState.Default;
            state.Playback.Current = new float4(3f, 4f, 0.5f, 1f);
            state.Playback.Previous = new float4(7f, 8f, 0.25f, 0.5f);

            Entity root = em.CreateEntity();
            em.AddComponentData(root, state);
            Entity child = em.CreateEntity();
            foreach (Entity mesh in new[] { root, child })
            {
                em.AddComponentData(mesh, new TJBakeMeshLink { Animator = root });
                em.AddComponentData(mesh, new TJBakeCurrentRows());
                em.AddComponentData(mesh, new TJBakePreviousRows());
            }

            Tick(world, material, 0.1f);
            foreach (Entity mesh in new[] { root, child })
            {
                Assert.That(em.GetComponentData<TJBakeCurrentRows>(mesh).Value, Is.EqualTo(state.Playback.Current));
                Assert.That(em.GetComponentData<TJBakePreviousRows>(mesh).Value, Is.EqualTo(state.Playback.Previous));
            }
        }

        [Test]
        public void LodView_PicksAsEntitiesGraphicsDoes()
        {
            var edges = new float4(10f, 20f, float.PositiveInfinity, float.PositiveInfinity);
            var view = new TJBakeLodView { Position = float3.zero, DistanceScale = 1f };
            Assert.That(view.Pick(new float3(0f, 0f, 9.9f), edges, 3), Is.EqualTo(0));
            Assert.That(view.Pick(new float3(0f, 0f, 10f), edges, 3), Is.EqualTo(1), "a LOD ends where the next starts");
            Assert.That(view.Pick(new float3(0f, 0f, 500f), edges, 3), Is.EqualTo(2), "the last LOD never ends");

            view.DistanceScale = 2f;
            Assert.That(view.Pick(new float3(0f, 0f, 6f), edges, 3), Is.EqualTo(1), "a narrower view or a lower LOD bias switches sooner");
            view.DistanceScale = 1f;
            view.MinLod = 1;
            Assert.That(view.Pick(new float3(0f, 0f, 1f), edges, 3), Is.EqualTo(1), "maximumLODLevel hides the detailed LODs");
            view.MinLod = 9;
            Assert.That(view.Pick(new float3(0f, 0f, 1f), edges, 3), Is.EqualTo(2));
            view = new TJBakeLodView { DistanceScale = 15f, Orthographic = true };
            Assert.That(view.Pick(new float3(0f, 0f, 900f), edges, 3), Is.EqualTo(1), "orthographic: the view's size alone");
        }

        [Test]
        public void LodSystem_DrawsTheLodForTheViewDistance()
        {
            using var world = new World("TJBake LOD test");
            SystemHandle lods = world.GetOrCreateSystem<TJBakeLodSystem>();
            EntityManager em = world.EntityManager;
            em.CreateSingleton(new TJBakeLodView { Position = float3.zero, DistanceScale = 1f });

            var near = Unit(em, new float3(0f, 0f, 5f));
            var far = Unit(em, new float3(0f, 0f, 50f));
            Tick(world, lods, 0.1f);
            Assert.That(em.GetComponentData<MaterialMeshInfo>(near).Mesh, Is.EqualTo(MeshOf(0).Mesh));
            Assert.That(em.GetComponentData<MaterialMeshInfo>(far).Mesh, Is.EqualTo(MeshOf(2).Mesh));

            em.SetComponentData(near, new LocalToWorld { Value = float4x4.Translate(new float3(0f, 0f, 15f)) });
            Tick(world, lods, 0.1f);
            Assert.That(em.GetComponentData<MaterialMeshInfo>(near).Mesh, Is.EqualTo(MeshOf(1).Mesh));

            static Entity Unit(EntityManager em, float3 position)
            {
                Entity e = em.CreateEntity();
                // The reference point is a metre above the root, so the distance is measured to it and not to the root.
                em.AddComponentData(e, new LocalToWorld { Value = float4x4.Translate(position - new float3(0f, 1f, 0f)) });
                em.AddComponentData(e, new MeshLODGroupComponent
                {
                    LODDistances0 = new float4(10f, 20f, float.PositiveInfinity, float.PositiveInfinity),
                    LODDistances1 = new float4(float.PositiveInfinity),
                    LocalReferencePoint = new float3(0f, 1f, 0f),
                });
                em.AddComponentData(e, MeshOf(2));
                DynamicBuffer<TJBakeLodMesh> meshes = em.AddBuffer<TJBakeLodMesh>(e);
                for (int i = 0; i < 3; i++) meshes.Add(new TJBakeLodMesh { Value = MeshOf(i) });
                return e;
            }

            static MaterialMeshInfo MeshOf(int lod) => new MaterialMeshInfo(new BatchMaterialID { value = 1 }, new BatchMeshID { value = (uint)(10 + lod) });
        }

        [Test]
        public void Build_DrawsASingleMeshLod0FromTheRoot()
        {
            using var rig = new BuildRig();
            TJBakeEntityHandle one = rig.Build(lods: 1, meshesPerLod: 1);
            Assert.That(rig.Em.GetBuffer<LinkedEntityGroup>(one.Prefab).Length, Is.EqualTo(1), "no LODs, one mesh: the unit is one entity");
            Assert.That(rig.Em.HasComponent<MaterialMeshInfo>(one.Prefab));
            Assert.That(rig.Em.HasComponent<TJBakeCurrentRows>(one.Prefab));
            Assert.That(rig.Em.GetComponentData<TJBakeMeshLink>(one.Prefab).Animator, Is.EqualTo(one.Prefab));

            TJBakeEntityHandle three = rig.Build(lods: 3, meshesPerLod: 1);
            DynamicBuffer<LinkedEntityGroup> group = rig.Em.GetBuffer<LinkedEntityGroup>(three.Prefab);
            Assert.That(group.Length, Is.EqualTo(3), "the root draws LOD0; LOD1 and LOD2 are children");
            Assert.That(rig.Em.GetComponentData<MeshLODComponent>(three.Prefab).LODMask, Is.EqualTo(1));
            Assert.That(rig.Em.GetComponentData<MeshLODComponent>(three.Prefab).Group, Is.EqualTo(three.Prefab));
            Assert.That(rig.Em.GetComponentData<MeshLODComponent>(group[1].Value).LODMask, Is.EqualTo(2));
            Assert.That(rig.Em.GetComponentData<Parent>(group[2].Value).Value, Is.EqualTo(three.Prefab));
            Assert.That(rig.Em.HasComponent<TJBakeLodMesh>(three.Prefab), Is.False, "LodsOnRoot is off unless asked for");

            TJBakeEntityHandle two = rig.Build(lods: 1, meshesPerLod: 2);
            Assert.That(rig.Em.GetBuffer<LinkedEntityGroup>(two.Prefab).Length, Is.EqualTo(3), "a LOD0 of several meshes stays on children");
            Assert.That(rig.Em.HasComponent<MaterialMeshInfo>(two.Prefab), Is.False);
        }

        [Test]
        public void Build_LodsOnRoot_MakesOneEntityThatHoldsEveryLod()
        {
            using var rig = new BuildRig();
            var options = new TJBakeEntityOptions { LodsOnRoot = true };
            TJBakeEntityHandle built = rig.Build(lods: 3, meshesPerLod: 1, options);
            Assert.That(rig.Em.GetBuffer<LinkedEntityGroup>(built.Prefab).Length, Is.EqualTo(1));
            DynamicBuffer<TJBakeLodMesh> meshes = rig.Em.GetBuffer<TJBakeLodMesh>(built.Prefab);
            Assert.That(meshes.Length, Is.EqualTo(3));
            Assert.That(meshes[0].Value.Mesh, Is.Not.EqualTo(meshes[2].Value.Mesh));
            Assert.That(rig.Em.GetComponentData<MaterialMeshInfo>(built.Prefab).Mesh, Is.EqualTo(meshes[0].Value.Mesh));
            Assert.That(rig.Em.HasComponent<MeshLODComponent>(built.Prefab), Is.False, "Entities Graphics leaves the choice to TJBakeLodSystem");
            Assert.That(rig.Em.HasComponent<MeshLODGroupComponent>(built.Prefab), "the switch distances, and the group props hide by");
            Assert.That(built.Meshes.Count, Is.EqualTo(3), "every LOD's mesh is unregistered with the handle");

            TJBakeEntityHandle several = rig.Build(lods: 2, meshesPerLod: 2, options);
            Assert.That(rig.Em.GetBuffer<LinkedEntityGroup>(several.Prefab).Length, Is.EqualTo(5), "LODs of several meshes keep an entity each");
            Assert.That(rig.Em.HasComponent<TJBakeLodMesh>(several.Prefab), Is.False);
        }

        // A world that draws, and visuals built in code: a triangle per mesh.
        private sealed class BuildRig : System.IDisposable
        {
            private readonly World _world = new World("TJBake build test");
            private readonly List<TJBakeEntityHandle> _handles = new();
            private readonly List<Object> _owned = new();
            public EntityManager Em => _world.EntityManager;

            public BuildRig()
            {
                if (!EntitiesGraphicsSystem.EntitiesGraphicsEnabled) Assert.Ignore("Entities Graphics is off here (no SRP, or -nographics).");
                _world.CreateSystemManaged<EntitiesGraphicsSystem>();
            }

            public TJBakeEntityHandle Build(int lods, int meshesPerLod, TJBakeEntityOptions options = null)
            {
                var material = new Material(Shader.Find("Hidden/Internal-Colored"));
                _owned.Add(material);
                var visual = new TJBakeVisual { Name = "test", SkinnedMaterials = new[] { material }, LodSwitch = new[] { 0.5f, 0.1f } };
                visual.Slots.Add(new TJBakeSlot { Count = 10, Fps = 10f, Loop = true });
                var variant = new TJBakeVariant();
                for (int lod = 0; lod < lods; lod++)
                {
                    var level = new TJBakeLod();
                    for (int i = 0; i < meshesPerLod; i++)
                    {
                        var mesh = new Mesh { vertices = new[] { Vector3.zero, Vector3.up, Vector3.right }, triangles = new[] { 0, 1, 2 } };
                        _owned.Add(mesh);
                        level.Meshes.Add(new TJBakeMeshRef { Mesh = mesh, Bounds = new Bounds(Vector3.up, Vector3.one * 2f) });
                    }
                    variant.Lods.Add(level);
                }
                visual.Variants.Add(variant);
                TJBakeEntityHandle handle = TJBakeEntityBuilder.Build(Em, visual, options: options);
                _handles.Add(handle);
                return handle;
            }

            public void Dispose()
            {
                foreach (TJBakeEntityHandle handle in _handles) handle.Dispose(Em);
                foreach (Object o in _owned) Object.DestroyImmediate(o);
                _world.Dispose();
            }
        }

        private static void Tick(World world, SystemHandle system, float dt)
        {
            world.SetTime(new TimeData(world.Time.ElapsedTime + dt, dt));
            system.Update(world.Unmanaged);
            world.EntityManager.CompleteAllTrackedJobs();
        }
    }
}
