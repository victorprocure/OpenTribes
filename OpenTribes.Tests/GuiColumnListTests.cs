// Column lists (docs/gui.md 3.3; code 004bcc58 load, 004bcdac save, 004bcad4 drag, 004d55e0 master add, 004d54d0 select): synthetic data only (R5).
namespace OpenTribes.Tests;

using OpenTribes.Gui;

public class GuiColumnListTests
{
    [Fact]
    public void ServerColumnsStartInTableOrderAllShown()
    {
        var c = new ServerColumns();
        Assert.Equal(Enumerable.Range(0, 12), c.Entries.Select(e => e.Order));
        Assert.All(c.Entries, e => Assert.True(e.Display));
        Assert.Equal(131309, c.AtOrder(0)!.NameTag);
        Assert.Equal(131312, c.AtOrder(11)!.NameTag);
        Assert.True(c.IsPermutation());
    }

    [Fact]
    public void ServerColumnsSaveAndLoadThroughTheConsoleVariables()
    {
        var fx = new GuiFixture();
        var c = new ServerColumns();
        c.MoveTo(c.Entries[5], 1);
        c.Entries[3].Display = false;
        c.Save(fx.Host);
        Assert.Equal("1, YES, 100", fx.Host.GetVar("$pref::ServerColumnDisplay5"));
        Assert.Equal("4, NO, 105", fx.Host.GetVar("$pref::ServerColumnDisplay3"));
        var d = new ServerColumns();
        d.Load(fx.Host);
        Assert.Equal(c.Entries.Select(e => (e.Order, e.Display, e.Width)), d.Entries.Select(e => (e.Order, e.Display, e.Width)));
    }

    [Fact]
    public void ServerColumnsWithBrokenOrdersResetAndAreWrittenBack()
    {
        var fx = new GuiFixture();
        fx.Host.SetVar("$pref::ServerColumnDisplay0", "7, YES, 50");   // 7 is taken by entry 7
        var c = new ServerColumns();
        c.Load(fx.Host);
        Assert.Equal(Enumerable.Range(0, 12), c.Entries.Select(e => e.Order));
        Assert.Equal("0, YES, 50", fx.Host.GetVar("$pref::ServerColumnDisplay0"));
    }

    [Fact]
    public void MovingAnEntryDownShiftsTheOnesBetweenUp()
    {
        var c = new ServerColumns();
        c.MoveTo(c.Entries[2], 5);
        Assert.Equal([0, 1, 5, 2, 3, 4, 6, 7, 8, 9, 10, 11], c.Entries.Select(e => e.Order));
        c.MoveTo(c.Entries[2], 0);
        Assert.Equal([1, 2, 0, 3, 4, 5, 6, 7, 8, 9, 10, 11], c.Entries.Select(e => e.Order));
        Assert.True(c.IsPermutation());
    }

    [Fact]
    public void MasterListSortsByNameIgnoringCaseAndSelectsById()
    {
        var fx = new GuiFixture();
        var list = GuiFixture.Make("FearGui::MasterServerList", 0, 0, 244, 74, ("active", (byte)1));
        list.Name = "Masters";
        fx.Content(list);
        fx.Interp.Evaluate("FGMasterList::addEntry(Masters, \"US Master\", \"a.example:1\", 0);");
        fx.Interp.Evaluate("FGMasterList::addEntry(Masters, \"australian Master\", \"b.example\", 2);");
        fx.Interp.Evaluate("FGMasterList::addEntry(Masters, \"UK Master\", \"c.example\", 1);");
        var m = (GuiMasterList)list;
        Assert.Equal(["australian Master", "UK Master", "US Master"], m.Entries.Select(e => e.Text));
        fx.Interp.Evaluate("FGMasterList::setSelected(Masters, 0);");
        Assert.Equal(2, m.Selected);
        Assert.Equal("0", fx.Host.GetVar("$Server::CurrentMaster"));
        Assert.Equal("a.example:1", fx.Host.GetVar("$Server::Master1"));
        Assert.Equal("0", fx.Interp.Evaluate("FGMasterList::getSelected(Masters);"));
        fx.Interp.Evaluate("FGMasterList::deleteEntry(Masters, 0);");
        Assert.Equal(-1, m.Selected);
        Assert.Equal(2, m.Entries.Count);
        fx.Interp.Evaluate("FGMasterList::clear(Masters);");
        Assert.Empty(m.Entries);
    }

    [Fact]
    public void MasterListTextSortKeepsEachAddressWithItsName() // #75
    {
        var fx = new GuiFixture();
        var list = GuiFixture.Make("FearGui::MasterServerList", 0, 0, 244, 74, ("active", (byte)1));
        list.Name = "Masters";
        fx.Content(list);
        var m = (GuiMasterList)list;
        m.AddMaster("b Master", "b.example", 1);
        m.AddMaster("c Master", "c.example", 2);
        m.AddEntry("a Master", 3);
        fx.Interp.Evaluate("FGTextList::sort(Masters);");
        Assert.Equal(["a Master", "b Master", "c Master"], m.Entries.Select(e => e.Text));
        Assert.Equal(["", "b.example", "c.example"], Enumerable.Range(0, 3).Select(m.AddressOf));
    }

    [Fact]
    public void GenericAddOnTheMasterListGivesTheRowAnEmptyAddress() // #75
    {
        var fx = new GuiFixture();
        var list = GuiFixture.Make("FearGui::MasterServerList", 0, 0, 244, 74, ("active", (byte)1));
        list.Name = "Masters";
        fx.Content(list);
        fx.Interp.Evaluate("FGMasterList::addEntry(Masters, \"US Master\", \"a.example:1\", 0);");
        fx.Interp.Evaluate("TextList::AddLine(Masters, \"Extra\");");
        var m = (GuiMasterList)list;
        Assert.Equal(2, m.Entries.Count);
        Assert.Equal("", m.AddressOf(m.FindText("Extra")));
        fx.Frame();
    }

    [Fact]
    public void ColumnListIsAsHighAsItsHeaderAndRows()
    {
        var fx = new GuiFixture();
        var scroll = GuiFixture.Make("FearGui::FearGuiScrollCtrl", 0, 0, 272, 284, ("headerY", 23u), ("verticalPolicy", 1u), ("horizontalPolicy", 1u));
        var content = GuiFixture.Make("SimGui::ScrollContentCtrl", 1, 1, 270, 282);
        var list = GuiFixture.Make("FearGui::MasterServerList", 0, 0, 244, 74, ("active", (byte)1));
        list.Name = "Masters";
        var root = GuiFixture.Make("SimGui::Control", 0, 0, 640, 480);
        root.AddChild(scroll);
        scroll.AddChild(content);
        content.AddChild(list);
        fx.Content(root);
        fx.Interp.Evaluate("FGMasterList::addEntry(Masters, \"A\", \"x\", 0); FGMasterList::addEntry(Masters, \"B\", \"y\", 1);");
        fx.Frame();
        var m = (GuiMasterList)list;
        Assert.Equal(23 + (2 * m.RowHeight), m.H);
        Assert.Equal(270, m.W);
        Assert.Equal(23, m.HeaderH);
        Assert.Equal(1, content.X);   // the content keeps the offset of its file
    }

    [Fact]
    public void FilterBoxIsDimmedUntilAFilterIsChosen() // 004d8fe4
    {
        var fx = new GuiFixture();
        var root = GuiFixture.Make("SimGui::Control", 0, 0, 640, 480);
        var box = GuiFixture.Make("FearGui::FearGuiBox", 10, 10, 230, 197);
        var scroll = GuiFixture.Make("FearGui::FearGuiScrollCtrl", 3, 3, 224, 152, ("headerY", 23u));
        var content = GuiFixture.Make("SimGui::ScrollContentCtrl", 0, 0, 224, 152);
        var filter = GuiFixture.Make("FearGui::FilterCtrl", 0, 0, 256, 23, ("active", (byte)0));
        root.AddChild(box);
        box.AddChild(scroll);
        scroll.AddChild(content);
        content.AddChild(filter);
        fx.Content(root);
        Assert.True(((GuiBox)box).ForceDim);
        ((GuiFilterCtrl)filter).ChosenFilter = 1;
        filter.Wake();
        Assert.False(((GuiBox)box).ForceDim);
    }
}

public class ServerListTests
{
    private static (GuiFixture Fx, GuiServerList List) Make(params (string, string)[] prefs)
    {
        var fx = new GuiFixture();
        foreach (var (k, v) in prefs)
            fx.Host.SetVar(k, v);
        var root = GuiFixture.Make("SimGui::Control", 0, 0, 640, 480);
        var scroll = GuiFixture.Make("FearGui::FearGuiScrollCtrl", 44, 106, 552, 309, ("headerY", 23u), ("horizontalPolicy", 2u), ("verticalPolicy", 2u), ("style", 6u));
        var content = GuiFixture.Make("SimGui::ScrollContentCtrl", 6, 6, 540, 280);
        var list = GuiFixture.Make("FearGui::ServerListCtrl", 0, 0, 817, 159, ("active", (byte)1));
        root.AddChild(scroll);
        scroll.AddChild(content);
        content.AddChild(list);
        fx.Content(root);
        fx.Frame();
        return (fx, (GuiServerList)list);
    }

    [Fact]
    public void ColumnsFollowTheServerColumnPreferences() // 004c4ca4
    {
        var (_, l) = Make();
        Assert.Equal(12, l.ColumnSet.Count);
        Assert.Equal([52, 52, 54, 105, 43, 90, 90, 59, 33, 102, 100, 90], l.ColumnSet.Select(c => c.Width));
        var (_, m) = Make(("$pref::ServerColumnDisplay0", "3, YES, 52"), ("$pref::ServerColumnDisplay3", "0, NO, 105"));
        Assert.Equal(131301, m.ColumnSet[0].HeaderTag);   // Server Name (entry 3) moved first
        Assert.False(m.ColumnSet[0].Visible);
        Assert.True(m.ColumnSet[3].Visible);
    }

    [Fact]
    public void ListIsAsWideAsItsColumnsAndTheViewKeepsItsInset()
    {
        var (_, l) = Make();
        Assert.Equal(870, l.W);
        Assert.Equal(23, l.H);
        Assert.Equal(6, l.Parent!.X);
        Assert.Equal(540, l.Parent.W);   // the scroll is 552 wide, the content 6 pixels in on both sides
    }

    [Fact]
    public void RowsShowTheNameAddressVersionAndPing()
    {
        var (fx, l) = Make();
        l.AddServer(new GuiServerList.Server(1, "Alpha", "127.0.0.1:28001", "1.11", 20, false));
        fx.Frame();
        Assert.Single(l.Entries);
        Assert.Equal(23 + l.RowHeight, l.H);
    }
}

public class ServerListSortTests // #91
{
    // The list sits at 50, 112 on the screen: the header is the first 23 pixels, the columns 52, 52, 54, 105 (name), 43 (ping) wide.
    private const int Ox = 50, Oy = 112, NameX = 200, PingX = 280, FavX = 20;

    private static (GuiFixture Fx, GuiServerList List) Make()
    {
        var fx = new GuiFixture();
        var root = GuiFixture.Make("SimGui::Control", 0, 0, 640, 480);
        var scroll = GuiFixture.Make("FearGui::FearGuiScrollCtrl", 44, 106, 552, 309, ("headerY", 23u), ("horizontalPolicy", 2u), ("verticalPolicy", 2u), ("style", 6u));
        var content = GuiFixture.Make("SimGui::ScrollContentCtrl", 6, 6, 540, 280);
        var list = GuiFixture.Make("FearGui::ServerListCtrl", 0, 0, 817, 159, ("active", (byte)1));
        root.AddChild(scroll);
        scroll.AddChild(content);
        content.AddChild(list);
        fx.Content(root);
        fx.Frame();
        return (fx, (GuiServerList)list);
    }

    private static GuiServerList.Server Row(int id, string name, int ping) => new(id, name, "IP:1.2.3.4:" + id, "1.11", ping, false);

    private static void Left(GuiFixture fx, GuiServerList l, int lx)
    {
        l.MsDown(new GuiEvent { X = Ox + lx, Y = Oy + 5, ClickCount = 1 });
        fx.Frame();
    }

    private static void Right(GuiFixture fx, GuiServerList l, int lx)
    {
        l.MsRightDown(new GuiEvent { X = Ox + lx, Y = Oy + 5 });
        fx.Frame();
    }

    private static string[] Names(GuiServerList l) => [.. l.Servers.Select(s => s.Name)];

    [Fact]
    public void ListStartsInArrivalOrderAndAHeaderClickSortsAndTurnsTheOrderAround()
    {
        var (fx, l) = Make();
        l.AddServer(Row(1, "Zed", 50));
        l.AddServer(Row(2, "alpha", 10));
        l.AddServer(Row(3, "Mid", 30));
        l.Select(2, false);
        fx.Frame();
        Assert.Equal(["Zed", "alpha", "Mid"], Names(l));
        Left(fx, l, NameX);
        Assert.Equal(["alpha", "Mid", "Zed"], Names(l));
        Assert.Equal("Mid", l.Servers[l.Selected].Name);   // the selection follows its address
        Assert.Equal(l.Servers.Select(s => (s.Name, s.Id)), l.Entries);
        Left(fx, l, NameX);
        Assert.Equal(["Zed", "Mid", "alpha"], Names(l));
        Left(fx, l, PingX);
        Assert.Equal(["alpha", "Mid", "Zed"], Names(l));   // a new column starts ascending
    }

    [Fact]
    public void ACutOffOnTheColumnBorderDoesNotSort()
    {
        var (fx, l) = Make();
        l.AddServer(Row(1, "B", 5));
        l.AddServer(Row(2, "A", 5));
        Left(fx, l, 158);   // the border between the status and name columns
        Assert.Equal(-1, l.SortColumn);
        Assert.Equal(["B", "A"], Names(l));
    }

    [Fact]
    public void CompatibleRowsComeFirstAndNeverPingRowsLastInBothDirections()
    {
        var (fx, l) = Make();
        l.AddServer(Row(1, "A", 5));
        l.AddServer(new GuiServerList.Server(2, "B", "IP:1.2.3.4:2", "2.0", 5, false) { Compatible = false });
        l.AddServer(new GuiServerList.Server(3, "C", "IP:1.2.3.4:3", "1.11", 5, false) { NeverPing = true });
        l.AddServer(Row(4, "D", 5));
        Left(fx, l, NameX);
        Assert.Equal(["A", "D", "C", "B"], Names(l));
        Left(fx, l, NameX);
        Assert.Equal(["D", "A", "C", "B"], Names(l));
    }

    [Fact]
    public void TheSecondaryColumnBreaksTiesAndThePrimaryIgnoresARightClick()
    {
        var (fx, l) = Make();
        l.AddServer(new GuiServerList.Server(1, "A", "IP:1.2.3.4:1", "1.11", 90, true));
        l.AddServer(Row(2, "B", 10));
        l.AddServer(new GuiServerList.Server(3, "C", "IP:1.2.3.4:3", "1.11", 20, true));
        l.AddServer(Row(4, "D", 5));
        Left(fx, l, FavX);
        Assert.Equal(["A", "C", "B", "D"], Names(l));   // favorites first, then the name
        Right(fx, l, PingX);
        Assert.Equal(["C", "A", "D", "B"], Names(l));   // ties by ping
        Right(fx, l, FavX);
        Assert.Equal(4, l.SortColumn2);
        Left(fx, l, FavX);
        Assert.Equal(["B", "D", "A", "C"], Names(l));   // descending negates the tie-break too
    }

    [Fact]
    public void StricmpFoldsOnlyLettersSoUnderscoreSortsAfterThem()
    {
        Assert.True(GuiServerList.Stricmp("abc", "ABD") < 0);
        Assert.Equal(0, GuiServerList.Stricmp("Raindance", "RAINDANCE"));
        Assert.True(GuiServerList.Stricmp("_x", "b") > 0);
        Assert.True(GuiServerList.Stricmp("ab", "abc") < 0);
    }

    [Fact]
    public void VersionsWithOurMajorOrNaAreCompatible()
    {
        Assert.True(GuiServerList.CompatibleVersion("1.11"));
        Assert.True(GuiServerList.CompatibleVersion("1.40"));
        Assert.True(GuiServerList.CompatibleVersion("n/a"));
        Assert.True(GuiServerList.CompatibleVersion("1"));
        Assert.False(GuiServerList.CompatibleVersion("2.0"));
        Assert.False(GuiServerList.CompatibleVersion(""));
    }

    [Theory]
    [InlineData("bob", true)]
    [InlineData("BOB", true)]
    [InlineData("alice \"bob smith\"", true)]
    [InlineData("\"ob s", true)]
    [InlineData("carol", false)]
    [InlineData("team", false)]
    public void BuddiesMatchPlayerRowsIgnoringCase(string list, bool match)
    {
        var s = Row(1, "S", 5);
        s.Rows = ["00\tTeam One\t0", "10\tBob Smith\t3"];
        Assert.Equal(match, GuiServerList.BuddyMatch(s, list));
    }

    [Fact]
    public void BuddyServersSortFirstAmongFavoritesTies()
    {
        var (fx, l) = Make();
        fx.Host.SetVar("$pref::buddyList", "bob");
        l.AddServer(Row(1, "A", 5));
        var b = Row(2, "B", 5);
        b.Rows = ["10\tbob\t1"];
        l.AddServer(b);
        Left(fx, l, FavX);
        Assert.Equal(["B", "A"], Names(l));
        Assert.True(l.Servers[0].Buddy);
    }

    private static List<string> Blits(GuiFixture fx)
    {
        var dev = new GuiShellBorderTests.BlitDev();
        fx.Canvas.Render(dev);
        return [.. dev.Calls.Where(c => c.StartsWith("blit ", StringComparison.Ordinal))];
    }

    [Fact]
    public void TheSortedColumnHeaderShowsTheArrowOfItsDirection() // #92
    {
        var (fx, l) = Make();
        // Piece i is (20 + i) wide and (30 + i) high, piece 0 3 wide, so the ascending arrow keeps 34 + 3 + 2 = 39 pixels free.
        var a = new Platform.Gfx.PbmaArray { BitmapCount = 20 };
        for (var i = 0; i < 20; i++)
            a.Bitmaps.Add(new Platform.Gfx.PbmpBitmap { Width = i == 0 ? 3 : 20 + i, Height = 30 + i });
        fx.Host.SetArray("ShellCHeaderCtrl.pba", a);
        l.AddServer(Row(1, "A", 5));
        Assert.DoesNotContain(Blits(fx), c => c.StartsWith("blit 34x44", StringComparison.Ordinal) || c.StartsWith("blit 32x42", StringComparison.Ordinal));
        Left(fx, l, NameX);
        // The name column is 105 wide from 158: the arrow is at 50 + 1 + 158 + 105 - 39, half of the 23 pixel header down.
        Assert.Contains("blit 34x44 275,123", Blits(fx));
        Left(fx, l, NameX);
        Assert.Contains("blit 32x42 277,123", Blits(fx));
    }

    [Fact]
    public void AServerOfAnotherVersionCannotBeSelected() // #93
    {
        var (fx, l) = Make();
        l.AddServer(Row(1, "A", 5));
        l.AddServer(new GuiServerList.Server(2, "B", "IP:1.2.3.4:2", "2.0", 5, false) { Compatible = false });
        l.AddServer(Row(3, "C", 5));
        l.Select(0, false);
        var rowY = Oy + 23 + l.RowHeight + 2;
        l.MsDown(new GuiEvent { X = Ox + NameX, Y = rowY, ClickCount = 1 });
        Assert.Equal(0, l.Selected);
        l.MsDown(new GuiEvent { X = Ox + NameX, Y = rowY + l.RowHeight, ClickCount = 1 });
        Assert.Equal(2, l.Selected);
        l.KeyDown(new GuiEvent { Scan = 0xc8 });   // up steps over B
        Assert.Equal(0, l.Selected);
        l.KeyDown(new GuiEvent { Scan = 0xd0 });
        Assert.Equal(2, l.Selected);
    }

    [Fact]
    public void TheSortIsWrittenToTheJGSortPrefsEveryFrame() // #94
    {
        var (fx, l) = Make();
        fx.Host.SetVar("$pref::JGSortColumn", "7");
        fx.Frame();
        Assert.Equal("-1", fx.Host.GetVar("$pref::JGSortColumn"));
        Assert.Equal("False", fx.Host.GetVar("$pref::JGSortAscend"));
        Left(fx, l, NameX);
        Right(fx, l, PingX);
        Assert.Equal("3", fx.Host.GetVar("$pref::JGSortColumn"));
        Assert.Equal("True", fx.Host.GetVar("$pref::JGSortAscend"));
        Assert.Equal("4", fx.Host.GetVar("$pref::JGSortColumnSecond"));
        Assert.Equal("True", fx.Host.GetVar("$pref::JGSortAscendSecond"));
    }
}

public class ServerListRowTests
{
    private static GuiServerList MakeList()
    {
        var root = GuiFixture.Make("SimGui::Control", 0, 0, 640, 480);
        var scroll = GuiFixture.Make("FearGui::FearGuiScrollCtrl", 44, 106, 552, 309, ("headerY", 23u), ("horizontalPolicy", 2u), ("verticalPolicy", 2u), ("style", 6u));
        var content = GuiFixture.Make("SimGui::ScrollContentCtrl", 6, 6, 540, 280);
        var list = GuiFixture.Make("FearGui::ServerListCtrl", 0, 0, 817, 159, ("active", (byte)1));
        root.AddChild(scroll);
        scroll.AddChild(content);
        content.AddChild(list);
        var fx = new GuiFixture();
        fx.Content(root);
        fx.Frame();
        return (GuiServerList)list;
    }

    [Fact]
    public void FindsRowsByAddressIgnoringCase()
    {
        var l = MakeList();
        l.AddServer(new GuiServerList.Server(1, "A", "IP:127.0.0.1:28001", "1.11", 5, false));
        Assert.Equal("A", l.Find("ip:127.0.0.1:28001")!.Name);
        Assert.Null(l.Find("IP:127.0.0.1:28002"));
    }

    [Fact]
    public void RefreshMarksEveryRowUnknownAndFailuresDropRowsAgain() // 004c774c
    {
        var l = MakeList();
        l.AddServer(new GuiServerList.Server(1, "A", "IP:1.2.3.4:1", "1.11", 5, false) { State = GuiServerList.StateInfo });
        l.KeepFailed = true;
        l.MarkAllUnknown();
        Assert.Equal(9999, l.Servers[0].Ping);
        Assert.Equal(GuiServerList.StateUnknown, l.Servers[0].State);
        Assert.False(l.KeepFailed);
    }

    [Fact]
    public void RemovingARowKeepsTheSelectionOnTheSameServer()
    {
        var l = MakeList();
        for (var i = 1; i <= 3; ++i)
            l.AddServer(new GuiServerList.Server(i, "S" + i, "IP:1.2.3.4:" + i, "1.11", 5, false));
        l.Select(2);
        l.RemoveServer(l.Servers[0]);
        Assert.Equal(1, l.Selected);
        Assert.Equal("S3", l.Servers[l.Selected].Name);
        l.RemoveServer(l.Servers[l.Selected]);
        Assert.Equal(-1, l.Selected);
        Assert.Single(l.Servers);
    }

    [Fact]
    public void SortAddAndDeleteKeepTheRowsAndServerRecordsTogether() // #75
    {
        var l = MakeList();
        l.AddServer(new GuiServerList.Server(1, "Zed", "IP:1.2.3.4:1", "1.11", 5, false));
        l.AddServer(new GuiServerList.Server(2, "Alpha", "IP:1.2.3.4:2", "1.11", 5, false));
        l.AddServer(new GuiServerList.Server(3, "Mid", "IP:1.2.3.4:3", "1.11", 5, false));
        l.SortText();
        l.AddEntry("stray", 9);
        l.DeleteById(2);
        Assert.Equal(l.Servers.Select(s => (s.Name, s.Id)), l.Entries);
        Assert.Equal(["Zed", "Mid"], l.Servers.Select(s => s.Name));
    }
}

public class IrcHistoryTests
{
    [Fact]
    public void UnsetOrOutOfRangeHistoryBecomesTheClientSize() // 005fc340
    {
        var interp = new Script.Interpreter();
        var h = new Client.App.IrcHistory();
        h.Keep(interp);
        Assert.Equal("50", interp.PeekVariable("$IRC::MsgHistory"));
        interp.SetVariable("$IRC::MsgHistory", "200");
        h.Keep(interp);
        Assert.Equal("200", interp.PeekVariable("$IRC::MsgHistory"));
        interp.SetVariable("$IRC::MsgHistory", "9999");
        h.Keep(interp);
        Assert.Equal("200", interp.PeekVariable("$IRC::MsgHistory"));
    }
}
