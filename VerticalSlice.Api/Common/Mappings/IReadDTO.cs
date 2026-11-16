namespace VerticalSlice.Api;

public interface IReadDTO<TEntity> where TEntity : IBaseEntity
{
    void Mapping(Profile profile);
}
