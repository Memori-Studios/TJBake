using System.Collections.Generic;
using Unity.Mathematics;

namespace MemoriStudios.TJBake
{
    /// <summary>Playback position of one visual, outside any ECS. The vectors are what the shader reads.</summary>
    public struct TJBakePlaybackState
    {
        public int CurrentSlot;
        // Absolute row in the matrix texture, fractional between rows.
        public float CurrentFrame;
        public int PrevSlot;
        public float PrevFrame;
        public float BlendLeft;
        public float BlendTotal;
        public bool Returned;
        // (rowA, rowB, lerp, enabled) and (rowA, rowB, lerp, weight of the previous clip).
        public float4 Current;
        public float4 Previous;

        public static TJBakePlaybackState Stopped => new TJBakePlaybackState { CurrentSlot = -1, PrevSlot = -1 };
    }

    /// <summary>One slot's frame range and how it plays, unmanaged so a Burst job can play it.</summary>
    public struct TJBakeClip
    {
        public int Start;
        public int Count;
        public float Fps;
        public bool Loop;
        public bool ReturnToIdle;
        public float ReturnAt;

        public static TJBakeClip From(TJBakeSlot slot) => new TJBakeClip
        {
            Start = slot.Start, Count = slot.Count, Fps = slot.Fps, Loop = slot.Loop, ReturnToIdle = slot.ReturnToIdle, ReturnAt = slot.ReturnAt,
        };
    }

    /// <summary>A host's slot table, read by index, so the same playback rules run on a list or on an ECS buffer.</summary>
    public interface ITJBakeClips
    {
        int Count { get; }
        TJBakeClip this[int index] { get; }
    }

    /// <summary>The playback rules every TJBake host follows: loop, hold, return to idle, and the blend from the previous slot.</summary>
    public static class TJBakePlayback
    {
        public const float ReturnBlendSeconds = 0.25f;

        private readonly struct SlotList : ITJBakeClips
        {
            private readonly IReadOnlyList<TJBakeSlot> _slots;
            public SlotList(IReadOnlyList<TJBakeSlot> slots) { _slots = slots; }
            public int Count => _slots.Count;
            public TJBakeClip this[int index] => TJBakeClip.From(_slots[index]);
        }

        /// <summary>Starts a slot, blending from whatever plays now. Playing the same slot again restarts it.</summary>
        public static void Play(ref TJBakePlaybackState s, IReadOnlyList<TJBakeSlot> slots, int slot, float transitionSeconds = 0.25f, float startNormalizedTime = 0f) =>
            Play(ref s, new SlotList(slots), slot, transitionSeconds, startNormalizedTime);

        /// <summary>Advances by dt seconds. Returns true on the frame a returning slot hands back to <paramref name="idleSlot"/>.</summary>
        public static bool Step(ref TJBakePlaybackState s, IReadOnlyList<TJBakeSlot> slots, float dt, int idleSlot = 0) =>
            Step(ref s, new SlotList(slots), dt, 1f, idleSlot, ReturnBlendSeconds);

        /// <summary>Starts a slot, blending from whatever plays now. Playing the same slot again restarts it.</summary>
        public static void Play<T>(ref TJBakePlaybackState s, in T clips, int slot, float transitionSeconds, float startNormalizedTime) where T : struct, ITJBakeClips
        {
            if (clips.Count == 0) return;
            if (s.CurrentSlot >= 0 && transitionSeconds > 0f)
            {
                s.PrevSlot = s.CurrentSlot;
                s.PrevFrame = s.CurrentFrame;
                s.BlendTotal = transitionSeconds;
                s.BlendLeft = transitionSeconds;
            }
            else
            {
                s.PrevSlot = -1;
                s.BlendLeft = 0f;
                s.BlendTotal = 0f;
            }
            s.CurrentSlot = math.clamp(slot, 0, clips.Count - 1);
            TJBakeClip started = clips[s.CurrentSlot];
            // A random phase is for loops; a one-shot always plays from its first frame.
            float startNormalized = started.Loop ? math.saturate(startNormalizedTime) : 0f;
            s.CurrentFrame = started.Start + startNormalized * math.max(started.Count - 1, 0);
            s.Returned = false;
        }

        /// <summary>
        /// Advances by <paramref name="deltaTime"/> seconds, the clips at <paramref name="speed"/> and the blend at 1. Returns true on
        /// the frame a returning slot hands back to <paramref name="idleSlot"/>, blending over <paramref name="returnBlendSeconds"/>.
        /// </summary>
        public static bool Step<T>(ref TJBakePlaybackState s, in T clips, float deltaTime, float speed, int idleSlot, float returnBlendSeconds) where T : struct, ITJBakeClips
        {
            if (clips.Count == 0 || s.CurrentSlot < 0) return false;
            float dt = deltaTime * math.max(speed, 0f);
            TJBakeClip clip = clips[s.CurrentSlot];
            float local = Advance(s.CurrentFrame - clip.Start, clip, dt);
            s.CurrentFrame = clip.Start + local;
            s.Current = Vector(clip, local, 1f);

            bool returned = false;
            if (!clip.Loop && clip.ReturnToIdle && !s.Returned && clip.Count > 1 && local / (clip.Count - 1) >= clip.ReturnAt)
            {
                // The idle starts from its first frame and the one-shot fades out from where it stopped.
                Play(ref s, clips, idleSlot, returnBlendSeconds, 0f);
                s.Returned = true;
                s.Current = Vector(clips[s.CurrentSlot], 0f, 1f);
                returned = true;
            }

            if (s.PrevSlot >= 0 && s.BlendLeft > 0f)
            {
                TJBakeClip prev = clips[math.clamp(s.PrevSlot, 0, clips.Count - 1)];
                float prevLocal = Advance(s.PrevFrame - prev.Start, prev, dt);
                s.PrevFrame = prev.Start + prevLocal;
                s.BlendLeft = math.max(s.BlendLeft - deltaTime, 0f);
                float weight = s.BlendTotal > 0f ? s.BlendLeft / s.BlendTotal : 0f;
                s.Previous = Vector(prev, prevLocal, weight);
                if (s.BlendLeft <= 0f) s.PrevSlot = -1;
            }
            else
            {
                s.Previous = float4.zero;
            }
            return returned;
        }

        // Local frame position after dt, wrapped for a loop, clamped for a one-shot.
        private static float Advance(float local, in TJBakeClip clip, float dt)
        {
            if (clip.Count <= 1) return 0f;
            local += dt * clip.Fps;
            if (clip.Loop)
            {
                local = math.fmod(local, clip.Count);
                if (local < 0f) local += clip.Count;
                return local;
            }
            return math.clamp(local, 0f, clip.Count - 1);
        }

        // Two texture rows and the lerp between them; a loop wraps its last row to its first.
        private static float4 Vector(in TJBakeClip clip, float local, float weight)
        {
            int a = (int)math.floor(local);
            int b = clip.Loop ? (a + 1) % math.max(clip.Count, 1) : math.min(a + 1, clip.Count - 1);
            return new float4(clip.Start + a, clip.Start + b, local - a, weight);
        }

        /// <summary>
        /// A state vector's nearer row alone, with no lerp, so the shader loads one row instead of two. The pose then
        /// steps at the bake's frame rate. For units too far away to show it.
        /// </summary>
        public static float4 Snap(float4 vector)
        {
            float row = vector.z < 0.5f ? vector.x : vector.y;
            return new float4(row, row, 0f, vector.w);
        }

        /// <summary>The anchor transform for this frame, blended the way the shader blends bone rows.</summary>
        public static float3x4 SampleAnchor(TJBakeVisual visual, int anchor, in TJBakePlaybackState s)
        {
            int count = visual.AnchorCount;
            int frames = count > 0 ? visual.AnchorMatrices.Length / count : 0;
            if (frames == 0 || anchor < 0 || anchor >= count) return new float3x4(new float3(1, 0, 0), new float3(0, 1, 0), new float3(0, 0, 1), float3.zero);
            int2 rows = AnchorRows(s.Current, frames);
            float3x4 m = Lerp(visual.AnchorMatrices[rows.x * count + anchor], visual.AnchorMatrices[rows.y * count + anchor], s.Current.z);
            if (s.Previous.w <= 0f) return m;
            rows = AnchorRows(s.Previous, frames);
            float3x4 p = Lerp(visual.AnchorMatrices[rows.x * count + anchor], visual.AnchorMatrices[rows.y * count + anchor], s.Previous.z);
            return Lerp(m, p, s.Previous.w);
        }

        /// <summary>The two anchor frames a state vector names, clamped to the frames there are; blend them by the vector's z.</summary>
        public static int2 AnchorRows(float4 vector, int frameCount) =>
            new int2(math.clamp((int)vector.x, 0, frameCount - 1), math.clamp((int)vector.y, 0, frameCount - 1));

        public static float3x4 Lerp(float3x4 a, float3x4 b, float t) =>
            new float3x4(math.lerp(a.c0, b.c0, t), math.lerp(a.c1, b.c1, t), math.lerp(a.c2, b.c2, t), math.lerp(a.c3, b.c3, t));
    }
}
