namespace VerticalSlice.Api;

/// <summary>How much <see cref="SeedCommand"/> adds. Members and todos go mostly to the first organizations, as in real use.</summary>
/// <param name="Name">The name the command takes, such as <c>large</c>.</param>
/// <param name="Organizations">The number of organizations.</param>
/// <param name="Users">About how many people: each organization has at least two.</param>
/// <param name="Todos">The number of todos, across all the organizations.</param>
internal sealed record SeedSize(string Name, int Organizations, int Users, int Todos)
{
    public static readonly SeedSize Small = new SeedSize("small", Organizations: 20, Users: 1_000, Todos: 10_000);
    public static readonly SeedSize Medium = new SeedSize("medium", Organizations: 100, Users: 5_000, Todos: 50_000);
    public static readonly SeedSize Large = new SeedSize("large", Organizations: 500, Users: 25_000, Todos: 250_000);
    public static readonly SeedSize Huge = new SeedSize("huge", Organizations: 2_000, Users: 100_000, Todos: 1_000_000);

    public static SeedSize[] All { get; } = [Small, Medium, Large, Huge];

    /// <summary>Whether a size has this name, ignoring case; <paramref name="size"/> is that size when it has.</summary>
    public static bool TryFind(string name, out SeedSize size)
    {
        foreach (SeedSize candidate in All)
        {
            if (string.Equals(candidate.Name, name.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                size = candidate;
                return true;
            }
        }

        size = Large;
        return false;
    }

    public override string ToString() =>
        $"{Name}: {Organizations:N0} organizations, about {Users:N0} people and {Todos:N0} todos";
}
