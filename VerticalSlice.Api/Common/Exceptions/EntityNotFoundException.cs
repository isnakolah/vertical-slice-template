using Microsoft.AspNetCore.Mvc;

namespace VerticalSlice.Api;

public sealed class EntityNotFoundException(Type entityType, IStronglyTypedId entityId)
    : Exception($"{entityType.Name} with id '{entityId}' not found.")
{
    public Type EntityType { get; } = entityType;
    public IStronglyTypedId EntityId { get; } = entityId;
}

public sealed class EntityNotFoundExceptionHandler 
    : IExceptionHandler<EntityNotFoundException>
{
    public ValueTask<IResult> HandleAsync(EntityNotFoundException exception)
    {
        return ValueTask.FromResult(Results.NotFound(new ProblemDetails
        {
            Status = 404,
            Title = $"{exception.EntityType.Name} not found",
            Detail = exception.Message
        }));
    }
}
