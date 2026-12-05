using System.Text.RegularExpressions;

namespace AZGodotHeaderTool;

internal static class Program
{
    private const string Usage = "AZGodotHeaderTool --header FILE --output FILE.cpp --entry NAME [--args FILE] [--plugin LIB] [--libclang LIB] [--depfile FILE]";
    public static int Main(string[] args)
    {
        if (args is ["--help"] or ["-h"])
        {
            Console.WriteLine(Usage);
            return 0;
        }
        try
        {
            var plugins = new List<string>();
            var targetArgs = new List<string> { "-std=c++17", "-I" + Path.Combine(AppContext.BaseDirectory, "include") };
            var nativeOptions = new List<string>();
            var clangArgs = new List<string>();
            string? compiler = null;
            bool msvc = false;
            string? header = null, output = null, entry = null, depfile = null;
            string? clang = Environment.GetEnvironmentVariable("AZREFLECT_LIBCLANG");
            for (int i = 0; i < args.Length; i += 2)
            {
                if (i + 1 >= args.Length)
                {
                    throw new InvalidOperationException(Usage);
                }
                string value = args[i + 1];
                switch (args[i])
                {
                    case "--header":
                        header = Path.GetFullPath(value);
                        break;
                    case "--output":
                        output = Path.GetFullPath(value);
                        break;
                    case "--entry":
                        entry = value;
                        break;
                    case "--depfile":
                        depfile = Path.GetFullPath(value);
                        break;
                    case "--plugin":
                        plugins.Add(Path.GetFullPath(value));
                        break;
                    case "--libclang":
                        clang = value;
                        break;
                    case "--args":
                        var lines = File.ReadAllLines(value);
                        targetArgs.AddRange(CompilerArguments(lines));
                        nativeOptions.AddRange(lines.Where(l => l.StartsWith("OPTION:")).Select(l => l[7..]));
                        break;
                    case "--clang-args":
                        clangArgs.AddRange(File.ReadLines(value).Where(l => l.Length > 0));
                        break;
                    case "--msvc":
                        compiler = value;
                        msvc = true;
                        break;
                    case "--gcc":
                        compiler = value;
                        break;
                    default:
                        throw new InvalidOperationException(Usage);
                }
            }
            if (header == null || output == null || entry == null || !Regex.IsMatch(entry, @"\A[A-Za-z_][A-Za-z0-9_]*\z"))
            {
                throw new InvalidOperationException(Usage);
            }
            Clang.Load(clang);
            using var processors = new Processors(plugins);
            var includes = new SortedSet<string>(StringComparer.Ordinal) { header };
            var contents = compiler == null ? null : TargetBranches.Select(compiler, msvc, header, targetArgs, nativeOptions);
            var types = HeaderParser.Parse(
                header,
                ["-x", "c++", "-Wno-pragma-once-outside-header", .. targetArgs, .. clangArgs],
                contents,
                processors,
                includes);
            var source = Generator.Source(header, output, entry, types);
            var description = Generator.Describe(types);
            if (depfile != null)
            {
                static string Escape(string s) =>
                    s.Replace('\\', '/').Replace("$", "$$").Replace("#", "\\#").Replace(" ", "\\ ");
                Write(depfile, Escape(output) + ": " + string.Join(" \\\n  ", includes.Select(Escape)) + "\n");
            }
            Write(Path.ChangeExtension(output, ".json"), description);
            Write(output, source);
            return 0;
        }
        catch (Exception e) when (e is InvalidOperationException
                                     or IOException
                                     or UnauthorizedAccessException
                                     or BadImageFormatException
                                     or DllNotFoundException
                                     or EntryPointNotFoundException
                                     or System.ComponentModel.Win32Exception)
        {
            Console.Error.WriteLine($"AZGodotHeaderTool: {e.Message}");
            return 1;
        }
    }

    private static IEnumerable<string> CompilerArguments(IEnumerable<string> lines)
    {
        bool expectsValue = false;
        foreach (string line in lines.Where(l => l.Length > 0))
        {
            if (line.StartsWith("RUNTIME:"))
            {
                yield return "-D_MT";
                string runtime = line[8..];
                if (runtime.Contains("Debug"))
                {
                    yield return "-D_DEBUG";
                }
                if (runtime.Contains("DLL"))
                {
                    yield return "-D_DLL";
                }
                continue;
            }
            if (!line.StartsWith("OPTION:"))
            {
                yield return line;
                continue;
            }
            string flag = line[7..];
            if (expectsValue)
            {
                expectsValue = false;
                yield return flag;
                continue;
            }
            expectsValue = flag is "-I" or "-D" or "-U" or "-isystem" or "-include" or "-imacros"
                or "-isysroot" or "-arch" or "--sysroot" or "-target" or "/I" or "/D" or "/U" or "/FI" or "/external:I";
            if (flag.StartsWith("/D") || flag.StartsWith("/U") || flag.StartsWith("/I"))
            {
                yield return "-" + flag[1..];
            }
            else if (flag.StartsWith("/FI"))
            {
                yield return "-include";
                if (!expectsValue)
                {
                    yield return flag[3..];
                }
            }
            else if (flag.StartsWith("/external:I"))
            {
                yield return "-isystem";
                if (!expectsValue)
                {
                    yield return flag[11..];
                }
            }
            else if (flag.StartsWith("/std:"))
            {
                yield return "-std=" + flag[5..];
            }
            else if (flag == "/GR-")
            {
                yield return "-fno-rtti";
            }
            else if (flag.StartsWith("-") && !flag.StartsWith("-Werror") && !flag.StartsWith("-flto"))
            {
                yield return flag;
            }
        }
    }

    private static void Write(string path, string text)
    {
        if (File.Exists(path) && File.ReadAllText(path) == text)
        {
            return;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, text);
            File.Move(temp, path, true);
        }
        finally
        {
            File.Delete(temp);
        }
    }
}
