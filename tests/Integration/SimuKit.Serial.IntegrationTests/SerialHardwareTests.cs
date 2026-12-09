// -----------------------------------------------------------------------
//  <copyright file="SerialHardwareTests.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using Xunit;

namespace SimuKit.Serial.IntegrationTests;

/// <summary>OS-level serial tests gated on a real provider and supported endpoint.</summary>
public sealed class SerialHardwareTests
{
    /// <summary>Requires a real OS-visible loopback pair configured by the operator.</summary>
    [Fact(Skip = "Requires an operator-provisioned OS-visible serial loopback pair; virtual-port provider POC tests are in SimuKit.VirtualPort.PocTests.")]
    public void TransfersBinaryDataThroughOsVisibleSerialPair()
    {
        throw new NotSupportedException();
    }
}
