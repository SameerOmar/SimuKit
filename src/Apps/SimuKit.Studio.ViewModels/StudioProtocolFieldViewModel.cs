using CommunityToolkit.Mvvm.ComponentModel;

namespace SimuKit.Studio.ViewModels;

/// <summary>Editable packet field row used by the Studio protocol designer.</summary>
public sealed partial class StudioProtocolFieldViewModel : ObservableObject
{
    /// <summary>Data types supported by the configurable packet settings schema.</summary>
    public static IReadOnlyList<string> Types { get; } = ["uint8", "int8", "uint16", "int16", "uint32", "int32", "hex", "bytes", "ascii"];
    /// <summary>Byte order choices supported by the packet settings schema.</summary>
    public static IReadOnlyList<string> ByteOrders { get; } = ["bigEndian", "littleEndian"];
    /// <summary>Offset calculation modes supported by the configurable packet codec.</summary>
    public static IReadOnlyList<string> OffsetModes { get; } = ["absolute", "sequential", "relative", "endRelative"];
    /// <summary>Fixed-width or payload-sized modes for byte-oriented fields.</summary>
    public static IReadOnlyList<string> LengthModes { get; } = ["fixed", "payload"];
    /// <summary>Field source modes supported by the packet settings schema.</summary>
    public static IReadOnlyList<string> Sources { get; } = ["payload", "constant", "length"];
    /// <summary>Creates a field row with values loaded from the profile.</summary>
    public StudioProtocolFieldViewModel(string name, int offset, string type, int length, string byteOrder,
        string source = "payload", string constantValueText = "0", string lengthOf = "", string offsetMode = "absolute", string relativeTo = "", string lengthMode = "fixed")
    {
        _nameValue = name;
        _offsetValue = offset;
        _typeValue = type;
        _lengthValue = length;
        _byteOrderValue = byteOrder;
        _sourceValue = source;
        _constantValueText = constantValueText;
        _lengthOfValue = lengthOf;
        _offsetModeValue = offsetMode;
        _relativeToValue = relativeTo;
        _lengthModeValue = lengthMode;
    }

    /// <summary>Notifies the owning editor that the field was changed.</summary>
    public event EventHandler? Changed;
    /// <summary>Field identifier used by the packet payload.</summary>
    [ObservableProperty] private string _nameValue;
    /// <summary>Byte offset in the encoded packet.</summary>
    [ObservableProperty] private int _offsetValue;
    /// <summary>How the field's byte offset is resolved.</summary>
    [ObservableProperty] private string _offsetModeValue;
    /// <summary>Earlier field used as the base for relative offsets.</summary>
    [ObservableProperty] private string _relativeToValue;
    /// <summary>Supported packet field encoding identifier.</summary>
    [ObservableProperty] private string _typeValue;
    /// <summary>Field byte length for variable or fixed-length data types.</summary>
    [ObservableProperty] private int _lengthValue;
    /// <summary>Whether byte-oriented field width is fixed or derived from the payload value.</summary>
    [ObservableProperty] private string _lengthModeValue;
    /// <summary>Byte order for multi-byte integer values.</summary>
    [ObservableProperty] private string _byteOrderValue;
    /// <summary>Source mode: payload, constant, or calculated length.</summary>
    [ObservableProperty] private string _sourceValue;
    /// <summary>Graphical constant value as a scalar string or numeric literal.</summary>
    [ObservableProperty] private string _constantValueText;
    /// <summary>Packet field whose encoded byte length is written by a length source.</summary>
    [ObservableProperty] private string _lengthOfValue;
    /// <summary>Whether constant value controls should be visible.</summary>
    public bool IsConstantSource => StringComparer.Ordinal.Equals(SourceValue, "constant");
    /// <summary>Whether calculated length target controls should be visible.</summary>
    public bool IsLengthSource => StringComparer.Ordinal.Equals(SourceValue, "length");
    /// <summary>Whether a relative anchor field must be selected.</summary>
    public bool IsRelativeOffset => StringComparer.Ordinal.Equals(OffsetModeValue, "relative");
    /// <summary>Whether an explicit offset value is a distance from packet end.</summary>
    public bool IsEndRelativeOffset => StringComparer.Ordinal.Equals(OffsetModeValue, "endRelative");
    /// <summary>Whether payload sizing can be selected for this field's type.</summary>
    public bool SupportsPayloadLength => TypeValue is "hex" or "ascii" or "bytes";
    /// <summary>Whether this mode accepts an editable numeric offset or distance.</summary>
    public bool HasExplicitOffset => !StringComparer.Ordinal.Equals(OffsetModeValue, "sequential");
    /// <summary>Compact field source/value description for the graphical packet table.</summary>
    public string SourceSummary => SourceValue switch
    {
        "constant" => $"Constant: {ConstantValueText}",
        "length" => $"Length of {LengthOfValue}",
        _ => "Payload"
    };

    /// <summary>Number of bytes occupied by the field according to its selected data type.</summary>
    public int EncodedLength => TypeValue switch
    {
        "uint16" or "int16" => 2,
        "uint32" or "int32" => 4,
        "uint8" or "int8" => 1,
        _ => LengthValue
    };

    partial void OnNameValueChanged(string value) => Changed?.Invoke(this, EventArgs.Empty);
    partial void OnOffsetValueChanged(int value) => Changed?.Invoke(this, EventArgs.Empty);
    partial void OnOffsetModeValueChanged(string value)
    {
        OnPropertyChanged(nameof(IsRelativeOffset));
        OnPropertyChanged(nameof(IsEndRelativeOffset));
        OnPropertyChanged(nameof(HasExplicitOffset));
        Changed?.Invoke(this, EventArgs.Empty);
    }
    partial void OnRelativeToValueChanged(string value) => Changed?.Invoke(this, EventArgs.Empty);
    partial void OnTypeValueChanged(string value)
    {
        if (value is "uint8" or "int8") LengthValue = 1;
        else if (value is "uint16" or "int16") LengthValue = 2;
        else if (value is "uint32" or "int32") LengthValue = 4;
        OnPropertyChanged(nameof(EncodedLength));
        OnPropertyChanged(nameof(SupportsPayloadLength));
        Changed?.Invoke(this, EventArgs.Empty);
    }
    partial void OnLengthValueChanged(int value)
    {
        OnPropertyChanged(nameof(EncodedLength));
        Changed?.Invoke(this, EventArgs.Empty);
    }
    partial void OnLengthModeValueChanged(string value) => Changed?.Invoke(this, EventArgs.Empty);
    partial void OnByteOrderValueChanged(string value) => Changed?.Invoke(this, EventArgs.Empty);
    partial void OnSourceValueChanged(string value)
    {
        OnPropertyChanged(nameof(IsConstantSource));
        OnPropertyChanged(nameof(IsLengthSource));
        OnPropertyChanged(nameof(SourceSummary));
        Changed?.Invoke(this, EventArgs.Empty);
    }
    partial void OnConstantValueTextChanged(string value)
    {
        OnPropertyChanged(nameof(SourceSummary));
        Changed?.Invoke(this, EventArgs.Empty);
    }
    partial void OnLengthOfValueChanged(string value)
    {
        OnPropertyChanged(nameof(SourceSummary));
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
