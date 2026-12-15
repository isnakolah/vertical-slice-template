using Microsoft.AspNetCore.Http.Metadata;

namespace VerticalSlice.Kernel;

/// <summary>
/// The content type each method's body is read in: JSON Merge Patch (RFC 7396) for a PATCH, JSON for everything else.
/// Routing answers any other with a 415, which <see cref="StatusCodeProblems"/> completes.
/// </summary>
public static class RequestContentTypes
{
    /// <summary>What every request body but a PATCH's is sent as.</summary>
    public const string Json = "application/json";

    /// <summary>What a PATCH's body is sent as: only the members to change.</summary>
    public const string MergePatch = "application/merge-patch+json";

    /// <summary>The response header that tells a client which content type a PATCH takes, sent when it used another.</summary>
    public const string AcceptPatchHeader = "Accept-Patch";

    /// <summary>The content type a method's body must be sent in.</summary>
    /// <param name="method">The HTTP method, such as <c>PATCH</c>, in any case.</param>
    public static string For(string method) => HttpMethods.IsPatch(method) ? MergePatch : Json;

    extension(RouteHandlerBuilder builder)
    {
        /// <summary>
        /// Takes the body as <c>application/merge-patch+json</c> only, so a client says it means "change these members"
        /// and can't send a whole resource as JSON by mistake. The endpoint writer adds it to every PATCH.
        /// </summary>
        public RouteHandlerBuilder AcceptsMergePatch()
        {
            ArgumentNullException.ThrowIfNull(builder);

            return builder.WithMetadata(new AcceptsMetadata([MergePatch]));
        }
    }
}
