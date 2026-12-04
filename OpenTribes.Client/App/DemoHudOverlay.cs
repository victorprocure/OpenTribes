namespace OpenTribes.Client.App;

using System.Globalization;
using OpenTribes.Client.Scene;
using OpenTribes.Platform.Gfx;

/// <summary>Draws the bottom demo transport bar and handles mouse scrubbing and VLC/CNQ3 hotkeys.</summary>
public sealed class DemoHudOverlay
{
    private readonly record struct ButtonRect(string Id, string Label, int X, int Y, int W, int H);

    private readonly List<ButtonRect> _buttons = [];
    private int _barX, _barY, _barW, _barH;
    private int _trackX, _trackY, _trackW, _trackH;
    private int _lastW, _lastH;
    private int _mouseX = -1, _mouseY = -1;
    private bool _dragging;

    /// <summary>True when the bottom HUD bar is visible.</summary>
    public bool Visible { get; set; } = true;

    /// <summary>Handles a demo transport key press.</summary>
    /// <param name="game">The active live game.</param>
    /// <param name="scancode">The SDL scancode.</param>
    /// <param name="mod">The SDL key modifier mask.</param>
    /// <param name="repeat">True when this is a key repeat event.</param>
    /// <returns>True when the demo HUD consumed the key.</returns>
    public bool HandleKey(LiveGame game, uint scancode, ushort mod, bool repeat)
    {
        if (game.Demo == null)
            return false;
        bool shift = (mod & 0x0003) != 0;
        switch (scancode)
        {
            case 44: // Space
            case 19: // P
                if (repeat) return true;
                game.ToggleDemoPause();
                return true;
            case 80: // Left
                game.SeekDemo(game.Demo.ClockMs - (shift ? 30000 : 5000));
                return true;
            case 79: // Right
                game.SeekDemo(game.Demo.ClockMs + (shift ? 30000 : 5000));
                return true;
            case 54: // Comma
                game.StepDemoFrame(-1);
                return true;
            case 55: // Period
                game.StepDemoFrame(1);
                return true;
            case 45: // Minus
            case 47: // Left bracket
                if (repeat) return true;
                game.ChangeDemoSpeed(-1);
                return true;
            case 46: // Equals
            case 48: // Right bracket
                if (repeat) return true;
                game.ChangeDemoSpeed(1);
                return true;
            case 42: // Backspace
                if (repeat) return true;
                game.ResetDemoSpeed();
                return true;
            case 5:  // B
            case 75: // PageUp
                if (repeat) return true;
                game.JumpDemoEvent(-1, shift ? 0 : 3000);
                return true;
            case 17: // N
            case 78: // PageDown
                if (repeat) return true;
                game.JumpDemoEvent(1, shift ? 0 : 3000);
                return true;
            case 74: // Home
                if (repeat) return true;
                game.SeekDemo(game.Demo.StartMs);
                return true;
            case 77: // End
                if (repeat) return true;
                game.SeekDemo(Math.Max(game.Demo.StartMs, game.Demo.DurationMs - 1000));
                return true;
            case 11: // H
                if (repeat) return true;
                Visible = !Visible;
                _dragging = false;
                return true;
            default:
                return false;
        }
    }

    /// <summary>Handles mouse motion over the demo window.</summary>
    /// <param name="game">The active live game.</param>
    /// <param name="px">The cursor x coordinate in surface pixels.</param>
    /// <param name="py">The cursor y coordinate in surface pixels.</param>
    /// <returns>True when the demo HUD consumed the motion.</returns>
    public bool HandleMouseMotion(LiveGame game, int px, int py)
    {
        _mouseX = px;
        _mouseY = py;
        if (!Visible || game.Demo == null)
            return false;
        if (_dragging)
        {
            ScrubTo(game, px);
            return true;
        }
        return InsideBar(px, py);
    }

    /// <summary>Handles a mouse button event over the demo window.</summary>
    /// <param name="game">The active live game.</param>
    /// <param name="button">The button index (0 for left).</param>
    /// <param name="down">True for press, false for release.</param>
    /// <param name="px">The cursor x coordinate in surface pixels.</param>
    /// <param name="py">The cursor y coordinate in surface pixels.</param>
    /// <returns>True when the demo HUD consumed the event.</returns>
    public bool HandleMouseButton(LiveGame game, int button, bool down, int px, int py)
    {
        _mouseX = px;
        _mouseY = py;
        if (game.Demo == null)
            return false;
        if (button != 0)
            return Visible && InsideBar(px, py);
        if (!down)
        {
            if (!_dragging)
                return false;
            _dragging = false;
            return true;
        }
        if (!Visible)
            return false;
        if (_lastW > 0 && _lastH > 0)
            ComputeLayout(_lastW, _lastH, game.Demo);
        if (InsideTrack(px, py))
        {
            _dragging = true;
            ScrubTo(game, px);
            return true;
        }
        foreach (var b in _buttons)
        {
            if (px >= b.X && px <= b.X + b.W && py >= b.Y && py <= b.Y + b.H)
            {
                InvokeButton(game, b.Id);
                return true;
            }
        }
        return InsideBar(px, py);
    }

    /// <summary>Draws the bottom demo transport bar and event markers.</summary>
    /// <param name="dev">The graphics device.</param>
    /// <param name="game">The active live game.</param>
    public void Render(IGfxDevice dev, LiveGame? game)
    {
        if (game?.Demo == null || !Visible)
            return;
        var demo = game.Demo;
        _lastW = dev.Width;
        _lastH = dev.Height;
        int scale = dev.Width >= 1100 ? 2 : 1;
        ComputeLayout(dev.Width, dev.Height, demo);

        // Panel background and border.
        dev.FillRectRgb(new GfxRect(_barX, _barY, _barX + _barW, _barY + _barH), 14, 19, 22, 0.86f);
        dev.FillRectRgb(new GfxRect(_barX, _barY, _barX + _barW, _barY + 1), 76, 128, 114, 0.90f);

        int pad = 8 * scale;
        int y1 = _barY + (5 * scale);
        int x = _barX + pad;

        // Status badge (PLAY / PAUSED).
        string state = demo.Paused ? "PAUSED" : "PLAY";
        int badgeW = Measure(state, scale) + (8 * scale);
        int badgeH = (7 * scale) + (4 * scale);
        if (demo.Paused)
            dev.FillRectRgb(new GfxRect(x, y1 - scale, x + badgeW, y1 - scale + badgeH), 204, 134, 34, 0.95f);
        else
            dev.FillRectRgb(new GfxRect(x, y1 - scale, x + badgeW, y1 - scale + badgeH), 40, 152, 108, 0.95f);
        DrawText(dev, x + (4 * scale), y1 + scale, state, scale, 10, 14, 16);
        x += badgeW + (6 * scale);

        // Speed badge.
        string speedText = demo.Speed.ToString("0.##", CultureInfo.InvariantCulture) + "X";
        int spdW = Measure(speedText, scale) + (8 * scale);
        bool nonUnity = Math.Abs(demo.Speed - 1.0) > 0.001;
        dev.FillRectRgb(new GfxRect(x, y1 - scale, x + spdW, y1 - scale + badgeH),
            nonUnity ? (byte)190 : (byte)45, nonUnity ? (byte)160 : (byte)70, nonUnity ? (byte)45 : (byte)82, 0.95f);
        DrawText(dev, x + (4 * scale), y1 + scale, speedText, scale, nonUnity ? (byte)16 : (byte)228, nonUnity ? (byte)16 : (byte)242, nonUnity ? (byte)16 : (byte)238);
        x += spdW + (8 * scale);

        // Clock: MM:SS.d / MM:SS.d.
        string clockText = FormatClock(demo.ClockMs) + " / " + FormatClock(demo.DurationMs);
        DrawText(dev, x, y1 + scale, clockText, scale, 178, 238, 214);
        x += Measure(clockText, scale) + (10 * scale);

        // Demo name and active event callout.
        string headerRight = game.ActiveDemoEventText.Length > 0 ? game.ActiveDemoEventText : game.DemoName;
        int maxHeaderChars = Math.Max(0, (_barX + _barW - pad - x) / (6 * scale));
        if (maxHeaderChars > 4 && headerRight.Length > 0)
        {
            if (headerRight.Length > maxHeaderChars)
                headerRight = headerRight[..(maxHeaderChars - 2)] + "..";
            bool hasEvent = game.ActiveDemoEventText.Length > 0;
            DrawText(dev, x, y1 + scale, headerRight, scale,
                hasEvent ? (byte)255 : (byte)184, hasEvent ? (byte)222 : (byte)204, hasEvent ? (byte)112 : (byte)198);
        }

        // Timeline track.
        dev.FillRectRgb(new GfxRect(_trackX, _trackY, _trackX + _trackW, _trackY + _trackH), 36, 48, 54, 0.95f);
        double frac = demo.DurationMs > 0 ? Math.Clamp(demo.ClockMs / demo.DurationMs, 0, 1) : 0;
        int fillW = (int)Math.Round(_trackW * frac);
        if (fillW > 0)
            dev.FillRectRgb(new GfxRect(_trackX, _trackY, _trackX + fillW, _trackY + _trackH), 84, 176, 146, 0.92f);

        // Event markers along the timeline track.
        if (demo.DurationMs > 0)
        {
            int tickW = Math.Max(2, scale);
            foreach (var ev in demo.Events)
            {
                double ef = Math.Clamp(ev.TimeMs / demo.DurationMs, 0, 1);
                int ex = _trackX + (int)Math.Round((_trackW - tickW) * ef);
                (byte r, byte g, byte b, int topPad) = ev.Kind switch
                {
                    DemoEventKind.Midair => ((byte)255, (byte)208, (byte)64, -2 * scale),
                    DemoEventKind.Capture => ((byte)72, (byte)224, (byte)240, -1 * scale),
                    DemoEventKind.Kill => ((byte)96, (byte)224, (byte)132, 0),
                    _ => ((byte)238, (byte)96, (byte)96, 2 * scale),
                };
                dev.FillRectRgb(new GfxRect(ex, _trackY + topPad, ex + tickW, _trackY + _trackH), r, g, b, 0.96f);
            }
        }

        // Playhead knob.
        int knobX = _trackX + fillW;
        int knobHalf = 2 * scale;
        dev.FillRectRgb(new GfxRect(knobX - knobHalf, _trackY - (2 * scale), knobX + knobHalf, _trackY + _trackH + (2 * scale)), 244, 250, 248, 1f);

        // Hover tooltip above track.
        if (_dragging || InsideTrack(_mouseX, _mouseY))
        {
            double hf = _trackW > 0 ? Math.Clamp((_mouseX - _trackX) / (double)_trackW, 0, 1) : 0;
            double hoverMs = hf * demo.DurationMs;
            string tip = FormatClock(hoverMs);
            var near = FindNearestEvent(demo, hoverMs, Math.Max(1500, demo.DurationMs * 0.015));
            if (near != null)
                tip += " | " + near.Kind + ": " + near.Text;
            int maxTip = Math.Max(16, (_barW / (6 * scale)) - 4);
            if (tip.Length > maxTip)
                tip = tip[..(maxTip - 2)] + "..";
            int tw = Measure(tip, scale) + (8 * scale);
            int th = (7 * scale) + (6 * scale);
            int tx = Math.Clamp(_mouseX - (tw / 2), _barX, _barX + _barW - tw);
            int ty = _barY - th - (4 * scale);
            if (ty >= 2)
            {
                dev.FillRectRgb(new GfxRect(tx, ty, tx + tw, ty + th), 16, 22, 26, 0.92f);
                dev.FillRectRgb(new GfxRect(tx, ty + th - 1, tx + tw, ty + th), 96, 176, 148, 0.9f);
                DrawText(dev, tx + (4 * scale), ty + (3 * scale), tip, scale, 232, 244, 240);
            }
        }

        // Transport buttons.
        foreach (var btn in _buttons)
        {
            bool hover = _mouseX >= btn.X && _mouseX <= btn.X + btn.W && _mouseY >= btn.Y && _mouseY <= btn.Y + btn.H;
            dev.FillRectRgb(new GfxRect(btn.X, btn.Y, btn.X + btn.W, btn.Y + btn.H),
                hover ? (byte)58 : (byte)34, hover ? (byte)86 : (byte)46, hover ? (byte)78 : (byte)52, 0.95f);
            int tx = btn.X + ((btn.W - Measure(btn.Label, scale)) / 2);
            int ty = btn.Y + ((btn.H - (7 * scale)) / 2);
            DrawText(dev, tx, ty, btn.Label, scale, hover ? (byte)255 : (byte)216, hover ? (byte)255 : (byte)230, hover ? (byte)255 : (byte)226);
        }

        // Event count summary on the right of the button row when space permits.
        if (_buttons.Count > 0)
        {
            int rightStart = _buttons[^1].X + _buttons[^1].W + (8 * scale);
            int ma = 0, cap = 0, kill = 0, death = 0;
            foreach (var ev in demo.Events)
            {
                switch (ev.Kind)
                {
                    case DemoEventKind.Midair: ++ma; break;
                    case DemoEventKind.Capture: ++cap; break;
                    case DemoEventKind.Kill: ++kill; break;
                    default: ++death; break;
                }
            }
            string summary = $"MA:{ma} CAP:{cap} K:{kill} D:{death}  [H:HIDE]";
            int sw = Measure(summary, scale);
            int sx = _barX + _barW - pad - sw;
            if (sx > rightStart)
                DrawText(dev, sx, _buttons[0].Y + ((_buttons[0].H - (7 * scale)) / 2), summary, scale, 166, 192, 186);
        }
    }

    private void ComputeLayout(int w, int h, DemoPlayback demo)
    {
        int scale = w >= 1100 ? 2 : 1;
        int marginX = 10 * scale;
        int marginBottom = 8 * scale;
        _barW = Math.Max(200, w - (marginX * 2));
        _barH = 54 * scale;
        _barX = marginX;
        _barY = Math.Max(0, h - _barH - marginBottom);

        int pad = 8 * scale;
        _trackX = _barX + pad;
        _trackY = _barY + (21 * scale);
        _trackW = Math.Max(40, _barW - (pad * 2));
        _trackH = 9 * scale;

        _buttons.Clear();
        int by = _barY + (35 * scale);
        int bh = 14 * scale;
        int bx = _barX + pad;
        int gap = 4 * scale;
        (string Id, string Label)[] specs =
        [
            ("start", "|<"),
            ("back", "-5S"),
            ("play", demo.Paused ? "PLAY" : "PAUSE"),
            ("fwd", "+5S"),
            ("end", ">|"),
            ("prevEv", "<EV"),
            ("nextEv", "EV>"),
            ("slow", "SPD-"),
            ("norm", "1X"),
            ("fast", "SPD+"),
        ];
        foreach (var (id, label) in specs)
        {
            int bw = Measure(label, scale) + (8 * scale);
            if (bx + bw > _barX + _barW - pad)
                break;
            _buttons.Add(new(id, label, bx, by, bw, bh));
            bx += bw + gap;
        }
    }

    private static void InvokeButton(LiveGame game, string id)
    {
        if (game.Demo == null)
            return;
        switch (id)
        {
            case "start": game.SeekDemo(game.Demo.StartMs); break;
            case "back": game.SeekDemo(game.Demo.ClockMs - 5000); break;
            case "play": game.ToggleDemoPause(); break;
            case "fwd": game.SeekDemo(game.Demo.ClockMs + 5000); break;
            case "end": game.SeekDemo(Math.Max(game.Demo.StartMs, game.Demo.DurationMs - 1000)); break;
            case "prevEv": game.JumpDemoEvent(-1); break;
            case "nextEv": game.JumpDemoEvent(1); break;
            case "slow": game.ChangeDemoSpeed(-1); break;
            case "norm": game.ResetDemoSpeed(); break;
            case "fast": game.ChangeDemoSpeed(1); break;
        }
    }

    private void ScrubTo(LiveGame game, int px)
    {
        if (game.Demo == null || _trackW <= 0)
            return;
        double f = Math.Clamp((px - _trackX) / (double)_trackW, 0, 1);
        game.SeekDemo(f * game.Demo.DurationMs);
    }

    private bool InsideBar(int x, int y) => x >= _barX && x <= _barX + _barW && y >= _barY && y <= _barY + _barH;
    private bool InsideTrack(int x, int y) => x >= _trackX - 4 && x <= _trackX + _trackW + 4 && y >= _trackY - 5 && y <= _trackY + _trackH + 5;

    private static DemoEventMark? FindNearestEvent(DemoPlayback demo, double ms, double maxDist)
    {
        DemoEventMark? best = null;
        double bestDist = maxDist;
        foreach (var e in demo.Events)
        {
            double d = Math.Abs(e.TimeMs - ms);
            if (d < bestDist)
            {
                bestDist = d;
                best = e;
            }
        }
        return best;
    }

    private static string FormatClock(double ms)
    {
        double sec = Math.Max(0, ms / 1000.0);
        int mins = (int)(sec / 60);
        double rem = sec - (mins * 60);
        return mins.ToString("00", CultureInfo.InvariantCulture) + ":" + rem.ToString("00.0", CultureInfo.InvariantCulture);
    }

    private static int Measure(string text, int scale) => text.Length * 6 * scale;

    private static void DrawText(IGfxDevice dev, int x, int y, string text, int scale, byte r, byte g, byte b)
    {
        int cx = x;
        foreach (char raw in text)
        {
            char c = char.ToUpperInvariant(raw);
            if (Glyphs.TryGetValue(c, out var rows))
            {
                for (int row = 0; row < 7; ++row)
                {
                    byte bits = rows[row];
                    for (int col = 0; col < 5; ++col)
                    {
                        if ((bits & (1 << (4 - col))) != 0)
                        {
                            int px = cx + (col * scale);
                            int py = y + (row * scale);
                            dev.FillRectRgb(new GfxRect(px, py, px + scale - 1, py + scale - 1), r, g, b, 1f);
                        }
                    }
                }
            }
            cx += 6 * scale;
        }
    }

    // Compact 5x7 uppercase ASCII font for palette-independent HUD rendering.
    private static readonly Dictionary<char, byte[]> Glyphs = new()
    {
        ['0'] = [0x0E, 0x11, 0x13, 0x15, 0x19, 0x11, 0x0E],
        ['1'] = [0x04, 0x0C, 0x04, 0x04, 0x04, 0x04, 0x0E],
        ['2'] = [0x0E, 0x11, 0x01, 0x02, 0x04, 0x08, 0x1F],
        ['3'] = [0x1F, 0x02, 0x04, 0x02, 0x01, 0x11, 0x0E],
        ['4'] = [0x02, 0x06, 0x0A, 0x12, 0x1F, 0x02, 0x02],
        ['5'] = [0x1F, 0x10, 0x1E, 0x01, 0x01, 0x11, 0x0E],
        ['6'] = [0x06, 0x08, 0x10, 0x1E, 0x11, 0x11, 0x0E],
        ['7'] = [0x1F, 0x01, 0x02, 0x04, 0x08, 0x08, 0x08],
        ['8'] = [0x0E, 0x11, 0x11, 0x0E, 0x11, 0x11, 0x0E],
        ['9'] = [0x0E, 0x11, 0x11, 0x0F, 0x01, 0x02, 0x0C],
        ['A'] = [0x0E, 0x11, 0x11, 0x1F, 0x11, 0x11, 0x11],
        ['B'] = [0x1E, 0x11, 0x11, 0x1E, 0x11, 0x11, 0x1E],
        ['C'] = [0x0E, 0x11, 0x10, 0x10, 0x10, 0x11, 0x0E],
        ['D'] = [0x1C, 0x12, 0x11, 0x11, 0x11, 0x12, 0x1C],
        ['E'] = [0x1F, 0x10, 0x10, 0x1E, 0x10, 0x10, 0x1F],
        ['F'] = [0x1F, 0x10, 0x10, 0x1E, 0x10, 0x10, 0x10],
        ['G'] = [0x0E, 0x11, 0x10, 0x17, 0x11, 0x11, 0x0F],
        ['H'] = [0x11, 0x11, 0x11, 0x1F, 0x11, 0x11, 0x11],
        ['I'] = [0x0E, 0x04, 0x04, 0x04, 0x04, 0x04, 0x0E],
        ['J'] = [0x07, 0x02, 0x02, 0x02, 0x02, 0x12, 0x0C],
        ['K'] = [0x11, 0x12, 0x14, 0x18, 0x14, 0x12, 0x11],
        ['L'] = [0x10, 0x10, 0x10, 0x10, 0x10, 0x10, 0x1F],
        ['M'] = [0x11, 0x1B, 0x15, 0x15, 0x11, 0x11, 0x11],
        ['N'] = [0x11, 0x19, 0x15, 0x13, 0x11, 0x11, 0x11],
        ['O'] = [0x0E, 0x11, 0x11, 0x11, 0x11, 0x11, 0x0E],
        ['P'] = [0x1E, 0x11, 0x11, 0x1E, 0x10, 0x10, 0x10],
        ['Q'] = [0x0E, 0x11, 0x11, 0x11, 0x15, 0x12, 0x0D],
        ['R'] = [0x1E, 0x11, 0x11, 0x1E, 0x14, 0x12, 0x11],
        ['S'] = [0x0F, 0x10, 0x10, 0x0E, 0x01, 0x01, 0x1E],
        ['T'] = [0x1F, 0x04, 0x04, 0x04, 0x04, 0x04, 0x04],
        ['U'] = [0x11, 0x11, 0x11, 0x11, 0x11, 0x11, 0x0E],
        ['V'] = [0x11, 0x11, 0x11, 0x11, 0x11, 0x0A, 0x04],
        ['W'] = [0x11, 0x11, 0x11, 0x15, 0x15, 0x1B, 0x11],
        ['X'] = [0x11, 0x11, 0x0A, 0x04, 0x0A, 0x11, 0x11],
        ['Y'] = [0x11, 0x11, 0x0A, 0x04, 0x04, 0x04, 0x04],
        ['Z'] = [0x1F, 0x01, 0x02, 0x04, 0x08, 0x10, 0x1F],
        [':'] = [0x00, 0x04, 0x04, 0x00, 0x04, 0x04, 0x00],
        ['.'] = [0x00, 0x00, 0x00, 0x00, 0x00, 0x0C, 0x0C],
        [','] = [0x00, 0x00, 0x00, 0x00, 0x04, 0x04, 0x08],
        ['/'] = [0x01, 0x01, 0x02, 0x04, 0x08, 0x10, 0x10],
        ['-'] = [0x00, 0x00, 0x00, 0x1F, 0x00, 0x00, 0x00],
        ['+'] = [0x00, 0x04, 0x04, 0x1F, 0x04, 0x04, 0x00],
        ['<'] = [0x02, 0x04, 0x08, 0x10, 0x08, 0x04, 0x02],
        ['>'] = [0x08, 0x04, 0x02, 0x01, 0x02, 0x04, 0x08],
        ['|'] = [0x04, 0x04, 0x04, 0x04, 0x04, 0x04, 0x04],
        ['['] = [0x0E, 0x08, 0x08, 0x08, 0x08, 0x08, 0x0E],
        [']'] = [0x0E, 0x02, 0x02, 0x02, 0x02, 0x02, 0x0E],
        ['('] = [0x02, 0x04, 0x08, 0x08, 0x08, 0x04, 0x02],
        [')'] = [0x08, 0x04, 0x02, 0x02, 0x02, 0x04, 0x08],
        ['!'] = [0x04, 0x04, 0x04, 0x04, 0x04, 0x00, 0x04],
        ['?'] = [0x0E, 0x11, 0x01, 0x06, 0x04, 0x00, 0x04],
        ['_'] = [0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x1F],
        ['\''] = [0x04, 0x04, 0x08, 0x00, 0x00, 0x00, 0x00],
    };
}
