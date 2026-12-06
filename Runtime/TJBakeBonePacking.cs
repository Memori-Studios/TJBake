using System;
using MemoriStudios.TJBake.Format;
using Unity.Mathematics;

namespace MemoriStudios.TJBake
{
    /// <summary>
    /// Packs anim.bin's bones, 3 texels each (a 3x4 matrix), into 2: a rotation quaternion of any length, then the
    /// translation with a uniform scale in w. The TJBake/Unit shader reads them when its <see cref="Keyword"/> is on,
    /// a third fewer texel loads a vertex. Done at load, so the files stay as they are.
    /// </summary>
    public static class TJBakeBonePacking
    {
        /// <summary>The TJBake/Unit keyword that reads 2 texels a bone. A material with it needs the packed texture.</summary>
        public const string Keyword = "_TJBAKE_PACKED_BONES";
        public const int TexelsPerBone = 2;
        public const int BytesPerBone = TexelsPerBone * 8;
        /// <summary>The most any of a matrix's nine rotation and scale entries may change when packed, at scale 1 or
        /// less; it grows with a larger scale. Half-float quaternions alone stay under half of it; a bone scaled
        /// unevenly, sheared or mirrored goes past it.</summary>
        public const float Tolerance = 0.003f;

        /// <summary>
        /// Packs the texel bytes <see cref="AnimBin.Read"/> returns. Null when a bone can't pack (uneven, sheared or
        /// mirrored scale, or not a number); <paramref name="unpackable"/> is then the first such matrix, frame-major
        /// (frame * boneCount + bone), and otherwise -1.
        /// </summary>
        public static byte[] Pack(byte[] matrixTexels, out int unpackable)
        {
            int count = matrixTexels.Length / AnimBin.BytesPerBone;
            var packed = new byte[count * BytesPerBone];
            for (int i = 0; i < count; i++)
            {
                float3x4 m = Matrix(matrixTexels, i);
                var rotationScale = new float3x3(m.c0, m.c1, m.c2);
                float scale = (math.length(m.c0) + math.length(m.c1) + math.length(m.c2)) / 3f;
                // A bone scaled to nothing has no rotation to keep.
                quaternion q = scale > 1e-6f ? math.normalizesafe(new quaternion(rotationScale * (1f / scale))) : quaternion.identity;
                // The shader divides by the quaternion's length, so any length draws the same. This one puts the
                // largest part on a half float exactly, at the top of its range where halves are finest.
                q.value *= LargestPart / math.cmax(math.abs(q.value));

                int o = i * BytesPerBone, from = i * AnimBin.BytesPerBone;
                for (int c = 0; c < 4; c++) WriteHalf(packed, o + c * 2, q.value[c]);
                // The translation's own bytes: the last half of each matrix row.
                for (int row = 0; row < 3; row++) Buffer.BlockCopy(matrixTexels, from + row * 8 + 6, packed, o + 8 + row * 2, 2);
                WriteHalf(packed, o + 14, scale);

                // Judged on what the shader will read back, so the halves' rounding counts too.
                float3x4 back = Unpack(packed, i);
                float error = math.cmax(math.max(math.abs(back.c0 - m.c0), math.max(math.abs(back.c1 - m.c1), math.abs(back.c2 - m.c2))));
                if (!(error <= Tolerance * math.max(1f, scale)))
                {
                    unpackable = i;
                    return null;
                }
            }
            unpackable = -1;
            return packed;
        }

        /// <summary>Matrix <paramref name="index"/> (frame * boneCount + bone) of the texel bytes <see cref="AnimBin.Read"/> returns.</summary>
        public static float3x4 Matrix(byte[] matrixTexels, int index)
        {
            int o = index * AnimBin.BytesPerBone;
            return new float3x4(
                new float3(ReadHalf(matrixTexels, o), ReadHalf(matrixTexels, o + 8), ReadHalf(matrixTexels, o + 16)),
                new float3(ReadHalf(matrixTexels, o + 2), ReadHalf(matrixTexels, o + 10), ReadHalf(matrixTexels, o + 18)),
                new float3(ReadHalf(matrixTexels, o + 4), ReadHalf(matrixTexels, o + 12), ReadHalf(matrixTexels, o + 20)),
                new float3(ReadHalf(matrixTexels, o + 6), ReadHalf(matrixTexels, o + 14), ReadHalf(matrixTexels, o + 22)));
        }

        /// <summary>The matrix the shader makes of packed bone <paramref name="index"/>, by the same sums as TJBakeSkinning.hlsl.</summary>
        public static float3x4 Unpack(byte[] packed, int index)
        {
            int o = index * BytesPerBone;
            float x = ReadHalf(packed, o), y = ReadHalf(packed, o + 2), z = ReadHalf(packed, o + 4), w = ReadHalf(packed, o + 6);
            float lengthSq = x * x + y * y + z * z + w * w;
            float scale = ReadHalf(packed, o + 14) / lengthSq;
            float x2 = x * 2f, y2 = y * 2f, z2 = z * 2f;
            float xx = x * x2, yy = y * y2, zz = z * z2, xy = x * y2, yz = y * z2, zx = z * x2, wx = w * x2, wy = w * y2, wz = w * z2;
            return new float3x4(
                new float3(lengthSq - yy - zz, xy + wz, zx - wy) * scale,
                new float3(xy - wz, lengthSq - xx - zz, yz + wx) * scale,
                new float3(zx + wy, yz - wx, lengthSq - xx - yy) * scale,
                new float3(ReadHalf(packed, o + 8), ReadHalf(packed, o + 10), ReadHalf(packed, o + 12)));
        }

        // The largest half float below 1.
        private const float LargestPart = 1f - 1f / 2048f;

        private static float ReadHalf(byte[] bytes, int at) => math.f16tof32((uint)(bytes[at] | bytes[at + 1] << 8));

        private static void WriteHalf(byte[] bytes, int at, float value)
        {
            uint half = math.f32tof16(value);
            bytes[at] = (byte)half;
            bytes[at + 1] = (byte)(half >> 8);
        }
    }
}
