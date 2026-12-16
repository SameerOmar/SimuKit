using SimuKit.Studio.ViewModels;
using Xunit;

namespace SimuKit.Studio.Tests;

/// <summary>Checks typed scenario action setting projections and JSON synchronization.</summary>
public sealed class StudioScenarioSettingViewModelTests
{
    /// <summary>Checks workflow summaries track the target and meaningful configured values.</summary>
    [Fact]
    public void ScenarioStepSummaryTracksDeviceAndConfiguredDetails()
    {
        StudioScenarioStepViewModel step = new("trigger-cash", "event.trigger");
        StudioScenarioSettingViewModel device = new("deviceId", "\"cash-acceptor\"");
        step.Settings.Add(device);
        step.Settings.Add(new StudioScenarioSettingViewModel("eventId", "\"InsertBanknote\""));
        step.Settings.Add(new StudioScenarioSettingViewModel("timeoutMs", "2000"));
        step.Settings.Add(new StudioScenarioSettingViewModel("parameters", "{\"denomination\":50}"));

        Assert.Equal("cash-acceptor", step.DeviceLabel);
        Assert.Equal("eventId: InsertBanknote, parameters: {\"denomination\":50}", step.DetailsLabel);

        device.ValueText = "payment-terminal";
        Assert.Equal("payment-terminal", step.DeviceLabel);
    }

    /// <summary>Checks supported integer bounds and preserves the last valid JSON for invalid input.</summary>
    [Theory]
    [InlineData("delayMs", "0", "600000")]
    [InlineData("timeoutMs", "0", "600000")]
    [InlineData("iterations", "1", "100")]
    public void IntegerSettingsCommitOnlyValidBoundedValues(string name, string minimum, string maximum)
    {
        StudioScenarioSettingViewModel setting = new(name, minimum);

        Assert.True(setting.IsIntegerEditor);
        setting.ValueText = maximum;
        Assert.Equal(maximum, setting.ValueJson);
        Assert.Empty(setting.EditorError);

        setting.ValueText = "invalid";
        Assert.Equal(maximum, setting.ValueJson);
        Assert.NotEmpty(setting.EditorError);
    }

    /// <summary>Checks text and choice values synchronize as JSON strings.</summary>
    [Fact]
    public void TextAndChoiceSettingsSynchronizeToJsonStrings()
    {
        StudioScenarioSettingViewModel device = new("deviceId", "\"cash-acceptor\"");
        Assert.True(device.IsStringEditor);
        Assert.Equal("cash-acceptor", device.ValueText);
        device.ValueText = "payment-terminal";
        Assert.Equal("\"payment-terminal\"", device.ValueJson);

        StudioScenarioSettingViewModel assertion = new("kind", "\"variable\"");
        Assert.True(assertion.IsChoiceEditor);
        Assert.Equal(new[] { "state", "variable" }, assertion.Choices);
        assertion.ValueText = "state";
        Assert.Equal("\"state\"", assertion.ValueJson);
        assertion.ValueText = "response";
        Assert.Equal("\"state\"", assertion.ValueJson);
        Assert.NotEmpty(assertion.EditorError);
    }

    /// <summary>Checks unknown structured values stay editable as JSON.</summary>
    [Fact]
    public void UnknownAndStructuredSettingsRemainJsonEditable()
    {
        StudioScenarioSettingViewModel parameters = new("parameters", "{\"denomination\":50}");

        Assert.True(parameters.IsJsonEditor);
        parameters.ValueJson = "{\"denomination\":100}";

        Assert.Equal("{\"denomination\":100}", parameters.ValueJson);
        Assert.True(parameters.IsJsonEditor);
    }
}
