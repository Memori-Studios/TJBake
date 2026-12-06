using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.Rendering;

namespace MemoriStudios.TJBake.Entities
{
    /// <summary>How the builder draws and lays out a visual. The defaults suit most projects.</summary>
    public sealed class TJBakeEntityOptions
    {
        public RenderMeshDescription Render = new RenderMeshDescription(ShadowCastingMode.On, receiveShadows: true,
            motionVectorGenerationMode: MotionVectorGenerationMode.Object, layer: 0, renderingLayerMask: 1);

        /// <summary>
        /// False sets <see cref="ShadowCastingMode.Off"/> on <see cref="Render"/> so no ShadowCaster draw is issued,
        /// avoiding the full-vertex shadow draw that <c>_UnitShadowOff</c> still pays. True by default.
        /// </summary>
        public bool CastShadows
        {
            get => Render.FilterSettings.ShadowCastingMode != ShadowCastingMode.Off;
            set => Render.FilterSettings.ShadowCastingMode = value ? ShadowCastingMode.On : ShadowCastingMode.Off;
        }
        // True draws every LOD from the root entity, for a variant whose LODs are one mesh each: one entity a unit
        // instead of one per LOD. TJBakeLodSystem picks the mesh by the distance to one view (the main camera, or
        // TJBakeLodView), so a second camera shows that view's LOD. False leaves the choice to Entities Graphics.
        public bool LodsOnRoot;

        // True puts that attachment's mesh on a child of its follower instead of on the follower itself.
        public Func<TJBakeAttachment, bool> MeshOnChild;

        // Called once per attachment with the entity that carries its mesh, so a game can add its own components by role or tag.
        public Action<EntityManager, Entity, TJBakeAttachment> AttachmentBuilt;
    }

    /// <summary>Turns a loaded <see cref="TJBakeVisual"/> into a prefab entity that animates on Entities Graphics.</summary>
    public static class TJBakeEntityBuilder
    {
        private static readonly TJBakeEntityOptions DefaultOptions = new();

        /// <summary>
        /// Builds one variant, and its rider when the visual has one, as prefab entities. Needs a world with an
        /// <see cref="EntitiesGraphicsSystem"/>. Drop everything it made with <see cref="TJBakeEntityHandle.Dispose"/>.
        /// </summary>
        public static TJBakeEntityHandle Build(EntityManager em, TJBakeVisual visual, int variant = 0, int riderVariant = 0, TJBakeEntityOptions options = null)
        {
            if (visual == null) throw new ArgumentNullException(nameof(visual));
            options ??= DefaultOptions;
            var handle = new TJBakeEntityHandle();
            try
            {
                handle.Prefab = BuildOne(em, visual, variant, options, handle, out handle.Anchors);
                if (visual.Rider != null)
                {
                    handle.RiderPrefab = BuildOne(em, visual.Rider, riderVariant, options, handle, out handle.RiderAnchors);
                    // The rider prefab stays outside the mount's LinkedEntityGroup, so every spawned mount can seat its own copy.
                    em.AddComponentData(handle.Prefab, new TJBakeRiderPrefab { Value = handle.RiderPrefab });
                }
            }
            catch
            {
                handle.Dispose(em);
                throw;
            }
            return handle;
        }

        /// <summary>Instantiates a built prefab and seats a copy of its rider on its saddle, so destroying the mount destroys the rider.</summary>
        public static Entity Spawn(EntityManager em, Entity prefab)
        {
            Entity instance = em.Instantiate(prefab);
            if (!em.HasComponent<TJBakeRiderPrefab>(instance)) return instance;
            Entity riderPrefab = em.GetComponentData<TJBakeRiderPrefab>(instance).Value;
            Entity saddle = FindSaddle(em, instance);
            if (saddle == Entity.Null || !em.Exists(riderPrefab)) return instance;

            Entity rider = em.Instantiate(riderPrefab);
            em.AddComponentData(rider, new Parent { Value = saddle });
            NativeArray<LinkedEntityGroup> riderGroup = em.GetBuffer<LinkedEntityGroup>(rider).ToNativeArray(Allocator.Temp);
            em.GetBuffer<LinkedEntityGroup>(instance).AddRange(riderGroup);
            riderGroup.Dispose();
            return instance;
        }

        private static Entity FindSaddle(EntityManager em, Entity instance)
        {
            foreach (LinkedEntityGroup link in em.GetBuffer<LinkedEntityGroup>(instance))
            {
                if (em.HasComponent<TJBakeAttachmentFollower>(link.Value) && em.HasComponent<TJBakeRole>(link.Value)
                    && em.GetComponentData<TJBakeRole>(link.Value).Value == TJBakePropRole.Saddle) return link.Value;
            }
            return Entity.Null;
        }

        private static Entity BuildOne(EntityManager em, TJBakeVisual visual, int variantIndex, TJBakeEntityOptions options, TJBakeEntityHandle handle,
            out BlobAssetReference<TJBakeAnchorBlob> anchorBlob)
        {
            var graphics = em.World.GetExistingSystemManaged<EntitiesGraphicsSystem>();
            if (graphics == null) throw new InvalidOperationException("No EntitiesGraphicsSystem in this world.");
            if (visual.Variants.Count == 0) throw new ArgumentException($"{visual.Name}: a visual needs at least one variant.");
            TJBakeVariant variant = visual.Variants[math.clamp(variantIndex, 0, visual.Variants.Count - 1)];
            if (variant.Lods.Count == 0 || variant.Lods[0].Meshes.Count == 0) throw new ArgumentException($"{visual.Name}: a variant needs a LOD0 with a mesh.");

            anchorBlob = BuildAnchorBlob(visual);

            Entity root = em.CreateEntity();
            em.AddComponent<Prefab>(root);
            em.AddComponentData(root, LocalTransform.Identity);
            em.AddComponentData(root, new LocalToWorld { Value = float4x4.identity });
            em.AddComponentData(root, TJBakeControl.Default);
            em.AddComponentData(root, new TJBakeRestart());
            em.AddComponentData(root, TJBakeAnimState.Default);
            em.AddComponentData(root, new TJBakeAnchors { Blob = anchorBlob });
            DynamicBuffer<TJBakeSlotElement> slots = em.AddBuffer<TJBakeSlotElement>(root);
            foreach (TJBakeSlot slot in visual.Slots) slots.Add(new TJBakeSlotElement { Clip = TJBakeClip.From(slot) });

            var linked = new List<Entity> { root };
            int lodCount = variant.Lods.Count;
            bool useLod = lodCount > 1;
            if (useLod) em.AddComponentData(root, LodGroup(variant, visual.LodSwitch));

            var skinnedIds = new BatchMaterialID[visual.SkinnedMaterials.Length];
            for (int i = 0; i < skinnedIds.Length; i++) skinnedIds[i] = Register(graphics, visual.SkinnedMaterials[i], handle);
            var rigidIds = new BatchMaterialID[visual.RigidMaterials.Length];
            for (int i = 0; i < rigidIds.Length; i++) rigidIds[i] = Register(graphics, visual.RigidMaterials[i], handle);

            if (useLod && options.LodsOnRoot && variant.Lods.TrueForAll(l => l.Meshes.Count == 1))
            {
                var perLod = new MaterialMeshInfo[lodCount];
                Bounds bounds = variant.Lods[0].Meshes[0].Bounds;
                for (int lod = 0; lod < lodCount; lod++)
                {
                    TJBakeMeshRef meshRef = variant.Lods[lod].Meshes[0];
                    perLod[lod] = Info(graphics, handle, meshRef.Mesh, skinnedIds[Index(meshRef.MaterialIndex, skinnedIds.Length)]);
                    bounds.Encapsulate(meshRef.Bounds);
                }
                AddSkinned(em, options, root, root, perLod[0], bounds);
                DynamicBuffer<TJBakeLodMesh> lodMeshes = em.AddBuffer<TJBakeLodMesh>(root);
                foreach (MaterialMeshInfo info in perLod) lodMeshes.Add(new TJBakeLodMesh { Value = info });
            }
            else
            {
                for (int lod = 0; lod < lodCount; lod++)
                {
                    foreach (TJBakeMeshRef meshRef in variant.Lods[lod].Meshes)
                    {
                        // A LOD0 of one mesh is drawn by the root itself: one entity fewer to move and to copy state to.
                        Entity mesh = lod == 0 && variant.Lods[0].Meshes.Count == 1 ? root : Child(em, root);
                        AddSkinned(em, options, mesh, root, Info(graphics, handle, meshRef.Mesh, skinnedIds[Index(meshRef.MaterialIndex, skinnedIds.Length)]), meshRef.Bounds);
                        if (useLod) em.AddComponentData(mesh, new MeshLODComponent { Group = root, ParentGroup = Entity.Null, LODMask = 1 << lod });
                        if (mesh != root) linked.Add(mesh);
                    }
                }
            }

            foreach (TJBakeAttachment attachment in variant.Attachments)
            {
                Entity follower = Child(em, root);
                em.AddComponentData(follower, new TJBakeAttachmentFollower { Animator = root, AnchorIndex = attachment.AnchorIndex });
                em.AddComponentData(follower, new TJBakeRole { Value = attachment.Role });
                linked.Add(follower);

                Entity meshHolder = follower;
                if (options.MeshOnChild != null && options.MeshOnChild(attachment))
                {
                    meshHolder = Child(em, follower);
                    em.AddComponentData(meshHolder, new TJBakeRole { Value = attachment.Role });
                    linked.Add(meshHolder);
                }
                AddRender(em, options, meshHolder, Info(graphics, handle, attachment.Mesh, rigidIds[Index(attachment.MaterialIndex, rigidIds.Length)]), attachment.Bounds);
                if (useLod) em.AddComponentData(meshHolder, new MeshLODComponent { Group = root, ParentGroup = Entity.Null, LODMask = attachment.LodMask });
                options.AttachmentBuilt?.Invoke(em, meshHolder, attachment);
            }

            DynamicBuffer<LinkedEntityGroup> group = em.AddBuffer<LinkedEntityGroup>(root);
            foreach (Entity e in linked) group.Add(new LinkedEntityGroup { Value = e });
            return root;
        }

        private static Entity Child(EntityManager em, Entity parent)
        {
            Entity e = em.CreateEntity();
            em.AddComponent<Prefab>(e);
            em.AddComponentData(e, LocalTransform.Identity);
            em.AddComponentData(e, new LocalToWorld { Value = float4x4.identity });
            em.AddComponentData(e, new Parent { Value = parent });
            return e;
        }

        private static int Index(int wanted, int count) => count == 0 ? 0 : math.clamp(wanted, 0, count - 1);

        private static BatchMaterialID Register(EntitiesGraphicsSystem graphics, Material material, TJBakeEntityHandle handle)
        {
            BatchMaterialID id = graphics.RegisterMaterial(material);
            handle.Materials.Add(id);
            return id;
        }

        private static MaterialMeshInfo Info(EntitiesGraphicsSystem graphics, TJBakeEntityHandle handle, Mesh mesh, BatchMaterialID material)
        {
            BatchMeshID meshId = graphics.RegisterMesh(mesh);
            handle.Meshes.Add(meshId);
            return new MaterialMeshInfo(material, meshId);
        }

        private static void AddSkinned(EntityManager em, TJBakeEntityOptions options, Entity entity, Entity animator, MaterialMeshInfo info, Bounds bounds)
        {
            em.AddComponentData(entity, new TJBakeMeshLink { Animator = animator });
            em.AddComponentData(entity, new TJBakeCurrentRows());
            em.AddComponentData(entity, new TJBakePreviousRows());
            AddRender(em, options, entity, info, bounds);
        }

        private static void AddRender(EntityManager em, TJBakeEntityOptions options, Entity entity, MaterialMeshInfo info, Bounds bounds)
        {
            RenderMeshUtility.AddComponents(entity, em, options.Render, info);
            // AddComponents writes the bind-pose box; the animation-inclusive one goes on top so culling never clips a pose.
            em.SetComponentData(entity, new RenderBounds { Value = new AABB { Center = bounds.center, Extents = bounds.extents } });
        }

        // Entities Graphics stores the far edge of each LOD as a distance: size / screen height, as its LODGroup baker does.
        private static MeshLODGroupComponent LodGroup(TJBakeVariant variant, float[] lodSwitch)
        {
            Bounds union = variant.Lods[0].Meshes[0].Bounds;
            foreach (TJBakeMeshRef m in variant.Lods[0].Meshes) union.Encapsulate(m.Bounds);
            float size = math.cmax(union.size);
            var distances = new float4(float.PositiveInfinity);
            for (int i = 0; i < variant.Lods.Count - 1 && i < 4; i++)
            {
                float height = i < lodSwitch.Length ? lodSwitch[i] : 0.01f;
                distances[i] = size / math.max(height, 0.0001f);
            }
            return new MeshLODGroupComponent
            {
                ParentGroup = Entity.Null,
                ParentMask = 0,
                LODDistances0 = distances,
                LODDistances1 = new float4(float.PositiveInfinity),
                LocalReferencePoint = union.center,
            };
        }

        private static BlobAssetReference<TJBakeAnchorBlob> BuildAnchorBlob(TJBakeVisual visual)
        {
            using var builder = new BlobBuilder(Allocator.Temp);
            ref TJBakeAnchorBlob blob = ref builder.ConstructRoot<TJBakeAnchorBlob>();
            int count = visual.AnchorCount;
            int frames = count > 0 ? visual.AnchorMatrices.Length / count : 0;
            blob.AnchorCount = count;
            blob.FrameCount = frames;
            BlobBuilderArray<float3x4> array = builder.Allocate(ref blob.Matrices, frames * count);
            for (int i = 0; i < frames * count; i++) array[i] = visual.AnchorMatrices[i];
            return builder.CreateBlobAssetReference<TJBakeAnchorBlob>(Allocator.Persistent);
        }
    }
}
