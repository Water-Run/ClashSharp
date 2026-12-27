using System;
using System.Globalization;
using ClashSharp.ApplicationModel.Presentation;
using ClashSharp.Model;

namespace ClashSharp.ViewModel;

/// <summary>Bindable presentation row for a mihomo provider resource.</summary>
internal sealed class MihomoProviderResourceDisplay(
    MihomoProviderResource model,
    string nameDisplay) : ObservableObject
{
    internal DisplayFormatter Formatter { get; init; } = new();
    public MihomoProviderResource Model { get; private set; } = model;

    public string NameDisplay { get; private set; } = nameDisplay;

    public string UpdateActionText { get; set; } = string.Empty;

    public string KindAndCountText { get; set; } = string.Empty;

    /// <summary>Refreshes values without replacing the row or its focused controls.</summary>
    public void UpdateFrom(MihomoProviderResourceDisplay updated)
    {
        ArgumentNullException.ThrowIfNull(updated);
        if (Model.Kind != updated.Model.Kind || !StringComparer.Ordinal.Equals(Model.Name, updated.Model.Name))
        {
            throw new ArgumentException("Provider identity must remain unchanged.", nameof(updated));
        }

        if (Model == updated.Model && NameDisplay == updated.NameDisplay && UpdateActionText == updated.UpdateActionText
            && KindAndCountText == updated.KindAndCountText)
        {
            return;
        }

        Model = updated.Model;
        NameDisplay = updated.NameDisplay;
        UpdateActionText = updated.UpdateActionText;
        KindAndCountText = updated.KindAndCountText;
        OnPropertyChanged(nameof(Model));
        OnPropertyChanged(nameof(NameDisplay));
        OnPropertyChanged(nameof(UpdateActionText));
        OnPropertyChanged(nameof(CanUpdate));
        OnPropertyChanged(nameof(KindAndCountText));
        OnPropertyChanged(nameof(DetailDisplay));
        OnPropertyChanged(nameof(ItemCountDisplay));
        OnPropertyChanged(nameof(UpdatedAtDisplay));
    }

    public bool CanUpdate => Model.CanUpdate;

    public string DetailDisplay => Model.TunSnapshotIdentity is not null ? "HTTP → TUN" : Model.Kind == MihomoProviderKind.Proxy
        ? string.IsNullOrWhiteSpace(Model.VehicleType) ? "Proxy" : Model.VehicleType
        : string.IsNullOrWhiteSpace(Model.Behavior) ? "Rule" : Model.Behavior;

    public string ItemCountDisplay =>
        Model.ItemCount.ToString("N0", CultureInfo.CurrentCulture);

    public string UpdatedAtDisplay =>
        Model.UpdatedAt is DateTimeOffset updatedAt && updatedAt > DateTimeOffset.MinValue
            ? Formatter.Timestamp(updatedAt, includeSeconds: false)
            : "-";
}
