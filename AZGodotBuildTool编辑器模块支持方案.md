# AZGodotBuildTool 编辑器模块支持方案

**状态　待实施**　·　归档日期 2026-12-26　·　代码基线 `28fca78`

**Game Debug 和 Game Release 的构建计划都只包含 Runtime 模块。** Editor 模块的 C++ 源文件、生成的注册代码、链接输入、专属依赖和专属资源均不得进入游戏交付物。验收覆盖 PCK、游戏动态库及其随包文件。

本文记录拟议设计。文中的新接口、命令和目录属于实施目标。当前工具的使用方式见[中文 README](README.zh-CN.md)。

| 阶段 | 需要回答的问题 | 验收依据 |
| --- | --- | --- |
| 构建 | 游戏二进制中是否包含编辑器代码？ | 模块集合、编译单元、生成代码、链接输入 |
| 部署 | Godot 当前能否找到过期的编辑器扩展？ | 生效的 `.gdextension`、依赖映射、已部署文件 |
| 导出 | 最终交付目录是否混入编辑器文件？ | PCK 文件表、扩展列表、外置库及依赖、成品启动结果 |

## 1. 现状与设计范围

当前 [BuildTarget](AZGodotBuildTool/Configuration/BuildTarget.cs) 仅区分平台、架构和 Debug / Release 配置。[NativeBuildPlan](AZGodotBuildTool/Build/NativeBuildPlan.cs) 从所属库的每个模块出发计算依赖闭包，再按依赖关系合并部署。[RegistrationGenerator](AZGodotBuildTool/Godot/RegistrationGenerator.cs) 扫描所有已发现模块，在 SCENE 阶段注册类型。

Godot 编辑器本身也带有 `debug` 特性。以 `Debug` 或 `DEBUG_ENABLED` 作为编辑器开关会同时影响 Debug 游戏。Godot 的 `editor` 表示编辑器版本的可执行文件，从编辑器按 F5 启动游戏也可能具有此特性。`editor_hint` 用于区分当前是否处于编辑器环境。详见 [Godot Feature Tags](https://docs.godotengine.org/en/stable/tutorials/export/feature_tags.html)。

本方案保留现有 CMake 后端、模块目录约定、自动注册、独立插件包以及跨 addon 合并机制。BuildTool 增加目标选择和受控导出，ProjectManager 界面暂不调整。验证使用原有 [NativeDemo](examples/NativeDemo/) 工程，不复制工程、不单独搭建测试环境。

## 2. 模块声明与依赖约束

### 2.1 模块类型

[ModuleRules.cs](AZGodotBuildTool/Configuration/ModuleRules.cs) 新增 `ModuleType`。现有规则默认使用 `Runtime`，没有 `.Build.cs` 的模块同样按 Runtime 处理。

```csharp
public enum ModuleType
{
    Runtime,
    Editor
}

// ModuleRules 中的默认属性
public virtual ModuleType Type => ModuleType.Runtime;
```

项目模块与 addon 都沿用 `Source/<Module>/` 目录结构。模块名是否以 `Editor` 结尾不参与判断。以下为两个独立的 `.Build.cs` 文件示例。

```csharp
// Source/Gameplay/Gameplay.Build.cs
public class Gameplay : ModuleRules
{
    public override void Configure()
    {
        PrivateDependencies.Add("GameData");
    }
}
```

```csharp
// Source/GameplayEditor/GameplayEditor.Build.cs
public class GameplayEditor : ModuleRules
{
    public override ModuleType Type => ModuleType.Editor;

    public override void Configure()
    {
        PrivateDependencies.Add("Gameplay");
        PrivateDependencies.Add("GameData");
    }
}
```

`Type` 是模块的固定声明，须在 `Configure()` 之前可读。BuildTool 仍需加载规则程序集来识别模块类型。Game 构建跳过 Editor 模块的 `Configure()`，因此编辑器专属 SDK 检查、头文件路径和库配置应放在该方法中。

### 2.2 依赖方向

| 依赖方 | 依赖 Runtime | 依赖 Editor |
| --- | --- | --- |
| Runtime | 允许 | 禁止 |
| Editor | 允许 | 允许 |

公有依赖、私有依赖、跨 addon 依赖和间接依赖均遵循此规则。在 Editor 目标下也检查 Runtime 的依赖方向。沿依赖链发现违规边时，指出规则文件、模块类型和依赖路径，保留原有未知模块与循环依赖诊断。

例如 `Gameplay → GameData → GameplayEditor` 中，若 `GameData` 属于 Runtime，则构建应报告 `GameData (Runtime) → GameplayEditor (Editor)`，不能静默忽略该依赖。Runtime 类型也不得继承 Editor 模块声明的类型。

## 3. 构建目标与使用方式

新增 `TargetType.Game` 和 `TargetType.Editor`。`--target` 选择模块集合，`--config` 选择编译配置。平台、架构和工具链参数沿用现有含义。

| 目标 | 配置 | 参与构建的模块 | `GODOTCPP_TARGET` | `AZ_WITH_EDITOR` |
| --- | --- | --- | --- | --- |
| Editor | Debug | Runtime、Editor | `editor` | 1 |
| Editor | Release | Runtime、Editor | `editor` | 1 |
| Game | Debug | Runtime | `template_debug` | 0 |
| Game | Release | Runtime | `template_release` | 0 |

`generate`、`build`、`rebuild`、`clean` 均支持 `--target`。省略目标时默认 Game，省略配置时默认 Debug。现有 `AZGodotBuildTool build` 等价于 `build --target game --config debug`。

```shell
AZGodotBuildTool generate --target editor --ide vscode
AZGodotBuildTool build --target editor --config debug
AZGodotBuildTool build --target game --config debug
AZGodotBuildTool build --target game --config release
AZGodotBuildTool clean --target editor --config debug
```

`AZ_WITH_EDITOR` 可用于 Runtime 模块内部少量条件代码。Editor 模块由构建计划整体筛除。现有注册扫描器不支持条件声明的 `GDCLASS`，编辑器专属类型应放入独立的 Editor 模块。

## 4. 按目标生成构建计划

### 4.1 过滤顺序

1. **发现模块。** 保留完整的库、模块及路径索引，用于重名检查、识别源码插件和依赖诊断。不同目标共用的发现结果保持不变。
2. **读取类型。** `ModuleRulesLoader` 在执行规则配置前读取 `Type`。Game 选取 Runtime 模块，Editor 选取全部模块。
3. **配置并校验。** 只执行当前有效模块的 `Configure()`。使用完整索引区分“模块不存在”和“引用了禁止依赖的 Editor 模块”。
4. **重建依赖图。** 只用有效模块建立依赖边，检查循环，计算每个独立库的依赖闭包和当前项目的部署分组。库中没有有效模块时跳过该库。
5. **生成编译和链接环境。** 从当前产物的有效模块收集头文件路径、宏、私有库、系统库和 `RuntimeDependencies`。单独检查 Editor 专属路径或库被 Runtime 规则直接引入的情况。
6. **生成注册代码和 CMake 工程。** 注册扫描、CMake 对象库、最终共享库和 IDE 编译数据库统一使用本次计划的模块集合。

Game 目标下，`NativeProduct.Modules`、`StandaloneProducts`、`Deployment`、编译环境和链接环境均不得包含 Editor 模块或其专属输入。若整个工程只有 Editor 模块，Game 允许得到空计划，跳过原生编译和链接，仍需清理失效的受管部署并验证其余预编译插件。

### 4.2 跨 addon 示例

假设项目的 `Gameplay` 与 addon 的 `MapRuntime` 互不依赖，只有 `MapEditor` 同时依赖两者。

```text
MapEditor (Editor)
├── Gameplay (Runtime)
└── MapRuntime (Runtime)
```

| 目标 | 当前项目部署结果 |
| --- | --- |
| Editor | 三个模块因依赖关系合并，由项目动态库承载，每个类型只注册一次 |
| Game Debug | 项目库含 Gameplay，addon 库含 MapRuntime |
| Game Release | 与 Game Debug 的模块集合一致，使用 Release 配置重新构建 |

Game 先排除 `MapEditor`，再计算分组。这样编辑器建立的依赖关系不会影响游戏库的合并。独立插件包也按当前目标计算，纯 Editor addon 在 Game 下不生成独立包、动态库或扩展清单。

## 5. 类型注册与编辑器插件

[RegistrationGenerator](AZGodotBuildTool/Godot/RegistrationGenerator.cs) 只扫描当前构建计划中的模块，按产物生成注册入口，继续保证基类先于派生类注册。

| 模块类型 | 初始化阶段 | Editor 构建 | Game 构建 |
| --- | --- | --- | --- |
| Runtime | `MODULE_INITIALIZATION_LEVEL_SCENE` | 生成注册代码 | 生成注册代码 |
| Editor | `MODULE_INITIALIZATION_LEVEL_EDITOR` | 生成注册代码 | 不扫描、不生成、不引用 |

Editor 构建的入口示意如下。Game 入口只生成 SCENE 分支，同时排除 Editor 类型的头文件引用、函数声明和注册调用。

```cpp
static void initialize(godot::ModuleInitializationLevel level)
{
    if (level == godot::MODULE_INITIALIZATION_LEVEL_SCENE)
    {
        az_register_GameData();
        az_register_Gameplay();
    }

    if (level == godot::MODULE_INITIALIZATION_LEVEL_EDITOR)
    {
        az_register_GameplayEditor();
    }
}
```

普通编辑器工具类只注册类型。需要自动启用的 `EditorPlugin` 子类建议在模块规则中显式声明，由生成器在 EDITOR 阶段完成类型注册后调用 `godot::EditorPlugins::add_by_type<T>()`。插件启用逻辑限于实际编辑器环境，验收时分别检查编辑器启动和 F5 运行。

## 6. 构建产物与 IDE 隔离

在平台和架构之外，目录、缓存键以及清理记录均须区分目标和配置。以 Windows x86_64、Godot 4.7 为例，拟采用如下布局。

```text
.build/
├── native/4.7/windows-x86_64/
│   ├── Editor/
│   │   ├── Debug/
│   │   └── Release/
│   └── Game/
│       ├── Debug/
│       └── Release/
├── cmake/
├── generated/
├── stage/
├── deployed/
└── ide/
```

| 对象 | 隔离要求 |
| --- | --- |
| CMake 工程、缓存、编译对象 | 构建目录、配置指纹、工具链选择记录均带目标，避免复用其他目标的 godot-cpp 和对象文件 |
| 生成代码 | `classes.cpp`、`register_types.cpp` 按目标和配置存放 |
| 独立包和运行时依赖 | `stage` 按目标存放，隔离同名 DLL，保留 Runtime 所需的共享依赖 |
| IDE | Visual Studio、VS Code 使用当前目标的有效模块和编译数据库，生成的构建、重建与清理命令保留目标参数 |
| 部署记录与清理 | `clean` 只处理指定目标和配置拥有的文件。清理非活动目标时，保留当前活动部署 |

动态库文件名示例为 `NativeDemo.windows.editor.debug.x86_64.dll`、`NativeDemo.windows.debug.x86_64.dll` 和 `NativeDemo.windows.release.x86_64.dll`。文件名用于识别产物，导出校验还需要核对其实际来源和内容。

## 7. 项目部署与目标切换

### 7.1 独立保存产物，互斥激活部署

现有 [ExtensionManifest](AZGodotBuildTool/Godot/ExtensionManifest.cs) 为每份清单保存一组源模块。当分组发生变化时，工具可能重置映射或撤销旧宿主。Editor 和 Game 的分组可能不同，直接向同一份清单追加所有目标容易造成重复加载或残留引用。

两种目标的产物均保留在各自的 `.build` 目录。项目中由 BuildTool 管理、可被 Godot 发现的扩展，每次只激活一种部署模式。

| 当前模式 | `[libraries]` 映射示例 | `[dependencies]` 与生效范围 |
| --- | --- | --- |
| Editor | `windows.editor.x86_64` | 使用当前选中的 Editor 配置及其依赖。可包含纯 Editor addon |
| Game | `windows.debug.x86_64`、`windows.release.x86_64` | 只引用 Runtime 产物及其依赖。分组兼容时保留两种游戏配置 |

`[libraries]` 和 `[dependencies]` 分别按当前计划生成。切换目标时同步处理二者，防止主库已经切换而旧依赖仍在清单中。

### 7.2 切换与清理规则

1. 构建成功后，根据新计划和原有受管记录计算需要安装、更新及撤销的文件。切换前检查文件归属、输入完整性与同名冲突。
2. 切换至 Game 时，撤销旧 Editor 映射、纯 Editor 清单、已退出部署的宿主以及失去引用的 Editor 专属依赖。保留隔离的 Editor 构建缓存。
3. 仅处理能够确认归属的 BuildTool 生成文件。用户自建清单和第三方文件不得擅自覆盖或删除。若冲突影响安全部署，报告具体路径并停止。
4. 使用现有 [DeploymentFiles](AZGodotBuildTool/Godot/DeploymentFiles.cs) 的部署机制更新活动文件。部署失败时不得继续导出，也不得留下混合目标的活动清单。
5. 预编译插件检查保留完整的源码库索引，避免将已过滤的纯 Editor 源码插件误判为缺少游戏动态库的预编译插件。真正缺失的 Runtime 依赖仍应报错。

## 8. Debug 和 Release 游戏导出

### 8.1 拟新增的受控导出入口

`build` 负责原生构建和部署，`export` 进一步调用 Godot 执行游戏导出。以下命令中的预设名仅为示例，使用时应与工程 `export_presets.cfg` 中的预设名一致。

```shell
AZGodotBuildTool export --config debug --preset "Windows Desktop"
AZGodotBuildTool export --config release --preset "Windows Desktop"
```

`export` 强制选择 Game 目标，按配置调用 Godot 的 `--export-debug` 或 `--export-release`。Godot 导出仍需对应平台的预设和匹配的导出模板。详见 [Godot 导出项目文档](https://docs.godotengine.org/en/stable/tutorials/export/exporting_projects.html)。

### 8.2 导出前后检查

| 步骤 | 行为及失败条件 |
| --- | --- |
| 1. 构建 | 记录当前活动部署。生成所选 Game 配置的产物及允许随包分发的库、依赖清单。发现 Editor 模块、对象文件或专属链接输入时终止 |
| 2. 激活 | 切换到 Game 部署，重新核对生效的扩展清单、库路径与依赖路径。确认旧 Editor 宿主不再生效 |
| 3. 预检 | 检查预设、自定义特性、包含与排除规则、历史输出。拒绝会引入 Editor 产物的设置或残留文件。检查纯 Editor addon、编辑器专属源码及已声明的专属资源是否已排除 |
| 4. 导出 | 在原项目中让 Godot 刷新扩展发现结果，按目标配置执行导出。Debug、Release 使用不同输出目录。Godot 报错时停止并保留诊断 |
| 5. 检查 PCK | 核对资源文件表、`.gdextension` 和 `extension_list.cfg`。不得包含纯 Editor 扩展、Editor 专属资源、旧宿主或 Editor 库及依赖映射 |
| 6. 检查外置文件 | 核对动态库及随包依赖与本次 Game 计划一致，验证库的实际内容，防止旧 Editor 文件改名或残留。发现异常或缺少必要检查结果时不得报告验证通过 |
| 7. 恢复 | 若导出前处于 Editor 模式，使用原有隔离产物恢复此前的活动部署。导出失败时也要处理恢复，单独报告恢复失败，避免掩盖导出错误 |

保留手动导出方式。手动导出前应先构建并激活相应 Game 配置。绕过 `export` 时不会自动执行以上完整的出包检查。

### 8.3 保证边界

- 只排除编辑器专属依赖。Runtime 也需要的共享库随游戏保留，文件来源以 Game 计划为准。
- 模块类型能够确定受管原生代码的归属。放在源码目录外的编辑器专属资源需要明确声明或配置导出排除规则。不能仅凭资源文件名推断用途。
- 对没有源码的第三方预编译库，可以核对其声明、映射和分发文件，无法仅凭文件名证明二进制内部不含编辑器逻辑。
- F5 运行、类未注册或游戏能够启动，只能说明部分运行行为。确认代码没有进入交付物还需要编译、链接和实际包体检查。

## 9. 拟修改文件与职责

下表记录后续实施范围。路径相对于 [AZGodotBuildTool/](AZGodotBuildTool/)。新增文件以“新增”标注，其他文件链接指向归档时的源码。实施前按阶段确认实际改动范围。

| 文件 | 计划变化 |
| --- | --- |
| [Configuration/ModuleRules.cs](AZGodotBuildTool/Configuration/ModuleRules.cs) | 定义 `ModuleType` 和默认模块类型 |
| [Configuration/BuildTarget.cs](AZGodotBuildTool/Configuration/BuildTarget.cs) | 定义 `TargetType`，区分目标身份、特性及产物命名 |
| [Configuration/TargetRules.cs](AZGodotBuildTool/Configuration/TargetRules.cs) | 按目标与配置选择 godot-cpp 目标 |
| [Configuration/ModuleRulesLoader.cs](AZGodotBuildTool/Configuration/ModuleRulesLoader.cs) | 读取模块类型，按目标执行规则配置 |
| [CommandLine/BuildToolOptions.cs](AZGodotBuildTool/CommandLine/BuildToolOptions.cs) | 解析目标、导出配置及预设 |
| [Program.cs](AZGodotBuildTool/Program.cs) | 接入命令、帮助和参数校验 |
| [NativeBuilder.cs](AZGodotBuildTool/NativeBuilder.cs) | 调度目标计划、有效模块、空计划与部署切换 |
| [Build/NativeBuildPlan.cs](AZGodotBuildTool/Build/NativeBuildPlan.cs) | 过滤模块、验证依赖、重建闭包及分组，提供目标编译宏 |
| [Build/NativeProduct.cs](AZGodotBuildTool/Build/NativeProduct.cs) | 限定链接输入与运行时依赖来源 |
| [Godot/RegistrationGenerator.cs](AZGodotBuildTool/Godot/RegistrationGenerator.cs) | 只扫描有效模块，按 SCENE 和 EDITOR 阶段生成注册入口 |
| [Godot/GodotPlatform.cs](AZGodotBuildTool/Godot/GodotPlatform.cs) | 区分编辑器和导出模板的目标特性 |
| [Godot/ExtensionManifest.cs](AZGodotBuildTool/Godot/ExtensionManifest.cs) | 处理清单归属、部署模式、映射及过期文件清理 |
| [Godot/DeploymentFiles.cs](AZGodotBuildTool/Godot/DeploymentFiles.cs) | 处理目标切换涉及的文件更新、冲突和失败恢复 |
| [Godot/PrebuiltAddonValidator.cs](AZGodotBuildTool/Godot/PrebuiltAddonValidator.cs) | 区分源码插件与预编译插件，校验目标库和依赖 |
| [Utilities/BuildPaths.cs](AZGodotBuildTool/Utilities/BuildPaths.cs) | 隔离生成、构建、暂存、部署记录与 IDE 目录 |
| [Platform/PlatformPath.cs](AZGodotBuildTool/Platform/PlatformPath.cs) | 区分目标路径和二进制目录 |
| [ToolChain/CMake/CMakeCache.cs](AZGodotBuildTool/ToolChain/CMake/CMakeCache.cs) | 将目标纳入缓存标识及工具链选择记录 |
| [ToolChain/CMake/CMakeProjectGenerator.cs](AZGodotBuildTool/ToolChain/CMake/CMakeProjectGenerator.cs) | 仅生成目标计划内的编译单元、对象库与链接项 |
| [Utilities/BuildToolCommand.cs](AZGodotBuildTool/Utilities/BuildToolCommand.cs) | IDE 调用 BuildTool 时传递目标参数 |
| [ProjectGenerators/IdeBuildSettings.cs](AZGodotBuildTool/ProjectGenerators/IdeBuildSettings.cs) | 从有效模块及独立库生成 IDE 的编译设置 |
| [ProjectGenerators/VisualStudio/VisualStudioProjectGenerator.cs](AZGodotBuildTool/ProjectGenerators/VisualStudio/VisualStudioProjectGenerator.cs) | 按目标生成解决方案中的工程和源文件列表 |
| [ProjectGenerators/VisualStudioCode/VisualStudioCodeCompilationDatabase.cs](AZGodotBuildTool/ProjectGenerators/VisualStudioCode/VisualStudioCodeCompilationDatabase.cs) | 仅发布当前目标的编译单元 |
| `Godot/GameExporter.cs`（新增） | 调用 Godot 导出，协调部署切换和恢复 |
| `Godot/ExportValidator.cs`（新增） | 检查导出预设、PCK、随包原生库及依赖 |

验证阶段拟在现有 [NativeDemo](examples/NativeDemo/) 中增加 Editor 示例模块，并为 [export_presets.cfg](examples/NativeDemo/export_presets.cfg) 配置独立的 Debug、Release 输出。上述代码、示例及配置均未随本文实施。

## 10. 分阶段实施与验收

### 第一阶段　构建计划和类型注册

- 保持已有 `.Build.cs` 不变，验证未声明类型的模块默认参与 Game 和 Editor 构建。
- 在 Editor 示例模块中声明专属类型及专属依赖。核对两种 Editor 配置的模块集合、编译宏和注册阶段。
- 分别生成 Game Debug 和 Game Release 的工程，检查 CMake 源文件、编译数据库、生成的 `classes.cpp`、`register_types.cpp` 及最终链接输入。两种配置中均不得出现 Editor 模块。
- 检查 Runtime 通过公有、私有或跨 addon 路径引用 Editor 时能否报告准确的违规依赖。检查 Editor 对 Runtime 的合法依赖。
- 在 Game 构建中验证缺少 Editor 专属第三方 SDK 不会触发该模块的配置和链接。

### 第二阶段　部署、缓存和 IDE

使用 NativeDemo 已有的 `Gameplay → GameData` 和 `DemoLabel → LabelStyle` 两组模块。让 Editor 示例模块同时依赖 `Gameplay` 和 `DemoLabel`，验证 Editor 合并、Game 分离，类型各自只注册一次。

按以下顺序执行，中间不手动清理。

```text
Editor Debug → Game Debug → Game Release → Editor Debug → Game Release
```

检查每次切换后的活动清单、动态库、运行时依赖、生成代码和 IDE 编译数据库。另测纯 Editor addon、Game 空计划、同名依赖冲突、分目标 clean / rebuild，以及部署失败后原有受管文件能否保持可用。

### 第三阶段　真实游戏包验收

使用与项目版本匹配的 Godot 导出模板，分别导出并启动两个独立成品。归档时 NativeDemo 的 `4.7.2.stable` 本地模板目录中只发现 Windows x86_64 Release 模板，Debug 验收还需匹配的 Debug 模板。下表为待执行项。

| 验收项 | Game Debug | Game Release |
| --- | --- | --- |
| Runtime 类型注册正常，游戏可启动 | 待验 | 待验 |
| 编译单元、注册代码和链接输入中没有 Editor 模块 | 待验 | 待验 |
| 游戏进程中不存在示例 Editor 类型 | 待验 | 待验 |
| 随包原生库与本次 Game 产物一致 | 待验 | 待验 |
| 无 Editor 动态库和专属依赖，共享 Runtime 依赖完整 | 待验 | 待验 |
| PCK 无 Editor 专属资源、扩展清单或失效的扩展列表项 | 待验 | 待验 |
| 无扩展加载失败、缺失依赖或重复注册错误 | 待验 | 待验 |
| 发现旧 Editor 文件或错误预设时能阻止发布 | 待验 | 待验 |
| 导出完成或失败后可恢复原先的 Editor 部署 | 待验 | 待验 |

**完成条件**　Game Debug 和 Game Release 各自通过编译、部署、实际导出与成品运行检查。任何一项缺少验证结果，都应保留待验状态。
