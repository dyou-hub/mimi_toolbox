# mimi_toolbox

一个轻量的 Windows 原生工具箱，桌面应用名为 **Mini_toolbox**。使用深色双栏界面，集中导入、排列和启动本地工具，无需登录。

工具箱采用 DDD 分层和 Windows Forms 原生窗口。运行桌面版不需要浏览器、Node 服务或监听本地端口。

新增 **GitHub 版本检查与可选自动更新**：工具箱和三个附带工具均已接入，支持主动检测、发现新版后下载，以及用户开启后的自动更新。适配规范的工具可直接在工具箱里更新。四个程序也各自提供了新的 EXE／任务栏图标。发布包见 [GitHub Releases](https://github.com/dyou-hub/mimi_toolbox/releases)；黑鲨附件是依赖现有环境的更新包。

## 功能

- **导入已有工具**：普通 `.exe` 无需改造即可登记，支持任意外部路径。
- **协议增强接入**：通过 `mini-tool.json` 声明入口与参数，自动生成表单并展示结构化输出。
- **手动排列**：点击上下箭头，或使用 `Alt + ↑ / ↓` 调整顺序，自动保存。
- **独立工具目录**：可将自制工具放入 `tools/`，也可以保留在其他位置；导入不会移动或复制程序。
- **受控任务运行**：协议工具支持取消、120 秒超时、退出码和输出格式检查。
- **本地存储**：工具登记与顺序保存到当前用户目录，不依赖在线账号。
- **GitHub 更新**：随时主动检查版本，默认启动时最多每天自动检查一次；自动下载与退出后安装默认关闭，可单独开启。

界面只保留工具列表、导入、参数和启动操作，不包含搜索、分类、市场或账号系统。

## 环境要求

| 用途 | 要求 |
| --- | --- |
| 运行工具箱 | Windows 10/11、.NET Framework 4.8 或更新的 4.x 版本 |
| 构建工具箱 | Windows 自带的 .NET Framework C# 编译器、Windows PowerShell |
| 使用 npm 快捷命令、检查架构和运行网页原型 | Node.js 20+，不需要 `npm install` |

工具箱核心没有第三方运行库，不打包 Chromium、Node 或 CLR。附带工具的依赖独立，见下方工具说明。

## 从源码开始

```powershell
git clone https://github.com/dyou-hub/mimi_toolbox.git
cd mimi_toolbox

# 编译桌面应用
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/build-desktop.ps1

# 启动
& ".\dist\Mini_toolbox\Mini_toolbox.exe"
```

也可以使用 npm 快捷命令：

```powershell
npm run desktop:build
npm run desktop
```

`ExecutionPolicy Bypass` 仅作用于该次 PowerShell 进程，不修改系统全局策略。重新编译前请关闭使用同一构建目录的工具箱实例。

### 生成便携包

```powershell
npm run desktop:package
# 或不使用 Node：
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/package-desktop.ps1
```

生成：

```text
release/
  Mini_toolbox/                 # 可直接运行的完整目录
    Mini_toolbox.exe
    Mini_toolbox.exe.config
    MiniToolbox.Domain.dll
    MiniToolbox.Application.dll
    MiniToolbox.Infrastructure.dll
    MiniToolbox.Updates.dll
    MiniToolbox.UpdateHost.exe
    update.json
    tools/
    docs/
  Mini_toolbox-Windows.zip
```

解压后双击 `Mini_toolbox.exe`，保留旁边的全部 DLL、更新助手、update.json 和 config。仓库不跟踪 `dist/`、`release/` 和工具二进制，源码克隆后需要先构建。便携包依赖目标 Windows 已安装的 .NET Framework，不包含运行时安装程序。

## 使用方式

1. 打开工具箱，点击左下角“导入工具”。首次列表为空。
2. 选择普通 `.exe`，或协议工具的 `mini-tool.json`。
3. 在左侧选择工具，在右侧填写参数并点击“启动工具”。
4. 使用每项右侧的上下箭头调整顺序；右键可移除登记，不删除工具文件。

**普通工具**启动后独立运行，工具箱显示 PID，不等待其退出；关闭工具箱不会关闭普通工具。**协议工具**作为单次任务运行，显示日志与结果，可取消；关闭工具箱会结束受控任务。当前只支持 `.exe` 入口，脚本工具可自行提供 `.exe` 启动器。

工具登记位于 `%LOCALAPPDATA%\Mini_toolbox\catalog.json`，上一版保存在 `catalog.json.bak`。协议任务产物目录为 `%LOCALAPPDATA%\Mini_toolbox\outputs\<runId>\`。不累计运行历史，产物由用户自行管理。

## 工具开发规范

协议是可选增强能力，**不符合协议的程序仍可作为普通工具导入**。

```text
tools/
  your-tool/
    mini-tool.json
    README.md
    bin/
      your-tool.exe
```

协议工具读取一行 UTF-8 stdin JSON，通过 stdout 返回 JSONL 事件。支持 `string`、`number`、`boolean`、`select`、`file`、`directory` 参数；成功需返回唯一 `result` 并以退出码 0 结束。

- [工具开发规范书](docs/tool-protocol.md)
- [JSON Schema](docs/mini-tool.schema.json)
- [声明模板](docs/examples/mini-tool.json)
- [版本检查与 GitHub 自动更新规范](docs/update-protocol.md)
- [桌面使用说明](docs/desktop-user-guide.md)

模板不包含真实可执行程序。能力声明不是操作系统沙箱，工具以当前用户身份运行，请仅导入和启动可信程序。

## 仓库中的附带工具

这些工具独立构建，不会随工具箱核心自动打包。其后台行为和依赖以各自说明为准。

| 工具 | 简介 | 构建命令 / 说明 |
| --- | --- | --- |
| [近桌 NearDesk](tools/lan-desk/README.md) | 局域网远程桌面，包含启动授权、设备发现和屏幕／键鼠控制 | `npm run remote:build`；`npm run remote:package` 生成独立包 |
| [磁盘监控 Demo](tools/disk-monitor/README.md) | 磁盘／目录文件事件监听、场景线索、筛选与 CSV 导出 | `npm run monitor:build` |
| [黑鲨散热控制](tools/blackshark-cooler/README.md) | 指定设备的温控、灯光与小屏幕控制 | `npm run cooler:build`；另需 Python、PySide6 及说明中的传感器组件 |

黑鲨工具当前不是独立便携包，仓库不包含本机 Python 配置、传感器二进制、设备状态或个人设置；克隆后需按其说明准备环境。不要把这些工具的额外权限或常驻行为误认为工具箱核心行为。

## DDD 架构

```text
desktop/
  Domain/          ToolCatalog 聚合、ToolRegistration 实体、参数与协议值对象
  Application/     导入、排序、移除、启动用例及抽象端口
  Infrastructure/  原子文件仓储、JSON、路径检查、进程与 Windows Job Object
  Presentation/    深色窗口、工具列表、参数表单与导入对话框
  Program.cs       唯一组合根
  Tests/           真实进程测试与临时夹具
shared/Updates/    更新限界上下文：领域、应用端口、GitHub 适配器与 UI
assets/icons/      四个程序的 SVG、PNG 与多尺寸 ICO
updates/           各程序真实版本、下载地址、大小和 SHA-256 清单
tools/             可选工具目录与附带工具源码
docs/              规范、Schema、架构、使用与性能说明
scripts/           构建、测试、检查及打包脚本
src/               独立保留的网页设计原型
tests/             网页原型回归测试
```

领域、应用、基础设施分别编译为独立程序集，依赖向内。UI 通过用例工作，只有组合根创建具体适配器。[查看详细桌面架构](docs/desktop-architecture.md)。附带工具是独立项目，不承诺都已采用同样的程序集分层。

## 测试与检查

```powershell
npm run desktop:test    # 桌面领域、持久化和真实进程测试
npm run check           # 桌面与网页原型的依赖边界检查
npm test                # 网页原型回归测试
npm run size            # 网页原型首屏资源体积
npm run updates:test    # 版本、来源校验、保留数据、回滚和等待退出
npm run updates:package # 生成四个 GitHub 更新 ZIP 与实际版本清单
npm run icons:build     # 重建四个程序的 PNG/ICO；SVG 源文件保留
```

附带工具另有 `remote:test`、`monitor:test`、`cooler:test`；具体范围与环境要求见各自 README。它们不属于工具箱核心测试，部分需要交互桌面、额外依赖或专用设备。

## 轻量设计与性能

核心使用原生窗口，只生成当前工具表单，无托盘常驻或后台轮询。更新只在启动时按间隔触发；自动下载与安装默认关闭，准备好更新后会有助手等待目标程序退出。只保留当前任务，日志显示限制为最近 16,384 个字符，避免无限缓存。

加入更新功能前的本机采样约为 **61–63 MiB 工作集 / 40–41 MiB 私有内存**，不代表新版联网检查或安装期间的峰值。工具本身、联网组件和待安装助手的资源占用另计，这些数值不是所有机器或长时间运行的保证。[查看测量条件与限制](docs/performance.md)。

## 网页设计原型

```powershell
npm run dev
```

打开 `http://localhost:5173`。网页原型只模拟启动，与桌面版和本地登记数据分离。**使用桌面工具箱无需启动此服务。**
