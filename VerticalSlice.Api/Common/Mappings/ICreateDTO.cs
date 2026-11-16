namespace VerticalSlice.Api;

public interface ICreateDTO<out TEntity>
    where TEntity : IBaseEntity
{
    void Mapping(Profile profile);
}
