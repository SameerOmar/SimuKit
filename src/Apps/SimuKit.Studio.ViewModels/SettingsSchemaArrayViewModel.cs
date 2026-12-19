using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace SimuKit.Studio.ViewModels;

/// <summary>A schema-backed array setting with graphical add/remove controls and nested array items.</summary>
public sealed partial class SettingsSchemaArrayViewModel : ObservableObject
{
    internal const int MaximumTotalItems = 4_096;
    private readonly JsonElement _schema;
    private readonly JsonElement _itemSchema;

    /// <summary>Creates a graphical array field from a JSON Schema property.</summary>
    public SettingsSchemaArrayViewModel(string name, string description, bool required, bool secret,
        JsonElement schema, JsonElement current)
    {
        Name = name;
        Description = description;
        Required = required;
        IsSecret = secret;
        _schema = schema.Clone();
        if (!_schema.TryGetProperty("items", out JsonElement itemSchema))
            throw new InvalidDataException($"Array setting '{name}' must define an items schema.");
        if (_schema.TryGetProperty("minItems", out JsonElement minimum) && minimum.TryGetInt32(out int requiredMinimum) && requiredMinimum > 256)
            throw new InvalidDataException($"Array setting '{name}' requires more than Studio's 256 item limit.");
        _itemSchema = itemSchema.Clone();
        if (current.ValueKind == JsonValueKind.Array)
            foreach (JsonElement item in current.EnumerateArray()) Items.Add(CreateItem(_itemSchema, item, IsSecret));
        AddItemCommand = new RelayCommand(AddItem, () => Items.Count < MaximumItems);
        Items.CollectionChanged += (_, _) => { OnPropertyChanged(nameof(ItemCount)); AddItemCommand.NotifyCanExecuteChanged(); Changed?.Invoke(this, EventArgs.Empty); };
    }

    /// <summary>JSON property name.</summary>
    public string Name { get; }
    /// <summary>Description presented below the setting name.</summary>
    public string Description { get; }
    /// <summary>Whether the containing object requires this array.</summary>
    public bool Required { get; }
    /// <summary>Whether the entire array is masked in the generated preview.</summary>
    public bool IsSecret { get; }
    /// <summary>Current array items.</summary>
    public ObservableCollection<SettingsSchemaArrayItemViewModel> Items { get; } = [];
    /// <summary>Bounded item count.</summary>
    public int ItemCount => Items.Count;
    /// <summary>Minimum item count from the schema, or zero.</summary>
    public int MinimumItems => ReadBound(_schema, "minItems", 0);
    /// <summary>Maximum item count from the schema, or the Studio safety limit.</summary>
    public int MaximumItems => ReadBound(_schema, "maxItems", 256);
    /// <summary>Command that appends an item initialized from its schema default.</summary>
    public IRelayCommand AddItemCommand { get; }
    /// <summary>Raised after any descendant value or collection changes.</summary>
    public event EventHandler? Changed;

    internal JsonArray BuildArray()
    {
        if (Items.Sum(item => item.TotalItems) > MaximumTotalItems)
            throw new InvalidDataException($"'{Name}' exceeds Studio's {MaximumTotalItems} total array item limit.");
        if (Items.Count < MinimumItems || Items.Count > MaximumItems)
            throw new InvalidDataException($"'{Name}' must contain between {MinimumItems} and {MaximumItems} items.");
        JsonArray output = [];
        foreach (SettingsSchemaArrayItemViewModel item in Items) output.Add(item.BuildValue());
        if (_schema.TryGetProperty("uniqueItems", out JsonElement unique) && unique.ValueKind == JsonValueKind.True)
        {
            for (int index = 0; index < output.Count; index++)
                for (int other = index + 1; other < output.Count; other++)
                    if (JsonNode.DeepEquals(output[index], output[other]))
                        throw new InvalidDataException($"'{Name}' must not contain duplicate items.");
        }
        return output;
    }

    private void AddItem() => Items.Add(CreateItem(_itemSchema, default, IsSecret));

    private SettingsSchemaArrayItemViewModel CreateItem(JsonElement schema, JsonElement current, bool inheritedSecret)
    {
        SettingsSchemaArrayItemViewModel item = new(schema, current, inheritedSecret);
        item.Changed += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
        item.RemoveCommand = new RelayCommand(() => Items.Remove(item));
        return item;
    }

    private static int ReadBound(JsonElement schema, string name, int fallback) =>
        schema.TryGetProperty(name, out JsonElement value) && value.TryGetInt32(out int bound) ? Math.Clamp(bound, 0, 256) : fallback;
}

/// <summary>One recursively editable array item, including nested arrays and schema-backed object fields.</summary>
public sealed partial class SettingsSchemaArrayItemViewModel : ObservableObject
{
    private const int MaximumScalarCharacters = 4_096;
    private readonly JsonElement _schema;
    private readonly JsonElement _itemSchema;
    private readonly bool _isSecret;

    internal SettingsSchemaArrayItemViewModel(JsonElement schema, JsonElement current, bool inheritedSecret = false)
    {
        _schema = schema.Clone();
        _isSecret = inheritedSecret || (schema.TryGetProperty("x-secret", out JsonElement secret) && secret.ValueKind == JsonValueKind.True);
        Type = schema.TryGetProperty("type", out JsonElement type) ? type.GetString() ?? "object" : "object";
        IsArray = Type == "array";
        IsObject = Type == "object";
        if (IsArray)
        {
            if (!schema.TryGetProperty("items", out JsonElement childSchema)) throw new InvalidDataException("Nested arrays must define an items schema.");
            _itemSchema = childSchema.Clone();
            if (current.ValueKind == JsonValueKind.Array)
                foreach (JsonElement child in current.EnumerateArray()) Items.Add(CreateChild(child));
            AddItemCommand = new RelayCommand(() => Items.Add(CreateChild(default)), () => Items.Count < MaximumItems);
            Items.CollectionChanged += (_, _) => { AddItemCommand.NotifyCanExecuteChanged(); Changed?.Invoke(this, EventArgs.Empty); };
        }
        else
        {
            Value = current.ValueKind == JsonValueKind.Undefined
                ? schema.TryGetProperty("default", out JsonElement defaultValue) ? ToInput(defaultValue) : DefaultInput(Type)
                : ToInput(current);
            if (Type == "object")
            {
                string objectJson = current.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null ? "{}" : current.GetRawText();
                ObjectForm = new SettingsSchemaFormViewModel();
                ObjectForm.Edited += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
                ObjectForm.Load(schema.GetRawText(), objectJson, IsSecret);
            }
        }
    }

    /// <summary>JSON Schema type of this item.</summary>
    public string Type { get; }
    /// <summary>Whether this item contains recursively editable child items.</summary>
    public bool IsArray { get; }
    /// <summary>Whether this item contains schema-backed object fields.</summary>
    public bool IsObject { get; }
    /// <summary>Graphical child fields when this item is an object.</summary>
    public SettingsSchemaFormViewModel? ObjectForm { get; }
    /// <summary>Whether this item is marked secret in its schema.</summary>
    public bool IsSecret => _isSecret;
    /// <summary>Schema enum values for this item.</summary>
    public IReadOnlyList<string> Choices => _schema.TryGetProperty("enum", out JsonElement values)
        ? values.EnumerateArray().Select(ToInput).ToArray() : [];
    /// <summary>Whether the schema constrains this item to a fixed choice set.</summary>
    public bool HasChoices => Choices.Count > 0;
    /// <summary>Whether this item is edited as a scalar value.</summary>
    public bool IsScalar => !IsArray && !IsObject;
    /// <summary>Whether this scalar uses a free text input instead of a schema enum selector.</summary>
    public bool IsFreeScalar => IsScalar && !HasChoices;
    /// <summary>Password mask character for a secret scalar array item; NUL leaves normal text visible.</summary>
    public char PasswordCharacter => IsSecret ? '●' : '\0';
    /// <summary>Nested item collection for array-valued items.</summary>
    public ObservableCollection<SettingsSchemaArrayItemViewModel> Items { get; } = [];
    /// <summary>Add command for nested arrays.</summary>
    public IRelayCommand AddItemCommand { get; } = new RelayCommand(static () => { });
    /// <summary>Remove command assigned by the parent collection.</summary>
    public IRelayCommand RemoveCommand { get; internal set; } = new RelayCommand(static () => { });
    /// <summary>Bounded nested item count.</summary>
    public int MaximumItems => _schema.TryGetProperty("maxItems", out JsonElement value) && value.TryGetInt32(out int bound) ? Math.Clamp(bound, 0, 256) : 256;
    /// <summary>Number of this item and all nested array items.</summary>
    internal int TotalItems => 1 + Items.Sum(item => item.TotalItems);
    /// <summary>Current scalar or object JSON input.</summary>
    [ObservableProperty] private string _value = string.Empty;
    /// <summary>Raised whenever this item or a descendant changes.</summary>
    public event EventHandler? Changed;

    internal JsonNode? BuildValue()
    {
        if (IsArray)
        {
            if (TotalItems > SettingsSchemaArrayViewModel.MaximumTotalItems)
                throw new InvalidDataException($"Nested arrays exceed Studio's {SettingsSchemaArrayViewModel.MaximumTotalItems} total item limit.");
            if (Items.Count > MaximumItems) throw new InvalidDataException($"Nested array exceeds its {MaximumItems} item limit.");
            if (_schema.TryGetProperty("minItems", out JsonElement min) && min.TryGetInt32(out int minimum) && Items.Count < minimum)
                throw new InvalidDataException($"Nested array requires at least {minimum} items.");
            JsonArray values = [];
            foreach (SettingsSchemaArrayItemViewModel item in Items) values.Add(item.BuildValue());
            if (_schema.TryGetProperty("uniqueItems", out JsonElement unique) && unique.ValueKind == JsonValueKind.True)
            {
                for (int index = 0; index < values.Count; index++)
                    for (int other = index + 1; other < values.Count; other++)
                        if (JsonNode.DeepEquals(values[index], values[other]))
                            throw new InvalidDataException("Nested array items must be unique.");
            }
            return values;
        }
        if (IsObject)
        {
            if (ObjectForm is null || !ObjectForm.Validate())
                throw new InvalidDataException(ObjectForm?.ValidationMessage ?? "Array object items require an object schema.");
            string objectJson = ObjectForm.SettingsJson;
            if (objectJson.Length > MaximumScalarCharacters)
                throw new InvalidDataException($"Array object items are limited to {MaximumScalarCharacters} characters.");
            return JsonNode.Parse(objectJson);
        }
        if (_schema.TryGetProperty("enum", out JsonElement enums) && !enums.EnumerateArray().Any(value => StringComparer.Ordinal.Equals(ToInput(value), Value)))
            throw new InvalidDataException($"'{Value}' is not an allowed array item value.");
        if (Value.Length > MaximumScalarCharacters)
            throw new InvalidDataException($"Array scalar items are limited to {MaximumScalarCharacters} characters.");
        try
        {
            JsonNode? result = Type switch
            {
                "string" => JsonValue.Create(Value),
                "boolean" when bool.TryParse(Value, out bool boolean) => JsonValue.Create(boolean),
                "integer" when long.TryParse(Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long integer) => JsonValue.Create(integer),
                "number" when double.TryParse(Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) && double.IsFinite(number) => JsonValue.Create(number),
                "null" when StringComparer.Ordinal.Equals(Value, "null") => null,
                _ => throw new InvalidDataException($"'{Value}' is not a valid {Type} array item.")
            };
            if (result is JsonValue && _schema.TryGetProperty("minimum", out JsonElement min) && double.TryParse(result.ToJsonString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double n) && n < min.GetDouble())
                throw new InvalidDataException("An array item is below its schema minimum.");
            if (result is JsonValue && _schema.TryGetProperty("maximum", out JsonElement max) && double.TryParse(result.ToJsonString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double x) && x > max.GetDouble())
                throw new InvalidDataException("An array item exceeds its schema maximum.");
            if (Type == "string" && _schema.TryGetProperty("minLength", out JsonElement minLength) && Value.Length < minLength.GetInt32())
                throw new InvalidDataException($"Array string items require at least {minLength.GetInt32()} characters.");
            if (Type == "string" && _schema.TryGetProperty("maxLength", out JsonElement maxLength) && Value.Length > maxLength.GetInt32())
                throw new InvalidDataException($"Array string items allow at most {maxLength.GetInt32()} characters.");
            return result;
        }
        catch (FormatException exception) { throw new InvalidDataException($"'{Value}' is not valid JSON Schema {Type} data.", exception); }
    }

    private SettingsSchemaArrayItemViewModel CreateChild(JsonElement current)
    {
        SettingsSchemaArrayItemViewModel child = new(_itemSchema, current, IsSecret);
        child.Changed += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
        child.RemoveCommand = new RelayCommand(() => Items.Remove(child));
        return child;
    }

    partial void OnValueChanged(string value) => Changed?.Invoke(this, EventArgs.Empty);
    private static string ToInput(JsonElement value) => value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : value.GetRawText();
    private static string DefaultInput(string type) => type switch { "string" => string.Empty, "boolean" => "false", "integer" or "number" => "0", "null" => "null", _ => "{}" };
}
