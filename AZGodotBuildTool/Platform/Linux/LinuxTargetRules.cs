namespace AZGodotBuildTool;

internal sealed class LinuxTargetRules(BuildTarget target) : TargetRules(target)
{
    // Compiler and sysroot selection belong to the common request and CMake toolchain file.
}
