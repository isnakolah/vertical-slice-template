namespace VerticalSlice.Api;

public sealed class AuthorizationException 
    : Exception;

public sealed class AuthorizationExceptionHandler
    : IExceptionHandler<AuthorizationException>
{
    public ValueTask<IResult> HandleAsync(AuthorizationException exception)
    {
        return ValueTask.FromResult(Results.Unauthorized());
    }
}