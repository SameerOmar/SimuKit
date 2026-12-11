using SimuKit.Defaults;
using SimuKit.Studio.Core;
using Xunit;

namespace SimuKit.Studio.Tests;

/// <summary>Verifies sample previews use the registered protocol adapter implementation.</summary>
public sealed class StudioProtocolPreviewServiceTests
{
    /// <summary>Runs packet CRC encoding and decode through the default plugin catalog.</summary>
    [Fact]
    public void PacketCodecPreviewUsesRegisteredAdapterForEncodeAndDecode()
    {
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        StudioProtocolPreviewService service = new(plugins.Catalog, TimeProvider.System);
        const string profile = """
            {"protocol":{"plugin":"protocol.packet","settings":{"fields":[{"name":"data","offset":0,"type":"ascii","length":9}],"checksum":{"algorithm":"crc16-modbus","offset":9,"byteOrder":"littleEndian"}}}}
            """;

        StudioProtocolPreview result = service.Encode(profile, """{"data":"123456789"}""");

        Assert.Equal("313233343536373839374B", result.Hex);
        Assert.Equal("1234567897K", result.Ascii);
        using System.Text.Json.JsonDocument decoded = System.Text.Json.JsonDocument.Parse(result.DecodedJson);
        Assert.Equal("123456789", decoded.RootElement.GetProperty("data").GetString());
        Assert.Contains("registered adapter", result.Status, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Rejects malformed HEX instead of silently filtering invalid characters.</summary>
    [Fact]
    public void DecodeRejectsNonHexCharacters()
    {
        using DefaultPluginSet plugins = DefaultPluginSet.Create();
        StudioProtocolPreviewService service = new(plugins.Catalog, TimeProvider.System);
        const string profile = """{"protocol":{"plugin":"protocol.packet","settings":{"fields":[{"name":"v","offset":0,"type":"uint8"}]}}}""";

        Assert.Throws<InvalidDataException>(() => service.Decode(profile, "0x01"));
    }
}
