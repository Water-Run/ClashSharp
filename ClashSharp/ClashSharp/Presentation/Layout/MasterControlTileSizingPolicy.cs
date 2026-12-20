using System;

namespace ClashSharp.Presentation.Layout;

/// <summary>Calculates master-control tile and editor sizes without depending on WinUI controls.</summary>
/// <remarks>
/// Invariants: Hero status items share two columns; information tiles use one to four columns no narrower than
/// <see cref="MinInfoTileWidth"/>. Lists keep a usable viewport inside the scrollable dialog.
/// Thread safety: Stateless and thread-safe.
/// Side effects: None.
/// </remarks>
internal static class MasterControlTileSizingPolicy
{
    /// <summary>Hero status item width used until the grid reports its first size.</summary>
    internal const double PreferredHeroStatusItemWidth = 220;

    /// <summary>Information tile width used until the grid reports its first size.</summary>
    internal const double PreferredInfoTileWidth = 280;

    /// <summary>Largest height of the hero status editor's slot list.</summary>
    internal const double HeroStatusEditorMaxListHeight = 420;

    /// <summary>Leave room for a full option at 200% text scale. The outer dialog can scroll its other controls.</summary>
    internal const double EditorMinimumListHeight = 160;

    /// <summary>Narrowest information tile; fewer columns are used before a tile gets narrower.</summary>
    internal const double MinInfoTileWidth = 220;

    private const int HeroStatusColumnCount = 2;
    private const double HeroStatusHorizontalMargin = 10;
    private const double MinHeroStatusItemWidth = 120;
    private const double HeroStatusEditorVerticalChrome = 220;
    private const double InfoTileHorizontalMargin = 10;
    private const int MaxInfoTileColumns = 4;
    private const double InfoTileEditorPreferredWidth = 620;
    private const double InfoTileEditorHorizontalChrome = 96;
    private const double InfoTileEditorMaxListHeight = 420;
    private const double InfoTileEditorMaxDialogHeight = 756;
    private const double InfoTileEditorWindowChrome = 272;

    /// <summary>Resolves the width of each hero status item in the two-column status grid.</summary>
    /// <param name="availableWidth">Width reported by the status grid.</param>
    /// <returns>The item width, or <see langword="null"/> when the width is not finite and positive.</returns>
    public static double? ResolveHeroStatusItemWidth(double availableWidth)
    {
        if (!double.IsFinite(availableWidth) || availableWidth <= 0)
        {
            return null;
        }

        return Math.Min(availableWidth, Math.Max(
            MinHeroStatusItemWidth,
            Math.Floor((availableWidth / HeroStatusColumnCount) - HeroStatusHorizontalMargin)));
    }

    /// <summary>Resolves the width of each information tile for the available grid width.</summary>
    /// <param name="availableWidth">Width reported by the information tile grid.</param>
    /// <returns>The tile width, or <see langword="null"/> when the width is zero or negative.</returns>
    public static double? ResolveInfoTileItemWidth(double availableWidth)
    {
        if (availableWidth <= 0)
        {
            return null;
        }

        int columns = Math.Clamp((int)Math.Round(availableWidth / PreferredInfoTileWidth), 1, MaxInfoTileColumns);
        while (columns > 1 && CalculateInfoTileWidth(availableWidth, columns) < MinInfoTileWidth)
        {
            columns--;
        }

        return Math.Max(MinInfoTileWidth, CalculateInfoTileWidth(availableWidth, columns));
    }

    /// <summary>Resolves the information tile editor width inside the dialog viewport.</summary>
    /// <param name="viewportWidth">Width available to dialogs in the window.</param>
    /// <returns>The editor width, capped at its preferred width.</returns>
    public static double ResolveInfoTilesEditorWidth(double viewportWidth)
    {
        double availableWidth = viewportWidth - InfoTileEditorHorizontalChrome;
        return Math.Max(1, Math.Min(availableWidth, InfoTileEditorPreferredWidth));
    }

    /// <summary>Leave space for the title, border and action buttons even when the list needs its minimum height.</summary>
    public static double ResolveEditorBodyHeight(double viewportHeight) =>
        Math.Max(1, viewportHeight - 240);

    /// <summary>Resolves the information tile editor's list height after the editor's other content.</summary>
    /// <param name="viewportHeight">Height available to dialogs in the window.</param>
    /// <param name="contentChrome">Measured height of the editor content other than the list.</param>
    /// <returns>The list height, bounded independently of translated headings and action rows.</returns>
    public static double ResolveInfoTilesEditorListHeight(double viewportHeight, double contentChrome)
    {
        double availableHeight = Math.Min(viewportHeight, InfoTileEditorMaxDialogHeight)
            - InfoTileEditorWindowChrome - contentChrome;
        return Math.Clamp(availableHeight, EditorMinimumListHeight, InfoTileEditorMaxListHeight);
    }

    /// <summary>Resolves the hero status editor's slot list height inside the dialog viewport.</summary>
    /// <param name="viewportHeight">Height available to dialogs in the window.</param>
    /// <returns>The list height, capped at <see cref="HeroStatusEditorMaxListHeight"/>.</returns>
    public static double ResolveHeroStatusEditorListHeight(double viewportHeight)
    {
        double availableHeight = viewportHeight - HeroStatusEditorVerticalChrome;
        return Math.Clamp(availableHeight, EditorMinimumListHeight, HeroStatusEditorMaxListHeight);
    }

    private static double CalculateInfoTileWidth(double availableWidth, int columns)
    {
        return Math.Floor((availableWidth / columns) - InfoTileHorizontalMargin);
    }
}
