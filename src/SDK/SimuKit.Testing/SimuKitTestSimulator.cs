// -----------------------------------------------------------------------
//  <copyright file="SimuKitTestSimulator.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Text.Json;
using SimuKit.Abstractions.Models;
using SimuKit.Abstractions.Plugins;
using SimuKit.Engine;

namespace SimuKit.Testing;

/// <summary>Framework-neutral endpoint, event, wait, and assertion helpers for one simulator.</summary>
public sealed class SimuKitTestSimulator
{
    private const string MatchedRuleCode = "BEHAVIOR_RULE_MATCHED";
    private readonly SimuKitHost _host;
    private readonly SimulatorInstance _simulator;
    private readonly long _historyStartSequence;

    internal SimuKitTestSimulator(SimuKitHost host, SimulatorInstance simulator, long historyStartSequence)
    {
        _host = host;
        _simulator = simulator;
        _historyStartSequence = historyStartSequence;
    }

    /// <summary>Stable profile simulator ID.</summary>
    public string Id => _simulator.Id;

    /// <summary>Published generic endpoint metadata (for example a COM name or HTTP base URL).</summary>
    public SimulationEndpoint Endpoint => _simulator.Endpoint;

    /// <summary>Current immutable state and variable snapshot.</summary>
    public SimulatorSnapshot Snapshot => _simulator.Snapshot;

    /// <summary>Triggers a named profile event with JSON-serialized parameters.</summary>
    public ValueTask TriggerEventAsync(string name, CancellationToken cancellationToken = default)
    {
        return _simulator.TriggerEventAsync(new SimulatorEvent(name), cancellationToken);
    }

    /// <summary>Triggers a named profile event with JSON-serialized parameters.</summary>
    public ValueTask TriggerEventAsync<T>(string name, T parameters, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        ImmutableDictionary<string, JsonElement> values = JsonSerializer.SerializeToElement(parameters).EnumerateObject().ToImmutableDictionary(property => property.Name, property => property.Value.Clone(), StringComparer.Ordinal);
        return _simulator.TriggerEventAsync(new SimulatorEvent(name, values), cancellationToken);
    }

    /// <summary>Resets simulator state and invalidates delayed work from the previous generation.</summary>
    public ValueTask ResetAsync(CancellationToken cancellationToken = default)
    {
        return _simulator.ResetAsync(cancellationToken);
    }

    /// <summary>Sets a declared simulator variable through the serialized actor control queue.</summary>
    public ValueTask SetVariableAsync<T>(string name, T value, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        JsonElement json = JsonSerializer.SerializeToElement(value);
        return _simulator.SetVariableAsync(name, json, cancellationToken);
    }

    /// <summary>Enables or disables one fault declared in this simulator's profile.</summary>
    public ValueTask SetFaultEnabledAsync(string faultId, bool enabled, CancellationToken cancellationToken = default)
    {
        return _simulator.SetFaultEnabledAsync(faultId, enabled, cancellationToken);
    }

    /// <summary>Waits for a webhook event to reach the requested delivery status.</summary>
    public async ValueTask<PluginActionHistoryEntry> WaitForWebhookAsync(string eventName, string status, TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(eventName);
        ArgumentException.ThrowIfNullOrWhiteSpace(status);
        ValidateTimeout(timeout);
        using CancellationTokenSource timeoutSource = new(timeout);
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(timeoutSource.Token, cancellationToken);
        long sequence = 0;
        try
        {
            while (true)
            {
                ImmutableArray<PluginActionHistoryEntry> history = _simulator.GetPluginActionHistory("action.webhook.enqueue");
                PluginActionHistoryEntry? match = history.LastOrDefault(entry => entry.Sequence > sequence &&
                    StringComparer.Ordinal.Equals(entry.ActionIdName, eventName) && StringComparer.Ordinal.Equals(entry.Status, status));
                if (match is not null) return match;
                sequence = history.IsDefaultOrEmpty ? sequence : Math.Max(sequence, history[^1].Sequence);
                await _simulator.WaitForPluginActionHistoryChangeAsync("action.webhook.enqueue", sequence, linked.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (timeoutSource.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            throw Failure($"Timed out waiting for webhook '{eventName}' to reach '{status}'.");
        }
    }

    /// <summary>Asserts the retained number of successful webhook deliveries for an event.</summary>
    public void VerifyWebhookDelivered(string eventName, Times times)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(eventName);
        ArgumentNullException.ThrowIfNull(times);
        int count = _simulator.GetPluginActionHistory("action.webhook.enqueue").Count(entry =>
            StringComparer.Ordinal.Equals(entry.ActionIdName, eventName) && entry.Status is "Delivered" or "DuplicateDelivered");
        if (!times.Matches(count)) throw Failure($"Webhook '{eventName}' expected {times}, actual successful delivery count was {count}.");
    }

    /// <summary>Waits for a state reached after the host's readiness barrier.</summary>
    public ValueTask<SimulatorSnapshot> WaitForStateAsync(string state, TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        return WaitForStateAsync(state, timeout, TimeProvider.System, cancellationToken);
    }

    /// <summary>Waits for a state using the supplied clock and the host's readiness barrier.</summary>
    public async ValueTask<SimulatorSnapshot> WaitForStateAsync(string state, TimeSpan timeout, TimeProvider timeProvider, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(state);
        ValidateTimeout(timeout);
        ArgumentNullException.ThrowIfNull(timeProvider);
        using CancellationTokenSource timeoutSource = new CancellationTokenSource(timeout, timeProvider);
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(timeoutSource.Token, cancellationToken);
        long sequence = _historyStartSequence;
        try
        {
            while (true)
            {
                if (StringComparer.Ordinal.Equals(_simulator.Snapshot.State, state))
                {
                    return _simulator.Snapshot;
                }

                EngineTraceSnapshot history = _host.GetHistorySince(sequence);
                sequence = history.LatestSequence;
                if (StringComparer.Ordinal.Equals(_simulator.Snapshot.State, state))
                {
                    return _simulator.Snapshot;
                }

                await _host.WaitForTraceChangeAsync(sequence, linked.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (timeoutSource.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            throw Failure($"Timed out waiting for simulator state '{state}'.");
        }
    }

    /// <summary>Waits until a named rule-match diagnostic is retained in session history.</summary>
    public async ValueTask<EngineTraceRecord> WaitForRuleAsync(string ruleId, TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        return await WaitForRuleAsync(ruleId, timeout, TimeProvider.System, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Waits for a rule match using the supplied clock.</summary>
    public async ValueTask<EngineTraceRecord> WaitForRuleAsync(string ruleId, TimeSpan timeout, TimeProvider timeProvider, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ruleId);
        ValidateTimeout(timeout);
        ArgumentNullException.ThrowIfNull(timeProvider);
        using CancellationTokenSource timeoutSource = new CancellationTokenSource(timeout, timeProvider);
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(timeoutSource.Token, cancellationToken);
        long sequence = _historyStartSequence;
        try
        {
            while (true)
            {
                EngineTraceSnapshot history = _host.GetHistorySince(sequence);
                EngineTraceRecord? match = history.Records.FirstOrDefault(record => record.Sequence > _historyStartSequence &&
                    record.Diagnostic?.Code == MatchedRuleCode &&
                    StringComparer.Ordinal.Equals(ParseRuleId(record.Diagnostic.Message), ruleId));
                if (match is not null)
                {
                    return match;
                }

                sequence = history.LatestSequence;
                await _host.WaitForTraceChangeAsync(sequence, linked.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (timeoutSource.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            throw Failure($"Timed out waiting for rule '{ruleId}' to match.");
        }
    }

    /// <summary>Checks current behavior state.</summary>
    public void VerifyState(string expected)
    {
        if (!StringComparer.Ordinal.Equals(expected, Snapshot.State))
        {
            throw Failure($"Expected state '{expected}', actual state was '{Snapshot.State}'.");
        }
    }

    /// <summary>Checks a JSON variable by deserializing it to the requested BCL type.</summary>
    public void VerifyVariable<T>(string name, T expected)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (!Snapshot.Variables.TryGetValue(name, out JsonElement actual))
        {
            throw Failure($"Variable '{name}' is not declared.");
        }

        T? value = actual.Deserialize<T>();
        if (!EqualityComparer<T>.Default.Equals(expected, value))
        {
            throw Failure($"Variable '{name}' expected '{expected}', actual value was '{actual.GetRawText()}'.");
        }
    }

    /// <summary>Checks a rule's occurrence count in complete retained history since host readiness.</summary>
    public void VerifyRuleMatched(string ruleId, Times times)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ruleId);
        ArgumentNullException.ThrowIfNull(times);
        EngineTraceSnapshot history = _host.GetHistorySince(_historyStartSequence);
        int count = history.Records.Count(record => record.Sequence > _historyStartSequence &&
            record.Diagnostic?.Code == MatchedRuleCode &&
            StringComparer.Ordinal.Equals(ParseRuleId(record.Diagnostic.Message), ruleId));
        if (!times.Matches(count))
        {
            throw Failure($"Rule '{ruleId}' expected {times}, actual match count was {count}.");
        }
    }

    /// <summary>Verifies an ordered subsequence (or exact sequence) of metadata-only trace records.</summary>
    public void VerifySequence(IReadOnlyList<TraceExpectation> expected, bool exact = false)
    {
        ArgumentNullException.ThrowIfNull(expected);
        EngineTraceSnapshot history = _host.GetHistorySince(_historyStartSequence);
        EngineTraceRecord[] actual = history.Records.Where(record => record.Sequence > _historyStartSequence && record.SimulatorId == Id).ToArray();
        if (exact)
        {
            if (actual.Length != expected.Count || actual.Where((record, index) => !expected[index].Matches(record)).Any())
            {
                throw Failure($"Expected exact trace sequence [{string.Join(", ", expected)}], actual kinds were [{string.Join(", ", actual.Select(record => record.Kind))}].");
            }

            return;
        }

        int index = 0;
        foreach (EngineTraceRecord? record in actual)
        {
            if (index < expected.Count && expected[index].Matches(record))
            {
                index++;
            }
        }

        if (index != expected.Count)
        {
            throw Failure($"Expected ordered trace sequence [{string.Join(", ", expected)}], actual kinds were [{string.Join(", ", actual.Select(record => record.Kind))}].");
        }
    }

    private SimulationAssertionException Failure(string message)
    {
        IEnumerable<string> tail = _host.GetTraceSnapshot().Records.TakeLast(12)
            .Select(record => $"#{record.Sequence} {record.Kind} simulator={record.SimulatorId ?? "-"} diagnostic={record.Diagnostic?.Code ?? "-"}");
        return new SimulationAssertionException($"{message} Simulator '{Id}' is in state '{Snapshot.State}'. Trace tail: {string.Join(" | ", tail)}");
    }

    private static string? ParseRuleId(string message)
    {
        const string prefix = "Behavior rule matched: ";
        return message.StartsWith(prefix, StringComparison.Ordinal) ? message[prefix.Length..] : null;
    }

    private static void ValidateTimeout(TimeSpan timeout)
    {
        if (timeout <= TimeSpan.Zero || timeout > TimeSpan.FromMinutes(10))
        {
            throw new ArgumentOutOfRangeException(nameof(timeout));
        }
    }
}
