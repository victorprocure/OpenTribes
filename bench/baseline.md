# Baseline

Commit 396da9b (main), Release build, 2026-12-01. AMD Ryzen 9 3900X (12 cores, 24 threads), Linux 7.3.5 (CachyOS),
.NET SDK 10.0.114. Game data: Tribes 1.11. Desktop session running, no other heavy programs.

## Scenario runs

Two sets of three runs each on the same build (`bench.py run`, then `bench.py compare` of the two sets). Times in ms,
allocation in KB per frame, all runs of the first set together.

| Scenario | Frames | avg | p50 | p95 | p99 | max | alloc KB |
|---|---|---|---|---|---|---|---|
| client-demo | 33929 | 2.211 | 2.190 | 3.017 | 4.287 | 224.87 | 222.8 |
| server-bots | 9912 | 0.589 | 0.390 | 1.615 | 2.135 | 9.58 | 146.3 |
| server-clients | 3005 | 0.280 | 0.213 | 0.444 | 0.924 | 33.13 | 27.7 |

## Noise floor

The spread between runs of the same build, largest of the six runs, as a percentage of the mean:

| Scenario | avg | p95 | p99 | alloc |
|---|---|---|---|---|
| client-demo | 20% | 66% | 63% | 3% |
| server-bots | 5% | 14% | 9% | 0.1% |
| server-clients | 13% | 22% | 57% | 13% |

Two of the six client runs were disturbed (avg 2.65 and 2.53 ms against 2.15 to 2.22 ms for the other four). Undisturbed
client runs agree to about 3% on the average. Read the client numbers from runs that agree with each other, and run again
when one set has an outlier.

- `server-bots` is the reference for server work: it runs on the virtual clock, so a change in its average beyond 5% or in its
  allocation beyond 0.1% is real.
- `server-clients` depends on when packets arrive in real time, so its allocation moves with the timing too.
- The p99 and maximum of every scenario are noisy. Use them to find spikes, not to judge a small change.

## Microbenchmarks

`OpenTribes.Benchmarks` with `--job short` on the same machine, before the performance fixes:

| Benchmark | Mean | Allocated |
|---|---|---|
| TerrainDraw.DrawNoLight | 531.7 us | 392.21 KB |
| TerrainDraw.DrawWithDynamicLight | 815.7 us | 701.14 KB |
| GuiHudLayout.RenderChatDisplay200Lines | 455.0 us | 598.95 KB |
| GuiHudLayout.RenderCenterPrint | 1.133 us | 1.13 KB |
| Interior.ProbeHit | 15.31 us | 0 B |
| Interior.ProbeMiss | 9.79 us | 0 B |
| Interior.DrawNewLightStep | 26.49 us | 224 B |
| PlayerUpdateMove.UpdateMoveRunning | 2.527 us | 1.21 KB |
| PlayerUpdateMove.UpdateMoveIdle | 2.426 us | 1.21 KB |
| ScriptCall.CallFlat | 1.587 us | 2.01 KB |
| RemoteGhost.AdvanceAfterGap(500 ms) | 48.44 us | 30.27 KB |
| WeatherBuild.BuildRain | 72.09 us | 208 B |

The short job has a large error on some cases (about a third of the mean for `AdvanceAfterGap` at 500 ms). Compare the
allocation for a hard result and the mean only for large changes.
