# Contributing

Contributions should preserve the Modular Microkernel boundaries and follow the repository [AGENTS.md](../AGENTS.md). Implement only the scoped change, read the relevant architecture documents, and update contracts, schemas, examples, tests and `docs/implementation-status.md` together when behavior changes.

## Local workflow

1. Use the pinned .NET 10 SDK (`global.json`) and restore the intended solution/filter.
2. Add tests alongside implementation. Use real loopback HTTP and OS serial tests when the feature requires them; mark unsupported hardware/provider cases skipped with the actual reason. Never silently simulate an OS-level test.
3. Run applicable checks:

   ```powershell
   dotnet restore SimuKit.sln
   dotnet build SimuKit.sln -c Release --no-restore
   dotnet test SimuKit.sln -c Release --no-build
   dotnet restore SimuKit.Headless.slnf
   dotnet build SimuKit.Headless.slnf -c Release --no-restore
   dotnet test SimuKit.Headless.slnf -c Release --no-build
   git diff --check
   ```

   On non-Windows systems use the headless filter; WPF is Windows-only. Run phase-specific commands from `codex/PHASES.md`, and report commands not run.
4. Update `docs/implementation-status.md` with actual command results, skips, limitations, unresolved issues and acceptance evidence. Do not label an unexecuted check as passing.
5. Submit a focused change with a clear commit/PR description. Include an ADR when an architectural contract must change.

## Engineering constraints

- C#/.NET 10, nullable and warnings-as-errors, central package management, deterministic builds, XML docs for public APIs, and one public class per file.
- Keep Engine, Abstractions and framework-independent tests free of WPF and concrete plugin references. Composition roots alone select concrete plugins.
- JSON profiles are immutable after validation; validate semantics before allocating resources. Never load code because a profile requested it.
- Honor cancellation, bounded queues/payloads/histories, async disposal and rollback. Never hold locks across external I/O.
- Default to loopback, avoid secrets in logs, restrict file paths, and do not silently install providers or drivers.

The repository is licensed under Apache-2.0; third-party tools and dependencies retain their own licenses. See [LICENSE](../LICENSE) and [security/release guidance](10-security-release.md). No Code of Conduct or separate security-advisory response SLA is currently published; report sensitive issues privately to the repository maintainers rather than opening a public issue with exploit details.
