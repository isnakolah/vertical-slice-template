namespace VerticalSlice.Api;

public sealed class UnauthorizedAccessExceptionHandler 
    : IExceptionHandler<UnauthorizedAccessException>
{
    public async ValueTask<IResult> HandleAsync(UnauthorizedAccessException exception)
    {
        var apiResponse = new ApiResponse<object>(
            data: null!,
            statusCode: StatusCodes.Status403Forbidden,
            success: false,
            message: "Forbidden access",
            errors: new List<string>
            {
                exception.Message
            }
        );

        return await ValueTask.FromResult<IResult>(apiResponse);
    }
}
