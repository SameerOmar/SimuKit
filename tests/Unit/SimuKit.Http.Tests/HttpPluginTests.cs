// -----------------------------------------------------------------------
//  <copyright file="HttpPluginTests.cs" company="Excerya">
//      Author: Sameer Omar
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using SimuKit.Abstractions.Models;
using SimuKit.Abstractions.Plugins;
using SimuKit.Protocol.Http;
using SimuKit.Transport.Http;

namespace SimuKit.Http.Tests;

/// <summary>Tests HTTP plugin contracts, settings safety, and protocol metadata normalization.</summary>
public sealed class HttpPluginTests
{
    /// <summary>HTTP listener settings reject wildcard or remote binding and bound limits.</summary>
    [Theory]
    [InlineData("""{"host":"0.0.0.0"}""")]
    [InlineData("""{"host":"192.0.2.1"}""")]
    [InlineData("""{"port":65536}""")]
    [InlineData("""{"maximumRequestBodyBytes":0}""")]
    [InlineData("""{"unexpected":true}""")]
    public void HttpTransportRejectsUnsafeOrInvalidSettings(string json)
    {
        using JsonDocument settings = JsonDocument.Parse(json);
        Assert.ThrowsAny<ArgumentException>(() => HttpSettings.Parse(settings.RootElement));
    }

    /// <summary>Ends an idle HTTP receive stream cleanly when its owning Simulator is canceled.</summary>
    [Fact]
    public async Task HttpReceiveCancellationCompletesChannelWithoutThrowing()
    {
        using JsonDocument settings = JsonDocument.Parse("""{"host":"127.0.0.1","port":0}""");
        HttpTransportAdapter adapter = new(settings.RootElement, TimeProvider.System, _ => { });
        await adapter.StartAsync(new TransportStartContext("http-cancel-test", CancellationToken.None), CancellationToken.None).ConfigureAwait(true);
        using CancellationTokenSource cancellation = new();
        await using IAsyncEnumerator<TransportEnvelope> receiver = adapter.ReceiveAsync(cancellation.Token).GetAsyncEnumerator(cancellation.Token);
        Task<bool> pendingRead = receiver.MoveNextAsync().AsTask();

        cancellation.Cancel();

        Assert.False(await pendingRead.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(true));
        await adapter.StopAsync(CancellationToken.None).ConfigureAwait(true);
    }

    /// <summary>Callback targets require an explicit allowlist, IP literal and opt-in for private/loopback ranges.</summary>
    [Fact]
    public void HttpCallbacksRequireExplicitPrivateTargetOptIn()
    {
        using JsonDocument privateTarget = JsonDocument.Parse("""{"callbackAllowlist":{"test":"http://127.0.0.1:8080/notify"}}""");
        Assert.Throws<ArgumentException>(() => HttpSettings.Parse(privateTarget.RootElement));
        using JsonDocument dnsTarget = JsonDocument.Parse("""{"callbackAllowlist":{"test":"https://example.org/notify"}}""");
        Assert.Throws<ArgumentException>(() => HttpSettings.Parse(dnsTarget.RootElement));
        using JsonDocument optedIn = JsonDocument.Parse("""{"callbackAllowlist":{"test":"http://127.0.0.1:8080/notify"},"allowPrivateCallbackTargets":true}""");
        Assert.Equal("http://127.0.0.1:8080/notify", HttpSettings.Parse(optedIn.RootElement).CallbackAllowlist["test"].ToString());
    }

    /// <summary>HTTP protocol exposes method, path, multivalue query and headers while retaining a JSON body.</summary>
    [Fact]
    public void HttpProtocolDecodesTypedRequestMetadataAndEncodesJson()
    {
        ImmutableDictionary<string, string> metadata = ImmutableDictionary<string, string>.Empty
            .Add("simukit.http.method", "POST")
            .Add("simukit.http.path", "/api/payments")
            .Add("simukit.http.query", """{"mode":["test","retry"]}""")
            .Add("simukit.http.headers", """{"content-type":["application/json"],"x-trace":["abc"]}""");
        TransportEnvelope envelope = new TransportEnvelope("http", Encoding.UTF8.GetBytes("""{"amount":12.5}"""), correlationId: "req-1", metadata: metadata);
        HttpProtocolAdapter codec = new HttpProtocolAdapter();
        ProtocolDecodeResult decoded = codec.Decode(envelope, new ProtocolContext("payment", JsonDocument.Parse("{}").RootElement));
        Assert.Equal(ProtocolDecodeStatus.Valid, decoded.Status);
        Assert.NotNull(decoded.Message);
        Assert.Equal("POST /api/payments", decoded.Message.Command);
        Assert.Equal(12.5, decoded.Message.Payload.GetProperty("amount").GetDouble());
        Assert.Equal("""["test","retry"]""", decoded.Message.Metadata["simukit.http.query.mode"]);
        Assert.Equal("""["abc"]""", decoded.Message.Metadata["simukit.http.header.x-trace"]);
        TransportEnvelope encoded = codec.Encode(new ProtocolMessage("protocol.http", "response", [], JsonDocument.Parse("""{"ok":true}""").RootElement,
            ImmutableDictionary<string, string>.Empty, "req-1"), new ProtocolContext("payment", JsonDocument.Parse("{}").RootElement));
        Assert.Equal("""{"ok":true}""", Encoding.UTF8.GetString(encoded.Payload.AsSpan()));
        Assert.Equal("application/json; charset=utf-8", encoded.Metadata["simukit.response.contentType"]);
    }

    /// <summary>Registers HTTP transport and protocol under independent extensible IDs.</summary>
    [Fact]
    public void HttpPluginsRegisterTheirSeparateContracts()
    {
        CapturingRegistry registry = new CapturingRegistry();
        new HttpTransportPlugin().Register(registry);
        new HttpProtocolPlugin().Register(registry);
        Assert.Contains(registry.Descriptors, descriptor => descriptor.Id == "transport.http" && descriptor.ContractType == typeof(ITransportAdapter));
        Assert.Contains(registry.Descriptors, descriptor => descriptor.Id == "protocol.http" && descriptor.ContractType == typeof(IProtocolAdapter));
    }

    private sealed class CapturingRegistry : IPluginRegistry
    {
        public List<ExtensionDescriptor> Descriptors { get; } = [];
        public void Register<TContract>(string id, IExtensionFactory<TContract> factory, ExtensionDescriptor descriptor) where TContract : class
        {
            Assert.Equal(id, descriptor.Id);
            Descriptors.Add(descriptor);
        }
    }
}
