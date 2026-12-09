// -----------------------------------------------------------------------
//  <copyright file="ScenarioVariableScope.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Text.Json;

namespace SimuKit.Scenarios;

internal sealed class ScenarioVariableScope
{
    private readonly object _gate = new object();
    private readonly Dictionary<string, JsonElement> _values;

    public ScenarioVariableScope(IEnumerable<KeyValuePair<string, JsonElement>> values)
    {
        _values = values.ToDictionary(pair => pair.Key, pair => pair.Value.Clone(), StringComparer.Ordinal);
    }

    public bool TryGet(string name, out JsonElement value)
    {
        lock (_gate)
        {
            if (_values.TryGetValue(name, out JsonElement existing))
            {
                value = existing.Clone();
                return true;
            }
        }

        value = default;
        return false;
    }

    public void Set(string name, JsonElement value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        lock (_gate)
        {
            _values[name] = value.Clone();
        }
    }

    public ScenarioVariableScope Clone() => new ScenarioVariableScope(Snapshot());

    public ImmutableDictionary<string, JsonElement> Snapshot()
    {
        lock (_gate)
        {
            return _values.ToImmutableDictionary(pair => pair.Key, pair => pair.Value.Clone(), StringComparer.Ordinal);
        }
    }
}
