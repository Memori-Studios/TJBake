using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace MemoriStudios.TJBake.Editor
{
    public static partial class TJBakeSampler
    {
        #region Ground speed
        // A foot counts as planted in the lowest quarter of the height it moves through over the clip.
        private const float PlantedShare = 0.25f;

        // Planted feet slower than this don't step in place (an idle, or a walk that carries its own travel): speed unknown.
        private const float SteppingFrom = 0.25f;

        /// <summary>
        /// The feet a looping clip's ground speed is read from: the request's <see cref="TJBakeRequest.Feet"/>, else a
        /// Humanoid Animator's feet, else every bone named like a foot or an ankle (a creature's four).
        /// </summary>
        private static List<Transform> FeetOf(TJBakeRequest r, Skeleton skeleton)
        {
            var feet = new List<Transform>();
            foreach (Transform foot in r.Feet) if (foot != null && !feet.Contains(foot)) feet.Add(foot);
            if (feet.Count > 0) return feet;
            Animator animator = r.Root.GetComponentInChildren<Animator>(true);
            if (animator != null && animator.isHuman)
            {
                Transform left = animator.GetBoneTransform(HumanBodyBones.LeftFoot), right = animator.GetBoneTransform(HumanBodyBones.RightFoot);
                if (left != null && right != null) return new List<Transform> { left, right };
            }
            foreach (Transform bone in skeleton.Bones)
            {
                string name = bone.name.ToLowerInvariant();
                if ((name.Contains("foot") || name.Contains("ankle")) && !feet.Contains(bone)) feet.Add(bone);
            }
            return feet;
        }

        /// <summary>
        /// Metres a second the ground passes under a looping clip's planted feet, at the baked size: the median speed of
        /// each foot over the frame steps it spends planted, the last frame stepping to the first. A clip baked in place
        /// moves its planted foot back at the speed its body would travel. 0 with no feet, no planted step, or under
        /// <see cref="SteppingFrom"/>.
        /// </summary>
        /// <param name="feet">Each frame's feet in model space, frame-major.</param>
        internal static float GroundSpeed(float3[] feet, int footCount, int frames, int fps)
        {
            if (footCount == 0 || frames < 3 || fps <= 0) return 0f;
            var speeds = new List<float>();
            for (int k = 0; k < footCount; k++)
            {
                float low = float.MaxValue, high = float.MinValue;
                for (int f = 0; f < frames; f++)
                {
                    low = math.min(low, feet[f * footCount + k].y);
                    high = math.max(high, feet[f * footCount + k].y);
                }
                float planted = low + PlantedShare * (high - low);
                for (int f = 0; f < frames; f++)
                {
                    float3 from = feet[f * footCount + k], to = feet[(f + 1) % frames * footCount + k];
                    if (from.y > planted || to.y > planted) continue;
                    speeds.Add(math.length((to - from).xz) * fps);
                }
            }
            if (speeds.Count == 0) return 0f;
            speeds.Sort();
            float median = speeds[speeds.Count / 2];
            return median < SteppingFrom ? 0f : median;
        }
        #endregion
    }
}
