# In-memory quickstart

Run from the repository root with `dotnet run --project samples/SimuKit.Quickstart.InMemory`. The sample takes the cash acceptor's protocol, behavior and framing from the canonical profile, but explicitly selects `transport.memory` in its composed definition. It sends the initialization frame and prints the ACK (`06`). No serial port or provider is emulated by this sample.
