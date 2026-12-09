extern alias Product;

using System.Windows.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using C = Product::ClashSharp.Components;
using V = Product::ClashSharp.ViewModel;

namespace ClashSharp.DialogProbe;

public sealed partial class ProbeApplication
{
    /// <summary>
    /// Verifies through the WinUI automation peers that a switch tile reports the Toggle pattern with its
    /// state and runs its own command when toggled, while a readout tile reports no Toggle pattern.
    /// </summary>
    private async Task CheckTileTogglePatternAsync()
    {
        V.MasterControlInfoTileViewModel? toggle = null;
        int executions = 0;
        ProbeCommand command = new(() =>
        {
            executions++;
            toggle!.IsToggleOn = !toggle.IsToggleOn;
        });
        toggle = new("notifications", "通知", string.Empty, string.Empty, "", string.Empty, "开关",
            isToggleVisible: true, isToggleOn: false, tileCommand: command)
        {
            ToggleOnText = "开",
            ToggleOffText = "关",
        };
        V.MasterControlInfoTileViewModel readout = new("core", "内核", "运行中", string.Empty, "", string.Empty, "读数");
        C.MasterInfoTileGridView grid = new()
        {
            ItemsSource = new[] { toggle, readout },
            SelectionMode = ListViewSelectionMode.None,
            IsItemClickEnabled = true,
            ItemTemplate = (DataTemplate)XamlReader.Load(
                "<DataTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\"><TextBlock Text=\"{Binding Title}\" /></DataTemplate>"),
        };
        Window window = new() { Content = grid, Title = "Clash# isolated tile automation validation" };
        window.Activate();
        try
        {
            await WaitAsync(() => grid.ContainerFromIndex(1) is not null);
            DependencyObject toggleContainer = grid.ContainerFromIndex(0);
            DependencyObject readoutContainer = grid.ContainerFromIndex(1);
            Require(toggleContainer is C.MasterInfoTileGridViewItem && readoutContainer is C.MasterInfoTileGridViewItem,
                "tile-container-type-not-applied");
            AutomationPeer togglePeer = FrameworkElementAutomationPeer.CreatePeerForElement((UIElement)toggleContainer);
            AutomationPeer readoutPeer = FrameworkElementAutomationPeer.CreatePeerForElement((UIElement)readoutContainer);

            Require(togglePeer.GetPattern(PatternInterface.Toggle) is IToggleProvider, "switch-tile-toggle-pattern-missing");
            IToggleProvider provider = (IToggleProvider)togglePeer.GetPattern(PatternInterface.Toggle);
            Require(provider.ToggleState == ToggleState.Off, "switch-tile-initial-state-wrong");
            Require(readoutPeer.GetPattern(PatternInterface.Toggle) is null, "readout-tile-reports-toggle");

            provider.Toggle();

            Require(executions == 1 && toggle.IsToggleOn, "switch-tile-toggle-did-not-run-command");
            Require(provider.ToggleState == ToggleState.On, "switch-tile-state-not-updated");
            _results.Add(new
            {
                name = "tile-toggle-pattern",
                passed = true,
                switchTileReportsToggle = true,
                readoutTileReportsToggle = false,
                toggleRunsTileCommand = true,
                productionContainer = true,
                nativeInputInjected = false,
            });
        }
        finally { window.Close(); }
    }

    private sealed class ProbeCommand(Action execute) : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }

        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter) => execute();
    }
}
