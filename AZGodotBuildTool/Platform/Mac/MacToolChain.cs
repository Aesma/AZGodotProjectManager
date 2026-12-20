using System.Text;

namespace AZGodotBuildTool;

internal sealed class MacToolChain(BuildTarget target) : CMakeToolChain(target)
{
    public override IReadOnlyList<string> ConfigureArguments(TargetRules rules)
    {
        var mac = (MacTargetRules)rules;
        var args = new List<string> { "-G", "Ninja" };
        if ((mac.SdkPath ?? Environment.GetEnvironmentVariable("SDKROOT")) is { Length: > 0 } sdk)
        {
            args.Add($"-DCMAKE_OSX_SYSROOT={sdk}");
        }
        if (mac.DeploymentTarget is { } version)
        {
            args.Add($"-DCMAKE_OSX_DEPLOYMENT_TARGET={version}");
        }
        return args;
    }

    public override void WritePlatformSettings(StringBuilder cmake, TargetRules rules)
    {
        cmake.AppendLine($"set(CMAKE_OSX_ARCHITECTURES {Target.Architecture})");
        cmake.AppendLine("set(CMAKE_EXPORT_COMPILE_COMMANDS ON)");
    }

    public override void WriteToolChainSettings(StringBuilder cmake, NativeBuildPlan plan)
    {
        cmake.AppendLine("""
            if(NOT (CMAKE_SYSTEM_NAME STREQUAL "Darwin" AND CMAKE_CXX_COMPILER_ID STREQUAL "AppleClang"))
                message(FATAL_ERROR "macOS requires Apple Clang.")
            endif()
            set(AZ_MAC_SDK "${CMAKE_OSX_SYSROOT}" CACHE INTERNAL "")
            set(AZ_MAC_DEPLOYMENT_TARGET "${CMAKE_OSX_DEPLOYMENT_TARGET}" CACHE INTERNAL "")
            """);
        WriteStandardMappings(cmake, plan);
    }

    public override void WriteLatestStandard(StringBuilder cmake, string name) =>
        cmake.AppendLine($"set_target_properties({name} PROPERTIES CXX_STANDARD ${{_az_latest}} CXX_STANDARD_REQUIRED ON)");

    public override ToolChainEnvironment ResolveEnvironment(CMakeFileApi.Reply reply, NativeBuildPlan plan)
    {
        if (reply.Generator != "Ninja" || reply.CompilerId != "AppleClang")
        {
            throw new InvalidOperationException($"Unexpected macOS toolchain: {reply.CompilerId}, {reply.Generator}.");
        }
        var mac = (MacTargetRules)plan.TargetRules;
        string? sdk = reply.Cache.GetValueOrDefault("AZ_MAC_SDK");
        string? deployment = reply.Cache.GetValueOrDefault("AZ_MAC_DEPLOYMENT_TARGET");
        if ((mac.SdkPath != null && sdk != mac.SdkPath) ||
            (mac.DeploymentTarget != null && deployment != mac.DeploymentTarget))
        {
            throw new InvalidOperationException($"Selected macOS SDK '{sdk}' and deployment target '{deployment}' conflict with the target rules.");
        }
        var standards = RequestedStandards(plan).ToDictionary(standard => standard,
            standard => ClangToolChain.ValidateStandardOption(StandardMapping(reply, standard), standard));
        return new MacToolChainEnvironment(reply.CompilerId, reply.CompilerPath, reply.CompilerVersion, reply.Generator,
            reply.Cache.GetValueOrDefault("CMAKE_LINKER"), sdk, deployment, standards.AsReadOnly());
    }
}
