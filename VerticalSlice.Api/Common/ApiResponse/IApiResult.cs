namespace VerticalSlice.Api;

public interface IResult<out TResponse> : IResult
{
    TResponse Data { get; }
}