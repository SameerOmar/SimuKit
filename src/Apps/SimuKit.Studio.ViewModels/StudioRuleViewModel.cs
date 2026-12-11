// -----------------------------------------------------------------------
//  <copyright file="StudioRuleViewModel.cs" company="Excerya">
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using CommunityToolkit.Mvvm.ComponentModel;
using System.Collections.ObjectModel;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SimuKit.Studio.ViewModels;

/// <summary>A graphical editable view of one generic behavior rule.</summary>
public partial class StudioRuleViewModel : ObservableObject
{
    /// <summary>Creates a rule editor row.</summary>
    public StudioRuleViewModel(string id, int priority, string matcherType, string matcherValue, string responseJson, string? sourceId = null, JsonObject? original = null, string transitionTo = "")
    {
        _id = id; _priority = priority; _matcherType = matcherType; _matcherValue = matcherValue; _responseJson = responseJson; _transitionTo = transitionTo; SourceId = sourceId ?? id; Original = original is null ? new JsonObject() : (JsonObject)original.DeepClone();
        try
        {
            JsonObject response = JsonNode.Parse(responseJson) as JsonObject ?? new JsonObject();
            if (response["encoding"] is JsonValue encoding)
            {
                _responseFormat = "binary";
                _responseEncoding = encoding.GetValue<string>();
                _responseValue = response["value"]?.ToString() ?? string.Empty;
                _responseDelayMs = response["delayMs"]?.GetValue<int>() ?? 0;
                _applyFraming = response["applyFraming"]?.GetValue<bool>() ?? true;
            }
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException) { }
    }

    /// <summary>Identifier of the profile rule whose unedited fields are retained.</summary>
    public string SourceId { get; }
    /// <summary>Cloned source rule, including fields not exposed graphically.</summary>
    public JsonObject Original { get; }

    /// <summary>Stable rule identifier.</summary>
    [ObservableProperty] private string _id;
    /// <summary>Higher priority rules are evaluated first.</summary>
    [ObservableProperty] private int _priority;
    /// <summary>Generic behavior matcher kind (hex, ascii, or http).</summary>
    [ObservableProperty] private string _matcherType;
    /// <summary>Matcher-specific value such as text, HEX, HTTP method or path.</summary>
    [ObservableProperty] private string _matcherValue;
    /// <summary>JSON response declaration, retained in canonical profile form.</summary>
    [ObservableProperty] private string _responseJson;
    /// <summary>HTTP response status code when the rule declares one.</summary>
    public string ResponseStatusCode
    {
        get
        {
            try
            {
                using JsonDocument response = JsonDocument.Parse(ResponseJson);
                return response.RootElement.TryGetProperty("statusCode", out JsonElement value) && value.TryGetInt32(out int code)
                    ? code.ToString(System.Globalization.CultureInfo.InvariantCulture) : "—";
            }
            catch (JsonException) { return "Invalid"; }
        }
    }
    /// <summary>Optional behavior state transition after the rule actions.</summary>
    [ObservableProperty] private string _transitionTo;
    /// <summary>Response representation selected in the graphical builder.</summary>
    [ObservableProperty] private string _responseFormat = "json";
    /// <summary>Binary response encoding supported by the behavior engine.</summary>
    [ObservableProperty] private string _responseEncoding = "hex";
    /// <summary>Response body or binary bytes, including supported dynamic placeholders.</summary>
    [ObservableProperty] private string _responseValue = string.Empty;
    /// <summary>Optional runtime response delay in milliseconds.</summary>
    [ObservableProperty] private int _responseDelayMs;
    /// <summary>Whether the simulation framing adapter wraps this response.</summary>
    [ObservableProperty] private bool _applyFraming = true;

    private bool _syncingResponse;

    partial void OnResponseEncodingChanged(string value) => CommitBinaryResponse();
    partial void OnResponseValueChanged(string value) => CommitBinaryResponse();
    partial void OnResponseDelayMsChanged(int value) => CommitBinaryResponse();
    partial void OnApplyFramingChanged(bool value) => CommitBinaryResponse();
    partial void OnResponseJsonChanged(string value)
    {
        OnPropertyChanged(nameof(ResponseStatusCode));
        if (_syncingResponse) return;
        try
        {
            JsonObject response = JsonNode.Parse(value) as JsonObject ?? throw new JsonException("Response must be a JSON object.");
            if (response["encoding"] is JsonValue encoding)
            {
                _syncingResponse = true;
                ResponseFormat = "binary";
                ResponseEncoding = encoding.GetValue<string>();
                ResponseValue = response["value"]?.ToString() ?? string.Empty;
                ResponseDelayMs = response["delayMs"]?.GetValue<int>() ?? 0;
                ApplyFraming = response["applyFraming"]?.GetValue<bool>() ?? true;
                _syncingResponse = false;
            }
            else ResponseFormat = "json";
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException) { }
        finally { _syncingResponse = false; }
    }

    partial void OnResponseFormatChanged(string value)
    {
        if (value == "binary") CommitBinaryResponse();
    }

    private void CommitBinaryResponse()
    {
        if (_syncingResponse || ResponseFormat != "binary") return;
        try
        {
            JsonObject response = JsonNode.Parse(ResponseJson) as JsonObject ?? new JsonObject();
            response.Remove("statusCode"); response.Remove("headers"); response.Remove("contentType"); response.Remove("body");
            response["encoding"] = ResponseEncoding;
            response["value"] = ResponseValue;
            response["delayMs"] = ResponseDelayMs;
            response["applyFraming"] = ApplyFraming;
            _syncingResponse = true;
            ResponseJson = response.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException) { }
        finally { _syncingResponse = false; }
    }

    /// <summary>State or variable conditions that must all match.</summary>
    public ObservableCollection<StudioRuleConditionViewModel> Conditions { get; } = [];
    /// <summary>Ordered actions executed when the rule matches.</summary>
    public ObservableCollection<StudioRuleActionViewModel> Actions { get; } = [];
}

/// <summary>Graphical representation of one behavior state or variable condition.</summary>
public partial class StudioRuleConditionViewModel : ObservableObject
{
    /// <summary>Creates a condition row.</summary>
    public StudioRuleConditionViewModel(string kind, string name, string operation, string valueJson, JsonObject? original = null) { _kind = kind; _name = name; _operation = operation; _valueJson = valueJson; Original = original is null ? new JsonObject() : (JsonObject)original.DeepClone(); }
    /// <summary>Cloned condition data, including unknown extension properties.</summary>
    public JsonObject Original { get; }
    /// <summary>Condition kind: state or variable.</summary>
    [ObservableProperty] private string _kind;
    /// <summary>State name or variable name.</summary>
    [ObservableProperty] private string _name;
    /// <summary>Variable comparison operation.</summary>
    [ObservableProperty] private string _operation;
    /// <summary>Expected JSON value for variable conditions.</summary>
    [ObservableProperty] private string _valueJson;
}

/// <summary>Graphical representation of one generic behavior action.</summary>
public partial class StudioRuleActionViewModel : ObservableObject
{
    /// <summary>Creates an action row.</summary>
    public StudioRuleActionViewModel(string type, string variable, string valueJson, string target, string expression, JsonObject? original = null) { _type = type; _variable = variable; _valueJson = valueJson; _target = target; _expression = expression; Original = original is null ? new JsonObject() : (JsonObject)original.DeepClone(); }
    /// <summary>Cloned action data, including unknown extension properties.</summary>
    public JsonObject Original { get; }
    /// <summary>Registered generic behavior action type.</summary>
    [ObservableProperty] private string _type;
    /// <summary>Variable targeted by mutation actions.</summary>
    [ObservableProperty] private string _variable;
    /// <summary>JSON value/body for the selected action.</summary>
    [ObservableProperty] private string _valueJson;
    /// <summary>Allowlisted callback target or outbound send URL.</summary>
    [ObservableProperty] private string _target;
    /// <summary>Expression or script body where supported.</summary>
    [ObservableProperty] private string _expression;
}
