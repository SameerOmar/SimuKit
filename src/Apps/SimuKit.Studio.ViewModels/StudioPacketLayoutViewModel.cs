using CommunityToolkit.Mvvm.ComponentModel;

namespace SimuKit.Studio.ViewModels;

/// <summary>Graphical metadata and field document for one named packet layout.</summary>
public sealed partial class StudioPacketLayoutViewModel : ObservableObject
{
    /// <summary>Supported packet directions.</summary>
    public static IReadOnlyList<string> Directions { get; } = ["request", "response", "both"];

    /// <summary>Creates an editable packet layout from canonical JSON values.</summary>
    public StudioPacketLayoutViewModel(string name, string direction, string discriminatorField,
        string discriminatorValueJson, string fieldsJson, string checksumJson = "", int packetLength = 0)
    {
        _nameValue = name;
        _directionValue = direction;
        _discriminatorFieldValue = discriminatorField;
        _discriminatorValueJsonValue = discriminatorValueJson;
        FieldsJsonValue = fieldsJson;
        ChecksumJsonValue = checksumJson;
        PacketLengthValue = packetLength;
    }

    /// <summary>Notifies the workspace editor about changed metadata.</summary>
    public event EventHandler? Changed;
    /// <summary>Layout name used in decoded payload metadata and explicit preview selection.</summary>
    [ObservableProperty] private string _nameValue;
    /// <summary>Request, response, or bidirectional layout direction.</summary>
    [ObservableProperty] private string _directionValue;
    /// <summary>Payload field used to select this layout.</summary>
    [ObservableProperty] private string _discriminatorFieldValue;
    /// <summary>JSON scalar discriminator value.</summary>
    [ObservableProperty] private string _discriminatorValueJsonValue;
    /// <summary>Canonical JSON for this layout's field array.</summary>
    public string FieldsJsonValue { get; set; } = "[]";
    /// <summary>Existing per-layout checksum JSON, preserved by the graphical editor.</summary>
    public string ChecksumJsonValue { get; set; } = string.Empty;
    /// <summary>Configured packet size required by end-relative field or checksum positions.</summary>
    public int PacketLengthValue { get; set; }

    partial void OnNameValueChanged(string value) => Changed?.Invoke(this, EventArgs.Empty);
    partial void OnDirectionValueChanged(string value) => Changed?.Invoke(this, EventArgs.Empty);
    partial void OnDiscriminatorFieldValueChanged(string value) => Changed?.Invoke(this, EventArgs.Empty);
    partial void OnDiscriminatorValueJsonValueChanged(string value) => Changed?.Invoke(this, EventArgs.Empty);
}
