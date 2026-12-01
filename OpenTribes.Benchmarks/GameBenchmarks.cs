namespace OpenTribes.Benchmarks;

using BenchmarkDotNet.Attributes;
using OpenTribes.Client.Scene;
using OpenTribes.Game;
using OpenTribes.Script;

/// <summary>The call path of the script interpreter (#46 added a depth count to it).</summary>
[MemoryDiagnoser]
public class ScriptCallBenchmarks
{
    private Interpreter _in = null!;
    private readonly string[] _flat = ["1", "2"];
    private readonly string[] _deep = ["12"];

    /// <summary>Defines a flat function and a recursive one.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _in = new Interpreter();
        _in.SetOutput(_ => { });
        _in.Evaluate("function add(%a, %b) { return %a + %b; }");
        _in.Evaluate("function fib(%n) { if (%n < 2) return %n; return fib(%n - 1) + fib(%n - 2); }");
    }

    /// <summary>One call of a function with two arguments and no nested call.</summary>
    /// <returns>The result text.</returns>
    [Benchmark]
    public string CallFlat() => _in.CallFunction("add", _flat);

    /// <summary>A recursive function: 465 calls, 12 levels deep.</summary>
    /// <returns>The result text.</returns>
    [Benchmark]
    public string CallRecursiveFib12() => _in.CallFunction("fib", _deep);
}

/// <summary>The turret aim step, which wraps the rotation and elevation (#53 added a range check before the wrap loops).</summary>
[MemoryDiagnoser]
public class TurretAimBenchmarks
{
    private TurretControl _turret = null!;
    private Move _move;

    /// <summary>Creates a turret in the control mode.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _turret = new TurretControl { Mode = 3, Params = new TurretAimParams(2.0f, 1.0f, false, -1.0f, 1.0f) };
        _move = new Move { Turn = 0.5f, Pitch = 0.1f };
    }

    /// <summary>One aim step with the angles already in range, as in play.</summary>
    [Benchmark(Baseline = true)]
    public void AimInRange()
    {
        _turret.Rotation = 1.0f;
        _turret.Elevation = 0.0f;
        _turret.Aim(_move, 0.032f);
    }

    /// <summary>One aim step with a rotation a few turns out, so the wrap loop runs several times.</summary>
    [Benchmark]
    public void AimFewTurnsOut()
    {
        _turret.Rotation = 60.0f;
        _turret.Elevation = 0.0f;
        _turret.Aim(_move, 0.032f);
    }

    /// <summary>One aim step with a rotation of 1e30 (a hostile server value that the range check resets).</summary>
    [Benchmark]
    public void AimHostileAngle()
    {
        _turret.Rotation = 1e30f;
        _turret.Elevation = 0.0f;
        _turret.Aim(_move, 0.032f);
    }
}

/// <summary>The catch-up of a remote player ghost after a frame gap (#81 capped the gap at 1024 ms).</summary>
[MemoryDiagnoser]
public class RemoteGhostCatchUpBenchmarks
{
    private RemotePlayer _ghost = null!;
    private uint _now;

    /// <summary>The frame gap in ms: a 30 Hz frame, half a second and a stall of five seconds.</summary>
    [Params(32, 500, 5000)]
    public int GapMs { get; set; }

    /// <summary>Spawns a player on flat terrain and registers it as a remote ghost.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var world = new FlatWorld("remote-ghost");
        var player = world.Spawn("100 100 52");
        _ghost = new RemotePlayer(player);
        _now = 100000;
        float[] pos = [100f, 100f, 50.1f], vel = [0f, 0f, 0f];
        _ghost.Place(_now, pos, vel, 0.4f, 0.0f, true);
        _ghost.Register(_now);
        _ghost.Advance(_now + 512);
        _now += 512;
    }

    /// <summary>One frame of <see cref="GapMs"/> ms.</summary>
    [Benchmark]
    public void AdvanceAfterGap()
    {
        _now += (uint)GapMs;
        _ghost.Advance(_now);
    }
}

/// <summary>The bolt count of a Lightning projectile (#59 clamped it).</summary>
[MemoryDiagnoser]
public class LightningBoltCountBenchmarks
{
    private double _segments;

    /// <summary>The numSegments from the datablock: the stock value and a hostile one.</summary>
    [Params(5.0, 1e9)]
    public double Segments { get; set; }

    /// <summary>Copies the parameter to a field so the call is not folded.</summary>
    [GlobalSetup]
    public void Setup() => _segments = Segments;

    /// <summary>The count for a Lightning projectile.</summary>
    /// <returns>The bolt count.</returns>
    [Benchmark]
    public int BoltCountLightning() => BeamVisual.BoltCount("Lightning", _segments);
}

/// <summary>One player move step with a real datablock (#82: it reads 16 datablock fields by name per step).</summary>
[MemoryDiagnoser]
public class PlayerUpdateMoveBenchmarks
{
    private Player _player = null!;
    private Move _run;
    private Move _idle;
    private readonly float[] _home = [100f, 100f, 50.5f];

    /// <summary>Spawns a player on flat terrain.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var world = new FlatWorld("player-move");
        _player = world.Spawn("100 100 50.5");
        _run = new Move { Forward = 1.0f, Turn = 0.01f };
        _idle = new Move();
        for (var i = 0; i < 64; ++i)
            _player.UpdateMove(_run);
    }

    /// <summary>One step running forward, from rest on the ground. It includes the reset of the position, a few stores.</summary>
    [Benchmark]
    public void UpdateMoveRunning()
    {
        Reset();
        _player.UpdateMove(_run);
    }

    /// <summary>One step with no input, from rest on the ground.</summary>
    [Benchmark]
    public void UpdateMoveIdle()
    {
        Reset();
        _player.UpdateMove(_idle);
    }

    // Puts the player back at rest on the ground, so every step starts from the same state.
    private void Reset()
    {
        _player.SetPosition(_home);
        Array.Clear(_player.Velocity);
    }
}
