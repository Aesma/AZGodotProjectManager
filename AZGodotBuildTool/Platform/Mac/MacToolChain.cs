using System.Text;

namespace AZGodotBuildTool;

internal sealed class MacToolChain(BuildTarget target) : CMakeToolChain(target)
{
    protected override string CompilerDriver(string requested) => PosixCompileOptions.Driver(requested);
    public override string SystemName => "Darwin";

    public override IEnumerable<string> PlatformArguments(TargetRules rules, CMakeCapabilities.Generator? generator)
    {
        foreach (string argument in base.PlatformArguments(rules, generator))
        {
            yield return argument;
        }
        var mac = (MacTargetRules)rules;
        if (mac.SdkPath is { } sdk)
        {
            yield return $"-DCMAKE_OSX_SYSROOT={sdk}";
        }
        if (mac.DeploymentTarget is { } version)
        {
            yield return $"-DCMAKE_OSX_DEPLOYMENT_TARGET={version}";
        }
    }

    public override void WritePlatformSettings(StringBuilder cmake, TargetRules rules)
    {
        if (rules.Request.ExplicitArchitecture)
        {
            cmake.AppendLine($"set(CMAKE_OSX_ARCHITECTURES {Quote(Target.Architecture.Name)} CACHE STRING \"Target architecture\")");
        }
    }

    public override void WriteToolChainSettings(StringBuilder cmake, TargetRules rules) =>
        cmake.AppendLine("""
            if(CMAKE_OSX_ARCHITECTURES MATCHES ";")
                message(FATAL_ERROR "Expected a single macOS architecture, got ${CMAKE_OSX_ARCHITECTURES}.")
            endif()
            set(AZ_MAC_SDK "${CMAKE_OSX_SYSROOT}" CACHE INTERNAL "")
            set(AZ_MAC_DEPLOYMENT_TARGET "${CMAKE_OSX_DEPLOYMENT_TARGET}" CACHE INTERNAL "")
            set(AZ_MAC_ARCHITECTURES "${CMAKE_OSX_ARCHITECTURES}" CACHE INTERNAL "")
            """);

    public override ToolChainEnvironment ResolveEnvironment(CMakeFileApi.Reply reply, NativeBuildPlan plan)
    {
        var mac = (MacTargetRules)plan.TargetRules;
        string? sdk = reply.Cache.GetValueOrDefault("AZ_MAC_SDK");
        string? deployment = reply.Cache.GetValueOrDefault("AZ_MAC_DEPLOYMENT_TARGET");
        // CMake can expand a cached SDK name (e.g. macosx) to its absolute path.
        if ((mac.SdkPath != null && sdk != mac.SdkPath && reply.Cache.GetValueOrDefault("CMAKE_OSX_SYSROOT") != mac.SdkPath) ||
            (mac.DeploymentTarget != null && deployment != mac.DeploymentTarget))
        {
            throw new InvalidOperationException($"Selected macOS SDK '{sdk}' and deployment target '{deployment}' conflict with the target rules.");
        }
        var architectures = reply.Cache.GetValueOrDefault("AZ_MAC_ARCHITECTURES", "")
            .Split(';', StringSplitOptions.RemoveEmptyEntries);
        return new MacToolChainEnvironment(reply.GetSettings(plan), sdk, deployment, architectures);
    }
}
