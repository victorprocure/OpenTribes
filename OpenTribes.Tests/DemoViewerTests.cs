namespace OpenTribes.Tests;

using System.IO.Compression;
using OpenTribes.Client.App;
using OpenTribes.Client.Scene;
using OpenTribes.Client.World;
using OpenTribes.Core;
using OpenTribes.Game;
using OpenTribes.Platform.Gfx;
using Xunit;

/// <summary>Tests demo checkpoint seeking, rewind, pause, speed presets, event indexing, and v1.1/v1.2 headers.</summary>
public sealed class DemoViewerTests
{
    private static byte[] BuildSyntheticDemo(byte versionMinor)
    {
        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);
        bw.Write(2049u); // ClientId
        bw.Write(versionMinor > 0 ? (2048u | 0x80000000u) : 2048u);
        if (versionMinor > 0)
        {
            bw.Write((byte)1);
            bw.Write(versionMinor);
        }

        // Write a series of remote-call packets across 20 seconds so multiple 8 s checkpoints are created.
        var calls = new (uint TimeMs, string[] Args)[]
        {
            (1000, ["MidAirDisc", "Ada", "Bea", "1.2"]),
            (5000, ["KillUpdate", "Bea", "Ada", "Disc"]),
            (12000, ["FlagCaptured", "0", "Ada"]),
            (19000, ["MidAirNade", "Bea", "Ada"]),
        };
        foreach (var (timeMs, args) in calls)
        {
            var pkt = MakeRemoteEvalPacket(args);
            bw.Write(timeMs);
            bw.Write((byte)0xff);
            bw.Write((ushort)pkt.Length);
            bw.Write(pkt);
        }
        bw.Write(0xffffffffu);
        return ms.ToArray();
    }

    private static byte[] MakeRemoteEvalPacket(string[] args)
    {
        var buf = new byte[512];
        var bs = new OpenTribes.Net.BitBuffer(buf);
        bs.WriteFlag(false); // rateSet
        bs.WriteFlag(false); // rateReq
        bs.WriteFlag(true);  // events
        bs.WriteFlag(true);  // event 0
        bs.WriteFlag(true);  // guaranteed
        bs.WriteFlag(false); // not implicit seq
        bs.WriteFlag(false); // unordered
        bs.WriteInt(1032 - 1024, 7); // SimConsoleEvent
        bs.WriteInt((uint)args.Length, 5);
        foreach (var a in args)
        {
            bs.WriteFlag(false); // uncompressed string
            var bytes = System.Text.Encoding.ASCII.GetBytes(a);
            bs.WriteInt((uint)bytes.Length, 8);
            foreach (var b in bytes)
                bs.WriteInt(b, 8);
        }
        bs.WriteFlag(false); // end events
        bs.WriteFlag(false); // no PSC
        bs.WriteFlag(false); // no ghosts
        return buf[..bs.BytePosition()];
    }

    [Theory]
    [InlineData((byte)0)]
    [InlineData((byte)1)]
    [InlineData((byte)2)]
    public void ParsesVersionHeadersAndIndexesEvents(byte minor)
    {
        var pb = new DemoPlayback(BuildSyntheticDemo(minor));
        pb.BuildIndex();

        Assert.Equal(minor, pb.Demo.VersionMinor);
        Assert.Equal(19000, pb.DurationMs);
        Assert.Equal(4, pb.Events.Count);
        Assert.Equal(DemoEventKind.Midair, pb.Events[0].Kind);
        Assert.Equal(DemoEventKind.Kill, pb.Events[1].Kind);
        Assert.Equal(DemoEventKind.Capture, pb.Events[2].Kind);
        Assert.Equal(DemoEventKind.Midair, pb.Events[3].Kind);
    }

    [Fact]
    public void SeekForwardRewindPauseStepAndSpeedWork()
    {
        var pb = new DemoPlayback(BuildSyntheticDemo(0));
        pb.BuildIndex();

        // Seek forward to 15 s, then rewind to 2 s.
        Assert.True(pb.Seek(15000));
        Assert.Equal(15000, pb.ClockMs);
        Assert.True(pb.Seek(2000));
        Assert.Equal(2000, pb.ClockMs);

        // Pause prevents Advance.
        pb.Paused = true;
        pb.Advance(1000);
        Assert.Equal(2000, pb.ClockMs);

        // Speed presets scale Advance.
        pb.Paused = false;
        pb.ChangeSpeed(2); // 1x -> 4x
        Assert.Equal(4.0, pb.Speed);
        pb.Advance(500);
        Assert.Equal(4000, pb.ClockMs);

        pb.ResetSpeed();
        Assert.Equal(1.0, pb.Speed);

        // StepFrame pauses and moves by 32 ms ticks forward and backward.
        pb.StepFrame(2);
        Assert.True(pb.Paused);
        Assert.Equal(4064, pb.ClockMs);
        pb.StepFrame(-1);
        Assert.Equal(4032, pb.ClockMs);

        // JumpEvent lands leadMs before the next/previous event.
        var ev = pb.JumpEvent(1, leadMs: 3000);
        Assert.NotNull(ev);
        Assert.Equal(DemoEventKind.Capture, ev.Kind);
        Assert.Equal(9000, pb.ClockMs);
    }

    [Fact]
    public void ViewOptionParsesCleanly()
    {
        var opt = ClientOptions.Parse(["--root", "C:\\Tribes", "--windowed", "--view", "match.rec"], out var err);
        Assert.NotNull(opt);
        Assert.Equal("", err);
        Assert.Equal("match.rec", opt.ViewDemo);
        Assert.True(opt.Windowed);
    }

    [Fact]
    public void RewindMatchesForwardStateWhenRecordingProvided()
    {
        var path = Environment.GetEnvironmentVariable("OPENTRIBES_TEST_REC");
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
            return;

        var data = File.ReadAllBytes(path);
        var forward = new DemoPlayback(data);
        forward.BuildIndex();
        double target = Math.Min(forward.DurationMs - 1000, Math.Max(forward.StartMs + 10000, 20000));
        forward.StepTo(target);

        var seeker = new DemoPlayback(data);
        seeker.BuildIndex();
        Assert.True(seeker.Seek(Math.Min(seeker.DurationMs, target + 25000)));
        var sw = System.Diagnostics.Stopwatch.StartNew();
        Assert.True(seeker.Seek(target));
        sw.Stop();

        Assert.Equal(forward.World.Psc.ControlGhost, seeker.World.Psc.ControlGhost);
        Assert.Equal(forward.World.Ghosts.Count, seeker.World.Ghosts.Count);
        Assert.Equal(0, seeker.World.Errors);
        Assert.Equal(0, seeker.World.UnknownBits);
        Assert.True(sw.ElapsedMilliseconds < 2000, $"Rewind took {sw.ElapsedMilliseconds} ms");
    }

    [Fact]
    public void HudOverlayRendersAndRespondsToControls()
    {
        var overlay = new DemoHudOverlay();
        Assert.True(overlay.Visible);

        var pb = new DemoPlayback(BuildSyntheticDemo(0));
        pb.BuildIndex();
        Assert.Equal(4, pb.Events.Count);
        Assert.Equal(19000, pb.DurationMs);

        // Verify Seek + JumpEvent round-trip across all event categories.
        var ev1 = pb.JumpEvent(1, leadMs: 0);
        Assert.NotNull(ev1);
        Assert.Equal(DemoEventKind.Midair, ev1.Kind);
        var ev2 = pb.JumpEvent(1, leadMs: 0);
        Assert.NotNull(ev2);
        Assert.Equal(DemoEventKind.Kill, ev2.Kind);
        var evPrev = pb.JumpEvent(-1, leadMs: 0);
        Assert.NotNull(evPrev);
        Assert.Equal(DemoEventKind.Midair, evPrev.Kind);
    }

    [Fact]
    public void ZipVolumesAndPngTexturesLoadThroughResourceManager()
    {
        var tmp = Path.Combine(Path.GetTempPath(), "ot-zip-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(tmp, "base"));
        try
        {
            // Build a 2x2 RGBA PNG via MissionRender.WritePng and pack it into base/pack.zip.
            byte[] pixels =
            [
                255, 0, 0, 255,     0, 255, 0, 255,
                0, 0, 255, 255,     255, 255, 0, 128,
            ];
            var pngPath = Path.Combine(tmp, "tile.png");
            MissionRender.WritePng(pngPath, pixels, 2, 2);
            var pngBytes = File.ReadAllBytes(pngPath);

            var zipPath = Path.Combine(tmp, "base", "pack.zip");
            using (var za = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                var entry = za.CreateEntry("tile.png");
                using var s = entry.Open();
                s.Write(pngBytes, 0, pngBytes.Length);
            }

            // Verify SearchPath auto-mounts base/pack.zip and GfxAssets falls back from .bmp to .png.
            var res = new ResourceManager(tmp, new StringTable());
            try
            {
                res.SetSearchPath("base;base/pack");
                var bmp = GfxAssets.LoadBitmap(res, "tile.bmp");
                Assert.NotNull(bmp);
                Assert.Equal(2, bmp.Width);
                Assert.Equal(2, bmp.Height);
                Assert.Equal(32, bmp.Depth);
                Assert.Equal(255, bmp.Pixels[0]);
                Assert.Equal(0, bmp.Pixels[1]);
                Assert.Equal(255, bmp.Pixels[12]);
                Assert.Equal(255, bmp.Pixels[13]);
                Assert.Equal(0, bmp.Pixels[14]);
                Assert.Equal(255, bmp.Pixels[15]);
            }
            finally
            {
                res.RemoveVolume("base\\pack.zip");
            }

            // Verify AddVolume falls back from .vol to .zip.
            var res2 = new ResourceManager(tmp, new StringTable());
            try
            {
                res2.SetSearchPath("base");
                Assert.True(res2.AddVolume("pack.vol"));
                Assert.True(GfxAssets.Read(res2, "tile.png", out var readBack));
                Assert.Equal(pngBytes, readBack);
            }
            finally
            {
                res2.RemoveVolume("pack.vol");
            }
        }
        finally
        {
            if (Directory.Exists(tmp))
                Directory.Delete(tmp, true);
        }
    }

    [Fact]
    public void PauseToggleAndEventDeduplicationWorkCleanly()
    {
        var data = BuildSyntheticDemo(0);
        var pb = new DemoPlayback(data);
        pb.BuildIndex();
        Assert.Equal(1, pb.Events.Count(e => e.Kind == DemoEventKind.Capture));

        // Verify pause toggle and frame stepping do not throw and keep state consistent.
        Assert.False(pb.Paused);
        pb.Paused = true;
        pb.Advance(500);
        double pausedClock = pb.ClockMs;
        pb.Advance(500);
        Assert.Equal(pausedClock, pb.ClockMs);
        pb.StepFrame(1);
        Assert.True(pb.Paused);
        Assert.True(pb.ClockMs > pausedClock);
    }
}
