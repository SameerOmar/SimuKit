using CommunityToolkit.Mvvm.ComponentModel;

namespace SimuKit.Studio.ViewModels;

/// <summary>Editable control-byte or delegated data-frame definition for the composite framing designer.</summary>
public sealed partial class StudioCompositeFrameDefinitionViewModel : ObservableObject
{
    /// <summary>Supported composite definition kinds.</summary>
    public static IReadOnlyList<string> Types { get; } = ["control", "frame"];
    /// <summary>Supported length-prefix widths for graphical child settings.</summary>
    public static IReadOnlyList<int> LengthFieldWidths { get; } = [1, 2, 4];
    /// <summary>Supported byte orders for graphical child settings.</summary>
    public static IReadOnlyList<string> ByteOrders { get; } = ["bigEndian", "littleEndian"];
    /// <summary>Creates a composite frame definition editor row.</summary>
    public StudioCompositeFrameDefinitionViewModel(string name = "frame", string type = "frame", int priority = 0,
        string bytesHex = "", string adapterId = "framing.length-prefix", string settingsJson = "{}",
        string startMarkerHex = "", string endMarkerHex = "", int maximumFrameSize = 1024 * 1024)
    {
        _nameValue = name;
        _typeValue = type;
        _priorityValue = priority;
        _bytesHexValue = bytesHex;
        _adapterIdValue = adapterId;
        _settingsJsonValue = settingsJson;
        _startMarkerHexValue = startMarkerHex;
        _endMarkerHexValue = endMarkerHex;
        _maximumFrameSizeValue = maximumFrameSize;
        _childMaximumFrameSizeValue = maximumFrameSize;
        try
        {
            using System.Text.Json.JsonDocument document = System.Text.Json.JsonDocument.Parse(settingsJson);
            System.Text.Json.JsonElement settings = document.RootElement;
            if (settings.TryGetProperty("lengthFieldWidth", out System.Text.Json.JsonElement width) && width.TryGetInt32(out int parsedWidth)) _lengthFieldWidthValue = parsedWidth;
            if (settings.TryGetProperty("byteOrder", out System.Text.Json.JsonElement order) && order.ValueKind == System.Text.Json.JsonValueKind.String) _lengthByteOrderValue = order.GetString()!;
            if (settings.TryGetProperty("lengthIncludesPrefix", out System.Text.Json.JsonElement inclusive) && inclusive.ValueKind is System.Text.Json.JsonValueKind.True or System.Text.Json.JsonValueKind.False) _lengthIncludesPrefixValue = inclusive.GetBoolean();
            if (settings.TryGetProperty("maximumFrameSize", out System.Text.Json.JsonElement max) && max.TryGetInt32(out int parsedMax)) _childMaximumFrameSizeValue = parsedMax;
            if (settings.TryGetProperty("startByte", out System.Text.Json.JsonElement start) && start.ValueKind == System.Text.Json.JsonValueKind.String) _delimiterStartByteValue = start.GetString()!;
            if (settings.TryGetProperty("endByte", out System.Text.Json.JsonElement end) && end.ValueKind == System.Text.Json.JsonValueKind.String) _delimiterEndByteValue = end.GetString()!;
            if (settings.TryGetProperty("escapeByte", out System.Text.Json.JsonElement escape) && escape.ValueKind == System.Text.Json.JsonValueKind.String) _delimiterEscapeByteValue = escape.GetString()!;
            if (settings.TryGetProperty("escapeXor", out System.Text.Json.JsonElement xor) && xor.TryGetInt32(out int parsedXor)) _delimiterEscapeXorValue = parsedXor;
            if (settings.TryGetProperty("frameLength", out System.Text.Json.JsonElement fixedLength) && fixedLength.TryGetInt32(out int parsedFixedLength)) _fixedFrameLengthValue = parsedFixedLength;
            if (settings.TryGetProperty("startBytes", out System.Text.Json.JsonElement multiStart) && multiStart.ValueKind == System.Text.Json.JsonValueKind.String) _delimiterStartByteValue = multiStart.GetString()!;
            if (settings.TryGetProperty("endBytes", out System.Text.Json.JsonElement multiEnd) && multiEnd.ValueKind == System.Text.Json.JsonValueKind.String) _delimiterEndByteValue = multiEnd.GetString()!;
        }
        catch (System.Text.Json.JsonException) { }
    }
    /// <summary>Notifies the owning composite editor about a changed property.</summary>
    public event EventHandler? Changed;
    /// <summary>Unique definition name.</summary>
    [ObservableProperty] private string _nameValue;
    /// <summary>Control or delegated frame kind.</summary>
    [ObservableProperty] private string _typeValue;
    /// <summary>Higher priority definitions are checked first.</summary>
    [ObservableProperty] private int _priorityValue;
    /// <summary>Control bytes in hexadecimal.</summary>
    [ObservableProperty] private string _bytesHexValue;
    /// <summary>Registered child framing adapter identifier.</summary>
    [ObservableProperty] private string _adapterIdValue;
    /// <summary>Settings JSON passed to the selected child framing adapter.</summary>
    [ObservableProperty] private string _settingsJsonValue;
    /// <summary>Optional start marker in hexadecimal.</summary>
    [ObservableProperty] private string _startMarkerHexValue;
    /// <summary>Optional end marker in hexadecimal.</summary>
    [ObservableProperty] private string _endMarkerHexValue;
    /// <summary>Maximum bytes accepted by the child frame definition.</summary>
    [ObservableProperty] private int _maximumFrameSizeValue;
    /// <summary>Length-prefix child adapter selector.</summary>
    public bool IsLengthPrefixAdapter => !IsControl && AdapterIdValue == "framing.length-prefix";
    /// <summary>Whether this definition uses the built-in escaped delimiter child.</summary>
    public bool IsEscapedDelimiterAdapter => !IsControl && AdapterIdValue == "framing.escaped-delimiter";
    /// <summary>Whether this definition uses the built-in fixed-length child.</summary>
    public bool IsFixedLengthAdapter => !IsControl && AdapterIdValue == "framing.fixed";
    /// <summary>Whether this definition uses the built-in delimiter child.</summary>
    public bool IsDelimiterAdapter => !IsControl && AdapterIdValue == "framing.delimiter";
    /// <summary>Whether a delegated adapter uses the advanced JSON settings editor.</summary>
    public bool IsAdvancedChildSettings => !IsControl && !IsLengthPrefixAdapter && !IsEscapedDelimiterAdapter && !IsFixedLengthAdapter && !IsDelimiterAdapter;
    /// <summary>Length field width for the built-in length-prefix child.</summary>
    [ObservableProperty] private int _lengthFieldWidthValue = 1;
    /// <summary>Length field byte order for the built-in child.</summary>
    [ObservableProperty] private string _lengthByteOrderValue = "bigEndian";
    /// <summary>Whether the length prefix counts its own bytes.</summary>
    [ObservableProperty] private bool _lengthIncludesPrefixValue;
    /// <summary>Maximum payload accepted by the length-prefix child.</summary>
    [ObservableProperty] private int _childMaximumFrameSizeValue = 1024 * 1024;
    /// <summary>Escaped-delimiter start byte in hexadecimal.</summary>
    [ObservableProperty] private string _delimiterStartByteValue = "02";
    /// <summary>Escaped-delimiter end byte in hexadecimal.</summary>
    [ObservableProperty] private string _delimiterEndByteValue = "03";
    /// <summary>Escaped-delimiter escape byte in hexadecimal.</summary>
    [ObservableProperty] private string _delimiterEscapeByteValue = "10";
    /// <summary>XOR mask applied after an escape byte.</summary>
    [ObservableProperty] private int _delimiterEscapeXorValue = 32;
    /// <summary>Exact fixed frame size for a fixed-length child.</summary>
    [ObservableProperty] private int _fixedFrameLengthValue = 8;
    /// <summary>Whether this row defines a standalone control byte sequence.</summary>
    public bool IsControl => TypeValue == "control";
    partial void OnNameValueChanged(string value) => Changed?.Invoke(this, EventArgs.Empty);
    partial void OnTypeValueChanged(string value) { OnPropertyChanged(nameof(IsControl)); OnPropertyChanged(nameof(IsLengthPrefixAdapter)); OnPropertyChanged(nameof(IsEscapedDelimiterAdapter)); OnPropertyChanged(nameof(IsFixedLengthAdapter)); OnPropertyChanged(nameof(IsDelimiterAdapter)); OnPropertyChanged(nameof(IsAdvancedChildSettings)); Changed?.Invoke(this, EventArgs.Empty); }
    partial void OnPriorityValueChanged(int value) => Changed?.Invoke(this, EventArgs.Empty);
    partial void OnBytesHexValueChanged(string value) => Changed?.Invoke(this, EventArgs.Empty);
    partial void OnAdapterIdValueChanged(string value) { OnPropertyChanged(nameof(IsLengthPrefixAdapter)); OnPropertyChanged(nameof(IsEscapedDelimiterAdapter)); OnPropertyChanged(nameof(IsFixedLengthAdapter)); OnPropertyChanged(nameof(IsDelimiterAdapter)); OnPropertyChanged(nameof(IsAdvancedChildSettings)); Changed?.Invoke(this, EventArgs.Empty); }
    partial void OnSettingsJsonValueChanged(string value) => Changed?.Invoke(this, EventArgs.Empty);
    partial void OnStartMarkerHexValueChanged(string value) => Changed?.Invoke(this, EventArgs.Empty);
    partial void OnEndMarkerHexValueChanged(string value) => Changed?.Invoke(this, EventArgs.Empty);
    partial void OnMaximumFrameSizeValueChanged(int value) => Changed?.Invoke(this, EventArgs.Empty);
    partial void OnLengthFieldWidthValueChanged(int value) => Changed?.Invoke(this, EventArgs.Empty);
    partial void OnLengthByteOrderValueChanged(string value) => Changed?.Invoke(this, EventArgs.Empty);
    partial void OnLengthIncludesPrefixValueChanged(bool value) => Changed?.Invoke(this, EventArgs.Empty);
    partial void OnChildMaximumFrameSizeValueChanged(int value) => Changed?.Invoke(this, EventArgs.Empty);
    partial void OnDelimiterStartByteValueChanged(string value) => Changed?.Invoke(this, EventArgs.Empty);
    partial void OnDelimiterEndByteValueChanged(string value) => Changed?.Invoke(this, EventArgs.Empty);
    partial void OnDelimiterEscapeByteValueChanged(string value) => Changed?.Invoke(this, EventArgs.Empty);
    partial void OnDelimiterEscapeXorValueChanged(int value) => Changed?.Invoke(this, EventArgs.Empty);
    partial void OnFixedFrameLengthValueChanged(int value) => Changed?.Invoke(this, EventArgs.Empty);
}
