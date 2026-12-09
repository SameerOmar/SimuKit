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

/// <summary>Validated workspace with fully loaded device profiles and original immutable JSON snapshots.</summary>
public sealed class WorkspaceConfiguration
{
    internal WorkspaceConfiguration(
        string sourcePath,
        string workspaceRoot,
        SimulationDefinition definition,
        JsonElement sourceDocument,
        ImmutableArray<LoadedDeviceProfile> devices)
    {
        SourcePath = sourcePath;
        WorkspaceRoot = workspaceRoot;
        Definition = definition;
        SourceDocument = sourceDocument.Clone();
        Devices = devices;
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

    /// <summary>Immutable workspace name, schema version, and device selections.</summary>
    public SimulationDefinition Definition
    {
        get;
    }

    /// <summary>Immutable merged JSON snapshot after overrides and before device files are opened.</summary>
    public JsonElement SourceDocument
    {
        get;
    }

    /// <summary>Loaded immutable profile snapshots in workspace declaration order.</summary>
    public ImmutableArray<LoadedDeviceProfile> Devices
    {
        get;
    }
}

/// <summary>Validated device selection paired with its full immutable profile document.</summary>
public sealed class LoadedDeviceProfile
{
    internal LoadedDeviceProfile(string sourcePath, string profileReference, DeviceDefinition definition, JsonElement sourceDocument)
    {
        SourcePath = sourcePath;
        ProfileReference = profileReference;
        Definition = definition;
        SourceDocument = sourceDocument.Clone();
    }

    /// <summary>Absolute path of the loaded device profile.</summary>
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
    public DeviceDefinition Definition
    {
        get;
    }

    /// <summary>Full validated profile JSON, including rule/event/fault data owned by later phases.</summary>
    public JsonElement SourceDocument
    {
        get;
    }
}
