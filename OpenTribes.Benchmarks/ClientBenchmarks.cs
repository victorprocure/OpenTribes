namespace OpenTribes.Benchmarks;

using BenchmarkDotNet.Attributes;
using OpenTribes.Client.Effects;
using OpenTribes.Client.Scene;
using OpenTribes.Client.Shapes;
using OpenTribes.Client.World;
using OpenTribes.Core;
using OpenTribes.Gui;
using OpenTribes.Platform.Gfx;
using OpenTribes.Script;
using OpenTribes.World;

/// <summary>The terrain draw with and without a dynamic light (#60: the tile atlas of the light is rebuilt every frame).</summary>
/// <remarks>The draw runs on a device that draws nothing, so the select, mesh and atlas pixel work is measured and the GL upload is not.</remarks>
[MemoryDiagnoser]
public class TerrainDrawBenchmarks : IDisposable
{
    private NullDevice _dev = null!;
    private TerrainRenderer _lit = null!;
    private TerrainRenderer _plain = null!;
    private Camera3D _cam;

    /// <summary>Builds two renderers over the same rolling terrain, one with a point light near the camera.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _dev = new NullDevice();
        const int n = 256;
        var block = new GridBlock { Size = n, Heights = new float[(n + 1) * (n + 1)], Squares = new byte[n * n * 2] };
        for (var y = 0; y <= n; ++y)
            for (var x = 0; x <= n; ++x)
                block.Heights[(y * (n + 1)) + x] = 40f + (6f * (float)Math.Sin(x * 0.2)) + (6f * (float)Math.Cos(y * 0.15));
        var light = new ushort[(n + 1) * (n + 1)];
        Array.Fill(light, (ushort)0x8888);
        var data = new TerrainData(block, 1, light);
        var assets = new WorldAssets(new ResourceManager(Path.GetTempPath()), PaletteTables.Grayscale());
        var p = TerrainParams.FromMission(400, 200, 5);
        _plain = new TerrainRenderer(_dev, assets, data, [null], 0, 0, 0, p);
        _lit = new TerrainRenderer(_dev, assets, data, [null], 0, 0, 0, p)
        {
            DynamicLights = [new PointLight(1100, 1100, 60, 1f, 0.8f, 0.5f, 60)],
        };
        _cam = new Camera3D(1100, 1050, 70, 0, -20, 90, _dev.Width, _dev.Height, 0.5, 400);
    }

    /// <summary>Releases the renderers.</summary>
    [GlobalCleanup]
    public void Dispose()
    {
        _lit.Dispose();
        _plain.Dispose();
        _dev.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <summary>One draw with no dynamic light.</summary>
    [Benchmark(Baseline = true)]
    public void DrawNoLight() => _plain.Draw(_cam);

    /// <summary>One draw with a dynamic light on the terrain, which builds the tile atlas.</summary>
    [Benchmark]
    public void DrawWithDynamicLight() => _lit.Draw(_cam);
}

/// <summary>The rain vertex build (#76: it used to allocate two large buffers per frame).</summary>
[MemoryDiagnoser]
public class WeatherBuildBenchmarks
{
    private WeatherEffect _weather = null!;
    private FrameContext _ctx = null!;
    private double _time;

    /// <summary>Creates a full rain effect and a frame context looking along +Y.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _weather = new WeatherEffect { Rain = true, Intensity = 1.0, WindX = 0.2, WindY = 0.1 };
        _ctx = new FrameContext { Camera = new Camera3D(0, 0, 100, 0, 0, 90, 640, 480, 0.5, 400) };
    }

    /// <summary>One frame of rain with the maximum particle count.</summary>
    [Benchmark]
    public void BuildRain()
    {
        _ctx.Lists.Translucent.Clear();
        _time += 0.016;
        _weather.Build(_ctx, _time);
    }
}

/// <summary>The layout of the chat history and the center print per frame (#78).</summary>
[MemoryDiagnoser]
public class GuiHudLayoutBenchmarks : IDisposable
{
    private NullDevice _dev = null!;
    private GuiCanvas _chat = null!;
    private GuiCanvas _center = null!;

    private static PftFont Font() => new() { Flags = PftFont.FlagFixedWidth, GlyphCellWidth = 7, CellHeight = 10 };

    private static (GuiHost Host, GuiCanvas Canvas) Canvas(string cls, int x, int y, int w, int h, params (string, object)[] fields)
    {
        var interp = new Interpreter();
        interp.SetOutput(_ => { });
        var host = new GuiHost(interp);
        foreach (var name in new[] { "sf_white_10.pft", "if_w_10b.pft", "sf_red_10b.pft", "if_g_10b.pft", "sf_yellow_10b.pft", "sf_orange214_10.pft", "sf_orange255_10.pft", "sf_white_9b.pft" })
            host.SetFont(name, Font());
        var canvas = new GuiCanvas(host, 640, 480);
        var root = Make("SimGui::TSControl", 0, 0, 640, 480);
        root.AddChild(Make(cls, x, y, w, h, fields));
        canvas.SetContent(root);
        canvas.Frame();
        return (host, canvas);
    }

    private static GuiControl Make(string cls, int x, int y, int w, int h, params (string, object)[] fields)
    {
        var c = GuiFactory.Create(GuiClassTable.ByName(cls)!);
        c.X = x;
        c.Y = y;
        c.W = w;
        c.H = h;
        foreach (var (k, v) in fields)
            c.F[k] = v;
        return c;
    }

    /// <summary>Builds a chat window with 200 history lines and a center print of three lines.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _dev = new NullDevice();
        var (host, chat) = Canvas("FearGui::FearGuiChatDisplay", 132, 9, 370, 45, ("lines", 20u), ("chatE", 0u), ("hudX", 0u), ("hudY", 0u));
        for (var i = 0; i < 200; ++i)
            host.AddChat($"Player{i % 16}: line {i} of the chat history with enough words in it to wrap over more than one line of the window", (uint)(i % 4));
        _chat = chat;
        var (host2, center) = Canvas("CenterPrint", 25, 419, 590, 36);
        host2.CenterPrint("<f1>Flag taken by the Blood Eagle<n><f2>Return it to the base to score<n>Three lines of text that the layout reads each frame", 0);
        _center = center;
        _chat.Render(_dev);
        _center.Render(_dev);
    }

    /// <summary>Releases the device.</summary>
    [GlobalCleanup]
    public void Dispose()
    {
        _dev.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <summary>One frame of the chat window with 200 history lines (it draws the last 20).</summary>
    [Benchmark]
    public void RenderChatDisplay200Lines() => _chat.Render(_dev);

    /// <summary>One frame of the center print.</summary>
    [Benchmark]
    public void RenderCenterPrint() => _center.Render(_dev);
}

/// <summary>The interior light probe and the per-instance light atlas (#79).</summary>
[MemoryDiagnoser]
public class InteriorBenchmarks : IDisposable
{
    private const int Grid = 32;
    private static readonly ushort[] Quad = [0, 3, 2, 1];
    private NullDevice _dev = null!;
    private InteriorRenderer _interiors = null!;
    private Camera3D _cam;
    private TerrainParams _haze;
    private double _sim = 10.0;

    /// <summary>Builds one interior of 32 x 32 quads (2048 triangles) with one pulsing light on the first quad.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _dev = new NullDevice();
        var assets = new WorldAssets(new ResourceManager(Path.GetTempPath()), PaletteTables.Grayscale());
        _interiors = new InteriorRenderer(_dev, assets);
        _interiors.Install(new InteriorModel { Name = "bench" }, Lod(), 40, 120, 5, 0, 0, 0);
        _cam = new Camera3D(40, 100, 10, 0, -15, 90, _dev.Width, _dev.Height, 0.5, 400);
        _haze = TerrainParams.FromMission(400, 200, 5);
        _interiors.SimSeconds = _sim;
        _interiors.Draw(_cam, _haze);
        if (!_interiors.Probe(40, 100, 5, 0, 1, 0, 50, out _, out _))
            throw new InvalidOperationException("The probe ray did not hit the benchmark interior.");
    }

    // A wall of Grid x Grid one meter quads in the plane y = -2, one surface each, facing the -Y side.
    private static InteriorLodModel Lod()
    {
        var point3 = new List<float>();
        var vertexPoint3 = new List<ushort>();
        var surfaces = new List<InteriorGeometryData.Surface>();
        var lightSurfaces = new List<InteriorLighting.Surface>();
        for (var gz = 0; gz < Grid; ++gz)
            for (var gx = 0; gx < Grid; ++gx)
            {
                float x0 = gx - (Grid / 2), z0 = gz - (Grid / 2), x1 = x0 + 1, z1 = z0 + 1;
                var first = vertexPoint3.Count;
                var b = point3.Count / 3;
                point3.AddRange([x0, -2, z0, x1, -2, z0, x1, -2, z1, x0, -2, z1]);
                vertexPoint3.AddRange([(ushort)b, (ushort)(b + 3), (ushort)(b + 2), (ushort)(b + 1)]);
                surfaces.Add(new InteriorGeometryData.Surface { Flags = 0x80, Material = 255, TexSizeX = 3, TexSizeY = 3, Plane = 0, FirstVertex = (uint)first, VertexCount = 4 });
                lightSurfaces.Add(gx == 0 && gz == 0
                    ? new InteriorLighting.Surface { Word = 0x80000000, SizeX = 3, SizeY = 3, LightCount = 1 }
                    : new InteriorLighting.Surface { Word = 0x8000ffff, SizeX = 3, SizeY = 3 });
            }
        var geo = new InteriorGeometryData
        {
            Box = [-Grid / 2f, -2.5f, -Grid / 2f, Grid / 2f, -1.5f, Grid / 2f],
            Point3 = [.. point3],
            Point2 = [0, 1, 1, 1, 1, 0, 0, 0],
            VertexPoint3 = [.. vertexPoint3],
            VertexPoint2 = [.. Enumerable.Range(0, Grid * Grid).SelectMany(_ => Quad)],
            Planes = [0, -1, 0, -2],
            Surfaces = [.. surfaces],
        };
        var map = new byte[9];
        Array.Fill(map, (byte)255);
        var lt = new InteriorLighting
        {
            LightScaleShift = 4,
            Surfaces = [.. lightSurfaces],
            States =
            [
                new InteriorLighting.State { EndTime = 0f, DataCount = 1, DataIndex = 0 },
                new InteriorLighting.State { R = 0xff00, G = 0xff00, B = 0xff00, Mono = 0xff00, EndTime = 0.05f, DataCount = 1, DataIndex = 1 },
            ],
            StateDatas =
            [
                new InteriorLighting.StateData { Surface = 0, Slot = 0, MapIndex = 0 },
                new InteriorLighting.StateData { Surface = 0, Slot = 0, MapIndex = 0 },
            ],
            Lights = [new InteriorLighting.Light { StateCount = 2, FirstState = 0, Duration = 0.134f, Flags = 1, Name = "pulse" }],
            MapData = map,
        };
        return new InteriorLodModel { Geo = geo, Base = lt };
    }

    /// <summary>Releases the textures.</summary>
    [GlobalCleanup]
    public void Dispose()
    {
        _interiors.Dispose();
        _dev.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <summary>A ray that hits the wall: it stops at the nearest triangle but still tests all of them.</summary>
    /// <returns>True for a hit.</returns>
    [Benchmark]
    public bool ProbeHit() => _interiors.Probe(40, 100, 5, 0, 1, 0, 50, out _, out _);

    /// <summary>A ray along the wall that hits nothing, so every triangle is tested.</summary>
    /// <returns>True for a hit.</returns>
    [Benchmark]
    public bool ProbeMiss() => _interiors.Probe(30, 118.5, 5, 1, 0, 0, 50, out _, out _);

    /// <summary>A draw in the same light step: the atlas of the instance is found by its key.</summary>
    [Benchmark]
    public void DrawSameLightStep() => _interiors.Draw(_cam, _haze);

    /// <summary>A draw one light step later, which flips the pulsing light and builds a new atlas (a running gradient light does this about 15 times a second).</summary>
    [Benchmark]
    public void DrawNewLightStep()
    {
        _sim += InteriorRenderer.LightStep;
        _interiors.SimSeconds = _sim;
        _interiors.Draw(_cam, _haze);
    }
}
