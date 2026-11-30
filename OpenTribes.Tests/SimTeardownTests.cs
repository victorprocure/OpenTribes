// #70: deleting the world unregisters its objects newest first, and an owning SimSet deletes its members.
namespace OpenTribes.Tests;

using OpenTribes.Core;
using OpenTribes.Sim;

public class SimTeardownTests
{
    private sealed class Probe(string name, List<string> log) : SimObject
    {
        public override string ClassName() => "Probe";
        public override void OnRemove() => log.Add("remove " + name);
        public override void Destroy() => log.Add("destroy " + name);
    }

    private sealed class OwningSet : SimSet
    {
        public OwningSet() => OwnsMembers = true;
    }

    [Fact]
    public void DestroyingTheManagerUnregistersEachObjectNewestFirst()
    {
        var log = new List<string>();
        var m = new SimManager(new StringTable());
        var a = new Probe("a", log);
        var b = new Probe("b", log);
        Assert.True(m.AddToRoot(a));
        Assert.True(m.AddToRoot(b));
        m.Destroy();
        Assert.Equal(["remove b", "destroy b", "remove a", "destroy a"], log);
        Assert.Null(a.Manager());
        Assert.Null(b.Manager());
    }

    [Fact]
    public void DeletingAnOwningSetRunsItsMembersRemoveAndDestroy()
    {
        var log = new List<string>();
        var m = new SimManager(new StringTable());
        var set = new OwningSet();
        Assert.True(m.AddToRoot(set));
        var a = new Probe("a", log);
        var b = new Probe("b", log);
        Assert.True(m.RegisterObject(a));
        Assert.True(m.RegisterObject(b));
        set.AddObject(b);
        set.AddObject(a);
        m.DeleteObject(set);
        Assert.Equal(["remove b", "remove a", "destroy b", "destroy a"], log);
    }
}
