using System.Net;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Reflection;
using System.Text.Json;
using VerticalSlice.Api.Common.Services;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.FeatureManagement.Services;
using VerticalSlice.Api.Features.Organizations.DTOs;
using VerticalSlice.Api.Features.Todos.DTOs;
using VerticalSlice.Api.Features.UserManagement.DTOs;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.Swagger;

using VerticalSlice.Api.Features.Auth.ViewModels;
using VerticalSlice.Api.Features.FeatureManagement.ViewModels;
using VerticalSlice.Api.Features.Organizations.ViewModels;
using VerticalSlice.Api.Features.Todos.ViewModels;
using VerticalSlice.Api.Features.UserManagement.ViewModels;
namespace VerticalSlice.Api.Tests.Integration;

/// <summary>
/// The app registers everything from generated code. These tests scan the assembly with reflection,
/// as the app used to at startup, and check the generators haven't missed anything.
/// </summary>
public class GeneratedRegistrationsTests : IClassFixture<CustomWebApplicationFactory>
{
    private static readonly Type[] ApiTypes = typeof(Program).Assembly.GetTypes();

    private static readonly Type[] ConcreteTypes = ApiTypes
        .Where(t => t is { IsAbstract: false, IsInterface: false, IsGenericTypeDefinition: false })
        .ToArray();

    private readonly IServiceProvider _services;
    private readonly WebApplicationFactory<Program> _host;
    private readonly List<ServiceDescriptor> _descriptors = [];

    public GeneratedRegistrationsTests(CustomWebApplicationFactory factory)
    {
        WebApplicationFactory<Program> host = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => _descriptors.AddRange(services)));

        _host = host;
        _services = host.Services;
    }

    [Fact]
    public void OpenApiDocument_DescribesIdsAndEnumsAsTheyAreSent()
    {
        IDictionary<string, IOpenApiSchema>? schemas = _services.GetRequiredService<ISwaggerProvider>().GetSwagger("v1").Components?.Schemas;

        schemas.Should().NotBeNull();
        schemas!["PermissionId"].Type.Should().Be(JsonSchemaType.String);
        (schemas["PermissionId"].Properties ?? new Dictionary<string, IOpenApiSchema>()).Should().BeEmpty();
        schemas.Values.Where(schema => schema.Enum is { Count: > 0 }).Should().OnlyContain(schema => schema.Type == JsonSchemaType.String);
    }

    [Fact]
    public void EveryRoutedRequest_HasAnEndpointWithTheDeclaredVerbAndRoute()
    {
        Dictionary<string, RouteEndpoint> endpoints = _services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => e.Metadata.GetMetadata<IEndpointNameMetadata>() is not null)
            .ToDictionary(e => e.Metadata.GetMetadata<IEndpointNameMetadata>()!.EndpointName);

        (Type Type, (string Verb, string Template)? Route)[] routed = typeof(Program).Assembly.GetExportedTypes()
            .Select(t => (Type: t, Route: RouteOf(t)))
            .Where(x => x.Route is not null)
            .ToArray();

        routed.Should().NotBeEmpty();

        foreach ((Type? type, (string Verb, string Template)? route) in routed)
        {
            endpoints.Should().ContainKey(type.Name);

            RouteEndpoint endpoint = endpoints[type.Name];
            endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods.Should().Equal(route!.Value.Verb);
            // Mapped on its feature's group, which stores the pattern with a leading slash: the same route.
            endpoint.RoutePattern.RawText!.TrimStart('/').Should().Be(route.Value.Template.TrimStart('/'));
        }
    }

    [Fact]
    public void AuthorizeAttribute_MakesAnEndpointRequireAuthorization()
    {
        Dictionary<string, RouteEndpoint> endpoints = _services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => e.Metadata.GetMetadata<IEndpointNameMetadata>() is not null)
            .ToDictionary(e => e.Metadata.GetMetadata<IEndpointNameMetadata>()!.EndpointName);

        foreach (Type? type in typeof(Program).Assembly.GetExportedTypes().Where(t => RouteOf(t) is not null))
        {
            bool requiresAuthorization = endpoints[type.Name].Metadata
                .GetOrderedMetadata<Microsoft.AspNetCore.Authorization.IAuthorizeData>()
                .Count > 0;

            requiresAuthorization.Should().Be(
                type.GetCustomAttribute<Microsoft.AspNetCore.Authorization.AuthorizeAttribute>() is not null,
                because: $"{type.Name} must keep the auth its attributes declare");
        }
    }

    [Fact]
    public void EndpointMetadata_MatchesWhatHandlersRespondWith()
    {
        Type featuresResponse = typeof(ApiResponse<IDictionary<string, IEnumerable<FeatureViewModel>>>);

        Dictionary<string, (int Status, Type Body)[]> handlerResponses = new Dictionary<string, (int Status, Type Body)[]>
        {
            // Framework results, returned as IResult.
            ["RoleCreateCommand"] = [(200, typeof(void)), (403, typeof(ProblemDetails)), (409, typeof(HttpValidationProblemDetails))],
            ["PermissionActivateCommand"] = [(200, typeof(void)), (403, typeof(ProblemDetails)), (404, typeof(ProblemDetails)), (409, typeof(HttpValidationProblemDetails))],
            ["PermissionCreateCommand"] = [(200, typeof(ApiResponse<PermissionViewModel>)), (403, typeof(ProblemDetails)), (409, typeof(HttpValidationProblemDetails))],
            // CurrentUserErrors.NotFound is a 401 problem beside [Authorize]'s bodiless 401; the gate's 403; the 409s by ProducesErrors.
            ["OrganizationCreateCommand"] = [(201, typeof(OrganizationViewModel)), (401, typeof(void)), (401, typeof(ProblemDetails)), (403, typeof(ProblemDetails)), (409, typeof(HttpValidationProblemDetails))],
            ["LogoutCurrentUserCommand"] = [(200, typeof(void)), (400, typeof(HttpValidationProblemDetails)), (403, typeof(ProblemDetails)), (409, typeof(HttpValidationProblemDetails))],

            // ApiResult helpers that set the status on an ApiResponse. A failure is written as ProblemDetails.
            ["TodoGetByIdQuery"] = [(200, typeof(ApiResponse<TodoViewModel>)), (403, typeof(ProblemDetails)), (404, typeof(ProblemDetails))],
            ["LoginWithEmailCommand"] = [(200, typeof(ApiResponse<LoginResponseDTO>)), (401, typeof(ProblemDetails)), (403, typeof(ProblemDetails))],

            // Ok<string> reports its own 200; ProducesErrors adds a problem per status, the feature gate's 403 included.
            ["FeatureKillSwitchCommand"] = [(200, typeof(string)), (403, typeof(ProblemDetails)), (404, typeof(ProblemDetails)), (409, typeof(HttpValidationProblemDetails))],

            // Ok reports the success; ProducesErrors the feature gate's 403, user.not_found's 404 and the save's 409s.
            ["UserDeleteCommand"] = [(200, typeof(void)), (403, typeof(ProblemDetails)), (404, typeof(ProblemDetails)), (409, typeof(HttpValidationProblemDetails))],

            // Followed through private helper methods.
            // [Authorize]'s bodiless 401 is documented next to the outcome's 401 (CurrentUserErrors.NotFound, AuthErrors.ProviderRejected).
            ["RefreshAccessTokenCommand"] = [(200, typeof(ApiResponse<LoginResponseDTO>)), (401, typeof(void)), (401, typeof(ProblemDetails)), (403, typeof(ProblemDetails))],

            // Outcomes sent as ApiResponse<T>: UserErrors.NotFound is a 404, CurrentUserErrors.NotFound a 401 problem
            // beside [Authorize]'s bodiless 401, and the feature gate's FeatureErrors.Disabled a 403.
            ["GetUserFeaturesQuery"] = [(200, featuresResponse), (403, typeof(ProblemDetails)), (404, typeof(ProblemDetails))],
            ["GetCurrentUserFeaturesQuery"] = [(200, featuresResponse), (401, typeof(void)), (401, typeof(ProblemDetails)), (403, typeof(ProblemDetails))],

            // PaginatedApiResponse<T> sent as it is; PagingErrors.CursorNotFound is a 400 naming lastId.
            ["UserGetListQuery"] = [(200, typeof(PaginatedApiResponse<UserViewModel>)), (400, typeof(HttpValidationProblemDetails)), (403, typeof(ProblemDetails))],

            // The success reported by CreatedAtRoute<T> itself; the database's refusals, all 409s, by ProducesErrors.
            ["TodoCreateCommand"] = [(201, typeof(ApiResponse<TodoViewModel>)), (403, typeof(ProblemDetails)), (409, typeof(HttpValidationProblemDetails))],

            // CreatedAtRoute<T> reports the success; user.details_taken and the save's refusals, all 409s, by ProducesErrors.
            ["SoloUserCreateCommand"] = [(201, typeof(ApiResponse<UserViewModel>)), (403, typeof(ProblemDetails)), (409, typeof(HttpValidationProblemDetails))],

            // A record that's missing is a 404 from the handler (user.not_found), not a 400 from validation.
            ["UserActivateCommand"] = [(200, typeof(void)), (403, typeof(ProblemDetails)), (404, typeof(ProblemDetails)), (409, typeof(HttpValidationProblemDetails))],
        };

        Dictionary<string, RouteEndpoint> endpoints = RoutedEndpoints();

        foreach ((string? request, (int Status, Type Body)[]? responses) in handlerResponses)
        {
            Type type = typeof(Program).Assembly.GetExportedTypes().Single(t => t.Name == request);

            ResponsesOf(endpoints[request]).Should().BeEquivalentTo(
                responses.Concat(SharedResponsesOf(type, responses)).ToArray(),
                because: $"that's what the {request} handler and the pipeline around it respond with");
        }
    }

    [Fact]
    public void EveryRoutedEndpoint_DocumentsItsResponsesOnce()
    {
        Dictionary<string, RouteEndpoint> endpoints = RoutedEndpoints();

        foreach (Type? type in typeof(Program).Assembly.GetExportedTypes().Where(t => RouteOf(t) is not null))
        {
            (int Status, Type Body)[] responses = ResponsesOf(endpoints[type.Name]);

            responses.Should().OnlyHaveUniqueItems(because: $"{type.Name} must not repeat a response");
            responses.Select(r => r.Body).Should().NotContain(typeof(object), because: $"{type.Name} must document its real body type");
            responses.Should().Contain(r => r.Status >= 200 && r.Status < 300, because: $"{type.Name} must document its success");
            responses.Should().Contain(SharedResponsesOf(type, responses), because: $"{type.Name} goes through the pipeline");
        }
    }

    [Fact]
    public void FallbackResponse_IsWrittenAsProblemJson()
    {
        foreach (RouteEndpoint endpoint in RoutedEndpoints().Values)
        {
            endpoint.Metadata.GetOrderedMetadata<IProducesResponseTypeMetadata>()
                .Single(metadata => metadata.StatusCode == 500)
                .ContentTypes.Should().Contain("application/problem+json");
        }
    }

    [Fact]
    public void OnlyMarkedRequests_AreRateLimited()
    {
        Dictionary<string, RouteEndpoint> endpoints = RoutedEndpoints();

        foreach (Type? type in typeof(Program).Assembly.GetExportedTypes().Where(t => RouteOf(t) is not null))
        {
            string? policy = endpoints[type.Name].Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName;

            policy.Should().Be(
                type.GetCustomAttribute<PasswordRateLimitedAttribute>() is null ? null : PasswordRateLimitedAttribute.PolicyName,
                because: $"{type.Name} must be limited only if it's marked");
        }

        string[] limited =
        [
            "LoginWithEmailCommand", "LoginWithProviderCommand", "LogoutCurrentUserCommand",
            "RefreshAccessTokenCommand", "SoloUserCreateCommand", "OrganizationUserCreateCommand",
        ];

        endpoints.Where(e => e.Value.Metadata.GetMetadata<EnableRateLimitingAttribute>() is not null)
            .Select(e => e.Key)
            .Should().BeEquivalentTo(limited);
    }

    [Fact]
    public async Task RateLimitedEndpoint_RejectsAClientOverTheLimit()
    {
        // TestServer has no client address by default, which the policy leaves unlimited.
        IPAddress address = new IPAddress([203, 0, 113, 7]);
        TestServer server = _host.Server;

        Task<HttpContext> Logout() => server.SendAsync(context =>
        {
            context.Request.Method = HttpMethods.Post;
            context.Request.Path = Routes.Users.Logout;
            context.Connection.RemoteIpAddress = address;
        });

        for (int i = 0; i < 20; i++)
            (await Logout()).Response.StatusCode.Should().Be(StatusCodes.Status401Unauthorized);

        (await Logout()).Response.StatusCode.Should().Be(StatusCodes.Status429TooManyRequests);
    }

    private static (int Status, Type Body)[] SharedResponsesOf(Type request, IEnumerable<(int Status, Type Body)> ownResponses)
    {
        List<(int, Type)> shared = [(500, typeof(ProblemDetails))];

        if (HasRules(request))
            shared.Add((400, typeof(HttpValidationProblemDetails)));

        if (request.GetCustomAttribute<Microsoft.AspNetCore.Authorization.AuthorizeAttribute>() is not null && ownResponses.All(r => r.Status != 401))
            shared.Add((401, typeof(void)));

        return shared.ToArray();
    }

    private Dictionary<string, RouteEndpoint> RoutedEndpoints() =>
        _services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => e.Metadata.GetMetadata<IEndpointNameMetadata>() is not null)
            .ToDictionary(e => e.Metadata.GetMetadata<IEndpointNameMetadata>()!.EndpointName);

    private static (int Status, Type Body)[] ResponsesOf(RouteEndpoint endpoint) =>
        endpoint.Metadata.GetOrderedMetadata<IProducesResponseTypeMetadata>()
            .Select(metadata => (metadata.StatusCode, metadata.Type ?? typeof(void)))
            .ToArray();

    [Fact]
    public void EveryRequest_HasAPipelineAroundItsOneHandler()
    {
        List<(Type Service, Type Implementation)> handlers = ClosedInterfaces(ConcreteTypes, typeof(IRequestHandler<,>));

        handlers.Should().NotBeEmpty();

        using IServiceScope scope = _services.CreateScope();

        foreach ((Type? service, Type? handler) in handlers)
        {
            Type pipelineType = typeof(IRequestPipeline<,>).MakeGenericType(service.GetGenericArguments());

            ShouldBeRegistered(handler, handler, ServiceLifetime.Transient);
            _descriptors.Should().ContainSingle(d => d.ServiceType == pipelineType, because: $"{handler.Name} needs exactly one pipeline");

            object pipeline = scope.ServiceProvider.GetRequiredService(pipelineType);
            PipelineDependenciesOf(pipeline).Should().Contain(handler, because: $"the pipeline must end in {handler.Name}");
        }
    }

    [Fact]
    public void EveryNotificationHandler_IsRegisteredAsTransient_AndEventsHaveAPublisher()
    {
        List<(Type Service, Type Implementation)> expected = ClosedInterfaces(ConcreteTypes, typeof(INotificationHandler<>));

        expected.Should().NotBeEmpty();

        foreach ((Type? service, Type? implementation) in expected)
            ShouldBeRegistered(service, implementation, ServiceLifetime.Transient);

        _services.GetRequiredService<IEventPublisher>().Should().NotBeNull();
    }

    [Fact]
    public void CachingStep_WrapsExactlyTheRequestsWithACacheKeyBuilder()
    {
        HashSet<Type> cached = ClosedInterfaces(ConcreteTypes, typeof(ICacheKeyBuilder<>))
            .Select(pair => pair.Service.GetGenericArguments()[0])
            .ToHashSet();

        cached.Should().Contain(typeof(global::VerticalSlice.Api.Features.FeatureManagement.Queries.GetUserFeaturesQuery));

        using IServiceScope scope = _services.CreateScope();

        foreach ((Type? service, Type _) in ClosedInterfaces(ConcreteTypes, typeof(IRequestHandler<,>)))
        {
            Type request = service.GetGenericArguments()[0];
            object pipeline = scope.ServiceProvider.GetRequiredService(typeof(IRequestPipeline<,>).MakeGenericType(service.GetGenericArguments()));
            bool isCached = PipelineDependenciesOf(pipeline).Any(type => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(CachingStep<,>));

            isCached.Should().Be(cached.Contains(request), because: $"{request.Name} should be cached only if it has a key builder");
        }
    }

    [Fact]
    public void EndpointFilters_AreAttachedOnlyWhereTheyApply()
    {
        string[] files = EndpointFiles();
        Dictionary<string, string> mappings = files
            .SelectMany(file => Regex.Split(File.ReadAllText(file), @"(?=\n\s+endpoints\.Map(?:Get|Post|Put|Delete)\()"))
            .Select(block => (Block: block, Name: Regex.Match(block, @"\.WithName\(""(?<name>\w+)""\)").Groups["name"].Value))
            .Where(mapping => mapping.Name != "")
            .ToDictionary(mapping => mapping.Name, mapping => mapping.Block);

        Type[] routed = typeof(Program).Assembly.GetExportedTypes().Where(t => RouteOf(t) is not null).ToArray();

        mappings.Keys.Should().BeEquivalentTo(routed.Select(t => t.Name));

        foreach (Type? request in routed)
        {
            string block = mappings[request.Name];
            HasFilter(block, "ValidationFilter", request).Should().Be(HasRules(request), because: $"{request.Name} is validated only if it or a member is IValidatable");
            HasFilter(block, "RequestLoggingFilter", request).Should().BeTrue(because: $"{request.Name} is logged");
            HasFilter(block, "FeatureGateFilter", request).Should().BeTrue(because: $"{request.Name} is behind its feature flag");
        }

        // ExceptionHandlingFilter must stay outermost, so filter exceptions become documented responses:
        // it's on each feature's group, which wraps the filters of every endpoint mapped on it.
        foreach (string file in files)
        {
            string source = File.ReadAllText(file);
            int firstEndpoint = source.IndexOf("endpoints.Map", StringComparison.Ordinal);

            source.IndexOf(".AddEndpointFilter<ExceptionHandlingFilter>()", StringComparison.Ordinal)
                .Should().BeInRange(0, firstEndpoint, because: $"{Path.GetFileName(file)} adds it to the group before mapping endpoints");
            Regex.IsMatch(source, @"\bapp\.Map(?:Get|Post|Put|Delete)\(").Should().BeFalse(because: "every endpoint is mapped on its feature's group");
        }
    }

    [Fact]
    public void EndpointMappings_AreWrittenIntoTheirFeatureFolder()
    {
        Type[] routed = typeof(Program).Assembly.GetExportedTypes().Where(t => RouteOf(t) is not null).ToArray();

        routed.Should().NotBeEmpty();

        foreach (Type? request in routed)
        {
            // VerticalSlice.Api.Features.Todos.Commands gives Todos, and its file Features.Todos/TodosEndpoints.cs.
            string feature = request.Namespace!.Split('.')[^2];
            string file = Path.Combine(ApiDirectory(), $"Features.{feature}", $"{feature}Endpoints.cs");

            File.Exists(file).Should().BeTrue(because: $"{request.Name}'s endpoint belongs in its feature folder");
            File.ReadAllText(file).Should().Contain($".WithName(\"{request.Name}\")");
        }

        Directory.Exists(Path.Combine(ApiDirectory(), "Common", "Pipeline", "Endpoints"))
            .Should().BeFalse(because: "endpoint mappings no longer go in a shared folder");
    }

    // The short name or the global::-qualified one: the writer qualifies a name only where it would be ambiguous.
    // The generated validators register at startup, so this is the runtime's own answer, not a re-derivation.
    private static bool HasRules(Type request) =>
        (bool)typeof(Validation).GetMethod(nameof(Validation.HasRules))!.MakeGenericMethod(request).Invoke(null, null)!;

    private static bool HasFilter(string block, string filter, Type request) =>
        Regex.IsMatch(block, $@"\.AddEndpointFilter<(?:global::[\w.]+\.)?{filter}<(?:global::{Regex.Escape(request.Namespace!)}\.)?{request.Name}>>\(\)");

    private static string[] EndpointFiles() =>
        Directory.GetDirectories(ApiDirectory(), "Features.*")
            .SelectMany(directory => Directory.GetFiles(directory, "*Endpoints.cs"))
            .ToArray();

    private static string ApiDirectory([CallerFilePath] string testFile = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(testFile)!, "..", "VerticalSlice.Api"));

    // The generated pipeline's constructor lists its handler and the steps around it.
    private static Type[] PipelineDependenciesOf(object pipeline) =>
        pipeline.GetType().GetConstructors().Single().GetParameters().Select(p => p.ParameterType).ToArray();

    [Fact]
    public void EveryExceptionHandler_IsRegisteredAsSingleton()
    {
        List<(Type Service, Type Implementation)> expected = ClosedInterfaces(ConcreteTypes, typeof(IExceptionHandler<>));

        expected.Should().NotBeEmpty();

        foreach ((Type? service, Type? implementation) in expected)
            ShouldBeRegistered(service, implementation, ServiceLifetime.Singleton);
    }

    [Fact]
    public void EveryCacheKeyBuilder_IsRegisteredAsScoped()
    {
        List<(Type Service, Type Implementation)> expected = ClosedInterfaces(ConcreteTypes, typeof(ICacheKeyBuilder<>));

        expected.Should().NotBeEmpty();

        foreach ((Type? service, Type? implementation) in expected)
            ShouldBeRegistered(service, implementation, ServiceLifetime.Scoped);
    }

    [Fact]
    public void EveryOptionsClass_IsBoundToItsSection()
    {
        Type[] optionsTypes = ConcreteTypes
            .Where(t => t.GetCustomAttribute<OptionsAttribute>() is not null)
            .ToArray();

        optionsTypes.Should().NotBeEmpty();

        IConfiguration configuration = _services.GetRequiredService<IConfiguration>();

        foreach (Type? type in optionsTypes)
        {
            string section = type.GetCustomAttribute<OptionsAttribute>()!.SectionName;
            object options = _services.GetRequiredService(typeof(IOptions<>).MakeGenericType(type));
            object? value = options.GetType().GetProperty(nameof(IOptions<object>.Value))!.GetValue(options);

            // Compared as a bool so that a failure doesn't print configuration values.
            bool matches = JsonSerializer.Serialize(value, type) == JsonSerializer.Serialize(configuration.GetSection(section).Get(type), type);

            matches.Should().BeTrue(because: $"{type.Name} must be bound to the '{section}' section");
        }
    }

    [Fact]
    public void EveryEntityConfiguration_IsApplied()
    {
        using IServiceScope scope = _services.CreateScope();

        IModel model = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().GetService<IDesignTimeModel>().Model;

        (Type Type, Type Entity)[] configurations = ConcreteTypes
            .SelectMany(type => type.GetInterfaces()
                .Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEntityTypeConfiguration<>))
                .Select(i => (Type: type, Entity: i.GetGenericArguments()[0])))
            .ToArray();

        configurations.Should().NotBeEmpty();

        int settingsChecked = 0;

        foreach ((Type? configurationType, Type? entityType) in configurations)
        {
            // EF can find an entity through a navigation with no configuration at all, so finding it
            // in the model proves nothing. Compare what the configuration sets by itself instead.
            IEntityType configured = ApplyToEmptyModel(configurationType, entityType);
            IEntityType? actual = model.FindEntityType(entityType);

            actual.Should().NotBeNull(because: $"{entityType.Name} has a configuration");

            foreach (IIndex index in configured.GetIndexes())
            {
                settingsChecked++;
                actual!.GetIndexes().Select(PropertyNames).Should().Contain(
                    PropertyNames(index),
                    because: $"{configurationType.Name} declares this index");
            }

            foreach (IProperty? property in configured.GetProperties().Where(p => p.GetMaxLength() is not null))
            {
                settingsChecked++;
                actual!.FindProperty(property.Name)!.GetMaxLength().Should().Be(
                    property.GetMaxLength(),
                    because: $"{configurationType.Name} sets the length of {property.Name}");
            }

            if (configured.FindAnnotation(RelationalAnnotationNames.TableName) is { Value: string table })
            {
                settingsChecked++;
                actual!.GetTableName().Should().Be(table, because: $"{configurationType.Name} sets the table name");
            }
        }

        settingsChecked.Should().BePositive(because: "otherwise this test checks nothing");
    }

    private static IEntityType ApplyToEmptyModel(Type configurationType, Type entityType)
    {
        ModelBuilder builder = new ModelBuilder();

        typeof(ModelBuilder)
            .GetMethods()
            .Single(m => m is { Name: nameof(ModelBuilder.ApplyConfiguration), IsGenericMethod: true })
            .MakeGenericMethod(entityType)
            .Invoke(builder, [Activator.CreateInstance(configurationType, nonPublic: true)]);

        return (IEntityType)builder.Model.FindEntityType(entityType)!;
    }

    private static string PropertyNames(IReadOnlyIndex index) =>
        string.Join(",", index.Properties.Select(p => p.Name));

    // Keys are stored in the Feature table, so a changed format would add rows on the next startup.
    [Fact]
    public void EveryRequest_HasAFeatureKeyInTheStoredFormat()
    {
        IFeatureRegistry registry = _services.GetRequiredService<IFeatureRegistry>();

        // A request answered by an Outcome<...> is a plain record: its route is what makes it a feature.
        Type[] requests = ConcreteTypes
            .Where(t => t.IsClass && (t.GetInterfaces().Any(i => i is { IsGenericType: true, Name: "IHttpRequest`1" or "IRequest`1" }) || RouteOf(t) is not null))
            .ToArray();

        requests.Should().NotBeEmpty();
        registry.All.Select(f => f.RequestType).Should().BeEquivalentTo(requests);

        foreach (Type? request in requests)
        {
            registry.TryGetFeatureKey(request, out string? key).Should().BeTrue();
            key.Should().Be(DefaultFeatureKey(request));
        }
    }

    private static string DefaultFeatureKey(Type type)
    {
        string[] parts = (type.Namespace ?? "").Split('.');
        int featuresIndex = Array.IndexOf(parts, "Features");
        string area = featuresIndex >= 0 && featuresIndex < parts.Length - 1 ? parts[featuresIndex + 1] : "App";
        string name = type.Name.Replace("Command", "").Replace("Query", "");

        return $"Features.{area}.{name}";
    }

    private static (string Verb, string Template)? RouteOf(Type type)
    {
        if (type.GetCustomAttribute<QueryAttribute>() is { } query)
            return (HttpMethods.Get, query.Route);

        if (type.GetCustomAttribute<CommandAttribute>() is { } command)
            return (command.Type.ToString().ToUpperInvariant(), command.Route);

        return null;
    }

    private static List<(Type Service, Type Implementation)> ClosedInterfaces(IEnumerable<Type> types, params Type[] openInterfaces) =>
        types
            .SelectMany(type => type.GetInterfaces()
                .Where(i => i.IsGenericType && openInterfaces.Contains(i.GetGenericTypeDefinition()))
                .Select(i => (i, type)))
            .ToList();

    private void ShouldBeRegistered(Type service, Type implementation, ServiceLifetime lifetime)
    {
        _descriptors.Should().Contain(
            d => !d.IsKeyedService && d.ServiceType == service && d.ImplementationType == implementation && d.Lifetime == lifetime,
            because: $"{implementation.Name} must be registered as {service.Name} with a {lifetime} lifetime");
    }
}
