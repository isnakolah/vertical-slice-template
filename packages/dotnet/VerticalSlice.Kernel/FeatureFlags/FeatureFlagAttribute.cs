namespace VerticalSlice.Kernel;

/// <summary>
/// Puts a request behind a feature flag. Only requests with this attribute are gated: one without it is always on.
/// Several requests may share a key, and one flag then switches them together, but they must agree on its kind, group
/// and description (ELG022).
/// </summary>
/// <param name="key">
/// The flag's name in the Feature table, such as <c>"Todos.Create"</c>: letters, digits, <c>_</c> and <c>-</c>, in
/// segments joined by dots (ELG021). Pass a <c>const</c> declared in a class named <c>FeatureKeys</c>, such as
/// <c>FeatureKeys.Todos.Complete</c>, never a literal (ELG024): the value is written once, by hand, so renaming code
/// can't change it. A key that stops being declared is archived, not deleted, and keeps its stored state.
/// </param>
/// <param name="kind">What the flag is for, which decides its default. See <see cref="FeatureKind"/>.</param>
/// <param name="group">The group stored with the feature. Synced at every startup.</param>
/// <param name="description">Stored with the feature and returned by the feature queries. Synced at every startup.</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class FeatureFlagAttribute(
    string key,
    FeatureKind kind = FeatureKind.Release,
    string? group = null,
    string? description = null) : Attribute
{
    /// <summary>The flag's name in the Feature table, such as <c>Todos.Create</c>.</summary>
    public string Key => key;

    /// <summary>What the flag is for, which decides its default.</summary>
    public FeatureKind Kind => kind;

    /// <summary>The group stored with the feature, or null for none.</summary>
    public string? Group => group;

    /// <summary>What the feature queries say about it, or null for nothing.</summary>
    public string? Description => description;

    /// <summary>
    /// Whether the flag is on when nothing stored says otherwise: when startup first creates its row, and before the
    /// server has loaded the flags at all.
    /// </summary>
    public bool EnabledByDefault => kind.EnabledByDefault();
}

/// <summary>What a feature flag is for. Its kind decides the state it starts in and falls back to.</summary>
public enum FeatureKind
{
    /// <summary>Hides work that isn't released yet. Off until an admin turns it on; meant to be removed once released.</summary>
    Release,

    /// <summary>A long-lived kill switch for something that runs. On until an admin turns it off.</summary>
    Operational,
}

/// <summary>The state each <see cref="FeatureKind"/> starts in.</summary>
public static class FeatureKindExtensions
{
    extension(FeatureKind kind)
    {
        /// <summary>A release starts off; an operational switch starts on, so the thing it guards keeps running.</summary>
        public bool EnabledByDefault() => kind == FeatureKind.Operational;
    }
}

/// <summary>
/// A request that must work whatever any feature flag says: signing in, refreshing a token, and managing the flags
/// themselves. Gating one could lock out the people who'd switch it back on, so a <see cref="FeatureFlagAttribute"/> on
/// it fails the build (ELG020).
/// </summary>
public interface IControlPlaneRequest;
