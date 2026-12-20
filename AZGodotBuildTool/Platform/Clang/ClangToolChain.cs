using System.Text;

namespace AZGodotBuildTool;

// Shared by native Clang and Apple Clang. No independent compiler registration.
internal static class ClangToolChain
{
    public static string ValidateStandardOption(string option, CppStandardVersion standard)
    {
        if ((!option.StartsWith("-std=c++", StringComparison.Ordinal) &&
             !option.StartsWith("-std=gnu++", StringComparison.Ordinal)) || option.Any(char.IsWhiteSpace))
        {
            throw new InvalidOperationException($"Invalid Clang mode '{option}' for {standard}.");
        }
        return option;
    }
}

// File API encodes fragments in the native shell syntax. This parser is also
// used by GCC. It decodes word boundaries without executing shell expansions.
internal static class PosixCompileOptions
{
    public static CompileUnit Complete(CompileUnit unit)
    {
        var options = new List<string>();
        var word = new StringBuilder();
        foreach (string fragment in unit.CommandFragments)
        {
            bool started = false;
            char quote = '\0';
            for (int i = 0; i < fragment.Length; ++i)
            {
                char c = fragment[i];
                if (quote == '\0' && char.IsWhiteSpace(c))
                {
                    if (started)
                    {
                        options.Add(word.ToString());
                        word.Clear();
                        started = false;
                    }
                    continue;
                }

                started = true;
                if (c == '\\' && quote != '\'')
                {
                    if (++i == fragment.Length)
                    {
                        throw new InvalidOperationException($"Incomplete escape in CMake flags for '{unit.SourceFile}'.");
                    }
                    c = fragment[i];
                    if (quote == '"' && c is not ('\\' or '"' or '$' or '\u0060' or '\n'))
                    {
                        word.Append('\\');
                    }
                    if (c != '\n')
                    {
                        word.Append(c);
                    }
                }
                else if (quote == '\0' && c is '\'' or '"')
                {
                    quote = c;
                }
                else if (quote != '\0' && c == quote)
                {
                    quote = '\0';
                }
                else
                {
                    word.Append(c);
                }
            }
            if (quote != '\0')
            {
                throw new InvalidOperationException($"Unclosed quote in CMake flags for '{unit.SourceFile}'.");
            }
            if (started)
            {
                options.Add(word.ToString());
                word.Clear();
            }
        }
        return unit with { CompileOptions = options.AsReadOnly() };
    }
}
