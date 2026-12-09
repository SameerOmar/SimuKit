// -----------------------------------------------------------------------
//  <copyright file="IStudioPublisher.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Studio.Core;

/// <summary>Creates a portable copy of the already-built Studio application without changing system state.</summary>
public interface IStudioPublisher
{
    /// <summary>Copies the current application deployment to a portable child directory.</summary>
    Task<string> PublishPortableAsync(string destinationRoot, CancellationToken cancellationToken = default);
}
