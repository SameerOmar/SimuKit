// -----------------------------------------------------------------------
//  <copyright file="WorkspaceConfiguration.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Text.Json;
using SimuKit.Abstractions.Models;

namespace SimuKit.Configuration;

/// <summary>Validated workspace with fully loaded simulator profiles and original immutable JSON snapshots.</summary>
public sealed class WorkspaceConfiguration
{
    internal WorkspaceConfiguration(
        string sourcePath,
        string workspaceRoot,
        SimulationDefinition definition,
        JsonElement sourceDocument,
        ImmutableArray<LoadedSimulatorProfile> simulators)
    {
        SourcePath = sourcePath;
        WorkspaceRoot = workspaceRoot;
        Definition = definition;
        SourceDocument = sourceDocument.Clone();
        Simulators = simulators;
    }

    /// <summary>Absolute path of the workspace source.</summary>
    public string SourcePath
    {
        get;
    }

    /// <summary>Resolved workspace root used for relative paths.</summary>
    public string WorkspaceRoot
    {
        get;
    }

    /// <summary>Immutable workspace name, schema version, and simulator selections.</summary>
    public SimulationDefinition Definition
    {
        get;
    }

    /// <summary>Immutable merged JSON snapshot after overrides and before simulator files are opened.</summary>
    public JsonElement SourceDocument
    {
        get;
    }

    /// <summary>Loaded immutable profile snapshots in workspace declaration order.</summary>
    public ImmutableArray<LoadedSimulatorProfile> Simulators
    {
        get;
    }
}

/// <summary>Validated simulator selection paired with its full immutable profile document.</summary>
public sealed class LoadedSimulatorProfile
{
    internal LoadedSimulatorProfile(string sourcePath, string profileReference, SimulatorDefinition definition, JsonElement sourceDocument)
    {
        SourcePath = sourcePath;
        ProfileReference = profileReference;
        Definition = definition;
        SourceDocument = sourceDocument.Clone();
    }

    /// <summary>Absolute path of the loaded simulator profile.</summary>
    public string SourcePath
    {
        get;
    }

    /// <summary>Profile path as declared in the workspace.</summary>
    public string ProfileReference
    {
        get;
    }

    /// <summary>Immutable common transport, protocol, framing, behavior, and enabled selection.</summary>
    public SimulatorDefinition Definition
    {
        get;
    }

    /// <summary>Full validated profile JSON, including rule/event/fault data owned by later phases.</summary>
    public JsonElement SourceDocument
    {
        get;
    }
}
