using Avalonia.Controls;
using Avalonia;
using Avalonia.Layout;
using Avalonia.Media;
using SimuKit.Studio.Extensions;

namespace SimuKit.UI.Avalonia.Controls;

/// <summary>Advanced JSON fallback for editor contributions without a platform-specific presenter.</summary>
public sealed class AvaloniaJsonFallbackEditorView : UserControl, IAsyncDisposable
{
    private readonly IStudioEditorDocumentSession _document;
    private readonly TextBox _json;
    private readonly TextBlock _status;
    private readonly Button _validate;
    private readonly Button _commit;
    private readonly StackPanel _schemaFields = new() { Spacing = 10 };
    private readonly Dictionary<string, Control> _fieldControls = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Dictionary<string, string>> _enumJsonValues = new(StringComparer.Ordinal);
    private readonly Dictionary<string, System.Text.Json.JsonElement> _fieldSchemas = new(StringComparer.Ordinal);
    private readonly Dictionary<string, StringArrayEditor> _stringArrays = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ObjectArrayEditor> _objectArrays = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ScalarArrayEditor> _scalarArrays = new(StringComparer.Ordinal);
    private bool _loading;
    private bool _closed;
    private Task? _cleanup;
    private string? _programmaticJsonText;

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(global::Avalonia.VisualTreeAttachmentEventArgs e)
    {
        BeginCleanup();
        base.OnDetachedFromVisualTree(e);
    }

    /// <summary>Waits for the isolated document session to be released after visual detachment.</summary>
    public ValueTask DisposeAsync()
    {
        BeginCleanup();
        return new ValueTask(_cleanup!);
    }

    private void BeginCleanup()
    {
        if (_cleanup is not null) return;
        _closed = true;
        _json.TextChanged -= OnJsonChanged;
        _cleanup = _document.DisposeAsync().AsTask();
    }

    /// <summary>Creates a JSON editor over one isolated document session.</summary>
    public AvaloniaJsonFallbackEditorView(IStudioEditorDocumentSession document, string? documentSchemaJson = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        _document = document;
        _json = new TextBox
        {
            AcceptsReturn = true,
            AcceptsTab = true,
            TextWrapping = TextWrapping.NoWrap,
            FontFamily = new FontFamily("Consolas"),
            MinHeight = 320,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch
        };
        _status = new TextBlock { TextWrapping = TextWrapping.Wrap };
        _validate = new Button { Content = "Validate", MinWidth = 96 };
        _commit = new Button { Content = "Validate and commit", MinWidth = 150, Classes = { "primary" } };
        _json.TextChanged += OnJsonChanged;
        _validate.Click += async (_, _) => await ValidateAsync().ConfigureAwait(true);
        _commit.Click += async (_, _) => await CommitAsync().ConfigureAwait(true);

        StackPanel actions = new() { Orientation = Orientation.Horizontal, Spacing = 8 };
        actions.Children.Add(_validate);
        actions.Children.Add(_commit);
        StackPanel content = new() { Spacing = 12 };
        TextBlock title = new() { Text = "Editor configuration", FontWeight = FontWeight.SemiBold };
        BindFontSize(title, 20);
        content.Children.Add(title);
        content.Children.Add(new TextBlock { Text = $"No graphical presenter is registered for this editor. Use the generated fields where supported; advanced JSON remains available for the complete document.", TextWrapping = TextWrapping.Wrap });
        if (!string.IsNullOrWhiteSpace(documentSchemaJson))
        {
            try
            {
                BuildSchemaFields(documentSchemaJson);
                TextBlock heading = new() { Text = "Graphical fields", FontWeight = FontWeight.SemiBold };
                BindFontSize(heading, 16);
                content.Children.Add(heading);
                content.Children.Add(_schemaFields);
            }
            catch (Exception exception) when (exception is System.Text.Json.JsonException or InvalidDataException or InvalidOperationException)
            {
                _status.Text = $"The contribution schema could not generate fields: {exception.Message} Advanced JSON remains available.";
            }
        }
        Expander advanced = new()
        {
            Header = "Advanced JSON",
            IsExpanded = string.IsNullOrWhiteSpace(documentSchemaJson),
            Content = _json
        };
        content.Children.Add(advanced);
        content.Children.Add(_status);
        content.Children.Add(actions);
        Border panel = new()
        {
            Margin = new global::Avalonia.Thickness(20),
            Padding = new global::Avalonia.Thickness(18),
            CornerRadius = new global::Avalonia.CornerRadius(6),
            BorderThickness = new global::Avalonia.Thickness(1),
            BorderBrush = Brush.Parse("#384454"),
            Background = Brush.Parse("#1B2431"),
            Child = content
        };
        Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = global::Avalonia.Controls.Primitives.ScrollBarVisibility.Auto };
        SetJsonTextFromSession();
        if (string.IsNullOrEmpty(_status.Text)) _status.Text = "Changes remain in this editor session until validation and commit.";
    }

    private static void BindFontSize(TextBlock textBlock, int size)
    {
        textBlock.FontSize = Application.Current?.Resources[$"StudioFontSize{size}"] is double scaledSize ? scaledSize : size;
    }

    private void OnJsonChanged(object? sender, TextChangedEventArgs e)
    {
        if (_loading || _closed) return;
        if (_programmaticJsonText is not null && StringComparer.Ordinal.Equals(_json.Text, _programmaticJsonText))
        {
            _programmaticJsonText = null;
            return;
        }
        _programmaticJsonText = null;
        if (_document.TrySetDraft(_json.Text ?? string.Empty, out string? error))
        {
            SynchronizeSchemaFields();
            if (!_document.IsDirty) return;
            _status.Text = "Draft updated. Validate before committing.";
            return;
        }
        _status.Text = $"Invalid draft; the last valid JSON remains available to the host. {error}";
    }

    private void BuildSchemaFields(string schemaJson)
    {
        using System.Text.Json.JsonDocument schema = System.Text.Json.JsonDocument.Parse(schemaJson);
        if (!schema.RootElement.TryGetProperty("type", out System.Text.Json.JsonElement rootType) || rootType.ValueKind != System.Text.Json.JsonValueKind.String || rootType.GetString() != "object" ||
            !schema.RootElement.TryGetProperty("properties", out System.Text.Json.JsonElement properties) || properties.ValueKind != System.Text.Json.JsonValueKind.Object)
            throw new InvalidDataException("A fallback form requires an object schema with properties.");
        AddSchemaProperties(properties, string.Empty, _schemaFields, ReadRequired(schema.RootElement));
        SynchronizeSchemaFields();
        if (_fieldControls.Count == 0 && _stringArrays.Count == 0 && _objectArrays.Count == 0 && _scalarArrays.Count == 0) _schemaFields.Children.Add(new TextBlock { Text = "This schema has no supported fields. Use advanced JSON for unsupported values." });
    }

    private void AddSchemaProperties(System.Text.Json.JsonElement properties, string parentPointer, StackPanel target, HashSet<string> required)
    {
        foreach (System.Text.Json.JsonProperty property in properties.EnumerateObject())
        {
            if (property.Value.ValueKind != System.Text.Json.JsonValueKind.Object)
                throw new InvalidDataException($"Schema property '{property.Name}' must be an object.");
            string propertyName = property.Name;
            string pointer = parentPointer + "/" + propertyName.Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal);
            if (property.Value.TryGetProperty("type", out System.Text.Json.JsonElement nestedType) &&
                nestedType.ValueKind == System.Text.Json.JsonValueKind.String && nestedType.GetString() == "object" &&
                property.Value.TryGetProperty("properties", out System.Text.Json.JsonElement nestedProperties) && nestedProperties.ValueKind == System.Text.Json.JsonValueKind.Object)
            {
                StackPanel nestedFields = new() { Spacing = 8 };
                GroupBox group = new() { Header = propertyName, Content = nestedFields };
                target.Children.Add(group);
                AddSchemaProperties(nestedProperties, pointer, nestedFields, ReadRequired(property.Value));
                continue;
            }
            if (!property.Value.TryGetProperty("type", out System.Text.Json.JsonElement typeElement) || typeElement.ValueKind != System.Text.Json.JsonValueKind.String) continue;
            string type = typeElement.GetString() ?? string.Empty;
            if (type == "array" && property.Value.TryGetProperty("items", out System.Text.Json.JsonElement itemSchema) &&
                itemSchema.ValueKind == System.Text.Json.JsonValueKind.Object && itemSchema.TryGetProperty("type", out System.Text.Json.JsonElement itemType) &&
                itemType.ValueKind == System.Text.Json.JsonValueKind.String && itemType.GetString() == "string")
            {
                StackPanel arrayPanel = new() { Spacing = 8 };
                Button add = new() { Content = "Add item", MinWidth = 96 };
                StringArrayEditor arrayEditor = new(arrayPanel, add, property.Value.Clone(), itemSchema.Clone());
                _stringArrays.Add(pointer, arrayEditor);
                add.Click += (_, _) => AddStringArrayItem(pointer, arrayEditor);
                arrayPanel.Children.Add(add);
                StackPanel arrayRow = new() { Spacing = 4 };
                arrayRow.Children.Add(new TextBlock { Text = required.Contains(propertyName) ? $"{propertyName} (required)" : propertyName, FontWeight = FontWeight.SemiBold });
                if (property.Value.TryGetProperty("description", out System.Text.Json.JsonElement arrayDescription) && arrayDescription.ValueKind == System.Text.Json.JsonValueKind.String)
                    arrayRow.Children.Add(new TextBlock { Text = arrayDescription.GetString(), Opacity = 0.75, TextWrapping = TextWrapping.Wrap });
                arrayRow.Children.Add(arrayPanel);
                target.Children.Add(arrayRow);
                continue;
            }
            if (type == "array" && property.Value.TryGetProperty("items", out itemSchema) &&
                itemSchema.ValueKind == System.Text.Json.JsonValueKind.Object && itemSchema.TryGetProperty("type", out itemType) &&
                itemType.ValueKind == System.Text.Json.JsonValueKind.String && itemType.GetString() == "object" &&
                itemSchema.TryGetProperty("properties", out System.Text.Json.JsonElement itemProperties) && itemProperties.ValueKind == System.Text.Json.JsonValueKind.Object)
            {
                StackPanel arrayPanel = new() { Spacing = 8 };
                Button add = new() { Content = "Add object", MinWidth = 104 };
                ObjectArrayEditor arrayEditor = new(arrayPanel, add, property.Value.Clone(), itemSchema.Clone());
                _objectArrays.Add(pointer, arrayEditor);
                add.Click += (_, _) => AddObjectArrayItem(pointer, arrayEditor);
                arrayPanel.Children.Add(add);
                StackPanel arrayRow = new() { Spacing = 4 };
                arrayRow.Children.Add(new TextBlock { Text = required.Contains(propertyName) ? $"{propertyName} (required)" : propertyName, FontWeight = FontWeight.SemiBold });
                if (property.Value.TryGetProperty("description", out System.Text.Json.JsonElement arrayDescription) && arrayDescription.ValueKind == System.Text.Json.JsonValueKind.String)
                    arrayRow.Children.Add(new TextBlock { Text = arrayDescription.GetString(), Opacity = 0.75, TextWrapping = TextWrapping.Wrap });
                arrayRow.Children.Add(arrayPanel);
                target.Children.Add(arrayRow);
                continue;
            }
            if (type == "array" && property.Value.TryGetProperty("items", out itemSchema) &&
                itemSchema.ValueKind == System.Text.Json.JsonValueKind.Object && itemSchema.TryGetProperty("type", out itemType) &&
                itemType.ValueKind == System.Text.Json.JsonValueKind.String && itemType.GetString() is "integer" or "number" or "boolean")
            {
                StackPanel arrayPanel = new() { Spacing = 8 };
                Button add = new() { Content = "Add value", MinWidth = 96 };
                ScalarArrayEditor arrayEditor = new(arrayPanel, add, property.Value.Clone(), itemSchema.Clone(), itemType.GetString()!);
                _scalarArrays.Add(pointer, arrayEditor);
                add.Click += (_, _) => AddScalarArrayItem(pointer, arrayEditor);
                arrayPanel.Children.Add(add);
                StackPanel arrayRow = new() { Spacing = 4 };
                arrayRow.Children.Add(new TextBlock { Text = required.Contains(propertyName) ? $"{propertyName} (required)" : propertyName, FontWeight = FontWeight.SemiBold });
                if (property.Value.TryGetProperty("description", out System.Text.Json.JsonElement arrayDescription) && arrayDescription.ValueKind == System.Text.Json.JsonValueKind.String)
                    arrayRow.Children.Add(new TextBlock { Text = arrayDescription.GetString(), Opacity = 0.75, TextWrapping = TextWrapping.Wrap });
                arrayRow.Children.Add(arrayPanel);
                target.Children.Add(arrayRow);
                continue;
            }
            if (type is not ("string" or "integer" or "number" or "boolean")) continue;
            string description = property.Value.TryGetProperty("description", out System.Text.Json.JsonElement descriptionElement)
                ? descriptionElement.GetString() ?? string.Empty : string.Empty;
            Control editor;
            if (property.Value.TryGetProperty("enum", out System.Text.Json.JsonElement values) && values.ValueKind == System.Text.Json.JsonValueKind.Array)
            {
                ComboBox choices = new() { MinWidth = 240, HorizontalAlignment = HorizontalAlignment.Stretch };
                Dictionary<string, string> enumValues = new(StringComparer.Ordinal);
                foreach (System.Text.Json.JsonElement value in values.EnumerateArray())
                {
                    string display = value.ValueKind == System.Text.Json.JsonValueKind.String ? value.GetString() ?? string.Empty : value.GetRawText();
                    if (enumValues.ContainsKey(display)) display += $" ({value.ValueKind})";
                    enumValues.Add(display, value.GetRawText());
                    choices.Items.Add(display);
                }
                _enumJsonValues.Add(pointer, enumValues);
                choices.SelectionChanged += (_, _) =>
                {
                    if (choices.SelectedItem is string selected && enumValues.TryGetValue(selected, out string? rawValue))
                        ApplySchemaField(pointer, selected, type, rawValue);
                };
                editor = choices;
            }
            else if (type == "boolean")
            {
                CheckBox check = new();
                check.IsCheckedChanged += (_, _) => ApplySchemaField(pointer, check.IsChecked?.ToString(), type);
                editor = check;
            }
            else
            {
                TextBox input = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
                input.TextChanged += (_, _) => ApplySchemaField(pointer, input.Text, type);
                editor = input;
            }
            _fieldControls.Add(pointer, editor);
            _fieldSchemas.Add(pointer, property.Value.Clone());
            StackPanel row = new() { Spacing = 4 };
            row.Children.Add(new TextBlock { Text = required.Contains(propertyName) ? $"{propertyName} (required)" : propertyName, FontWeight = FontWeight.SemiBold });
            if (description.Length > 0) row.Children.Add(new TextBlock { Text = description, Opacity = 0.75, TextWrapping = TextWrapping.Wrap });
            row.Children.Add(editor);
            target.Children.Add(row);
        }
    }

    private static HashSet<string> ReadRequired(System.Text.Json.JsonElement schemaObject) =>
        schemaObject.TryGetProperty("required", out System.Text.Json.JsonElement requiredElement) && requiredElement.ValueKind == System.Text.Json.JsonValueKind.Array
            ? requiredElement.EnumerateArray().Where(item => item.ValueKind == System.Text.Json.JsonValueKind.String).Select(item => item.GetString()!).ToHashSet(StringComparer.Ordinal)
            : new HashSet<string>(StringComparer.Ordinal);

    private void AddStringArrayItem(string pointer, StringArrayEditor editor)
    {
        if (!TryReadStringArray(pointer, out System.Text.Json.Nodes.JsonArray array)) array = [];
        if (editor.ArraySchema.TryGetProperty("maxItems", out System.Text.Json.JsonElement maximum) && maximum.ValueKind == System.Text.Json.JsonValueKind.Number && array.Count >= maximum.GetInt32())
        {
            _status.Text = $"'{pointer}' already has the maximum of {maximum.GetInt32()} items.";
            return;
        }
        string defaultValue = editor.ItemSchema.TryGetProperty("default", out System.Text.Json.JsonElement defaultElement) && defaultElement.ValueKind == System.Text.Json.JsonValueKind.String
            ? defaultElement.GetString() ?? string.Empty
            : string.Empty;
        if (HasDuplicateItems(editor, array, defaultValue))
        {
            _status.Text = $"'{pointer}' requires unique items; choose a distinct value before adding another item.";
            return;
        }
        array.Add(defaultValue);
        if (TryWriteStringArray(pointer, array)) SynchronizeSchemaFields();
    }

    private void RemoveStringArrayItem(string pointer, StringArrayEditor editor, int index)
    {
        if (!TryReadStringArray(pointer, out System.Text.Json.Nodes.JsonArray array)) return;
        if (editor.ArraySchema.TryGetProperty("minItems", out System.Text.Json.JsonElement minimum) && minimum.ValueKind == System.Text.Json.JsonValueKind.Number && array.Count <= minimum.GetInt32())
        {
            _status.Text = $"'{pointer}' must retain at least {minimum.GetInt32()} items.";
            return;
        }
        array.RemoveAt(index);
        if (TryWriteStringArray(pointer, array)) SynchronizeSchemaFields();
    }

    private void UpdateStringArrayItem(string pointer, StringArrayEditor editor, int index, string? value)
    {
        if (_loading || _closed || value is null || !TryReadStringArray(pointer, out System.Text.Json.Nodes.JsonArray array) || index >= array.Count) return;
        if (editor.ItemSchema.TryGetProperty("minLength", out System.Text.Json.JsonElement minimum) && minimum.ValueKind == System.Text.Json.JsonValueKind.Number && value.Length < minimum.GetInt32())
        {
            _status.Text = $"Item {index + 1} of '{pointer}' requires at least {minimum.GetInt32()} characters; this edit was not applied.";
            return;
        }
        if (editor.ItemSchema.TryGetProperty("maxLength", out System.Text.Json.JsonElement maximum) && maximum.ValueKind == System.Text.Json.JsonValueKind.Number && value.Length > maximum.GetInt32())
        {
            _status.Text = $"Item {index + 1} of '{pointer}' allows at most {maximum.GetInt32()} characters; this edit was not applied.";
            return;
        }
        if (HasDuplicateItems(editor, array, value, index))
        {
            _status.Text = $"'{pointer}' requires unique items; this edit was not applied.";
            return;
        }
        array[index] = value;
        _ = TryWriteStringArray(pointer, array);
    }

    private static bool HasDuplicateItems(StringArrayEditor editor, System.Text.Json.Nodes.JsonArray values, string candidate, int excludedIndex = -1)
    {
        if (!editor.ArraySchema.TryGetProperty("uniqueItems", out System.Text.Json.JsonElement uniqueItems) ||
            uniqueItems.ValueKind != System.Text.Json.JsonValueKind.True) return false;
        for (int index = 0; index < values.Count; index++)
        {
            if (index == excludedIndex) continue;
            if (values[index] is System.Text.Json.Nodes.JsonValue existing &&
                existing.TryGetValue(out string? current) && StringComparer.Ordinal.Equals(current, candidate)) return true;
        }
        return false;
    }

    private bool TryReadStringArray(string pointer, out System.Text.Json.Nodes.JsonArray array)
    {
        try
        {
            using System.Text.Json.JsonDocument draft = System.Text.Json.JsonDocument.Parse(_document.Draft.GetRawText());
            if (TryGetProperty(draft.RootElement, pointer, out System.Text.Json.JsonElement value) && value.ValueKind == System.Text.Json.JsonValueKind.Array)
            {
                array = System.Text.Json.Nodes.JsonNode.Parse(value.GetRawText()) as System.Text.Json.Nodes.JsonArray ?? [];
                return true;
            }
            array = [];
            return false;
        }
        catch (System.Text.Json.JsonException)
        {
            array = [];
            return false;
        }
    }

    private bool TryWriteStringArray(string pointer, System.Text.Json.Nodes.JsonArray array)
    {
        using System.Text.Json.JsonDocument value = System.Text.Json.JsonDocument.Parse(array.ToJsonString());
        if (!_document.TrySetProperty(pointer, value.RootElement, out string? error))
        {
            _status.Text = $"Could not apply '{pointer}': {error}";
            return false;
        }
        SetJsonTextFromSession();
        _status.Text = "Graphical array fields updated the isolated document draft.";
        return true;
    }

    private void SetJsonTextFromSession()
    {
        _programmaticJsonText = Format(_document.Draft.GetRawText());
        _loading = true;
        _json.Text = _programmaticJsonText;
        _loading = false;
    }

    private void ApplySchemaField(string name, string? value, string type, string? rawJson = null)
    {
        if (_loading || _closed || value is null) return;
        string json = rawJson ?? type switch
        {
            "boolean" => bool.TryParse(value, out bool boolean) ? boolean ? "true" : "false" : "null",
            "integer" => long.TryParse(value, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out long integer) ? integer.ToString(System.Globalization.CultureInfo.InvariantCulture) : "null",
            "number" => double.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double number) && double.IsFinite(number) ? number.ToString("R", System.Globalization.CultureInfo.InvariantCulture) : "null",
            _ => System.Text.Json.JsonSerializer.Serialize(value)
        };
        if (_fieldSchemas.TryGetValue(name, out System.Text.Json.JsonElement schemaProperty))
        {
            if (type is "integer" or "number")
            {
                if (!double.TryParse(json, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double numeric) || !double.IsFinite(numeric))
                {
                    _status.Text = $"'{name}' must be a finite {type} value; this edit was not applied.";
                    return;
                }
                if (schemaProperty.TryGetProperty("minimum", out System.Text.Json.JsonElement minimum) && minimum.ValueKind == System.Text.Json.JsonValueKind.Number && numeric < minimum.GetDouble())
                {
                    _status.Text = $"'{name}' is below the schema minimum of {minimum.GetRawText()}; this edit was not applied.";
                    return;
                }
                if (schemaProperty.TryGetProperty("maximum", out System.Text.Json.JsonElement maximum) && maximum.ValueKind == System.Text.Json.JsonValueKind.Number && numeric > maximum.GetDouble())
                {
                    _status.Text = $"'{name}' exceeds the schema maximum of {maximum.GetRawText()}; this edit was not applied.";
                    return;
                }
            }
            if (type == "string")
            {
                int length = value.Length;
                if (schemaProperty.TryGetProperty("minLength", out System.Text.Json.JsonElement minimumLength) && minimumLength.ValueKind == System.Text.Json.JsonValueKind.Number && length < minimumLength.GetInt32())
                {
                    _status.Text = $"'{name}' requires at least {minimumLength.GetInt32()} characters; this edit was not applied.";
                    return;
                }
                if (schemaProperty.TryGetProperty("maxLength", out System.Text.Json.JsonElement maximumLength) && maximumLength.ValueKind == System.Text.Json.JsonValueKind.Number && length > maximumLength.GetInt32())
                {
                    _status.Text = $"'{name}' allows at most {maximumLength.GetInt32()} characters; this edit was not applied.";
                    return;
                }
            }
        }
        using System.Text.Json.JsonDocument fieldValue = System.Text.Json.JsonDocument.Parse(json);
        if (!_document.TrySetProperty(name, fieldValue.RootElement, out string? error))
        {
            _status.Text = $"Could not apply '{name}': {error}";
            return;
        }
        SetJsonTextFromSession();
        _status.Text = "Graphical field updated the isolated document draft.";
    }

    private void SynchronizeSchemaFields()
    {
        if (_fieldControls.Count == 0 && _stringArrays.Count == 0 && _objectArrays.Count == 0 && _scalarArrays.Count == 0) return;
        try
        {
            using System.Text.Json.JsonDocument draft = System.Text.Json.JsonDocument.Parse(_document.Draft.GetRawText());
            _loading = true;
            foreach ((string name, Control control) in _fieldControls)
            {
                if (!TryGetProperty(draft.RootElement, name, out System.Text.Json.JsonElement value))
                {
                    if (!_fieldSchemas.TryGetValue(name, out System.Text.Json.JsonElement schemaProperty) ||
                        !schemaProperty.TryGetProperty("default", out value)) continue;
                }
                string display = value.ValueKind == System.Text.Json.JsonValueKind.String ? value.GetString() ?? string.Empty : value.GetRawText();
                if (control is TextBox input) input.Text = display;
                else if (control is CheckBox check && bool.TryParse(display, out bool boolean)) check.IsChecked = boolean;
                else if (control is ComboBox choices)
                {
                    choices.SelectedItem = choices.Items.FirstOrDefault(item =>
                        item is string choice && _enumJsonValues.TryGetValue(name, out Dictionary<string, string>? enumValues) &&
                        enumValues.TryGetValue(choice, out string? rawValue) && EnumValueMatches(rawValue, value));
                }
            }
            foreach ((string pointer, StringArrayEditor editor) in _stringArrays) RenderStringArray(pointer, editor);
            foreach ((string pointer, ObjectArrayEditor editor) in _objectArrays) RenderObjectArray(pointer, editor);
            foreach ((string pointer, ScalarArrayEditor editor) in _scalarArrays) RenderScalarArray(pointer, editor);
            _loading = false;
        }
        catch (System.Text.Json.JsonException) { _loading = false; }
    }

    private void RenderStringArray(string pointer, StringArrayEditor editor)
    {
        bool wasLoading = _loading;
        _loading = true;
        editor.Panel.Children.Clear();
        editor.Panel.Children.Add(editor.AddButton);
        if (TryReadStringArray(pointer, out System.Text.Json.Nodes.JsonArray array))
        {
            for (int index = 0; index < array.Count; index++)
            {
                int itemIndex = index;
                StackPanel itemRow = new() { Orientation = Orientation.Horizontal, Spacing = 8 };
                string value = array[index] is System.Text.Json.Nodes.JsonValue jsonValue && jsonValue.TryGetValue(out string? text)
                    ? text ?? string.Empty
                    : array[index]?.ToJsonString() ?? string.Empty;
                TextBox input = new() { Text = value, HorizontalAlignment = HorizontalAlignment.Stretch, MinWidth = 200 };
                input.TextChanged += (_, _) => UpdateStringArrayItem(pointer, editor, itemIndex, input.Text);
                Button remove = new() { Content = "Remove", MinWidth = 82 };
                remove.Click += (_, _) => RemoveStringArrayItem(pointer, editor, itemIndex);
                itemRow.Children.Add(new TextBlock { Text = $"{index + 1}", VerticalAlignment = global::Avalonia.Layout.VerticalAlignment.Center, MinWidth = 20 });
                itemRow.Children.Add(input);
                itemRow.Children.Add(remove);
                editor.Panel.Children.Insert(editor.Panel.Children.Count - 1, itemRow);
            }
        }
        _loading = wasLoading;
    }

    private void AddObjectArrayItem(string pointer, ObjectArrayEditor editor)
    {
        System.Text.Json.Nodes.JsonArray array = ReadArray(pointer);
        if (editor.ArraySchema.TryGetProperty("maxItems", out System.Text.Json.JsonElement maximum) && maximum.ValueKind == System.Text.Json.JsonValueKind.Number && array.Count >= maximum.GetInt32())
        {
            _status.Text = $"'{pointer}' already has the maximum of {maximum.GetInt32()} items.";
            return;
        }
        System.Text.Json.Nodes.JsonObject item = new();
        if (editor.ItemSchema.TryGetProperty("properties", out System.Text.Json.JsonElement properties) && properties.ValueKind == System.Text.Json.JsonValueKind.Object)
        {
            foreach (System.Text.Json.JsonProperty property in properties.EnumerateObject())
                if (property.Value.ValueKind == System.Text.Json.JsonValueKind.Object && property.Value.TryGetProperty("default", out System.Text.Json.JsonElement defaultValue))
                    item[property.Name] = System.Text.Json.Nodes.JsonNode.Parse(defaultValue.GetRawText());
        }
        array.Add(item);
        if (TryWriteArray(pointer, array)) SynchronizeSchemaFields();
    }

    private void RemoveObjectArrayItem(string pointer, ObjectArrayEditor editor, int index)
    {
        System.Text.Json.Nodes.JsonArray array = ReadArray(pointer);
        if (index >= array.Count) return;
        if (editor.ArraySchema.TryGetProperty("minItems", out System.Text.Json.JsonElement minimum) && minimum.ValueKind == System.Text.Json.JsonValueKind.Number && array.Count <= minimum.GetInt32())
        {
            _status.Text = $"'{pointer}' must retain at least {minimum.GetInt32()} items.";
            return;
        }
        array.RemoveAt(index);
        if (TryWriteArray(pointer, array)) SynchronizeSchemaFields();
    }

    private System.Text.Json.Nodes.JsonArray ReadArray(string pointer)
    {
        if (TryReadStringArray(pointer, out System.Text.Json.Nodes.JsonArray array)) return array;
        return [];
    }

    private void RenderObjectArray(string pointer, ObjectArrayEditor editor)
    {
        string fieldPrefix = pointer + "/";
        foreach (string key in _fieldControls.Keys.Where(key => key.StartsWith(fieldPrefix, StringComparison.Ordinal)).ToArray()) _fieldControls.Remove(key);
        foreach (string key in _fieldSchemas.Keys.Where(key => key.StartsWith(fieldPrefix, StringComparison.Ordinal)).ToArray()) _fieldSchemas.Remove(key);
        foreach (string key in _enumJsonValues.Keys.Where(key => key.StartsWith(fieldPrefix, StringComparison.Ordinal)).ToArray()) _enumJsonValues.Remove(key);

        editor.Panel.Children.Clear();
        editor.Panel.Children.Add(editor.AddButton);
        if (!TryReadStringArray(pointer, out System.Text.Json.Nodes.JsonArray array)) return;
        for (int index = 0; index < array.Count; index++)
        {
            if (array[index] is not System.Text.Json.Nodes.JsonObject item) continue;
            StackPanel fields = new() { Spacing = 8 };
            AddObjectArrayFields(pointer, index, item, editor.ItemSchema, fields);
            Button remove = new() { Content = "Remove object", MinWidth = 112 };
            int itemIndex = index;
            remove.Click += (_, _) => RemoveObjectArrayItem(pointer, editor, itemIndex);
            fields.Children.Add(remove);
            editor.Panel.Children.Add(new GroupBox { Header = $"Item {index + 1}", Content = fields });
        }
    }

    private void AddObjectArrayFields(string arrayPointer, int itemIndex, System.Text.Json.Nodes.JsonObject item,
        System.Text.Json.JsonElement itemSchema, StackPanel target)
    {
        string itemPointer = arrayPointer + "/" + itemIndex.ToString(System.Globalization.CultureInfo.InvariantCulture);
        AddObjectSchemaFields(itemPointer, item, itemSchema, target);
    }

    private void AddObjectSchemaFields(string itemPointer, System.Text.Json.Nodes.JsonObject item,
        System.Text.Json.JsonElement itemSchema, StackPanel target)
    {
        if (!itemSchema.TryGetProperty("properties", out System.Text.Json.JsonElement properties) || properties.ValueKind != System.Text.Json.JsonValueKind.Object) return;
        HashSet<string> required = ReadRequired(itemSchema);
        foreach (System.Text.Json.JsonProperty property in properties.EnumerateObject())
        {
            if (property.Value.ValueKind != System.Text.Json.JsonValueKind.Object || !property.Value.TryGetProperty("type", out System.Text.Json.JsonElement typeElement) || typeElement.ValueKind != System.Text.Json.JsonValueKind.String) continue;
            string type = typeElement.GetString() ?? string.Empty;
            string escapedProperty = property.Name.Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal);
            string name = itemPointer + "/" + escapedProperty;
            if (type == "object" && property.Value.TryGetProperty("properties", out System.Text.Json.JsonElement nestedProperties) && nestedProperties.ValueKind == System.Text.Json.JsonValueKind.Object)
            {
                System.Text.Json.Nodes.JsonObject nestedItem = item.TryGetPropertyValue(property.Name, out System.Text.Json.Nodes.JsonNode? nestedValue) && nestedValue is System.Text.Json.Nodes.JsonObject nestedObject
                    ? nestedObject
                    : new System.Text.Json.Nodes.JsonObject();
                StackPanel nestedFields = new() { Spacing = 8 };
                AddObjectSchemaFields(name, nestedItem, property.Value, nestedFields);
                if (nestedFields.Children.Count > 0)
                {
                    target.Children.Add(new GroupBox
                    {
                        Header = required.Contains(property.Name) ? $"{property.Name} (required)" : property.Name,
                        Content = nestedFields
                    });
                }
                continue;
            }
            if (type is not ("string" or "integer" or "number" or "boolean")) continue;
            string valueText = item.TryGetPropertyValue(property.Name, out System.Text.Json.Nodes.JsonNode? itemValue)
                ? itemValue is System.Text.Json.Nodes.JsonValue itemScalar && itemScalar.TryGetValue(out string? stringValue) ? stringValue ?? string.Empty : itemValue?.ToJsonString() ?? string.Empty
                : property.Value.TryGetProperty("default", out System.Text.Json.JsonElement defaultValue) ? defaultValue.ValueKind == System.Text.Json.JsonValueKind.String ? defaultValue.GetString() ?? string.Empty : defaultValue.GetRawText()
                : string.Empty;
            Control control;
            if (property.Value.TryGetProperty("enum", out System.Text.Json.JsonElement enumValues) && enumValues.ValueKind == System.Text.Json.JsonValueKind.Array)
            {
                ComboBox choices = new() { MinWidth = 220, HorizontalAlignment = HorizontalAlignment.Stretch };
                Dictionary<string, string> valuesByText = new(StringComparer.Ordinal);
                foreach (System.Text.Json.JsonElement enumValue in enumValues.EnumerateArray())
                {
                    string display = enumValue.ValueKind == System.Text.Json.JsonValueKind.String ? enumValue.GetString() ?? string.Empty : enumValue.GetRawText();
                    if (valuesByText.ContainsKey(display)) display += $" ({enumValue.ValueKind})";
                    valuesByText.Add(display, enumValue.GetRawText());
                    choices.Items.Add(display);
                }
                _enumJsonValues[name] = valuesByText;
                choices.SelectionChanged += (_, _) =>
                {
                    if (choices.SelectedItem is string selected && valuesByText.TryGetValue(selected, out string? raw)) ApplySchemaField(name, selected, type, raw);
                };
                control = choices;
                choices.SelectedItem = choices.Items.FirstOrDefault(candidate => candidate is string display && valuesByText.TryGetValue(display, out string? raw) && EnumValueMatches(raw, ParseElement(valueText)));
            }
            else if (type == "boolean")
            {
                CheckBox check = new() { IsChecked = bool.TryParse(valueText, out bool boolValue) ? boolValue : null };
                check.IsCheckedChanged += (_, _) => ApplySchemaField(name, check.IsChecked?.ToString(), type);
                control = check;
            }
            else
            {
                TextBox input = new() { Text = valueText, HorizontalAlignment = HorizontalAlignment.Stretch };
                input.TextChanged += (_, _) => ApplySchemaField(name, input.Text, type);
                control = input;
            }
            _fieldControls[name] = control;
            _fieldSchemas[name] = property.Value.Clone();
            StackPanel row = new() { Spacing = 3 };
            row.Children.Add(new TextBlock { Text = required.Contains(property.Name) ? $"{property.Name} (required)" : property.Name, FontWeight = FontWeight.SemiBold });
            if (property.Value.TryGetProperty("description", out System.Text.Json.JsonElement description) && description.ValueKind == System.Text.Json.JsonValueKind.String)
                row.Children.Add(new TextBlock { Text = description.GetString(), Opacity = 0.75, TextWrapping = TextWrapping.Wrap });
            row.Children.Add(control);
            target.Children.Add(row);
        }
    }

    private static System.Text.Json.JsonElement ParseElement(string json)
    {
        try { using System.Text.Json.JsonDocument document = System.Text.Json.JsonDocument.Parse(json); return document.RootElement.Clone(); }
        catch (System.Text.Json.JsonException) { using System.Text.Json.JsonDocument document = System.Text.Json.JsonDocument.Parse("null"); return document.RootElement.Clone(); }
    }

    private bool TryWriteArray(string pointer, System.Text.Json.Nodes.JsonArray array)
    {
        using System.Text.Json.JsonDocument value = System.Text.Json.JsonDocument.Parse(array.ToJsonString());
        if (!_document.TrySetProperty(pointer, value.RootElement, out string? error))
        {
            _status.Text = $"Could not apply '{pointer}': {error}";
            return false;
        }
        SetJsonTextFromSession();
        _status.Text = "Graphical array fields updated the isolated document draft.";
        return true;
    }

    private void AddScalarArrayItem(string pointer, ScalarArrayEditor editor)
    {
        System.Text.Json.Nodes.JsonArray array = ReadArray(pointer);
        if (editor.ArraySchema.TryGetProperty("maxItems", out System.Text.Json.JsonElement maximum) && maximum.ValueKind == System.Text.Json.JsonValueKind.Number && array.Count >= maximum.GetInt32())
        {
            _status.Text = $"'{pointer}' already has the maximum of {maximum.GetInt32()} items.";
            return;
        }
        string raw = editor.ItemSchema.TryGetProperty("default", out System.Text.Json.JsonElement defaultValue)
            ? defaultValue.GetRawText()
            : editor.ItemType switch { "boolean" => "false", "integer" or "number" => "0", _ => "null" };
        System.Text.Json.Nodes.JsonNode? item = System.Text.Json.Nodes.JsonNode.Parse(raw);
        if (HasDuplicateScalarItem(editor, array, item))
        {
            _status.Text = $"'{pointer}' requires unique items; choose a distinct value before adding another item.";
            return;
        }
        array.Add(item);
        if (TryWriteArray(pointer, array)) SynchronizeSchemaFields();
    }

    private void RemoveScalarArrayItem(string pointer, ScalarArrayEditor editor, int index)
    {
        System.Text.Json.Nodes.JsonArray array = ReadArray(pointer);
        if (index >= array.Count) return;
        if (editor.ArraySchema.TryGetProperty("minItems", out System.Text.Json.JsonElement minimum) && minimum.ValueKind == System.Text.Json.JsonValueKind.Number && array.Count <= minimum.GetInt32())
        {
            _status.Text = $"'{pointer}' must retain at least {minimum.GetInt32()} items.";
            return;
        }
        array.RemoveAt(index);
        if (TryWriteArray(pointer, array)) SynchronizeSchemaFields();
    }

    private void UpdateScalarArrayItem(string pointer, ScalarArrayEditor editor, int index, string? text, string? rawJson = null)
    {
        if (_loading || _closed || text is null) return;
        System.Text.Json.Nodes.JsonArray array = ReadArray(pointer);
        if (index >= array.Count) return;
        System.Text.Json.Nodes.JsonNode? candidate;
        if (rawJson is not null)
        {
            candidate = System.Text.Json.Nodes.JsonNode.Parse(rawJson);
        }
        else if (editor.ItemType == "boolean" && bool.TryParse(text, out bool boolean))
        {
            candidate = System.Text.Json.Nodes.JsonValue.Create(boolean);
        }
        else if (editor.ItemType == "integer" && long.TryParse(text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out long integer))
        {
            candidate = System.Text.Json.Nodes.JsonValue.Create(integer);
        }
        else if (editor.ItemType == "number" && double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double number) && double.IsFinite(number))
        {
            candidate = System.Text.Json.Nodes.JsonValue.Create(number);
        }
        else
        {
            _status.Text = $"Item {index + 1} of '{pointer}' must be a valid {editor.ItemType}; this edit was not applied.";
            return;
        }

        if (candidate is not null && editor.ItemType is "integer" or "number")
        {
            double number = editor.ItemType == "integer" ? (double)candidate.GetValue<long>() : candidate.GetValue<double>();
            if (editor.ItemSchema.TryGetProperty("minimum", out System.Text.Json.JsonElement minimum) && minimum.ValueKind == System.Text.Json.JsonValueKind.Number && number < minimum.GetDouble())
            {
                _status.Text = $"Item {index + 1} of '{pointer}' is below the schema minimum of {minimum.GetRawText()}; this edit was not applied.";
                return;
            }
            if (editor.ItemSchema.TryGetProperty("maximum", out System.Text.Json.JsonElement maximum) && maximum.ValueKind == System.Text.Json.JsonValueKind.Number && number > maximum.GetDouble())
            {
                _status.Text = $"Item {index + 1} of '{pointer}' exceeds the schema maximum of {maximum.GetRawText()}; this edit was not applied.";
                return;
            }
        }
        if (HasDuplicateScalarItem(editor, array, candidate, index))
        {
            _status.Text = $"'{pointer}' requires unique items; this edit was not applied.";
            return;
        }
        array[index] = candidate;
        _ = TryWriteArray(pointer, array);
    }

    private static bool HasDuplicateScalarItem(ScalarArrayEditor editor, System.Text.Json.Nodes.JsonArray array,
        System.Text.Json.Nodes.JsonNode? candidate, int excludedIndex = -1)
    {
        if (!editor.ArraySchema.TryGetProperty("uniqueItems", out System.Text.Json.JsonElement uniqueItems) || uniqueItems.ValueKind != System.Text.Json.JsonValueKind.True) return false;
        for (int index = 0; index < array.Count; index++)
            if (index != excludedIndex && System.Text.Json.Nodes.JsonNode.DeepEquals(array[index], candidate)) return true;
        return false;
    }

    private void RenderScalarArray(string pointer, ScalarArrayEditor editor)
    {
        editor.Panel.Children.Clear();
        editor.Panel.Children.Add(editor.AddButton);
        if (!TryReadStringArray(pointer, out System.Text.Json.Nodes.JsonArray array)) return;
        for (int index = 0; index < array.Count; index++)
        {
            int itemIndex = index;
            StackPanel row = new() { Orientation = Orientation.Horizontal, Spacing = 8 };
            row.Children.Add(new TextBlock { Text = (index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), VerticalAlignment = global::Avalonia.Layout.VerticalAlignment.Center, MinWidth = 20 });
            string raw = array[index]?.ToJsonString() ?? "null";
            if (editor.ItemSchema.TryGetProperty("enum", out System.Text.Json.JsonElement enumValues) && enumValues.ValueKind == System.Text.Json.JsonValueKind.Array)
            {
                ComboBox choices = new() { MinWidth = 220, HorizontalAlignment = HorizontalAlignment.Stretch };
                Dictionary<string, string> valueMap = new(StringComparer.Ordinal);
                foreach (System.Text.Json.JsonElement enumValue in enumValues.EnumerateArray())
                {
                    string display = enumValue.ValueKind == System.Text.Json.JsonValueKind.String ? enumValue.GetString() ?? string.Empty : enumValue.GetRawText();
                    if (valueMap.ContainsKey(display)) display += $" ({enumValue.ValueKind})";
                    valueMap.Add(display, enumValue.GetRawText());
                    choices.Items.Add(display);
                }
                choices.SelectionChanged += (_, _) =>
                {
                    if (choices.SelectedItem is string selected && valueMap.TryGetValue(selected, out string? selectedRaw))
                        UpdateScalarArrayItem(pointer, editor, itemIndex, selected, selectedRaw);
                };
                choices.SelectedItem = choices.Items.FirstOrDefault(item => item is string display && valueMap.TryGetValue(display, out string? option) && EnumValueMatches(option, ParseElement(raw)));
                row.Children.Add(choices);
            }
            else if (editor.ItemType == "boolean")
            {
                CheckBox check = new() { IsChecked = bool.TryParse(raw, out bool value) ? value : null, VerticalAlignment = global::Avalonia.Layout.VerticalAlignment.Center };
                check.IsCheckedChanged += (_, _) => UpdateScalarArrayItem(pointer, editor, itemIndex, check.IsChecked?.ToString());
                row.Children.Add(check);
            }
            else
            {
                TextBox input = new() { Text = raw, HorizontalAlignment = HorizontalAlignment.Stretch, MinWidth = 200 };
                input.TextChanged += (_, _) => UpdateScalarArrayItem(pointer, editor, itemIndex, input.Text);
                row.Children.Add(input);
            }
            Button remove = new() { Content = "Remove value", MinWidth = 104 };
            remove.Click += (_, _) => RemoveScalarArrayItem(pointer, editor, itemIndex);
            row.Children.Add(remove);
            editor.Panel.Children.Insert(editor.Panel.Children.Count - 1, row);
        }
    }

    private static bool TryGetProperty(System.Text.Json.JsonElement root, string pointer, out System.Text.Json.JsonElement value)
    {
        value = root;
        foreach (string encodedSegment in pointer.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            string segment = encodedSegment.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal);
            if (value.ValueKind == System.Text.Json.JsonValueKind.Object)
            {
                if (!value.TryGetProperty(segment, out value)) return false;
            }
            else if (value.ValueKind == System.Text.Json.JsonValueKind.Array &&
                int.TryParse(segment, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int index) &&
                index >= 0 && index < value.GetArrayLength() && index.ToString(System.Globalization.CultureInfo.InvariantCulture) == segment)
            {
                value = value[index];
            }
            else return false;
        }
        return true;
    }

    private static bool EnumValueMatches(string rawJson, System.Text.Json.JsonElement value)
    {
        try
        {
            using System.Text.Json.JsonDocument candidate = System.Text.Json.JsonDocument.Parse(rawJson);
            return System.Text.Json.JsonElement.DeepEquals(candidate.RootElement, value);
        }
        catch (System.Text.Json.JsonException) { return false; }
    }

    private sealed record StringArrayEditor(StackPanel Panel, Button AddButton,
        System.Text.Json.JsonElement ArraySchema, System.Text.Json.JsonElement ItemSchema);
    private sealed record ObjectArrayEditor(StackPanel Panel, Button AddButton,
        System.Text.Json.JsonElement ArraySchema, System.Text.Json.JsonElement ItemSchema);
    private sealed record ScalarArrayEditor(StackPanel Panel, Button AddButton,
        System.Text.Json.JsonElement ArraySchema, System.Text.Json.JsonElement ItemSchema, string ItemType);

    private async Task ValidateAsync()
    {
        if (_closed) return;
        try
        {
            StudioEditorValidationResult result = await _document.ValidateAsync().ConfigureAwait(true);
            _status.Text = result.IsValid ? "Document validation passed." : string.Join(Environment.NewLine, result.Diagnostics);
        }
        catch (OperationCanceledException) { _status.Text = "Validation canceled."; }
        catch (Exception exception) when (exception is InvalidOperationException or IOException)
        { _status.Text = $"Validation failed: {exception.Message}"; }
    }

    private async Task CommitAsync()
    {
        if (_closed) return;
        try
        {
            StudioEditorCommitResult result = await _document.CommitAsync().ConfigureAwait(true);
            _status.Text = result switch
            {
                StudioEditorCommitResult.Committed => "Document committed successfully.",
                StudioEditorCommitResult.Invalid => "Document validation failed; no changes were committed.",
                StudioEditorCommitResult.Conflict => "The source document changed during editing; reload before committing.",
                _ => "This editor session is closed."
            };
            if (result == StudioEditorCommitResult.Committed)
            {
                _closed = true;
                _json.IsEnabled = false;
                _validate.IsEnabled = false;
                _commit.IsEnabled = false;
            }
        }
        catch (OperationCanceledException) { _status.Text = "Commit canceled; no changes were committed."; }
        catch (Exception exception) when (exception is InvalidOperationException or IOException)
        { _status.Text = $"Commit failed: {exception.Message}"; }
    }

    private static string Format(string json)
    {
        try
        {
            using System.Text.Json.JsonDocument document = System.Text.Json.JsonDocument.Parse(json);
            return System.Text.Json.JsonSerializer.Serialize(document.RootElement, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
        }
        catch (System.Text.Json.JsonException) { return json; }
    }
}
