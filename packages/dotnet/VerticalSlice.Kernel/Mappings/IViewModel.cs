namespace VerticalSlice.Kernel;

/// <summary>
/// What a client reads: a shape mapped from <typeparamref name="TEntity"/>, output only. Creates and updates take
/// request DTOs and build entities in their handlers instead. Declare it <c>partial</c> and its mapping is generated
/// beside it: see <see cref="Mapping{TFrom,TTo}"/>.
/// The build enforces the role: its name ends in <c>ViewModel</c> (ELG017), requests never take one (ELG018), and its
/// members are values or other view models, never entities or request DTOs (ELG019).
/// </summary>
public interface IViewModel<TEntity> where TEntity : IBaseEntity;
