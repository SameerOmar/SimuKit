// -----------------------------------------------------------------------
//  <copyright file="StudioSimulatorSnapshot.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Text.Json;

namespace SimuKit.Studio.Core;

/// <summary>Runtime state for one simulation simulator without exposing mutable engine internals.</summary>
public sealed record StudioSimulatorSnapshot(string Id, string Name, string State, string Endpoint, ImmutableDictionary<string, JsonElement> Variables,
    ImmutableArray<string> Events, ImmutableArray<StudioFaultSnapshot> Faults, bool IsRunning = true);
