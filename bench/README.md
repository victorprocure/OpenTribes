# Benchmarks

`bench.py` times the client and the dedicated server in fixed scenarios. It needs a Release build and your copy of
Tribes 1.11 (the directory that holds `base/`). Close other heavy programs before a run.

    dotnet publish OpenTribes.sln -c Release -o out
    python3 bench/bench.py run --game /path/to/Tribes --save before.json
    # change the code, publish again
    python3 bench/bench.py run --game /path/to/Tribes --save after.json
    python3 bench/bench.py compare before.json after.json

Each scenario runs three times (`--runs`). One scenario runs with `--scenario NAME`.

| Scenario | What runs | Frames measured |
|---|---|---|
| `client-demo` | The client plays `Gallipoli.rec` (`--demo`) with offscreen video, no audio and no vsync | 25 s, from 3 s after the scene is built |
| `server-bots` | The server on Broadside with 8 AI players running between waypoints, on the virtual clock (no sleep) | 120 s of game time, after the first 5 s |
| `server-clients` | The server on Broadside in real time with 4 `tribes-netclient` players that spawn, run, turn, jet and fire | the frames that ran a tick, after the first 8 s |

The report gives per run and for all runs together the frame count, the average, p50, p95, p99 and maximum frame
time in ms, and the average allocation per frame in KB. `compare` marks a change that is larger than the spread
between the runs of either side (for allocation at least 1%). `server-bots` runs on the virtual clock, so its
allocation repeats to 0.1% and any marked allocation change there is real. The real-time scenarios vary more: see the
noise floor in `baseline.md`.

## Frame timing in the programs

`tribes` and `tribes-server` read two environment variables. With both unset the timing code does nothing.

| Variable | Effect |
|---|---|
| `OT_PERF_FRAMES=FILE` | One line per frame: the frame time in ms and the bytes the process allocated during it. The client writes `# scene` when a game or demo scene is built. The server writes only the frames that ran a 32 ms tick and leaves out its 1 ms sleep |
| `OT_PERF=N` | A summary line every N frames on stderr: average, p95, p99 and maximum, allocation, collections, and the time of each timed section |

Microbenchmarks of single hot paths are in `OpenTribes.Benchmarks`.
