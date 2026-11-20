using System.Net;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Reflection;
using System.Text.Json;
using AutoMapper;
using AutoMapper.Internal;
using VerticalSlice.Api.Common.Services;
using VerticalSlice.Api.DTOs;
using VerticalSlice.Api.Features.Auth.DTOs;
using VerticalSlice.Api.Features.FeatureManagement.Services;
using VerticalSlice.Api.Features.Organizations.DTOs;
using VerticalSlice.Api.Features.Todos.DTOs;
using VerticalSlice.Api.Features.UserManagement.DTOs;
using FluentValidation;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Swashbuckle.AspNetCore.Swagger;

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
        var host = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => _descriptors.AddRange(services)));

        _host = host;
        _services = host.Services;
    }

    [Fact]
    public void OpenApiDocument_DescribesIdsAndEnumsAsTheyAreSent()
    {
        var schemas = _services.GetRequiredService<ISwaggerProvider>().GetSwagger("v1").Components.Schemas;

        schemas["PermissionId"].Type.Should().Be("string");
        schemas["PermissionId"].Properties.Should().BeEmpty();
        schemas.Values.Where(schema => schema.Enum.Count > 0).Should().OnlyContain(schema => schema.Type == "string");
    }

    [Fact]
    public void EveryRoutedRequest_HasAnEndpointWithTheDeclaredVerbAndRoute()
    {
        var endpoints = _services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => e.Metadata.GetMetadata<IEndpointNameMetadata>() is not null)
            .ToDictionary(e => e.Metadata.GetMetadata<IEndpointNameMetadata>()!.EndpointName);

        var routed = typeof(Program).Assembly.GetExportedTypes()
            .Select(t => (Type: t, Route: RouteOf(t)))
            .Where(x => x.Route is not null)
            .ToArray();

        routed.Should().NotBeEmpty();

        foreach (var (type, route) in routed)
        {
            endpoints.Should().ContainKey(type.Name);

            var endpoint = endpoints[type.Name];
            endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods.Should().Equal(route!.Value.Verb);
            // Mapped on its feature's group, which stores the pattern with a leading slash: the same route.
            endpoint.RoutePattern.RawText!.TrimStart('/').Should().Be(route.Value.Template.TrimStart('/'));
        }
    }

    [Fact]
    public void AuthorizeAttribute_MakesAnEndpointRequireAuthorization()
    {
        var endpoints = _services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => e.Metadata.GetMetadata<IEndpointNameMetadata>() is not null)
            .ToDictionary(e => e.Metadata.GetMetadata<IEndpointNameMetadata>()!.EndpointName);

        foreach (var type in typeof(Program).Assembly.GetExportedTypes().Where(t => RouteOf(t) is not null))
        {
            var requiresAuthorization = endpoints[type.Name].Metadata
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
        var featuresResponse = typeof(ApiResponse<IDictionary<string, IEnumerable<FeatureGetDto>>>);

        var handlerResponses = new Dictionary<string, (int Status, Type Body)[]>
        {
            // Framework results, returned as IResult.
            ["RoleCreateCommand"] = [(200, typeof(void))],
            ["PermissionActivateCommand"] = [(200, typeof(void)), (404, typeof(void))],
            ["PermissionCreateCommand"] = [(200, typeof(ApiResponse<PermissionGetDto>))],
            ["OrganizationCreateCommand"] = [(201, typeof(OrganizationGetDto))],
            ["LogoutCurrentUserCommand"] = [(200, typeof(void)), (400, typeof(ProblemDetails))],

            // ApiResult helpers that set the status on an ApiResponse. A failure is written as ProblemDetails.
            ["TodoGetByIdQuery"] = [(200, typeof(ApiResponse<TodoGetDto>)), (404, typeof(ProblemDetails))],
            ["LoginWithEmailCommand"] = [(200, typeof(ApiResponse<LoginResponseDto>)), (401, typeof(ProblemDetails))],

            // Followed through a thrown exception's handler.
            ["FeatureKillSwitchCommand"] = [(200, typeof(string)), (404, typeof(ProblemDetails))],
            ["UserDeleteCommand"] = [(200, typeof(void)), (404, typeof(ProblemDetails))],

            // Followed through private helper methods.
            ["RefreshAccessTokenCommand"] = [(200, typeof(ApiResponse<LoginResponseDto>)), (401, typeof(ProblemDetails))],

            // Followed through IRequestPipeline.Send.
            ["GetUserFeaturesQuery"] = [(200, featuresResponse)],
            ["GetCurrentUserFeaturesQuery"] = [(200, featuresResponse)],

            // A call the writer can't bind, because it passes a generated strongly typed ID.
            ["UserGetListQuery"] = [(200, typeof(PaginatedApiResponse<UserGetDto>))],

            // Reported by CreatedAtRoute<T> itself.
            ["TodoCreateCommand"] = [(201, typeof(ApiResponse<TodoGetDto>))],
        };

        var endpoints = RoutedEndpoints();

        foreach (var (request, responses) in handlerResponses)
        {
            var type = typeof(Program).Assembly.GetExportedTypes().Single(t => t.Name == request);

            ResponsesOf(endpoints[request]).Should().BeEquivalentTo(
                responses.Concat(SharedResponsesOf(type, responses)).ToArray(),
                because: $"that's what the {request} handler and the pipeline around it respond with");
        }
    }

    [Fact]
    public void EveryRoutedEndpoint_DocumentsItsResponsesOnce()
    {
        var endpoints = RoutedEndpoints();

        foreach (var type in typeof(Program).Assembly.GetExportedTypes().Where(t => RouteOf(t) is not null))
        {
            var responses = ResponsesOf(endpoints[type.Name]);

            responses.Should().OnlyHaveUniqueItems(because: $"{type.Name} must not repeat a response");
            responses.Select(r => r.Body).Should().NotContain(typeof(object), because: $"{type.Name} must document its real body type");
            responses.Should().Contain(r => r.Status >= 200 && r.Status < 300, because: $"{type.Name} must document its success");
            responses.Should().Contain(SharedResponsesOf(type, responses), because: $"{type.Name} goes through the pipeline");
        }
    }

    [Fact]
    public void FallbackResponse_IsWrittenAsProblemJson()
    {
        foreach (var endpoint in RoutedEndpoints().Values)
        {
            endpoint.Metadata.GetOrderedMetadata<IProducesResponseTypeMetadata>()
                .Single(metadata => metadata.StatusCode == 500)
                .ContentTypes.Should().Contain("application/problem+json");
        }
    }

    [Fact]
    public void OnlyMarkedRequests_AreRateLimited()
    {
        var endpoints = RoutedEndpoints();

        foreach (var type in typeof(Program).Assembly.GetExportedTypes().Where(t => RouteOf(t) is not null))
        {
            var policy = endpoints[type.Name].Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName;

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
        var address = new IPAddress([203, 0, 113, 7]);
        var server = _host.Server;

        Task<HttpContext> Logout() => server.SendAsync(context =>
        {
            context.Request.Method = HttpMethods.Post;
            context.Request.Path = Routes.Users.Logout;
            context.Connection.RemoteIpAddress = address;
        });

        for (var i = 0; i < 20; i++)
            (await Logout()).Response.StatusCode.Should().Be(StatusCodes.Status401Unauthorized);

        (await Logout()).Response.StatusCode.Should().Be(StatusCodes.Status429TooManyRequests);
    }

    [Fact]
    public async Task AuthorizationException_IsHandledAsUnauthorized()
    {
        var handler = _services.GetRequiredService<IExceptionHandler<AuthorizationException>>();

        handler.Should().BeOfType<AuthorizationExceptionHandler>();

        (await handler.HandleAsync(new AuthorizationException()))
            .Should().BeOfType<Microsoft.AspNetCore.Http.HttpResults.UnauthorizedHttpResult>();
    }

    // What the generated code adds to every handler's own responses.
    private static (int Status, Type Body)[] SharedResponsesOf(Type request, IEnumerable<(int Status, Type Body)> ownResponses)
    {
        List<(int, Type)> shared = [(500, typeof(ProblemDetails))];

        if (HasRules(request))
            shared.Add((400, typeof(HttpValidationProblemDetails)));

        if (HasFluentValidator(request))
            shared.Add((400, typeof(ProblemDetails)));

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
        var handlers = ClosedInterfaces(ConcreteTypes, typeof(IRequestHandler<,>));

        handlers.Should().NotBeEmpty();

        using var scope = _services.CreateScope();

        foreach (var (service, handler) in handlers)
        {
            var pipelineType = typeof(IRequestPipeline<,>).MakeGenericType(service.GetGenericArguments());

            ShouldBeRegistered(handler, handler, ServiceLifetime.Transient);
            _descriptors.Should().ContainSingle(d => d.ServiceType == pipelineType, because: $"{handler.Name} needs exactly one pipeline");

            var pipeline = scope.ServiceProvider.GetRequiredService(pipelineType);
            PipelineDependenciesOf(pipeline).Should().Contain(handler, because: $"the pipeline must end in {handler.Name}");
        }
    }

    [Fact]
    public void EveryNotificationHandler_IsRegisteredAsTransient_AndEventsHaveAPublisher()
    {
        var expected = ClosedInterfaces(ConcreteTypes, typeof(INotificationHandler<>));

        expected.Should().NotBeEmpty();

        foreach (var (service, implementation) in expected)
            ShouldBeRegistered(service, implementation, ServiceLifetime.Transient);

        _services.GetRequiredService<IEventPublisher>().Should().NotBeNull();
    }

    [Fact]
    public void CachingStep_WrapsExactlyTheRequestsWithACacheKeyBuilder()
    {
        var cached = ClosedInterfaces(ConcreteTypes, typeof(ICacheKeyBuilder<>))
            .Select(pair => pair.Service.GetGenericArguments()[0])
            .ToHashSet();

        cached.Should().Contain(typeof(global::VerticalSlice.Api.Features.FeatureManagement.Queries.GetUserFeaturesQuery));

        using var scope = _services.CreateScope();

        foreach (var (service, _) in ClosedInterfaces(ConcreteTypes, typeof(IRequestHandler<,>)))
        {
            var request = service.GetGenericArguments()[0];
            var pipeline = scope.ServiceProvider.GetRequiredService(typeof(IRequestPipeline<,>).MakeGenericType(service.GetGenericArguments()));
            var isCached = PipelineDependenciesOf(pipeline).Any(type => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(CachingStep<,>));

            isCached.Should().Be(cached.Contains(request), because: $"{request.Name} should be cached only if it has a key builder");
        }
    }

    [Fact]
    public void EndpointFilters_AreAttachedOnlyWhereTheyApply()
    {
        var files = EndpointFiles();
        var mappings = files
            .SelectMany(file => Regex.Split(File.ReadAllText(file), @"(?=\n\s+endpoints\.Map(?:Get|Post|Put|Delete)\()"))
            .Select(block => (Block: block, Name: Regex.Match(block, @"\.WithName\(""(?<name>\w+)""\)").Groups["name"].Value))
            .Where(mapping => mapping.Name != "")
            .ToDictionary(mapping => mapping.Name, mapping => mapping.Block);

        var routed = typeof(Program).Assembly.GetExportedTypes().Where(t => RouteOf(t) is not null).ToArray();

        mappings.Keys.Should().BeEquivalentTo(routed.Select(t => t.Name));

        foreach (var request in routed)
        {
            var block = mappings[request.Name];
            HasFilter(block, "ValidationFilter", request).Should().Be(HasRules(request), because: $"{request.Name} is validated only if it or a member is IValidatable");
            HasFilter(block, "FluentValidationFilter", request).Should().Be(HasFluentValidator(request), because: $"{request.Name} runs FluentValidation only if it has a validator");
            HasFilter(block, "RequestLoggingFilter", request).Should().BeTrue(because: $"{request.Name} is logged");
            HasFilter(block, "FeatureGateFilter", request).Should().BeTrue(because: $"{request.Name} is behind its feature flag");
        }

        // ExceptionHandlingFilter must stay outermost, so filter exceptions become documented responses:
        // it's on each feature's group, which wraps the filters of every endpoint mapped on it.
        foreach (var file in files)
        {
            var source = File.ReadAllText(file);
            var firstEndpoint = source.IndexOf("endpoints.Map", StringComparison.Ordinal);

            source.IndexOf(".AddEndpointFilter<ExceptionHandlingFilter>()", StringComparison.Ordinal)
                .Should().BeInRange(0, firstEndpoint, because: $"{Path.GetFileName(file)} adds it to the group before mapping endpoints");
            Regex.IsMatch(source, @"\bapp\.Map(?:Get|Post|Put|Delete)\(").Should().BeFalse(because: "every endpoint is mapped on its feature's group");
        }
    }

    [Fact]
    public void EndpointMappings_AreWrittenIntoTheirFeatureFolder()
    {
        var routed = typeof(Program).Assembly.GetExportedTypes().Where(t => RouteOf(t) is not null).ToArray();

        routed.Should().NotBeEmpty();

        foreach (var request in routed)
        {
            // VerticalSlice.Api.Features.Todos.Commands gives Todos, and its file Features.Todos/TodosEndpoints.cs.
            var feature = request.Namespace!.Split('.')[^2];
            var file = Path.Combine(ApiDirectory(), $"Features.{feature}", $"{feature}Endpoints.cs");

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

    private static bool HasFluentValidator(Type request) =>
        ConcreteTypes.Any(t => t.IsVisible && typeof(IValidator<>).MakeGenericType(request).IsAssignableFrom(t));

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
    public void EveryPublicValidator_IsRegisteredAsScoped()
    {
        var expected = ClosedInterfaces(ConcreteTypes.Where(t => t.IsVisible), typeof(IValidator<>));

        expected.Should().NotBeEmpty();

        foreach (var (service, implementation) in expected)
        {
            ShouldBeRegistered(service, implementation, ServiceLifetime.Scoped);
            ShouldBeRegistered(implementation, implementation, ServiceLifetime.Scoped);
        }
    }

    [Fact]
    public void EveryExceptionHandler_IsRegisteredAsSingleton()
    {
        var expected = ClosedInterfaces(ConcreteTypes, typeof(IExceptionHandler<>));

        expected.Should().NotBeEmpty();

        foreach (var (service, implementation) in expected)
            ShouldBeRegistered(service, implementation, ServiceLifetime.Singleton);
    }

    [Fact]
    public void EntityNotFoundException_IsHandledByItsOwnHandler()
    {
        _services.GetRequiredService<IExceptionHandler<EntityNotFoundException>>()
            .Should().BeOfType<EntityNotFoundExceptionHandler>();
    }

    [Fact]
    public void EveryCacheKeyBuilder_IsRegisteredAsScoped()
    {
        var expected = ClosedInterfaces(ConcreteTypes, typeof(ICacheKeyBuilder<>));

        expected.Should().NotBeEmpty();

        foreach (var (service, implementation) in expected)
            ShouldBeRegistered(service, implementation, ServiceLifetime.Scoped);
    }

    [Fact]
    public void EveryOptionsClass_IsBoundToItsSection()
    {
        var optionsTypes = ConcreteTypes
            .Where(t => t.GetCustomAttribute<OptionsAttribute>() is not null)
            .ToArray();

        optionsTypes.Should().NotBeEmpty();

        var configuration = _services.GetRequiredService<IConfiguration>();

        foreach (var type in optionsTypes)
        {
            var section = type.GetCustomAttribute<OptionsAttribute>()!.SectionName;
            var options = _services.GetRequiredService(typeof(IOptions<>).MakeGenericType(type));
            var value = options.GetType().GetProperty(nameof(IOptions<object>.Value))!.GetValue(options);

            // Compared as a bool so that a failure doesn't print configuration values.
            var matches = JsonSerializer.Serialize(value, type) == JsonSerializer.Serialize(configuration.GetSection(section).Get(type), type);

            matches.Should().BeTrue(because: $"{type.Name} must be bound to the '{section}' section");
        }
    }

    [Fact]
    public void EveryPublicDtoMapping_IsApplied()
    {
        var typeMaps = _services.GetRequiredService<IMapper>().ConfigurationProvider.Internal().GetAllTypeMaps().ToArray();

        var dtos = typeof(Program).Assembly.GetExportedTypes()
            .Where(t => t.GetInterfaces().Any(i =>
                i.IsGenericType && (i.GetGenericTypeDefinition() == typeof(IReadDto<>) || i.GetGenericTypeDefinition() == typeof(ICreateDto<>))))
            .ToArray();

        dtos.Should().NotBeEmpty();

        foreach (var dto in dtos)
        {
            typeMaps.Should().Contain(
                map => map.SourceType == dto || map.DestinationType == dto,
                because: $"{dto.Name} declares a mapping");
        }
    }

    [Fact]
    public void EveryEntityConfiguration_IsApplied()
    {
        using var scope = _services.CreateScope();

        var model = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().GetService<IDesignTimeModel>().Model;

        var configurations = ConcreteTypes
            .SelectMany(type => type.GetInterfaces()
                .Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEntityTypeConfiguration<>))
                .Select(i => (Type: type, Entity: i.GetGenericArguments()[0])))
            .ToArray();

        configurations.Should().NotBeEmpty();

        var settingsChecked = 0;

        foreach (var (configurationType, entityType) in configurations)
        {
            // EF can find an entity through a navigation with no configuration at all, so finding it
            // in the model proves nothing. Compare what the configuration sets by itself instead.
            var configured = ApplyToEmptyModel(configurationType, entityType);
            var actual = model.FindEntityType(entityType);

            actual.Should().NotBeNull(because: $"{entityType.Name} has a configuration");

            foreach (var index in configured.GetIndexes())
            {
                settingsChecked++;
                actual!.GetIndexes().Select(PropertyNames).Should().Contain(
                    PropertyNames(index),
                    because: $"{configurationType.Name} declares this index");
            }

            foreach (var property in configured.GetProperties().Where(p => p.GetMaxLength() is not null))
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
        var builder = new ModelBuilder();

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
        var registry = _services.GetRequiredService<IFeatureRegistry>();

        var requests = ConcreteTypes
            .Where(t => t.IsClass && t.GetInterfaces().Any(i => i is { IsGenericType: true, Name: "IHttpRequest`1" or "IRequest`1" }))
            .ToArray();

        requests.Should().NotBeEmpty();
        registry.All.Select(f => f.RequestType).Should().BeEquivalentTo(requests);

        foreach (var request in requests)
        {
            registry.TryGetFeatureKey(request, out var key).Should().BeTrue();
            key.Should().Be(DefaultFeatureKey(request));
        }
    }

    private static string DefaultFeatureKey(Type type)
    {
        var parts = (type.Namespace ?? "").Split('.');
        var featuresIndex = Array.IndexOf(parts, "Features");
        var area = featuresIndex >= 0 && featuresIndex < parts.Length - 1 ? parts[featuresIndex + 1] : "App";
        var name = type.Name.Replace("Command", "").Replace("Query", "");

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
