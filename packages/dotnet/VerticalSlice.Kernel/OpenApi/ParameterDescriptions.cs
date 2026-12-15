namespace VerticalSlice.Kernel;

/// <summary>What an endpoint says about one of its parameters, for <see cref="HttpContractOperationFilter"/>.</summary>
internal sealed record ParameterDescriptionMetadata(string Name, string Description);

/// <summary>Adds an endpoint's own words about its parameters. The endpoint writer calls it, so features don't.</summary>
public static class ParameterDescriptions
{
    extension(RouteHandlerBuilder builder)
    {
        /// <summary>Describes a parameter in the OpenAPI document.</summary>
        /// <param name="name">The name it's sent with, such as <c>status</c>.</param>
        /// <param name="description">What clients read.</param>
        public RouteHandlerBuilder DescribesParameter(string name, string description) =>
            builder.WithMetadata(new ParameterDescriptionMetadata(name, description));
    }
}
