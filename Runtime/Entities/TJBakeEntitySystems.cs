using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;
using Unity.Transforms;
using UnityEngine;

namespace MemoriStudios.TJBake.Entities
{
    #region Playback
    /// <summary>Advances every animator root by the rules in <see cref="TJBakePlayback"/>.</summary>
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateBefore(typeof(TransformSystemGroup))]
    [RequireMatchingQueriesForUpdate]
    [BurstCompile]
    public partial struct TJBakePlaybackSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            new PlaybackJob { DeltaTime = SystemAPI.Time.DeltaTime }.ScheduleParallel();
        }

        private struct BufferClips : ITJBakeClips
        {
            public DynamicBuffer<TJBakeSlotElement> Buffer;
            public int Count => Buffer.Length;
            public TJBakeClip this[int index] => Buffer[index].Clip;
        }

        [BurstCompile]
        public partial struct PlaybackJob : IJobEntity
        {
            public float DeltaTime;

            private void Execute(ref TJBakeControl control, ref TJBakeRestart restart, ref TJBakeAnimState anim, in DynamicBuffer<TJBakeSlotElement> slots)
            {
                var clips = new BufferClips { Buffer = slots };
                if (clips.Count == 0) return;
                if (control.Slot != anim.RequestedSlot || restart.Value)
                {
                    anim.RequestedSlot = control.Slot;
                    restart.Value = false;
                    TJBakePlayback.Play(ref anim.Playback, clips, control.Slot, control.TransitionSeconds, control.StartNormalizedTime);
                }
                if (TJBakePlayback.Step(ref anim.Playback, clips, DeltaTime, control.Speed, control.IdleSlot, control.ReturnBlendSeconds))
                {
                    // The idle becomes the request, so the game reads what plays and the next frame sees no change.
                    control.Slot = anim.Playback.CurrentSlot;
                    anim.RequestedSlot = control.Slot;
                }
            }
        }
    }
    #endregion

    #region Copy to meshes
    /// <summary>Copies each animator's state vectors onto its mesh entities' per-instance material properties.</summary>
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateBefore(typeof(TransformSystemGroup))]
    [UpdateAfter(typeof(TJBakePlaybackSystem))]
    [RequireMatchingQueriesForUpdate]
    [BurstCompile]
    public partial struct TJBakeMaterialSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            new OwnJob().ScheduleParallel();
            new CopyJob { States = SystemAPI.GetComponentLookup<TJBakeAnimState>(true) }.ScheduleParallel();
        }

        // A root that draws its own mesh has the state beside the rows: no lookup.
        [BurstCompile]
        public partial struct OwnJob : IJobEntity
        {
            private void Execute(in TJBakeAnimState anim, ref TJBakeCurrentRows current, ref TJBakePreviousRows previous)
            {
                current.Value = anim.Playback.Current;
                previous.Value = anim.Playback.Previous;
            }
        }

        [BurstCompile]
        [WithNone(typeof(TJBakeAnimState))]
        public partial struct CopyJob : IJobEntity
        {
            [ReadOnly] public ComponentLookup<TJBakeAnimState> States;

            private void Execute(in TJBakeMeshLink link, ref TJBakeCurrentRows current, ref TJBakePreviousRows previous)
            {
                if (!States.TryGetComponent(link.Animator, out TJBakeAnimState anim)) return;
                current.Value = anim.Playback.Current;
                previous.Value = anim.Playback.Previous;
            }
        }
    }
    #endregion

    #region Attachments
    /// <summary>Moves each attachment follower to its anchor's blended model-space transform for this frame.</summary>
    [UpdateInGroup(typeof(SimulationSystemGroup))]
    [UpdateBefore(typeof(TransformSystemGroup))]
    [UpdateAfter(typeof(TJBakePlaybackSystem))]
    [RequireMatchingQueriesForUpdate]
    [BurstCompile]
    public partial struct TJBakeAttachmentSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            new FollowJob
            {
                States = SystemAPI.GetComponentLookup<TJBakeAnimState>(true),
                Anchors = SystemAPI.GetComponentLookup<TJBakeAnchors>(true),
            }.ScheduleParallel();
        }

        [BurstCompile]
        public partial struct FollowJob : IJobEntity
        {
            [ReadOnly] public ComponentLookup<TJBakeAnimState> States;
            [ReadOnly] public ComponentLookup<TJBakeAnchors> Anchors;

            private void Execute(in TJBakeAttachmentFollower follower, ref LocalTransform transform)
            {
                if (!States.TryGetComponent(follower.Animator, out TJBakeAnimState anim)) return;
                if (!Anchors.TryGetComponent(follower.Animator, out TJBakeAnchors anchors) || !anchors.Blob.IsCreated) return;
                ref TJBakeAnchorBlob blob = ref anchors.Blob.Value;
                if (follower.AnchorIndex < 0 || follower.AnchorIndex >= blob.AnchorCount || blob.FrameCount == 0) return;

                float3x4 m = Sample(ref blob, follower.AnchorIndex, anim.Playback.Current);
                if (anim.Playback.Previous.w > 0f)
                    m = TJBakePlayback.Lerp(m, Sample(ref blob, follower.AnchorIndex, anim.Playback.Previous), anim.Playback.Previous.w);
                transform.Position = m.c3;
                transform.Rotation = quaternion.LookRotationSafe(m.c2, m.c1);
                // The anchor matrix carries the bake's root scale; props were baked at scale 1.
                transform.Scale = math.length(m.c0);
            }

            private static float3x4 Sample(ref TJBakeAnchorBlob blob, int anchor, float4 vector)
            {
                int2 rows = TJBakePlayback.AnchorRows(vector, blob.FrameCount);
                return TJBakePlayback.Lerp(blob.Matrices[rows.x * blob.AnchorCount + anchor], blob.Matrices[rows.y * blob.AnchorCount + anchor], vector.z);
            }
        }
    }
    #endregion

    #region LODs on the root
    /// <summary>
    /// Picks the mesh each root built with <see cref="TJBakeEntityOptions.LodsOnRoot"/> draws, by the distance rule
    /// Entities Graphics uses for its LOD groups, from one view: <see cref="TJBakeLodView"/>, or the main camera.
    /// </summary>
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    [UpdateBefore(typeof(EntitiesGraphicsSystem))]
    public partial struct TJBakeLodSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<TJBakeLodMesh>();
        }

        public void OnUpdate(ref SystemState state)
        {
            if (!SystemAPI.TryGetSingleton(out TJBakeLodView view))
            {
                Camera camera = Camera.main;
                if (camera == null) return;
                view = TJBakeLodView.From(camera);
            }
            new PickJob { View = view }.ScheduleParallel();
        }

        [BurstCompile]
        public partial struct PickJob : IJobEntity
        {
            public TJBakeLodView View;

            private void Execute(in LocalToWorld transform, in MeshLODGroupComponent group, in DynamicBuffer<TJBakeLodMesh> lods, ref MaterialMeshInfo drawn)
            {
                if (lods.Length == 0) return;
                drawn = lods[View.Pick(math.transform(transform.Value, group.LocalReferencePoint), group.LODDistances0, lods.Length)].Value;
            }
        }
    }
    #endregion
}
