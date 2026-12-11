// -----------------------------------------------------------------------
//  <copyright file="StudioFaultDefinitionViewModel.cs" company="Excerya">
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Text.Json.Nodes;
using CommunityToolkit.Mvvm.ComponentModel;

namespace SimuKit.Studio.ViewModels;

/// <summary>Editable profile definition for a runtime fault strategy.</summary>
public partial class StudioFaultDefinitionViewModel : ObservableObject
{
    /// <summary>Creates an editable fault using existing portable profile fields.</summary>
    public StudioFaultDefinitionViewModel(string id, string strategyId, bool enabled, string ruleId, string occurrence, string probability, string settingsJson, JsonObject? original = null)
    {
        _id = id;
        _strategyId = strategyId;
        _enabled = enabled;
        _ruleId = ruleId;
        _occurrence = occurrence;
        _probability = probability;
        _settingsJson = settingsJson;
        Original = original is null ? new JsonObject() : (JsonObject)original.DeepClone();
        SourceId = id;
        LoadTypedSettings(settingsJson);
    }

    /// <summary>Original identifier used to preserve fields while the editable identifier changes.</summary>
    public string SourceId { get; }
    /// <summary>Cloned source fault object, including unknown extension fields.</summary>
    public JsonObject Original { get; }
    [ObservableProperty] private string _id;
    [ObservableProperty] private string _strategyId;
    [ObservableProperty] private bool _enabled;
    [ObservableProperty] private string _ruleId;
    [ObservableProperty] private string _occurrence;
    [ObservableProperty] private string _probability;
    [ObservableProperty] private string _settingsJson;
    [ObservableProperty] private int _durationMs;
    [ObservableProperty] private int _offset;
    [ObservableProperty] private int _xor = 1;
    [ObservableProperty] private int _fragmentBytes = 1;
    [ObservableProperty] private string _settingsError = string.Empty;

    private bool _syncingSettings;

    /// <summary>Whether the selected strategy exposes a response delay field.</summary>
    public bool IsDelayStrategy => StrategyId == "fault.delay";
    /// <summary>Whether the selected strategy exposes byte corruption fields.</summary>
    public bool IsCorruptStrategy => StrategyId == "fault.corrupt";
    /// <summary>Whether the selected strategy exposes a fragment size field.</summary>
    public bool IsFragmentStrategy => StrategyId == "fault.fragment";

    partial void OnStrategyIdChanged(string value)
    {
        OnPropertyChanged(nameof(IsDelayStrategy));
        OnPropertyChanged(nameof(IsCorruptStrategy));
        OnPropertyChanged(nameof(IsFragmentStrategy));
    }

    partial void OnSettingsJsonChanged(string value)
    {
        if (!_syncingSettings) LoadTypedSettings(value);
    }

    partial void OnDurationMsChanged(int value) => CommitTypedSetting("durationMs", value, IsDelayStrategy);
    partial void OnOffsetChanged(int value) => CommitTypedSetting("offset", value, IsCorruptStrategy);
    partial void OnXorChanged(int value) => CommitTypedSetting("xor", value, IsCorruptStrategy);
    partial void OnFragmentBytesChanged(int value) => CommitTypedSetting("fragmentBytes", value, IsFragmentStrategy);

    private void LoadTypedSettings(string json)
    {
        try
        {
            JsonObject settings = JsonNode.Parse(json) as JsonObject ?? new JsonObject();
            SettingsError = string.Empty;
            _syncingSettings = true;
            DurationMs = ReadSetting(settings, "durationMs", 0);
            Offset = ReadSetting(settings, "offset", 0);
            Xor = ReadSetting(settings, "xor", 1);
            FragmentBytes = ReadSetting(settings, "fragmentBytes", 1);
        }
        catch (Exception exception) when (exception is System.Text.Json.JsonException or InvalidOperationException or FormatException) { }
        finally { _syncingSettings = false; }
    }

    private void CommitTypedSetting(string name, int value, bool applicable)
    {
        int minimum = name == "fragmentBytes" ? 1 : 0;
        int maximum = name switch { "durationMs" => 86_400_000, "offset" => 1_048_576, "xor" => 255, "fragmentBytes" => 1_048_576, _ => int.MaxValue };
        if (_syncingSettings || !applicable) return;
        if (value < minimum || value > maximum)
        {
            SettingsError = $"{name} must be between {minimum} and {maximum}.";
            return;
        }
        try
        {
            JsonObject settings = JsonNode.Parse(SettingsJson) as JsonObject ?? new JsonObject();
            settings[name] = value;
            _syncingSettings = true;
            SettingsJson = settings.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
            SettingsError = string.Empty;
        }
        catch (Exception exception) when (exception is System.Text.Json.JsonException or InvalidOperationException) { }
        finally { _syncingSettings = false; }
    }

    private static int ReadSetting(JsonObject settings, string name, int fallback)
    {
        try { return settings[name]?.GetValue<int>() ?? fallback; }
        catch (InvalidOperationException) { return fallback; }
    }
}
