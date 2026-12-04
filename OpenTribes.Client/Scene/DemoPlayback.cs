namespace OpenTribes.Client.Scene;

using OpenTribes.Game;

/// <summary>The category of a highlighted demo timeline event.</summary>
public enum DemoEventKind
{
    /// <summary>A server-reported disc or grenade midair hit.</summary>
    Midair,
    /// <summary>A flag capture or grab.</summary>
    Capture,
    /// <summary>A kill report.</summary>
    Kill,
    /// <summary>A player death.</summary>
    Death,
}

/// <summary>One indexed timeline marker in a recording.</summary>
/// <param name="TimeMs">The event time in milliseconds.</param>
/// <param name="Kind">The event category.</param>
/// <param name="Text">The event description.</param>
public sealed record DemoEventMark(double TimeMs, DemoEventKind Kind, string Text);

/// <summary>Plays a <c>.rec</c> demo with periodic in-memory checkpoints for fast seeking, rewind, pause, and speed control.</summary>
public sealed class DemoPlayback
{
    /// <summary>The time interval between full in-memory checkpoints, in milliseconds.</summary>
    public const double CheckpointIntervalMs = 8000;

    /// <summary>The supported playback speed presets.</summary>
    public static readonly double[] SpeedPresets = [0.1, 0.25, 0.5, 1.0, 2.0, 4.0, 8.0, 16.0];

    private sealed record Checkpoint(double TimeMs, int RecordIndex, ClientSnapshot State);

    private readonly List<Checkpoint> _checkpoints = [];
    private readonly List<DemoEventMark> _events = [];

    /// <summary>The parsed demo file.</summary>
    public DemoFile Demo { get; }
    /// <summary>The client world the packets feed.</summary>
    public ClientWorld World { get; } = new();
    /// <summary>The connection that decodes the packets.</summary>
    public ClientGameConnection Conn { get; }
    /// <summary>Called with every decoded packet.</summary>
    public Action<DecodedPacket>? OnPacket { get; set; }
    /// <summary>Called with the client clock step after each 32 ms frame.</summary>
    public Action<double>? OnFrame { get; set; }
    private int _next;
    /// <summary>The client clock in milliseconds.</summary>
    public double ClockMs { get; private set; }
    /// <summary>The total duration of the demo in milliseconds.</summary>
    public double DurationMs { get; private set; }
    /// <summary>The time in milliseconds when the mission environment finishes loading.</summary>
    public double StartMs { get; private set; }
    /// <summary>True when demo playback is paused.</summary>
    public bool Paused { get; set; }
    /// <summary>The current playback speed multiplier.</summary>
    public double Speed { get; set; } = 1.0;
    /// <summary>The number of packets applied so far.</summary>
    public long PacketsApplied { get; set; }
    /// <summary>The indexed timeline events sorted by time.</summary>
    public IReadOnlyList<DemoEventMark> Events => _events;
    /// <summary>The number of saved seek checkpoints.</summary>
    public int CheckpointCount => _checkpoints.Count;

    /// <summary>Parses a demo and prepares the client world.</summary>
    /// <param name="data">The bytes of the <c>.rec</c> file.</param>
    public DemoPlayback(byte[] data)
    {
        Demo = DemoFile.Parse(data);
        Conn = new ClientGameConnection(World);
        World.PlayerId = (int)Demo.ClientId;
        World.ServerId = (int)Demo.ServerId;
        World.DemoVersionMinor = Demo.VersionMinor;
        World.DataBlocks.WideHeader = Demo.VersionMinor > 0;
        DurationMs = Demo.Records.Count > 0 ? Demo.Records[^1].Time : 0;
    }

    /// <summary>True when every record has played.</summary>
    public bool Finished => _next >= Demo.Records.Count;

    /// <summary>Scans the recording once to build seek checkpoints and event markers.</summary>
    public void BuildIndex()
    {
        _checkpoints.Clear();
        _events.Clear();
        var w = new ClientWorld
        {
            PlayerId = (int)Demo.ClientId,
            ServerId = (int)Demo.ServerId,
            DemoVersionMinor = Demo.VersionMinor,
        };
        w.DataBlocks.WideHeader = Demo.VersionMinor > 0;
        var conn = new ClientGameConnection(w);

        double currentMs = 0;
        double lastRemoteKillMs = -1000;
        string PlayerName(string id) =>
            int.TryParse(id, out var slot) && w.Players.Get(slot) is { Name.Length: > 0 } p ? p.Name : id;

        w.OnRemoteCall = (name, args) =>
        {
            var lower = name.ToLowerInvariant();
            switch (lower)
            {
                case "midairdisc" when args.Length >= 2:
                    _events.Add(new(currentMs, DemoEventKind.Midair, $"Disc MA: {PlayerName(args[0])} -> {PlayerName(args[1])}"));
                    break;
                case "midairnade" when args.Length >= 2:
                    _events.Add(new(currentMs, DemoEventKind.Midair, $"Nade MA: {PlayerName(args[0])} -> {PlayerName(args[1])}"));
                    break;
                case "flagcaptured" when args.Length >= 2:
                    _events.Add(new(currentMs, DemoEventKind.Capture, $"{PlayerName(args[1])} captured a flag"));
                    break;
                case "killtrak" when args.Length >= 3:
                    AddKillMark(args[0], args[1], args[2]);
                    break;
                case "killupdate" when args.Length >= 3:
                    AddKillMark(args[1], args[0], args[2]);
                    break;
                case "t" when args.Length >= 4 && args[0].Equals("KD add", StringComparison.OrdinalIgnoreCase):
                    AddKillMark(args[2], args[3], args[1]);
                    break;
            }
        };

        void AddKillMark(string killer, string victim, string weapon)
        {
            lastRemoteKillMs = currentMs;
            string vName = PlayerName(victim);
            if (killer == "0" || killer == victim)
                _events.Add(new(currentMs, DemoEventKind.Death, $"{vName} died ({weapon})"));
            else
                _events.Add(new(currentMs, DemoEventKind.Kill, $"{PlayerName(killer)} -> {vName} ({weapon})"));
        }

        _checkpoints.Add(new(0, 0, ClientSnapshot.Capture(conn)));
        double nextCheckpointMs = CheckpointIntervalMs;
        bool sawAlways = false;
        bool sawCamera = false;
        int chatSeen = 0;
        var deadGhosts = new Dictionary<int, (ClientGhost Ghost, bool Dead)>();

        for (var i = 0; i < Demo.Records.Count; ++i)
        {
            var rec = Demo.Records[i];
            currentMs = rec.Time;
            if (rec.Kind == DemoRecordKind.Packet)
            {
                w.NetTimeMs = rec.Time;
                conn.Receive(rec.Packet);

                // Extract stock server system messages (type 0) when a mod does not send remote kill/cap calls.
                for (; chatSeen < w.Players.Chat.Count; ++chatSeen)
                {
                    int type = chatSeen < w.Players.ChatTypes.Count ? w.Players.ChatTypes[chatSeen] : 0;
                    if (type != 0)
                        continue;
                    string text = w.Players.StripVoice(w.Players.Chat[chatSeen]).Trim();
                    if (text.Length == 0)
                        continue;
                    if (text.Contains("captured the ", StringComparison.OrdinalIgnoreCase) && text.Contains("flag", StringComparison.OrdinalIgnoreCase))
                        _events.Add(new(currentMs, DemoEventKind.Capture, text));
                    else if (text.Contains("midair", StringComparison.OrdinalIgnoreCase) || text.Contains("mid-air", StringComparison.OrdinalIgnoreCase))
                        _events.Add(new(currentMs, DemoEventKind.Midair, text));
                    else if (currentMs - lastRemoteKillMs > 150 &&
                             (text.Contains("falls victim to", StringComparison.OrdinalIgnoreCase) ||
                              text.Contains("mowed down", StringComparison.OrdinalIgnoreCase) ||
                              text.Contains("eliminated", StringComparison.OrdinalIgnoreCase) ||
                              text.Contains("caught ", StringComparison.OrdinalIgnoreCase)))
                    {
                        lastRemoteKillMs = currentMs;
                        _events.Add(new(currentMs, DemoEventKind.Kill, text));
                    }
                }

                // Track player death transitions as a fallback death marker.
                foreach (var g in w.Ghosts.All())
                {
                    if (g.Class != "Player")
                        continue;
                    bool dead = g.State.TryGetValue("dead", out var dv) && Db.ToDouble(dv) != 0;
                    if (deadGhosts.TryGetValue(g.Index, out var prev) && ReferenceEquals(prev.Ghost, g) && !prev.Dead && dead)
                    {
                        if (currentMs - lastRemoteKillMs > 250)
                        {
                            string who = g.State.TryGetValue("controlClient", out var cc) && w.Players.Get((int)Db.ToDouble(cc)) is { Name.Length: > 0 } p
                                ? p.Name : $"Player {g.Index}";
                            _events.Add(new(currentMs, DemoEventKind.Death, $"{who} died"));
                        }
                    }
                    deadGhosts[g.Index] = (g, dead);
                }

                if (!sawAlways && w.AlwaysDone)
                {
                    sawAlways = true;
                    StartMs = rec.Time;
                    _checkpoints.Add(new(rec.Time, i + 1, ClientSnapshot.Capture(conn)));
                    nextCheckpointMs = rec.Time + CheckpointIntervalMs;
                }
                if (sawAlways && !sawCamera && w.Psc.ControlGhost >= 0)
                {
                    sawCamera = true;
                    StartMs = rec.Time;
                    _checkpoints.Add(new(rec.Time, i + 1, ClientSnapshot.Capture(conn)));
                    nextCheckpointMs = rec.Time + CheckpointIntervalMs;
                }
                else if (sawAlways && rec.Time >= nextCheckpointMs)
                {
                    _checkpoints.Add(new(rec.Time, i + 1, ClientSnapshot.Capture(conn)));
                    nextCheckpointMs = rec.Time + CheckpointIntervalMs;
                }
            }
            else if (rec.Kind == DemoRecordKind.Move)
            {
                w.Psc.Moves.Add(rec.Move);
            }
        }
        DurationMs = Math.Max(DurationMs, currentMs);
        _events.Sort((a, b) => a.TimeMs.CompareTo(b.TimeMs));
    }

    /// <summary>Advances the client clock in frames of 32 ms.</summary>
    /// <param name="ms">The clock to reach, in milliseconds.</param>
    public void StepTo(double ms)
    {
        while (ClockMs < ms)
        {
            ClockMs += 32;
            ApplyUntil(ClockMs, OnPacket);
            OnFrame?.Invoke(0.032);
        }
    }

    /// <summary>Advances the client clock by a real-time delta scaled by <see cref="Speed"/>.</summary>
    /// <param name="deltaMs">The elapsed real time in milliseconds.</param>
    public void Advance(double deltaMs)
    {
        if (Paused || Finished || deltaMs <= 0)
            return;
        double target = Math.Min(DurationMs, ClockMs + (deltaMs * Speed));
        ClockMs = target;
        ApplyUntil(ClockMs, OnPacket);
    }

    /// <summary>Seeks forward or backward to the target time using saved checkpoints.</summary>
    /// <param name="targetMs">The target time in milliseconds.</param>
    /// <param name="afterRestore">Called immediately after a checkpoint is restored so visuals can rebuild.</param>
    /// <param name="warmupPacket">Called for packets in the short warm-up window right before the target time.</param>
    /// <returns>True when the seek completed.</returns>
    public bool Seek(double targetMs, Action? afterRestore = null, Action<DecodedPacket>? warmupPacket = null)
    {
        if (Demo.Records.Count == 0)
            return false;
        targetMs = Math.Clamp(targetMs, 0, DurationMs);

        // Fast path: short forward seek within the current checkpoint span.
        if (targetMs >= ClockMs && targetMs - ClockMs <= CheckpointIntervalMs && World.AlwaysDone)
        {
            double warmupStart = Math.Max(ClockMs, targetMs - 256);
            ApplyUntil(warmupStart, null);
            afterRestore?.Invoke();
            ApplyUntil(targetMs, warmupPacket ?? OnPacket);
            ClockMs = targetMs;
            return true;
        }

        if (_checkpoints.Count == 0)
            BuildIndex();

        // Binary search for the latest checkpoint at or before targetMs.
        int lo = 0, hi = _checkpoints.Count - 1, best = 0;
        while (lo <= hi)
        {
            int mid = (lo + hi) >> 1;
            if (_checkpoints[mid].TimeMs <= targetMs)
            {
                best = mid;
                lo = mid + 1;
            }
            else
            {
                hi = mid - 1;
            }
        }

        var cp = _checkpoints[best];
        cp.State.Restore(Conn);
        _next = cp.RecordIndex;
        ClockMs = cp.TimeMs;

        // Decode silently up to 256 ms before targetMs, rebuild visuals once, then warm up the final frames.
        double warmStart = Math.Max(cp.TimeMs, targetMs - 256);
        ApplyUntil(warmStart, null);
        afterRestore?.Invoke();
        ApplyUntil(targetMs, warmupPacket ?? OnPacket);
        ClockMs = targetMs;
        return true;
    }

    /// <summary>Pauses playback and steps by a number of 32 ms demo ticks.</summary>
    /// <param name="deltaFrames">The number of ticks to step (negative to step backward).</param>
    /// <param name="afterRestore">Called after a checkpoint restore.</param>
    /// <param name="warmupPacket">Called for warm-up packets.</param>
    public void StepFrame(int deltaFrames, Action? afterRestore = null, Action<DecodedPacket>? warmupPacket = null)
    {
        Paused = true;
        double target = Math.Clamp(ClockMs + (deltaFrames * 32.0), 0, DurationMs);
        if (deltaFrames > 0 && target > ClockMs)
        {
            ClockMs = target;
            ApplyUntil(ClockMs, warmupPacket ?? OnPacket);
        }
        else
        {
            Seek(target, afterRestore, warmupPacket);
        }
    }

    /// <summary>Jumps to the next or previous event marker.</summary>
    /// <param name="direction">Positive for next event, negative for previous event.</param>
    /// <param name="leadMs">Milliseconds to land before the event so the setup is visible.</param>
    /// <param name="afterRestore">Called after a checkpoint restore.</param>
    /// <param name="warmupPacket">Called for warm-up packets.</param>
    /// <returns>The selected event, or null when none exists in that direction.</returns>
    public DemoEventMark? JumpEvent(int direction, double leadMs = 3000, Action? afterRestore = null, Action<DecodedPacket>? warmupPacket = null)
    {
        if (_events.Count == 0)
            return null;
        DemoEventMark? target = null;
        if (direction >= 0)
        {
            double threshold = ClockMs + leadMs + 500;
            foreach (var e in _events)
            {
                if (e.TimeMs > threshold)
                {
                    target = e;
                    break;
                }
            }
            target ??= _events[0];
        }
        else
        {
            double threshold = ClockMs + leadMs - 1500;
            for (int i = _events.Count - 1; i >= 0; --i)
            {
                if (_events[i].TimeMs < threshold)
                {
                    target = _events[i];
                    break;
                }
            }
            target ??= _events[^1];
        }
        double landMs = Math.Max(StartMs, target.TimeMs - leadMs);
        Seek(landMs, afterRestore, warmupPacket);
        return target;
    }

    /// <summary>Moves playback speed up or down one preset step.</summary>
    /// <param name="step">Positive to speed up, negative to slow down.</param>
    public void ChangeSpeed(int step)
    {
        int best = 0;
        double bestDiff = double.MaxValue;
        for (int i = 0; i < SpeedPresets.Length; ++i)
        {
            double diff = Math.Abs(SpeedPresets[i] - Speed);
            if (diff < bestDiff)
            {
                bestDiff = diff;
                best = i;
            }
        }
        int next = Math.Clamp(best + step, 0, SpeedPresets.Length - 1);
        Speed = SpeedPresets[next];
    }

    /// <summary>Sets playback speed back to 1.0x.</summary>
    public void ResetSpeed() => Speed = 1.0;

    /// <summary>Plays until the always phase is complete (the environment ghosts exist) or the limit passed.</summary>
    /// <param name="limitMs">The limit in milliseconds.</param>
    public void StepUntilEnvironment(double limitMs = 20000)
    {
        while (!World.AlwaysDone && ClockMs < limitMs && !Finished)
            StepTo(ClockMs + 32);
    }

    private void ApplyUntil(double targetMs, Action<DecodedPacket>? sink)
    {
        while (_next < Demo.Records.Count && Demo.Records[_next].Time <= targetMs)
        {
            var rec = Demo.Records[_next++];
            switch (rec.Kind)
            {
                case DemoRecordKind.Packet:
                    World.NetTimeMs = rec.Time;
                    var pkt = Conn.Receive(rec.Packet);
                    ++PacketsApplied;
                    sink?.Invoke(pkt);
                    break;
                case DemoRecordKind.Move:
                    World.Psc.Moves.Add(rec.Move);
                    break;
                case DemoRecordKind.Action:
                case DemoRecordKind.Other:
                default:
                    break;
            }
        }
    }
}
