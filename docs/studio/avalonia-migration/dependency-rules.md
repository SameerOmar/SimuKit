# P19.23 Avalonia dependency rules

These rules apply while WPF remains present as a migration reference and after it is retired.

| Layer | Allowed dependencies | Prohibited dependencies |
|---|---|---|
| Core, contracts, engine, runtime plugins | BCL and the approved portable SimuKit abstractions | WPF, Avalonia, Studio executable, concrete UI companions |
| Testing SDK | Public portable runtime APIs | WPF, Avalonia, concrete plugins where composition is not the SDK's responsibility |
| Platform-independent Studio Core and ViewModels | Portable framework APIs and Studio abstractions | WPF, Avalonia, concrete third-party UI extension types |
| Studio Hosting | Portable Studio Core and selected composition services | WPF and desktop UI controls |
| Avalonia controls and UI companions | Avalonia plus stable platform-independent UI contracts | Studio executable |
| Avalonia Studio host | Studio Core, ViewModels, Hosting, Avalonia controls, composition root plugin APIs | Compile-time dependency on concrete optional UI companion implementations |
| CLI and Server | Portable runtime composition | Desktop UI dependencies |

Additional invariants:

- JSON remains the canonical portable profile representation.
- UI companions are optional and cannot become runtime dependencies of the simulation engine.
- Built-in and third-party UI extensions use the same registration and resolution mechanism.
- No production project may reference files below `design/`.
- Dynamic extension loading follows the existing explicit trust policy; loading is not a sandbox.
- Avalonia UI adapters are the only place where Avalonia dispatcher, dialogs, controls, and visual types belong.
- No UI extension receives the complete Studio service provider or direct access to mutable active profile state.

