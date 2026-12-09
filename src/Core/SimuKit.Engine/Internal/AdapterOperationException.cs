// -----------------------------------------------------------------------
//  <copyright file="AdapterOperationException.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Engine.Internal;

internal sealed class AdapterOperationException(string code, string message, Exception innerException) : Exception(message, innerException)
{
    public string Code { get; } = code;
}
