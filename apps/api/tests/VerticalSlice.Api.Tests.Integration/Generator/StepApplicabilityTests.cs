using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using VerticalSlice.Generator;

namespace VerticalSlice.Api.Tests.Integration.Generator;

/// <summary>
/// Which configured filters and pipeline steps wrap which requests. The generator and the endpoint
/// writer both ask StepApplicability, so these cases hold for pipelines and endpoints alike.
/// </summary>
public class StepApplicabilityTests
{
    // Declares its own copies of the types StepApplicability looks for by name.
    private const string Framework = """
        namespace VerticalSlice.Kernel
        {
            using System;

            public interface IRequest<TResponse> { }
            public interface IValidator<T> { }
            public interface IMarker { }

            [AttributeUsage(AttributeTargets.Class)]
            public sealed class AppliesWhenImplementedAttribute(Type openGeneric) : Attribute { }

            [AttributeUsage(AttributeTargets.Class)]
            public sealed class SkipsWhenImplementedAttribute(Type marker) : Attribute { }

            [AttributeUsage(AttributeTargets.Class)]
            public sealed class AppliesWhenAttributedAttribute(Type attribute) : Attribute { }

            [AttributeUsage(AttributeTargets.Class)]
            public sealed class FlagAttribute : Attribute { }

            [AttributeUsage(AttributeTargets.Assembly)]
            public sealed class PipelineStepsAttribute(params Type[] steps) : Attribute { }
        }
        """;

    [Fact]
    public void UnconstrainedStep_AppliesToEveryRequest()
    {
        (StepApplicability? applicability, INamedTypeSymbol? step, INamedTypeSymbol? request, ITypeSymbol? response, Compilation _) = Compile(
            "public sealed class Step<TRequest, TResponse> { }",
            "public sealed record Request : IRequest<string>;");

        applicability.AppliesTo(step, request, response).Should().BeTrue();
    }

    [Fact]
    public void InterfaceConstraint_SkipsRequestsThatDoNotImplementIt()
    {
        const string step = "public sealed class Step<TRequest, TResponse> where TRequest : IMarker { }";

        Applies(step, "public sealed record Request : IRequest<string>, IMarker;").Should().BeTrue();
        Applies(step, "public sealed record Request : IRequest<string>;").Should().BeFalse();
    }

    [Fact]
    public void ConstraintOnAnotherTypeParameter_IsCheckedAgainstThatParametersArgument()
    {
        // TRequest : IRequest<TResponse> only holds when the response is the one the request declares.
        (StepApplicability? applicability, INamedTypeSymbol? step, INamedTypeSymbol? request, ITypeSymbol _, Compilation? compilation) = Compile(
            "public sealed class Step<TRequest, TResponse> where TRequest : IRequest<TResponse> { }",
            "public sealed record Request : IRequest<string>;");

        applicability.AppliesTo(step, request, compilation.GetSpecialType(SpecialType.System_String)).Should().BeTrue();
        applicability.AppliesTo(step, request, compilation.GetSpecialType(SpecialType.System_Int32)).Should().BeFalse();
    }

    [Fact]
    public void ClassConstraint_SkipsStructRequests()
    {
        const string step = "public sealed class Step<TRequest, TResponse> where TRequest : class { }";

        Applies(step, "public sealed record Request : IRequest<string>;").Should().BeTrue();
        Applies(step, "public readonly record struct Request : IRequest<string>;").Should().BeFalse();
    }

    [Fact]
    public void StructConstraint_SkipsClassRequests()
    {
        const string step = "public sealed class Step<TRequest, TResponse> where TRequest : struct { }";

        Applies(step, "public readonly record struct Request : IRequest<string>;").Should().BeTrue();
        Applies(step, "public sealed record Request : IRequest<string>;").Should().BeFalse();
    }

    [Fact]
    public void NewConstraint_SkipsRequestsWithoutAPublicParameterlessConstructor()
    {
        const string step = "public sealed class Step<TRequest, TResponse> where TRequest : new() { }";

        Applies(step, "public sealed class Request : IRequest<string> { }").Should().BeTrue();
        Applies(step, "public sealed record Request(int Id) : IRequest<string>;").Should().BeFalse();
    }

    [Fact]
    public void AppliesWhenImplemented_RequiresAConcreteImplementationForTheRequest()
    {
        const string step = """
            [AppliesWhenImplemented(typeof(IValidator<>))]
            public sealed class Step<TRequest, TResponse> { }
            """;

        Applies(step, """
            public sealed record Request : IRequest<string>;
            public sealed class RequestValidator : IValidator<Request> { }
            """).Should().BeTrue();

        Applies(step, """
            public sealed record Request : IRequest<string>;
            public abstract class AbstractValidator : IValidator<Request> { }
            public sealed record Other : IRequest<string>;
            public sealed class OtherValidator : IValidator<Other> { }
            """).Should().BeFalse();
    }

    [Fact]
    public void SkipsWhenImplemented_LeavesOutOnlyRequestsWithTheMarker()
    {
        const string step = """
            [SkipsWhenImplemented(typeof(IMarker))]
            public sealed class Step<TRequest, TResponse> { }
            """;

        Applies(step, "public sealed record Request : IRequest<string>;").Should().BeTrue();
        Applies(step, "public sealed record Request : IRequest<string>, IMarker;").Should().BeFalse();
    }

    [Fact]
    public void AppliesWhenAttributed_WrapsOnlyRequestsWithTheAttribute()
    {
        const string step = """
            [AppliesWhenAttributed(typeof(FlagAttribute))]
            public sealed class Step<TRequest, TResponse> { }
            """;

        Applies(step, "[Flag] public sealed record Request : IRequest<string>;").Should().BeTrue();
        Applies(step, "public sealed record Request : IRequest<string>;").Should().BeFalse();
    }

    [Fact]
    public void ConfiguredSteps_AreReadInTheOrderListed()
    {
        CSharpCompilation compilation = CompilationOf("""
            [assembly: VerticalSlice.Kernel.PipelineSteps(typeof(VerticalSlice.Kernel.Second<,>), typeof(VerticalSlice.Kernel.First<,>))]
            namespace VerticalSlice.Kernel
            {
                public sealed class First<TRequest, TResponse> { }
                public sealed class Second<TRequest, TResponse> { }
            }
            """);

        new StepApplicability(compilation)
            .ReadConfigured(StepApplicability.PipelineStepsAttribute)
            .Select(step => step.Name)
            .Should().Equal("Second", "First");
    }

    private static bool Applies(string step, string request)
    {
        (StepApplicability? applicability, INamedTypeSymbol? stepSymbol, INamedTypeSymbol? requestSymbol, ITypeSymbol? response, Compilation _) = Compile(step, request);

        return applicability.AppliesTo(stepSymbol, requestSymbol, response);
    }

    private static (StepApplicability Applicability, INamedTypeSymbol Step, INamedTypeSymbol Request, ITypeSymbol Response, Compilation Compilation) Compile(string step, string request)
    {
        CSharpCompilation compilation = CompilationOf($$"""
            namespace VerticalSlice.Kernel
            {
                {{step}}
                {{request}}
            }
            """);

        INamedTypeSymbol stepSymbol = compilation.GetTypeByMetadataName("VerticalSlice.Kernel.Step`2")!;
        INamedTypeSymbol requestSymbol = compilation.GetTypeByMetadataName("VerticalSlice.Kernel.Request")!;
        ITypeSymbol response = requestSymbol.AllInterfaces.Single(i => i.Name == "IRequest").TypeArguments[0];

        return (new StepApplicability(compilation), stepSymbol, requestSymbol, response, compilation);
    }

    private static CSharpCompilation CompilationOf(string source)
    {
        IEnumerable<PortableExecutableReference> references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Where(path => Path.GetFileName(path) is "System.Runtime.dll" or "System.Private.CoreLib.dll" or "netstandard.dll")
            .Select(path => MetadataReference.CreateFromFile(path));

        CSharpCompilation compilation = CSharpCompilation.Create(
            "StepApplicabilityTests",
            [CSharpSyntaxTree.ParseText(Framework), CSharpSyntaxTree.ParseText(source)],
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        Diagnostic[] errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
        errors.Should().BeEmpty(because: "the test source must compile for its symbols to mean anything");

        return compilation;
    }
}
