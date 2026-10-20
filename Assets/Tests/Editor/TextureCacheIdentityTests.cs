using System;
using System.IO;
using System.IO.Compression;
using NUnit.Framework;
using VisualPinball.Unity;
using VisualPinball.Engine.Player;

public class TextureCacheIdentityTests
{
    [TestCase(3)]
    [TestCase(4)]
    [TestCase(999)]
    public void MismatchedCacheVersionIsDeletedAndRegenerated(int version)
    {
        var root = Path.Combine(Path.GetTempPath(), "vpe-cache-version-test-" + Guid.NewGuid());
        Directory.CreateDirectory(root);
        var package = Path.Combine(root, "table.vpe");
        var previousCompression = VpeTextureCache.CompressPayloadOnWrite;
        try {
            using (var zip = ZipFile.Open(package, ZipArchiveMode.Create)) {
                using var writer = new StreamWriter(zip.CreateEntry("table/textures/playfield.png").Open());
                writer.Write("texture");
            }
            VpeTextureCache.CompressPayloadOnWrite = false;
            var payload = new byte[] { 1, 2, 3 };
            VpeTextureCache.Write(root, package, 123, new VpeTextureCache.Manifest(), payload);
            var path = VpeTextureCache.GetCachePath(root, package, 123);
            using (var stream = File.OpenWrite(path)) {
                stream.Position = sizeof(uint);
                using var writer = new BinaryWriter(stream);
                writer.Write(version);
            }
            Assert.That(VpeTextureCache.TryLoad(root, package, 123, out _), Is.False);
            Assert.That(File.Exists(path), Is.False, "Unsupported versions must be erased");
            VpeTextureCache.Write(root, package, 123, new VpeTextureCache.Manifest(), payload);
            Assert.That(VpeTextureCache.TryLoad(root, package, 123, out var loaded), Is.True);
            Assert.That(loaded.CookedData, Is.EqualTo(payload));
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
