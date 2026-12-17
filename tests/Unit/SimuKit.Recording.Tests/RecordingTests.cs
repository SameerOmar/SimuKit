// -----------------------------------------------------------------------
//  <copyright file="RecordingTests.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------
using System.Net;
using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;
using SimuKit.Recording;
using Xunit;

namespace SimuKit.Recording.Tests;

/// <summary>Validates bounded capture, redaction, import integrity, and replay matching.</summary>
public sealed class RecordingTests
{
    /// <summary>Round trips a raw capture and returns its captured response bytes.</summary>
    [Fact]
    public async Task RawCaptureRoundTripsAndReplaysByteSequence()
    {
        using MemoryStream stream = new();
        RecordingWriter writer = new(stream, new RecordingOptions(includePayload: true));
        try
        {
            await writer.WriteAsync("c1", CaptureDirection.ClientToUpstream, "REQ"u8.ToArray()).ConfigureAwait(true);
            await Task.Delay(25).ConfigureAwait(true);
            await writer.WriteAsync("c1", CaptureDirection.UpstreamToClient, new byte[] { 0, 1, 255 }).ConfigureAwait(true);
        }
        finally { await writer.DisposeAsync().ConfigureAwait(true); }
        stream.Position = 0;
        RecordingLoadResult loaded = await RecordingReader.LoadAsync(stream).ConfigureAwait(true);
        Assert.True(loaded.IsValid);
        ReplaySession replay = new(loaded.Document!, "c1", ReplayMatchMode.ExactSequence);
        Stopwatch stopwatch = Stopwatch.StartNew();
        byte[] actual = (await replay.ExchangeAsync("REQ"u8.ToArray()).ConfigureAwait(true)).ToArray();
        Assert.True(stopwatch.ElapsedMilliseconds >= 15);
        Assert.Equal(new byte[] { 0, 1, 255 }, actual);
    }

    /// <summary>Verifies default privacy and rejects replay from a sanitized capture.</summary>
    [Fact]
    public async Task DefaultCaptureRedactsPayloadAndCannotReplay()
    {
        using MemoryStream stream = new();
        RecordingWriter writer = new(stream);
        await writer.WriteAsync("c1", CaptureDirection.ClientToUpstream, "secret"u8.ToArray()).ConfigureAwait(true);
        await writer.DisposeAsync().ConfigureAwait(true);
        string jsonl = Encoding.UTF8.GetString(stream.ToArray());
        Assert.DoesNotContain(Convert.ToBase64String("secret"u8.ToArray()), jsonl);
        stream.Position = 0;
        RecordingDocument document = (await RecordingReader.LoadAsync(stream).ConfigureAwait(true)).Document!;
        Assert.Throws<RecordingException>(() => new ReplaySession(document, "c1", ReplayMatchMode.ExactSequence));
    }

    /// <summary>Rejects captures whose data does not match the checksum footer.</summary>
    [Fact]
    public async Task InvalidChecksumIsRejected()
    {
        using MemoryStream stream = new();
        RecordingWriter writer = new(stream, new RecordingOptions(includePayload: true));
        await writer.WriteAsync("c1", CaptureDirection.ClientToUpstream, new byte[] { 1 }).ConfigureAwait(true);
        await writer.DisposeAsync().ConfigureAwait(true);
        string[] lines = Encoding.UTF8.GetString(stream.ToArray()).Split('\n');
        JsonObject footer = JsonNode.Parse(lines[^2])!.AsObject();
        footer["Sha256"] = new string('0', 64);
        lines[^2] = footer.ToJsonString();
        byte[] text = Encoding.UTF8.GetBytes(string.Join('\n', lines));
        RecordingLoadResult result = await RecordingReader.LoadAsync(new MemoryStream(text)).ConfigureAwait(true);
        Assert.False(result.IsValid);
        Assert.NotEmpty(result.Diagnostics);
    }

    /// <summary>Reports ambiguous request matches instead of selecting one arbitrarily.</summary>
    [Fact]
    public async Task RequestMatchedReplayRejectsAmbiguousRequest()
    {
        using MemoryStream stream = new();
        RecordingWriter writer = new(stream, new RecordingOptions(includePayload: true));
        try
        {
            await writer.WriteAsync("c", CaptureDirection.ClientToUpstream, "same"u8.ToArray()).ConfigureAwait(true);
            await writer.WriteAsync("c", CaptureDirection.UpstreamToClient, "one"u8.ToArray()).ConfigureAwait(true);
            await writer.WriteAsync("c", CaptureDirection.ClientToUpstream, "same"u8.ToArray()).ConfigureAwait(true);
            await writer.WriteAsync("c", CaptureDirection.UpstreamToClient, "two"u8.ToArray()).ConfigureAwait(true);
        }
        finally { await writer.DisposeAsync().ConfigureAwait(true); }
        stream.Position = 0;
        RecordingDocument document = (await RecordingReader.LoadAsync(stream).ConfigureAwait(true)).Document!;
        ReplaySession replay = new(document, "c", ReplayMatchMode.RequestMatched);
        RecordingException exception = await Assert.ThrowsAsync<RecordingException>(async () => await replay.ExchangeAsync("same"u8.ToArray()).ConfigureAwait(true)).ConfigureAwait(true);
        Assert.Equal("REPLAY_MATCH_AMBIGUOUS", exception.Code);
    }

    /// <summary>Enforces loopback and explicit remote upstream policy.</summary>
    [Fact]
    public void ProxyRequiresLoopbackListenerAndExplicitRemoteUpstreamOptIn()
    {
        Assert.Throws<ArgumentException>(() => new TcpRecordingProxyOptions(IPAddress.Any, 0, new IPEndPoint(IPAddress.Loopback, 1)).Validate());
        Assert.Throws<ArgumentException>(() => new TcpRecordingProxyOptions(IPAddress.Loopback, 0, new IPEndPoint(IPAddress.Parse("8.8.8.8"), 1)).Validate());
    }

    /// <summary>Produces an explicitly incomplete segment when a recording bound is reached.</summary>
    [Fact]
    public async Task RecordingLimitMarksSegmentIncomplete()
    {
        using MemoryStream stream = new();
        RecordingWriter writer = new(stream, new RecordingOptions(includePayload: true, maximumRecords: 1));
        await writer.WriteAsync("c", CaptureDirection.ClientToUpstream, new byte[] { 1 }).ConfigureAwait(true);
        await Assert.ThrowsAsync<RecordingException>(async () => { await writer.WriteAsync("c", CaptureDirection.ClientToUpstream, new byte[] { 2 }).ConfigureAwait(true); }).ConfigureAwait(true);
        await writer.DisposeAsync().ConfigureAwait(true);
        stream.Position = 0;
        RecordingLoadResult loaded = await RecordingReader.LoadAsync(stream).ConfigureAwait(true);
        Assert.False(loaded.IsValid);
        Assert.Contains(loaded.Diagnostics, diagnostic => diagnostic.Code == "CAPTURE_CHECKSUM");
    }

    /// <summary>Replays the checked-in raw fixture with its recorded response delay.</summary>
    [Fact]
    public async Task ShippedReplayFixtureMatchesBytesAndTiming()
    {
        string root = FindRepositoryRoot();
        using FileStream stream = File.OpenRead(Path.Combine(root, "profiles", "recordings", "replay-smoke.jsonl"));
        RecordingLoadResult loaded = await RecordingReader.LoadAsync(stream).ConfigureAwait(true);
        Assert.True(loaded.IsValid);
        Assert.Equal("cash-acceptor", loaded.Document!.Header.SimulatorId);
        ReplaySession replay = new(loaded.Document!, "fixture-connection", ReplayMatchMode.ExactSequence);
        Stopwatch stopwatch = Stopwatch.StartNew();
        byte[] response = (await replay.ExchangeAsync("PING"u8.ToArray()).ConfigureAwait(true)).ToArray();
        Assert.Equal("PONG"u8.ToArray(), response);
        Assert.True(stopwatch.ElapsedMilliseconds >= 15);
    }

    private static string FindRepositoryRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "SimuKit.sln"))) directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("Could not locate SimuKit.sln.");
    }
}
