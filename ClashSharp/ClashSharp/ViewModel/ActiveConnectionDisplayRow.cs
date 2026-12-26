using System;
using System.ComponentModel;
using System.Linq;
using ClashSharp.ApplicationModel.Presentation;
using ClashSharp.Model;

namespace ClashSharp.ViewModel;

/// <summary>Bindable display row for one active connection.</summary>
public sealed class ActiveConnectionDisplayRow : INotifyPropertyChanged
{
    private readonly DisplayFormatter _formatter;
    private string _uploadLabel;
    private string _downloadLabel;
    /// <summary>Occurs when translated or formatted display values change for this retained row.</summary>
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Creates sanitized, culture-aware display values for one connection snapshot.</summary>
    /// <param name="connection">Immutable connection data represented by this row.</param>
    /// <param name="displayTextFilter">Boundary filter applied to externally sourced text.</param>
    /// <param name="formatter">Optional presentation formatter.</param>
    /// <param name="getString">Optional localization resolver for missing process information.</param>
    public ActiveConnectionDisplayRow(
        ActiveConnection connection,
        Func<string, string> displayTextFilter,
        DisplayFormatter? formatter = null,
        Func<string, string>? getString = null)
    {
        ArgumentNullException.ThrowIfNull(displayTextFilter);
        formatter ??= new();
        _formatter = formatter;
        _uploadLabel = getString?.Invoke("Connections.Upload") ?? string.Empty;
        _downloadLabel = getString?.Invoke("Connections.Download") ?? string.Empty;

        Connection = connection;
        // The controller uses the literal sentinel "unknown" when no process metadata is
        // available. Localize only its presentation; persistence and close commands retain the raw row.
        ProcessNameDisplay = getString is not null && (string.IsNullOrWhiteSpace(connection.ProcessName)
            || StringComparer.Ordinal.Equals(connection.ProcessName, "unknown"))
            ? getString("Connections.Process.Unknown")
            : displayTextFilter(connection.ProcessName);
        HostDisplay = displayTextFilter(connection.Host);
        CloseActionDisplay = FormatCloseAction(getString);
        RuleDisplay = displayTextFilter(connection.RawRuleDisplay);
        ProxyNameDisplay = displayTextFilter(connection.ProxyName);
        UploadDisplay = formatter.Bytes(connection.UploadBytes, "N1");
        DownloadDisplay = formatter.Bytes(connection.DownloadBytes, "N1");
    }

    /// <summary>Gets the immutable connection snapshot represented by this row.</summary>
    public ActiveConnection Connection { get; private set; }

    /// <summary>Identifies the target of this row's close button using only presentation text.</summary>
    public string CloseActionDisplay { get; private set; }

    private string FormatCloseAction(Func<string, string>? getString) => string.Join(" · ",
        new[] { getString?.Invoke("Command.Close"), HostDisplay, ProcessNameDisplay }
            .Where(static part => !string.IsNullOrWhiteSpace(part)));

    internal bool HasSameMetadata(ActiveConnection next, Func<string, string> filter) =>
        (next with { UploadBytes = Connection.UploadBytes, DownloadBytes = Connection.DownloadBytes }) == Connection
        && HostDisplay == filter(next.Host) && RuleDisplay == filter(next.RawRuleDisplay) && ProxyNameDisplay == filter(next.ProxyName)
        && (string.IsNullOrWhiteSpace(next.ProcessName) || next.ProcessName == "unknown" || ProcessNameDisplay == filter(next.ProcessName));

    internal void ApplyCounters(ActiveConnection next)
    {
        ActiveConnection previous = Connection;
        if (next == previous) { return; }
        Connection = next;
        if (next.UploadBytes != previous.UploadBytes)
        {
            string value = _formatter.Bytes(next.UploadBytes, "N1");
            if (UploadDisplay != value)
            {
                UploadDisplay = value;
                PropertyChanged?.Invoke(this, new(nameof(UploadDisplay)));
                PropertyChanged?.Invoke(this, new(nameof(UploadAccessibleText)));
            }
        }
        if (next.DownloadBytes != previous.DownloadBytes)
        {
            string value = _formatter.Bytes(next.DownloadBytes, "N1");
            if (DownloadDisplay != value)
            {
                DownloadDisplay = value;
                PropertyChanged?.Invoke(this, new(nameof(DownloadDisplay)));
                PropertyChanged?.Invoke(this, new(nameof(DownloadAccessibleText)));
            }
        }
        PropertyChanged?.Invoke(this, new(nameof(Connection)));
    }

    /// <summary>Gets the sanitized process-name display text.</summary>
    public string ProcessNameDisplay { get; private set; }

    /// <summary>Gets the sanitized destination-host display text.</summary>
    public string HostDisplay { get; }

    /// <summary>Gets the sanitized matched-rule display text.</summary>
    public string RuleDisplay { get; }

    /// <summary>Gets the sanitized selected-proxy display text.</summary>
    public string ProxyNameDisplay { get; }

    /// <summary>Gets the culture-formatted uploaded byte count.</summary>
    public string UploadDisplay { get; private set; }

    /// <summary>Gets the culture-formatted downloaded byte count.</summary>
    public string DownloadDisplay { get; private set; }

    /// <summary>Direction and amount announced together for the upload row.</summary>
    public string UploadAccessibleText => $"{_uploadLabel} {UploadDisplay}".TrimStart();

    /// <summary>Direction and amount announced together for the download row.</summary>
    public string DownloadAccessibleText => $"{_downloadLabel} {DownloadDisplay}".TrimStart();

    /// <summary>Refreshes application labels and quantities without replacing this connection or its actions.</summary>
    public void RefreshLocalization(Func<string, string> getString)
    {
        if (string.IsNullOrWhiteSpace(Connection.ProcessName) || StringComparer.Ordinal.Equals(Connection.ProcessName, "unknown"))
        {
            ProcessNameDisplay = getString("Connections.Process.Unknown");
            PropertyChanged?.Invoke(this, new(nameof(ProcessNameDisplay)));
        }
        _uploadLabel = getString("Connections.Upload");
        _downloadLabel = getString("Connections.Download");
        CloseActionDisplay = FormatCloseAction(getString);
        PropertyChanged?.Invoke(this, new(nameof(CloseActionDisplay)));
        UploadDisplay = _formatter.Bytes(Connection.UploadBytes, "N1");
        DownloadDisplay = _formatter.Bytes(Connection.DownloadBytes, "N1");
        PropertyChanged?.Invoke(this, new(nameof(UploadDisplay)));
        PropertyChanged?.Invoke(this, new(nameof(DownloadDisplay)));
        PropertyChanged?.Invoke(this, new(nameof(UploadAccessibleText)));
        PropertyChanged?.Invoke(this, new(nameof(DownloadAccessibleText)));
    }

    /// <summary>Gives screen readers a meaningful row name; the default would be the CLR type name.</summary>
    public override string ToString() => string.Join(", ", new[] { ProcessNameDisplay, HostDisplay, RuleDisplay, ProxyNameDisplay }.Where(part => !string.IsNullOrWhiteSpace(part)));
}
