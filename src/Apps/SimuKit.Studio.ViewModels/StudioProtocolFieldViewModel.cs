using CommunityToolkit.Mvvm.ComponentModel;

namespace SimuKit.Studio.ViewModels;

/// <summary>Editable packet field row used by the Studio protocol designer.</summary>
public sealed partial class StudioProtocolFieldViewModel : ObservableObject
{
    /// <summary>Data types supported by the configurable packet settings schema.</summary>
    public static IReadOnlyList<string> Types { get; } = ["uint8", "int8", "uint16", "int16", "uint32", "int32", "hex", "bytes", "ascii"];
    /// <summary>Byte order choices supported by the packet settings schema.</summary>
    public static IReadOnlyList<string> ByteOrders { get; } = ["bigEndian", "littleEndian"];
    /// <summary>Creates a field row with values loaded from the profile.</summary>
    public StudioProtocolFieldViewModel(string name, int offset, string type, int length, string byteOrder)
    {
        _nameValue = name;
        _offsetValue = offset;
        _typeValue = type;
        _lengthValue = length;
        _byteOrderValue = byteOrder;
    }

    /// <summary>Notifies the owning editor that the field was changed.</summary>
    public event EventHandler? Changed;
    /// <summary>Field identifier used by the packet payload.</summary>
    [ObservableProperty] private string _nameValue;
    /// <summary>Byte offset in the encoded packet.</summary>
    [ObservableProperty] private int _offsetValue;
    /// <summary>Supported packet field encoding identifier.</summary>
    [ObservableProperty] private string _typeValue;
    /// <summary>Field byte length for variable or fixed-length data types.</summary>
    [ObservableProperty] private int _lengthValue;
    /// <summary>Byte order for multi-byte integer values.</summary>
    [ObservableProperty] private string _byteOrderValue;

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
    partial void OnTypeValueChanged(string value)
    {
        if (value is "uint8" or "int8") LengthValue = 1;
        else if (value is "uint16" or "int16") LengthValue = 2;
        else if (value is "uint32" or "int32") LengthValue = 4;
        OnPropertyChanged(nameof(EncodedLength));
        Changed?.Invoke(this, EventArgs.Empty);
    }
    partial void OnLengthValueChanged(int value)
    {
        OnPropertyChanged(nameof(EncodedLength));
        Changed?.Invoke(this, EventArgs.Empty);
    }
    partial void OnByteOrderValueChanged(string value) => Changed?.Invoke(this, EventArgs.Empty);
}
