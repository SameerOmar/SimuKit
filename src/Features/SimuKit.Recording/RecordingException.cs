// -----------------------------------------------------------------------
//  <copyright file="RecordingException.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Recording;

/// <summary>Safe recording or replay failure identified by a stable code.</summary>
public sealed class RecordingException : Exception
{
    /// <summary>Creates an exception with a non-sensitive stable code and message.</summary>
    public RecordingException(string code, string message) : base(message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        Code = code;
    }

    /// <summary>Stable failure code.</summary>
    public string Code { get; }
}
