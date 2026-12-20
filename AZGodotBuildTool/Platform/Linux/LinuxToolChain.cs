using System.Text;

namespace AZGodotBuildTool;

internal sealed class LinuxToolChain(BuildTarget target) : CMakeToolChain(target)
{
    protected override string CompilerDriver(string requested) => PosixCompileOptions.Driver(requested);
    public override string SystemName => "Linux";

    public override void WriteToolChainSettings(StringBuilder cmake, TargetRules rules) =>
        cmake.AppendLine("""
            foreach(_az_phase IN ITEMS COMPILE LINK)
                if(DEFINED CMAKE_SYSROOT_${_az_phase})
                    set(AZ_LINUX_${_az_phase}_SYSROOT "${CMAKE_SYSROOT_${_az_phase}}" CACHE INTERNAL "")
                else()
                    set(AZ_LINUX_${_az_phase}_SYSROOT "${CMAKE_SYSROOT}" CACHE INTERNAL "")
                endif()
            endforeach()
            """);

    public override ToolChainEnvironment ResolveEnvironment(CMakeFileApi.Reply reply, NativeBuildPlan plan) =>
        new LinuxToolChainEnvironment(reply.GetSettings(plan),
            reply.Cache.GetValueOrDefault("AZ_LINUX_COMPILE_SYSROOT"),
            reply.Cache.GetValueOrDefault("AZ_LINUX_LINK_SYSROOT"));
}
