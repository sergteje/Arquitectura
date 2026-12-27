using System.Text.Json.Nodes;
using BuildingBlocks.Abstractions.Mediator;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Modules.LabRequests.Api;
using Modules.LabRequests.Contracts;
using Moq;
using Xunit;
using static ResulTus.AspNetCore.ResultEndpointMetadataExtensions;

namespace Arquitectura.Tests.Host;

public sealed class LabRequestResponseMetadataTests
{
    private const string Root = "/api/organizations/{organizationId:long}/lab-requests";
    private const string Before = "/metadata-before";
    private const string After = "/metadata-after";
    private const string Spreadsheet = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    [Fact]
    public async Task LabRequestsResponseMetadataMatchesNativeDeclarationsAndPreservesNativeOverrides()
    {
        var token = TestContext.Current.CancellationToken;
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddOpenApi();
        builder.Services.AddAuthorization();
        builder.Services.AddSingleton(Mock.Of<ISender>());

        await using var app = builder.Build();
        app.MapLabRequestsEndpoints(importEnabled: true);

        // These reference routes intentionally retain the previous native metadata declarations.
        // Handlers are never invoked: response contracts are compared using the real API Explorer
        // and generated OpenAPI document from the same ASP.NET Core host.
        var pairs = new List<(string Method, string Actual, string Expected)>();
        void AddNative<T>(string method, string suffix, int success, params int[] problems)
        {
            var route = app.MapMethods(Before + Root + suffix, [method], static () => Results.Ok())
                .RequireAuthorization().RequireRateLimiting(method == "GET" ? "read" : "write");
            route.Produces<T>(success);
            foreach (var problem in problems)
                route.ProducesProblem(problem);

            pairs.Add((method, Normalize(Root + suffix), Normalize(Before + Root + suffix)));
        }

        AddNative<LabRequestPage>("GET", "/", 200, 400, 403, 404);
        AddNative<LabRequestAuditPage>("GET", "/audit", 200, 400, 403, 404);
        AddNative<LabRequestDto>("GET", "/{requestId:long}", 200, 400, 403, 404);
        AddNative<LabRequestHistoryPage>("GET", "/{requestId:long}/history", 200, 400, 403, 404);
        AddNative<LabRequestTraceDto>("GET", "/{requestId:long}/trace", 200);
        AddNative<LabRequestTraceDto>("POST", "/{requestId:long}/links/{otherId:long}", 200, 400, 403, 404, 409);
        AddNative<LabRequestTraceDto>("POST", "/{requestId:long}/attachments/{documentId:guid}", 200, 400, 403, 404, 409);
        AddNative<LabRequestDto>("POST", "/", 201, 400, 403, 404, 409);
        AddNative<LabRequestDto>("PUT", "/{requestId:long}", 200, 400, 403, 404, 409);
        AddNative<LabRequestSubmissionDto>("POST", "/{requestId:long}/submit", 200, 400, 403, 404, 409);
        AddNative<LabCustomFieldSchemaDto>("GET", "/custom-fields", 200, 400, 403, 404);
        AddNative<LabCustomFieldSchemaDto>("GET", "/custom-fields/admin", 200, 400, 403, 404);
        AddNative<MutationLabCustomFieldDto>("POST", "/custom-fields", 201, 400, 403, 404, 409);
        AddNative<MutationLabCustomFieldDto>("PUT", "/custom-fields/{fieldId:long}", 200, 400, 403, 404, 409);
        AddNative<LabRequestImportPreview>("POST", "/imports/{documentId:guid}/preview", 200, 400, 403, 404);
        AddNative<LabRequestImportReceipt>("POST", "/imports/{previewId:guid}/commit", 200, 400, 403, 404, 409);
        AddNative<LabRequestTransitionDto>("POST", "/{requestId:long}/transitions/{action}", 200, 400, 403, 404, 409);

        // Native schemas and content types must take priority, even when a caller selects
        // the same status in ProducesResult. These are control routes, not application APIs.
        app.MapGet(Before + "/validation", static () => Results.Ok())
            .Produces<LabRequestDto>().ProducesValidationProblem().ProducesProblem(403).Produces(429);
        app.MapGet(After + "/validation", static () => Results.Ok())
            .ProducesValidationProblem().Produces(429).ProducesResult<LabRequestDto>(200, 400, 403, 429);
        pairs.Add(("GET", After + "/validation", Before + "/validation"));

        app.MapGet(Before + "/download", static () => Results.Ok())
            .Produces(200, contentType: "application/pdf", additionalContentTypes: ["text/csv", Spreadsheet])
            .ProducesProblem(404).ProducesProblem(403);
        app.MapGet(After + "/download", static () => Results.Ok())
            .Produces(200, contentType: "application/pdf", additionalContentTypes: ["text/csv", Spreadsheet])
            .ProducesResult<LabRequestDto>(200, 404, 403);
        pairs.Add(("GET", After + "/download", Before + "/download"));

        app.MapOpenApi();
        await app.StartAsync(token);

        using var client = app.GetTestClient();
        using var response = await client.GetAsync("/openapi/v1.json", token);
        response.EnsureSuccessStatusCode();
        var paths = JsonNode.Parse(await response.Content.ReadAsStringAsync(token))!["paths"]!.AsObject();

        var descriptions = app.Services.GetRequiredService<IApiDescriptionGroupCollectionProvider>()
            .ApiDescriptionGroups.Items.SelectMany(group => group.Items).ToArray();

        // Fail if a route were inadvertently added or removed from the pilot without its
        // reference metadata being recorded.
        descriptions.Count(description => Normalize(description.RelativePath ?? string.Empty).StartsWith(
            Normalize(Root), StringComparison.Ordinal)).Should().Be(17);

        foreach (var (method, actual, expected) in pairs)
        {
            var actualDescription = descriptions.Single(description =>
                description.HttpMethod == method && Normalize(description.RelativePath ?? string.Empty) == actual);
            var expectedDescription = descriptions.Single(description =>
                description.HttpMethod == method && Normalize(description.RelativePath ?? string.Empty) == expected);
            DescribeResponses(actualDescription).Should().Equal(DescribeResponses(expectedDescription),
                "the API Explorer response statuses, CLR payload types and media types must stay unchanged for {0} {1}",
                method, actual);

            var operation = method.ToLowerInvariant();
            var actualResponses = paths[actual]![operation]!["responses"];
            var nativeResponses = paths[expected]![operation]!["responses"];
            actualResponses.Should().NotBeNull();
            nativeResponses.Should().NotBeNull();
            JsonNode.DeepEquals(actualResponses, nativeResponses).Should().BeTrue(
                "the generated OpenAPI statuses, content and response schemas must match native metadata for {0} {1}",
                method, actual);
        }

        var endpoints = ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>().ToArray();
        IProducesResponseTypeMetadata Metadata(string path, int status) => endpoints
            .Single(endpoint => endpoint.RoutePattern.RawText == path).Metadata
            .OfType<IProducesResponseTypeMetadata>().Single(metadata => metadata.StatusCode == status);

        Metadata(After + "/validation", 400).Type.Should().Be(Metadata(Before + "/validation", 400).Type);
        Metadata(After + "/validation", 400).ContentTypes.Should().Contain("application/problem+json");
        Metadata(After + "/validation", 429).Type.Should().Be(typeof(void));
        Metadata(After + "/validation", 429).ContentTypes.Should().BeEmpty();
        Metadata(After + "/download", 200).ContentTypes.Should().BeEquivalentTo(
            new[] { "application/pdf", "text/csv", Spreadsheet });
    }

    private static string Normalize(string path) => "/" + path.Trim('/')
        .Replace(":long", string.Empty, StringComparison.Ordinal)
        .Replace(":guid", string.Empty, StringComparison.Ordinal);

    private static string[] DescribeResponses(ApiDescription description) => description.SupportedResponseTypes
        .OrderBy(response => response.StatusCode)
        .Select(response => $"{response.StatusCode}|{response.Type?.FullName}|{string.Join(",", response.ApiResponseFormats
            .Select(format => format.MediaType).Order(StringComparer.Ordinal))}")
        .ToArray();
}
