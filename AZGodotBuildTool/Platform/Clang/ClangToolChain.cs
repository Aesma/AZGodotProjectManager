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

    public static bool HasSysroot(IReadOnlyList<string> options) =>
        options.Any(arg => arg == "--sysroot" || arg.StartsWith("--sysroot=", StringComparison.Ordinal) ||
            arg.StartsWith("-isysroot", StringComparison.Ordinal));

    public static IReadOnlyList<string> CreateArguments(CompileUnit unit, IReadOnlyList<string> platformOptions)
    {
        var args = new List<string> { unit.Environment.CompilerPath };
        var emitted = new HashSet<string>(StringComparer.Ordinal);

        void Add(string option, string value)
        {
            if (!emitted.Add(option + value))
            {
                return;
            }
            if (option == "-isystem")
            {
                args.Add(option);
                args.Add(value);
            }
            else
            {
                args.Add(option + value);
            }
        }

        // Some CMake flags contain definitions or includes also reported as structured fields.
        var options = unit.CompileOptions;
        int standard = -1;
        for (int i = 0; i < options.Count; i++)
        {
            string arg = options[i];
            if (arg is "-I" or "-D" or "-isystem")
            {
                if (++i == options.Count)
                {
                    throw new InvalidOperationException($"Missing value for '{arg}' in '{unit.SourceFile}'.");
                }
                Add(arg, options[i]);
            }
            else if (arg.StartsWith("-I", StringComparison.Ordinal) || arg.StartsWith("-D", StringComparison.Ordinal))
            {
                Add(arg[..2], arg[2..]);
            }
            else if (arg.StartsWith("-isystem/", StringComparison.Ordinal))
            {
                Add("-isystem", arg["-isystem".Length..]);
            }
            else if (arg.StartsWith("-std=", StringComparison.Ordinal))
            {
                // Project flags may override an earlier toolchain default.
                if (standard >= 0)
                {
                    args.RemoveAt(standard);
                }
                standard = args.Count;
                args.Add(arg);
            }
            else if (arg != "-c" && arg != unit.SourceFile)
            {
                args.Add(arg);
            }
        }
        args.AddRange(platformOptions);
        foreach (string definition in unit.Definitions)
        {
            Add("-D", definition);
        }
        foreach (string include in unit.IncludeDirectories)
        {
            Add("-I", include);
        }
        foreach (string system in unit.SystemIncludeDirectories)
        {
            Add("-isystem", system);
        }
        args.Add("-c");
        args.Add(unit.SourceFile);
        return args.AsReadOnly();
    }
}
