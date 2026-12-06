using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;
using UnityEngine;

namespace MemoriStudios.TJBake.Entities
{
    #region Animator root
    /// <summary>One clip slot of a visual, in the order the bake wrote them.</summary>
    public struct TJBakeSlotElement : IBufferElementData
    {
        public TJBakeClip Clip;
    }

    /// <summary>What to play. Writing the slot that already plays does nothing; set <see cref="TJBakeRestart"/> to play it again from the start.</summary>
    public struct TJBakeControl : IComponentData
    {
        public int Slot;
        public float TransitionSeconds;
        // Where a looping slot starts, 0 to 1, so a crowd's walk cycles do not march in step.
        public float StartNormalizedTime;
        public float Speed;
        // Where a returning one-shot hands back to; playback writes it into Slot when it does.
        public int IdleSlot;
        public float ReturnBlendSeconds;

        public static TJBakeControl Default => new TJBakeControl
        {
            Slot = 0, TransitionSeconds = 0.25f, Speed = 1f, IdleSlot = 0, ReturnBlendSeconds = TJBakePlayback.ReturnBlendSeconds,
        };
    }

    /// <summary>Set to play the current slot again from its start. Separate so a full-struct write of the control never clears it.</summary>
    public struct TJBakeRestart : IComponentData
    {
        public bool Value;
    }

    /// <summary>Playback position. Owned by <see cref="TJBakePlaybackSystem"/>; read it, never write it.</summary>
    public struct TJBakeAnimState : IComponentData
    {
        public TJBakePlaybackState Playback;
        // The slot the control last asked for, before clamping to the slots this bake has.
        public int RequestedSlot;

        public static TJBakeAnimState Default => new TJBakeAnimState { Playback = TJBakePlaybackState.Stopped, RequestedSlot = -1 };
    }

    public struct TJBakeAnchorBlob
    {
        public int AnchorCount;
        public int FrameCount;
        // Model-space anchor transforms, frame-major: index = frame * AnchorCount + anchor.
        public BlobArray<float3x4> Matrices;
    }

    public struct TJBakeAnchors : IComponentData
    {
        public BlobAssetReference<TJBakeAnchorBlob> Blob;
    }

    /// <summary>On a mount's root: the rider prefab its saddle carries. <see cref="TJBakeEntityBuilder.Spawn"/> seats it.</summary>
    public struct TJBakeRiderPrefab : IComponentData
    {
        public Entity Value;
    }
    #endregion

    #region Meshes and attachments
    /// <summary>
    /// On every entity that draws a skinned mesh of a visual: the animator root that drives it. A LOD0 of one mesh is
    /// drawn by the root itself, which then names itself here.
    /// </summary>
    public struct TJBakeMeshLink : IComponentData
    {
        public Entity Animator;
    }

    [MaterialProperty("_GpuAnimCur")]
    public struct TJBakeCurrentRows : IComponentData
    {
        public float4 Value;
    }

    [MaterialProperty("_GpuAnimPrev")]
    public struct TJBakePreviousRows : IComponentData
    {
        public float4 Value;
    }

    /// <summary>On an attachment follower: the anchor of the animator it rides.</summary>
    public struct TJBakeAttachmentFollower : IComponentData
    {
        public Entity Animator;
        public int AnchorIndex;
    }

    /// <summary>The baked role of an attachment, on its follower and on the entity that carries its mesh.</summary>
    public struct TJBakeRole : IComponentData
    {
        public TJBakePropRole Value;
    }
    #endregion

    #region LODs on the root
    /// <summary>On a root built with <see cref="TJBakeEntityOptions.LodsOnRoot"/>: what each LOD draws, LOD0 first.</summary>
    [InternalBufferCapacity(4)]
    public struct TJBakeLodMesh : IBufferElementData
    {
        public MaterialMeshInfo Value;
    }

    /// <summary>
    /// Optional singleton: the view <see cref="TJBakeLodSystem"/> measures distance from. Without it the system reads
    /// the main camera each frame. Write it each frame for another camera.
    /// </summary>
    public struct TJBakeLodView : IComponentData
    {
        public float3 Position;
        // As Entities Graphics scales distance: 2 * tan(fov / 2) / QualitySettings.lodBias, or 2 * size / bias when orthographic.
        public float DistanceScale;
        public bool Orthographic;
        // QualitySettings.maximumLODLevel: no LOD more detailed than this one is drawn.
        public int MinLod;

        public static TJBakeLodView From(Camera camera)
        {
            LODGroupExtensions.LODParams p = LODGroupExtensions.CalculateLODParams(camera);
            return new TJBakeLodView { Position = p.cameraPos, DistanceScale = p.distanceScale, Orthographic = p.isOrtho, MinLod = QualitySettings.maximumLODLevel };
        }

        /// <summary>
        /// The LOD of <paramref name="lodCount"/> that shows at a world point. Each of <paramref name="farEdges"/> is
        /// where a LOD ends, as in <see cref="MeshLODGroupComponent.LODDistances0"/>.
        /// </summary>
        public int Pick(float3 point, float4 farEdges, int lodCount)
        {
            float distance = Orthographic ? DistanceScale : DistanceScale * math.distance(Position, point);
            int lod = math.csum((int4)(distance >= farEdges));
            return math.clamp(math.max(lod, MinLod), 0, lodCount - 1);
        }
    }
    #endregion
}
