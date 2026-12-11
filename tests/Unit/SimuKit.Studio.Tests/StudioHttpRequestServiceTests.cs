// -----------------------------------------------------------------------
//  <copyright file="StudioHttpRequestServiceTests.cs" company="Excerya">
//      Copyright (c) Excerya. All rights reserved.
//  </copyright>
// -----------------------------------------------------------------------

using System.Net;
using System.Text;
using SimuKit.Studio.Core;
using SimuKit.Studio.ViewModels;
using Xunit;

namespace SimuKit.Studio.Tests;

/// <summary>Verifies HTTP preview request bounds and endpoint restrictions.</summary>
public sealed class StudioHttpRequestServiceTests
{
    /// <summary>Request preview sends the selected request and returns actual response metadata.</summary>
    [Fact]
    public async Task SendsRequestAndReturnsResponseDetails()
    {
        CapturingHandler handler = new();
        using StudioHttpRequestService service = new(handler: handler);

        StudioHttpRequestResult result = await service.SendAsync("http://127.0.0.1:5100/", "POST", "/api/payments?dryRun=true",
            "{\"X-Preview\":\"yes\"}", "{\"amount\":12}");

        Assert.Equal(HttpMethod.Post, handler.Method);
        Assert.Equal("http://127.0.0.1:5100/api/payments?dryRun=true", handler.Uri?.ToString());
        Assert.Equal("{\"amount\":12}", handler.Body);
        Assert.Equal("yes", handler.HeaderValue);
        Assert.Equal(201, result.StatusCode);
        Assert.Contains("X-Result: ok", result.Headers, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("{\"accepted\":true}", result.Body);
        Assert.Contains("127.0.0.1:5100", result.RequestUri, StringComparison.Ordinal);
    }

    /// <summary>Preview rejects external endpoints and cross-authority request paths before sending.</summary>
    [Theory]
    [InlineData("https://127.0.0.1:5100/", "/api/status")]
    [InlineData("http://example.com/", "/api/status")]
    [InlineData("http://127.0.0.1:5100/", "//example.com/path")]
    public async Task RejectsUntrustedRequestTargets(string endpoint, string path)
    {
        CapturingHandler handler = new();
        using StudioHttpRequestService service = new(handler: handler);
        await Assert.ThrowsAnyAsync<Exception>(() => service.SendAsync(endpoint, "GET", path, "{}", string.Empty));
        Assert.Null(handler.Method);
    }

    /// <summary>HTTP request command does not report or fabricate an offline route evaluation.</summary>
    [Fact]
    public async Task ViewModelRequiresAnActiveSessionBeforeSending()
    {
        CapturingHandler handler = new();
        using StudioHttpRequestService service = new(handler: handler);
        WorkspaceViewModel viewModel = new(null!, null!, null!, null!, null!, httpRequests: service);

        await viewModel.SendHttpRequestCommand.ExecuteAsync(null);

        Assert.Contains("No request was sent", viewModel.HttpRequestStatus, StringComparison.Ordinal);
        Assert.Null(handler.Method);
    }

    private sealed class CapturingHandler : HttpMessageHandler
    {
        public HttpMethod? Method { get; private set; }
        public Uri? Uri { get; private set; }
        public string? Body { get; private set; }
        public string? HeaderValue { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Method = request.Method;
            Uri = request.RequestUri;
            Body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            request.Headers.TryGetValues("X-Preview", out IEnumerable<string>? values);
            HeaderValue = values?.SingleOrDefault();
            HttpResponseMessage response = new(HttpStatusCode.Created) { Content = new StringContent("{\"accepted\":true}", Encoding.UTF8, "application/json") };
            response.Headers.TryAddWithoutValidation("X-Result", "ok");
            return response;
        }
    }
}
