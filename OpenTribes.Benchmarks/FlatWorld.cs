namespace OpenTribes.Benchmarks;

using OpenTribes.Game;
using OpenTribes.Script;
using OpenTribes.Tests;
using static OpenTribes.Tests.Fixtures;

/// <summary>A server world on synthetic flat terrain with one player datablock, built from generated files only.</summary>
internal sealed class FlatWorld
{
    private const float Flat = 50.0f;

    /// <summary>The script world.</summary>
    public Fixtures.World W { get; }

    /// <summary>Builds the world in a scratch directory.</summary>
    /// <param name="name">The name of the scratch directory.</param>
    public FlatWorld(string name)
    {
        var root = Path.Combine(Path.GetTempPath(), "opentribes-bench", name);
        if (Directory.Exists(root))
            Directory.Delete(root, true);
        var t = new TerrainSpec
        {
            Scale = 5,
            Width = 4,
            Height = 4,
            Heights = [.. Enumerable.Repeat(Flat, 25)],
            Squares = [.. new byte[32]],
        };
        PutFile(Path.Combine(root, "base/m.dtf"), DtfFile(t, Flat, Flat));
        PutFile(Path.Combine(root, "base/m#0.dtb"), DtbFile(t, Flat, Flat));
        PutFile(Path.Combine(root, "base/t.dml"), "dml");
        W = new Fixtures.World(root);
        Numbers.EnterScriptFpuMode();
        W.Run("$Server::teamName0 = \"A\"; resetPlayerManager();");
        W.Run("PlayerData tarmor { shapeFile = \"none\"; maxForwardSpeed = 11; maxBackwardSpeed = 10;" +
              " maxSideSpeed = 10; mass = 9; drag = 1; groundForce = 360; groundTraction = 3; jumpImpulse = 75;" +
              " jumpSurfaceMinDot = 0.25; jetForce = 236; jetEnergyDrain = 0.75; minJetEnergy = 1;" +
              " maxJetSideForceFactor = 0.75; maxJetForwardVelocity = 22; maxEnergy = 60; maxDamage = 0.5;" +
              " boxWidth = 0.5; boxDepth = 0.5; boxNormalHeight = 2.25; boxCrouchHeight = 1.75; canCrouch = true;" +
              " minDamageSpeed = 25; damageScale = 0.0078125; };");
        W.Run("instant SimGroup \"MissionGroup\" {" +
              " instant SimTerrain \"Terrain\" { tedFileName = \"m.dtf\"; position = \"-256 -256 0\";" +
              "   contGravity = \"0 0 -20\"; }; };" +
              "instant SimGroup \"MissionCleanup\";");
    }

    /// <summary>Spawns a player of the test datablock.</summary>
    /// <param name="pos">The position as script text.</param>
    /// <returns>The player.</returns>
    public Player Spawn(string pos)
    {
        var id = W.Run("echo(spawnPlayer(tarmor, \"" + pos + "\", \"0 0 0\"));");
        return Player.From(W.Object(id))!;
    }
}
