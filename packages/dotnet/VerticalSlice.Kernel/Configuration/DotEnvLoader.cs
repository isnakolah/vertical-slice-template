namespace VerticalSlice.Kernel;

/// <summary>Reads local settings from a <c>.env</c> file into environment variables, for development and tests.</summary>
public static class DotEnvLoader
{
    private const string DefaultFileName = ".env";

    /// <summary>Loads the nearest <c>.env</c> file, searching upwards from the current directory.</summary>
    /// <param name="overwriteExisting"><see langword="true"/> to replace variables that are already set; otherwise, <see langword="false"/>.</param>
    /// <remarks>Call it before the configuration is built. It does nothing if there's no file.</remarks>
    public static void LoadFromCurrentDirectory(bool overwriteExisting = false)
    {
        string? envFilePath = FindInParents(Directory.GetCurrentDirectory(), DefaultFileName);
        if (envFilePath is null)
            return;

        foreach (string rawLine in File.ReadLines(envFilePath))
        {
            string line = rawLine.Trim();
            if (string.IsNullOrWhiteSpace(line) || line.StartsWith('#'))
                continue;

            int separatorIndex = line.IndexOf('=');
            if (separatorIndex <= 0)
                continue;

            string key = line[..separatorIndex].Trim();
            if (string.IsNullOrWhiteSpace(key))
                continue;

            string value = line[(separatorIndex + 1)..].Trim();
            value = UnwrapQuotes(value);

            if (!overwriteExisting && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(key)))
                continue;

            Environment.SetEnvironmentVariable(key, value);
        }
    }

    private static string? FindInParents(string startDirectory, string fileName)
    {
        DirectoryInfo? directory = new DirectoryInfo(startDirectory);

        while (directory is not null)
        {
            string candidate = Path.Combine(directory.FullName, fileName);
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

        bool startsAndEndsWithDoubleQuotes = value[0] == '"' && value[^1] == '"';
        bool startsAndEndsWithSingleQuotes = value[0] == '\'' && value[^1] == '\'';

        return startsAndEndsWithDoubleQuotes || startsAndEndsWithSingleQuotes
            ? value[1..^1]
            : value;
    }
}
