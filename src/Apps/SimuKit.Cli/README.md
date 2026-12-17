# SimuKit CLI

The standalone .NET 10 command line app composes existing SimuKit configuration, plugin, engine, scenario, and recording APIs. It does not add a second runtime implementation or load plugin assemblies from profiles or manifests.

Run `SimuKit.Cli --help` for command syntax. The main flows are:

- `validate <workspace.json>` loads the workspace and every referenced simulator profile without starting resources.
- `run <workspace.json>` starts one session, prints a readiness record with endpoint addresses, and shuts down cleanly on Ctrl+C. `--stdin-cancel` accepts byte `0x03` on redirected input for process automation.
- `plugins list|validate` reports statically registered extensions or validates manifest data without executing its entry assembly.
- `providers list|doctor` reports registered virtual-port providers and checks the selected provider's current availability.
- `scenario run <scenario.json> --workspace <workspace.json>` runs a validated scenario against a ready session and maps assertion failure to exit code 5.
- `record` starts the P15 loopback TCP proxy. The upstream is explicit, listener is loopback-only, and payload bytes are excluded unless `--include-payload` is supplied.
- `replay` validates a P15 JSONL capture and performs one request-matched or exact-sequence exchange. It prints returned response bytes as hexadecimal.

Use `--json` for structured output. Exit codes are 0 success, 2 invalid configuration/capture, 3 unavailable provider/dependency, 4 usage/startup/runtime failure, 5 scenario assertion failure, and 130 interruption. No command installs drivers or loads untrusted executable plugins.
