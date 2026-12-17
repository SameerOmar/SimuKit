// -----------------------------------------------------------------------
//  <copyright file="GenericBehaviorTests.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using SimuKit.Abstractions.Diagnostics;
using SimuKit.Abstractions.Models;
using SimuKit.Abstractions.Plugins;
using Xunit;

namespace SimuKit.Behavior.Generic.Tests;

/// <summary>Verifies generic profile matching, event validation, templates and transactions.</summary>
public sealed class GenericBehaviorTests
{
    private const string Profile = """
    {"behavior":{"initialState":"Off","states":["Off","On","Jam"],"variables":{"count":0,"flag":true}},
     "rules":[
      {"id":"low","priority":1,"match":{"type":"ascii","value":"go"},"response":{"encoding":"ascii","value":"low"}},
      {"id":"first","priority":4,"match":{"type":"ascii","value":"go"},"conditions":[{"state":"Off"}],"actions":[{"type":"increment","variable":"count","value":1},{"type":"setState","value":"On"}],"response":{"encoding":"ascii","value":"${variables.count}-${state}-${hex8(10)}"}},
      {"id":"bad","match":{"type":"ascii","value":"fail"},"actions":[{"type":"increment","variable":"count","value":"${1/0}"}]}
     ],"events":[{"id":"Pulse","requiredState":"On","parameters":{"amount":{"type":"integer","allowedValues":[2,3]}},"actions":[{"type":"increment","variable":"count","value":"${parameters.amount}"}]},{"id":"Jam","actions":[{"type":"setState","value":"Jam"}]}],"defaultResponse":{"encoding":"ascii","value":"NAK"}}
    """;

    /// <summary>Uses priority, conditions and post-action values for the selected rule.</summary>
    [Fact]
    public async Task PriorityConditionsAndPostActionTemplatesAreApplied()
    {
        using JsonDocument document = JsonDocument.Parse(Profile);
        GenericBehaviorAdapter adapter = Create(document.RootElement);
        SimulatorSnapshot snapshot = new SimulatorSnapshot("test", "Off", Vars(("count", "0"), ("flag", "true")));
        SimulatorActionPlan result = await adapter.HandleMessageAsync(Message("go"), snapshot, default);
        Assert.Equal("On", result.TransitionTo);
        Assert.Equal(1, result.VariableUpdates!["count"].GetInt32());
        Assert.Equal("1-On-0A", Encoding.ASCII.GetString(result.Outgoing[0].Payload.AsSpan()));
    }

    /// <summary>Skips explicitly disabled rules while retaining legacy enabled-by-default behavior.</summary>
    [Fact]
    public async Task DisabledRuleDoesNotMatchAndEvaluationFallsThrough()
    {
        const string profile = """{"behavior":{"initialState":"Ready","states":["Ready"],"variables":{}},"rules":[{"id":"disabled","enabled":false,"priority":100,"match":{"type":"ascii","value":"go"},"response":{"encoding":"ascii","value":"wrong"}},{"id":"fallback","priority":1,"match":{"type":"ascii","value":"go"},"response":{"encoding":"ascii","value":"fallback"}}]}""";
        using JsonDocument document = JsonDocument.Parse(profile);
        GenericBehaviorAdapter adapter = Create(document.RootElement);
        SimulatorActionPlan result = await adapter.HandleMessageAsync(Message("go"), new SimulatorSnapshot("test", "Ready", Vars()), default);
        Assert.Equal("fallback", Encoding.ASCII.GetString(result.Outgoing.Single().Payload.AsSpan()));
        Assert.Contains(result.Diagnostics, diagnostic => diagnostic.Code == "BEHAVIOR_RULE_MATCHED" && diagnostic.Message.Contains("fallback", StringComparison.Ordinal));
    }

    /// <summary>Rejects invalid events and failed plans without changing the supplied snapshot.</summary>
    [Fact]
    public async Task EventsEnforceStateAndTypesAndCommitAtomically()
    {
        using JsonDocument document = JsonDocument.Parse(Profile);
        GenericBehaviorAdapter adapter = Create(document.RootElement);
        SimulatorSnapshot off = new SimulatorSnapshot("test", "Off", Vars(("count", "0"), ("flag", "true")));
        await Assert.ThrowsAsync<InvalidOperationException>(() => adapter.HandleEventAsync(new SimulatorEvent("Pulse", Vars(("amount", "2"))), off, default).AsTask());
        SimulatorSnapshot on = new SimulatorSnapshot("test", "On", off.Variables);
        await Assert.ThrowsAsync<InvalidOperationException>(() => adapter.HandleEventAsync(new SimulatorEvent("Pulse", Vars(("amount", "\"2\""))), on, default).AsTask());
        await Assert.ThrowsAsync<InvalidOperationException>(() => adapter.HandleMessageAsync(Message("fail"), on, default).AsTask());
        Assert.Equal(0, on.Variables["count"].GetInt32());
    }

    /// <summary>Commits an event's declared typed parameters into its proposed plan.</summary>
    [Fact]
    public async Task EventUpdatesOnlyWhenDeclaredStateAndParameterAreValid()
    {
        using JsonDocument document = JsonDocument.Parse(Profile);
        GenericBehaviorAdapter adapter = Create(document.RootElement);
        SimulatorSnapshot on = new SimulatorSnapshot("test", "On", Vars(("count", "0"), ("flag", "true")));
        SimulatorActionPlan plan = await adapter.HandleEventAsync(new SimulatorEvent("Pulse", Vars(("amount", "3"))), on, default);
        Assert.Equal(3, plan.VariableUpdates!["count"].GetInt32());
    }

    /// <summary>Returns a delayed event action for the engine scheduler without dispatching it inline.</summary>
    [Fact]
    public async Task BehaviorCanRequestBoundedDelayedEvent()
    {
        const string profile = """{"behavior":{"initialState":"Ready","states":["Ready"],"variables":{}},"events":[{"id":"Start","parameters":{},"actions":[{"type":"scheduleEvent","event":"Finish","delayMs":25,"parameters":{"reason":"timer"}}]},{"id":"Finish","parameters":{"reason":{"type":"string"}},"actions":[] }]}""";
        using JsonDocument document = JsonDocument.Parse(profile);
        GenericBehaviorAdapter adapter = Create(document.RootElement);
        SimulatorActionPlan plan = await adapter.HandleEventAsync(new SimulatorEvent("Start"), new SimulatorSnapshot("test", "Ready", Vars()), default);
        ScheduledSimulatorEvent scheduled = Assert.Single(plan.ScheduledEvents);
        Assert.Equal("Finish", scheduled.Event.Name);
        Assert.Equal("timer", scheduled.Event.Parameters["reason"].GetString());
        Assert.Equal(TimeSpan.FromMilliseconds(25), scheduled.Delay);
    }

    /// <summary>Rejects writes that change a variable's declared JSON type.</summary>
    [Fact]
    public async Task VariableAssignmentsPreserveDeclaredType()
    {
        const string typed = """{"behavior":{"initialState":"Ready","states":["Ready"],"variables":{"count":0}},"rules":[{"id":"x","match":{"type":"ascii","value":"x"},"actions":[{"type":"setVariable","variable":"count","value":"wrong"}]}]}""";
        using JsonDocument document = JsonDocument.Parse(typed);
        GenericBehaviorAdapter adapter = Create(document.RootElement);
        await Assert.ThrowsAsync<InvalidOperationException>(() => adapter.HandleMessageAsync(Message("x"), new SimulatorSnapshot("test", "Ready", Vars(("count", "0"))), default).AsTask());
    }

    /// <summary>Allows a null variable to acquire its first JSON type and resolves HTTP route and query metadata.</summary>
    [Fact]
    public async Task HttpRouteAndQueryMetadataCanPopulateNullVariableAndResponse()
    {
        string profile = """{"behavior":{"initialState":"Ready","states":["Ready"],"variables":{"itemId":null}},"rules":[{"id":"item","match":{"method":"GET","path":"/items/{id}","query":{"mode":"test"}},"actions":[{"type":"setVariable","variable":"itemId","value":"@route@"}],"response":{"body":{"id":"@route@","mode":"@query@"}}}]}"""
            .Replace("@route@", "$" + "{request.route.id}", StringComparison.Ordinal)
            .Replace("@query@", "$" + "{request.query.mode}", StringComparison.Ordinal);
        using JsonDocument document = JsonDocument.Parse(profile);
        GenericBehaviorAdapter adapter = Create(document.RootElement);
        ImmutableDictionary<string, string> metadata = ImmutableDictionary<string, string>.Empty
            .Add("method", "GET").Add("path", "/items/42")
            .Add("simukit.http.query", """{"mode":["test"]}""")
            .Add("simukit.http.query.mode", """["test"]""");
        ProtocolMessage message = new ProtocolMessage("protocol.http", "GET /items/42", [], JsonDocument.Parse("null").RootElement, metadata, "http-1");
        SimulatorActionPlan plan = await adapter.HandleMessageAsync(message, new SimulatorSnapshot("test", "Ready", Vars(("itemId", "null"))), default);
        Assert.Equal("42", plan.VariableUpdates!["itemId"].GetString());
        using JsonDocument response = JsonDocument.Parse(plan.Outgoing[0].Payload.ToArray());
        Assert.Equal("42", response.RootElement.GetProperty("id").GetString());
        Assert.Equal("test", response.RootElement.GetProperty("mode").GetString());
    }

    /// <summary>Uses the configured default response for unmatched messages.</summary>
    [Fact]
    public async Task UnmatchedMessageUsesDefaultResponse()
    {
        using JsonDocument document = JsonDocument.Parse(Profile);
        GenericBehaviorAdapter adapter = Create(document.RootElement);
        SimulatorActionPlan result = await adapter.HandleMessageAsync(Message("unknown"), new SimulatorSnapshot("test", "Off"), default);
        Assert.Equal("NAK", Encoding.ASCII.GetString(result.Outgoing[0].Payload.AsSpan()));
    }

    /// <summary>Reports semantic state and variable errors before startup.</summary>
    [Fact]
    public void SemanticValidatorRejectsUnknownVariablesAndStates()
    {
        using JsonDocument document = JsonDocument.Parse("""{"behavior":{"initialState":"Missing","states":["Ready"],"variables":{}},"rules":[{"actions":[{"type":"increment","variable":"bad","value":1}]}]}""");
        IReadOnlyList<Diagnostic> diagnostics = new GenericBehaviorAdapter(TimeProvider.System).ValidateProfile(document.RootElement);
        Assert.Contains(diagnostics, d => d.Code == "BEHAVIOR_STATE_INVALID");
        Assert.Contains(diagnostics, d => d.Code == "BEHAVIOR_VARIABLE_UNKNOWN");
    }

    /// <summary>Uses the same seeded UUID expression output for equivalent Simulators.</summary>
    [Fact]
    public async Task SeededUuidFunctionIsRepeatable()
    {
        const string deterministic = """{"behavior":{"initialState":"Ready","states":["Ready"],"variables":{}},"rules":[{"id":"x","match":{"type":"ascii","value":"x"},"response":{"encoding":"utf8","value":"${uuid()}"}}]}""";
        using JsonDocument document = JsonDocument.Parse(deterministic);
        GenericBehaviorAdapter left = Create(document.RootElement);
        GenericBehaviorAdapter right = Create(document.RootElement);
        SimulatorSnapshot snapshot = new SimulatorSnapshot("same", "Ready");
        SimulatorActionPlan first = await left.HandleMessageAsync(Message("x"), snapshot, default);
        SimulatorActionPlan second = await right.HandleMessageAsync(Message("x"), snapshot, default);
        Assert.Equal(Encoding.UTF8.GetString(first.Outgoing[0].Payload.AsSpan()), Encoding.UTF8.GetString(second.Outgoing[0].Payload.AsSpan()));
    }

    /// <summary>Evaluates an opt-in bounded JavaScript expression against JSON-only simulator context.</summary>
    [Fact]
    public async Task OptInScriptUpdatesDeclaredVariableWithoutClrAccess()
    {
        const string scripted = """{"behavior":{"initialState":"Ready","states":["Ready"],"variables":{"count":0,"access":""},"scripting":{"enabled":true}},"rules":[{"id":"script","match":{"type":"ascii","value":"x"},"actions":[{"type":"script","variable":"count","expression":"simukitContext.variables.count + 3"},{"type":"script","variable":"access","expression":"typeof System + ':' + typeof process"}]}]}""";
        using JsonDocument document = JsonDocument.Parse(scripted);
        GenericBehaviorAdapter adapter = Create(document.RootElement);
        SimulatorActionPlan result = await adapter.HandleMessageAsync(Message("x"), new SimulatorSnapshot("script-Simulator", "Ready", Vars(("count", "0"), ("access", "\"\""))), default);
        Assert.Equal(3, result.VariableUpdates!["count"].GetInt32());
        Assert.Equal("undefined:undefined", result.VariableUpdates["access"].GetString());
    }

    /// <summary>Requires explicit scripting enablement before a profile can contain script actions.</summary>
    [Fact]
    public void ScriptActionWithoutOptInIsRejectedDuringPreflight()
    {
        using JsonDocument document = JsonDocument.Parse("""{"behavior":{"initialState":"Ready","states":["Ready"],"variables":{"value":0}},"rules":[{"id":"script","match":{},"actions":[{"type":"script","variable":"value","expression":"1 + 1"}]}]}""");
        IReadOnlyList<Diagnostic> diagnostics = new GenericBehaviorAdapter(TimeProvider.System).ValidateProfile(document.RootElement);
        Assert.Contains(diagnostics, diagnostic => diagnostic.Code == "BEHAVIOR_SCRIPT_OPT_IN");
    }

    /// <summary>Rejects script expressions over the documented bound during profile preflight.</summary>
    [Fact]
    public void ScriptExpressionOverLimitIsRejectedDuringPreflight()
    {
        string expression = new string('1', 4097);
        string scripted = """{"behavior":{"initialState":"Ready","states":["Ready"],"variables":{"value":0},"scripting":{"enabled":true}},"rules":[{"id":"script","match":{},"actions":[{"type":"script","variable":"value","expression":"EXPRESSION"}]}]}""".Replace("EXPRESSION", expression, StringComparison.Ordinal);
        using JsonDocument document = JsonDocument.Parse(scripted);
        IReadOnlyList<Diagnostic> diagnostics = new GenericBehaviorAdapter(TimeProvider.System).ValidateProfile(document.RootElement);
        Assert.Contains(diagnostics, diagnostic => diagnostic.Code == "BEHAVIOR_SCRIPT_INVALID");
    }

    /// <summary>Stops non-terminating JavaScript at the configured statement budget.</summary>
    [Fact]
    public async Task ScriptStatementLimitTerminatesInfiniteLoop()
    {
        const string scripted = """{"behavior":{"initialState":"Ready","states":["Ready"],"variables":{"value":0},"scripting":{"enabled":true,"maximumStatements":200}},"rules":[{"id":"script","match":{"type":"ascii","value":"x"},"actions":[{"type":"script","variable":"value","expression":"(() => { while (true) {} })()"}]}]}""";
        using JsonDocument document = JsonDocument.Parse(scripted);
        GenericBehaviorAdapter adapter = Create(document.RootElement);
        await Assert.ThrowsAsync<InvalidOperationException>(() => adapter.HandleMessageAsync(Message("x"), new SimulatorSnapshot("script-Simulator", "Ready", Vars(("value", "0"))), default).AsTask());
    }

    private static GenericBehaviorAdapter Create(JsonElement profile)
    {
        GenericBehaviorAdapter adapter = new GenericBehaviorAdapter(TimeProvider.System);
        Assert.Empty(adapter.ValidateProfile(profile));
        adapter.InitializeAsync(new SimulatorContext("test", JsonDocument.Parse("{}").RootElement, TimeProvider.System), default).GetAwaiter().GetResult();
        return adapter;
    }
    private static ProtocolMessage Message(string text)
    {
        return new("test", "request", ImmutableArray.Create(Encoding.ASCII.GetBytes(text)), JsonDocument.Parse("{}").RootElement, ImmutableDictionary<string, string>.Empty);
    }

    private static ImmutableDictionary<string, JsonElement> Vars(params (string Key, string Json)[] values)
    {
        return values.ToImmutableDictionary(x => x.Key, x => JsonDocument.Parse(x.Json).RootElement.Clone(), StringComparer.Ordinal);
    }
}
