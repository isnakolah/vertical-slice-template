namespace VerticalSlice.Kernel;

public interface IExceptionHandler<in TException> where TException : Exception
{
    ValueTask<IResult> HandleAsync(TException exception);
}