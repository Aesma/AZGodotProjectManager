using System.Text;

namespace AZGodotBuildTool;

internal sealed class LinuxToolChain(BuildTarget target) : CMakeToolChain(target)
{
    public override IReadOnlyList<string> ConfigureArguments(TargetRules rules)
    {
        var linux = (LinuxTargetRules)rules;
        var args = new List<string> { "-G", "Ninja" };
        if (linux.CompilerPath is { } compiler)
        {
            args.Add($"-DCMAKE_CXX_COMPILER={compiler}");
        }
        if (linux.Sysroot is { } sysroot)
        {
            args.Add($"-DCMAKE_SYSROOT={sysroot}");
        }
        return args;
    }

    public override void WritePlatformSettings(StringBuilder cmake, TargetRules rules) =>
        cmake.AppendLine("set(CMAKE_EXPORT_COMPILE_COMMANDS ON)");

    public override void WriteToolChainSettings(StringBuilder cmake, NativeBuildPlan plan)
    {
        string processors = Target.Architecture == Architecture.Arm64 ? "aarch64|arm64" : "x86_64|amd64|AMD64";
        cmake.AppendLine($$"""
            if(NOT (CMAKE_SYSTEM_NAME STREQUAL "Linux" AND CMAKE_SYSTEM_PROCESSOR MATCHES "^({{processors}})$"))
                message(FATAL_ERROR "This project targets {{Target.Key}}.")
            endif()
            if(NOT CMAKE_CXX_COMPILER_ID MATCHES "^(GNU|Clang)$")
                message(FATAL_ERROR "Linux requires GCC or Clang.")
            endif()
            """);
        WriteStandardMappings(cmake, plan);
    }

    public override void WriteLatestStandard(StringBuilder cmake, string name) =>
        cmake.AppendLine($"set_target_properties({name} PROPERTIES CXX_STANDARD ${{_az_latest}} CXX_STANDARD_REQUIRED ON)");

    public override ToolChainEnvironment ResolveEnvironment(CMakeFileApi.Reply reply, NativeBuildPlan plan)
    {
        if (reply.Generator != "Ninja" || reply.CompilerId is not ("GNU" or "Clang"))
        {
            throw new InvalidOperationException($"Unexpected Linux toolchain: {reply.CompilerId}, {reply.Generator}.");
        }
        var rules = (LinuxTargetRules)plan.TargetRules;
        string? sysroot = reply.Cache.GetValueOrDefault("CMAKE_SYSROOT");
        if (rules.Sysroot != null && sysroot != rules.Sysroot)
        {
            throw new InvalidOperationException($"CMake selected '{sysroot}' instead of sysroot '{rules.Sysroot}'.");
        }
        var standards = RequestedStandards(plan).ToDictionary(standard => standard, standard =>
        {
            string option = StandardMapping(reply, standard);
            if (reply.CompilerId == "Clang")
            {
                return ClangToolChain.ValidateStandardOption(option, standard);
            }
            if ((!option.StartsWith("-std=c++", StringComparison.Ordinal) &&
                 !option.StartsWith("-std=gnu++", StringComparison.Ordinal)) || option.Any(char.IsWhiteSpace))
            {
                throw new InvalidOperationException($"Invalid GCC mode '{option}' for {standard}.");
            }
            return option;
        });
        return new LinuxToolChainEnvironment(reply.CompilerId, reply.CompilerPath, reply.CompilerVersion, reply.Generator,
            reply.Cache.GetValueOrDefault("CMAKE_LINKER"), sysroot, standards.AsReadOnly());
    }
}
