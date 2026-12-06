using Microsoft.AspNetCore.Http.Metadata;

namespace VerticalSlice.Kernel;

/// <summary>
/// The content type each method's body is read in: JSON Merge Patch (RFC 7396) for a PATCH, JSON for everything else.
/// Routing answers any other with a 415, which <see cref="StatusCodeProblems"/> completes.
/// </summary>
public static class RequestContentTypes
{
    public const string Json = "application/json";
    public const string MergePatch = "application/merge-patch+json";
    public const string AcceptPatchHeader = "Accept-Patch";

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
