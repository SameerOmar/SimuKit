// -----------------------------------------------------------------------
//  <copyright file="ScenarioDocumentLoaderTests.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Text;
using SimuKit.Scenarios;
using Xunit;

namespace SimuKit.Scenarios.Tests;

/// <summary>Validates bounded schema-first scenario loading.</summary>
public sealed class ScenarioDocumentLoaderTests
{
    private const string ValidScenario = "{\"schemaVersion\":\"1.0\",\"id\":\"sample\",\"timeoutMs\":1000,\"stepBudget\":10,\"variables\":{\"count\":0},\"steps\":[{\"id\":\"wait\",\"action\":\"delay\",\"settings\":{\"delayMs\":0}}]}";

    /// <summary>Loads a valid immutable scenario definition.</summary>
    [Fact]
    public void LoadJsonAcceptsValidVersionedDocument()
    {
        ScenarioLoadResult result = new ScenarioDocumentLoader().LoadJson(Encoding.UTF8.GetBytes(ValidScenario));

        Assert.True(result.IsValid);
        Assert.Equal("sample", result.Definition!.Id);
        Assert.Equal("1.0", result.Definition.SchemaVersion);
        Assert.Equal("wait", result.Definition.Steps[0].Id);
    }

    /// <summary>Rejects unsupported schema versions and unsafe bounds.</summary>
    [Theory]
    [InlineData("{\"schemaVersion\":\"2.0\",\"id\":\"sample\",\"timeoutMs\":1000,\"stepBudget\":10,\"steps\":[{\"id\":\"x\",\"action\":\"delay\",\"settings\":{\"delayMs\":0}}]}")]
    [InlineData("{\"schemaVersion\":\"1.0\",\"id\":\"sample\",\"timeoutMs\":99999999,\"stepBudget\":10,\"steps\":[{\"id\":\"x\",\"action\":\"delay\",\"settings\":{\"delayMs\":0}}]}")]
    public void LoadJsonRejectsUnsupportedVersionAndUnsafeBounds(string json)
    {
        ScenarioLoadResult result = new ScenarioDocumentLoader().LoadJson(Encoding.UTF8.GetBytes(json));

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Code == "SCENARIO_SCHEMA_INVALID");
    }

    /// <summary>Rejects duplicate JSON properties.</summary>
    [Fact]
    public void LoadJsonRejectsDuplicateObjectKeys()
    {
        ScenarioLoadResult result = new ScenarioDocumentLoader().LoadJson(Encoding.UTF8.GetBytes(ValidScenario.Replace("\"delayMs\":0", "\"delayMs\":0,\"delayMs\":1", StringComparison.Ordinal)));

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Code == "SCENARIO_DUPLICATE_KEY");
    }

    /// <summary>Normalizes legacy deviceId fields for built-in scenario actions.</summary>
    [Fact]
    public void LoadJsonAcceptsLegacyDeviceIdAndFreezesCanonicalSimulatorId()
    {
        const string legacy = "{\"schemaVersion\":\"1.0\",\"id\":\"sample\",\"timeoutMs\":1000,\"stepBudget\":10,\"steps\":[{\"id\":\"wait\",\"action\":\"wait.state\",\"settings\":{\"deviceId\":\"cash\",\"state\":\"Ready\"}}]}";

        ScenarioLoadResult result = new ScenarioDocumentLoader().LoadJson(Encoding.UTF8.GetBytes(legacy));

        Assert.True(result.IsValid, string.Join("; ", result.Diagnostics.Select(diagnostic => diagnostic.Message)));
        Assert.Equal("cash", result.Definition!.Steps[0].Settings.GetProperty("simulatorId").GetString());
    }

    /// <summary>Rejects scenario settings that provide conflicting canonical and legacy identifiers.</summary>
    [Fact]
    public void LoadJsonRejectsConflictingSimulatorIdAliases()
    {
        const string conflict = "{\"schemaVersion\":\"1.0\",\"id\":\"sample\",\"timeoutMs\":1000,\"stepBudget\":10,\"steps\":[{\"id\":\"wait\",\"action\":\"wait.state\",\"settings\":{\"deviceId\":\"old\",\"simulatorId\":\"new\",\"state\":\"Ready\"}}]}";

        ScenarioLoadResult result = new ScenarioDocumentLoader().LoadJson(Encoding.UTF8.GetBytes(conflict));

        Assert.False(result.IsValid);
        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Code == "SCENARIO_SIMULATOR_ALIAS_CONFLICT");
    }

    /// <summary>Enforces the scenario document size limit.</summary>
    [Fact]
    public void LoadJsonRejectsOversizedInput()
    {
        ScenarioLoadResult result = new ScenarioDocumentLoader().LoadJson(new byte[1_048_577]);

        Assert.False(result.IsValid);
        Assert.Equal("SCENARIO_DOCUMENT_LIMIT", Assert.Single(result.Diagnostics).Code);
    }

    /// <summary>Validates the shipped cash and payment scenario fixture with the production loader.</summary>
    [Fact]
    public void ShippedCashPaymentFixtureMatchesScenarioSchema()
    {
        string fixture = FindRepositoryFile(Path.Combine("profiles", "scenarios", "cash-payment.json"));
        ScenarioLoadResult result = new ScenarioDocumentLoader().LoadJson(File.ReadAllBytes(fixture), fixture);

        Assert.True(result.IsValid, string.Join("; ", result.Diagnostics.Select(diagnostic => $"{diagnostic.JsonPointer}: {diagnostic.Message}")));
        Assert.Equal("cash-payment-smoke", result.Definition!.Id);
    }

    /// <summary>Rejects scenario files outside the explicitly selected workspace root.</summary>
    [Fact]
    public async Task LoadFileRejectsPathsOutsideWorkspace()
    {
        string parent = Path.Combine(Path.GetTempPath(), "simukit-scenario-path-" + Guid.NewGuid().ToString("N"));
        string root = Path.Combine(parent, "workspace");
        Directory.CreateDirectory(root);
        string outside = Path.Combine(parent, "outside.json");
        await File.WriteAllTextAsync(outside, ValidScenario);
        try
        {
            ScenarioLoadResult result = await new ScenarioDocumentLoader().LoadFileAsync(outside, root);

            Assert.False(result.IsValid);
            Assert.Equal("SCENARIO_PATH_DENIED", Assert.Single(result.Diagnostics).Code);
        }
        finally
        {
            Directory.Delete(parent, true);
        }
    }

    private static string FindRepositoryFile(string relativePath)
    {
        for (DirectoryInfo? directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            string candidate = Path.Combine(directory.FullName, relativePath);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new FileNotFoundException(relativePath);
    }
}
