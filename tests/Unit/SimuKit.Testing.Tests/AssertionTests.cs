// -----------------------------------------------------------------------
//  <copyright file="AssertionTests.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using Xunit;

namespace SimuKit.Testing.Tests;

/// <summary>Unit tests for framework-neutral test assertions.</summary>
public sealed class AssertionTests
{
    /// <summary>Checks exact, none, and minimum occurrence expectations.</summary>
    [Fact]
    public void TimesMatchesExactAndRangeExpectations()
    {
        Assert.True(Times.Once.Matches(1));
        Assert.False(Times.Once.Matches(2));
        Assert.True(Times.Never.Matches(0));
        Assert.True(Times.AtLeast(2).Matches(7));
        Assert.Throws<ArgumentOutOfRangeException>(() => Times.Exactly(-1));
    }

    /// <summary>Checks that trace loss is surfaced as inconclusive.</summary>
    [Fact]
    public void HistoryTruncatedFailureIdentifiesAssertionAsInconclusive()
    {
        HistoryTruncatedException error = new HistoryTruncatedException(10, 12, 4);
        Assert.Contains("inconclusive", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("10", error.Message, StringComparison.Ordinal);
    }
}
