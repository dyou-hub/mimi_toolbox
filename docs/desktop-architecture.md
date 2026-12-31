# Mini_toolbox 桌面架构

## 技术决策

更新扩展：新增独立的 Updates 限界上下文，位于 shared/Updates/，包含纯领域版本规则、应用端口与用例、GitHub/文件系统适配器和可复用更新窗口；Bootstrap.cs 是该上下文组合根。各程序分别编译引用同一个 MiniToolbox.Updates.dll 与安装助手，不在工具箱领域中引入网络或更新库依赖。工具箱通过 PrepareUpdate 用例验证入口和协议快照，再由组合根调用更新上下文公开接口。详情见 update-protocol.md。

交付对象是 Windows 10/11 桌面应用，最低依赖 .NET Framework 4.8。采用 Windows Forms 原生控件与少量自绘，保持已确认的深色双栏布局。桌面版不运行 HTML、Node、WebView2 或 Electron，不监听端口，不启动后台服务，仅为用户选择的版本检查访问 GitHub，不进行遥测或账号登录。原有 src/ 是独立的浏览器设计原型，不打包进桌面应用。

当前使用系统 csc.exe 编译 C# 5、AnyCPU 程序；64 位 Windows 使用 64 位 CLR。无需额外安装 SDK、NuGet 包或 npm 包。选择系统框架依赖模式，不将 CLR 打包到发布文件里。因此发布文件的大小不包含 Windows 已安装的 .NET Framework。

## DDD 边界与统一语言

本地 Toolbox 是一个限界上下文，包含工具登记和启动两个紧密协作的业务模块，不为小型单机应用制造微服务或事件总线。

| 名称 | 定义 / 规则 |
| --- | --- |
| ToolCatalog | 聚合根，维护工具身份唯一、路径不重复和有序列表 |
| ToolRegistration | 登记实体，包含稳定 ID、名称、位置与可选协议快照 |
| ToolSpec | 协议值对象，包含入口、固定启动参数、参数定义和能力声明 |
| ParameterSpec | 参数值对象，在构造与启动时验证类型、必填、枚举、有限数值 |
| 普通工具 | 不需要协议的本地 .exe；独立启动，不等待退出 |
| 协议工具 | 接收 stdin 请求、输出 JSONL 的受控运行任务 |
| LaunchResult | 应用层返回的启动／终态结果，不代表普通程序已经完成工作 |

目录名 tools/ 不构成信任边界。普通和增强工具都可以位于任意外部目录。导入不执行、不移动、不复制工具。首启列表为空，不用虚构程序填充生产界面。

## 强制分层

```text
desktop/
  Domain/          → MiniToolbox.Domain.dll
    Tool.cs          聚合根、登记实体、协议与参数值对象
  Application/     → MiniToolbox.Application.dll
    Ports.cs         ICatalogRepository / IManifestReader / ILocalFiles / IToolExecutor
    ToolboxService.cs 导入、排序、移除、启动用例
  Infrastructure/  → MiniToolbox.Infrastructure.dll
    FileCatalogRepository.cs 原子 JSON 仓储和备份
    JsonManifestReader.cs    协议映射与语义校验
    BoundedJson.cs           长度/深度受限的纯 JSON 编解码
    LocalFiles.cs            路径解析与文件存在性校验
    ProcessExecutor.cs       原生进程启动、管道、超时与取消
    ProcessJob.cs            Windows Job Object 生命周期
    ProtocolSession.cs       JSONL 校验、有限输出窗口
  Presentation/    → Mini_toolbox.exe
    MainForm.cs              控制器与参数表单
    ToolList.cs              自绘工具列表、上下箭头、键盘排序
    ImportDialog.cs          原生文件选择与导入
    Theme.cs                 深色样式
  Program.cs                 组合根、单实例锁、默认数据路径
  Tests/                     测试运行器和临时进程夹具，不进入发布包
```

依赖方向：Application → Domain；Infrastructure → Application + Domain；Presentation → Application + Domain。只有组合根 Program.cs 创建具体适配器。领域层不引用 IO、进程、Windows Forms、JSON 或浏览器。构建脚本关闭 csc 默认响应文件 /noconfig，分别指定程序集引用；领域和应用程序集不授予基础设施／Windows Forms 引用。scripts/check-desktop.mjs 同时检查源文件中的引用边界。

UI 仅承担读取控件、调用用例和显示结果；排序唯一性由聚合负责，文件写入由仓储实现，参数有效性由领域值对象负责，路径与进程规则由基础设施适配器实现。

## 数据一致性

默认数据位于 `%LOCALAPPDATA%/Mini_toolbox/catalog.json`，与程序目录分离。记录协议原文快照和原始 manifest 路径，工具顺序即数组顺序。协议文件丢失或变化时不自动运行新配置，要求移除登记后重新导入。程序文件丢失时保留登记并展示启动错误。

每次修改先复制候选聚合、验证、保存，再发布为当前内存状态，磁盘错误不会造成界面状态与持久数据不一致。写入先创建同目录临时文件、Flush(true)、File.Replace；保存上一版为 catalog.json.bak。损坏或不支持版本的数据不会静默重置覆盖，启动报错并提供备份位置。采用本地互斥锁确保单实例，避免两个写入者覆盖顺序。

测试可通过 `--data-dir <绝对目录>` 隔离数据；指定目录使用独立的单实例锁，同一目录不能并发写入。正常启动仍使用默认单实例锁。

## 运行与资源管理

普通工具通过 UseShellExecute=false 启动本地 .exe，返回 PID 后释放宿主 Process 对象；其窗口与生命周期独立。协议工具在后台任务执行，标准输入写入一行 UTF-8 JSON，stdout 和 stderr 异步排空。参数不拼接到命令行；固定 args 使用 Windows CRT 转义规则，包含空格、引号和尾随反斜杠的实参有真实进程测试。

协议任务归入 KILL_ON_JOB_CLOSE Job Object，取消、超时、协议错误或根进程退出后终止任务内子进程。单次默认限时 120 秒；UI 可取消；关闭宿主也会结束受控任务。Job 是进程管理措施，不能作为对抗恶意程序的安全沙箱：进程启动到加入 Job 之间仍有小窗口，非协作工具可能在此期间产生不受管理的副作用。

stdout 单行限制 1 MiB UTF-8，stdout + stderr 合计限制 10 MiB；内存只保留最近 16,384 个字符，进度通知最多每 100ms 一次。无后台轮询，无累计历史记录，无启动后定时强制 GC、工作集修剪或修改系统内存设置。控件切换时释放旧控件，仅保留当前工具表单与一次任务结果。操作系统和工具自身会分别占用内存，不能算作启动器自有内存。

退出码与终态必须同时验证：唯一 result + exit 0 才成功；error、非零退出、缺失终态和错误 runId 均失败。产物仅验证路径并作为文本展示，不自动打开文件或执行输出。

## 验证

更新扩展另有 updates:test：验证稳定版本数值比较、GitHub 源与哈希约束、24 小时间隔、主动检测、每工具偏好、工具箱元数据／sidecar 识别、路径防护、文件替换与回滚，以及启动器 GUI 的真实退出等待。图标位于 assets/icons/，由 icons:build 生成多尺寸 ICO 与 PNG 并嵌入 EXE。更新器是独立模块化上下文，源级边界检查禁止其 Domain/Application 依赖网络、磁盘或 UI 适配器。

`npm run desktop:test` 编译所有层并运行桌面测试。测试使用真实进程夹具验证协议，夹具不放入 tools/，也不进入发布 ZIP。`npm run check` 检查浏览器原型和桌面依赖；`npm test` 保留原型的回归测试。

性能数据记录于 performance.md，必须注明工作集、私有内存、测试状态及是否包括工具进程。不根据安装包大小推断内存，也不通过强制修剪工作集制造采样结果。
