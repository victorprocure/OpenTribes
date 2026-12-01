// docs/gui.md 3.3.1: the TextFormat layout of the objective page (fonts 0..9, bitmaps, justification, margins, wrapping).
namespace OpenTribes.Tests;

using OpenTribes.Gui;
using OpenTribes.Platform.Gfx;

public sealed class GuiTextFormatTests
{
    private static readonly string[] Values1 = ["aaaa bbbb", "cccc"];
    // Fixed width fonts: font n is (6 + n) pixels per character and 10 + n high, spacing 0.
    private static PftFont?[] Fonts()
    {
        var f = new PftFont?[GuiTextFormat.FontCount];
        for (var i = 0; i < f.Length; ++i)
            f[i] = new PftFont { Flags = PftFont.FlagFixedWidth, GlyphCellWidth = 6 + i, CellHeight = 10 + i };
        return f;
    }

    private static PbmpBitmap Bmp(int w, int h) => new() { Width = w, Height = h };

    private static GuiTextFormat Layout(string text, int width, Func<string, PbmpBitmap?>? bmps = null, Func<string, string>? vars = null) =>
        GuiTextFormat.Layout(text, width, Fonts(), bmps ?? (_ => null), vars);

    [Fact]
    public void FontTagSelectsTheTenFontTableAndClampsIt()
    {
        var l = Layout("<f5>ab<f1>cd<f99>ef<f-3>gh", 400);
        Assert.Equal([5, 1, 9, 0], [.. l.Pieces.Select(p => p.Font)]);
        Assert.Equal([0, 22, 22 + (2 * 7), 22 + (2 * 7) + (2 * 15)], [.. l.Pieces.Select(p => p.X)]);
    }

    [Fact]
    public void ALineEndsWithItsFontHeightPlusTwo()
    {
        Assert.Equal(10 + 2, Layout("hello", 400).Height);
        Assert.Equal(10 + 5 + 2, Layout("<f5>hello", 400).Height);
        Assert.Equal(2, Layout("", 400).Height);
        Assert.Equal((10 * 2) + 2, Layout("a\nb", 400).Height);
    }

    [Fact]
    public void LineSpacingScalesTheDropOfANewLine() // 0053701c: height * spacing * 0.5 cut to an integer, spacing 2 at the start and never below 2
    {
        Assert.Equal([0, 15], [.. Layout("<s3>a\nb", 400).Pieces.Select(p => p.Y)]);     // 10 * 3 / 2
        Assert.Equal([0, 10], [.. Layout("<s1>a\nb", 400).Pieces.Select(p => p.Y)]);     // clamped to 2
        Assert.Equal([0, 25], [.. Layout("<s5>a\nb", 400).Pieces.Select(p => p.Y)]);
    }

    [Fact]
    public void WordsWrapAtTheLastSpaceThatFits()
    {
        var l = Layout("aaaa bbbb cccc", 60);      // 10 characters of 6 px fit
        Assert.Equal(Values1, l.Pieces.Select(p => p.Text).ToArray());
        Assert.Equal([0, 10], [.. l.Pieces.Select(p => p.Y)]);
        Assert.Equal((10 * 2) + 2, l.Height);
    }

    [Fact]
    public void CentreAndRightJustificationMoveEachLineByItsRoom()
    {
        var c = Layout("<jc>abcd", 100);
        Assert.Equal((100 - 1 - 24) / 2, c.Pieces[0].X);
        var r = Layout("<jr>abcd", 100);
        Assert.Equal(100 - 1 - 24, r.Pieces[0].X);
    }

    [Fact]
    public void LeftMarginIsCountedInSpaceWidthsOfFontZero()
    {
        var l = Layout("<l3>x", 200);
        Assert.Equal(18, l.Pieces[0].X);
    }

    [Fact]
    public void TabAdvancesToTheNextStopOfThreeSpaces()
    {
        var l = Layout("a\tb", 200);
        Assert.Equal([0, 18], [.. l.Pieces.Select(p => p.X)]);
    }

    [Fact]
    public void TwoCentredBitmapsSitSideBySideCentredOnTheLine()
    {
        var bmps = new Dictionary<string, PbmpBitmap> { ["a.bmp"] = Bmp(100, 40), ["b.bmp"] = Bmp(60, 40) };
        var l = Layout("<jc><B0,0:a.bmp><B0,0:b.bmp>", 400, n => bmps.GetValueOrDefault(n));
        Assert.Equal(2, l.Images.Count);
        Assert.Equal((400 - 160) / 2, l.Images[0].X);
        Assert.Equal(((400 - 160) / 2) + 100, l.Images[1].X);
        Assert.Equal(40 + 2, l.Height);
    }

    [Fact]
    public void ABitmapTagOffsetsAreInTheWidthTwice()
    {
        var bmps = new Dictionary<string, PbmpBitmap> { ["a.bmp"] = Bmp(20, 30) };
        var l = Layout("<B5,2:a.bmp>text", 400, n => bmps.GetValueOrDefault(n));
        Assert.Equal(5, l.Images[0].X);
        Assert.Equal(2, l.Images[0].Y);
        Assert.Equal(30 + 4 + 2, l.Height);
        Assert.Equal(30, l.Pieces[0].X);                       // the text follows the 20 + 2 * 5 pixels of the floating bitmap
    }

    [Fact]
    public async Task ABitmapWiderThanTheSpanBetweenTheMarginsIsSkippedAndTheLayoutEnds()
    {
        // <l10> puts the left margin at 60 of 150: 90 pixels remain and the bitmap needs 100 (it fits the 150 width check).
        var bmps = new Dictionary<string, PbmpBitmap> { ["a.bmp"] = Bmp(100, 40) };
        var work = Task.Run(() => Layout("<l10><B0,0:a.bmp>after", 150, n => bmps.GetValueOrDefault(n)));
        Assert.Same(work, await Task.WhenAny(work, Task.Delay(TimeSpan.FromSeconds(10))));
        var l = await work;
        Assert.Empty(l.Images);
        Assert.Equal("after", string.Concat(l.Pieces.Select(p => p.Text)));
    }

    [Fact]
    public void ABitmapThatNeedsTheFloatToPassStillWaitsForIt()
    {
        // 80 of 100 pixels are taken by a left float 30 high: a second 80 pixel bitmap drops below it, to the left margin.
        var bmps = new Dictionary<string, PbmpBitmap> { ["a.bmp"] = Bmp(80, 30) };
        var l = Layout("<B0,0:a.bmp><B0,0:a.bmp>", 100, n => bmps.GetValueOrDefault(n));
        Assert.Equal(2, l.Images.Count);
        Assert.Equal((0, 0), (l.Images[0].X, l.Images[0].Y));
        Assert.Equal((0, 30), (l.Images[1].X, l.Images[1].Y));
    }

    [Fact]
    public void ABitmapThatNeedsANewLineMovesToIt()
    {
        var bmps = new Dictionary<string, PbmpBitmap> { ["a.bmp"] = Bmp(80, 0) };
        var l = Layout("aaaaaaaaaaaaaaa<B0,0:a.bmp>", 100, n => bmps.GetValueOrDefault(n));
        Assert.Single(l.Images);
        Assert.True(l.Images[0].Y > 0);
    }

    [Fact]
    public void ALiteralLessThanAndUnknownTagsAreHandled()
    {
        var l = Layout("a<<b<q>c", 200);
        Assert.Equal("a<bc", string.Concat(l.Pieces.Select(p => p.Text)));
    }

    [Fact]
    public void VariableTagInsertsTheConsoleText()
    {
        var l = Layout("x<vname>y", 200, vars: n => n == "name" ? "NAME" : "");
        Assert.Equal("xNAMEy", string.Concat(l.Pieces.Select(p => p.Text)));
    }

    [Fact]
    public void WidthBelowTheWidestGlyphLeavesTheLayoutEmpty()
    {
        var l = Layout("abc", 5);
        Assert.False(l.Valid);
        Assert.Empty(l.Pieces);
    }

    [Fact]
    public void AVariableThatHoldsItsOwnTagEnds() // #89
    {
        var l = Layout("<vx>", 400, vars: n => n == "x" ? "a<vx>" : "");
        Assert.Equal(new string('a', GuiTextFormat.MaxSubstitutions), string.Concat(l.Pieces.Select(p => p.Text)));
        var nested = Layout("<va>", 400, vars: n => n == "a" ? "<vb>" : n == "b" ? "B" : "");
        Assert.Equal("B", string.Concat(nested.Pieces.Select(p => p.Text)));
    }

    [Theory]
    [InlineData(30, 30)]   // a float that ends on a line lands on it
    [InlineData(35, 40)]   // otherwise on the first line below it
    public void ANewParagraphDropsBelowTheFloatsLineByLine(int height, int y) // #89
    {
        var bmps = new Dictionary<string, PbmpBitmap> { ["a.bmp"] = Bmp(20, height) };
        var l = Layout("<B0,0:a.bmp><n>after", 400, n => bmps.GetValueOrDefault(n));
        var after = Assert.Single(l.Pieces);
        Assert.Equal((0, y), (after.X, after.Y));
    }

    [Fact]
    public async Task ANewParagraphBelowAFarFloatEnds() // #89
    {
        var bmps = new Dictionary<string, PbmpBitmap> { ["a.bmp"] = Bmp(20, 10) };
        var work = Task.Run(() => Layout("<B0,1000000000:a.bmp><n>after", 400, n => bmps.GetValueOrDefault(n)));
        Assert.Same(work, await Task.WhenAny(work, Task.Delay(TimeSpan.FromSeconds(10))));
        Assert.True(Assert.Single((await work).Pieces).Y >= 2000000000);
    }

    [Fact]
    public void ATabWithAZeroWidthSpaceEnds() // #89
    {
        var f = new PftFont?[GuiTextFormat.FontCount];
        f[0] = new PftFont { Flags = PftFont.FlagFixedWidth, GlyphCellWidth = 0, CellHeight = 10 };
        var l = GuiTextFormat.Layout("\tx", 400, f, _ => null);
        Assert.True(l.Valid);
    }
}
