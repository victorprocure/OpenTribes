// Tests of the client caches that must not grow without bound (issue 77): skin textures, live explosions and canvas variables.
namespace OpenTribes.Tests;

using OpenTribes.Client.Effects;
using OpenTribes.Client.Scene;
using OpenTribes.Client.Shapes;
using OpenTribes.Client.World;
using OpenTribes.Core;
using OpenTribes.Game;
using OpenTribes.Gui;
using OpenTribes.Platform.Gfx;
using static OpenTribes.Tests.GfxFixtures;

public class BoundedCacheTests
{
    private static ShapeAssets AssetsWithBitmaps(string dirName)
    {
        var root = TestPaths.TmpDir(dirName);
        var dir = root + "/base";
        Directory.CreateDirectory(dir);
        static string S(byte[] b) => ByteString.FromBytes(b);
        Fixtures.PutVol(dir + "/gfx.vol",
        [
            ("base.rock.bmp", S(Pbmp(2, 2, new byte[8], pidx: 0x5bb))),
            ("blue.rock.bmp", S(Pbmp(2, 2, new byte[8], pidx: 0x5bb))),
        ]);
        var res = GfxAssets.Mount(root, out _);
        return new ShapeAssets(null, new WorldAssets(res, PaletteTables.Grayscale()));
    }

    [Fact]
    public void SkinsThatResolveToTheSameBitmapShareOneTexture()
    {
        using var assets = AssetsWithBitmaps("bounded-skins");
        var plain = assets.Texture("base.rock.bmp", "");
        Assert.NotNull(plain);
        // no file exists for these skins: each falls back to the base bitmap
        Assert.Same(plain, assets.Texture("base.rock.bmp", "green"));
        Assert.Same(plain, assets.Texture("base.rock.bmp", "red"));
        Assert.Same(plain, assets.Texture("base.rock.bmp", "red"));
        Assert.Equal(1, assets.TextureCount);
        var blue = assets.Texture("base.rock.bmp", "blue");
        Assert.NotNull(blue);
        Assert.NotSame(plain, blue);
        Assert.Equal(2, assets.TextureCount);
        // another damage level of the same bitmap is its own texture
        Assert.NotSame(plain, assets.Texture("base.rock.bmp", "green", 2));
        Assert.Equal(3, assets.TextureCount);
    }

    [Fact]
    public void ManyDistinctSkinNamesAddNoTextures()
    {
        using var assets = AssetsWithBitmaps("bounded-skins-many");
        var plain = assets.Texture("base.rock.bmp", "");
        for (var i = 0; i < 6000; ++i)
            Assert.Same(plain, assets.Texture("base.rock.bmp", "skin" + i));
        Assert.Equal(1, assets.TextureCount);
    }

    private static SceneModel NewModel(double timeScale)
    {
        var world = new ClientWorld();
        var db = new ClientDataBlock { Group = 20, Index = 0, Class = "ExplosionData" };
        db.Fields.Add(new DecodedField("shapeName", "synth"));
        db.Fields.Add(new DecodedField("timeScale", timeScale));
        world.DataBlocks.Blocks[(20, 0)] = db;
        var assets = new ShapeAssets(null, new WorldAssets(new ResourceManager(Path.GetTempPath()), PaletteTables.Grayscale()));
        assets.Register("synth", RenderShape.Parse(SyntheticShape.Build(0x402), "synth")!);
        return new SceneModel(world, assets, new ShapeRenderer(assets), null);
    }

    [Fact]
    public void LiveExplosionsStopAtTheCap()
    {
        var m = NewModel(1.0);
        for (var i = 0; i < SceneModel.MaxLiveExplosions + 100; ++i)
            m.SpawnExplosion(0, 0, 0, 0, 0, 0, 1);
        Assert.Equal(SceneModel.MaxLiveExplosions, m.Effects.Count);
        Assert.Equal(SceneModel.MaxLiveExplosions, m.ExplosionsSpawned);
        // ended explosions free their place (the synthetic sequence lasts 2 s)
        for (var i = 0; i < 70; ++i)
            m.Tick(0.032);
        Assert.Empty(m.Effects);
        m.SpawnExplosion(0, 0, 0, 0, 0, 0, 1);
        Assert.Single(m.Effects);
    }

    [Theory]
    [InlineData(1e9)]
    [InlineData(double.PositiveInfinity)]
    public void ExplosionLifeIsClamped(double timeScale)
    {
        var m = NewModel(timeScale);
        m.SpawnExplosion(0, 0, 0, 0, 0, 0, 1);
        Assert.True(((ExplosionEffect)m.Effects[0]).LifeMs <= ExplosionEffect.MaxLifeMs);
    }

    [Fact]
    public void ExplosionLifeOfAValidTimeScaleIsKept()
    {
        var m = NewModel(3.0);
        m.SpawnExplosion(0, 0, 0, 0, 0, 0, 1);
        Assert.Equal(6000, ((ExplosionEffect)m.Effects[0]).LifeMs);
    }

    private static GuiControl Tree(string variable, int kids)
    {
        var root = GuiFixture.Make("SimGui::Control", 0, 0, 640, 480);
        for (var i = 0; i < kids; ++i)
        {
            var k = GuiFixture.Make("SimGui::Control", 0, 0, 10, 10);
            k.ConsoleVar = variable;
            root.AddChild(k);
        }
        return root;
    }

    [Fact]
    public void ClosingADialogForgetsItsVariableValues()
    {
        var fx = new GuiFixture();
        fx.Content(Tree("$a", 1));
        fx.Canvas.PushDialog(Tree("$b", 3));
        fx.Frame();
        Assert.Equal(4, fx.Canvas.TrackedVariableCount);
        fx.Canvas.PopDialog(0);
        Assert.Equal(1, fx.Canvas.TrackedVariableCount);
    }

    [Fact]
    public void ReplacingTheContentForgetsItsVariableValues()
    {
        var fx = new GuiFixture();
        fx.Content(Tree("$a", 5));
        Assert.Equal(5, fx.Canvas.TrackedVariableCount);
        fx.Content(Tree("$c", 2));
        Assert.Equal(2, fx.Canvas.TrackedVariableCount);
    }
}
