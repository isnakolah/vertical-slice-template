namespace VerticalSlice.Api;

public static class DotEnvLoader
{
    private const string DefaultFileName = ".env";

    public static void LoadFromCurrentDirectory(bool overwriteExisting = false)
    {
        var envFilePath = FindInParents(Directory.GetCurrentDirectory(), DefaultFileName);
        if (envFilePath is null)
            return;

        foreach (var rawLine in File.ReadLines(envFilePath))
        {
            var line = rawLine.Trim();
            if (string.IsNullOrWhiteSpace(line) || line.StartsWith('#'))
                continue;

            var separatorIndex = line.IndexOf('=');
            if (separatorIndex <= 0)
                continue;

            var key = line[..separatorIndex].Trim();
            if (string.IsNullOrWhiteSpace(key))
                continue;

            var value = line[(separatorIndex + 1)..].Trim();
            value = UnwrapQuotes(value);

            if (!overwriteExisting && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(key)))
                continue;

            Environment.SetEnvironmentVariable(key, value);
        }
    }

    private static string? FindInParents(string startDirectory, string fileName)
    {
        var directory = new DirectoryInfo(startDirectory);

        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, fileName);
            if (File.Exists(candidate))
                return candidate;

            directory = directory.Parent;
        }

        return null;
    }

    private static string UnwrapQuotes(string value)
    {
        if (value.Length < 2)
            return value;

        var startsAndEndsWithDoubleQuotes = value[0] == '"' && value[^1] == '"';
        var startsAndEndsWithSingleQuotes = value[0] == '\'' && value[^1] == '\'';

        return startsAndEndsWithDoubleQuotes || startsAndEndsWithSingleQuotes
            ? value[1..^1]
            : value;
    }
}
