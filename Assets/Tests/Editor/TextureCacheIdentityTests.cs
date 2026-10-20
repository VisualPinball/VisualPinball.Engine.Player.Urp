using System;
using System.IO;
using System.IO.Compression;
using NUnit.Framework;
using VisualPinball.Unity;
using VisualPinball.Engine.Player;

public class TextureCacheIdentityTests
{
    [Test]
    public void VersionThreeCacheLoadsAndRetainsStrictSourceValidation()
    {
        var root = Path.Combine(Path.GetTempPath(), "vpe-legacy-cache-test-" + Guid.NewGuid());
        Directory.CreateDirectory(root);
        var package = Path.Combine(root, "table.vpe");
        var previousCompression = VpeTextureCache.CompressPayloadOnWrite;
        try {
            using (var zip = ZipFile.Open(package, ZipArchiveMode.Create)) {
                using var writer = new StreamWriter(zip.CreateEntry("table/textures/playfield.png").Open());
                writer.Write("texture");
            }
            VpeTextureCache.CompressPayloadOnWrite = false;
            VpeTextureCache.Write(root, package, 123, new VpeTextureCache.Manifest(), new byte[] { 1, 2, 3 });
            var variant = VpeTextureCache.GetCachePath(root, package, 123);
            var legacy = VpeTextureCache.GetCachePath(root, package);
            // Version 3 has the same manifest/payload layout, but no content-identity string.
            using (var reader = new BinaryReader(File.OpenRead(variant)))
            using (var writer = new BinaryWriter(File.Create(legacy))) {
                writer.Write(reader.ReadUInt32());
                Assert.That(reader.ReadInt32(), Is.EqualTo(4));
                writer.Write(3);
                writer.Write(reader.ReadInt64()); // settings
                writer.Write(reader.ReadInt64()); // source length
                writer.Write(reader.ReadInt64()); // source timestamp
                reader.ReadString(); // omit the version-4 content identity
                reader.BaseStream.CopyTo(writer.BaseStream);
            }
            File.Delete(variant);
            Assert.That(VpeTextureCache.TryLoad(root, package, 123, out var loaded), Is.True);
            Assert.That(loaded.CookedData, Is.EqualTo(new byte[] { 1, 2, 3 }));
            Assert.That(VpeTextureCache.TryLoad(root, package, 456, out _), Is.False);
            var timestamp = File.GetLastWriteTimeUtc(package);
            File.SetLastWriteTimeUtc(package, timestamp.AddMinutes(1));
            Assert.That(VpeTextureCache.TryLoad(root, package, 123, out _), Is.False, "Legacy caches still require matching timestamps");
            File.SetLastWriteTimeUtc(package, timestamp);
            using (var stream = new FileStream(package, FileMode.Append)) stream.WriteByte(0);
            Assert.That(VpeTextureCache.TryLoad(root, package, 123, out _), Is.False, "Legacy caches still require matching source lengths");
        } finally {
            VpeTextureCache.CompressPayloadOnWrite = previousCompression;
            Directory.Delete(root, true);
        }
    }

    [Test]
    public void ScreenshotsPreserveCacheButTextureAndMaterialChangesInvalidateIt()
    {
        var root = Path.Combine(Path.GetTempPath(), "vpe-cache-test-" + Guid.NewGuid());
        Directory.CreateDirectory(root);
        var package = Path.Combine(root, "table.vpe");
        var previousCompression = VpeTextureCache.CompressPayloadOnWrite;
        void Put(string path, string value) {
            using var zip = ZipFile.Open(package, File.Exists(package) ? ZipArchiveMode.Update : ZipArchiveMode.Create);
            if (zip.Mode == ZipArchiveMode.Update) zip.GetEntry(path)?.Delete();
            using var writer = new StreamWriter(zip.CreateEntry(path).Open());
            writer.Write(value);
        }
        try {
            VpeTextureCache.CompressPayloadOnWrite = false;
            Put("table/meta/materials.json", "materials");
            Put("table/textures/playfield.png", "texture");
            var identity = VpeTextureCache.ComputeTextureIdentity(package);
            VpeTextureCache.Write(root, package, 123, new VpeTextureCache.Manifest(), new byte[] { 1, 2, 3 });
            Assert.That(VpeTextureCache.TryLoad(root, package, 123, out _), Is.True);
            VpeTextureCache.Write(root, package, 456, new VpeTextureCache.Manifest(), new byte[] { 4, 5 });
            Assert.That(VpeTextureCache.TryLoad(root, package, 123, out _), Is.True, "Other texture variants coexist");
            Assert.That(VpeTextureCache.TryLoad(root, package, 456, out _), Is.True);
            Put("screenshots/table-hdri.jpg", "new preview");
            Assert.That(VpeTextureCache.ComputeTextureIdentity(package), Is.EqualTo(identity));
            Assert.That(VpeTextureCache.TryLoad(root, package, 123, out var loaded), Is.True);
            Assert.That(loaded.CookedData, Is.EqualTo(new byte[] { 1, 2, 3 }));
            Assert.That(VpeTextureCache.TryLoad(root, package, 124, out _), Is.False, "Texture quality still invalidates cache");
            Put("table/meta/materials.json", "changed normal map assignment");
            Assert.That(VpeTextureCache.TryLoad(root, package, 123, out _), Is.False);
            Put("table/meta/materials.json", "materials");
            Put("table/textures/playfield.png", "changed texture");
            Assert.That(VpeTextureCache.TryLoad(root, package, 123, out _), Is.False);
        } finally {
            VpeTextureCache.CompressPayloadOnWrite = previousCompression;
            Directory.Delete(root, true);
        }
    }

    [Test]
    public void RenderPresetsDoNotChangeTextureCookSettings()
    {
        var divisor = VpeTextureCookSettings.ResolutionDivisor;
        var compression = VpeTextureCookSettings.CompressTextures;
        var diskCompression = VpeTextureCache.CompressPayloadOnWrite;
        try {
            var config = new PlayerUserConfig();
            config.ApplyCookSettings();
            var hash = VpeTextureCookSettings.ComputeHash();
            config.ApplyGraphicsPreset(PlayerUserConfig.PresetLow); config.ApplyCookSettings();
            Assert.That(VpeTextureCookSettings.ComputeHash(), Is.EqualTo(hash));
            config.ApplyGraphicsPreset(PlayerUserConfig.PresetHigh); config.compressCache = !config.compressCache; config.ApplyCookSettings();
            Assert.That(VpeTextureCookSettings.ComputeHash(), Is.EqualTo(hash));
        } finally {
            VpeTextureCookSettings.ResolutionDivisor = divisor;
            VpeTextureCookSettings.CompressTextures = compression;
            VpeTextureCache.CompressPayloadOnWrite = diskCompression;
        }
    }
}
