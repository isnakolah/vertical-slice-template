namespace VerticalSlice.Api;

public interface IReadDto<TEntity> where TEntity : IBaseEntity
{
    void Mapping(Profile profile);
}
