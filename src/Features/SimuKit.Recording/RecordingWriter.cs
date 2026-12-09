// -----------------------------------------------------------------------
//  <copyright file="RecordingWriter.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SimuKit.Recording;

/// <summary>Writes bounded version 1 JSONL captures.</summary>
public sealed class RecordingWriter : IAsyncDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new() { Converters = { new JsonStringEnumConverter() } };
    private readonly Stream _stream;
    private readonly RecordingOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly DateTimeOffset _startedAt;
    private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly long _startedTimestamp;
    private readonly Dictionary<string, long> _connectionTimestamps = new(StringComparer.Ordinal);
    private long _dataBytes;
    private int _count;
    private bool _disposed;
    private string? _failureCode;

    /// <summary>Creates a writer and emits its header.</summary>
    public RecordingWriter(Stream stream, RecordingOptions? options = null, TimeProvider? timeProvider = null, string transportId = "tcp")
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanWrite) throw new ArgumentException("The capture stream must be writable.", nameof(stream));
        _stream = stream;
        _options = options ?? new RecordingOptions();
        _timeProvider = timeProvider ?? TimeProvider.System;
        ArgumentException.ThrowIfNullOrWhiteSpace(transportId);
        if (transportId.Length > 64) throw new ArgumentOutOfRangeException(nameof(transportId));
        _startedAt = _timeProvider.GetUtcNow();
        _startedTimestamp = _timeProvider.GetTimestamp();
        CaptureId = Guid.NewGuid().ToString("N");
        WriteLine(JsonSerializer.SerializeToUtf8Bytes(new RecordingHeader("header", "1.0", CaptureId, transportId, _startedAt, _options.IncludePayload ? "raw" : "sanitized", null, null), JsonOptions));
    }

    /// <summary>Capture identifier.</summary>
    public string CaptureId { get; }

    /// <summary>Writes a forwarded byte chunk.</summary>
    public async ValueTask WriteAsync(string connectionId, CaptureDirection direction, ReadOnlyMemory<byte> payload, string? correlationId = null, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (string.IsNullOrWhiteSpace(connectionId) || connectionId.Length > 128) throw new ArgumentException("Connection identifier is invalid.", nameof(connectionId));
        if (correlationId is { Length: > 128 }) throw new ArgumentOutOfRangeException(nameof(correlationId));
        if (!Enum.IsDefined(direction)) throw new ArgumentOutOfRangeException(nameof(direction));
        if (payload.Length > _options.MaximumPayloadBytes)
        {
            _failureCode = "RECORDING_LIMIT";
            throw new RecordingException("RECORDING_LIMIT", "A payload exceeds the configured capture bound.");
        }
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_count >= _options.MaximumRecords || _dataBytes + payload.Length > _options.MaximumCaptureBytes)
            {
                _failureCode = "RECORDING_LIMIT";
                throw new RecordingException("RECORDING_LIMIT", "The configured capture bound was reached.");
            }
            long now = _timeProvider.GetTimestamp();
            long previous = _connectionTimestamps.TryGetValue(connectionId, out long previousTimestamp) ? previousTimestamp : _startedTimestamp;
            long delta = _timeProvider.GetElapsedTime(previous, now).Ticks;
            _connectionTimestamps[connectionId] = now;
            RecordingRecord record = new("record", _count + 1, delta, connectionId, direction, payload.Length,
                _options.IncludePayload ? Convert.ToBase64String(payload.Span) : null, !_options.IncludePayload, correlationId);
            byte[] line = JsonSerializer.SerializeToUtf8Bytes(record, JsonOptions);
            await WriteHashedLineAsync(line, cancellationToken).ConfigureAwait(false);
            _count++;
            _dataBytes += payload.Length;
        }
        finally { _gate.Release(); }
    }

    /// <summary>Completes the capture with a checksum footer.</summary>
    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_disposed) return;
            string digest = Convert.ToHexString(_hash.GetHashAndReset()).ToLowerInvariant();
            byte[] footer = JsonSerializer.SerializeToUtf8Bytes(new RecordingFooter("footer", _count, _dataBytes, digest, _failureCode is null, _failureCode), JsonOptions);
            await _stream.WriteAsync(footer).ConfigureAwait(false);
            await _stream.WriteAsync("\n"u8.ToArray()).ConfigureAwait(false);
            await _stream.FlushAsync().ConfigureAwait(false);
            _disposed = true;
        }
        finally { _gate.Release(); _hash.Dispose(); }
    }

    private void WriteLine(ReadOnlySpan<byte> line)
    {
        _stream.Write(line);
        _stream.WriteByte((byte)'\n');
    }

    private async ValueTask WriteHashedLineAsync(byte[] line, CancellationToken cancellationToken)
    {
        _hash.AppendData(line);
        _hash.AppendData("\n"u8);
        await _stream.WriteAsync(line, cancellationToken).ConfigureAwait(false);
        await _stream.WriteAsync("\n"u8.ToArray(), cancellationToken).ConfigureAwait(false);
    }
}
