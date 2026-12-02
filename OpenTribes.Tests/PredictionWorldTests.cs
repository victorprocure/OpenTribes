// Tests of the prediction world of the net client against server input it must not trust (#71).
namespace OpenTribes.Tests;

using OpenTribes.ClientNet;
using OpenTribes.Core;
using OpenTribes.Game;

public sealed class PredictionWorldTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "ot-pw-" + Guid.NewGuid().ToString("N"));

    public PredictionWorldTests()
    {
        Directory.CreateDirectory(_root);
        Fixtures.PutFile(Path.Combine(_root, "base/gen.dts"), Fixtures.DtsCollisionFile([-1, -1.5f, 0, 1, 1.5f, 2]));
        File.WriteAllText(Path.Combine(_root, "console.cs"),
            "newServer(); focusServer(); $ConsoleWorld::DefaultSearchPath = \"base\";\n" +
            "FlierData Scout { shapeFile = \"gen\"; className = \"Vehicle\"; mass = 9.0; drag = 1.0; density = 1.2;" +
            " maxBank = 0.5; maxPitch = 0.5; maxSpeed = 50; minSpeed = -2; lift = 0.75; maxAlt = 25; maxVertical = 10;" +
            " maxDamage = 0.6; maxEnergy = 100; accel = 0.4; };\n");
    }

    public void Dispose()
    {
        try
        { Directory.Delete(_root, true); }
        catch (IOException) { }
    }

    private static (ClientGhost, ClientPsc) FlierAt(double x)
    {
        var g = new ClientGhost { Class = "Flier" };
        g.State["datablock"] = 0L;
        var psc = new ClientPsc();
        psc.ControlState["pos"] = new[] { x, 0.0, 0.0 };
        return (g, psc);
    }

    [Theory]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(double.NaN)]
    [InlineData(1e300)]
    public void ControlCopyAtANonFinitePositionIsNotMade(double x)
    {
        using var w = new PredictionWorld(_root, ["-dedicated", "none"]);
        var (g, psc) = FlierAt(x);
        Assert.Null(w.Create(g, psc));
    }

    [Fact]
    public void ControlFlierAtAFinitePositionIsMade()
    {
        using var w = new PredictionWorld(_root, ["-dedicated", "none"]);
        var (g, psc) = FlierAt(12.5);
        var f = Assert.IsType<Flier>(w.Create(g, psc));
        Assert.Equal(12.5f, f.Transform.P[0]);
    }

    [Theory]
    [InlineData("Raindance", true)]
    [InlineData("Broadside_v2", true)]
    [InlineData("", false)]
    [InlineData("..", false)]
    [InlineData("..\\..\\config\\x", false)]
    [InlineData("a/b", false)]
    [InlineData("a\\b", false)]
    [InlineData("C:x", false)]
    public void MissionNameMustBeAPlainFileName(string name, bool ok) => Assert.Equal(ok, NetClientSession.IsMissionFileName(name));

    [Fact]
    public void ClosedVolumesCannotBeRead()
    {
        Fixtures.PutVol(Path.Combine(_root, "base", "one.vol"), [("a.cs", "data")]);
        var res = new ResourceManager(_root);
        res.SetSearchPath("base");
        Assert.True(res.AddVolume("one.vol"));
        Assert.True(res.Read("a.cs", out _));
        res.CloseVolumes();
        Assert.False(res.Read("a.cs", out _));
    }
}
