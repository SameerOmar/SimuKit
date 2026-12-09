// -----------------------------------------------------------------------
//  <copyright file="ScenarioActionFailedException.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Scenarios;

internal sealed class ScenarioActionFailedException : Exception
{
    public ScenarioActionFailedException(string code) : base(code) => Code = code;

    public string Code { get; }
}
