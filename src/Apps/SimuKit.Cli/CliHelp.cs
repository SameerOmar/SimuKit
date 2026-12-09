// -----------------------------------------------------------------------
//  <copyright file="CliHelp.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

namespace SimuKit.Cli;

internal static class CliHelp
{
    public const string Text = """
        SimuKit CLI

        simukit validate <workspace.json> [--json]
        simukit run <workspace.json> [--json] [--stdin-cancel]
        simukit plugins list [--json]
        simukit plugins validate <plugin.manifest.json> [--json]
        simukit providers list [--json]
        simukit providers doctor [provider-id] [--json]
        simukit scenario run <scenario.json> --workspace <workspace.json> [--json]
        simukit record <capture.jsonl> --upstream <ip:port> [--listen <loopback-ip:port>] [--include-payload] [--allow-remote-upstream]
        simukit replay <capture.jsonl> --request <hex> [--connection <id>] [--match exact|request] [--json]

        Run and record stop on Ctrl+C. For redirected process control, run accepts --stdin-cancel and stops when byte 0x03 is written to standard input.
        Exit codes: 0 success, 2 invalid configuration, 3 missing dependency/provider, 4 startup/runtime/usage failure, 5 scenario assertion failure, 130 interrupted.
        """;
}
