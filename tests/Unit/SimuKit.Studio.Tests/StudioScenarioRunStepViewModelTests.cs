using SimuKit.Scenarios;
using SimuKit.Studio.ViewModels;
using Xunit;

namespace SimuKit.Studio.Tests;

/// <summary>Checks that scenario step history displays only runner supplied result metadata.</summary>
public sealed class StudioScenarioRunStepViewModelTests
{
    /// <summary>Preserves sequence, nested path, status, elapsed time, and sanitized failure code.</summary>
    [Fact]
    public void ProjectsActualRunnerStepResult()
    {
        DateTimeOffset started = DateTimeOffset.Parse("2026-12-13T10:00:00Z");
        ScenarioStepResult result = new(7, "root/branch-1", "assert-payment", "assert", ScenarioStepStatus.Failed,
            started, started.AddMilliseconds(12.5), "SCENARIO_ASSERTION_FAILED");

        StudioScenarioRunStepViewModel projection = new(result);

        Assert.Equal(7, projection.Sequence);
        Assert.Equal("root/branch-1", projection.Path);
        Assert.Equal("assert-payment", projection.StepId);
        Assert.Equal("assert", projection.ActionId);
        Assert.Equal("Failed", projection.Status);
        Assert.Equal("12.5 ms", projection.Duration);
        Assert.Equal("SCENARIO_ASSERTION_FAILED", projection.FailureCode);
    }
}
