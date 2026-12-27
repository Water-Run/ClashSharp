using System.Collections.Generic;
using ClashSharp.Model;

namespace ClashSharp.ViewModel;

/// <summary>Bindable presentation row for a mihomo strategy group.</summary>
internal sealed class MihomoProxyGroupDisplay(
    MihomoProxyGroup model,
    string nameDisplay,
    string currentSelectionDisplay) : ObservableObject
{
    private string _typeDisplay = model.Type;
    private string _pinActionText = string.Empty;
    private string _pinStatusText = string.Empty;
    public MihomoProxyGroup Model { get; } = model;
    public string NameDisplay { get; } = nameDisplay;
    public string CurrentSelectionDisplay { get; } = currentSelectionDisplay;
    public string Type => Model.Type;

    public bool CanSelect => Model.Type == "Selector" || Model.SupportsPinning;

    public bool SupportsPinning => Model.SupportsPinning;

    public bool CanPin => SupportsPinning && !IsPinned;

    public bool IsPinned => SupportsPinning && Model.FixedSelection is { Length: > 0 };

    public string PinActionText { get => _pinActionText; internal set => SetProperty(ref _pinActionText, value); }

    public string PinStatusText { get => _pinStatusText; internal set => SetProperty(ref _pinStatusText, value); }

    public string TypeDisplay { get => _typeDisplay; internal set => SetProperty(ref _typeDisplay, value); }

    public string CurrentSelection => Model.CurrentSelection;

    public IReadOnlyList<string> Candidates => Model.Candidates;
}
