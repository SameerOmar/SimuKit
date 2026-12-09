// -----------------------------------------------------------------------
//  <copyright file="FaultPipeline.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Text.Json;
using SimuKit.Abstractions.Models;

namespace SimuKit.Engine.Internal;

/// <summary>Applies bounded, deterministic profile faults after behavior state commits.</summary>
internal sealed class FaultPipeline
{
    private readonly Fault[] _initialFaults;
    private Fault[] _faults;
    private readonly Dictionary<string, long> _occurrences = new(StringComparer.Ordinal);
    private readonly ulong _seed;
    private ulong _randomState;

    public FaultPipeline(JsonElement profile, string deviceId)
    {
        uint configuredSeed = profile.TryGetProperty("behavior", out JsonElement behavior) && behavior.TryGetProperty("seed", out JsonElement seedValue) && seedValue.TryGetInt32(out int value) ? unchecked((uint)value) : 1u;
        _seed = StableSeed(configuredSeed, deviceId);
        _randomState = _seed;
        _initialFaults = profile.TryGetProperty("faults", out JsonElement faults) && faults.ValueKind == JsonValueKind.Array
            ? faults.EnumerateArray().Select(Fault.Parse).ToArray()
            : [];
        _faults = (Fault[])_initialFaults.Clone();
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
            if (!StringComparer.Ordinal.Equals(_faults[index].ProfileId, faultId))
            {
                continue;
            }

            _faults[index] = _faults[index] with { Enabled = enabled };
            return true;
        }

        return false;
    }

    public IReadOnlyList<TransportEnvelope> Apply(string? ruleId, IReadOnlyList<TransportEnvelope> outgoing,
        Func<string, string?, int?, bool> supports, Action<string, string?, int?> record, string? correlationId)
    {
        if (ruleId is null || outgoing.Count == 0)
        {
            return outgoing;
        }

        long occurrence = _occurrences.TryGetValue(ruleId, out long count) ? count + 1 : 1;
        _occurrences[ruleId] = occurrence;
        List<TransportEnvelope> responses = outgoing.ToList();
        foreach (Fault fault in _faults)
        {
            if (!fault.Enabled || !StringComparer.Ordinal.Equals(fault.RuleId, ruleId) || (fault.Occurrence is { } expected && expected != occurrence))
            {
                continue;
            }

            if (NextProbability() >= fault.Probability)
            {
                continue;
            }

            if (fault.StrategyId == "fault.disconnect")
            {
                if (!supports("disconnect", correlationId, null))
                {
                    record("FAULT_CAPABILITY_UNSUPPORTED", correlationId, null);
                }
                else
                {
                    record("FAULT_DISCONNECT_REQUESTED", correlationId, null);
                }

                continue;
            }

            if (fault.StrategyId == "fault.drop" || fault.StrategyId == "fault.timeout")
            {
                record("FaultDropped", correlationId, responses.Sum(static item => item.Payload.Length));
                return [];
            }

            if (fault.StrategyId == "fault.delay")
            {
                for (int index = 0; index < responses.Count; index++)
                {
                    TransportEnvelope response = responses[index];
                    int existingDelay = response.Metadata.TryGetValue("simukit.send.delayMs", out string? text) && int.TryParse(text, out int ms) ? ms : 0;
                    int delay = checked(existingDelay + fault.DurationMs);
                    ImmutableDictionary<string, string> metadata = response.Metadata.SetItem("simukit.send.delayMs", delay.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    responses[index] = new TransportEnvelope(response.EndpointId, response.Payload.AsSpan(), response.ConnectionId, response.CorrelationId, response.Timestamp, metadata);
                }

                record("FaultDelayed", correlationId, null);
            }
            else if (fault.StrategyId == "fault.corrupt")
            {
                for (int index = 0; index < responses.Count; index++)
                {
                    TransportEnvelope response = responses[index];
                    if (response.Payload.Length == 0)
                    {
                        continue;
                    }

                    byte[] bytes = response.Payload.ToArray();
                    int offset = Math.Min(fault.Offset, bytes.Length - 1);
                    bytes[offset] ^= fault.Xor;
                    responses[index] = new TransportEnvelope(response.EndpointId, bytes, response.ConnectionId, response.CorrelationId, response.Timestamp, response.Metadata);
                }

                record("FaultCorrupted", correlationId, null);
            }
            else if (fault.StrategyId == "fault.fragment")
            {
                List<TransportEnvelope> fragments = new List<TransportEnvelope>();
                foreach (TransportEnvelope? response in responses)
                {
                    for (int offset = 0; offset < response.Payload.Length; offset += fault.FragmentBytes)
                    {
                        int length = Math.Min(fault.FragmentBytes, response.Payload.Length - offset);
                        fragments.Add(new TransportEnvelope(response.EndpointId, response.Payload.AsSpan(offset, length), response.ConnectionId, response.CorrelationId, response.Timestamp, response.Metadata));
                    }
                }

                responses = fragments;
                record("FaultFragmented", correlationId, null);
            }
            else
            {
                throw new InvalidOperationException($"Unknown fault strategy '{fault.StrategyId}'.");
            }
        }

        return responses;
    }

    private double NextProbability()
    {
        ulong value = _randomState;
        value ^= value >> 12;
        value ^= value << 25;
        value ^= value >> 27;
        _randomState = value;
        ulong sample = value * 2685821657736338717UL;
        return (sample >> 11) * (1.0 / 9007199254740992.0);
    }

    private static ulong StableSeed(uint configuredSeed, string deviceId)
    {
        ulong hash = 14695981039346656037UL ^ configuredSeed;
        foreach (char character in deviceId)
        {
            hash ^= character;
            hash *= 1099511628211UL;
        }

        return hash == 0 ? 0x9E3779B97F4A7C15UL : hash;
    }

    private sealed record Fault(string ProfileId, string StrategyId, bool Enabled, string? RuleId, long? Occurrence, double Probability, int DurationMs, int Offset, byte Xor, int FragmentBytes)
    {
        public static Fault Parse(JsonElement element)
        {
            string id = element.GetProperty("action").GetProperty("plugin").GetString() ?? string.Empty;
            string profileId = element.GetProperty("id").GetString() ?? string.Empty;
            JsonElement settings = element.GetProperty("action").TryGetProperty("settings", out JsonElement value) ? value : default;
            JsonElement trigger = element.TryGetProperty("trigger", out JsonElement triggerValue) ? triggerValue : default;
            string? stage = element.TryGetProperty("stage", out JsonElement stageValue) ? stageValue.GetString() : "outbound";
            double probability = trigger.ValueKind == JsonValueKind.Object && trigger.TryGetProperty("probability", out JsonElement probabilityValue) ? probabilityValue.GetDouble() : 1d;
            byte xor = settings.ValueKind == JsonValueKind.Object && settings.TryGetProperty("xor", out JsonElement xorValue) ? checked((byte)xorValue.GetInt32()) : (byte)1;
            string? ruleId = trigger.ValueKind == JsonValueKind.Object && trigger.TryGetProperty("ruleId", out JsonElement rule) ? rule.GetString() : null;
            long? occurrenceNumber = trigger.ValueKind == JsonValueKind.Object && trigger.TryGetProperty("occurrence", out JsonElement occurrence) ? occurrence.GetInt64() : (long?)null;
            int durationMs = settings.ValueKind == JsonValueKind.Object && settings.TryGetProperty("durationMs", out JsonElement duration) ? duration.GetInt32() : 0;
            int offsetBytes = settings.ValueKind == JsonValueKind.Object && settings.TryGetProperty("offset", out JsonElement offset) ? offset.GetInt32() : 0;
            int fragmentSize = settings.ValueKind == JsonValueKind.Object && settings.TryGetProperty("fragmentBytes", out JsonElement fragmentBytes) ? fragmentBytes.GetInt32() : 1;
            if (id is not ("fault.delay" or "fault.drop" or "fault.timeout" or "fault.corrupt" or "fault.fragment" or "fault.disconnect"))
            {
                throw new InvalidOperationException($"Unknown fault strategy '{id}'.");
            }

            if (stage is not ("outbound" or "send"))
            {
                throw new InvalidOperationException($"Fault '{id}' uses unsupported stage '{stage}'.");
            }

            if (string.IsNullOrWhiteSpace(ruleId))
            {
                throw new InvalidOperationException($"Fault '{id}' requires a trigger.ruleId.");
            }

            if (!double.IsFinite(probability) || probability is < 0 or > 1)
            {
                throw new InvalidOperationException($"Fault '{id}' probability must be between zero and one.");
            }

            if (occurrenceNumber is <= 0)
            {
                throw new InvalidOperationException($"Fault '{id}' occurrence must be positive.");
            }

            if (durationMs is < 0 or > 86_400_000)
            {
                throw new InvalidOperationException($"Fault '{id}' durationMs is outside the supported range.");
            }

            if (offsetBytes is < 0 or > 1_048_576)
            {
                throw new InvalidOperationException($"Fault '{id}' offset is outside the supported range.");
            }

            if (fragmentSize is < 1 or > 1_048_576)
            {
                throw new InvalidOperationException($"Fault '{id}' fragmentBytes is outside the supported range.");
            }

            return new Fault(profileId, id, !element.TryGetProperty("enabled", out JsonElement enabled) || enabled.GetBoolean(),
                ruleId,
                occurrenceNumber,
                probability,
                durationMs,
                offsetBytes,
                xor,
                fragmentSize);
        }
    }
}
