using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using VisualPinball.Unity;

public class Bc7EncoderTests
{
    [UnityTest]
    public IEnumerator PartialGroupsLeavePaddingBuffersUntouched()
    {
        if (!VpeBc7GpuEncoder.IsSupported) Assert.Ignore("BC7 compute unavailable");
        using var encoder = new VpeBc7GpuEncoder();
        Assert.That(encoder.Initialize(), Is.True);
        var source = new Texture2D(4, 4, TextureFormat.RGBA32, false, true);
        source.SetPixels32(System.Array.ConvertAll(new int[16], _ => new Color32(50, 120, 200, 255)));
        source.Apply();
        try {
            // Allocate padding deliberately so out-of-range shader writes are observable
            // rather than relying on a driver crash to expose a one-block mip overrun.
            typeof(VpeBc7GpuEncoder).GetMethod("EnsureCapacity", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(encoder, new object[] { 4 });
            var names = new[] { "_err1", "_err2", "_output" };
            var sentinels = new uint[16];
            for (var i = 0; i < sentinels.Length; i++) sentinels[i] = 0xdeadbeef;
            foreach (var name in names)
                ((ComputeBuffer)typeof(VpeBc7GpuEncoder).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(encoder)).SetData(sentinels);
            var bytes = new byte[16];
            var task = encoder.EncodeMipAsync(source, 0, 4, 4, bytes, 0, System.Threading.CancellationToken.None);
            var deadline = Time.realtimeSinceStartup + 10;
            while (!task.IsCompleted && Time.realtimeSinceStartup < deadline) { UnityEditor.EditorApplication.QueuePlayerLoopUpdate(); yield return null; }
            Assert.That(task.IsCompleted && task.GetAwaiter().GetResult(), Is.True, "Readback failed or timed out");
            foreach (var name in names) {
                var buffer = (ComputeBuffer)typeof(VpeBc7GpuEncoder).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(encoder);
                // Encoding has completed. A synchronous read avoids depending on an
                // unfocused editor's scheduling of additional async readback callbacks.
                var actual = new uint[16];
                buffer.GetData(actual);
                for (var i = 4; i < 16; i++) Assert.That(actual[i], Is.EqualTo(0xdeadbeefu), name + " padding word " + i);
            }
            // A BC7 mode has exactly one of the low eight mode bits set first.
            Assert.That(bytes[0], Is.Not.EqualTo(0), "No valid encoded block");
        } finally { Object.DestroyImmediate(source); }
    }
    [UnityTest]
    public IEnumerator BoundedEncodingCrossesBatchBoundaryAndPreservesColours()
    {
        if (!VpeBc7GpuEncoder.IsSupported) Assert.Ignore("BC7 compute unavailable");
        using var encoder = new VpeBc7GpuEncoder();
        Assert.That(encoder.Initialize(), Is.True);
        const int size = 516; // 16641 blocks: one full batch plus a partial group.
        var source = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
        var pixels = new Color32[size * size];
        for (var y = 0; y < size; y++) for (var x = 0; x < size; x++)
            pixels[y * size + x] = new Color32((byte)((x / 4 * 17) % 256), (byte)((y / 4 * 19) % 256), 80, 255);
        source.SetPixels32(pixels); source.Apply();
        var compressed = new Texture2D(Mathf.Max(4, size), Mathf.Max(4, size), TextureFormat.BC7, false, true);
        var decoded = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
        var target = new RenderTexture(size, size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
        var previous = RenderTexture.active;
        try {
            var bytes = new byte[129 * 129 * 16];
            var task = encoder.EncodeMipAsync(source, 0, size, size, bytes, 0, System.Threading.CancellationToken.None);
            var deadline = Time.realtimeSinceStartup + 30;
            while (!task.IsCompleted && Time.realtimeSinceStartup < deadline) { UnityEditor.EditorApplication.QueuePlayerLoopUpdate(); yield return null; }
            Assert.That(task.IsCompleted, Is.True, "Bounded encode timed out");
            Assert.That(task.GetAwaiter().GetResult(), Is.True);
            for (var i = 0; i < bytes.Length; i += 16) Assert.That(bytes[i], Is.Not.EqualTo(0), "Invalid block " + i / 16);
            compressed.LoadRawTextureData(bytes); compressed.Apply();
            Graphics.Blit(compressed, target);
            RenderTexture.active = target;
            decoded.ReadPixels(new Rect(0, 0, size, size), 0, 0); decoded.Apply();
            var actual = decoded.GetPixels32();
            var maxError = 0;
            for (var i = 0; i < pixels.Length; i++) {
                maxError = System.Math.Max(maxError, System.Math.Abs(actual[i].r - pixels[i].r));
                maxError = System.Math.Max(maxError, System.Math.Abs(actual[i].g - pixels[i].g));
                maxError = System.Math.Max(maxError, System.Math.Abs(actual[i].b - pixels[i].b));
            }
            Assert.That(maxError, Is.LessThanOrEqualTo(6));
        } finally {
            RenderTexture.active = previous;
            Object.DestroyImmediate(source); Object.DestroyImmediate(compressed); Object.DestroyImmediate(decoded);
            target.Release(); Object.DestroyImmediate(target);
        }
    }

    [UnityTest]
    public IEnumerator CancellationDrainsSubmittedBatchBeforeReturning()
    {
        if (!VpeBc7GpuEncoder.IsSupported) Assert.Ignore("BC7 compute unavailable");
        using var encoder = new VpeBc7GpuEncoder();
        Assert.That(encoder.Initialize(), Is.True);
        using var cancellation = new System.Threading.CancellationTokenSource();
        var source = new Texture2D(516, 516, TextureFormat.RGBA32, false, true);
        source.Apply();
        try {
            var bytes = new byte[129 * 129 * 16];
            var task = encoder.EncodeMipAsync(source, 0, 516, 516, bytes, 0, cancellation.Token);
            cancellation.Cancel();
            var deadline = Time.realtimeSinceStartup + 30;
            while (!task.IsCompleted && Time.realtimeSinceStartup < deadline) { UnityEditor.EditorApplication.QueuePlayerLoopUpdate(); yield return null; }
            Assert.That(task.IsCompleted && task.IsCanceled, Is.True);
            Assert.That(bytes[0], Is.Not.EqualTo(0), "Submitted batch was drained before cancellation");
            Assert.That(bytes[16384 * 16], Is.EqualTo(0), "Second batch was not submitted");
        } finally { Object.DestroyImmediate(source); }
    }

    [UnityTest]
    public IEnumerator SmallMipsShareSubmissionAndKeepTheirOwnReadbackData()
    {
        if (!VpeBc7GpuEncoder.IsSupported) Assert.Ignore("BC7 compute unavailable");
        using var encoder = new VpeBc7GpuEncoder();
        Assert.That(encoder.Initialize(), Is.True);
        var source = new Texture2D(8, 8, TextureFormat.RGBA32, true, true);
        var widths = new[] { 8, 4, 2, 1 };
        var offsets = new long[] { 0, 64, 80, 96 };
        var colours = new[] { Color.red, Color.green, Color.blue, Color.white };
        for (var mip = 0; mip < 4; mip++) {
            var pixels = new Color[widths[mip] * widths[mip]];
            for (var i = 0; i < pixels.Length; i++) pixels[i] = colours[mip];
            source.SetPixels(pixels, mip);
        }
        source.Apply(false);
        try {
            var bytes = new byte[112];
            var task = encoder.EncodeTextureAsync(source, widths, widths, offsets, bytes, System.Threading.CancellationToken.None);
            var deadline = Time.realtimeSinceStartup + 10;
            while (!task.IsCompleted && Time.realtimeSinceStartup < deadline) { UnityEditor.EditorApplication.QueuePlayerLoopUpdate(); yield return null; }
            Assert.That(task.IsCompleted && task.GetAwaiter().GetResult(), Is.True);
            for (var mip = 0; mip < 4; mip++) {
                var size = widths[mip];
                var compressed = new Texture2D(Mathf.Max(4, size), Mathf.Max(4, size), TextureFormat.BC7, false, true);
                var decoded = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
                var target = new RenderTexture(size, size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
                var previous = RenderTexture.active;
                try {
                    var data = new byte[mip == 0 ? 64 : 16];
                    System.Buffer.BlockCopy(bytes, (int)offsets[mip], data, 0, data.Length);
                    compressed.LoadRawTextureData(data); compressed.Apply();
                    Graphics.Blit(compressed, target); RenderTexture.active = target;
                    decoded.ReadPixels(new Rect(0, 0, size, size), 0, 0); decoded.Apply();
                    var actual = decoded.GetPixel(0, 0);
                    Assert.That(Vector3.Distance(new Vector3(actual.r, actual.g, actual.b),
                        new Vector3(colours[mip].r, colours[mip].g, colours[mip].b)), Is.LessThan(0.03f), "Mip " + mip);
                } finally {
                    RenderTexture.active = previous; Object.DestroyImmediate(compressed); Object.DestroyImmediate(decoded);
                    target.Release(); Object.DestroyImmediate(target);
                }
            }
        } finally { Object.DestroyImmediate(source); }
    }

}
