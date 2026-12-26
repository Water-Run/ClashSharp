using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace ClashSharp.Service;

/// <summary>Presence and value of one DWORD WinINet setting.</summary>
internal readonly record struct WindowsProxyDwordValue(bool Exists, int Value);

/// <summary>Supported registry storage kind for one WinINet string setting.</summary>
internal enum WindowsProxyStringKind
{
    None,
    String,
    ExpandString,
}

/// <summary>Presence, exact value, and storage kind of one string WinINet setting.</summary>
internal readonly record struct WindowsProxyStringValue(
    bool Exists,
    string? Value,
    WindowsProxyStringKind Kind = WindowsProxyStringKind.String);

/// <summary>Complete WinINet tuple owned and restored by Clash# system-proxy transitions.</summary>
internal sealed record WindowsProxyRegistrySnapshot(
    WindowsProxyDwordValue ProxyEnable,
    WindowsProxyStringValue ProxyServer,
    WindowsProxyStringValue ProxyOverride,
    WindowsProxyStringValue AutoConfigUrl);

/// <summary>Durable phase of one WinINet ownership transition.</summary>
internal enum WindowsProxyMutationPhase
{
    /// <summary>The applied tuple was completely written and finalized.</summary>
    Applied,

    /// <summary>The pending tuple was journaled before its fields were written.</summary>
    Applying,
}

/// <summary>Reads and atomically writes the complete per-user WinINet proxy tuple.</summary>
internal interface IWindowsProxyRegistryStore
{
    WindowsProxyRegistrySnapshot Read();

    void Write(WindowsProxyRegistrySnapshot snapshot);

    void SetManualProxyEnabled(string expectedServer, bool enabled);
}

/// <summary>Durable baseline, prior applied tuple, and optional pending tuple.</summary>
/// <remarks>
/// During <see cref="WindowsProxyMutationPhase.Applying"/>, <see cref="Applied"/> is the exact
/// pre-write tuple and <see cref="PendingApplied"/> is the intended tuple. File presence remains
/// the ownership marker, so either value can safely authorize per-field restoration after a crash.
/// </remarks>
internal sealed record WindowsProxyMutationJournal(
    int SchemaVersion,
    WindowsProxyRegistrySnapshot Baseline,
    WindowsProxyRegistrySnapshot Applied,
    WindowsProxyMutationPhase Phase = WindowsProxyMutationPhase.Applied,
    WindowsProxyRegistrySnapshot? PendingApplied = null)
{
    public const int CurrentSchemaVersion = 2;

    internal const int LegacyAppliedOnlySchemaVersion = 1;

    public void Validate()
    {
        if (SchemaVersion != CurrentSchemaVersion)
        {
            throw new InvalidDataException($"Unsupported Windows proxy journal schema version: {SchemaVersion}.");
        }

        ValidateSnapshot(Baseline);
        ValidateSnapshot(Applied);

        if (!Enum.IsDefined(Phase)
            || Phase == WindowsProxyMutationPhase.Applied && PendingApplied is not null
            || Phase == WindowsProxyMutationPhase.Applying && PendingApplied is null)
        {
            throw new InvalidDataException("Windows proxy journal contains an invalid mutation phase.");
        }

        if (PendingApplied is not null)
        {
            ValidateSnapshot(PendingApplied);
        }
    }

    private static void ValidateSnapshot(WindowsProxyRegistrySnapshot snapshot)
    {
        if (snapshot is null)
        {
            throw new InvalidDataException("Windows proxy journal snapshot is missing.");
        }

        if (!snapshot.ProxyEnable.Exists && snapshot.ProxyEnable.Value != 0
            || snapshot.ProxyServer.Exists != (snapshot.ProxyServer.Value is not null)
            || snapshot.ProxyOverride.Exists != (snapshot.ProxyOverride.Value is not null)
            || snapshot.AutoConfigUrl.Exists != (snapshot.AutoConfigUrl.Value is not null)
            || !HasValidKind(snapshot.ProxyServer)
            || !HasValidKind(snapshot.ProxyOverride)
            || !HasValidKind(snapshot.AutoConfigUrl))
        {
            throw new InvalidDataException("Windows proxy journal contains an invalid string value.");
        }
    }

    private static bool HasValidKind(WindowsProxyStringValue value)
    {
        return value.Exists
            ? value.Kind is WindowsProxyStringKind.String or WindowsProxyStringKind.ExpandString
            : value.Kind == WindowsProxyStringKind.None;
    }
}

/// <summary>Persists the Windows proxy ownership journal separately from diagnostic repair state.</summary>
internal interface IWindowsProxyMutationJournalStore
{
    WindowsProxyMutationJournal? Read();

    void Write(WindowsProxyMutationJournal journal);

    void Clear();
}

/// <summary>Atomic local-file implementation of the Windows proxy ownership journal.</summary>
internal sealed class WindowsProxyMutationJournalFileStore : IWindowsProxyMutationJournalStore
{
    private const int MaximumJournalBytes = 2 * 1024 * 1024;
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true, AllowDuplicateProperties = false };

    private readonly string _journalPath;

    public WindowsProxyMutationJournalFileStore(string journalPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(journalPath);
        _journalPath = Path.GetFullPath(journalPath);
    }

    public WindowsProxyMutationJournal? Read()
    {
        string? content = DurableAtomicFile.ReadRecoveryText(_journalPath, MaximumJournalBytes);
        if (content is null) { return null; }

        try
        {
            WindowsProxyMutationJournal journal = JsonSerializer.Deserialize<WindowsProxyMutationJournal>(
                content,
                JsonOptions) ?? throw new InvalidDataException("Windows proxy journal is empty.");
            if (journal.SchemaVersion == WindowsProxyMutationJournal.LegacyAppliedOnlySchemaVersion)
            {
                journal = journal with { SchemaVersion = WindowsProxyMutationJournal.CurrentSchemaVersion };
            }

            journal.Validate();
            return journal;
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("Windows proxy journal is invalid.", exception);
        }
    }

    public void Write(WindowsProxyMutationJournal journal)
    {
        ArgumentNullException.ThrowIfNull(journal);
        journal.Validate();
        string content = JsonSerializer.Serialize(journal, JsonOptions);
        if (Encoding.UTF8.GetByteCount(content) >= MaximumJournalBytes)
        {
            throw new InvalidDataException("The Windows proxy journal is too large.");
        }
        DurableAtomicFile.WriteText(_journalPath, content);
    }

    public void Clear()
    {
        File.Delete(_journalPath);
    }
}

/// <summary>Production registry implementation for the complete per-user WinINet proxy tuple.</summary>
internal sealed class WindowsProxyRegistryStore(Action notifySettingsChanged) : IWindowsProxyRegistryStore
{
    private const string InternetSettingsKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Internet Settings";
    private const string ProxyEnableValueName = "ProxyEnable";
    private const string ProxyServerValueName = "ProxyServer";
    private const string ProxyOverrideValueName = "ProxyOverride";
    private const string AutoConfigUrlValueName = "AutoConfigURL";

    private readonly Action _notifySettingsChanged = notifySettingsChanged
        ?? throw new ArgumentNullException(nameof(notifySettingsChanged));

    public WindowsProxyRegistrySnapshot Read()
    {
        using RegistryKey key = OpenInternetSettingsKey(writable: false);
        return new WindowsProxyRegistrySnapshot(
            ReadDword(key, ProxyEnableValueName),
            ReadString(key, ProxyServerValueName),
            ReadString(key, ProxyOverrideValueName),
            ReadString(key, AutoConfigUrlValueName));
    }

    public void Write(WindowsProxyRegistrySnapshot snapshot)
    {
        using RegistryKey key = OpenInternetSettingsKey(writable: true);
        WriteDword(key, ProxyEnableValueName, snapshot.ProxyEnable);
        WriteString(key, ProxyServerValueName, snapshot.ProxyServer);
        WriteString(key, ProxyOverrideValueName, snapshot.ProxyOverride);
        WriteString(key, AutoConfigUrlValueName, snapshot.AutoConfigUrl);
        _notifySettingsChanged();
    }

    public void SetManualProxyEnabled(string expectedServer, bool enabled)
    {
        using RegistryKey key = OpenInternetSettingsKey(writable: true);
        WindowsProxyDwordValue flag = ReadDword(key, ProxyEnableValueName);
        if (!flag.Exists || (flag.Value != 0) == enabled
            || !string.Equals(ReadString(key, ProxyServerValueName).Value ?? string.Empty, expectedServer, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The manual proxy changed before the switch could be written.");
        }

        WriteDword(key, ProxyEnableValueName, new WindowsProxyDwordValue(true, enabled ? 1 : 0));
        _notifySettingsChanged();
    }

    private static WindowsProxyDwordValue ReadDword(RegistryKey key, string name)
    {
        object? value = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        return value switch
        {
            null => new WindowsProxyDwordValue(false, 0),
            int number when key.GetValueKind(name) == RegistryValueKind.DWord => new WindowsProxyDwordValue(true, number),
            _ => throw new InvalidDataException($"WinINet value '{name}' is not a DWORD."),
        };
    }

    private static WindowsProxyStringValue ReadString(RegistryKey key, string name)
    {
        object? value = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        return value switch
        {
            null => new WindowsProxyStringValue(false, null, WindowsProxyStringKind.None),
            string text when key.GetValueKind(name) == RegistryValueKind.String =>
                new WindowsProxyStringValue(true, text, WindowsProxyStringKind.String),
            string text when key.GetValueKind(name) == RegistryValueKind.ExpandString =>
                new WindowsProxyStringValue(true, text, WindowsProxyStringKind.ExpandString),
            _ => throw new InvalidDataException($"WinINet value '{name}' is not a string."),
        };
    }

    private static void WriteDword(RegistryKey key, string name, WindowsProxyDwordValue value)
    {
        if (value.Exists)
        {
            key.SetValue(name, value.Value, RegistryValueKind.DWord);
        }
        else
        {
            key.DeleteValue(name, throwOnMissingValue: false);
        }
    }

    private static void WriteString(RegistryKey key, string name, WindowsProxyStringValue value)
    {
        if (value.Exists)
        {
            RegistryValueKind kind = value.Kind switch
            {
                WindowsProxyStringKind.String => RegistryValueKind.String,
                WindowsProxyStringKind.ExpandString => RegistryValueKind.ExpandString,
                _ => throw new InvalidDataException($"WinINet value '{name}' has an invalid string kind."),
            };
            key.SetValue(name, value.Value!, kind);
        }
        else
        {
            key.DeleteValue(name, throwOnMissingValue: false);
        }
    }

    private static RegistryKey OpenInternetSettingsKey(bool writable)
    {
        return Registry.CurrentUser.OpenSubKey(InternetSettingsKeyPath, writable)
            ?? throw new InvalidOperationException("Windows Internet Settings registry key could not be opened.");
    }
}

/// <summary>Shared durable atomic text writer used by Windows ownership journals.</summary>
internal static class DurableAtomicFile
{
    /// <summary>Reads a small, ordinary recovery record. Only native missing-path errors prove absence.</summary>
    internal static string? ReadRecoveryText(string path, int maximumBytes)
    {
        const uint genericRead = 0x80000000;
        const uint openExisting = 3;
        const uint openReparsePoint = 0x00200000;
        const uint anonymousSecurityQos = 0x00100000;
        using SafeFileHandle file = OpenRecoveryRecord(path, genericRead, (uint)(FileShare.Read | FileShare.Delete),
            0, openExisting, openReparsePoint | anonymousSecurityQos, 0);
        if (file.IsInvalid)
        {
            int error = Marshal.GetLastPInvokeError();
            if (error is 2 or 3) { return null; }
            if (error == 5) { throw new UnauthorizedAccessException("The recovery record is inaccessible."); }
            throw new IOException("The recovery record could not be opened.", new System.ComponentModel.Win32Exception(error));
        }

        if ((File.GetAttributes(file) & (FileAttributes.ReparsePoint | FileAttributes.Directory | FileAttributes.Device)) != 0)
        {
            throw new InvalidDataException("Recovery requires an ordinary file.");
        }
        using FileStream stream = new(file, FileAccess.Read);
        if (stream.Length > maximumBytes) { throw new InvalidDataException("The recovery record is too large."); }
        byte[] bytes = new byte[checked((int)stream.Length)];
        stream.ReadExactly(bytes);
        try { return new UTF8Encoding(false, true).GetString(bytes).TrimStart('\uFEFF'); }
        catch (DecoderFallbackException failure) { throw new InvalidDataException("Invalid recovery record encoding.", failure); }
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern SafeFileHandle OpenRecoveryRecord(string path, uint access, uint sharing, nint security,
        uint disposition, uint flags, nint template);

    /// <summary>Writes a file as File.WriteAllText does and flushes it to the disk before returning.</summary>
    /// <remarks>
    /// Callers stage a file and then rename it over committed state. NTFS journals the rename but not file data,
    /// so without the flush a power loss could leave the committed name pointing at bytes that were never written.
    /// </remarks>
    /// <param name="path">File to create or overwrite.</param>
    /// <param name="contents">Text to write.</param>
    /// <param name="encoding">Encoding, including any preamble it declares.</param>
    public static void WriteAllTextDurably(string path, string contents, Encoding encoding)
    {
        ArgumentNullException.ThrowIfNull(contents);
        ArgumentNullException.ThrowIfNull(encoding);
        using FileStream stream = new(path, FileMode.Create, FileAccess.Write, FileShare.None, bufferSize: 64 * 1024);
        stream.Write(encoding.GetPreamble());
        stream.Write(encoding.GetBytes(contents));
        stream.Flush(flushToDisk: true);
    }

    /// <summary>Flushes a file that was written without a flush, such as a File.Copy result, to the disk.</summary>
    /// <param name="path">Existing file to flush.</param>
    public static void FlushToDisk(string path)
    {
        using FileStream stream = new(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
        stream.Flush(flushToDisk: true);
    }

    public static void WriteText(string path, string content)
    {
        string? directory = Path.GetDirectoryName(path);
        if (string.IsNullOrWhiteSpace(directory))
        {
            throw new InvalidOperationException("Journal directory could not be resolved.");
        }

        Directory.CreateDirectory(directory);
        string temporaryPath = Path.Combine(directory, $".{Path.GetFileName(path)}.{Guid.NewGuid():N}.tmp");
        try
        {
            byte[] bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(content + "\n");
            using (FileStream stream = new(
                temporaryPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 4096,
                FileOptions.WriteThrough))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporaryPath, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporaryPath);
        }
    }
}
