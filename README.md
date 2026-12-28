# Mimi_toolbox

一个逐步生长的个人桌面工具箱。将彼此独立的工具放在统一的深色工作空间中，通过左侧目录访问。

当前已完成 **正式 Windows 桌面外壳与 DDD 架构基础**：深色 WPF 界面、工作台、左侧工具导航、搜索/分类、收藏、占位详情、设置、接入说明、JSON 偏好保存和异常日志。具体工具保持规划占位。

## 直接运行

本工作空间已生成自带运行时的 Windows x64 包。双击根目录 **`Start-MimiToolbox.cmd`**，或打开：

```text
artifacts/desktop/win-x64/Mimi_toolbox.exe
```

无需安装 SDK 或升级系统 .NET。分发时须保留整个 `win-x64` 文件夹，不能只复制 exe。发布产物未纳入源码管理；全新检出需先构建/发布。

## 从源码开发

打开 [MimiToolbox.sln](MimiToolbox.sln)。工程采用 C# / .NET 10 / WPF / MVVM，无第三方运行库或 UI 框架包。项目本地 SDK 在 `.tools/dotnet`（10.0.405），不修改系统 PATH。其他机器可使用兼容 `global.json` 的 .NET 10.0.4xx SDK，或运行微软官方安装脚本的封装：

```powershell
.\scripts\Install-Sdk.ps1
.\build.ps1
.\verify.ps1
.\Start-MimiToolbox.ps1 -NoBuild
```

`verify.ps1` 构建完整解决方案并执行可执行规格；失败返回非零退出码。测试工程没有第三方测试框架，**不使用 `dotnet test` 发现测试**。

生成可直接运行的自带运行时目录包：

```powershell
.\scripts\Publish-Desktop.ps1
```

首次发布需从官方 NuGet 源还原 .NET 运行时包。构建与发布不要同时运行，以免争用工程中间文件。

## 数据保存

默认保存在 `%LOCALAPPDATA%/Mimi_toolbox/workspace.json`。收藏、卡片密度和启动视图写入成功后才更新 UI，重启后恢复。损坏配置会保留备份并回退默认值，较新格式只读保护；错误日志在数据目录的 `logs/`。

可使用独立的数据目录：

```powershell
.\Start-MimiToolbox.ps1 -NoBuild -DataDirectory '.\artifacts\manual-data'
```

## 文档与设计参考

- [开发说明](docs/开发说明.md)：实际架构、依赖规则、扩展步骤与当前限制。
- [验证记录](docs/验证记录.md)：自动检查及桌面冒烟结果。

- [项目计划书](docs/项目计划书.md)：范围、技术建议、DDD 领域边界、项目结构、接入规则与里程碑。
- [UI 设计说明](docs/UI设计说明.md)：布局、视觉规范、页面与交互。
- [架构决策](docs/adr/0001-desktop-modular-monolith.md)：已接受的桌面技术和模块化单体方案。
- [交互原型](prototype/index.html)：双击即可在浏览器打开，无需安装依赖或联网。
- [工作台预览图](prototype/preview-home.jpg) · [工具详情预览图](prototype/preview-tool.jpg)

原型支持搜索、分类、侧栏导航、收藏、工具规划详情、添加入口演示与设置。所有工具均为规划示例；收藏和设置仅保存在当前浏览器，不代表正式桌面应用数据。不同浏览器或 file/HTTP 打开方式之间不保证共享。

## 本地 HTTP 预览（可选）

在本项目目录执行：

```powershell
python -m http.server 8765 --bind 127.0.0.1
```

打开 http://127.0.0.1:8765/prototype/ 。停止服务按 `Ctrl+C`。

## 正式工程的落地原则

正式工程按限界上下文分模块、模块内分层。ToolCatalog 和 ToolExecution 各自拥有领域模型；Workspace 保持薄应用服务；仅 CompositionRoot 装配具体基础设施。三个具体工具不创建空业务工程、不执行实际操作。HTML 原型保留作为 P0 设计参考，与桌面数据分开，不自动迁移。

![正式桌面工作台](docs/images/desktop-home.png)
