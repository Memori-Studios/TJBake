using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace MemoriStudios.TJBake.Editor
{
    /// <summary>
    /// Poses a rig with a clip at a time. A Generic clip on a root whose Animator is Humanoid, such as a recorded ragdoll
    /// fall on a figure posed by Humanoid clips, has its Transform curves played here: <see cref="AnimationClip.SampleAnimation"/>
    /// ignores them on that rig, even with the Animator disabled, and leaves the body in one pose.
    /// </summary>
    public static class TJBakeClipSampling
    {
        private static readonly Dictionary<(AnimationClip, Avatar), string[]> StillPaths = new();

        public static void Sample(AnimationClip clip, GameObject root, float time)
        {
            Animator animator = root.GetComponent<Animator>();
            if (clip.humanMotion || animator == null || !animator.isHuman)
            {
                clip.SampleAnimation(root, time);
                return;
            }
            var rotations = new Dictionary<Transform, Vector4>();
            foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(clip))
            {
                if (binding.type != typeof(Transform)) throw new Exception($"clip '{clip.name}' animates {binding.type.Name}.{binding.propertyName}, which only Transform curves can play on a Humanoid rig");
                Transform bone = root.transform.Find(binding.path);
                if (bone == null) continue;
                float value = AnimationUtility.GetEditorCurve(clip, binding).Evaluate(time);
                string property = binding.propertyName;
                int axis = "xyzw".IndexOf(property[^1]);
                if (property.StartsWith("m_LocalPosition.", StringComparison.Ordinal))
                {
                    Vector3 p = bone.localPosition;
                    p[axis] = value;
                    bone.localPosition = p;
                }
                else if (property.StartsWith("m_LocalScale.", StringComparison.Ordinal))
                {
                    Vector3 s = bone.localScale;
                    s[axis] = value;
                    bone.localScale = s;
                }
                else if (property.StartsWith("localEulerAngles", StringComparison.Ordinal))
                {
                    Vector3 e = bone.localEulerAngles;
                    e[axis] = value;
                    bone.localEulerAngles = e;
                }
                else if (property.StartsWith("m_LocalRotation.", StringComparison.Ordinal))
                {
                    // A rotation's four curves set it together, once all are read.
                    Quaternion r = bone.localRotation;
                    Vector4 q = rotations.TryGetValue(bone, out Vector4 seen) ? seen : new Vector4(r.x, r.y, r.z, r.w);
                    q[axis] = value;
                    rotations[bone] = q;
                }
                else throw new Exception($"clip '{clip.name}' animates Transform.{property}, which this sampler does not play");
            }
            foreach (KeyValuePair<Transform, Vector4> rotation in rotations)
            {
                Vector4 q = rotation.Value.normalized;
                rotation.Key.localRotation = new Quaternion(q.x, q.y, q.z, q.w);
            }
        }

        #region Humanoid clips
        /// <summary>
        /// The bones a Humanoid clip would move from the root's rest for no reason, with their pose now, for <see cref="Restore"/>
        /// after the frame is posed. The clip's Transform curves set bones outside the avatar to the local pose of the rig it
        /// was made on; a bone they hold still gets only that rig's rest, which turns another rig's bone (a troll's eyes
        /// into its head), so it keeps its own.
        /// </summary>
        public static List<(Transform bone, Vector3 position, Quaternion rotation, Vector3 scale)> Hold(AnimationClip clip, GameObject root)
        {
            var held = new List<(Transform, Vector3, Quaternion, Vector3)>();
            Animator animator = root.GetComponentInChildren<Animator>(true);
            if (clip == null || !clip.humanMotion || animator == null || !animator.isHuman) return held;
            // Only a clip imported from a model file carries its file's rig; one made in the Editor was keyed for this rig.
            if (!(AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(clip)) is ModelImporter)) return held;
            foreach (string path in StillOutsideAvatar(clip, animator))
            {
                Transform bone = animator.transform.Find(path);
                if (bone != null) held.Add((bone, bone.localPosition, bone.localRotation, bone.localScale));
            }
            return held;
        }

        public static void Restore(List<(Transform bone, Vector3 position, Quaternion rotation, Vector3 scale)> held)
        {
            foreach ((Transform bone, Vector3 position, Quaternion rotation, Vector3 scale) in held)
            {
                bone.localPosition = position;
                bone.localRotation = rotation;
                bone.localScale = scale;
            }
        }

        // The paths of the bones the avatar does not map whose every Transform curve in the clip keeps one value.
        private static string[] StillOutsideAvatar(AnimationClip clip, Animator animator)
        {
            if (StillPaths.TryGetValue((clip, animator.avatar), out string[] cached)) return cached;
            var human = new HashSet<string>();
            foreach (HumanBone bone in animator.avatar.humanDescription.human) human.Add(bone.boneName);
            var still = new Dictionary<string, bool>();
            foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(clip))
            {
                if (binding.type != typeof(Transform) || string.IsNullOrEmpty(binding.path)) continue;
                string name = binding.path.Substring(binding.path.LastIndexOf('/') + 1);
                if (human.Contains(name)) continue;
                bool flat = IsFlat(AnimationUtility.GetEditorCurve(clip, binding));
                still[binding.path] = (!still.TryGetValue(binding.path, out bool before) || before) && flat;
            }
            var paths = new List<string>();
            foreach (KeyValuePair<string, bool> bone in still) if (bone.Value) paths.Add(bone.Key);
            return StillPaths[(clip, animator.avatar)] = paths.ToArray();
        }

        private static bool IsFlat(AnimationCurve curve)
        {
            Keyframe[] keys = curve.keys;
            for (int k = 1; k < keys.Length; k++)
                if (Mathf.Abs(keys[k].value - keys[0].value) > 1e-4f) return false;
            return true;
        }
        #endregion
    }
}
