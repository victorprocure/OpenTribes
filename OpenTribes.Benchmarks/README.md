# OpenTribes.Benchmarks

BenchmarkDotNet microbenchmarks for the hot paths touched by the hardening fixes and for the per-frame costs filed as issues. They need no game data and no GL context: worlds are built from generated files and the renderers draw to a device that does nothing, so the CPU work is measured and GL uploads are not.

Always run in Release.

## Run

All benchmarks:

```sh
dotnet run -c Release --project OpenTribes.Benchmarks -- --filter '*'
```

One class or method:

```sh
dotnet run -c Release --project OpenTribes.Benchmarks -- --filter '*WeatherBuild*'
dotnet run -c Release --project OpenTribes.Benchmarks -- --filter '*TurretAim*AimHostileAngle*'
```

List them without running:

```sh
dotnet run -c Release --project OpenTribes.Benchmarks -- --list flat
```

## Short run

A quick check with fewer iterations. Less precise, enough to see an order of magnitude or an allocation change:

```sh
dotnet run -c Release --project OpenTribes.Benchmarks -- --filter '*' --job short
```

`--job dry` runs every benchmark once and only proves that it works.

## Benchmarks

| Class | Covers | Issue |
|---|---|---|
| `ScriptCallBenchmarks` | `Interpreter.CallFunction`, flat and recursive | #46 |
| `TurretAimBenchmarks` | `TurretControl.Aim` and its angle wrap | #53 |
| `RemoteGhostCatchUpBenchmarks` | `RemotePlayer.Advance` after a frame gap | #81 |
| `LightningBoltCountBenchmarks` | `BeamVisual.BoltCount` | #59 |
| `TerrainDrawBenchmarks` | `TerrainRenderer.Draw` with and without a dynamic light (tile atlas build) | #60 |
| `WeatherBuildBenchmarks` | `WeatherEffect.Build` with full rain | #76 |
| `GuiHudLayoutBenchmarks` | chat display with 200 history lines, center print | #78 |
| `InteriorBenchmarks` | `InteriorRenderer.Probe`, light atlas per light step | #79 |
| `PlayerUpdateMoveBenchmarks` | `Player.UpdateMove` | #82 |

The unit test fixtures (`OpenTribes.Tests/Fixtures.cs`) are compiled into this project by a link, not copied.

## Comparing builds

BenchmarkDotNet writes results to `BenchmarkDotNet.Artifacts/`, which is not tracked. To compare a change with a build before it, run the same filter on both checkouts on the same machine and compare the Mean and Allocated columns. Allocation differences are exact. Timing differences below the Error column are noise.
