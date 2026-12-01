using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using VerticalSlice.Api.Generator;

namespace VerticalSlice.Api.Tests.Integration.Generator;

/// <summary>
/// What the endpoint writer emits for a DTO's mapping, and the build errors it reports instead. Each case compiles a
/// small entity and DTO in memory, so the rules are pinned down without the API's own types.
/// </summary>
public class MappingsEmitterTests
{
    // Its own copies of the types MappingsEmitter looks for by name. StrongId is left undeclared, as in the API,
    // where the strong ID generator adds it: the emitter has to recognise it by name.
    private const string Framework = """
        namespace VerticalSlice.Api
        {
            using System;

            public interface IBaseEntity { }
            public interface IViewModel<TEntity> where TEntity : IBaseEntity { }
            public delegate TTo Mapping<in TFrom, out TTo>(TFrom from);

            [AttributeUsage(AttributeTargets.Property)]
            public sealed class MapIgnoreAttribute : Attribute { }
        }

        """;

    private const string Usings = """
        using System;
        using System.Collections.Generic;
        using System.Linq;
        using VerticalSlice.Api;

        """;

    // ---- What's emitted ------------------------------------------------------------------------------

    [Fact]
    public void Members_MapByName_AndEnumsBecomeStrings()
    {
        var source = MappingOf("OrderDTO", """
            public enum Status { Open, Closed }
            public sealed class Order : IBaseEntity { public int Id { get; init; } public Status Status { get; init; } public string? Note { get; init; } }
            public sealed partial record OrderDTO : IViewModel<Order> { public int Id { get; init; } public string Status { get; init; } = ""; public string? Note { get; init; } }
            """);

        source.Should().Contain("Id = from.Id,")
            .And.Contain("Status = from.Status.ToString(),")
            .And.Contain("Note = from.Note,")
            .And.Contain("ProjectToOrderDTO()")
            .And.Contain("ToOrderDTO()");
    }

    [Fact]
    public void Members_Flatten_ThroughNavigations()
    {
        var source = MappingOf("OrderDTO", """
            public sealed class Customer : IBaseEntity { public string Name { get; init; } = ""; }
            public sealed class Order : IBaseEntity { public Customer Customer { get; init; } = null!; }
            public sealed partial record OrderDTO : IViewModel<Order> { public string CustomerName { get; init; } = ""; }
            """);

        source.Should().Contain("CustomerName = from.Customer.Name,");
    }

    [Fact]
    public void StrongIds_BecomeStrings_AndNullableOnesStayNull()
    {
        var source = MappingOf("OrderDTO", """
            [StrongId] public readonly partial record struct OrderId;
            public sealed class Order : IBaseEntity { public OrderId Id { get; init; } public OrderId? ParentId { get; init; } }
            public sealed partial record OrderDTO : IViewModel<Order> { public string Id { get; init; } = ""; public string? ParentId { get; init; } }
            """);

        source.Should().Contain("Id = (string)from.Id,")
            .And.Contain("ParentId = from.ParentId == null ? null : (string)from.ParentId.GetValueOrDefault(),", "EF reads .Value as a non-nullable column, which throws on NULL");
    }

    [Fact]
    public void Rules_ReplaceConvention_ForTheMembersTheyAssign()
    {
        var source = MappingOf("OrderDTO", """
            public sealed class Order : IBaseEntity { public int Id { get; init; } public string Name { get; init; } = ""; }
            public sealed partial record OrderDTO : IViewModel<Order>
            {
                public int Id { get; init; }
                public string Title { get; init; } = "";

                Mapping<Order, OrderDTO> Mapping => order => new() { Title = order.Name.ToUpper() };
            }
            """);

        source.Should().Contain("Title = order.Name.ToUpper(),", "a rule is copied as written, with its own parameter name")
            .And.Contain("Id = order.Id,")
            .And.Contain("public static OrderDTO From(Order order)");
    }

    [Fact]
    public void NestedCollections_AreInlinedInSql_AndCallFromInMemory()
    {
        var source = MappingOf("OrderDTO", """
            public sealed class Line : IBaseEntity { public string Sku { get; init; } = ""; }
            public sealed class Order : IBaseEntity { public ICollection<Line> Lines { get; init; } = []; }
            public sealed partial record LineDTO : IViewModel<Line>
            {
                public string Code { get; init; } = "";
                Mapping<Line, LineDTO> Mapping => from => new() { Code = from.Sku };
            }
            public sealed partial record OrderDTO : IViewModel<Order> { public LineDTO[] Lines { get; init; } = []; }
            """);

        var (projection, inMemory) = Split(source);

        projection.Should().Contain("Lines = from.Lines.Select(line => new LineDTO")
            .And.Contain("Code = line.Sku,", "the nested DTO's rule reads from the element, not from its own 'from'");
        inMemory.Should().Contain("Lines = from.Lines.Select(line => global::LineDTO.From(line)).ToArray(),");
    }

    [Fact]
    public void ToDTOCalls_InRules_AreInlinedInSql_AndKeptInMemory()
    {
        var source = MappingOf("OrderDTO", """
            public sealed class Line : IBaseEntity { public string Sku { get; init; } = ""; public bool IsFirst { get; init; } }
            public sealed class Order : IBaseEntity { public ICollection<Line> Lines { get; init; } = []; }
            public sealed partial record LineDTO : IViewModel<Line> { public string Sku { get; init; } = ""; }
            public sealed partial record OrderDTO : IViewModel<Order>
            {
                public LineDTO? First { get; init; }
                Mapping<Order, OrderDTO> Mapping => from => new() { First = from.Lines.Where(l => l.IsFirst).Select(l => l.ToLineDTO()).FirstOrDefault() };
            }
            """);

        var (projection, inMemory) = Split(source);

        projection.Should().Contain("First = from.Lines.Where(l => l.IsFirst).Select(l => new LineDTO")
            .And.Contain("Sku = l.Sku,");
        inMemory.Should().Contain("First = from.Lines.Where(l => l.IsFirst).Select(l => l.ToLineDTO()).FirstOrDefault(),");
    }

    [Fact]
    public void MapIgnore_LeavesTheMemberOut()
    {
        var source = MappingOf("OrderDTO", """
            public sealed class Order : IBaseEntity { public int Id { get; init; } }
            public sealed partial record OrderDTO : IViewModel<Order> { public int Id { get; init; } [MapIgnore] public string Group { get; set; } = ""; }
            """);

        source.Should().NotContain("Group =");
    }

    [Fact]
    public void Registry_ListsEveryMappedDTO()
    {
        var (files, errors) = Emit("""
            public sealed class Order : IBaseEntity { public int Id { get; init; } }
            public sealed partial record OrderDTO : IViewModel<Order> { public int Id { get; init; } }
            public sealed partial record OrderSummaryDTO : IViewModel<Order> { public int Id { get; init; } }
            """);

        errors.Should().BeEmpty();
        files[^1].Source.Should().Contain("global::OrderDTO.Projection").And.Contain("global::OrderSummaryDTO.Projection");
    }

    [Fact]
    public void DTOsStillOnAutoMapper_AreLeftAlone()
    {
        var (files, errors) = Emit("""
            public sealed class Profile { }
            public sealed class Order : IBaseEntity { public int Id { get; init; } }
            public sealed record OrderDTO : IViewModel<Order> { public string Missing { get; init; } = ""; public void Mapping(Profile profile) { } }
            """);

        errors.Should().BeEmpty();
        files.Should().ContainSingle("only the registry is written");
    }

    // ---- What fails the build ------------------------------------------------------------------------

    [Fact]
    public void MemberWithNoSource_IsAnError()
    {
        ErrorsOf("""
            public sealed class Order : IBaseEntity { public int Id { get; init; } }
            public sealed partial record OrderDTO : IViewModel<Order> { public int Id { get; init; } public string Owner { get; init; } = ""; }
            """).Should().ContainSingle().Which.Should().Contain("ELG009").And.Contain("'OrderDTO.Owner' has no source");
    }

    [Fact]
    public void NullableSource_IntoNonNullableMember_IsAnError()
    {
        ErrorsOf("""
            public sealed class Order : IBaseEntity { public string? Note { get; init; } }
            public sealed partial record OrderDTO : IViewModel<Order> { public string Note { get; init; } = ""; }
            """).Should().ContainSingle().Which.Should().Contain("ELG012");
    }

    [Fact]
    public void NullableStrongId_IntoNonNullableString_IsAnError()
    {
        ErrorsOf("""
            [StrongId] public readonly partial record struct UserId;
            public sealed class Order : IBaseEntity { public UserId? UserId { get; init; } }
            public sealed partial record OrderDTO : IViewModel<Order> { public string UserId { get; init; } = ""; }
            """).Should().ContainSingle().Which.Should().Contain("ELG012");
    }

    [Fact]
    public void MemberWithNoConversion_IsAnError()
    {
        ErrorsOf("""
            public sealed class Order : IBaseEntity { public DateTime PlacedOn { get; init; } }
            public sealed partial record OrderDTO : IViewModel<Order> { public int PlacedOn { get; init; } }
            """).Should().ContainSingle().Which.Should().Contain("ELG011").And.Contain("no conversion");
    }

    [Fact]
    public void ConditionalAccess_InARule_IsAnError()
    {
        ErrorsOf("""
            public sealed class Customer : IBaseEntity { public string Name { get; init; } = ""; }
            public sealed class Order : IBaseEntity { public Customer? Customer { get; init; } }
            public sealed partial record OrderDTO : IViewModel<Order>
            {
                public string? Name { get; init; }
                Mapping<Order, OrderDTO> Mapping => from => new() { Name = from.Customer?.Name };
            }
            """).Should().ContainSingle().Which.Should().Contain("ELG010").And.Contain("'?.'");
    }

    [Fact]
    public void Mapping_ThatIsntAnObjectInitializer_IsAnError()
    {
        ErrorsOf("""
            public sealed class Order : IBaseEntity { public int Id { get; init; } }
            public sealed partial record OrderDTO : IViewModel<Order>
            {
                public int Id { get; init; }
                Mapping<Order, OrderDTO> Mapping => from => Create(from);
                static OrderDTO Create(Order order) => new() { Id = order.Id };
            }
            """).Should().ContainSingle().Which.Should().Contain("ELG010").And.Contain("object initializer");
    }

    [Fact]
    public void FlatteningThroughANullableNavigation_IsAnError()
    {
        ErrorsOf("""
            public sealed class Customer : IBaseEntity { public string Name { get; init; } = ""; }
            public sealed class Order : IBaseEntity { public Customer? Customer { get; init; } }
            public sealed partial record OrderDTO : IViewModel<Order> { public string? CustomerName { get; init; } }
            """).Should().ContainSingle().Which.Should().Contain("ELG011").And.Contain("may be null");
    }

    [Fact]
    public void NestedDTOsThatFormACycle_AreAnError()
    {
        ErrorsOf("""
            public sealed class Order : IBaseEntity { public Customer Customer { get; init; } = null!; }
            public sealed class Customer : IBaseEntity { public Order LastOrder { get; init; } = null!; }
            public sealed partial record OrderDTO : IViewModel<Order> { public CustomerDTO Customer { get; init; } = null!; }
            public sealed partial record CustomerDTO : IViewModel<Customer> { public OrderDTO LastOrder { get; init; } = null!; }
            """).Should().Contain(error => error.Contains("ELG013") && error.Contains("cycle"));
    }

    [Fact]
    public void DTOThatIsntPartial_IsAnError()
    {
        ErrorsOf("""
            public sealed class Order : IBaseEntity { public int Id { get; init; } }
            public sealed record OrderDTO : IViewModel<Order> { public int Id { get; init; } }
            """).Should().ContainSingle().Which.Should().Contain("ELG014");
    }

    [Fact]
    public void PrivateSetter_OnAnInlinedDTO_IsAnError()
    {
        ErrorsOf("""
            public sealed class Line : IBaseEntity { public string Sku { get; init; } = ""; }
            public sealed class Order : IBaseEntity { public ICollection<Line> Lines { get; init; } = []; }
            public sealed partial record LineDTO : IViewModel<Line> { public string Sku { get; private init; } = ""; }
            public sealed partial record OrderDTO : IViewModel<Order> { public LineDTO[] Lines { get; init; } = []; }
            """).Should().ContainSingle().Which.Should().Contain("ELG015").And.Contain("Make it 'init'");
    }

    // ---- Mapping by hand ------------------------------------------------------------------------------

    [Fact]
    public void HandWrittenFrom_IsLeftOut_AndTheRestIsStillGenerated()
    {
        var source = MappingOf("OrderViewModel", """
            public sealed class Order : IBaseEntity { public int Id { get; init; } }
            public sealed partial record OrderViewModel : IViewModel<Order>
            {
                public int Id { get; init; }
                public static OrderViewModel From(Order order) => new() { Id = order.Id * 10 };
            }
            """);

        source.Should().Contain("Projection =", "only From is written by hand")
            .And.NotContain("public static OrderViewModel From(")
            .And.Contain("public OrderViewModel ToOrderViewModel() => OrderViewModel.From(from);", "the extension calls the hand-written From");
    }

    [Fact]
    public void HandWrittenProjection_IsLeftOut_AndInlinedWhereItsNested()
    {
        var (files, errors) = Emit("""
            public sealed class Line : IBaseEntity { public string Sku { get; init; } = ""; }
            public sealed class Order : IBaseEntity { public ICollection<Line> Lines { get; init; } = []; }
            public sealed partial record LineViewModel : IViewModel<Line>
            {
                public string Code { get; init; } = "";
                public static readonly System.Linq.Expressions.Expression<Func<Line, LineViewModel>> Projection =
                    line => new LineViewModel { Code = "SKU-" + line.Sku };
            }
            public sealed partial record OrderViewModel : IViewModel<Order> { public LineViewModel[] Lines { get; init; } = []; }
            """);

        errors.Should().BeEmpty();
        files.Single(f => f.Source.Contains("partial record LineViewModel\n") || f.Source.Contains("class LineViewModelMappings")).Source
            .Should().NotContain("Projection =").And.Contain("Projection.Compile()", "From follows the hand-written Projection instead of mapping by convention");
        files.Single(f => f.Source.Contains("partial record OrderViewModel\n")).Source
            .Should().Contain("Code = \"SKU-\" + line.Sku", "the hand-written lambda is inlined, with its parameter bound to the element");
    }

    [Fact]
    public void HandWrittenProjection_ThatIsntALambda_IsAnErrorWhereItsNested()
    {
        ErrorsOf("""
            public sealed class Line : IBaseEntity { public string Sku { get; init; } = ""; }
            public sealed class Order : IBaseEntity { public ICollection<Line> Lines { get; init; } = []; }
            public sealed partial record LineViewModel : IViewModel<Line>
            {
                public string Sku { get; init; } = "";
                public static System.Linq.Expressions.Expression<Func<Line, LineViewModel>> Projection => Build();
                static System.Linq.Expressions.Expression<Func<Line, LineViewModel>> Build() => line => new LineViewModel { Sku = line.Sku };
            }
            public sealed partial record OrderViewModel : IViewModel<Order> { public LineViewModel[] Lines { get; init; } = []; }
            """).Should().ContainSingle().Which.Should().Contain("ELG010").And.Contain("can't inline it");
    }

    [Fact]
    public void MappingRules_WithBothMembersHandWritten_AreAnError()
    {
        ErrorsOf("""
            public sealed class Order : IBaseEntity { public int Id { get; init; } }
            public sealed partial record OrderViewModel : IViewModel<Order>
            {
                public int Id { get; init; }
                Mapping<Order, OrderViewModel> Mapping => from => new() { Id = from.Id };
                public static readonly System.Linq.Expressions.Expression<Func<Order, OrderViewModel>> Projection = o => new OrderViewModel { Id = o.Id };
                public static OrderViewModel From(Order order) => new() { Id = order.Id };
            }
            """).Should().ContainSingle().Which.Should().Contain("ELG010").And.Contain("Mapping rules aren't used");
    }

    // ---- Helpers -------------------------------------------------------------------------------------

    private static string MappingOf(string dto, string source)
    {
        var (files, errors) = Emit(source);

        errors.Should().BeEmpty();

        return files.Single(file => file.Source.Contains($"partial record {dto}\n")).Source;
    }

    private static IReadOnlyList<string> ErrorsOf(string source) => Emit(source).Errors;

    private static (IReadOnlyList<WrittenFile> Files, IReadOnlyList<string> Errors) Emit(string source)
    {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Where(path => Path.GetFileName(path) is "System.Runtime.dll" or "System.Private.CoreLib.dll" or "netstandard.dll" or "System.Linq.dll" or "System.Collections.dll")
            .Select(path => MetadataReference.CreateFromFile(path));

        var parseOptions = new CSharpParseOptions(LanguageVersion.Latest);
        var trees = new[]
        {
            CSharpSyntaxTree.ParseText(Framework, parseOptions, "/src/Framework.cs"),
            CSharpSyntaxTree.ParseText(Usings + source, parseOptions, "/src/DTOs.cs"),
        };

        // Not checked for errors: To<DTO>() calls only resolve once the mapping files exist, as in the real build.
        var compilation = CSharpCompilation.Create("MappingsEmitterTests", trees, references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var emitter = new MappingsEmitter(compilation, trees);
        var files = emitter.Emit("/src/GeneratedMappings.cs");

        return (files, emitter.Errors);
    }

    // The SQL projection and the in-memory From, which treat nested DTOs differently.
    private static (string Projection, string InMemory) Split(string source)
    {
        var from = source.IndexOf("public static", source.IndexOf("Projection =", StringComparison.Ordinal), StringComparison.Ordinal);

        return (source[..from], source[from..]);
    }
}
