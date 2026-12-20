// -----------------------------------------------------------------------
//  <copyright file="SdkInvocationContractTests.cs" company="Excerya">
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using SimuKit.Abstractions.Models;
using Xunit;

namespace SimuKit.Abstractions.Tests;

/// <summary>Checks portability and validation of generic SDK invocation values.</summary>
public sealed class SdkInvocationContractTests
{
    /// <summary>Byte values copy their input and expose immutable bytes.</summary>
    [Fact]
    public void SdkByteValueOwnsInputBuffer()
    {
        byte[] source = [1, 2, 3];
        SdkValue value = SdkValue.FromBytes(source);
        source[0] = 9;

        Assert.Equal(SdkValueKind.Bytes, value.Kind);
        Assert.Equal(new byte[] { 1, 2, 3 }, value.Bytes);
    }

    /// <summary>Invocation validates bounds and carries typed arguments without native values.</summary>
    [Fact]
    public void InvocationPreservesTypedArgumentsAndLogicalHandle()
    {
        SdkFunctionInvocation invocation = new("device.read", "corr-1",
        [
            new SdkArgument("buffer", SdkArgumentDirection.Output, SdkValue.FromBytes([])),
            new SdkArgument("capacity", SdkArgumentDirection.Input, SdkValue.FromUnsignedInteger(512))
        ], TimeSpan.FromSeconds(3), "handle-1");

        Assert.Equal("device.read", invocation.FunctionId);
        Assert.Equal("handle-1", invocation.LogicalHandle);
        Assert.Equal(SdkValueKind.UnsignedInteger, invocation.Arguments[1].Value.Kind);
        Assert.Equal(512UL, invocation.Arguments[1].Value.UnsignedInteger);
        Assert.Throws<ArgumentException>(() => new SdkFunctionInvocation("f", "c",
        [
            new SdkArgument("same", SdkArgumentDirection.Input, SdkValue.Null()),
            new SdkArgument("same", SdkArgumentDirection.Output, SdkValue.Null())
        ], TimeSpan.FromSeconds(1)));
    }

    /// <summary>Rejects non-finite native numeric values and non-positive timeouts.</summary>
    [Fact]
    public void RejectsInvalidNumericAndTimeoutValues()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => SdkValue.FromNumber(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SdkFunctionInvocation("f", "c", ImmutableArray<SdkArgument>.Empty, TimeSpan.Zero));
    }
}
