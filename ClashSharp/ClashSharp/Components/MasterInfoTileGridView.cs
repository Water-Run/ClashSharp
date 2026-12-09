using System.ComponentModel;
using System.Windows.Input;
using ClashSharp.ViewModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;

namespace ClashSharp.Components;

/// <summary>Hosts master-control tiles in containers that expose switch tiles to UI Automation as toggles.</summary>
public sealed partial class MasterInfoTileGridView : GridView
{
    /// <inheritdoc />
    protected override DependencyObject GetContainerForItemOverride() => new MasterInfoTileGridViewItem();

    /// <inheritdoc />
    protected override bool IsItemItsOwnContainerOverride(object item) => item is MasterInfoTileGridViewItem;
}

/// <summary>One tile container; a switch tile reports the Toggle pattern and its on/off state.</summary>
/// <remarks>
/// The tile surface is a raw automation view, so without this container a screen reader sees only a
/// list item. The tile view model is observed only while the container is loaded and holds that item,
/// so recycled or discarded containers never stay subscribed to a long-lived view model.
/// </remarks>
public sealed partial class MasterInfoTileGridViewItem : GridViewItem
{
    private MasterControlInfoTileViewModel? _observed;

    /// <summary>Creates a container that tracks its tile while loaded.</summary>
    public MasterInfoTileGridViewItem()
    {
        Loaded += (_, _) => Observe(Content as MasterControlInfoTileViewModel);
        Unloaded += (_, _) => Observe(null);
    }

    /// <summary>Gets the tile this container currently presents.</summary>
    internal MasterControlInfoTileViewModel? Tile => Content as MasterControlInfoTileViewModel;

    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer() => new MasterInfoTileItemAutomationPeer(this);

    /// <inheritdoc />
    protected override void OnContentChanged(object oldContent, object newContent)
    {
        base.OnContentChanged(oldContent, newContent);
        if (IsLoaded) { Observe(newContent as MasterControlInfoTileViewModel); }
    }

    private void Observe(MasterControlInfoTileViewModel? tile)
    {
        if (ReferenceEquals(_observed, tile)) { return; }
        if (_observed is not null) { _observed.PropertyChanged -= Tile_PropertyChanged; }
        _observed = tile;
        if (_observed is not null) { _observed.PropertyChanged += Tile_PropertyChanged; }
    }

    private void Tile_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(MasterControlInfoTileViewModel.IsToggleOn)
            || sender is not MasterControlInfoTileViewModel { IsToggleVisible: true } tile
            || FrameworkElementAutomationPeer.FromElement(this) is not MasterInfoTileItemAutomationPeer peer)
        {
            return;
        }

        ToggleState current = tile.IsToggleOn ? ToggleState.On : ToggleState.Off;
        ToggleState previous = tile.IsToggleOn ? ToggleState.Off : ToggleState.On;
        peer.RaisePropertyChangedEvent(TogglePatternIdentifiers.ToggleStateProperty, previous, current);
    }
}

/// <summary>Reports a switch tile as a toggle whose action is the tile's own command.</summary>
public sealed partial class MasterInfoTileItemAutomationPeer : GridViewItemAutomationPeer, IToggleProvider
{
    private readonly MasterInfoTileGridViewItem _owner;

    /// <summary>Creates the peer for one tile container.</summary>
    /// <param name="owner">Container presenting the tile.</param>
    public MasterInfoTileItemAutomationPeer(MasterInfoTileGridViewItem owner)
        : base(owner)
    {
        _owner = owner;
    }

    /// <inheritdoc />
    public ToggleState ToggleState => _owner.Tile is { IsToggleOn: true } ? ToggleState.On : ToggleState.Off;

    /// <inheritdoc />
    /// <remarks>Runs exactly what a click on the tile runs; the state changes when the product confirms it.</remarks>
    public void Toggle()
    {
        if (_owner.Tile?.TileCommand is ICommand command && command.CanExecute(null))
        {
            command.Execute(null);
        }
    }

    /// <inheritdoc />
    protected override object GetPatternCore(PatternInterface patternInterface) =>
        patternInterface == PatternInterface.Toggle && _owner.Tile is { IsToggleVisible: true }
            ? this
            : base.GetPatternCore(patternInterface);
}
