using ClashSharp.Presentation.Layout;

namespace ClashSharp.Tests.Unit.Presentation;

/// <summary>Verifies the master-control tile and editor sizing contract.</summary>
public sealed class MasterControlTileSizingPolicyTests
{
    [Theory]
    [InlineData(681, 441)]
    [InlineData(508, 268)]
    [InlineData(224, 1)]
    public void EditorBody_IsBoundedIndependentlyOfTheInnerList(double viewport, double expected)
    {
        Assert.Equal(expected, MasterControlTileSizingPolicy.ResolveEditorBodyHeight(viewport));
        Assert.Equal(160, MasterControlTileSizingPolicy.ResolveInfoTilesEditorListHeight(viewport, 490));
    }

    /// <summary>Information tiles use the column count closest to the preferred width, capped at four.</summary>
    [Theory]
    [InlineData(2000, 490)]
    [InlineData(1120, 270)]
    [InlineData(900, 290)]
    [InlineData(700, 340)]
    [InlineData(500, 240)]
    public void ResolveInfoTileItemWidth_UsesNearestColumnCount(double availableWidth, double expected)
    {
        Assert.Equal(expected, MasterControlTileSizingPolicy.ResolveInfoTileItemWidth(availableWidth));
    }

    /// <summary>A column is dropped before any tile becomes narrower than the minimum width.</summary>
    [Fact]
    public void ResolveInfoTileItemWidth_DropsColumnsBeforeGoingBelowMinimum()
    {
        // Two columns would give 215 DIP tiles, so the grid falls back to one full-width column.
        Assert.Equal(440, MasterControlTileSizingPolicy.ResolveInfoTileItemWidth(450));
    }

    /// <summary>A grid narrower than one tile keeps the minimum tile width.</summary>
    [Fact]
    public void ResolveInfoTileItemWidth_NarrowGrid_KeepsMinimumWidth()
    {
        Assert.Equal(MasterControlTileSizingPolicy.MinInfoTileWidth, MasterControlTileSizingPolicy.ResolveInfoTileItemWidth(100));
    }

    /// <summary>An empty or negative grid width leaves the current tile width unchanged.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void ResolveInfoTileItemWidth_NonPositiveWidth_ReturnsNull(double availableWidth)
    {
        Assert.Null(MasterControlTileSizingPolicy.ResolveInfoTileItemWidth(availableWidth));
    }

    /// <summary>Hero status items split two columns, keep a minimum width and never exceed the grid.</summary>
    [Theory]
    [InlineData(600, 290)]
    [InlineData(200, 120)]
    [InlineData(100, 100)]
    public void ResolveHeroStatusItemWidth_SplitsTwoColumnsWithinBounds(double availableWidth, double expected)
    {
        Assert.Equal(expected, MasterControlTileSizingPolicy.ResolveHeroStatusItemWidth(availableWidth));
    }

    /// <summary>Invalid status grid widths leave the current item width unchanged.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void ResolveHeroStatusItemWidth_InvalidWidth_ReturnsNull(double availableWidth)
    {
        Assert.Null(MasterControlTileSizingPolicy.ResolveHeroStatusItemWidth(availableWidth));
    }

    /// <summary>The information tile editor uses its preferred width when it fits and shrinks otherwise.</summary>
    [Theory]
    [InlineData(1000, 620)]
    [InlineData(500, 404)]
    [InlineData(50, 1)]
    public void ResolveInfoTilesEditorWidth_FitsViewport(double viewportWidth, double expected)
    {
        Assert.Equal(expected, MasterControlTileSizingPolicy.ResolveInfoTilesEditorWidth(viewportWidth));
    }

    /// <summary>The editor list absorbs wrapped content and is capped by the dialog's maximum height.</summary>
    [Theory]
    [InlineData(1000, 100, 384)]
    [InlineData(1200, 0, 420)]
    [InlineData(300, 100, 160)]
    [InlineData(610, 434, 160)]
    [InlineData(610, 178, 160)]
    [InlineData(610, 177, 161)]
    public void ResolveInfoTilesEditorListHeight_SubtractsContentChrome(double viewportHeight, double contentChrome, double expected)
    {
        Assert.Equal(expected, MasterControlTileSizingPolicy.ResolveInfoTilesEditorListHeight(viewportHeight, contentChrome));
    }

    /// <summary>The hero status editor list fits the viewport and is capped at its maximum height.</summary>
    [Theory]
    [InlineData(1000, 420)]
    [InlineData(500, 280)]
    [InlineData(100, 160)]
    public void ResolveHeroStatusEditorListHeight_FitsViewport(double viewportHeight, double expected)
    {
        Assert.Equal(expected, MasterControlTileSizingPolicy.ResolveHeroStatusEditorListHeight(viewportHeight));
    }
}
