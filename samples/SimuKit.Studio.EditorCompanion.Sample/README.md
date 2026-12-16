# Avalonia editor companion sample

This project is an independently compiled example of the public Studio editor contracts. It contributes a document schema and pairs it with an Avalonia presenter. Build it with `dotnet build samples/SimuKit.Studio.EditorCompanion.Sample/SimuKit.Studio.EditorCompanion.Sample.csproj -c Release`, then deploy its output and `studio-editor.json` into a directory explicitly trusted by Studio. The companion executes inside the Studio process and must only be loaded from a trusted source.

The sample has no dependency on the Studio application, ViewModels, or simulation engine. It demonstrates contract compatibility; it is not a production editor.
