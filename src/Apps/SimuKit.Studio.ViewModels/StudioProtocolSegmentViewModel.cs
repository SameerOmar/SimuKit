using CommunityToolkit.Mvvm.ComponentModel;

namespace SimuKit.Studio.ViewModels;

/// <summary>Read-only packet diagram segment projected from a field or checksum range.</summary>
public sealed partial class StudioProtocolSegmentViewModel : ObservableObject
{
    /// <summary>Creates a packet diagram segment.</summary>
    public StudioProtocolSegmentViewModel(string name, string type, int offset, int length, string sourceSummary, bool isChecksum)
    {
        NameValue = name;
        TypeValue = type;
        OffsetValue = offset;
        EncodedLength = length;
        SourceSummary = sourceSummary;
        IsChecksum = isChecksum;
    }

    /// <summary>Segment label in the packet strip.</summary>
    [ObservableProperty] private string _nameValue;
    /// <summary>Segment encoding or checksum algorithm.</summary>
    [ObservableProperty] private string _typeValue;
    /// <summary>Byte offset in the packet.</summary>
    [ObservableProperty] private int _offsetValue;
    /// <summary>Encoded byte width.</summary>
    [ObservableProperty] private int _encodedLength;
    /// <summary>Payload, constant, calculated length, or checksum description.</summary>
    [ObservableProperty] private string _sourceSummary;
    /// <summary>Whether this segment represents checksum bytes.</summary>
    [ObservableProperty] private bool _isChecksum;
}
