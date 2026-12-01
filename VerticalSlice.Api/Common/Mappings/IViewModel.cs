namespace VerticalSlice.Api;

/// <summary>
/// What a client reads: a shape mapped from <typeparamref name="TEntity"/>, output only. Creates and updates take
/// request DTOs and build entities in their handlers instead. Declare it <c>partial</c> and leave out
/// <c>Mapping(Profile)</c> to have its mapping generated beside it: see <see cref="Mapping{TFrom,TTo}"/>.
/// The build enforces the role: its name ends in <c>ViewModel</c> (ELG017), requests never take one (ELG018), and its
/// members are values or other view models, never entities or request DTOs (ELG019).
/// </summary>
public interface IViewModel<TEntity> where TEntity : IBaseEntity
{
    // Only view models still on AutoMapper implement this. Removed with AutoMapper.
    void Mapping(Profile profile) { }
}
