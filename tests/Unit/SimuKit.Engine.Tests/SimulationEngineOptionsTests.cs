// -----------------------------------------------------------------------
//  <copyright file="SimulationEngineOptionsTests.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using Xunit;

namespace SimuKit.Engine.Tests;

/// <summary>Validates engine resource bounds before session startup.</summary>
public sealed class SimulationEngineOptionsTests
{
    /// <summary>Rejects unbounded or empty queue and history settings.</summary>
    [Theory]
    [InlineData(0, 1, 1, 1)]
    [InlineData(1, 0, 1, 1)]
    [InlineData(1, 1, 0, 1)]
    [InlineData(1, 1, 1, 0)]
    public void RejectsInvalidBounds(int mailbox, int outbox, int frame, int trace)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new SimulationEngineOptions(mailbox, outbox, frame, trace));
    }

    /// <summary>Accepts configured finite bounds and retains the chosen clock.</summary>
    [Fact]
    public void KeepsValidatedBounds()
    {
        SimulationEngineOptions options = new SimulationEngineOptions(4, 5, 4096, 16);

        Assert.Equal(4, options.MailboxCapacity);
        Assert.Equal(5, options.OutboxCapacity);
        Assert.Equal(4096, options.MaximumFrameBytes);
        Assert.Equal(16, options.TraceCapacity);
        Assert.Same(TimeProvider.System, options.TimeProvider);
    }

    /// <summary>Requires aggregate framing bounds and connection/Simulator counts to remain finite.</summary>
    [Fact]
    public void RejectsInvalidSessionAndStreamBounds()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new SimulationEngineOptions(maximumSimulators: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SimulationEngineOptions(maximumStreamConnections: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SimulationEngineOptions(maximumFrameBytes: 4096, maximumBufferedBytes: 2048));
    }
}
