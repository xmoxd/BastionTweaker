using System.Text;

namespace Bastion.Windows.Processes;

/// <summary>
/// Joins a program and its arguments into one Windows command line that the program's
/// C runtime splits back into the same arguments.
/// </summary>
public static class CommandLine
{
    #region Static Methods
    public static string Build(string fileName, IReadOnlyList<string> arguments)
    {
        StringBuilder line = new StringBuilder();
        line.Append('"').Append(fileName).Append('"');

        foreach (string argument in arguments)
        {
            line.Append(' ');
            AppendArgument(line, argument);
        }

        return line.ToString();
    }

    private static void AppendArgument(StringBuilder line, string argument)
    {
        if (argument.Length > 0 && argument.IndexOfAny([' ', '\t', '\n', '\v', '"']) < 0)
        {
            line.Append(argument);
            return;
        }

        line.Append('"');
        int backslashes = 0;

        foreach (char character in argument)
        {
            if (character == '\\')
            {
                backslashes++;
                continue;
            }

            if (character == '"')
            {
                line.Append('\\', (backslashes * 2) + 1);
            }
            else
            {
                line.Append('\\', backslashes);
            }

            backslashes = 0;
            line.Append(character);
        }

        line.Append('\\', backslashes * 2);
        line.Append('"');
    }
    #endregion
}
