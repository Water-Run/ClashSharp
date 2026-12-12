using System;
using System.Linq;
using ClashSharp.ApplicationModel.Presentation;
using ClashSharp.Model;

namespace ClashSharp.ViewModel;

/// <summary>Bindable presentation row for a configuration profile.</summary>
internal sealed class ConfigurationProfileDisplay(
    ConfigurationProfile model,
    string nameDisplay,
    string sourceNameDisplay,
    string statusDisplay) : ObservableObject
{
    public ConfigurationProfile Model { get; private set; } = model;

    public string NameDisplay { get; private set; } = nameDisplay;

    public string SourceNameDisplay { get; private set; } = sourceNameDisplay;

    public string StatusDisplay { get; private set; } = statusDisplay;

    /// <summary>Gets the localized current-profile badge.</summary>
    public string ActiveLabelDisplay { get; private set; } = string.Empty;

    internal Func<Func<string, string>, string>? StatusTextFactory { get; set; }

    /// <summary>Relocalizes application-owned labels without replacing provider data or the selected row.</summary>
    public void RefreshLocalization(Func<string, string> getString, Func<string, string> filter)
    {
        ActiveLabelDisplay = getString("Profiles.Current.Badge");
        OnPropertyChanged(nameof(ActiveLabelDisplay));
        if (StatusTextFactory is not null)
        {
            string status = StatusTextFactory(getString);
            if (StatusDisplay != status)
            {
                StatusDisplay = status;
                OnPropertyChanged(nameof(StatusDisplay));
            }
        }
        if (StringComparer.Ordinal.Equals(Id, ProfileIdentifiers.BuiltInDirect))
        {
            NameDisplay = filter(getString("ProfileCatalog.BuiltInDirect.Name"));
            StatusDisplay = filter(getString("ProfileCatalog.Status.Available"));
            OnPropertyChanged(nameof(NameDisplay));
            OnPropertyChanged(nameof(StatusDisplay));
        }
        OnPropertyChanged(nameof(UpdatedAtDisplay));
    }

    /// <summary>Updates a retained row without discarding its selection, focus, or list position.</summary>
    public void UpdateFrom(ConfigurationProfileDisplay updated)
    {
        ArgumentNullException.ThrowIfNull(updated);
        if (!StringComparer.Ordinal.Equals(Id, updated.Id))
        {
            throw new ArgumentException("Profile identity must remain unchanged.", nameof(updated));
        }

        if (Model == updated.Model && NameDisplay == updated.NameDisplay
            && SourceNameDisplay == updated.SourceNameDisplay && StatusDisplay == updated.StatusDisplay)
        {
            return;
        }

        Model = updated.Model;
        NameDisplay = updated.NameDisplay;
        SourceNameDisplay = updated.SourceNameDisplay;
        StatusDisplay = updated.StatusDisplay;
        StatusTextFactory = updated.StatusTextFactory;
        ActiveLabelDisplay = updated.ActiveLabelDisplay;
        OnPropertyChanged(nameof(ActiveLabelDisplay));
        OnPropertyChanged(nameof(Model));
        OnPropertyChanged(nameof(NameDisplay));
        OnPropertyChanged(nameof(SourceNameDisplay));
        OnPropertyChanged(nameof(StatusDisplay));
        OnPropertyChanged(nameof(UpdatedAt));
        OnPropertyChanged(nameof(UpdatedAtDisplay));
        OnPropertyChanged(nameof(NodeCount));
        OnPropertyChanged(nameof(RuleCount));
        OnPropertyChanged(nameof(IsActive));
    }

    internal DisplayFormatter Formatter { get; init; } = new();

    public string UpdatedAtDisplay => Formatter.Timestamp(Model.UpdatedAt, includeSeconds: false);

    public string Id => Model.Id;

    public DateTimeOffset UpdatedAt => Model.UpdatedAt;

    public int NodeCount => Model.NodeCount;

    public int RuleCount => Model.RuleCount;

    public bool IsActive => Model.IsActive;

    /// <summary>Gives screen readers a meaningful row name; the default would be the CLR type name.</summary>
    /// <remarks>The badge text is set on every row but shown only on the active one, so only that row names it.</remarks>
    public override string ToString() => string.Join(", ", new[] { NameDisplay, IsActive ? ActiveLabelDisplay : null, StatusDisplay }.Where(part => !string.IsNullOrWhiteSpace(part)));
}
