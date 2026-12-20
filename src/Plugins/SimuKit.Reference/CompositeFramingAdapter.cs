using System.Buffers;
using System.Collections.Immutable;
using System.Text.Json;
using SimuKit.Abstractions.Plugins;

namespace SimuKit.Reference;

/// <summary>Combines standalone control bytes with registered data framers over one bounded byte stream.</summary>
internal sealed class CompositeFramingAdapter : IFramingAdapter, IWireByteOwnership
{
    private const int MaximumDefinitions = 64;
    private const int AbsoluteMaximumFrameSize = 64 * 1024 * 1024;
    private readonly ImmutableArray<FrameDefinition> _definitions;
    private readonly FrameDefinition _outbound;
    private readonly int _maximumFrameSize;

    public IReadOnlySet<WireByteRole> OwnedWireByteRoles
    {
        get
        {
            HashSet<WireByteRole> roles = [];
            foreach (FrameDefinition definition in _definitions)
            {
                if (definition.StartMarker.Length > 0) roles.Add(WireByteRole.StartMarker);
                if (definition.EndMarker.Length > 0) roles.Add(WireByteRole.EndMarker);
                if (definition.Adapter is IWireByteOwnership childOwnership) roles.UnionWith(childOwnership.OwnedWireByteRoles);
            }

            return roles;
        }
    }

    public CompositeFramingAdapter(JsonElement settings, ExtensionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (settings.ValueKind != JsonValueKind.Object)
            throw new ArgumentException("framing.composite settings must be an object.", nameof(settings));
        _maximumFrameSize = ReadPositive(settings, "maximumFrameSize", 1024 * 1024);
        if (_maximumFrameSize > AbsoluteMaximumFrameSize)
            throw new ArgumentException("maximumFrameSize exceeds the 64 MiB safety limit.", nameof(settings));
        if (!settings.TryGetProperty("frames", out JsonElement frames) || frames.ValueKind != JsonValueKind.Array || frames.GetArrayLength() is < 1 or > MaximumDefinitions)
            throw new ArgumentException($"framing.composite requires between 1 and {MaximumDefinitions} frame definitions.", nameof(settings));

        ImmutableArray<FrameDefinition>.Builder definitions = ImmutableArray.CreateBuilder<FrameDefinition>();
        HashSet<string> names = new(StringComparer.Ordinal);
        foreach (JsonElement item in frames.EnumerateArray())
        {
            string name = RequiredString(item, "name");
            if (!names.Add(name)) throw new ArgumentException($"Duplicate composite frame definition '{name}'.", nameof(settings));
            string type = RequiredString(item, "type");
            int priority = ReadNonNegative(item, "priority", 0, 1_000_000);
            if (type == "control")
            {
                byte[] control = ParseHex(item, "bytes", allowEmpty: false);
                if (control.Length > _maximumFrameSize) throw new ArgumentException($"Control '{name}' exceeds maximumFrameSize.", nameof(settings));
                definitions.Add(new FrameDefinition(name, type, priority, control, [], null, null, control.Length));
                continue;
            }

            if (type != "frame") throw new ArgumentException($"Composite definition '{name}' type must be control or frame.", nameof(settings));
            string adapterId = RequiredString(item, "adapter");
            if (StringComparer.Ordinal.Equals(adapterId, "framing.composite"))
                throw new ArgumentException("Nested framing.composite adapters are not supported.", nameof(settings));
            JsonElement childSettings = item.TryGetProperty("settings", out JsonElement configuredSettings) && configuredSettings.ValueKind == JsonValueKind.Object
                ? configuredSettings.Clone()
                : EmptyObject();
            IFramingAdapter adapter = context.Resolver.Create<IFramingAdapter>(adapterId, childSettings, context);
            byte[] start = ParseHex(item, "startMarker", allowEmpty: true);
            byte[] end = ParseHex(item, "endMarker", allowEmpty: true);
            int max = ReadPositive(item, "maximumFrameSize", _maximumFrameSize);
            if (max > _maximumFrameSize || start.Length + end.Length >= max)
                throw new ArgumentException($"Frame '{name}' markers or maximum exceed composite maximumFrameSize.", nameof(settings));
            definitions.Add(new FrameDefinition(name, type, priority, start, end, adapter, adapterId, max));
        }

        _definitions = definitions.ToImmutable();
        string outboundName = RequiredString(settings, "outboundFrame");
        _outbound = _definitions.FirstOrDefault(definition => definition.Name == outboundName && definition.Type == "frame")
            ?? throw new ArgumentException("outboundFrame must name a configured data frame.", nameof(settings));
    }

    public TimeSpan? GetIdleFrameTimeout(FramingContext context)
    {
        TimeSpan[] timeouts = _definitions.Where(static definition => definition.Adapter is not null)
            .Select(definition => definition.Adapter!.GetIdleFrameTimeout(context))
            .Where(static timeout => timeout is not null)
            .Select(static timeout => timeout!.Value)
            .ToArray();
        return timeouts.Length == 0 ? null : timeouts.Min();
    }

    public FrameDecodeResult TryReadFrame(ReadOnlySequence<byte> buffer, FramingContext context)
    {
        if (buffer.IsEmpty) return Incomplete(0);
        if (buffer.Length > _maximumFrameSize) return Invalid(1);
        byte[] bytes = buffer.ToArray();
        List<Candidate> complete = new();
        int incompletePriority = int.MinValue;
        int invalidAdvance = int.MaxValue;
        foreach (FrameDefinition definition in _definitions)
        {
            if (definition.Type == "control")
            {
                if (StartsWith(bytes, definition.StartMarker))
                    complete.Add(new Candidate(definition.Priority, definition.StartMarker.Length, definition.StartMarker));
                else if (IsPrefix(bytes, definition.StartMarker))
                    incompletePriority = Math.Max(incompletePriority, definition.Priority);
                continue;
            }

            int prefixLength = definition.StartMarker.Length;
            if (prefixLength > 0)
            {
                int markerIndex = IndexOf(bytes, definition.StartMarker);
                if (markerIndex < 0)
                {
                    int keep = LongestSuffixPrefix(bytes, definition.StartMarker);
                    int discard = bytes.Length - keep;
                    if (discard > 0) invalidAdvance = Math.Min(invalidAdvance, discard);
                    else incompletePriority = Math.Max(incompletePriority, definition.Priority);
                    continue;
                }
                if (markerIndex > 0)
                {
                    invalidAdvance = Math.Min(invalidAdvance, markerIndex);
                    continue;
                }
            }

            ReadOnlySequence<byte> childBuffer = buffer.Slice(prefixLength);
            FrameDecodeResult child = definition.Adapter!.TryReadFrame(childBuffer, context);
            if (child.Status == FrameDecodeStatus.Incomplete)
            {
                incompletePriority = Math.Max(incompletePriority, definition.Priority);
                continue;
            }
            if (child.Status == FrameDecodeStatus.Invalid || child.Consumed <= 0 || child.Consumed > childBuffer.Length)
            {
                invalidAdvance = Math.Min(invalidAdvance, Math.Max(1, prefixLength + child.Consumed));
                continue;
            }

            int trailerStart = checked(prefixLength + child.Consumed);
            if (bytes.Length < trailerStart + definition.EndMarker.Length)
            {
                incompletePriority = Math.Max(incompletePriority, definition.Priority);
                continue;
            }
            if (definition.EndMarker.Length > 0 && !bytes.AsSpan(trailerStart, definition.EndMarker.Length).SequenceEqual(definition.EndMarker))
            {
                invalidAdvance = Math.Min(invalidAdvance, 1);
                continue;
            }

            int consumed = trailerStart + definition.EndMarker.Length;
            if (consumed > definition.MaximumFrameSize || consumed > _maximumFrameSize)
            {
                invalidAdvance = Math.Min(invalidAdvance, 1);
                continue;
            }
            byte[] frame = bytes.AsSpan(0, consumed).ToArray();
            complete.Add(new Candidate(definition.Priority, consumed, frame));
        }

        if (complete.Count > 0)
        {
            int bestPriority = complete.Max(static candidate => candidate.Priority);
            Candidate[] best = complete.Where(candidate => candidate.Priority == bestPriority).ToArray();
            if (incompletePriority >= bestPriority) return Incomplete(bytes.Length);
            if (best.Length != 1) return Invalid(1);
            return Complete(best[0].Frame, best[0].Consumed);
        }
        if (incompletePriority != int.MinValue) return Incomplete(bytes.Length);
        return Invalid(invalidAdvance == int.MaxValue ? 1 : Math.Clamp(invalidAdvance, 1, bytes.Length));
    }

    public ImmutableArray<byte> Frame(ReadOnlyMemory<byte> payload, FramingContext context)
    {
        if (payload.Length > _outbound.MaximumFrameSize) throw new ArgumentOutOfRangeException(nameof(payload), "Payload exceeds the selected frame maximum.");
        ImmutableArray<byte> encoded = _outbound.Adapter!.Frame(payload, context);
        int length = checked(_outbound.StartMarker.Length + encoded.Length + _outbound.EndMarker.Length);
        if (length > _maximumFrameSize || length > _outbound.MaximumFrameSize)
            throw new ArgumentOutOfRangeException(nameof(payload), "Composite frame exceeds maximumFrameSize.");
        byte[] frame = new byte[length];
        _outbound.StartMarker.CopyTo(frame, 0);
        encoded.AsSpan().CopyTo(frame.AsSpan(_outbound.StartMarker.Length));
        _outbound.EndMarker.CopyTo(frame, _outbound.StartMarker.Length + encoded.Length);
        return ImmutableArray.CreateRange(frame);
    }

    private static FrameDecodeResult Incomplete(int examined) => new(FrameDecodeStatus.Incomplete, 0, examined, []);
    private static FrameDecodeResult Invalid(int consumed) => new(FrameDecodeStatus.Invalid, consumed, consumed, []);
    private static FrameDecodeResult Complete(byte[] bytes, int consumed) => new(FrameDecodeStatus.Complete, consumed, consumed, ImmutableArray.CreateRange(bytes));
    private static bool StartsWith(ReadOnlySpan<byte> source, ReadOnlySpan<byte> prefix) => source.Length >= prefix.Length && source[..prefix.Length].SequenceEqual(prefix);
    private static bool IsPrefix(ReadOnlySpan<byte> source, ReadOnlySpan<byte> marker) => source.Length < marker.Length && marker[..source.Length].SequenceEqual(source);

    private static int IndexOf(ReadOnlySpan<byte> source, ReadOnlySpan<byte> marker)
    {
        for (int index = 0; index <= source.Length - marker.Length; index++)
            if (source.Slice(index, marker.Length).SequenceEqual(marker)) return index;
        return -1;
    }

    private static int LongestSuffixPrefix(ReadOnlySpan<byte> source, ReadOnlySpan<byte> marker)
    {
        for (int length = Math.Min(source.Length, marker.Length - 1); length > 0; length--)
            if (source[^length..].SequenceEqual(marker[..length])) return length;
        return 0;
    }

    private static byte[] ParseHex(JsonElement settings, string name, bool allowEmpty)
    {
        if (!settings.TryGetProperty(name, out JsonElement element)) return [];
        if (element.ValueKind != JsonValueKind.String) throw new ArgumentException($"'{name}' must be a hexadecimal byte string.");
        string compact = string.Concat(element.GetString()!.Where(static value => !char.IsWhiteSpace(value)));
        if (compact.Length == 0 && allowEmpty) return [];
        if (compact.Length == 0 || compact.Length % 2 != 0 || compact.Length > 128)
            throw new ArgumentException($"'{name}' must contain 1 to 64 complete hexadecimal bytes.");
        try { return Convert.FromHexString(compact); }
        catch (FormatException exception) { throw new ArgumentException($"'{name}' must contain hexadecimal bytes.", exception); }
    }

    private static string RequiredString(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()! : throw new ArgumentException($"'{name}' is required.");

    private static int ReadPositive(JsonElement element, string name, int fallback) =>
        !element.TryGetProperty(name, out JsonElement value) ? fallback
        : value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number) && number is > 0 and <= AbsoluteMaximumFrameSize
            ? number : throw new ArgumentException($"'{name}' must be a positive integer.");

    private static int ReadNonNegative(JsonElement element, string name, int fallback, int maximum) =>
        !element.TryGetProperty(name, out JsonElement value) ? fallback
        : value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number) && number >= 0 && number <= maximum
            ? number : throw new ArgumentException($"'{name}' must be an integer from 0 to {maximum}.");

    private static JsonElement EmptyObject()
    {
        using JsonDocument empty = JsonDocument.Parse("{}");
        return empty.RootElement.Clone();
    }

    private sealed record FrameDefinition(string Name, string Type, int Priority, byte[] StartMarker, byte[] EndMarker,
        IFramingAdapter? Adapter, string? AdapterId, int MaximumFrameSize);
    private sealed record Candidate(int Priority, int Consumed, byte[] Frame);
}
