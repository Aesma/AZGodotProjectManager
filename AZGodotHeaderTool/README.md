# AZGodotHeaderTool

AZGodotHeaderTool 是构建时运行的 .NET 10 工具。它从 Clang 的预处理记录取得标记及原始参数，从语法树取得声明、类型和成员函数签名。每个输入头文件生成一个 `reflection.cpp` 和一个 `reflection.json`。CMake 按目标与配置隔离产物，跟踪传递包含的头文件和已启用的处理器。

## 在游戏或 addon 中使用

构建主机需要能够解析目标 C++ SDK 的 LLVM/libclang。将主机动态库放到系统的库搜索路径，或在启动项目管理器／命令行前指定其位置。Windows PowerShell 示例使用当前进程的环境变量。

```powershell
$env:AZREFLECT_LIBCLANG = 'C:\Program Files\LLVM\bin\libclang.dll'
dotnet build AZGodotBuildTool/AZGodotBuildTool.csproj
cd examples/NativeDemo
dotnet ../../AZGodotBuildTool/bin/Debug/net10.0/AZGodotBuildTool.dll build
```

在模块头文件中声明普通类或结构体。每个类型在 public 区域放一次 `GD_GENERATED_BODY()`。生成代码在类型自己的静态函数中取得成员指针，可以直接绑定 private 成员。普通值类型由生成的同名 Godot Resource 保存，需要能够默认构造。字段与方法参数使用 godot-cpp 可绑定的类型。

```cpp
#include <azreflect/markers.hpp>

GD_STRUCT()
struct DamageConfig {
    GD_GENERATED_BODY()
private:
    GD_PROPERTY(EditAnywhere)
    int maximum = 20;

    GD_FUNCTION()
    bool exceeds(int amount) const { return amount > maximum; }
};
```

已有 Godot 类使用 `#include <azreflect/binding.hpp>`，将 C++ 基类改为 `azreflect::Object<godot::Node>` 等适配基类。`GDCLASS` 的第二个参数仍写 Godot 父类。已有的 `_bind_methods()` 可继续注册手工绑定。已有自定义 `_validate_property()` 时，在其中调用适配基类的同名函数以应用反射标记。游戏与 addon 的普通构建都会自动注册反射类型。[节点示例](../examples/NativeDemo/Source/Gameplay/Public/DemoGameNode.hpp)

| GD_PROPERTY 选项 | 源场景 Inspector | 场景实例 Inspector | 随场景或资源保存 |
| --- | --- | --- | --- |
| 空 | 隐藏 | 隐藏 | 是 |
| EditDefaultsOnly | 可编辑 | 只读 | 是 |
| EditAnywhere | 可编辑 | 可编辑 | 是 |
| VisibleDefaultsOnly | 只读 | 隐藏 | 是 |
| VisibleAnywhere | 只读 | 只读 | 是 |

`Transient` 可单独使用，也可与表中任何模式组合，关闭保存。以上所有写法都保留脚本 getter/setter。GDScript 可以使用 `node.damage = 42`。C# 可以使用 `node.Set("damage", 42)` 和 `node.Get("damage").AsInt32()`。普通结构可用 `ClassDB.instantiate("DamageConfig")` 或 C# 的 `ClassDB.Instantiate("DamageConfig")` 实例化。

## 外部处理器

模块在自己的 `Build.cs` 中声明扩展头文件目录、主机处理器动态库和影响条件编译的宏。相对路径从模块根目录解析。库文件应匹配运行生成器的主机架构。

```csharp
public override void Configure()
{
    PrivateIncludePaths.Add("Combat/include");
    ReflectionProcessors.Add("Combat/host/combat.dll");
    ReflectionProcessors.Add("Network/host/network.dll");
    PrivateDefinitions.Add("WITH_COMBAT=1");
}
```

处理器导出 `azreflect_process`。输入包含声明种类、全名、类型、声明前的宏及参数原文。用 `result->reflect` 纳入自定义标记的声明，用 `result->metadata` 写入键值。例如，单独的 `COMBAT_STAT(Min = 0)` 可生成普通读写属性，而 `GD_PROPERTY(EditAnywhere, Replicated)` 可由另一个处理器补充元数据。生成器将每个声明注册一次。元数据可从 JSON 或当前扩展内的 `azreflect::find_metadata("类型全名::成员", "键")` 读取。[C ABI](include/azreflect/plugin.h) · [战斗处理器](tests/combat.cpp) · [网络处理器](tests/network.cpp)

## 单独接入 CMake

将 `AZREFLECT_SDK` 指向工具的构建或发布目录。在已有 GDExtension 目标上使用下列调用，`gameplay` 应已链接 `godot::cpp`。每个头文件使用独立的入口名。

```cmake
include("${AZREFLECT_SDK}/cmake/AZGodotHeaderTool.cmake")
azreflect_generate(gameplay HEADER weapon.hpp ENTRY register_weapon
    INCLUDES "${COMBAT_INCLUDE}" PLUGIN_PATHS "${COMBAT_PROCESSOR}")
```

在扩展的 SCENE 初始化函数中声明并调用 `void register_weapon()`。已有 `GDCLASS` 原生类先由扩展注册，生成入口随后绑定它们的成员。普通类和结构体的 Resource 由生成入口注册。独立 CMake 也支持 `PLUGINS combat network` 引用本次构建的处理器目标。使用拆分安装的 LLVM 时，`AZREFLECT_CLANG_ARGS_FILE` 可提供额外的解析器参数，每行一个，例如与该 libclang 匹配的 `-resource-dir=...`。

将 BuildTool 生成的 CMake 工程移到其他主机构建时，可在新主机配置 CMake 时通过 `-DAZREFLECT_SDK=<工具发布目录>` 选择当地安装的生成器和头文件。

## 验证

`tests/CMakeLists.txt` 构建两个独立处理器和使用它们的 GDExtension。配置时设置 `AZREFLECT_TOOL` 为生成器 DLL，设置 `AZREFLECT_GODOT_CPP` 为 godot-cpp 源码目录。分别构建 Debug 和 Release，然后运行 `ctest --test-dir <构建目录> -C Debug` 或 `-C Release`，可核对处理器合并、配置分支和编译器分支。构建 NativeDemo 后，用 Godot 的 `--headless --path examples/NativeDemo --script <check_properties.gd 的绝对路径>` 可验证脚本读写和场景存盘重载。[运行时测试](tests/check_properties.gd)

要复测 Inspector，将 `tests/az_reflect_check` 放入 NativeDemo 测试副本的 `addons/` 并启用该插件。用 `--headless --editor -- --azreflect-check` 启动编辑器后，插件会依次打开源场景和包含其实例的关卡，核对五种 Inspector 模式并返回测试退出码。
