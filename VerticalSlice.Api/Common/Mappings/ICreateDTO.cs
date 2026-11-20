namespace VerticalSlice.Api;

public interface ICreateDto<out TEntity>
    where TEntity : IBaseEntity
{
    void Mapping(Profile profile);
}
