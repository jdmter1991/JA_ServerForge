using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JA_ServerForge.Configuration;
using JA_ServerForge.GameAdapters;
using JA_ServerForge.Metadata;
using JA_ServerForge.ServerManager;

namespace JA_ServerForge.App.ViewModels;

public enum EditorKind { Toggle, Choice, Number, Text, Secret, ReadOnly }

/// <summary>
/// One setting in a list of settings. The control depends on what the metadata proves: a toggle only for a
/// confirmed or source-derived boolean, a drop-down only for known choices, a number box with limits only when
/// the limits are known. Anything else is a text box.
/// </summary>
public partial class CvarEditorViewModel : ViewModelBase
{
    private readonly ServerInstance _server;
    private readonly Action? _changed;
    private readonly Func<string, string?>? _secretGet;
    private readonly Action<string, string?>? _secretSet;

    public CvarInfo Info { get; }
    public Presence Presence { get; }
    public EditorKind Kind { get; }
    public ObservableCollection<EnumChoice> Choices { get; } = [];

    public CvarEditorViewModel(CvarInfo info, Presence presence, ServerInstance server, Action? changed = null,
        Func<string, string?>? secretGet = null, Action<string, string?>? secretSet = null)
    {
        Info = info; Presence = presence; _server = server; _changed = changed; _secretGet = secretGet; _secretSet = secretSet;
        bool trusted = info.Confidence is Confidence.Confirmed or Confidence.SourceDerived;
        Kind = info.IsReadOnly ? EditorKind.ReadOnly
            : ServerInstance.IsSecret(info.Name) ? EditorKind.Secret
            : info.Type == CvarType.Bool && trusted ? EditorKind.Toggle
            : info.Type == CvarType.Enum && info.Choices is { Count: > 0 } ? EditorKind.Choice
            : info.Type is CvarType.Int or CvarType.Float && info.Min != null && info.Max != null && trusted ? EditorKind.Number
            : EditorKind.Text;
        if (info.Choices != null) foreach (var c in info.Choices) Choices.Add(c);
        _value = CurrentRaw();
    }

    private string? CurrentRaw()
    {
        if (Kind == EditorKind.Secret) return _secretGet?.Invoke(Info.Name);
        return _server.Cvars.TryGetValue(Info.Name, out var v) ? v : null;
    }

    public string Name => Info.Name;
    public string Label => Info.Label;
    public string? Description => Info.Description;
    public string DefaultText => Info.Default is null ? "unknown" : Info.Default.Length == 0 ? "(empty)" : Info.Default;
    public bool IsSet => Kind == EditorKind.Secret ? !string.IsNullOrEmpty(_secretGet?.Invoke(Info.Name)) : _server.Cvars.ContainsKey(Info.Name);
    public string Tooltip
    {
        get
        {
            var lines = new List<string> { Info.Name };
            if (Info.Description != null) lines.Add(Info.Description);
            lines.Add($"Default: {DefaultText}");
            lines.Add($"Type: {Info.Type}" + (Info.Min != null ? $", {Info.Min} to {Info.Max}" : ""));
            if (Info.Flags.Count > 0) lines.Add("Flags: " + string.Join(", ", Info.Flags));
            lines.Add(Info.RestartRequirement);
            lines.Add("Source: " + ConfidenceText);
            foreach (var s in Info.Sources.Take(4)) lines.Add("  " + s);
            if (Info.Notes != null) lines.Add(Info.Notes);
            lines.Add(PresenceText);
            return string.Join("\n", lines);
        }
    }

    public string ConfidenceText => Info.Confidence switch
    {
        Confidence.Confirmed => "checked by hand against the source",
        Confidence.SourceDerived => "read from the game's source code",
        Confidence.Runtime => "reported by the running game",
        Confidence.Imported => "found in an imported cfg",
        Confidence.UserDefined => "added by you",
        _ => "unverified",
    };

    public string ConfidenceBadge => Info.Confidence switch
    {
        Confidence.Confirmed => "verified",
        Confidence.SourceDerived => "source",
        Confidence.Runtime => "runtime",
        Confidence.Imported => "imported",
        Confidence.UserDefined => "custom",
        _ => "unverified",
    };

    public string PresenceText => Presence switch
    {
        Presence.InBuildRuntime => "This build has it (from its own cvar list).",
        Presence.InBuildBinary => "This build has it (its name is in the build's files).",
        Presence.NotInBuild => "This build doesn't have it.",
        _ => "Not checked against this build.",
    };

    public bool IsToggle => Kind == EditorKind.Toggle;
    public bool IsChoice => Kind == EditorKind.Choice;
    public bool IsNumber => Kind == EditorKind.Number;
    public bool IsText => Kind == EditorKind.Text;
    public bool IsSecret => Kind == EditorKind.Secret;
    public bool IsReadOnly => Kind == EditorKind.ReadOnly;
    public bool HasDescription => !string.IsNullOrWhiteSpace(Info.Description);
    public bool NeedsRestart => Info.IsLatched || Info.IsInit;
    public string RestartBadge => Info.IsInit ? "start-up only" : Info.IsLatched ? "map change" : "";
    public bool IsUnverified => Info.Confidence == Confidence.Unverified || Presence == Presence.Unknown;
    public bool IsNicJK => Info.Tags.Contains("nicjk");

    private string? _value;
    /// <summary>The text value. Setting it stores the value on the server (or in the secret store).</summary>
    public string? Value
    {
        get => _value;
        set
        {
            if (_value == value) return;
            string? err = value == null ? null : CfgSyntax.ValidateValue(value, Info.InInfoString);
            Error = err;
            if (err != null) { OnPropertyChanged(); return; }
            _value = value;
            if (Kind == EditorKind.Secret) _secretSet?.Invoke(Info.Name, value);
            else if (value == null) _server.Cvars.Remove(Info.Name);
            else _server.Cvars[Info.Name] = value;
            if (IsNicJK && Name == "g_expandedMelee" && BoolValue)
                _server.Cvars["g_debugMelee"] = "1";
            if (Name == "g_debugMelee" && !BoolValue && _server.Cvars.GetValueOrDefault("g_expandedMelee") == "1")
                _server.Cvars["g_expandedMelee"] = "0";
            NotifyValueChanged();
            _changed?.Invoke();
        }
    }

    // One setting can have editors on multiple sections of the same page.
    public void SyncValue()
    {
        if (Kind == EditorKind.Secret || CurrentRaw() == _value) return;
        _value = CurrentRaw();
        NotifyValueChanged();
    }

    private void NotifyValueChanged()
    {
        OnPropertyChanged(nameof(Value));
        OnPropertyChanged(nameof(IsSet));
        OnPropertyChanged(nameof(BoolValue));
        OnPropertyChanged(nameof(NumberValue));
        OnPropertyChanged(nameof(SelectedChoice));
        OnPropertyChanged(nameof(Display));
        OnPropertyChanged(nameof(TextValue));
    }

    /// <summary>What the game will use: the value set here, or the default.</summary>
    public string? Effective => _value ?? Info.Default;
    public string Display => _value ?? "";

    /// <summary>For text boxes: an empty box means "not set" (the game's default).</summary>
    public string TextValue
    {
        get => _value ?? "";
        set => Value = string.IsNullOrEmpty(value) ? null : value;
    }
    public string Watermark => Info.Default is { Length: > 0 } d ? $"default: {d}" : "not set";

    [ObservableProperty] private string? _error;
    /// <summary>An informational note shown under the control (not an error).</summary>
    [ObservableProperty] private string? _note;

    public bool BoolValue
    {
        get => Effective is string e && e != "0" && e.Length > 0;
        set => Value = value ? "1" : "0";
    }

    public decimal? NumberValue
    {
        get => decimal.TryParse(Effective, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null;
        set => Value = value?.ToString(Info.Type == CvarType.Int ? "0" : "0.####", CultureInfo.InvariantCulture);
    }
    public decimal Minimum => (decimal)(Info.Min ?? -1e9);
    public decimal Maximum => (decimal)(Info.Max ?? 1e9);
    public decimal Increment => Info.Type == CvarType.Int ? 1 : 0.1m;

    public EnumChoice? SelectedChoice
    {
        get => Choices.FirstOrDefault(c => c.Value == Effective);
        set { if (value != null) Value = value.Value; }
    }

    [RelayCommand]
    private void Reset()
    {
        Value = null;
        Error = null;
    }
}

public sealed class CvarGroupViewModel(string title, IEnumerable<CvarEditorViewModel> items)
{
    public string Title { get; } = title;
    public List<CvarEditorViewModel> Items { get; } = items.ToList();
    public int Count => Items.Count;
}
