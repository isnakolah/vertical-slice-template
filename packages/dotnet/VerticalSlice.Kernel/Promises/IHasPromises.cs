namespace VerticalSlice.Kernel;

/// <summary>Marks a type that states what its operations guarantee, in a <c>Promises</c> method beside it.</summary>
/// <typeparam name="TSelf">The type itself.</typeparam>
/// <remarks>
/// The app never calls <see cref="Promises"/>. The promise checker reads it: it runs each <c>When</c> block on generated
/// inputs and sequences, and checks every <c>Always</c> and <c>Once</c> after each step. The checker isn't built yet;
/// see <c>docs/research/verified-promises/</c>.
/// </remarks>
public interface IHasPromises<TSelf> where TSelf : class, IHasPromises<TSelf>
{
    /// <summary>Declares what the type guarantees.</summary>
    /// <param name="promises">The list each promise is added to.</param>
    static abstract void Promises(Promises<TSelf> promises);
}
