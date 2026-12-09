# HTTP quickstart

Run from the repository root with `dotnet run --project samples/SimuKit.Quickstart.Http`. The sample loads the checked-in payment terminal profile, starts its real Kestrel listener on loopback with an ephemeral port, sends one HTTP payment request, prints the response, and disposes the host. It requires only the .NET 10 SDK; it does not contact a payment service.
