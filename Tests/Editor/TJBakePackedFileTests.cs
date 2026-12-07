using System;
using System.IO;
using MemoriStudios.TJBake.Format;
using NUnit.Framework;
using Unity.Mathematics;

namespace MemoriStudios.TJBake.Tests
{
    /// <summary>A packed visual file reads back byte for byte, and one that unpacks past its limit is refused.</summary>
    public class TJBakePackedFileTests
    {
        private string _dir;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "tjbake-packed-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
        }

        [Test]
        public void PackFolder_ShrinksTheFileAndItUnpacksToTheSameBytes()
        {
            string path = Path.Combine(_dir, "anim.bin");
            AnimBin.Write(path, 4, 16, new float3x4[64]);
            byte[] plain = File.ReadAllBytes(path);

            long saved = PackedFile.PackFolder(_dir);
            byte[] packed = File.ReadAllBytes(path);

            Assert.That(saved, Is.GreaterThan(0));
            Assert.That(PackedFile.IsPacked(packed), Is.True);
            Assert.That(PackedFile.Unpack(packed, "anim.bin", TJBakeVisualLoader.MaxAnimBytes), Is.EqualTo(plain));
            Assert.That(PackedFile.Pack(path), Is.EqualTo(0), "a packed file is left alone");
        }

        [Test]
        public void Unpack_RefusesAFilePastItsLimit()
        {
            string path = Path.Combine(_dir, "anim.bin");
            AnimBin.Write(path, 4, 16, new float3x4[64]);
            PackedFile.Pack(path);
            Assert.Throws<GpuAnimFormatException>(() => PackedFile.Unpack(File.ReadAllBytes(path), "anim.bin", 100));
        }
    }
}
