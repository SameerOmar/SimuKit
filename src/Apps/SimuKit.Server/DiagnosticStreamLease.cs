// -----------------------------------------------------------------------
//  <copyright file="DiagnosticStreamLease.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Server;

internal sealed class DiagnosticStreamLease(SemaphoreSlim global, SemaphoreSlim owner) : IDisposable
{
    public void Dispose()
    {
        owner.Release();
        global.Release();
    }
}
