using System.Text;

namespace AZGodotBuildTool;

// Shared by native Clang and Apple Clang. No independent compiler registration.
internal static class ClangToolChain
{
    public static void AddTarget(List<string> args, CompileUnit unit)
    {
        if (unit.Environment.CompilerTarget is { Length: > 0 } triple &&
            !unit.CompileOptions.Any(option => option is "-target" or "--target" ||
                option.StartsWith("--target=", StringComparison.Ordinal)))
        {
            args.Add("--target=" + triple);
        }
    }
}

// File API encodes fragments in the native shell syntax. This parser is also
// used by GCC. It decodes word boundaries without executing shell expansions.
internal static class PosixCompileOptions
{
    public static string Driver(string compiler) => compiler.ToLowerInvariant() switch
    {
        "gcc" or "gnu" => "g++",
        "clang" or "appleclang" => "clang++",
        _ => compiler
    };

    public static CompileUnit Complete(CompileUnit unit) => unit with
    {
        CompileOptions = unit.CommandFragments.SelectMany(BuildHostPlatform.Current.ParseArguments).ToArray()
    };

    public static IReadOnlyList<string> Parse(string fragment)
    {
        var options = new List<string>();
        var word = new StringBuilder();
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
                    throw new InvalidOperationException($"Incomplete escape in CMake flags for the native command.");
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
            throw new InvalidOperationException($"Unclosed quote in CMake flags for the native command.");
        }
        if (started)
        {
            options.Add(word.ToString());
            word.Clear();
        }
        return options.AsReadOnly();
    }

    public static CompileUnit CompleteArguments(CompileUnit unit, IReadOnlyList<string> arguments)
    {
        // Keep native ordering and quoting boundaries; output and dependency files
        // belong to the build, while the indexer only consumes compiler inputs.
        var args = new List<string> { arguments[0] };
        var options = new List<string>();
        for (int i = 1; i < arguments.Count; i++)
        {
            string arg = arguments[i];
            if (arg is "-o" or "-MF" or "-MT" or "-MQ" or "-MJ")
            {
                i++;
                continue;
            }
            if (arg is "-MD" or "-MMD" or "-MP" or "-MG" ||
                arg.StartsWith("-MF", StringComparison.Ordinal) || arg.StartsWith("-MT", StringComparison.Ordinal) ||
                arg.StartsWith("-MQ", StringComparison.Ordinal) || arg.StartsWith("-MJ", StringComparison.Ordinal))
            {
                continue;
            }

            args.Add(arg);
            if (arg is "-D" or "-I" or "-isystem")
            {
                if (++i == arguments.Count)
                {
                    throw new InvalidOperationException($"Missing value for '{arg}' in '{unit.SourceFile}'.");
                }
                args.Add(arguments[i]);
            }
            else if (arg != "-c" && arg != unit.SourceFile && !arg.StartsWith("-I", StringComparison.Ordinal) &&
                     !arg.StartsWith("-D", StringComparison.Ordinal) && !arg.StartsWith("-isystem", StringComparison.Ordinal))
            {
                options.Add(arg);
            }
        }
        return unit with { CompileOptions = options.AsReadOnly(), Arguments = args.AsReadOnly() };
    }

    public static bool HasSysroot(IReadOnlyList<string> options) =>
        options.Any(arg => arg == "--sysroot" || arg.StartsWith("--sysroot=", StringComparison.Ordinal) ||
            arg.StartsWith("-isysroot", StringComparison.Ordinal));

    public static IReadOnlyList<string> CreateArguments(CompileUnit unit, IReadOnlyList<string> platformOptions)
    {
        var args = new List<string> { unit.Environment.CompilerPath };
        if (unit.Environment.CompilerId is "Clang" or "AppleClang")
        {
            ClangToolChain.AddTarget(args, unit);
        }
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
