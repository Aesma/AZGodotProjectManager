# AZGodotProjectManager 架构重构方案

**状态　待实施**　·　归档日期 2026-12-21　·　源码基线 `c41fcab`

ProjectManager 负责项目管理、用户交互和任务调度。BuildTool 负责决定开发工程格式、选择工具链、生成工程和构建原生扩展。两者通过命令行、项目配置、进程输出和退出码协作。

**优先解决 IDE 默认值重复的问题。** 用户没有指定工程格式时，管理器只发送 `generate`。BuildTool 已能根据目标选择默认格式。这个改动可以独立于其余重构交付，不需要修改 BuildTool。

本文记录设计与验收方法。基线代码仍保留原有行为。文中的目标文件、接口和检查项均待实施，归档本身不包含代码变更。

| 阅读目的 | 位置 |
| --- | --- |
| 理解默认工程格式由谁决定 | 第 1 节 |
| 查找现有代码的去向和目标目录 | 第 2–3 节 |
| 理解项目记录、运行状态和配置归属 | 第 4 节 |
| 跟踪创建、导入、首次构建及失败重试 | 第 5–6 节 |
| 核对环境设置、进程和发布兼容性 | 第 7 节 |
| 安排分阶段实施和回归验证 | 第 8–9 节 |
| 区分本期范围和后续扩展 | 第 10 节 |

## 1. 默认工程格式交给 BuildTool

### 1.1 现有调用为什么要调整

[main.gd 的 _next_build()](AZGodotProjectManager/main.gd#L585) 在准备好项目后，根据管理器运行的操作系统组装工程生成命令。

```gdscript
var ide := "vs" if OS.get_name() == "Windows" else "cmake"
for args in [PackedStringArray(["generate", "--ide", ide]), PackedStringArray(["build"])]:
```

这里的 `--ide` 会被 BuildTool 视为用户显式指定的格式。即使 BuildTool 将来为某个平台调整默认值，从管理器发起的构建仍会沿用旧规则。把这段判断挪进另一个 GDScript 文件也会保留这个问题。

BuildTool 已有完整的默认值选择路径。

1. [BuildToolOptions.GetTarget()](AZGodotBuildTool/CommandLine/BuildToolOptions.cs#L103) 在未指定目标时使用当前宿主平台和该平台的[默认架构](AZGodotBuildTool/Platform/BuildPlatform.cs#L12)。
2. [BuildTarget.IsNative](AZGodotBuildTool/Configuration/BuildTarget.cs#L8) 同时比较平台与架构。
3. [BuildToolOptions.ResolveFormats()](AZGodotBuildTool/CommandLine/BuildToolOptions.cs#L115) 优先解析显式请求的格式。没有指定格式时，本机目标读取 `BuildHostPlatform.Current.DefaultProjectFileFormat`，其他目标使用工具链的后端格式。

| 当前本机目标 | 旧版管理器传参 | 省略格式后由 BuildTool 选择 | 默认值定义 |
| --- | --- | --- | --- |
| Windows | `generate --ide vs` | Visual Studio | [WindowsHostPlatform](AZGodotBuildTool/Platform/Windows/WindowsHostPlatform.cs#L8) |
| Linux | `generate --ide cmake` | CMake | [LinuxHostPlatform](AZGodotBuildTool/Platform/Linux/LinuxHostPlatform.cs#L6) |
| macOS | `generate --ide cmake` | CMake | [MacHostPlatform](AZGodotBuildTool/Platform/Mac/MacHostPlatform.cs#L6) |

表中记录的是基线源码上的决策结果。当前默认值由宿主实现定义，不会根据已安装的 IDE 自动探测。管理器无需保存这张映射表。

### 1.2 目标调用约定

首次启用 C++ 时，以目标项目根目录作为子进程工作目录，依次执行以下命令。示例中的 DLL 代表实际解析出的完整路径。

```text
dotnet AZGodotBuildTool.dll generate
dotnet AZGodotBuildTool.dll build
```

- 默认生成请求只包含 `generate`，省略整个 `--ide` 参数对。空字符串、`auto` 和 `default` 都不作为格式名传入。
- 生成成功后才执行 `build`。继续省略平台、架构、配置和工具链参数，沿用 CLI 的本机 Debug 默认行为。
- `--ide` 表示要导出的开发工程格式，`--generator` 控制 CMake 生成器。选择 Visual Studio 工程格式不应额外指定编译器或 CMake 生成器。
- 管理器仍可按操作系统处理子进程工作目录、路径比较、文件选择器和窗口缩放。这些属于宿主操作细节。工程格式的默认值只在 BuildTool 维护。

### 1.3 预留显式选择的能力

`BuildToolClient` 接受可选的工程格式列表。下面给出参数转换规则，其中后两行用于说明接口能力，本期界面只走第一行。

| 调用意图 | 发送给 BuildTool 的参数 |
| --- | --- |
| 沿用工具默认值 | `generate` |
| 显式请求一种工程 | `generate --ide vscode` |
| 显式请求多种工程 | `generate --ide vs --ide vscode` |

未来引入偏好设置时，优先采用本次操作显式指定的值，其次采用用户保存的偏好，两者均为空时省略参数。用户明确选择“使用构建工具默认设置”时，清除本次有效格式列表。格式别名、去重和平台支持检查由 BuildTool 处理。对于不支持的组合，保留 CLI 诊断，避免静默切换工程格式。

## 2. 现有职责与迁移归属

当前 [Main.tscn](AZGodotProjectManager/Main.tscn#L5) 只有一个挂载 `main.gd` 的 `Control` 根节点。项目列表、开发环境、构建队列和日志都在主脚本中汇合。重构按数据归属和调用方向拆分，保留现有 Godot 工程、GDScript 和动态创建控件的方式。

| 基线入口 | 当前职责 | 目标归属 |
| --- | --- | --- |
| [main.gd · _ready](AZGodotProjectManager/main.gd#L42)、[_save](AZGodotProjectManager/main.gd#L274) | 读取设置、恢复项目和环境、保存配置 | `main.gd` 组装对象，`SettingsManager` 读写配置，`ProjectCatalog` 恢复项目记录 |
| [main.gd · _build_ui](AZGodotProjectManager/main.gd#L98)、[refresh](AZGodotProjectManager/main.gd#L332) | 创建控件、筛选、排序、读取元数据和刷新列表 | `MainWindow`、`ProjectList` 负责展示，`ProjectCatalog` 提供数据 |
| [main.gd · state_of](AZGodotProjectManager/main.gd#L315) | 把项目特征、执行状态和历史结果压成一个字符串 | 三个独立状态维度，列表按原有优先级展示 |
| [main.gd · _create_confirmed](AZGodotProjectManager/main.gd#L446)、[register_paths](AZGodotProjectManager/main.gd#L507) | 校验、创建、登记、选择项目和询问是否启用 C++ | `ProjectController` 协调操作，`ProjectCatalog` 统一登记，弹窗收集选择 |
| [main.gd · request_enable](AZGodotProjectManager/main.gd#L566)、[_next_build](AZGodotProjectManager/main.gd#L585) | 去重、排队、准备文件、调用 CLI、保存结果 | `BuildQueue` 串行调度，`CppProjectSetup` 准备文件，`BuildToolClient` 调用 CLI，控制器处理结果 |
| [main.gd · _append_log](AZGodotProjectManager/main.gd#L622) | 保存并呈现各项目日志 | `BuildQueue` 按项目保存本次会话输出，`BuildOutputPanel` 展示当前选中项 |
| [projects.gd · describe](AZGodotProjectManager/scripts/projects.gd#L117)、[scan](AZGodotProjectManager/scripts/projects.gd#L146) | 读取元数据、识别模块、遍历目录 | `ProjectReader`、`ProjectScanner` |
| [projects.gd · create](AZGodotProjectManager/scripts/projects.gd#L171)、[enable_cpp](AZGodotProjectManager/scripts/projects.gd#L202) | 创建项目、写入构建配置及模板 | `ProjectCreator`、`CppProjectSetup` |
| [environment_dialog.gd · choose_engine](AZGodotProjectManager/ui/environment_dialog.gd#L99)、[choose_sdk](AZGodotProjectManager/ui/environment_dialog.gd#L130) | 弹窗持有生效路径并执行检查 | `EnvironmentManager` 持有配置，版本与 SDK 服务负责检查，弹窗处理交互 |
| [process_runner.gd · build](AZGodotProjectManager/scripts/process_runner.gd#L55) | 组装 dotnet 调用、切换工作目录和处理平台差异 | `BuildToolClient` 知道 dotnet 和 DLL，`ProcessRunner` 只接收可执行文件、参数、工作目录和输出回调 |

## 3. 目标架构与目录

### 3.1 依赖方向

```text
main.gd             创建对象、连接信号、管理生命周期

UI                  主窗口、项目列表、弹窗、日志面板
  │ 请求   ▲ 状态与结果
  ▼        │
Application         控制器、项目目录、环境、设置、构建队列
  │ 调用   ▲ 输出与结果
  ▼        │
Services            项目文件、扫描、编辑器启动、进程调用、SDK 安装
  │
  ▼
外部系统            文件系统、Godot 编辑器、BuildTool

Models              各层共享的类型化数据
```

界面通过明确的方法或信号提交请求。应用层协调各项服务，并通过信号通知界面。服务只依赖所需的数据、文件系统和进程接口。数据模型不持有控件引用。沿用 Godot 的 `Node`、`RefCounted`、信号和 `await`，由入口显式组装依赖。

### 3.2 目标文件布局

以下目录相对于 `AZGodotProjectManager/`。这是各项职责最终落位的建议。迁移过程中可以保留转发入口，每个阶段只维护一份实际实现。

```text
AZGodotProjectManager/
├── project.godot
├── Main.tscn
├── main.gd
├── models/
│   ├── project_info.gd
│   ├── project_record.gd
│   ├── environment_settings.gd
│   ├── build_request.gd
│   └── build_result.gd
├── application/
│   ├── project_controller.gd
│   ├── project_catalog.gd
│   ├── environment_manager.gd
│   ├── settings_manager.gd
│   └── build_queue.gd
├── services/
│   ├── project/
│   │   ├── project_reader.gd
│   │   ├── project_scanner.gd
│   │   ├── project_creator.gd
│   │   └── cpp_project_setup.gd
│   ├── godot/
│   │   ├── godot_launcher.gd
│   │   ├── godot_version.gd
│   │   └── godot_cpp_sdk.gd
│   ├── build/
│   │   └── build_tool_client.gd
│   ├── process_runner.gd
│   └── sdk_installer.gd
├── ui/
│   ├── main_window.gd
│   ├── project_list.gd
│   ├── project_row.gd
│   ├── create_project_dialog.gd
│   ├── environment_dialog.gd
│   ├── enable_cpp_dialog.gd
│   ├── build_output_panel.gd
│   ├── ui.gd
│   └── mark.gd
├── scripts/
│   └── godot_api_range.json
├── templates/
├── i18n/
├── export_presets.cfg
└── package_windows.ps1
```

### 3.3 应用层如何协作

| 模块 | 持有的数据与职责 | 对外提供的操作 |
| --- | --- | --- |
| `ProjectController` | 协调创建、导入、扫描、打开和启用 C++。收到构建结果后更新项目记录及缓存 | 接收项目操作请求，通知 UI 显示提示或更新项目 |
| `ProjectCatalog` | 按规范化路径管理项目记录与元数据缓存，统一路径去重 | 登记项目、读取项目、刷新单项、刷新全部、记录构建结果 |
| `EnvironmentManager` | 保存当前生效的环境，协调编辑器检查、SDK 选择和安装 | 提供已验证的环境信息，发出变更或失败通知 |
| `SettingsManager` | 封装 `ConfigFile`，处理加载、保存、旧格式转换和 I/O 错误 | 为项目目录、环境和 UI 提供配置读写入口 |
| `BuildQueue` | 等待队列、当前任务、运行状态和按项目区分的会话日志 | 接收任务、查询状态、按顺序调用服务并发送进度和结果 |

`main.gd` 负责创建上述对象并管理生命周期。需要场景树、网络请求或逐帧等待的对象可以使用 `Node`，数据和同步操作优先使用 `RefCounted`。后台扫描结束后由主线程登记结果，退出场景树前等待已启动的扫描线程结束。服务不调用弹窗，也不直接触发项目列表刷新。

## 4. 数据模型与持久化

### 4.1 先明确每份数据的来源

| 类型 | 核心字段 | 来源与生命周期 |
| --- | --- | --- |
| `ProjectInfo` | 根目录、名称、Godot 版本、图标、修改时间、可用性、C++ 接入情况 | 由 `ProjectReader` 读取磁盘，可失效并重新生成 |
| `ProjectRecord` | 根目录、上次构建记录、错误标识、格式化参数和错误摘要 | 由 `ProjectCatalog` 管理，通过 `SettingsManager` 保存 |
| `EnvironmentSettings` | 编辑器路径、编辑器版本、godot-cpp 源码路径 | 当前生效的全局设置，弹窗关闭后仍可读取 |
| `BuildRequest` | 项目路径、操作类型、可选工程格式列表及配置 | 入队时创建，当前只从界面提交启用 C++ 请求 |
| `BuildResult` | 成功与否、结束阶段、可用时的退出码、错误标识、参数和摘要 | 任务完成时返回，控制器只保存现有配置格式能表达的字段 |

选中项、筛选文本、排序方式和日志面板是否展开由 UI 管理。运行中任务和内存日志由队列管理。只有配置读写边界需要在类型化对象和旧版 `Dictionary` 之间转换。

### 4.2 项目状态分为三个维度

| 维度 | 建议枚举值 | 判断依据 |
| --- | --- | --- |
| `ProjectAvailability` | `AVAILABLE`、`MISSING`、`INVALID` | 项目文件是否存在、能否读取及解析 |
| `NativeStatus` | `PLAIN`、`NATIVE`、`MANAGED` | C++ 文件、模块目录和 `[AZGodotBuildTool]` 配置段 |
| `BuildStatus` | `IDLE`、`QUEUED`、`BUILDING`、`SUCCEEDED`、`FAILED` | 先查队列中的当前任务与等待项，再查最后一次持久化结果 |

例如，首次接入时写入项目配置和模板成功，随后 `generate` 返回错误。此时项目仍可读取，模块和配置都存在，三个值分别为 `AVAILABLE`、`MANAGED`、`FAILED`。界面显示“C++ 构建失败 · 重试”。再次扫描磁盘时保留失败记录。

为兼容 [ProjectRow 的现有展示](AZGodotProjectManager/ui/project_row.gd#L76)，列表从上至下选择第一条匹配规则。

| 优先级 | 条件 | 展示或操作 |
| --- | --- | --- |
| 1 | 项目丢失或不可读 | 项目不可用 |
| 2 | 正在运行或正在等待 | 正在启用 C++ 或等待启用 C++ |
| 3 | 上次构建失败 | 显示重试入口 |
| 4 | 已存在配置段和符合约定的模块 | 已启用 C++ |
| 5 | 只有原生源码或模块 | 接入 C++ 构建 |
| 6 | 普通项目 | 启用 C++ |

“已启用 C++”只说明项目具备接入结构。项目行不据此推断动态库存在、构建产物最新或某个平台已通过编译。

### 4.3 保持 manager.cfg 兼容

保留 [settings_file](AZGodotProjectManager/main.gd#L10) 的可配置入口和 `user://manager.cfg` 默认值。沿用已有节名、键名、路径键和字符串记录。

| 现有键 | 保存内容 |
| --- | --- |
| `ui/language` | 简体中文或英语的区域标识 |
| `environment/engine_path`、`environment/engine_version`、`environment/sdk_path` | 已选编辑器和 SDK |
| `projects/items` | 以项目路径为键的记录，兼容空记录及 `build`、`issue`、`args`、`message` 等已有字段 |
| `projects/last_parent` | 最近一次创建项目使用的父目录 |

`building`、`ready`、`failed` 仍按原字符串写入。重启时将残留的 `building` 映射为上次构建中断，显示失败并允许手动重试。等待队列与完整日志保持在内存中。读取配置时保留未识别的设置，保存失败时将错误返回给界面。内部枚举的顺序变化不应影响磁盘格式。

## 5. 项目管理流程

### 5.1 创建项目

`CreateProjectDialog` 只提交项目名、父目录和是否使用 C++。控制器从环境取得目标 API 版本。已选择编辑器时按其稳定版版本号取主次版本，尚未选择时沿用管理器自身运行引擎的主次版本。

1. 勾选 C++ 时，先检查目标 API、匹配的 SDK 文件和 BuildTool DLL。检查失败时保持创建窗口可用，避免留下一个无法完成接入的新项目。
2. `ProjectCreator` 校验名称和父目录，拒绝已存在的目标。沿用临时目录写入 `project.godot`、`Main.tscn` 后再改名的做法。
3. 普通项目只创建基础主场景。C++ 新项目额外放置 `ProjectNode` 节点。写入成功后登记项目、保存最近父目录，再按需提交启用 C++ 任务。

### 5.2 导入、扫描与项目识别

单项导入接受 `project.godot` 或包含它的目录。批量扫描保留 [scan_path 的后台线程](AZGodotProjectManager/main.gd#L486)，由 `ProjectScanner` 返回路径列表。跳过带 `.gdignore` 的目录、以点开头的子目录和符号链接。扫描期间不再启动第二个扫描任务。

两条路径都交给 `ProjectCatalog` 规范化路径并去重。Windows 沿用大小写不敏感的路径比较。读取元数据失败时报告对应路径。对可接入的项目，先完成登记，再由 `EnableCppDialog` 询问是否接入。选择保留原状时，目标项目文件不发生变更。

`ProjectReader` 保留 [modules_exist 和 _has_cpp](AZGodotProjectManager/scripts/projects.gd#L84) 的识别差异。

- 在 `Source/<模块>/` 和 `addons/<插件>/Source/<模块>/` 中识别 C++ 源文件及头文件。存在此类模块并且存在 `[AZGodotBuildTool]` 配置段时标记为 `MANAGED`。
- 其他目录中检测到符合条件的 C++ 实现文件时，可以提示“接入 C++ 构建”。散落的源码不自动成为 BuildTool 模块。
- 管理器只做列表分类和模板创建所需的检查。实际参与编译的模块、依赖和产物由 [BuildTool 的项目发现逻辑](AZGodotBuildTool/Godot/ProjectDiscovery.cs#L114) 和构建流程决定。

### 5.3 列表刷新与打开项目

`ProjectList` 按名称或路径过滤，按项目配置文件修改时间或项目名称排序。保留当前可见的选中项，选中项消失时选取首个结果。窗口重新获得焦点时刷新元数据，任务结束时只需使对应项目的元数据缓存失效。列表可先沿用现有整表重绘，单行更新作为后续优化。

`ProjectRow` 延续 [selected、open_requested 和 enable_requested 信号](AZGodotProjectManager/ui/project_row.gd#L5)。打开项目交给 `GodotLauncher`，保持 [现有启动参数](AZGodotProjectManager/main.gd#L381)。

| 用户操作 | 传给已选 Godot 编辑器的参数 |
| --- | --- |
| 双击项目、按确认键或点击打开项目 | `--editor --path <项目根目录>` |
| 打开原版 Godot | `--project-manager` |

启动前检查目标文件和编辑器。编辑器不可用时由 UI 引导用户配置。打开项目与执行构建相互独立，双击项目不会触发模板写入、工程生成或自动编译。

## 6. C++ 接入与构建队列

### 6.1 统一入口与执行顺序

新建时勾选 C++、导入后确认接入、项目行启用和失败重试共用同一个入口。队列只接受已登记且没有正在执行或等待的同路径项目。保留当前先进先出、每次执行一个项目的方式。

```text
ProjectRow / CreateProjectDialog / EnableCppDialog
    └── ProjectController.request_enable(path)
        ├── 规范化路径，检查登记记录与环境
        └── BuildQueue.enqueue(request)
            ├── task_queued
            ├── 轮到该项目时固定本次 SDK 和工具路径
            ├── task_started → 记录 building，清空该项目旧日志
            ├── CppProjectSetup.prepare()
            ├── BuildToolClient.generate()
            ├── BuildToolClient.build()
            └── task_finished → 更新记录、刷新元数据、继续下一项
```

队列对外发送 `task_queued(request)`、`task_started(request)`、`task_output(request, text)` 和 `task_finished(request, result)` 四个信号。日志和结果始终根据 `request.project_path` 归属到具体项目。控制器负责将状态变更写入项目记录，日志面板只显示当前选中项目的内容。构建期间切换项目应能随时切回查看先前输出。

### 6.2 CppProjectSetup 只负责准备项目

1. 重新读取目标 `project.godot`，从 `[application] config/features` 提取主次版本，检查 SDK 是否具备对应 API，并复核工具文件是否存在。
2. 在内存中准备配置变更，仅更新 `[AZGodotBuildTool]` 下的 `tool_path`、`godot_cpp_path`。保持已有主场景和其他配置。
3. 已有符合约定的模块时复用。否则先在暂存目录生成 [ProjectNode.hpp](AZGodotProjectManager/templates/ProjectNode.hpp.txt) 与 [ProjectNode.cpp](AZGodotProjectManager/templates/ProjectNode.cpp.txt)，完整写入后放到 `Source/Gameplay/` 的 `Public/`、`Private/`。若 `Gameplay` 已被非原生目录占用，沿用 `Source/ProjectNative/` 备用路径。
4. 模块准备完成后，若配置内容发生变化，先写入临时文件再替换 `project.godot`。当前模板不额外生成 `.Build.cs`。若后续命令失败，保留已写入的配置和源码，重试时重新检查现状，避免覆盖用户编辑的源码。

模板与配置分别写入。准备阶段中途失败时，可能已经存在完整模块而配置尚未更新，下一次尝试需要支持这种状态。

### 6.3 BuildToolClient 与 ProcessRunner 的分工

`BuildToolClient` 解析 DLL 路径、构造参数、调用进程服务、解释退出码。沿用 [build_tool_path 的查找顺序](AZGodotProjectManager/scripts/projects.gd#L59)，优先使用可执行文件旁的 `BuildTool/AZGodotBuildTool.dll`，源码运行时回退到相邻 BuildTool 工程的 `bin/Debug/net10.0/AZGodotBuildTool.dll`。写入目标项目的路径和本次实际调用的路径按同一次解析结果取得。

以下示意代码只展示参数转换，便于独立测试。默认请求没有任何平台和 IDE 分支。

```gdscript
static func generate_args(formats := PackedStringArray()) -> PackedStringArray:
    var args := PackedStringArray(["generate"])
    for format in formats:
        args.append("--ide")
        args.append(format)
    return args
```

`ProcessRunner` 负责通用进程操作。保留 [非阻塞管道读取](AZGodotProjectManager/scripts/process_runner.gd#L4) 和逐帧排空标准输出、标准错误的方式。只有子进程切换工作目录，因为 [CLI 从当前目录定位项目](AZGodotBuildTool/Program.cs#L49)。Windows 的 PowerShell 转义和其他平台的 shell 参数传递留在进程适配处。参数按数组传递到该边界，日志显示字符串不参与执行。

### 6.4 错误、重试与日志

| 发生位置 | 本次任务如何结束 | 后续行为 |
| --- | --- | --- |
| 入队前缺少 SDK 或 DLL | 提示配置环境，暂不入队 | 完成设置后由用户重新发起 |
| 准备项目失败 | 跳过 `generate` 和 `build` | 记录具体原因，继续下一项 |
| `generate` 启动失败或返回非零 | 跳过 `build` | 保留工程生成阶段的输出，继续下一项 |
| `build` 启动失败或返回非零 | 保存失败记录 | 保留编译阶段的输出，继续下一项 |
| 两条命令均成功 | 将记录更新为 `ready` | 重新读取项目元数据，继续下一项 |
| 上次运行留下 `building` | 启动时显示中断 | 等待用户确认重试，不自动恢复队列 |

每个已启动任务都经过统一的收尾逻辑，释放当前任务、保存结果、通知界面并安排下一项。当前重试仍从准备步骤开始。单独的生成、编译、清理或重建操作若在未来开放，可直接复用相应命令，无需重复写入模板和配置。

会话日志按项目保留最近 40,000 个字符。普通非零退出时，沿用当前失败命令最后 3,000 个字符作为持久化摘要。启动失败等结构化错误保留错误标识及参数。UI 使用当前语言格式化提示，直接展示外部工具的原始输出。

## 7. 环境与发布兼容性

### 7.1 编辑器和 godot-cpp

`EnvironmentDialog` 展示设置、收集路径和显示错误。用户选择路径后由 `EnvironmentManager` 调用服务验证。成功后更新生效配置并通知 `SettingsManager` 保存。校验失败时保留之前的有效值。其他模块从环境管理器读取设置，无需创建弹窗。

| 服务 | 沿用的检查和行为 |
| --- | --- |
| `GodotVersion` | 解析编辑器的 `--version`，校验受支持的稳定版，再通过 `--help` 检查 `--project-manager`。两次探测各自保留 8 秒超时 |
| `GodotCppSDK` | 选择目录时要求存在 `CMakeLists.txt` 及至少一个受支持的 API 文件。接入项目时进一步要求精确匹配该项目版本 |
| `SdkInstaller` | 保留用户确认下载、暂存解压、校验、移动到安装目录和清理临时文件的流程。基线提供 `10.0.0-stable` |
| `GodotLauncher` | 处理编辑器可执行文件路径、macOS 应用包路径及进程启动。启动错误交给界面展示 |

版本范围由 [godot_api_range.json](AZGodotProjectManager/scripts/godot_api_range.json) 统一提供。基线是 Godot 4.3 至 4.7。管理器预加载该文件，[BuildTool 项目文件](AZGodotBuildTool/AZGodotBuildTool.csproj#L10) 按同一路径嵌入资源。保留 `scripts/godot_api_range.json` 的位置。

### 7.2 脚本迁移与 Windows 导出

[package_windows.ps1](AZGodotProjectManager/package_windows.ps1#L15) 在提供 `-ReleaseTemplate` 时创建独立导出工程。目前只复制 `scripts`、`ui`、`templates`、`i18n` 的直属文件及几个根文件。新增 `models`、`application`、`services` 或更深的子目录后，现有复制逻辑会漏掉它们。

首次引入新目录时，实施计划应同时列出打包适配。仅复制需要发布的源码和资源目录，递归保留相对层级，排除 `.build` 等工作目录。同步核对场景脚本路径、`preload`、翻译资源以及 [导出预设中的模板包含规则](AZGodotProjectManager/export_presets.cfg#L7)。保持输出目录、可执行文件名、PCK 和 `BuildTool/` 相对位置兼容。

## 8. 六个实施阶段

各阶段可以分别评审、实施和验证。保留既有入口转发到新实现，待调用方全部迁移后再移除对应旧实现。以下是建议顺序，具体改动文件以各阶段确认的实施计划为准。

| 阶段 | 迁移工作 | 阶段验收 |
| --- | --- | --- |
| 1　构建工具接口 | 从 `main.gd`、`projects.gd`、`process_runner.gd` 收拢 DLL 定位、命令参数和调用逻辑到 `BuildToolClient`。去掉默认 IDE 分支。采用新目录时同步处理第 7.2 节 | 默认参数精确为 `generate` 和 `build`。生成失败不执行编译。原有 UI 仍可发起接入 |
| 2　数据与配置 | 引入五个数据模型及 `SettingsManager`，在读写边界兼容旧记录 | 用旧版配置加载、保存、重启，保留项目、语言、路径、失败摘要和中断恢复 |
| 3　项目服务 | 将 `projects.gd` 中读取、扫描、创建和 C++ 准备职责交给四个项目服务 | 普通项目、已有模块、仅 addon 具有模块、非标准源码布局及重试场景的行为符合基线 |
| 4　环境管理 | 提取 `EnvironmentManager`、版本、SDK 与启动服务，迁移安装器。将弹窗改为提交选择和展示结果 | 无需打开设置弹窗即可读取环境。选择无效编辑器时保持原配置。可打开项目和原版管理器 |
| 5　项目目录与队列 | 引入 `ProjectCatalog`、`BuildQueue`，由 `ProjectController` 接收请求、更新记录和刷新元数据 | 同一项目去重，跨项目串行，失败后继续，日志归属正确。管理器重启不自动重跑任务 |
| 6　界面与入口 | 拆出主窗口、项目列表、创建与接入弹窗、日志面板。保留现有行信号和主题控件。入口负责组装与生命周期 | UI 无构建策略，服务无控件依赖。复核语言、DPI、选择、打开、重试和两种导出路径 |

如果只先解决 IDE 默认值问题，最小独立改动可以限于 `main.gd` 的命令参数列表。此时不需要移动脚本或调整打包流程。完整的第一阶段再把命令构造收拢到客户端。

## 9. 验收清单

下列检查用于将来的代码实施。使用独立测试项目与测试配置，保留开发者现有项目和用户设置。区分参数测试、真实构建和导出包运行结果，记录各自实际覆盖的平台。

### 9.1 参数与进程

- [ ] 用可记录参数和返回码的进程替身检查默认调用。工作目录为目标项目，首次命令参数为 `[DLL路径, "generate"]`，成功后为 `[DLL路径, "build"]`，可执行程序均为 `dotnet`。
- [ ] 显式传入两个工程格式时，只在生成命令中出现两组 `--ide`。默认路径中没有按操作系统选择格式的分支。
- [ ] 模拟准备失败、进程无法启动、生成失败、编译失败和完整成功。核对后续命令次数、结束阶段、退出码和错误摘要。
- [ ] 以带空格、中文和单引号的路径验证参数边界。检查连续输出、标准错误和最后一行没有换行符时的日志。
- [ ] 在可用的真实工具链上，对照管理器调用与直接执行 `generate` 且省略 `--ide` 的结果，随后验证 Debug 原生构建。分别记录 Windows、Linux、macOS 的已验证和未验证项。

### 9.2 项目与状态

- [ ] 分别创建普通项目和 C++ 项目。名称冲突时保护目标目录。已有项目接入后保留原主场景、无关配置及用户源码。
- [ ] 导入单个项目和批量扫描指向相同路径时只登记一次。拒绝接入或只勾选部分项目时，未选项目的文件保持原样。
- [ ] 依次提交 A、A、B。第二次 A 不重复执行。让第一个任务生成失败，确认它没有继续编译，B 仍能开始。切换选中项核对两个项目的日志。
- [ ] 项目具备模块和配置但构建失败时仍显示重试。修复后重试不重复创建模板。重启后识别旧 `building` 记录。
- [ ] 窗口重新获得焦点后，能够反映外部改名、项目丢失和配置变化。筛选、排序、选择和双击打开行为保持兼容。

### 9.3 环境、UI 与发布

- [ ] 校验编辑器探测成功、版本不支持、缺少项目管理器能力和超时。校验 SDK 目录有效但缺少目标项目 API 的情况。
- [ ] 检查中英文切换、动态状态文字、原始日志、窗口缩放及设置持久化。关闭环境弹窗后仍可启动编辑器和提交构建。
- [ ] 分别验证源码运行、默认模板导出、指定 `-ReleaseTemplate` 导出。在独立发布目录启动导出包，确认脚本、翻译、C++ 模板和随包 DLL 都能找到。
- [ ] 检查 UI 和队列没有平台到 IDE 的映射。服务不引用弹窗或列表控件。只有配置读写层处理旧版持久化结构。

## 10. 范围与后续扩展

本期设计保留单套全局环境、现有项目格式、首次启用 C++ 与失败重试入口、串行队列及外部 CLI 边界。预期的命令行为变化集中在默认 `generate` 省略 `--ide`。管理器将跟随所调用 BuildTool 的默认值，版本升级时应以随包工具的行为为准。

以下能力单独评估，不作为上述六阶段的交付条件。

- 自定义或多选工程格式、保存 IDE 偏好、由 BuildTool 提供机器可读的能力查询。当前没有要求新增 CLI 查询命令。
- 独立的 Generate、Build、Clean、Rebuild 按钮，Debug 与 Release 切换，多版本编辑器和项目级环境覆盖。
- 取消或并行构建、检查构建产物是否过期、打开项目前自动构建、增量更新列表行。
- BuildTool 内部重构、反射工具接入、引擎源码修改、示例工程变更及依赖升级。

后续评审可沿两条调用路径检查边界。第一条从项目行的“启用 C++”跟到子进程参数，确认默认工程格式只由 BuildTool 决定。第二条从一次生成失败跟到重启后的项目行，确认磁盘信息、构建记录与界面展示各有明确来源。
