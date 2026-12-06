using System.Linq.Expressions;

namespace VerticalSlice.Kernel;

/// <summary>
/// A view model's mapping rules, for the members that don't map by name:
/// <code>
/// Mapping&lt;Organization, OrganizationViewModel&gt; Mapping => from => new()
/// {
///     PrimaryAddress = from.Addresses.Where(a => a.IsPrimary).Select(a => a.ToAddressViewModel()).FirstOrDefault(),
/// };
/// </code>
/// The endpoint writer reads this as source and writes the view model's <c>.Mapping.cs</c> file from it. It's never
/// called. Members left out are matched by name, then by flattening (<c>FeatureName</c> → <c>Feature.Name</c>).
/// A member with no source fails the build (ELG009). Mark it <see cref="MapIgnoreAttribute"/> to leave it unset.
/// To map the whole view model by hand, write <c>Projection</c> and/or <c>From</c> in it: the writer leaves those out
/// and generates the rest. A hand-written <c>Projection</c> must be a lambda, so view models that nest this one can
/// inline it, and the generated <c>From</c> then compiles it.
/// </summary>
public delegate TTo Mapping<in TFrom, out TTo>(TFrom from);

/// <summary>Leaves a view model member out of its generated mapping, such as one the handler fills in afterwards.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class MapIgnoreAttribute : Attribute;

/// <summary>One generated mapping, listed in <c>GeneratedMappings.All</c> so tests can check every one of them.</summary>
public sealed record GeneratedMapping(Type Source, Type Destination, LambdaExpression Projection, Func<object, object> Map);
