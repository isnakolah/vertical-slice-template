namespace VerticalSlice.Kernel;

/// <summary>
/// Marks a member, or a whole type, that turns exceptions from code the app doesn't own (EF Core, ASP.NET, an SMTP
/// client, an OAuth provider's HTTP API) into error values. Only adapters may <c>catch</c>: everywhere on a request's
/// path, failure is an <see cref="Error"/> that is returned, never thrown (ET0008, ET0009). Keep an adapter small,
/// catch only the exceptions it names, and return each as a specific error.
/// </summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class | AttributeTargets.Constructor, Inherited = false)]
public sealed class ErrorAdapterAttribute : Attribute;
