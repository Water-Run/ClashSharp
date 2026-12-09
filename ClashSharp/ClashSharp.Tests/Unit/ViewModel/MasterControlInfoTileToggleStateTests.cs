using System.ComponentModel;
using ClashSharp.ViewModel;

namespace ClashSharp.Tests.Unit.ViewModel;

/// <summary>Verifies switch tiles expose their on/off state to UI Automation, not only through visual states.</summary>
public sealed class MasterControlInfoTileToggleStateTests
{
    /// <summary>Verifies the announced state follows the switch and is raised as a property change for bound automation.</summary>
    [Fact]
    public void ToggleTile_AnnouncesItsCurrentStateAndRaisesChanges()
    {
        MasterControlInfoTileViewModel tile = CreateTile(isToggleVisible: true, isToggleOn: false);
        List<string?> changes = [];
        ((INotifyPropertyChanged)tile).PropertyChanged += (_, args) => changes.Add(args.PropertyName);

        Assert.Equal("Off", tile.ToggleStateText);
        tile.IsToggleOn = true;
        Assert.Equal("On", tile.ToggleStateText);
        Assert.Contains(nameof(MasterControlInfoTileViewModel.ToggleStateText), changes);

        changes.Clear();
        tile.IsToggleOn = true;
        Assert.Empty(changes);
    }

    /// <summary>Verifies tiles without a switch announce no state, whatever their stored flag.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReadoutTile_AnnouncesNoState(bool isToggleOn)
    {
        MasterControlInfoTileViewModel tile = CreateTile(isToggleVisible: false, isToggleOn: isToggleOn);

        Assert.Equal(string.Empty, tile.ToggleStateText);
    }

    /// <summary>Verifies a language change retranslates the announced state without changing the switch.</summary>
    [Fact]
    public void LanguageRefresh_RetranslatesTheAnnouncedState()
    {
        MasterControlInfoTileViewModel tile = CreateTile(isToggleVisible: true, isToggleOn: true);
        List<string?> changes = [];
        ((INotifyPropertyChanged)tile).PropertyChanged += (_, args) => changes.Add(args.PropertyName);

        tile.RefreshToggleStateLocalization("开", "关");

        Assert.Equal("开", tile.ToggleStateText);
        Assert.True(tile.IsToggleOn);
        Assert.Contains(nameof(MasterControlInfoTileViewModel.ToggleStateText), changes);
        changes.Clear();
        tile.RefreshToggleStateLocalization("开", "关");
        Assert.Empty(changes);
        tile.IsToggleOn = false;
        Assert.Equal("关", tile.ToggleStateText);
    }

    /// <summary>Verifies the focusable tile container binds and recycles the announced state alongside its name.</summary>
    [Fact]
    public void TileContainer_BindsAndClearsTheAnnouncedState()
    {
        string code = File.ReadAllText(FindSourceFile("ClashSharp", "ClashSharp", "View", "MasterControl.xaml.cs"));

        Assert.Contains("args.ItemContainer.SetBinding(AutomationProperties.ItemStatusProperty,", code, StringComparison.Ordinal);
        Assert.Contains("nameof(tile.ToggleStateText)", code, StringComparison.Ordinal);
        Assert.Contains("args.ItemContainer.ClearValue(AutomationProperties.ItemStatusProperty);", code, StringComparison.Ordinal);
    }

    /// <summary>
    /// Verifies the master page hosts tiles in the container type that reports switch tiles as toggles; the
    /// native probe checks the automation pattern itself.
    /// </summary>
    [Fact]
    public void MasterPage_HostsTilesInToggleAwareContainers()
    {
        string xaml = File.ReadAllText(FindSourceFile("ClashSharp", "ClashSharp", "View", "MasterControl.xaml"));

        Assert.Matches(@"<components:MasterInfoTileGridView\s+x:Name=""InfoTileGrid""", xaml);
        Assert.Contains("</components:MasterInfoTileGridView>", xaml, StringComparison.Ordinal);
    }

    private static MasterControlInfoTileViewModel CreateTile(bool isToggleVisible, bool isToggleOn) =>
        new("notifications", "Notifications", string.Empty, string.Empty, "", "Toggle notifications", "Switch",
            isToggleVisible, isToggleOn)
        {
            ToggleOnText = "On",
            ToggleOffText = "Off",
        };

    private static string FindSourceFile(params string[] segments)
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            string candidate = Path.Combine([directory.FullName, .. segments]);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new FileNotFoundException("Source file was not found above the test output directory.", Path.Combine(segments));
    }
}
