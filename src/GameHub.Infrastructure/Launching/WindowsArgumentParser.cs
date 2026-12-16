namespace GameHub.Infrastructure.Launching;

/// <summary>
/// Parses a Windows-style argument string into individual arguments without invoking a shell.
/// Backslashes immediately before quotes follow the Windows CRT escaping rules.
/// </summary>
public static class WindowsArgumentParser
{
    public static IReadOnlyList<string> Parse(string? commandLine)
    {
        if (string.IsNullOrWhiteSpace(commandLine)) return Array.Empty<string>();

        var arguments = new List<string>();
        var index = 0;
        while (index < commandLine.Length)
        {
            while (index < commandLine.Length && char.IsWhiteSpace(commandLine[index])) index++;
            if (index >= commandLine.Length) break;

            var argument = new System.Text.StringBuilder();
            var inQuotes = false;
            var argumentStarted = false;

            while (index < commandLine.Length)
            {
                if (!inQuotes && char.IsWhiteSpace(commandLine[index])) break;

                var backslashCount = 0;
                while (index < commandLine.Length && commandLine[index] == '\\')
                {
                    backslashCount++;
                    index++;
                }

                if (index < commandLine.Length && commandLine[index] == '"')
                {
                    argument.Append('\\', backslashCount / 2);
                    argumentStarted = true;
                    if (backslashCount % 2 == 1)
                    {
                        argument.Append('"');
                        index++;
                    }
                    else if (inQuotes && index + 1 < commandLine.Length && commandLine[index + 1] == '"')
                    {
                        argument.Append('"');
                        index += 2;
                    }
                    else
                    {
                        inQuotes = !inQuotes;
                        index++;
                    }
                    continue;
                }

                if (backslashCount > 0)
                {
                    argument.Append('\\', backslashCount);
                    argumentStarted = true;
                }

                if (index >= commandLine.Length || (!inQuotes && char.IsWhiteSpace(commandLine[index])))
                    break;

                argument.Append(commandLine[index]);
                argumentStarted = true;
                index++;
            }

            if (argumentStarted) arguments.Add(argument.ToString());
            while (index < commandLine.Length && char.IsWhiteSpace(commandLine[index])) index++;
        }

        return arguments;
    }
}
