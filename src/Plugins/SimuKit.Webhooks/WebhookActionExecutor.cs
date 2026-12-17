using System.Collections.Immutable;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using SimuKit.Abstractions.Diagnostics;
using SimuKit.Abstractions.Plugins;

namespace SimuKit.Webhooks;

internal sealed class WebhookActionExecutor : ICommittedActionExecutor, ICommittedActionHistoryProvider, ISimulatorProfileValidator
{
    private const int MaximumHistory = 512;
    private readonly ExtensionContext _extensionContext;
    private readonly HttpClient _client;
    private readonly object _historyGate = new();
    private readonly Queue<PluginActionHistoryEntry> _history = new();
    private TaskCompletionSource _historyChanged = NewSignal();
    private Channel<QueuedWebhook>? _queue;
    private Task? _worker;
    private CancellationTokenSource? _workerLifetime;
    private JsonElement _configuration;
    private long _historySequence;
    private string? _generatedRsaPrivateKey;
    private bool _disposed;

    public WebhookActionExecutor(ExtensionContext extensionContext)
    {
        _extensionContext = extensionContext ?? throw new ArgumentNullException(nameof(extensionContext));
        _client = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false, UseProxy = false, PooledConnectionLifetime = TimeSpan.FromMinutes(2) })
        {
            Timeout = Timeout.InfiniteTimeSpan
        };
    }

    public IReadOnlyList<Diagnostic> ValidateProfile(JsonElement profile)
    {
        List<Diagnostic> diagnostics = [];
        if (profile.ValueKind != JsonValueKind.Object || !profile.TryGetProperty("webhooks", out JsonElement settings) || settings.ValueKind != JsonValueKind.Object)
        {
            return [new Diagnostic("WEBHOOK_CONFIG_REQUIRED", DiagnosticSeverity.Error, "Profiles using action.webhook.enqueue require a webhooks configuration object.", JsonPointer: "/webhooks")];
        }

        _configuration = settings.Clone();
        if (!TryReadDestination(settings, out Uri? destination, out string destinationError))
        {
            diagnostics.Add(Error("WEBHOOK_DESTINATION_INVALID", destinationError, "/webhooks/callbackUrl"));
        }

        string formatter = ReadString(settings, "formatter");
        string signer = ReadString(settings, "signer");
        ValidateExtension<IWebhookPayloadFormatter>(formatter, "/webhooks/formatter", diagnostics);
        ValidateExtension<IWebhookSignatureProvider>(signer, "/webhooks/signer", diagnostics);

        if (!settings.TryGetProperty("subscriptions", out JsonElement subscriptions) || subscriptions.ValueKind != JsonValueKind.Array || !subscriptions.EnumerateArray().Any(item => item.ValueKind == JsonValueKind.String))
            diagnostics.Add(Error("WEBHOOK_SUBSCRIPTIONS_INVALID", "At least one subscribed event name is required.", "/webhooks/subscriptions"));

        if (!TryReadSecret(settings, out _, out string secretError))
            diagnostics.Add(Error("WEBHOOK_SECRET_INVALID", secretError, "/webhooks/secret"));

        int queueCapacity = ReadIntValidated(settings, "queueCapacity", 128, 1, 4096, diagnostics, "/webhooks/queueCapacity");
        int maxAttempts = ReadIntValidated(settings, "maxAttempts", 4, 1, 10, diagnostics, "/webhooks/maxAttempts");
        if (settings.TryGetProperty("retryDelaysMs", out JsonElement retryDelays))
        {
            if (retryDelays.ValueKind != JsonValueKind.Array || retryDelays.GetArrayLength() > maxAttempts - 1 || retryDelays.EnumerateArray().Any(item => !item.TryGetInt32(out int value) || value < 0 || value > 600_000))
                diagnostics.Add(Error("WEBHOOK_RETRY_POLICY_INVALID", "retryDelaysMs must contain at most maxAttempts-1 delays in the range 0..600000.", "/webhooks/retryDelaysMs"));
        }
        _ = ReadIntValidated(settings, "timeoutMs", 3000, 1, 600_000, diagnostics, "/webhooks/timeoutMs");
        _ = ReadIntValidated(settings, "historyCapacity", MaximumHistory, 1, MaximumHistory, diagnostics, "/webhooks/historyCapacity");
        ValidateFaultMode(ReadString(settings, "faultMode", "normal"), diagnostics);

        if (!diagnostics.Any(item => item.Severity == DiagnosticSeverity.Error))
        {
            if (signer == "webhook.signer.paypal" && string.IsNullOrWhiteSpace(ReadString(settings, "privateKeyPem", string.Empty)))
            {
                using RSA rsa = RSA.Create(2048);
                _generatedRsaPrivateKey = rsa.ExportPkcs8PrivateKeyPem();
            }

            _queue = Channel.CreateBounded<QueuedWebhook>(new BoundedChannelOptions(queueCapacity)
            {
                FullMode = BoundedChannelFullMode.Wait,
                SingleReader = true,
                SingleWriter = false,
                AllowSynchronousContinuations = false
            });
            _workerLifetime = new CancellationTokenSource();
            _worker = ProcessQueueAsync(_queue.Reader, _extensionContext.TimeProvider, _workerLifetime.Token);
        }

        _ = destination;
        return diagnostics;
    }

    public ValueTask ExecuteAsync(CommittedActionContext context, JsonElement settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        cancellationToken.ThrowIfCancellationRequested();
        if (_disposed) throw new ObjectDisposedException(nameof(WebhookActionExecutor));
        if (_queue is null || _configuration.ValueKind != JsonValueKind.Object)
            throw new InvalidOperationException("Webhook profile validation did not prepare its delivery queue.");

        if (_configuration.TryGetProperty("enabled", out JsonElement enabled) && enabled.ValueKind == JsonValueKind.False)
        {
            Record(context, ReadString(settings, "event", context.EventName ?? string.Empty), "Disabled", 0, null, null, null);
            return ValueTask.CompletedTask;
        }

        string eventName = ReadString(settings, "event", context.EventName ?? string.Empty);
        if (!IsSubscribed(eventName))
        {
            Record(context, eventName, "NotSubscribed", 0, null, null, null);
            return ValueTask.CompletedTask;
        }

        Uri destination;
        try
        {
            destination = ResolveDestination(context);
        }
        catch (Exception exception) when (exception is ArgumentException or UriFormatException)
        {
            Record(context, eventName, "Rejected", 0, null, null, "WEBHOOK_DESTINATION_INVALID");
            _extensionContext.ReportDiagnostic(new Diagnostic("WEBHOOK_DESTINATION_INVALID", DiagnosticSeverity.Warning,
                "Webhook delivery was rejected because its resolved destination did not pass the local destination policy.",
                SessionId: context.SessionId, SimulatorId: context.SimulatorId, CorrelationId: context.RuleId));
            _ = exception;
            return ValueTask.CompletedTask;
        }
        string mode = ReadString(settings, "faultMode", ReadString(_configuration, "faultMode", "normal"));
        int delayMs = ReadInt(settings, "deliveryDelayMs", ReadInt(_configuration, "deliveryDelayMs", 0, 0, 600_000), 0, 600_000);
        if (mode == "delayed" && delayMs == 0) delayMs = 1000;
        string formatter = ReadString(_configuration, "formatter");
        string signer = ReadString(_configuration, "signer");
        JsonElement config = _configuration.Clone();
        JsonElement actionSettings = settings.Clone();
        Guid actionId = Guid.NewGuid();
        QueuedWebhook notification = new(actionId, context, actionSettings, config, eventName, destination, formatter, signer, mode, delayMs);
        Record(context, eventName, "Queued", 0, null, null, null, actionId);
        if (!_queue.Writer.TryWrite(notification))
        {
            Record(context, eventName, "Rejected", 0, null, null, "WEBHOOK_QUEUE_FULL", actionId);
            _extensionContext.ReportDiagnostic(new Diagnostic("WEBHOOK_QUEUE_FULL", DiagnosticSeverity.Warning, "Webhook was rejected because its bounded delivery queue is full.", CorrelationId: context.RuleId));
        }

        return ValueTask.CompletedTask;
    }

    public ImmutableArray<PluginActionHistoryEntry> GetHistory()
    {
        lock (_historyGate) return _history.ToImmutableArray();
    }

    public async ValueTask<ImmutableArray<PluginActionHistoryEntry>> WaitForHistoryChangeAsync(long afterSequence, CancellationToken cancellationToken)
    {
        Task wait;
        lock (_historyGate)
        {
            if (_historySequence > afterSequence) return _history.ToImmutableArray();
            wait = _historyChanged.Task;
        }
        await wait.WaitAsync(cancellationToken).ConfigureAwait(false);
        return GetHistory();
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        if (_queue is not null) _queue.Writer.TryComplete();
        _workerLifetime?.Cancel();
        if (_worker is not null)
        {
            try { await _worker.ConfigureAwait(false); }
            catch (OperationCanceledException) { }
        }
        _client.Dispose();
        _workerLifetime?.Dispose();
    }

    private async Task ProcessQueueAsync(ChannelReader<QueuedWebhook> reader, TimeProvider timeProvider, CancellationToken cancellationToken)
    {
        await foreach (QueuedWebhook? item in reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
        {
            if (item.DelayMilliseconds > 0)
                await Task.Delay(TimeSpan.FromMilliseconds(item.DelayMilliseconds), timeProvider, cancellationToken).ConfigureAwait(false);
            if (item.FaultMode is "drop" or "dropped")
            {
                Record(item.Context, item.EventName, "Dropped", 0, null, null, "WEBHOOK_FAULT_DROP", item.ActionId);
                continue;
            }

            int deliveries = item.FaultMode == "duplicate" ? 2 : 1;
            for (int duplicateIndex = 0; duplicateIndex < deliveries; duplicateIndex++)
            {
                bool delivered = await DeliverWithRetriesAsync(item, duplicateIndex, cancellationToken).ConfigureAwait(false);
                if (!delivered) break;
            }
        }
    }

    private async Task<bool> DeliverWithRetriesAsync(QueuedWebhook item, int duplicateIndex, CancellationToken cancellationToken)
    {
        int maxAttempts = ReadInt(item.Configuration, "maxAttempts", 4, 1, 10);
        int timeoutMs = ReadInt(item.Configuration, "timeoutMs", 3000, 1, 600_000);
        int[] retryDelays = item.Configuration.TryGetProperty("retryDelaysMs", out JsonElement delayArray) && delayArray.ValueKind == JsonValueKind.Array
            ? delayArray.EnumerateArray().Select(delay => delay.GetInt32()).ToArray()
            : [200, 1000, 3000];
        for (int attempt = 1; attempt <= maxAttempts; attempt++)
        {
            DateTimeOffset started = _extensionContext.TimeProvider.GetUtcNow();
            try
            {
                WebhookMessage message = CreateMessage(item, started);
                if (item.FaultMode == "malformed") message = message with { Body = message.Body.Add((byte)'{') };
                if (item.FaultMode == "invalid-signature") message = TamperSignature(message);
                using CancellationTokenSource timeout = new(TimeSpan.FromMilliseconds(timeoutMs), _extensionContext.TimeProvider);
                using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
                using HttpRequestMessage request = new(HttpMethod.Post, message.Destination) { Content = new ByteArrayContent(message.Body.ToArray()) };
                request.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(message.ContentType);
                foreach (KeyValuePair<string, string> header in message.Headers)
                {
                    if (!request.Headers.TryAddWithoutValidation(header.Key, header.Value)) request.Content.Headers.TryAddWithoutValidation(header.Key, header.Value);
                }
                using HttpResponseMessage response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, linked.Token).ConfigureAwait(false);
                TimeSpan elapsed = _extensionContext.TimeProvider.GetUtcNow() - started;
                if (response.IsSuccessStatusCode)
                {
                    Record(item.Context, item.EventName, duplicateIndex > 0 ? "DuplicateDelivered" : "Delivered", attempt, (int)response.StatusCode, elapsed, null, item.ActionId);
                    return true;
                }

                string status = (int)response.StatusCode >= 500 || response.StatusCode is HttpStatusCode.RequestTimeout or (HttpStatusCode)429 ? "Retrying" : "Rejected";
                Record(item.Context, item.EventName, status, attempt, (int)response.StatusCode, elapsed, "WEBHOOK_RECEIVER_STATUS", item.ActionId);
                if (status == "Rejected" || attempt == maxAttempts) return false;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                Record(item.Context, item.EventName, "Cancelled", attempt, null, null, "WEBHOOK_DELIVERY_CANCELLED", item.ActionId);
                return false;
            }
            catch (OperationCanceledException)
            {
                Record(item.Context, item.EventName, attempt == maxAttempts ? "TimedOut" : "Retrying", attempt, null,
                    _extensionContext.TimeProvider.GetUtcNow() - started, "WEBHOOK_DELIVERY_TIMEOUT", item.ActionId);
                if (attempt == maxAttempts) return false;
            }
            catch (Exception exception) when (exception is HttpRequestException or IOException or InvalidOperationException or FormatException or CryptographicException or ArgumentException)
            {
                Record(item.Context, item.EventName, attempt == maxAttempts ? "Failed" : "Retrying", attempt, null,
                    _extensionContext.TimeProvider.GetUtcNow() - started, "WEBHOOK_DELIVERY_FAILED", item.ActionId);
                _ = exception;
                if (attempt == maxAttempts) return false;
            }

            int retryIndex = Math.Min(attempt - 1, retryDelays.Length - 1);
            if (retryIndex >= 0 && retryDelays[retryIndex] > 0)
                await Task.Delay(TimeSpan.FromMilliseconds(retryDelays[retryIndex]), _extensionContext.TimeProvider, cancellationToken).ConfigureAwait(false);
        }
        return false;
    }

    private WebhookMessage CreateMessage(QueuedWebhook item, DateTimeOffset attemptTime)
    {
        IWebhookPayloadFormatter formatter = _extensionContext.Resolver.Create<IWebhookPayloadFormatter>(item.FormatterId, EmptyObject(), _extensionContext);
        IWebhookSignatureProvider signer = _extensionContext.Resolver.Create<IWebhookSignatureProvider>(item.SignerId, EmptyObject(), _extensionContext);
        try
        {
            WebhookMessage message = formatter.Format(new WebhookFormatContext(item.Context, item.ActionSettings, item.Configuration, item.ActionId.ToString("N", CultureInfo.InvariantCulture))) with { Destination = item.Destination };
            string secret = ReadSecret(item.Configuration);
            string? privateKey = ReadOptionalString(item.Configuration, "privateKeyPem") ?? _generatedRsaPrivateKey;
            WebhookSigningContext signing = new(secret, ReadOptionalString(item.Configuration, "publicKey"), privateKey,
                ReadOptionalString(item.Configuration, "webhookId"), attemptTime, item.ActionId.ToString("N", CultureInfo.InvariantCulture));
            return signer.Sign(message, signing);
        }
        finally
        {
            if (formatter is IAsyncDisposable formatterDisposable) formatterDisposable.DisposeAsync().AsTask().GetAwaiter().GetResult();
            if (signer is IAsyncDisposable signerDisposable) signerDisposable.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    private Uri ResolveDestination(CommittedActionContext context)
    {
        Uri target;
        string? dynamicPath = ReadOptionalString(_configuration, "requestDestinationPath");
        if (!string.IsNullOrWhiteSpace(dynamicPath) && context.Request is { } request && TryGetPath(request, dynamicPath, out JsonElement value) && value.ValueKind == JsonValueKind.String)
            target = new Uri(value.GetString()!, UriKind.Absolute);
        else
            target = new Uri(ReadString(_configuration, "callbackUrl"), UriKind.Absolute);
        ValidateLocalDestination(target, _configuration);
        return target;
    }

    private bool IsSubscribed(string eventName)
    {
        if (!_configuration.TryGetProperty("subscriptions", out JsonElement events) || events.ValueKind != JsonValueKind.Array) return false;
        return events.EnumerateArray().Any(item => item.ValueKind == JsonValueKind.String && StringComparer.Ordinal.Equals(item.GetString(), eventName));
    }

    private void ValidateExtension<T>(string id, string pointer, List<Diagnostic> diagnostics) where T : class
    {
        if (string.IsNullOrWhiteSpace(id) || !_extensionContext.Resolver.Describe<T>().Any(descriptor => StringComparer.Ordinal.Equals(descriptor.Id, id)))
            diagnostics.Add(Error("WEBHOOK_EXTENSION_NOT_FOUND", "Configured webhook formatter or signer is not registered.", pointer));
    }

    private static void ValidateDestination(Uri target, JsonElement settings)
    {
        if (target.Scheme is not ("http" or "https") || !string.IsNullOrEmpty(target.UserInfo) || !string.IsNullOrEmpty(target.Fragment) ||
            !IPAddress.TryParse(target.Host.Trim('[', ']'), out IPAddress? address))
            throw new ArgumentException("Webhook destinations must be absolute HTTP(S) URLs with a literal IP address and no credentials or fragment.");
        if (IPAddress.IsLoopback(address)) return;
        if (settings.TryGetProperty("allowedAddresses", out JsonElement allowed) && allowed.ValueKind == JsonValueKind.Array &&
            IsPrivateAddress(address) && allowed.EnumerateArray().Any(item => item.ValueKind == JsonValueKind.String && IPAddress.TryParse(item.GetString(), out IPAddress? configured) && configured.Equals(address))) return;
        throw new ArgumentException("Webhook destinations must be loopback or an explicitly configured private/container IP in allowedAddresses.");
    }

    private static bool IsPrivateAddress(IPAddress address)
    {
        if (address.AddressFamily == AddressFamily.InterNetworkV6)
            return address.IsIPv6LinkLocal || (address.GetAddressBytes()[0] & 0xFE) == 0xFC;
        byte[] bytes = address.GetAddressBytes();
        return bytes[0] == 10 || (bytes[0] == 172 && bytes[1] is >= 16 and <= 31) || (bytes[0] == 192 && bytes[1] == 168);
    }

    private static void ValidateLocalDestination(Uri target, JsonElement settings) => ValidateDestination(target, settings);

    private static bool TryReadDestination(JsonElement settings, out Uri? destination, out string error)
    {
        destination = null;
        error = string.Empty;
        try
        {
            destination = new Uri(ReadString(settings, "callbackUrl"), UriKind.Absolute);
            ValidateDestination(destination, settings);
            return true;
        }
        catch (Exception exception) when (exception is ArgumentException or UriFormatException)
        {
            error = exception.Message;
            return false;
        }
    }

    private static bool TryReadSecret(JsonElement settings, out string secret, out string error)
    {
        secret = ReadString(settings, "secret", string.Empty);
        string environmentName = ReadString(settings, "secretEnvironmentVariable", string.Empty);
        if (environmentName.Length > 0) secret = Environment.GetEnvironmentVariable(environmentName) ?? string.Empty;
        error = secret.Length == 0 ? "Webhook signing secret or a configured environment variable is required." : string.Empty;
        return error.Length == 0;
    }

    private static string ReadSecret(JsonElement settings)
    {
        if (!TryReadSecret(settings, out string secret, out string error)) throw new InvalidOperationException(error);
        return secret;
    }

    private void Record(CommittedActionContext context, string eventName, string status, int attempt, int? statusCode, TimeSpan? duration, string? diagnosticCode, Guid? actionId = null)
    {
        PluginActionHistoryEntry entry;
        TaskCompletionSource changed;
        lock (_historyGate)
        {
            entry = new PluginActionHistoryEntry(++_historySequence, actionId ?? Guid.NewGuid(), _extensionContext.TimeProvider.GetUtcNow(),
                context.SimulatorId, eventName, status, attempt, statusCode, duration, diagnosticCode);
            _history.Enqueue(entry);
            while (_history.Count > ReadInt(_configuration, "historyCapacity", MaximumHistory, 1, MaximumHistory)) _history.Dequeue();
            changed = _historyChanged;
            _historyChanged = NewSignal();
        }
        changed.TrySetResult();
        _extensionContext.ReportDiagnostic(new Diagnostic("WEBHOOK_" + status.ToUpperInvariant(),
            status is "Failed" or "TimedOut" or "Cancelled" or "Rejected" ? DiagnosticSeverity.Warning : DiagnosticSeverity.Information,
            $"Webhook event '{eventName}' status: {status}.", SessionId: context.SessionId, SimulatorId: context.SimulatorId, CorrelationId: context.RuleId));
    }

    private static bool TryGetPath(JsonElement source, string path, out JsonElement value)
    {
        if (source.ValueKind == JsonValueKind.String && !path.Contains('.', StringComparison.Ordinal))
        {
            string body = source.GetString() ?? string.Empty;
            foreach (string pair in body.Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                string[] parts = pair.Split('=', 2);
                if (StringComparer.Ordinal.Equals(Uri.UnescapeDataString(parts[0].Replace('+', ' ')), path))
                {
                    string decoded = Uri.UnescapeDataString((parts.Length == 2 ? parts[1] : string.Empty).Replace('+', ' '));
                    using JsonDocument parsed = JsonDocument.Parse(JsonSerializer.Serialize(decoded));
                    value = parsed.RootElement.Clone();
                    return true;
                }
            }
            value = default;
            return false;
        }

        value = source;
        foreach (string part in path.Split('.', StringSplitOptions.RemoveEmptyEntries))
        {
            if (value.ValueKind != JsonValueKind.Object || !value.TryGetProperty(part, out value)) return false;
        }
        return true;
    }

    private static WebhookMessage TamperSignature(WebhookMessage message)
    {
        if (message.Headers.Count > 0)
        {
            string first = message.Headers.Keys.First();
            return message with { Headers = message.Headers.SetItem(first, "invalid-signature") };
        }
        string body = Encoding.UTF8.GetString(message.Body.AsSpan());
        if (body.Contains("hmacSignature", StringComparison.Ordinal))
            body = System.Text.RegularExpressions.Regex.Replace(body, "\\\"hmacSignature\\\"\\s*:\\s*\\\"[^\\\"]*\\\"", "\"hmacSignature\":\"invalid\"", System.Text.RegularExpressions.RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
        return message with { Body = Encoding.UTF8.GetBytes(body).ToImmutableArray() };
    }

    private static void ValidateFaultMode(string mode, List<Diagnostic> diagnostics)
    {
        if (mode is not ("normal" or "duplicate" or "delayed" or "drop" or "dropped" or "malformed" or "invalid-signature"))
            diagnostics.Add(Error("WEBHOOK_FAULT_MODE_INVALID", "faultMode must be normal, duplicate, delayed, dropped, malformed, or invalid-signature.", "/webhooks/faultMode"));
    }

    private static Diagnostic Error(string code, string message, string pointer) => new(code, DiagnosticSeverity.Error, message, JsonPointer: pointer);
    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
    private static JsonElement EmptyObject() => JsonDocument.Parse("{}").RootElement.Clone();
    private static string ReadString(JsonElement json, string name, string? fallback = null) =>
        json.ValueKind == JsonValueKind.Object && json.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()!
            : fallback ?? throw new ArgumentException($"Webhook setting '{name}' is required.");
    private static string? ReadOptionalString(JsonElement json, string name) =>
        json.ValueKind == JsonValueKind.Object && json.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
    private static int ReadInt(JsonElement json, string name, int fallback, int minimum, int maximum)
    {
        if (!json.TryGetProperty(name, out JsonElement value)) return fallback;
        if (!value.TryGetInt32(out int parsed) || parsed < minimum || parsed > maximum) throw new ArgumentOutOfRangeException(name);
        return parsed;
    }
    private static int ReadIntValidated(JsonElement json, string name, int fallback, int minimum, int maximum, List<Diagnostic> diagnostics, string pointer)
    {
        if (!json.TryGetProperty(name, out JsonElement value)) return fallback;
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out int parsed) || parsed < minimum || parsed > maximum)
        {
            diagnostics.Add(Error("WEBHOOK_SETTING_INVALID", $"{name} must be an integer in range {minimum}..{maximum}.", pointer));
            return fallback;
        }
        return parsed;
    }

    private sealed record QueuedWebhook(Guid ActionId, CommittedActionContext Context, JsonElement ActionSettings, JsonElement Configuration,
        string EventName, Uri Destination, string FormatterId, string SignerId, string FaultMode, int DelayMilliseconds);
}
