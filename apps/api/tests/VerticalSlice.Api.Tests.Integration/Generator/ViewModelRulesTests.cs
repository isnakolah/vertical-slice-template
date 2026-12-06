using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using VerticalSlice.Generator;

namespace VerticalSlice.Api.Tests.Integration.Generator;

/// <summary>
/// ELG017–ELG019: view models are named for what they are, carry data out only, and hold values or other view
/// models. Each case compiles a small model in memory with its own copies of the marker interfaces.
/// </summary>
public class ViewModelRulesTests
{
    private const string Framework = """
        namespace VerticalSlice.Kernel
        {
            public interface IBaseEntity { }
            public interface IRequest<TResponse> { }
            public interface IViewModel<TEntity> where TEntity : IBaseEntity { }
            public delegate TTo Mapping<in TFrom, out TTo>(TFrom from);
        }

        namespace App
        {
            using System.Collections.Generic;
            using VerticalSlice.Kernel;

            public readonly record struct OrderId(int Value);
            public sealed class Order : IBaseEntity { public OrderId Id { get; init; } public ICollection<Line> Lines { get; init; } = []; }
            public sealed class Line : IBaseEntity { public string Sku { get; init; } = ""; }
            public sealed record LineViewModel : IViewModel<Line> { public string Sku { get; init; } = ""; }
            public sealed record LineCreateDTO { public string Sku { get; init; } = ""; }
        }

        """;

    [Fact]
    public void The_shapes_the_rules_allow_pass()
    {
        Findings("""
            public sealed record OrderViewModel : IViewModel<Order>
            {
                public string Id { get; init; } = "";
                public OrderId Key { get; init; }
                public LineViewModel[] Lines { get; init; } = [];
                public List<string> Tags { get; init; } = [];
                Mapping<Order, OrderViewModel> Mapping => from => new() { Id = from.Id.ToString() };
            }

            public sealed record OrderCreateCommand(OrderId Id, LineCreateDTO[] Lines) : IRequest<OrderViewModel>;
            public sealed record LoginResponseDTO(string Token, OrderViewModel Order);
            """).Should().BeEmpty("responses may hold view models, requests may return them, and Mapping isn't data");
    }

    [Fact]
    public void A_view_model_must_be_named_for_it()
    {
        Findings("public sealed record OrderSummary : IViewModel<Order> { }")
            .Should().ContainSingle().Which.Should().Match<ViewModelRules.Finding>(f => f.Id == "ELG017" && f.Message.Contains("'OrderSummaryViewModel'"));
    }

    [Fact]
    public void A_type_named_ViewModel_must_be_one()
    {
        Findings("public sealed record OrderViewModel { }")
            .Should().ContainSingle().Which.Should().Match<ViewModelRules.Finding>(f => f.Id == "ELG017" && f.Message.Contains("doesn't implement IViewModel"));
    }

    [Fact]
    public void A_request_cant_take_a_view_model()
    {
        Findings("public sealed record LineUpdateCommand(LineViewModel Line) : IRequest<string>;")
            .Should().ContainSingle().Which.Should().Match<ViewModelRules.Finding>(f => f.Id == "ELG018" && f.Message.Contains("'LineUpdateCommand.Line'"));
    }

    [Fact]
    public void A_request_DTO_cant_hold_a_view_model_at_any_depth()
    {
        Findings("""
            public sealed record OrderCreateRequestDTO { public List<LineViewModel?> Lines { get; init; } = []; }
            public sealed record OrderCreateCommand(OrderCreateRequestDTO Order) : IRequest<string>;
            """).Should().ContainSingle().Which.Should().Match<ViewModelRules.Finding>(f => f.Id == "ELG018" && f.Message.Contains("'OrderCreateRequestDTO.Lines'"));
    }

    [Fact]
    public void A_view_model_cant_hold_an_entity()
    {
        Findings("public sealed record OrderViewModel : IViewModel<Order> { public IReadOnlyList<Line> Lines { get; init; } = []; }")
            .Should().ContainSingle().Which.Should().Match<ViewModelRules.Finding>(f => f.Id == "ELG019" && f.Message.Contains("which is an entity"));
    }

    [Fact]
    public void A_view_model_cant_hold_a_request_DTO()
    {
        Findings("""
            public sealed record OrderViewModel : IViewModel<Order> { public LineCreateDTO? Draft { get; init; } }
            public sealed record LineCreateCommand(LineCreateDTO Line) : IRequest<string>;
            """).Should().ContainSingle().Which.Should().Match<ViewModelRules.Finding>(f => f.Id == "ELG019" && f.Message.Contains("which requests take as input"));
    }

    private static IReadOnlyList<ViewModelRules.Finding> Findings(string source)
    {
        IEnumerable<PortableExecutableReference> references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Where(path => Path.GetFileName(path) is "System.Runtime.dll" or "System.Private.CoreLib.dll" or "netstandard.dll" or "System.Collections.dll")
            .Select(path => MetadataReference.CreateFromFile(path));

        string code = $$"""
            {{Framework}}
            namespace App
            {
                using System.Collections.Generic;
                using VerticalSlice.Kernel;

                {{source}}
            }
            """;

        CSharpCompilation compilation = CSharpCompilation.Create("ViewModelRulesTests", [CSharpSyntaxTree.ParseText(code, path: "/src/App.cs")], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Should().BeEmpty("the test source must compile");

        return ViewModelRules.Analyze(compilation).ToArray();
    }
}
