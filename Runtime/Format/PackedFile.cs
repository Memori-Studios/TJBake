using System.IO;
using System.IO.Compression;

namespace MemoriStudios.TJBake.Format
{
    /// <summary>
    /// A visual file may sit on disk gzip-wrapped to save space. Readers unwrap it, so a packed file and a plain one load
    /// the same, and a mod never has to pack anything.
    /// </summary>
    public static class PackedFile
    {
        public const string Extension = ".bin";

        /// <summary>True when the bytes start with the gzip header; no TJBake binary, PNG or JSON file does.</summary>
        public static bool IsPacked(byte[] file) => file.Length >= 3 && file[0] == 0x1F && file[1] == 0x8B && file[2] == 8;

        /// <summary>The unwrapped bytes. Refuses a file that unwraps past <paramref name="limit"/> instead of filling memory.</summary>
        public static byte[] Unpack(byte[] file, string name, long limit)
        {
            using var input = new GZipStream(new MemoryStream(file), CompressionMode.Decompress);
            using var output = new MemoryStream(file.Length * 3);
            var buffer = new byte[81920];
            int read;
            while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
            {
                if (output.Length + read > limit)
                    throw new GpuAnimFormatException($"{name} unpacks past {limit / (1024 * 1024)} MB, the limit");
                output.Write(buffer, 0, read);
            }
            return output.ToArray();
        }

        /// <summary>Packs one file in place when that makes it smaller. Returns the bytes saved, 0 when it was left alone.</summary>
        public static long Pack(string path)
        {
            byte[] raw = File.ReadAllBytes(path);
            if (IsPacked(raw)) return 0;
            using var packed = new MemoryStream(raw.Length / 2);
            using (var gzip = new GZipStream(packed, CompressionLevel.Optimal, true)) gzip.Write(raw, 0, raw.Length);
            if (packed.Length >= raw.Length) return 0;
            File.WriteAllBytes(path, packed.ToArray());
            return raw.Length - packed.Length;
        }

        /// <summary>Packs every <c>*.bin</c> under a folder, such as a player build's copy of the visuals. Returns the bytes saved.</summary>
        public static long PackFolder(string folder)
        {
            long saved = 0;
            if (!Directory.Exists(folder)) return 0;
            foreach (string path in Directory.GetFiles(folder, "*" + Extension, SearchOption.AllDirectories)) saved += Pack(path);
            return saved;
        }
    }
}
