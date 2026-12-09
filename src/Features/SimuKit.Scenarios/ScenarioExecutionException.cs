// -----------------------------------------------------------------------
//  <copyright file="ScenarioExecutionException.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Scenarios;

internal sealed class ScenarioExecutionException : Exception
{
    public ScenarioExecutionException(string code) : base(code) => Code = code;

    public string Code { get; }
}
