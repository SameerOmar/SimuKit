using System.Text.Json;
using System.Text.Json.Nodes;
using SimuKit.Studio.ViewModels;
using Xunit;

namespace SimuKit.Studio.Tests;

/// <summary>Checks HTTP graphical rule fields and portable JSON preservation.</summary>
public sealed class StudioHttpRuleViewModelTests
{
    /// <summary>Edits HTTP match/response fields while retaining unsupported properties.</summary>
    [Fact]
    public void GraphicalHttpFieldsRoundTripAndPreserveUnknownMatchAndBodyProperties()
    {
        JsonObject source = JsonNode.Parse("""
            {
              "match": {
                "method": "POST",
                "path": "/api/payments",
                "headers": { "x-mode": "safe" },
                "query": { "version": "1" },
                "contentType": "application/json",
                "body": [ { "jsonPath": "$.amount", "operator": "greaterThan", "value": 0, "vendor": "kept" } ],
                "vendorMatcher": { "enabled": true }
              }
            }
            """)!.AsObject();
        StudioRuleViewModel rule = new("payment", 7, "http", "POST /api/payments", """
            { "statusCode": 201, "contentType": "application/json", "body": { "ok": true }, "headers": { "x-result": "accepted" } }
            """, original: source);

        Assert.Equal("safe", rule.RequestHeaders.Single().Value);
        Assert.Equal("1", rule.RequestQuery.Single().Value);
        Assert.Equal("greaterThan", rule.BodyConditions.Single().Operation);
        Assert.Equal("accepted", rule.ResponseHeaders.Single().Value);
        Assert.True(rule.ResponseBodyIsJson);
        rule.RequestHeaders.Single().Value = "strict";
        rule.RequestContentType = "application/problem+json";
        rule.ResponseDelayMs = 35;
        using (JsonDocument responseDocument = JsonDocument.Parse(rule.ResponseJson))
        {
            Assert.Equal(JsonValueKind.Object, responseDocument.RootElement.GetProperty("body").ValueKind);
            Assert.Equal(35, responseDocument.RootElement.GetProperty("delayMs").GetInt32());
        }

        JsonObject match = (JsonObject)source["match"]!.DeepClone();
        rule.ApplyHttpMatch(match);
        Assert.Equal("strict", match["headers"]!["x-mode"]!.GetValue<string>());
        Assert.Equal("1", match["query"]!["version"]!.GetValue<string>());
        Assert.Equal("application/problem+json", match["contentType"]!.GetValue<string>());
        Assert.True(match["vendorMatcher"]!["enabled"]!.GetValue<bool>());
        Assert.Equal("kept", match["body"]![0]!["vendor"]!.GetValue<string>());

        JsonObject response = JsonNode.Parse(rule.ResponseJson)!.AsObject();
        rule.ApplyHttpResponseHeaders(response);
        Assert.Equal("accepted", response["headers"]!["x-result"]!.GetValue<string>());
    }

    /// <summary>Copies the complete HTTP graphical model when duplicating a route.</summary>
    [Fact]
    public void DuplicateCopiesHttpMatchAndResponseHeaderRows()
    {
        StudioRuleViewModel source = new("source", 0, "http", "GET /", "{}", original: JsonNode.Parse("""
            { "match": { "method": "GET", "path": "/", "headers": { "x-mode": "safe" }, "body": [ { "jsonPath": "$.id", "value": 4 } ] } }
            """)!.AsObject());
        StudioRuleViewModel duplicate = new("duplicate", 0, "http", source.MatcherValue, source.ResponseJson);
        source.CopyHttpFieldsTo(duplicate);

        Assert.Equal("safe", Assert.Single(duplicate.RequestHeaders).Value);
        Assert.Equal("$.id", Assert.Single(duplicate.BodyConditions).JsonPath);
        Assert.NotSame(source.RequestHeaders[0], duplicate.RequestHeaders[0]);
    }
}
