using System.Globalization;

namespace SimuKit.Studio.ViewModels;

/// <summary>Payload-free display projection of one real scenario runner step result.</summary>
public sealed record StudioScenarioRunStepViewModel
{
    /// <summary>Creates a display row from the runner's actual step result.</summary>
    public StudioScenarioRunStepViewModel(SimuKit.Scenarios.ScenarioStepResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        Sequence = result.Sequence;
        Path = result.Path;
        StepId = result.StepId;
        ActionId = result.ActionId;
        Status = result.Status.ToString();
        Duration = Math.Max(0, (result.CompletedAt - result.StartedAt).TotalMilliseconds).ToString("0.##", CultureInfo.InvariantCulture) + " ms";
        FailureCode = result.FailureCode;
    }

    /// <summary>Execution order reported by the scenario runner.</summary>
    public int Sequence { get; }
    /// <summary>Nested path reported by the scenario runner.</summary>
    public string Path { get; }
    /// <summary>Scenario step identifier.</summary>
    public string StepId { get; }
    /// <summary>Extensible action identifier.</summary>
    public string ActionId { get; }
    /// <summary>Actual runner status.</summary>
    public string Status { get; }
    /// <summary>Actual elapsed step duration.</summary>
    public string Duration { get; }
    /// <summary>Sanitized failure code, when supplied by the runner.</summary>
    public string? FailureCode { get; }
}
