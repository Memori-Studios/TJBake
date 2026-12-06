using System;
using System.Collections.Generic;
using MemoriStudios.TJBake;
using MemoriStudios.TJBake.Entities;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TJBakeBench
{
    /// <summary>One way of drawing the crowd. The runner only grows, shrinks and ticks it.</summary>
    public interface IBenchCrowd : IDisposable
    {
        int Count { get; }
        int VerticesPerUnit { get; }
        void Resize(int count);
        // Called from LateUpdate, after the entity simulation has moved the units.
        void LateTick();
    }

    /// <summary>A square grid, 1.5 m apart, centred on the origin.</summary>
    public static class BenchLayout
    {
        public const float Spacing = 1.5f;

        public static int Columns(int count) => math.max(1, (int)math.ceil(math.sqrt(count)));

        public static float Extent(int count) => Columns(count) * Spacing;

        public static float3 Home(int index, int count)
        {
            int cols = Columns(count);
            float half = (cols - 1) * Spacing * 0.5f;
            return new float3(index % cols * Spacing - half, 0f, index / cols * Spacing - half);
        }

        // A fixed scatter of phases, so a crowd's walk cycles and circles never march in step.
        public static float Phase(int index) => math.frac(math.sin(index * 12.9898f) * 43758.5453f);
    }

    /// <summary>The package's Entities host: one baked folder, built once, instantiated per unit.</summary>
    public sealed class TJBakeCrowd : IBenchCrowd
    {
        private readonly EntityManager _em;
        private readonly TJBakeEntityHandle _handle;
        private NativeList<Entity> _units;

        public int Count => _units.Length;
        public int VerticesPerUnit { get; }
        public bool BonesPacked { get; }

        public TJBakeCrowd(string folder, bool outlinePass, bool shadowPass, bool lodsOnRoot, bool packBones)
        {
            _em = World.DefaultGameObjectInjectionWorld.EntityManager;
            var owned = new List<Object>();
            TJBakeVisual visual = TJBakeVisualLoader.Load(folder, owned, packBones: packBones);
            BonesPacked = visual.BonesPacked;
            if (!outlinePass) visual.SetOutlinePassEnabled(false);
            var options = new TJBakeEntityOptions { CastShadows = shadowPass, LodsOnRoot = lodsOnRoot };
            _handle = TJBakeEntityBuilder.Build(_em, visual, options: options);
            _handle.OwnedObjects.AddRange(owned);
            _em.AddComponentData(_handle.Prefab, new BenchHome());
            foreach (TJBakeMeshRef m in visual.Variants[0].Lods[0].Meshes) VerticesPerUnit += m.Mesh.vertexCount;
            _units = new NativeList<Entity>(Allocator.Persistent);
        }

        public void Resize(int count)
        {
            int had = _units.Length;
            if (count > had)
            {
                NativeArray<Entity> spawned = _em.Instantiate(_handle.Prefab, count - had, Allocator.Temp);
                _units.AddRange(spawned);
                for (int i = 0; i < spawned.Length; i++)
                {
                    TJBakeControl control = _em.GetComponentData<TJBakeControl>(spawned[i]);
                    control.StartNormalizedTime = BenchLayout.Phase(had + i + 7);
                    _em.SetComponentData(spawned[i], control);
                }
                spawned.Dispose();
            }
            else if (count < had)
            {
                _em.DestroyEntity(_units.AsArray().GetSubArray(count, had - count));
                _units.ResizeUninitialized(count);
            }
            for (int i = 0; i < count; i++)
                _em.SetComponentData(_units[i], new BenchHome { Position = BenchLayout.Home(i, count), Phase = BenchLayout.Phase(i) * math.PI * 2f });
        }

        public void LateTick() { }

        public void Dispose()
        {
            if (World.DefaultGameObjectInjectionWorld != null && World.DefaultGameObjectInjectionWorld.IsCreated)
            {
                if (_units.Length > 0) _em.DestroyEntity(_units.AsArray());
                _handle.Dispose(_em);
            }
            if (_units.IsCreated) _units.Dispose();
        }
    }

    /// <summary>
    /// The baseline from the comparison video: an entity holds the data and moves, and a companion GameObject with an
    /// Animator and a SkinnedMeshRenderer draws it, its transform copied from the entity on the main thread each frame.
    /// </summary>
    public sealed class GameObjectCrowd : IBenchCrowd
    {
        private static readonly int WalkState = Animator.StringToHash("Walk");
        private readonly EntityManager _em;
        private readonly GameObject _prefab;
        private readonly EntityArchetype _archetype;
        private readonly List<Entity> _entities = new();
        private readonly List<Transform> _transforms = new();

        public int Count => _entities.Count;
        public int VerticesPerUnit { get; }

        public GameObjectCrowd(GameObject prefab)
        {
            _em = World.DefaultGameObjectInjectionWorld.EntityManager;
            _prefab = prefab;
            _archetype = _em.CreateArchetype(typeof(LocalTransform), typeof(LocalToWorld), typeof(BenchHome));
            VerticesPerUnit = prefab.GetComponentInChildren<SkinnedMeshRenderer>().sharedMesh.vertexCount;
        }

        public void Resize(int count)
        {
            while (_entities.Count < count)
            {
                int i = _entities.Count;
                Entity e = _em.CreateEntity(_archetype);
                _em.SetComponentData(e, LocalTransform.Identity);
                GameObject go = Object.Instantiate(_prefab);
                go.GetComponent<Animator>().Play(WalkState, 0, BenchLayout.Phase(i + 7));
                _entities.Add(e);
                _transforms.Add(go.transform);
            }
            while (_entities.Count > count)
            {
                int last = _entities.Count - 1;
                _em.DestroyEntity(_entities[last]);
                Object.Destroy(_transforms[last].gameObject);
                _entities.RemoveAt(last);
                _transforms.RemoveAt(last);
            }
            for (int i = 0; i < count; i++)
                _em.SetComponentData(_entities[i], new BenchHome { Position = BenchLayout.Home(i, count), Phase = BenchLayout.Phase(i) * math.PI * 2f });
        }

        public void LateTick()
        {
            for (int i = 0; i < _entities.Count; i++)
            {
                LocalTransform t = _em.GetComponentData<LocalTransform>(_entities[i]);
                _transforms[i].SetPositionAndRotation(t.Position, t.Rotation);
            }
        }

        public void Dispose()
        {
            foreach (Transform t in _transforms) if (t != null) Object.Destroy(t.gameObject);
            _transforms.Clear();
            if (World.DefaultGameObjectInjectionWorld != null && World.DefaultGameObjectInjectionWorld.IsCreated)
                foreach (Entity e in _entities) _em.DestroyEntity(e);
            _entities.Clear();
        }
    }
}
