// -----------------------------------------------------------------------
//  <copyright file="ImmutableContractTests.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Text.Json;
using SimuKit.Abstractions.Models;
using SimuKit.Abstractions.Plugins;
using Xunit;

namespace SimuKit.Abstractions.Tests;

/// <summary>Tests ownership and immutable model guarantees of the public contract assembly.</summary>
public sealed class ImmutableContractTests
{
    /// <summary>Settings remain readable after the source JSON document is disposed.</summary>
    [Fact]
    public void PluginSelectionClonesJsonSettings()
    {
        PluginSelection selection;
        using (JsonDocument document = JsonDocument.Parse("{\"setting\":42}"))
        {
            selection = new PluginSelection("custom.protocol.v2", document.RootElement);
        }

        Assert.Equal(42, selection.Settings.GetProperty("setting").GetInt32());
        Assert.Equal("custom.protocol.v2", selection.PluginId);
    }

    /// <summary>Snapshots clone every JSON variable from caller-owned documents.</summary>
    [Fact]
    public void SimulatorSnapshotClonesJsonVariables()
    {
        SimulatorSnapshot snapshot;
        using (JsonDocument document = JsonDocument.Parse("true"))
        {
            snapshot = new SimulatorSnapshot(
                "Simulator.case-sensitive",
                "Ready",
                ImmutableDictionary<string, JsonElement>.Empty.Add("enabled", document.RootElement));
        }

        Assert.True(snapshot.Variables["enabled"].GetBoolean());
        Assert.Equal(0, snapshot.Revision);
    }

    /// <summary>Transport envelopes copy mutable byte buffers across ownership boundaries.</summary>
    [Fact]
    public void TransportEnvelopeCopiesPayload()
    {
        byte[] source = new byte[] { 1, 2, 3 };
        TransportEnvelope envelope = new TransportEnvelope("endpoint", source);
        source[0] = 99;

        Assert.Equal(new byte[] { 1, 2, 3 }, envelope.Payload.ToArray());
    }

    /// <summary>Plugin descriptors retain extensible IDs and validate contract ranges.</summary>
    [Fact]
    public void PluginDescriptorAcceptsExtensibleIdAndRejectsInvertedRange()
    {
        PluginDescriptor descriptor = new PluginDescriptor("vendor.protocol-alpha.v2", new Version(2, 1), new Version(1, 0), new Version(2, 0));

        Assert.Equal("vendor.protocol-alpha.v2", descriptor.Id);
        Assert.Throws<ArgumentException>(() =>
            new PluginDescriptor("bad-range", new Version(1, 0), new Version(2, 0), new Version(1, 0)));
    }
}
