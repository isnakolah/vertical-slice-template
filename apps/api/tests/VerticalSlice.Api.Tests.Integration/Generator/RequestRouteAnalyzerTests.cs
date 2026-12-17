using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using VerticalSlice.Api.Tests.Integration.Errors;

namespace VerticalSlice.Api.Tests.Integration.Generator;

/// <summary>
/// ELG026–ELG028: a routed request's route, its [FromRoute] members, the other requests' routes and its promises agree,
/// or the build fails. Snippets are declared inside the app's namespace, where the app's IHasRequestPromises is found.
/// </summary>
public class RequestRouteAnalyzerTests
{
    private const string Namespace = """
        using Microsoft.AspNetCore.Mvc;

        namespace VerticalSlice.Api.Features.Things;

        """;

    // Promises for a snippet request, so only the rule a test is about can fire.
    private static string Promised(string request) =>
        $$"""
        : IHasRequestPromises<{{request}}>
        {
            public static void Promises(RequestPromises<{{request}}> promises) => promises.Allows(Audience.SignedIn).Answers();
        }
        """;

    [Fact(DisplayName = "ELG026: a route value no member takes, and a member the route has no value for, are an error")]
    public async Task RouteMeantForAnotherEndpoint_IsAnError()
    {
        // The mistake that started this: a member route given the Location constant of a user.
        ImmutableArray<Diagnostic> diagnostics = await ConsumerCompilation.AnalyzeRoutes(Namespace + $$"""
            [DeleteCommand("api/v1/users/{userId}")]
            public sealed record ThingMemberDeleteCommand([FromRoute] string ThingId, [FromRoute] string MemberId)
            {{Promised("ThingMemberDeleteCommand")}}
            """);

        diagnostics.Should().ContainSingle().Which.Should().Match<Diagnostic>(d =>
            d.Id == "ELG026"
            && d.Severity == DiagnosticSeverity.Error
            && d.GetMessage().Contains("'ThingMemberDeleteCommand'")
            && d.GetMessage().Contains("no [FromRoute] member takes {userId}")
            && d.GetMessage().Contains("the route has no value for [FromRoute] ThingId, MemberId"));
    }

    [Theory(DisplayName = "ELG026: route values matched by name, whatever their case, constraint or [FromRoute(Name)], pass")]
    [InlineData("api/v1/things/{id}", "[FromRoute] string Id")]
    [InlineData("api/v1/things/{id:int}", "[FromRoute] int Id")]
    [InlineData("/api/v1/things/{thing}/parts/{partId}", "[FromRoute(Name = \"thing\")] string ThingId, [FromRoute] string PartId")]
    [InlineData("api/v1/things", "[FromBody] string Body")]
    public async Task MatchingRouteValues_Pass(string route, string parameters)
    {
        ImmutableArray<Diagnostic> diagnostics = await ConsumerCompilation.AnalyzeRoutes(Namespace + $$"""
            [UpdateCommand("{{route}}")]
            public sealed record ThingUpdateCommand({{parameters}})
            {{Promised("ThingUpdateCommand")}}
            """);

        diagnostics.Should().BeEmpty();
    }

    [Fact(DisplayName = "ELG027: two requests on the same method and route are an error, whatever their route values are called")]
    public async Task SameMethodAndRoute_IsAnError()
    {
        ImmutableArray<Diagnostic> diagnostics = await ConsumerCompilation.AnalyzeRoutes(Namespace + $$"""
            [DeleteCommand("api/v1/things/{id}")]
            public sealed record ThingDeleteCommand([FromRoute] string Id)
            {{Promised("ThingDeleteCommand")}}

            [DeleteCommand("/api/v1/Things/{thingId}")]
            public sealed record ThingRemoveCommand([FromRoute] string ThingId)
            {{Promised("ThingRemoveCommand")}}
            """);

        diagnostics.Should().ContainSingle().Which.Should().Match<Diagnostic>(d =>
            d.Id == "ELG027"
            && d.Severity == DiagnosticSeverity.Error
            && d.GetMessage().Contains("'ThingRemoveCommand' answers DELETE /api/v1/Things/{thingId}, as 'ThingDeleteCommand' does"));
    }

    [Fact(DisplayName = "ELG027: one route with different methods passes")]
    public async Task SameRouteOtherMethod_Passes()
    {
        ImmutableArray<Diagnostic> diagnostics = await ConsumerCompilation.AnalyzeRoutes(Namespace + $$"""
            [DeleteCommand("api/v1/things/{id}")]
            public sealed record ThingDeleteCommand([FromRoute] string Id)
            {{Promised("ThingDeleteCommand")}}

            [Query("api/v1/things/{id}")]
            public sealed record ThingGetByIdQuery([FromRoute] string Id)
            {{Promised("ThingGetByIdQuery")}}
            """);

        diagnostics.Should().BeEmpty();
    }

    [Fact(DisplayName = "ELG028: a routed request that doesn't implement IHasRequestPromises for itself is an error")]
    public async Task RoutedRequestWithoutPromises_IsAnError()
    {
        // Promises for another request can't be written: the interface's constraint makes that a compiler error already.
        ImmutableArray<Diagnostic> diagnostics = await ConsumerCompilation.AnalyzeRoutes(Namespace + """
            [DeleteCommand("api/v1/things/{id}")]
            public sealed record ThingDeleteCommand([FromRoute] string Id);
            """);

        diagnostics.Should().ContainSingle().Which.Should().Match<Diagnostic>(d =>
            d.Id == "ELG028"
            && d.Severity == DiagnosticSeverity.Error
            && d.GetMessage().Contains("'ThingDeleteCommand' has a route but doesn't implement IHasRequestPromises<ThingDeleteCommand>"));
    }

    [Fact(DisplayName = "ELG028: a request without a route, or outside an app that declares promises, isn't checked")]
    public async Task UnroutedOrOutsideTheApp_Passes()
    {
        ImmutableArray<Diagnostic> diagnostics = await ConsumerCompilation.AnalyzeRoutes("""
            using Microsoft.AspNetCore.Mvc;

            namespace VerticalSlice.Api.Features.Things
            {
                public sealed record ThingSendCommand(string Id);
            }

            namespace SomeOtherApp
            {
                [DeleteCommand("api/v1/things/{id}")]
                public sealed record ThingDeleteCommand([FromRoute] string Id);
            }
            """);

        diagnostics.Should().BeEmpty();
    }
}
