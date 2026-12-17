// -----------------------------------------------------------------------
//  <copyright file="FaultPipeline.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Text.Json;
using SimuKit.Abstractions.Models;
using SimuKit.Abstractions.Plugins;

namespace SimuKit.Engine.Internal;

/// <summary>Applies registered, deterministic profile faults after behavior state commits.</summary>
internal sealed class FaultPipeline : IAsyncDisposable
{
    private readonly Fault[] _initialFaults;
    private Fault[] _faults;
    private readonly Dictionary<string, long> _occurrences = new(StringComparer.Ordinal);
    private readonly ulong _seed;
    private ulong _randomState;

    private FaultPipeline(Fault[] faults, uint configuredSeed, string simulatorId)
    {
        _initialFaults = faults;
        _faults = (Fault[])faults.Clone();
        _seed = StableSeed(configuredSeed, simulatorId);
        _randomState = _seed;
    }

    public static async ValueTask<FaultPipeline> CreateAsync(JsonElement profile, string simulatorId, IExtensionResolver resolver,
        ExtensionContext context, CancellationToken cancellationToken)
    {
        uint configuredSeed = profile.TryGetProperty("behavior", out JsonElement behavior) && behavior.TryGetProperty("seed", out JsonElement seedValue) && seedValue.TryGetInt32(out int value) ? unchecked((uint)value) : 1u;
        List<Fault> faults = [];
        try
        {
            if (profile.TryGetProperty("faults", out JsonElement entries) && entries.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement entry in entries.EnumerateArray())
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    Fault fault = Fault.Parse(entry);
                    fault.Strategy = resolver.Create<IFaultInjectionStrategy>(fault.StrategyId, fault.Settings, context);
                    faults.Add(fault);
                }
            }

            return new FaultPipeline(faults.ToArray(), configuredSeed, simulatorId);
        }
        catch
        {
            foreach (Fault fault in faults)
            {
                if (fault.Strategy is not null) await fault.Strategy.DisposeAsync().ConfigureAwait(false);
            }

            throw;
        }
    }

    public void Reset()
    {
        _occurrences.Clear();
        _randomState = _seed;
        _faults = (Fault[])_initialFaults.Clone();
    }

    public bool SetEnabled(string faultId, bool enabled)
    {
        for (int index = 0; index < _faults.Length; index++)
        {
            if (!StringComparer.Ordinal.Equals(_faults[index].ProfileId, faultId)) continue;
            _faults[index] = _faults[index] with { Enabled = enabled };
            return true;
        }

        return false;
    }

    public IReadOnlyList<TransportEnvelope> Apply(string simulatorId, string? ruleId, IReadOnlyList<TransportEnvelope> outgoing,
        Func<string, string?, int?, bool> supports, Action<string, string?, int?> record, string? correlationId)
    {
        if (ruleId is null || outgoing.Count == 0) return outgoing;
        long occurrence = _occurrences.TryGetValue(ruleId, out long count) ? checked(count + 1) : 1;
        _occurrences[ruleId] = occurrence;
        ImmutableArray<TransportEnvelope> responses = outgoing.ToImmutableArray();
        foreach (Fault fault in _faults)
        {
            if (!fault.Enabled || !StringComparer.Ordinal.Equals(fault.RuleId, ruleId) || (fault.Occurrence is { } expected && expected != occurrence) || NextProbability() >= fault.Probability) continue;
            FaultDecision decision = fault.Strategy!.Evaluate(new FaultContext(simulatorId, fault.ProfileId, ruleId, occurrence, correlationId, responses), fault.Settings);
            if (decision.Outgoing.IsDefault) throw new InvalidOperationException($"Fault '{fault.ProfileId}' returned an uninitialized envelope list.");
            if (decision.DelayMilliseconds is < 0 or > 86_400_000) throw new InvalidOperationException($"Fault '{fault.ProfileId}' returned an invalid delay.");
            if (decision.Outgoing.Length > 4096) throw new InvalidOperationException($"Fault '{fault.ProfileId}' exceeded the outbound envelope limit.");
            if (decision.RequestDisconnect && !supports("disconnect", correlationId, null))
            {
                record("FAULT_CAPABILITY_UNSUPPORTED", correlationId, null);
            }
            else if (decision.RequestDisconnect)
            {
                record("FAULT_DISCONNECT_REQUESTED", correlationId, null);
            }

            responses = decision.Outgoing;
            if (decision.DelayMilliseconds > 0)
            {
                responses = responses.Select(response =>
                {
                    int current = response.Metadata.TryGetValue("simukit.send.delayMs", out string? text) && int.TryParse(text, out int parsed) ? parsed : 0;
                    int delay = checked(current + decision.DelayMilliseconds);
                    return new TransportEnvelope(response.EndpointId, response.Payload.AsSpan(), response.ConnectionId, response.CorrelationId, response.Timestamp,
                        response.Metadata.SetItem("simukit.send.delayMs", delay.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                }).ToImmutableArray();
            }

            string outcome = decision.OutcomeCode is "FaultDropped" or "FaultDelayed" or "FaultCorrupted" or "FaultFragmented" ? decision.OutcomeCode : "FaultStrategyApplied";
            record(outcome, correlationId, null);
        }

        return responses;
    }

    public async ValueTask DisposeAsync()
    {
        List<Exception>? failures = null;
        foreach (Fault fault in _initialFaults)
        {
            if (fault.Strategy is null) continue;
            try { await fault.Strategy.DisposeAsync().ConfigureAwait(false); }
            catch (Exception exception) { (failures ??= []).Add(exception); }
        }

        if (failures is not null) throw new AggregateException("Fault strategies failed to dispose.", failures);
    }

    private double NextProbability()
    {
        ulong value = _randomState;
        value ^= value >> 12; value ^= value << 25; value ^= value >> 27; _randomState = value;
        return ((value * 2685821657736338717UL) >> 11) * (1.0 / 9007199254740992.0);
    }

    private static ulong StableSeed(uint configuredSeed, string simulatorId)
    {
        ulong hash = 14695981039346656037UL ^ configuredSeed;
        foreach (char character in simulatorId) { hash ^= character; hash *= 1099511628211UL; }
        return hash == 0 ? 0x9E3779B97F4A7C15UL : hash;
    }

    private sealed record Fault(string ProfileId, string StrategyId, JsonElement Settings, bool Enabled, string? RuleId, long? Occurrence, double Probability)
    {
        public IFaultInjectionStrategy? Strategy { get; set; }

        public static Fault Parse(JsonElement element)
        {
            string strategyId = element.GetProperty("action").GetProperty("plugin").GetString() ?? string.Empty;
            string profileId = element.GetProperty("id").GetString() ?? string.Empty;
            JsonElement settings = element.GetProperty("action").TryGetProperty("settings", out JsonElement value) ? value.Clone() : EmptyObject();
            JsonElement trigger = element.TryGetProperty("trigger", out JsonElement triggerValue) ? triggerValue : default;
            string? stage = element.TryGetProperty("stage", out JsonElement stageValue) ? stageValue.GetString() : "outbound";
            double probability = trigger.ValueKind == JsonValueKind.Object && trigger.TryGetProperty("probability", out JsonElement probabilityValue) ? probabilityValue.GetDouble() : 1d;
            string? ruleId = trigger.ValueKind == JsonValueKind.Object && trigger.TryGetProperty("ruleId", out JsonElement rule) ? rule.GetString() : null;
            long? occurrence = trigger.ValueKind == JsonValueKind.Object && trigger.TryGetProperty("occurrence", out JsonElement occurrenceValue) ? occurrenceValue.GetInt64() : null;
            if (stage is not ("outbound" or "send")) throw new InvalidOperationException($"Fault '{profileId}' uses unsupported stage '{stage}'.");
            if (string.IsNullOrWhiteSpace(ruleId)) throw new InvalidOperationException($"Fault '{profileId}' requires a trigger.ruleId.");
            if (!double.IsFinite(probability) || probability is < 0 or > 1) throw new InvalidOperationException($"Fault '{profileId}' probability must be between zero and one.");
            if (occurrence is <= 0) throw new InvalidOperationException($"Fault '{profileId}' occurrence must be positive.");
            return new Fault(profileId, strategyId, settings, !element.TryGetProperty("enabled", out JsonElement enabled) || enabled.GetBoolean(), ruleId, occurrence, probability);
        }

        private static JsonElement EmptyObject()
        {
            using JsonDocument document = JsonDocument.Parse("{}");
            return document.RootElement.Clone();
        }
    }
}
