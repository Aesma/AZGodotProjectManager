using System.Reflection;

namespace AZGodotBuildTool;

internal static class CommandLineArguments
{
    // Missing arguments are usage errors. Invalid names and values retain the CLI diagnostic.
    public static bool ApplyTo(ReadOnlySpan<string> arguments, BuildToolOptions options)
    {
        if (options.Command is null && arguments.Length != 1)
        {
            return false;
        }

        var bindings = typeof(BuildToolOptions).GetMethods(BindingFlags.Instance | BindingFlags.NonPublic)
            .SelectMany(method => method.GetCustomAttributes<CommandLineAttribute>(),
                (method, option) => (Option: option, Apply: method.CreateDelegate<Func<string, bool>>(options)))
            .OrderBy(entry => entry.Option.CaptureName)
            .ToArray();

        for (int i = 0; i < arguments.Length; i++)
        {
            string argument = arguments[i];
            var binding = Array.Find(bindings, entry => entry.Option.Matches(argument));
            if (binding.Option is null)
            {
                if (options.Command is null)
                {
                    return false;
                }
                string? next = i + 1 < arguments.Length ? arguments[i + 1] : null;
                throw UnknownOption(argument, next);
            }

            if (binding.Option.GlobalOnly && options.Command is not null)
            {
                return false;
            }

            string? separateValue = null;
            string? value = binding.Option.FixedValue;
            if (binding.Option.CaptureName)
            {
                value = argument[1..];
            }
            else if (binding.Option.InlineValue)
            {
                value = argument[(argument.IndexOf('=') + 1)..];
            }
            else if (value is null)
            {
                if (++i == arguments.Length)
                {
                    return false;
                }
                separateValue = arguments[i];
                if (Array.Exists(bindings, entry => entry.Option.Matches(separateValue)))
                {
                    return false;
                }
                value = separateValue;
            }

            // Compiler paths and generator/toolset names are case sensitive.
            if (string.IsNullOrWhiteSpace(value) || !binding.Apply(value))
            {
                if (options.Command is null)
                {
                    return false;
                }
                throw UnknownOption(argument, separateValue);
            }
        }
        return options.Help ? arguments.Length == 1 : options.Command is not null;
    }

    private static InvalidOperationException UnknownOption(string argument, string? value)
    {
        string suffix = value is null ? "" : " " + value;
        return new InvalidOperationException($"Unknown option: {argument}{suffix}. See AZGodotBuildTool --help.");
    }
}
