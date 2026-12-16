using Avalonia.Controls;
using SimuKit.Studio.Avalonia.Contracts;
using SimuKit.Studio.Extensions;

namespace SimuKit.Studio.EditorCompanion.Sample;

/// <summary>Example contribution compiled as an independent companion assembly.</summary>
public sealed class SampleJsonEditorContribution : IStudioEditorSchemaContribution
{
    /// <inheritdoc />
    public StudioEditorDescriptor Descriptor { get; } = new(
        "sample.partner.json",
        "Partner JSON editor",
        "partner-document");

    /// <inheritdoc />
    public string DocumentSchemaJson => """
        {
          "$schema": "https://json-schema.org/draft/2020-12/schema",
          "type": "object",
          "properties": {
            "label": { "type": "string", "description": "Partner-provided document label." }
          }
        }
        """;
}

/// <summary>Avalonia presenter paired with <see cref="SampleJsonEditorContribution"/>.</summary>
public sealed class SampleJsonEditorPresenter : IAvaloniaStudioEditorPresenter
{
    /// <inheritdoc />
    public string EditorId => "sample.partner.json";

    /// <inheritdoc />
    public Control CreateView(IStudioEditorDocumentSession document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return new Border
        {
            Padding = new global::Avalonia.Thickness(12),
            Child = new TextBlock { Text = $"Sample companion editing {document.DocumentId}" }
        };
    }
}
