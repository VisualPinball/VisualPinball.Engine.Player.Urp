using System.IO;
using NUnit.Framework;
using VisualPinball.Engine.Player;

public class LinuxGpuCrashCaptureTests
{
    [Test]
    public void CapturesOnlyConfirmedTimeoutForExactPlayerPid()
    {
        var journal = "xe: Timedout job in Unity Main Thre [123]\n"
            + "xe: Timedout job in Another app [1234]\n"
            + "xe: normal operation [123]\n"
            + "xe: GPU HANG in Unity Main Thre [123]\n"
            + "xe: GPU reset [123]\n";
        Assert.That(LinuxGpuCrashCapture.MatchingKernelLines(journal, 123),
            Is.EqualTo("xe: Timedout job in Unity Main Thre [123]\nxe: GPU HANG in Unity Main Thre [123]\n"));
    }

    [Test]
    public void DoesNotClaimUnattributedDumpOrAnotherApplicationsHang()
    {
        Assert.That(LinuxGpuCrashCapture.MatchingKernelLines(
            "xe: Xe device coredump has been created\nxe: Timedout job in Other [1234]\n", 123), Is.Empty);
        Assert.That(LinuxGpuCrashCapture.MatchingKernelLines(null, 123), Is.Empty);
    }

    [TestCase(0, 0, false)]
    [TestCase(4, 4, false)]
    [TestCase(8, 4, true)]
    [TestCase(4, 0, true)]
    [TestCase(18000, 17000, true)]
    public void DumpCopyEnforcesLimitAndReportsTruncation(int size, int limit, bool truncated)
    {
        using var source = new MemoryStream(new byte[size]);
        using var target = new MemoryStream();
        Assert.That(LinuxGpuCrashCapture.CopyBounded(source, target, limit), Is.EqualTo(truncated));
        Assert.That(target.Length, Is.EqualTo(System.Math.Min(size, limit)));
    }
}
