using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;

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

    /// <summary>
    /// Optional singleton, off when absent. Units farther than <see cref="Distance"/> from <see cref="ViewPosition"/>
    /// show whole baked frames (<see cref="TJBakePlayback.Snap"/>), which halves the shader's bone loads. The game
    /// writes the camera's position each frame. A distance of 0 or less snaps nothing.
    /// </summary>
    public struct TJBakeFarSnap : IComponentData
    {
        public float3 ViewPosition;
        public float Distance;
    }

    /// <summary>On a mount's root: the rider prefab its saddle carries. <see cref="TJBakeEntityBuilder.Spawn"/> seats it.</summary>
    public struct TJBakeRiderPrefab : IComponentData
    {
        public Entity Value;
    }
    #endregion

    #region Meshes and attachments
    /// <summary>On every skinned mesh entity of a visual: the animator root that drives it.</summary>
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
}
