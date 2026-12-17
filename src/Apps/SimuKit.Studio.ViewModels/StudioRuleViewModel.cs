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
    public StudioRuleViewModel(string id, int priority, string matcherType, string matcherValue, string responseJson, string? sourceId = null, JsonObject? original = null, string transitionTo = "", bool isEnabled = true)
    {
        _id = id; _priority = priority; _matcherType = matcherType; _matcherValue = matcherValue; _responseJson = responseJson; _transitionTo = transitionTo; _isEnabled = isEnabled; SourceId = sourceId ?? id; Original = original is null ? new JsonObject() : (JsonObject)original.DeepClone();
        try
        {
            JsonObject match = Original["match"] as JsonObject ?? new JsonObject();
            RequestContentType = match["contentType"]?.GetValue<string>() ?? string.Empty;
            LoadMatchValues(RequestHeaders, match["headers"] as JsonObject);
            LoadMatchValues(RequestQuery, match["query"] as JsonObject);
            foreach (JsonObject test in (match["body"] as JsonArray ?? new JsonArray()).OfType<JsonObject>())
                BodyConditions.Add(new(test["jsonPath"]?.GetValue<string>() ?? string.Empty,
                    test["operator"]?.GetValue<string>() ?? "equals", test["value"]?.ToJsonString() ?? "null", test));
            JsonObject response = JsonNode.Parse(responseJson) as JsonObject ?? new JsonObject();
            LoadResponseHeaders(response["headers"] as JsonObject);
            if (response["encoding"] is JsonValue encoding)
            {
                _responseFormat = "binary";
                _responseEncoding = encoding.GetValue<string>();
                _responseValue = response["value"]?.ToString() ?? string.Empty;
                _responseDelayMs = response["delayMs"]?.GetValue<int>() ?? 0;
                _applyFraming = response["applyFraming"]?.GetValue<bool>() ?? true;
            }
            else
            {
                _responseStatusCode = response["statusCode"]?.GetValue<int>() ?? 200;
                _responseContentType = response["contentType"]?.GetValue<string>() ?? "application/json";
                if (response.TryGetPropertyValue("body", out JsonNode? body))
                {
                    if (body is JsonValue bodyValue && bodyValue.TryGetValue(out string? bodyText))
                    {
                        _responseBody = bodyText ?? string.Empty;
                        _responseBodyIsJson = false;
                    }
                    else
                    {
                        _responseBody = body?.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) ?? "null";
                        _responseBodyIsJson = true;
                    }
                }
                _responseDelayMs = response["delayMs"]?.GetValue<int>() ?? 0;
            }
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException) { }
    }

    /// <summary>Identifier of the profile rule whose unedited fields are retained.</summary>
    public string SourceId { get; }
    /// <summary>Cloned source rule, including fields not exposed graphically.</summary>
    public JsonObject Original { get; }

    /// <summary>HTTP header requirements for this request matcher.</summary>
    public ObservableCollection<StudioHttpMatchValueViewModel> RequestHeaders { get; } = [];
    /// <summary>HTTP query requirements for this request matcher.</summary>
    public ObservableCollection<StudioHttpMatchValueViewModel> RequestQuery { get; } = [];
    /// <summary>JSONPath body requirements for this request matcher.</summary>
    public ObservableCollection<StudioHttpBodyConditionViewModel> BodyConditions { get; } = [];
    /// <summary>HTTP headers returned by a JSON response.</summary>
    public ObservableCollection<StudioHttpResponseHeaderViewModel> ResponseHeaders { get; } = [];
    /// <summary>Required HTTP request media type, empty when unrestricted.</summary>
    [ObservableProperty] private string _requestContentType = string.Empty;

    private static void LoadMatchValues(ObservableCollection<StudioHttpMatchValueViewModel> target, JsonObject? source)
    {
        if (source is null) return;
        foreach (KeyValuePair<string, JsonNode?> entry in source)
            target.Add(new(entry.Key, entry.Value is JsonValue value && value.TryGetValue(out string? text) ? text ?? string.Empty : entry.Value?.ToJsonString() ?? "null", entry.Value));
    }

    private void LoadResponseHeaders(JsonObject? source)
    {
        if (source is null) return;
        foreach (KeyValuePair<string, JsonNode?> entry in source)
            ResponseHeaders.Add(new(entry.Key, entry.Value is JsonValue value && value.TryGetValue(out string? text) ? text ?? string.Empty : entry.Value?.ToJsonString() ?? "null", entry.Value));
    }

    /// <summary>Builds a match object from the HTTP graphical fields while retaining unrelated match properties.</summary>
    public void ApplyHttpMatch(JsonObject match)
    {
        ArgumentNullException.ThrowIfNull(match);
        match.Remove("headers");
        if (RequestHeaders.Count > 0)
        {
            JsonObject headers = new();
            foreach (StudioHttpMatchValueViewModel item in RequestHeaders)
            {
                if (string.IsNullOrWhiteSpace(item.Name)) throw new InvalidDataException("HTTP header match names cannot be empty.");
                if (headers.ContainsKey(item.Name)) throw new InvalidDataException($"HTTP header match '{item.Name}' is duplicated.");
                headers[item.Name] = item.GetValueNode();
            }
            match["headers"] = headers;
        }
        match.Remove("query");
        if (RequestQuery.Count > 0)
        {
            JsonObject query = new();
            foreach (StudioHttpMatchValueViewModel item in RequestQuery)
            {
                if (string.IsNullOrWhiteSpace(item.Name)) throw new InvalidDataException("HTTP query match names cannot be empty.");
                if (query.ContainsKey(item.Name)) throw new InvalidDataException($"HTTP query match '{item.Name}' is duplicated.");
                query[item.Name] = item.GetValueNode();
            }
            match["query"] = query;
        }
        if (string.IsNullOrWhiteSpace(RequestContentType)) match.Remove("contentType");
        else match["contentType"] = RequestContentType.Trim();
        match.Remove("body");
        if (BodyConditions.Count > 0)
        {
            JsonArray body = new();
            foreach (StudioHttpBodyConditionViewModel condition in BodyConditions)
            {
                if (!condition.JsonPath.StartsWith("$.", StringComparison.Ordinal)) throw new InvalidDataException("Body conditions require a JSONPath beginning with '$.'.");
                if (condition.Operation is not ("equals" or "notEquals" or "greaterThan" or "lessThan"))
                    throw new InvalidDataException("Select a supported HTTP body comparison operation.");
                JsonObject item = (JsonObject)condition.Original.DeepClone();
                item["jsonPath"] = condition.JsonPath.Trim();
                item["operator"] = condition.Operation;
                item["value"] = JsonNode.Parse(condition.ValueJson);
                body.Add(item);
            }
            match["body"] = body;
        }
    }

    /// <summary>Applies graphical response headers to a JSON response while preserving unrelated response properties.</summary>
    public void ApplyHttpResponseHeaders(JsonObject response)
    {
        ArgumentNullException.ThrowIfNull(response);
        response.Remove("headers");
        if (ResponseHeaders.Count == 0) return;
        JsonObject headers = new();
        foreach (StudioHttpResponseHeaderViewModel item in ResponseHeaders)
        {
            if (string.IsNullOrWhiteSpace(item.Name)) throw new InvalidDataException("Response header names cannot be empty.");
            if (headers.ContainsKey(item.Name)) throw new InvalidDataException($"Response header '{item.Name}' is duplicated.");
            headers[item.Name] = item.GetValueNode();
        }
        response["headers"] = headers;
    }

    /// <summary>Copies editable HTTP fields into a duplicate rule.</summary>
    public void CopyHttpFieldsTo(StudioRuleViewModel target)
    {
        ArgumentNullException.ThrowIfNull(target);
        target.RequestContentType = RequestContentType;
        foreach (StudioHttpMatchValueViewModel item in RequestHeaders) target.RequestHeaders.Add(item.Clone());
        foreach (StudioHttpMatchValueViewModel item in RequestQuery) target.RequestQuery.Add(item.Clone());
        foreach (StudioHttpBodyConditionViewModel item in BodyConditions) target.BodyConditions.Add(item.Clone());
        foreach (StudioHttpResponseHeaderViewModel item in ResponseHeaders) target.ResponseHeaders.Add(item.Clone());
    }

    /// <summary>Stable rule identifier.</summary>
    [ObservableProperty] private string _id;
    /// <summary>Higher priority rules are evaluated first.</summary>
    [ObservableProperty] private int _priority;
    /// <summary>Whether the behavior engine considers this rule during message matching.</summary>
    [ObservableProperty] private bool _isEnabled = true;
    /// <summary>Generic behavior matcher kind (hex, ascii, or http).</summary>
    [ObservableProperty] private string _matcherType;
    /// <summary>Whether the selected matcher supports HTTP route constraints.</summary>
    public bool IsHttpMatcher => MatcherType == "http";
    /// <summary>Matcher-specific value such as text, HEX, HTTP method or path.</summary>
    [ObservableProperty] private string _matcherValue;

    partial void OnMatcherTypeChanged(string value) => OnPropertyChanged(nameof(IsHttpMatcher));
    /// <summary>JSON response declaration, retained in canonical profile form.</summary>
    [ObservableProperty] private string _responseJson;
    /// <summary>HTTP response status code when the rule declares one.</summary>
    public int ResponseStatusCode
    {
        get
        {
            return _responseStatusCode;
        }
        set { if (value is >= 100 and <= 599) { _responseStatusCode = value; OnPropertyChanged(nameof(ResponseStatusCode)); CommitJsonResponse(); } }
    }
    /// <summary>Optional behavior state transition after the rule actions.</summary>
    [ObservableProperty] private string _transitionTo;
    /// <summary>Response representation selected in the graphical builder.</summary>
    [ObservableProperty] private string _responseFormat = "json";
    /// <summary>Whether static JSON response fields are active.</summary>
    public bool IsJsonResponseSelected => ResponseFormat == "json";
    /// <summary>Whether binary response fields are active.</summary>
    public bool IsBinaryResponseSelected => ResponseFormat == "binary";
    /// <summary>HTTP status code for a static JSON response.</summary>
    private int _responseStatusCode = 200;
    /// <summary>Content type for a static JSON response.</summary>
    [ObservableProperty] private string _responseContentType = "application/json";
    /// <summary>Static text body for a JSON response.</summary>
    [ObservableProperty] private string _responseBody = string.Empty;
    /// <summary>Whether the response body editor contains a JSON value rather than a string body.</summary>
    [ObservableProperty] private bool _responseBodyIsJson;
    /// <summary>Whether the current JSON body value parses successfully.</summary>
    public bool IsResponseBodyValid => !ResponseBodyIsJson || IsJsonValue(ResponseBody);
    /// <summary>Whether the JSON body editor contains invalid JSON.</summary>
    public bool HasInvalidResponseBody => !IsResponseBodyValid;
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
    partial void OnResponseDelayMsChanged(int value) => CommitResponse();
    partial void OnResponseContentTypeChanged(string value) => CommitJsonResponse();
    partial void OnResponseBodyChanged(string value)
    {
        OnPropertyChanged(nameof(IsResponseBodyValid));
        OnPropertyChanged(nameof(HasInvalidResponseBody));
        CommitJsonResponse();
    }
    partial void OnResponseBodyIsJsonChanged(bool value)
    {
        OnPropertyChanged(nameof(IsResponseBodyValid));
        OnPropertyChanged(nameof(HasInvalidResponseBody));
        CommitJsonResponse();
    }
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
            else
            {
                _syncingResponse = true;
                ResponseFormat = "json";
                ResponseStatusCode = response["statusCode"]?.GetValue<int>() ?? 200;
                ResponseContentType = response["contentType"]?.GetValue<string>() ?? "application/json";
                if (response.TryGetPropertyValue("body", out JsonNode? body))
                {
                    if (body is JsonValue bodyValue && bodyValue.TryGetValue(out string? bodyText))
                    {
                        ResponseBodyIsJson = false;
                        ResponseBody = bodyText ?? string.Empty;
                    }
                    else
                    {
                        ResponseBodyIsJson = true;
                        ResponseBody = body?.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) ?? "null";
                    }
                }
                ResponseDelayMs = response["delayMs"]?.GetValue<int>() ?? 0;
                _syncingResponse = false;
            }
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException) { }
        finally { _syncingResponse = false; }
    }

    partial void OnResponseFormatChanged(string value)
    {
        OnPropertyChanged(nameof(IsJsonResponseSelected));
        OnPropertyChanged(nameof(IsBinaryResponseSelected));
        if (value == "binary") CommitBinaryResponse();
        else if (value == "json") CommitJsonResponse();
    }

    private void CommitResponse()
    {
        if (ResponseFormat == "binary") CommitBinaryResponse();
        else if (ResponseFormat == "json") CommitJsonResponse();
    }

    private void CommitJsonResponse()
    {
        if (_syncingResponse || ResponseFormat != "json") return;
        try
        {
            JsonObject response = JsonNode.Parse(ResponseJson) as JsonObject ?? new JsonObject();
            response.Remove("encoding"); response.Remove("value"); response.Remove("applyFraming");
            response["statusCode"] = ResponseStatusCode;
            response["contentType"] = ResponseContentType;
            response["body"] = ResponseBodyIsJson ? JsonNode.Parse(ResponseBody) : JsonValue.Create(ResponseBody);
            response["delayMs"] = ResponseDelayMs;
            _syncingResponse = true;
            ResponseJson = response.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException) { }
        finally { _syncingResponse = false; }
    }

    private static bool IsJsonValue(string value)
    {
        try { using JsonDocument _ = JsonDocument.Parse(value); return true; }
        catch (JsonException) { return false; }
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

/// <summary>One editable HTTP header or query name/value match requirement.</summary>
public partial class StudioHttpMatchValueViewModel(string name, string value, JsonNode? originalValue = null) : ObservableObject
{
    private readonly string _initialValue = value;
    private readonly JsonNode? _originalValue = originalValue?.DeepClone();
    [ObservableProperty] private string _name = name;
    [ObservableProperty] private string _value = value;

    /// <summary>Returns the original non-string JSON value unchanged until the user edits the text value.</summary>
    public JsonNode? GetValueNode() => Value == _initialValue && _originalValue is not null ? _originalValue.DeepClone() : JsonValue.Create(Value);
    /// <summary>Copies this entry for a duplicate rule.</summary>
    public StudioHttpMatchValueViewModel Clone() => new(Name, Value, GetValueNode());
}

/// <summary>One JSONPath body condition used by an HTTP request matcher.</summary>
public partial class StudioHttpBodyConditionViewModel(string jsonPath, string operation, string valueJson, JsonObject? original = null) : ObservableObject
{
    /// <summary>Comparison operations supported by the HTTP body matcher.</summary>
    public IReadOnlyList<string> Operations { get; } = ["equals", "notEquals", "greaterThan", "lessThan"];
    private readonly JsonObject _original = original is null ? new JsonObject() : (JsonObject)original.DeepClone();
    /// <summary>Unknown condition properties retained from the source profile.</summary>
    public JsonObject Original => _original;
    [ObservableProperty] private string _jsonPath = jsonPath;
    [ObservableProperty] private string _operation = operation;
    [ObservableProperty] private string _valueJson = valueJson;
    /// <summary>Copies this condition for a duplicate rule.</summary>
    public StudioHttpBodyConditionViewModel Clone() => new(JsonPath, Operation, ValueJson, Original);
}

/// <summary>One editable response header in a JSON HTTP response.</summary>
public partial class StudioHttpResponseHeaderViewModel(string name, string value, JsonNode? originalValue = null) : ObservableObject
{
    private readonly string _initialValue = value;
    private readonly JsonNode? _originalValue = originalValue?.DeepClone();
    [ObservableProperty] private string _name = name;
    [ObservableProperty] private string _value = value;
    /// <summary>Returns the original JSON value until the user edits its display value.</summary>
    public JsonNode? GetValueNode() => Value == _initialValue && _originalValue is not null ? _originalValue.DeepClone() : JsonValue.Create(Value);
    /// <summary>Copies this header for a duplicate rule.</summary>
    public StudioHttpResponseHeaderViewModel Clone() => new(Name, Value, GetValueNode());
}

/// <summary>Graphical representation of one behavior state or variable condition.</summary>
public partial class StudioRuleConditionViewModel : ObservableObject
{
    /// <summary>Condition kinds supported by the generic behavior engine.</summary>
    public IReadOnlyList<string> Kinds { get; } = ["state", "variable"];
    /// <summary>Comparison operations supported by generic variable conditions.</summary>
    public IReadOnlyList<string> Operations { get; } = ["equals", "notEquals", "greaterThan", "lessThan"];
    /// <summary>Whether this condition references a declared behavior state.</summary>
    public bool IsStateCondition => Kind == "state";
    /// <summary>Whether this condition evaluates a variable and uses an operation/value pair.</summary>
    public bool IsVariableCondition => Kind == "variable";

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

    partial void OnKindChanged(string value)
    {
        OnPropertyChanged(nameof(IsStateCondition));
        OnPropertyChanged(nameof(IsVariableCondition));
    }
}

/// <summary>Graphical representation of one generic behavior action.</summary>
public partial class StudioRuleActionViewModel : ObservableObject
{
    private static readonly string[] SupportedActionTypes = ["setVariable", "increment", "setState", "send", "callback", "script", "scheduleEvent"];
    private static readonly string[] SupportedEncodings = ["hex", "ascii", "utf8", "base64"];

    /// <summary>Creates an action row.</summary>
    public StudioRuleActionViewModel(string type, string variable, string valueJson, string target, string expression, JsonObject? original = null)
    {
        _type = type; _variable = variable; _valueJson = valueJson; _target = target; _expression = expression;
        Original = original is null ? new JsonObject() : (JsonObject)original.DeepClone();
        _encoding = Original["encoding"]?.GetValue<string>() ?? "ascii";
        _delayMs = Original["delayMs"]?.GetValue<int>() ?? 0;
    }
    /// <summary>Cloned action data, including unknown extension properties.</summary>
    public JsonObject Original { get; }
    /// <summary>Registered generic behavior action type.</summary>
    [ObservableProperty] private string _type;
    /// <summary>Supported generic actions plus the current extension action, when unknown to this editor.</summary>
    public IReadOnlyList<string> ActionTypes => SupportedActionTypes.Contains(Type, StringComparer.Ordinal)
        ? SupportedActionTypes : [.. SupportedActionTypes, Type];
    /// <summary>Whether this action targets a declared simulator variable.</summary>
    public bool IsVariableAction => Type is "setVariable" or "increment" or "script";
    /// <summary>Whether this action sets the simulator state.</summary>
    public bool IsStateAction => Type == "setState";
    /// <summary>Whether the value remains a free-form JSON editor.</summary>
    public bool IsValueJsonAction => Type is not ("setState" or "script");
    /// <summary>Whether the action sends an encoded response frame.</summary>
    public bool IsSendAction => Type == "send";
    /// <summary>Whether the action exposes its optional target field.</summary>
    public bool IsTargetAction => Type is "callback" or "send" or "scheduleEvent";
    /// <summary>Whether the action does not need an encoding selector.</summary>
    public bool IsNotSendAction => !IsSendAction;
    /// <summary>Whether a callback target editor is relevant for this action.</summary>
    public bool IsCallbackAction => Type == "callback";
    /// <summary>Whether the action uses a bounded script expression.</summary>
    public bool IsScriptAction => Type == "script";
    /// <summary>Whether the action schedules a named behavior event.</summary>
    public bool IsScheduledEventAction => Type == "scheduleEvent";
    /// <summary>Encodings recognized by the generic behavior send action plus a retained existing encoding.</summary>
    public IReadOnlyList<string> ActionEncodings => SupportedEncodings.Contains(Encoding, StringComparer.Ordinal)
        ? SupportedEncodings : [.. SupportedEncodings, Encoding];
    /// <summary>State name encoded in the action's JSON value.</summary>
    public string StateName
    {
        get
        {
            try { return JsonNode.Parse(ValueJson)?.GetValue<string>() ?? string.Empty; }
            catch (Exception exception) when (exception is JsonException or InvalidOperationException) { return string.Empty; }
        }
        set => ValueJson = JsonSerializer.Serialize(value);
    }
    /// <summary>Variable targeted by mutation actions.</summary>
    [ObservableProperty] private string _variable;
    /// <summary>JSON value/body for the selected action.</summary>
    [ObservableProperty] private string _valueJson;
    /// <summary>Allowlisted callback target or outbound send URL.</summary>
    [ObservableProperty] private string _target;
    /// <summary>Expression or script body where supported.</summary>
    [ObservableProperty] private string _expression;
    /// <summary>Encoding used by the send action.</summary>
    [ObservableProperty] private string _encoding = "ascii";
    /// <summary>Delay in milliseconds for a scheduled event.</summary>
    [ObservableProperty] private int _delayMs;

    partial void OnTypeChanged(string value)
    {
        OnPropertyChanged(nameof(ActionTypes));
        OnPropertyChanged(nameof(IsVariableAction));
        OnPropertyChanged(nameof(IsStateAction));
        OnPropertyChanged(nameof(IsValueJsonAction));
        OnPropertyChanged(nameof(IsSendAction));
        OnPropertyChanged(nameof(IsTargetAction));
        OnPropertyChanged(nameof(IsNotSendAction));
        OnPropertyChanged(nameof(IsCallbackAction));
        OnPropertyChanged(nameof(IsScriptAction));
        OnPropertyChanged(nameof(IsScheduledEventAction));
        OnPropertyChanged(nameof(StateName));
    }

    partial void OnValueJsonChanged(string value) => OnPropertyChanged(nameof(StateName));
    partial void OnEncodingChanged(string value) => OnPropertyChanged(nameof(ActionEncodings));
}
