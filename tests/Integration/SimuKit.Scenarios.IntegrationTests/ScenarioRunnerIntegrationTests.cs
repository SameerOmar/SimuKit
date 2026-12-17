// -----------------------------------------------------------------------
//  <copyright file="ScenarioRunnerIntegrationTests.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Text;
using System.Text.Json.Nodes;
using SimuKit.Scenarios;
using SimuKit.Testing;
using SimuKit.Testing.Defaults;
using Xunit;

namespace SimuKit.Scenarios.IntegrationTests;

#pragma warning disable CA2007 // xUnit test methods use the test framework synchronization context.

/// <summary>Exercises scenario execution against real in-process SimuKit Simulators.</summary>
public sealed class ScenarioRunnerIntegrationTests
{
    /// <summary>Executes an event, assertion, and fault control and verifies the report.</summary>
    [Fact]
    public async Task ScenarioControlsCashSimulatorAndReportsOutcomes()
    {
        string root = CreateWorkspace(out string workspacePath);
        try
        {
            await using SimuKitHost host = await SimuKitHost.CreateBuilder().AddDefaultPlugins().LoadWorkspace(workspacePath).WithWorkspaceRoot(root).StartAsync();
            ScenarioDefinition definition = Load("""{"schemaVersion":"1.0","id":"cash-workflow","timeoutMs":5000,"stepBudget":20,"steps":[{"id":"insert","action":"event.trigger","settings":{"simulatorId":"cash-acceptor","eventId":"InsertBanknote","parameters":{"denomination":50}}},{"id":"verify","action":"assert","settings":{"kind":"variable","simulatorId":"cash-acceptor","name":"totalAccepted","expected":50}},{"id":"toggle","action":"fault.set","settings":{"simulatorId":"cash-acceptor","faultId":"initialization-timeout"}},{"id":"delay","action":"delay","settings":{"delayMs":0}}]}""");

            ScenarioRunReport report = await new ScenarioRunner().RunAsync(definition, host);

            Assert.Equal(ScenarioRunStatus.Succeeded, report.Status);
            Assert.Equal(4, report.Steps.Length);
            Assert.All(report.Steps, step => Assert.Equal(ScenarioStepStatus.Succeeded, step.Status));
            Assert.Equal(50, host.GetSimulator("cash-acceptor").Snapshot.Variables["totalAccepted"].GetInt32());
            Assert.DoesNotContain(report.Steps, step => step.FailureCode is not null);
            Assert.True(report.TraceEndSequence >= report.TraceStartSequence);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    /// <summary>Coordinates a cash event with a real loopback HTTP payment and a rule cursor wait.</summary>
    [Fact]
    public async Task MultiSimulatorCashAndHttpPaymentCompletesWithRuleTrace()
    {
        string root = CreateWorkspace(out string workspacePath);
        try
        {
            await using SimuKitHost host = await SimuKitHost.CreateBuilder().AddDefaultPlugins().LoadWorkspace(workspacePath).WithWorkspaceRoot(root).StartAsync();
            ScenarioActionRegistry registry = ScenarioActionRegistry.CreateBuilder().Add(new ScenarioHttpPaymentAction()).Build();
            ScenarioDefinition definition = Load("""{"schemaVersion":"1.0","id":"cash-and-http","timeoutMs":10000,"stepBudget":20,"steps":[{"id":"accept-cash","action":"event.trigger","settings":{"simulatorId":"cash-acceptor","eventId":"InsertBanknote","parameters":{"denomination":50}}},{"id":"coordinate-payment","action":"parallel","settings":{"merge":"none","branches":[[{"id":"post-payment","action":"test.http.payment","settings":{"amount":50}}],[{"id":"wait-payment-rule","action":"wait.rule","settings":{"simulatorId":"payment-terminal","ruleId":"process-payment","timeoutMs":8000}}]]}},{"id":"verify-payment","action":"assert","settings":{"kind":"variable","simulatorId":"payment-terminal","name":"totalProcessed","expected":50}}]}""");

            ScenarioRunReport report = await new ScenarioRunner(registry).RunAsync(definition, host);

            Assert.Equal(ScenarioRunStatus.Succeeded, report.Status);
            Assert.Equal(50, host.GetSimulator("cash-acceptor").Snapshot.Variables["totalAccepted"].GetInt32());
            Assert.Equal(50, host.GetSimulator("payment-terminal").Snapshot.Variables["totalProcessed"].GetInt32());
            Assert.Contains(report.Steps, step => step.StepId == "wait-payment-rule" && step.Status == ScenarioStepStatus.Succeeded);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    /// <summary>Checks parallel variable isolation and overall deadline reporting.</summary>
    [Fact]
    public async Task ParallelBranchesKeepVariablesIsolatedAndTimeoutIsReported()
    {
        string root = CreateWorkspace(out string workspacePath);
        try
        {
            await using SimuKitHost host = await SimuKitHost.CreateBuilder().AddDefaultPlugins().LoadWorkspace(workspacePath).WithWorkspaceRoot(root).StartAsync();
            ScenarioDefinition isolation = Load("""{"schemaVersion":"1.0","id":"isolation","timeoutMs":5000,"stepBudget":20,"variables":{"marker":0},"steps":[{"id":"parallel","action":"parallel","settings":{"branches":[[{"id":"left","action":"variable.set","settings":{"name":"marker","value":1}}],[{"id":"right","action":"variable.set","settings":{"name":"marker","value":2}}]]}},{"id":"assert","action":"assert","settings":{"kind":"variable","name":"marker","expected":0}}]}""");
            ScenarioRunReport isolationReport = await new ScenarioRunner().RunAsync(isolation, host);
            Assert.Equal(ScenarioRunStatus.Succeeded, isolationReport.Status);
            Assert.Equal(0, isolationReport.Variables["marker"].GetInt32());

            ScenarioDefinition loop = Load("""{"schemaVersion":"1.0","id":"loop","timeoutMs":5000,"stepBudget":10,"steps":[{"id":"repeat","action":"loop","settings":{"iterations":3,"steps":[{"id":"iteration-delay","action":"delay","settings":{"delayMs":0}}]}}]}""");
            ScenarioRunReport loopReport = await new ScenarioRunner().RunAsync(loop, host);
            Assert.Equal(ScenarioRunStatus.Succeeded, loopReport.Status);
            Assert.Equal(4, loopReport.Steps.Length);

            ScenarioDefinition timeout = Load("""{"schemaVersion":"1.0","id":"timeout","timeoutMs":40,"stepBudget":2,"steps":[{"id":"wait","action":"delay","settings":{"delayMs":5000}}]}""");
            ScenarioRunReport timeoutReport = await new ScenarioRunner().RunAsync(timeout, host);
            Assert.Equal(ScenarioRunStatus.TimedOut, timeoutReport.Status);
            Assert.Equal("SCENARIO_TIMEOUT", timeoutReport.FailureCode);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    /// <summary>Reports caller cancellation as a normal terminal outcome.</summary>
    [Fact]
    public async Task CallerCancellationIsReported()
    {
        string root = CreateWorkspace(out string workspacePath);
        try
        {
            await using SimuKitHost host = await SimuKitHost.CreateBuilder().AddDefaultPlugins().LoadWorkspace(workspacePath).WithWorkspaceRoot(root).StartAsync();
            ScenarioDefinition definition = Load("""{"schemaVersion":"1.0","id":"cancel","timeoutMs":5000,"stepBudget":2,"steps":[{"id":"wait","action":"delay","settings":{"delayMs":5000}}]}""");
            using CancellationTokenSource cancellation = new CancellationTokenSource(30);

            ScenarioRunReport report = await new ScenarioRunner().RunAsync(definition, host, cancellation.Token);

            Assert.Equal(ScenarioRunStatus.Cancelled, report.Status);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    private static ScenarioDefinition Load(string json)
    {
        ScenarioLoadResult result = new ScenarioDocumentLoader().LoadJson(Encoding.UTF8.GetBytes(json));
        Assert.True(result.IsValid, string.Join("; ", result.Diagnostics.Select(diagnostic => diagnostic.Message)));
        return result.Definition!;
    }

    private static string CreateWorkspace(out string workspacePath)
    {
        string root = Path.Combine(Path.GetTempPath(), "simukit-scenarios-" + Guid.NewGuid().ToString("N"));
        string profiles = Path.Combine(root, "profiles");
        Directory.CreateDirectory(profiles);
        JsonObject cash = JsonNode.Parse(File.ReadAllText(FindRepoFile("profiles/cash-acceptor.json")))!.AsObject();
        cash["transport"] = JsonNode.Parse("""{"plugin":"transport.memory","settings":{}}""");
        cash["behavior"]!["initialState"] = "Enabled";
        File.WriteAllText(Path.Combine(profiles, "cash-acceptor.json"), cash.ToJsonString());
        File.Copy(FindRepoFile("profiles/payment-terminal.json"), Path.Combine(profiles, "payment-terminal.json"));
        workspacePath = Path.Combine(root, "simulator.json");
        File.WriteAllText(workspacePath, """{"schemaVersion":"1.0","name":"Scenario integration","plugins":{"loadExternalPlugins":false},"simulators":[{"profile":"profiles/cash-acceptor.json"},{"profile":"profiles/payment-terminal.json"}]}""");
        return root;
    }

    private static string FindRepoFile(string relativePath)
    {
        for (DirectoryInfo? current = new DirectoryInfo(AppContext.BaseDirectory); current is not null; current = current.Parent)
        {
            string path = Path.Combine(current.FullName, relativePath.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(path))
            {
                return path;
            }
        }

        throw new FileNotFoundException(relativePath);
    }
}
