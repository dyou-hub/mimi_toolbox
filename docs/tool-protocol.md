# Mini Tool Protocol 1.0 — 工具开发规范书

状态：Windows 桌面 MVP 已实现。本文的“必须”为强制契约，“应”为推荐约定，“可”为可选功能。工具协议是增强能力的约定，不是导入工具的门槛。普通 .exe 即使完全不符合协议，也可以导入与启动。

新增兼容扩展：[工具版本检查与 GitHub 自动更新规范](update-protocol.md)。工具可声明 updates、自动检查当前版本，发现新版后提示下载；自动下载安装需由用户开启，默认关闭。现有工具已适配自主管理更新，未适配的第三方 .exe 仍可正常导入。

## 1. 两级接入与当前范围

| 能力 | 普通工具 | 协议工具 |
| --- | --- | --- |
| 接入材料 | 一个真实 .exe 路径、名称 | mini-tool.json 与真实入口 .exe |
| 位置 | tools/ 或任意外部目录 | tools/ 或任意外部目录 |
| 执行 | 原生进程启动，返回 PID，独立运行 | 单次任务，stdin JSON / stdout JSONL |
| 自动参数表单 | 无要求 | 支持六种参数类型 |
| 进度／日志／结果 | 不读取，不要求协议输出 | 按 JSONL 事件解析与展示 |
| 退出与取消 | 不追踪退出，用户自行关闭 | 验证退出码、支持取消与 120 秒超时 |

当前桌面版支持 Windows .exe，不直接启动脚本或网页。普通工具启动时不传参数，不弹出工具箱生成的参数表单；其自身 GUI 可完成输入。开发脚本工具可以提供 .exe 包装器。协议不合法时应显示错误，使用者仍可选择真实 .exe 作为普通工具导入。

原型 src/ 仍可通过 npm run dev 查看，但其启动为模拟。真实运行实现位于 desktop/，浏览器原型没有本地执行权限。

## 2. 目录与导入

推荐结构：

```text
Mini_toolbox/
  Mini_toolbox.exe
  tools/
    your-tool/
      mini-tool.json
      README.md
      bin/
        your-tool.exe
```

源码项目根目录也保留独立 tools/，可以放自制工具。发布版只附带空 tools/ 与说明，不隐式打包项目里的二进制、虚拟环境或用户数据。

外部目录与 tools/ 同等可用，例如 `D:/MyTools/your-tool/mini-tool.json`。导入只登记引用，不复制、不移动、不启动工具。当前实现由用户显式选择文件，不自动扫描目录。路径不存在时拒绝新导入；已登记工具移动后保留登记，启动时报错。

工具 ID 与登记位置在目录中不得重复，新导入项追加到末尾。顺序由用户手动调整，独立于工具名称或分类。移除仅清除登记，不删除原文件。协议变化时需移除并重新导入，宿主不静默执行变化后的声明。

## 3. mini-tool.json 声明

UTF-8 JSON，无注释、尾逗号、重复键或可执行脚本。文件上限 1 MiB，嵌套深度上限 32。宿主不会根据 JSON 类型名加载类或程序集。

| 字段 | 类型 / 必需 | 定义 |
| --- | --- | --- |
| protocolVersion | string / 是 | 当前精确支持 `1.0` |
| id | string / 是 | 3–64 位，小写字母开头，其余小写字母、数字、点、连字符；推荐反向域名 |
| name | string / 是 | 非空展示名称 |
| version | string / 是 | 非空版本标识，建议 SemVer；与协议版本独立 |
| description | string / 否 | 纯文本说明 |
| category | string / 否 | 可选元数据；当前 UI 不分类 |
| entry | object / 是 | 入口定义，见下文 |
| parameters | array / 否 | 参数列表，默认空数组 |
| capabilities | string[] / 否 | 能力说明，不重复；默认空数组 |
| output | object / 否 | 当前仅支持 transport 为 jsonl；省略时默认 jsonl |
| $schema | string / 否 | 编辑器 Schema 引用 |
| updates | object / 否 | GitHub 自主管理版本检查与更新，见 update-protocol.md |

未知扩展字段可存在，宿主忽略其语义，但保留协议原文快照。核心已知字段必须符合类型。`docs/mini-tool.schema.json` 是编辑器用的 JSON Schema；原生宿主使用独立有界 JSON 解码与语义校验，不内置通用 JSON Schema 引擎。参数 key 唯一、枚举默认值、路径隔离等跨字段规则由宿主额外校验。

模板：`docs/examples/mini-tool.json`。模板仅提供声明，没有实际工具实现。

### 3.1 入口

```json
{"type":"executable","command":"bin/my-tool.exe","args":["--mini-tool"],"cwd":"."}
```

type 必须为 executable，command 必须是非空 .exe 路径；args 为固定字符串数组，默认空数组；cwd 为工作目录，默认 `.`。相对 command 和 cwd 以 manifest 所在目录为基准，不依赖宿主当前工作目录。

相对路径解析后不得逃逸工具目录。入口和工作目录路径链包含符号链接、junction 或其他重解析点时拒绝运行；普通工具仅校验真实 .exe 存在，不承诺同样的链接约束。绝对路径允许明确引用外部二进制或工作目录；不允许 `C:relative` 或 `\root-relative` 形式。UNC 路径允许，但可用性、网络延迟和系统权限由操作系统决定。

args 不进行 shell、环境变量或模板展开。宿主不调用命令 shell，使用 Windows CRT 兼容转义向进程传递固定实参。表单值始终经 stdin 传递，不拼接进命令行。工具开发者应使用兼容 Windows 标准命令行解析约定的运行时。

### 3.2 参数

每个参数必须包含唯一 key、非空 label、type。key 为字母开头、后接字母数字下划线。可选 required（默认 false）、default、description，select 必须包含非空 options。

| type | JSON 类型 | 原生 UI |
| --- | --- | --- |
| string | string | 单行文本框 |
| number | 有限 JSON number | 数值文本输入，提交时解析和校验 |
| boolean | boolean | 复选框 |
| select | string，属于 options | 只读下拉选择框 |
| file | string | 文件路径输入与原生文件选择器 |
| directory | string | 文件夹路径输入与原生选择器 |

default 必须与声明类型相符，不允许 null，select 默认值必须属于 options。required 表示不能缺省或为空字符串；false 与 0 是有效值。必填字段不能以空字符串作为默认值。没有 default 时，boolean 默认 false，select 默认第一项，其他字段为空。非必填空值启动时省略键。宿主只传递已声明参数，忽略额外键。

file 和 directory 传递路径文本，不上传文件、不将文件内容写进请求；路径是否存在以及可读写由工具自行校验。宿主不将文件路径自动转换为输出产物。当前不支持多选文件、数组、对象参数或条件表单。

## 4. 运行请求

每次运行创建一个新进程，宿主将一行 UTF-8 JSON 写入 stdin 后关闭输入流。不使用 BOM，换行为 `\n`；工具应兼容 CRLF。

```json
{"protocolVersion":"1.0","runId":"9abe41a0","toolId":"dev.example.image-tool","parameters":{"input":"D:/photos/a.png","format":"webp","quality":85},"context":{"workspaceDir":"D:/MyTools/image-tool","outputDir":"C:/Users/you/AppData/Local/Mini_toolbox/outputs/9abe41a0","locale":"zh-CN"}}
```

runId 由宿主产生，任务内所有输出事件必须原样返回。toolId 与 manifest id 一致。workspaceDir 是工具根目录，outputDir 是本次任务独立输出目录，locale 当前为 zh-CN。工具必须独立校验输入，不可信任 UI 永远正确。

宿主只向增强工具继承常用 Windows 路径／用户目录／临时目录环境变量（如 PATH、SYSTEMROOT、TEMP、APPDATA），不会整体透传开发环境或 API 密钥变量。普通工具保留 Windows 进程的常规环境继承行为。协议工具不应依赖宿主开发环境变量。

## 5. 输出事件

stdout 仅输出 JSONL，每行一个对象。每个事件包含 type、runId。诊断文本写 stderr；stderr 不作为 JSON 解释。输出作为文本展示，不解析为 HTML、不执行命令、不自动打开文件。

```jsonl
{"type":"ready","runId":"9abe41a0","protocolVersion":"1.0"}
{"type":"log","runId":"9abe41a0","level":"info","message":"开始处理"}
{"type":"progress","runId":"9abe41a0","value":0.5}
{"type":"result","runId":"9abe41a0","data":{"converted":1},"artifacts":[{"path":"a.webp","mediaType":"image/webp","label":"转换结果"}]}
```

| type | 字段与语义 |
| --- | --- |
| ready | 可选，protocolVersion 必须为 1.0；不是成功信号 |
| log | level 必须为 debug/info/warn/error，message 为文本 |
| progress | value 为 0–1 有限数值，单调不减；可附 message，当前 UI 显示百分比 |
| result | 成功终态，至多一个；可含任意 JSON data 和 artifacts 数组 |
| error | 失败终态，至多一个；必须有文本 code 与 message，可附 details |

result 与 error 互斥，不允许重复或冲突。普通 log level=error 不等于 error 终态；工具应明确发送 error 并非零退出。未知事件在校验 runId 后忽略。空 stdout 行、无效 JSON、错误 runId、无效进度等均会终止任务并报告协议错误。

artifacts 每项必须包含非空 path，且为 outputDir 内相对路径。不允许绝对路径、驱动器前缀、`..` 逃逸或重解析点。mediaType、label 为可选元数据。当前宿主验证路径并保留事件文本，不提供自动打开／下载产物功能，不保证工具确实创建了所声明的文件。

输出限制：stdout 单行最多 1 MiB UTF-8；stdout 与 stderr 合计最多 10 MiB；单行字符数也有上限。UI 与结果只保留最近 16,384 个字符，因此大结果会被截断展示；需要完整内容时，工具应写入 outputDir。进度更新最多每 100ms 发送至 UI 一次。超限后终止任务，不继续无限缓存。

## 6. 生命周期与进程管理

普通程序：启动成功返回 started 与 PID，不等待 GUI 退出，不收集 stdout/stderr，不将已启动解释为任务成功完成；关闭工具箱不会关闭普通程序。

协议程序：running → succeeded / failed / cancelled / timed_out。只有唯一有效 result、无 error 且进程退出码 0 才视为成功。缺失 result 即使 exit 0 也失败；发送 result 后非零退出仍失败。常用退出码为 0 成功、1 一般错误、2 参数错误、3 权限错误，任意非零值均失败。

当前宿主一次运行一个协议任务，运行期间禁止切换、排序、导入或重复启动。默认超时 120 秒；可点击“取消运行”。取消、超时、输出错误、根进程退出或宿主关闭时使用 Windows Job Object 终止受控任务及其子进程。当前采用直接终止，不提供 POSIX 信号、3 秒优雅退出或 stdin 双向取消命令；工具应避免依赖退出钩子完成唯一一次数据提交。工具不应在返回 result 后遗留后台任务。

进程启动与加入 Job 之间存在短暂窗口；此机制面向协作工具，不是恶意进程隔离。启动失败、工作目录错误或 Job 分配失败必须返回失败信息，不假装完成。任务无自动重试、队列、后台恢复或累计历史。

## 7. 能力与信任

capabilities 允许 `filesystem.read`、`filesystem.write`、`network`、`clipboard.read`、`clipboard.write`，不得重复。导入预览展示这些能力，工具声明不代表 OS 已授权或提供隔离。

所有工具以当前用户身份运行，没有管理员提权流程、权限代理或操作系统沙箱。工具可以产生当前用户拥有权限的系统副作用；tools/ 不比其他目录更可信。只启动可信程序。路径检查与环境过滤是宿主自身的边界校验，不是对任意可执行程序的行为限制。

宿主在启动时验证保存的协议原文与磁盘文件一致；变化后要求重新导入。此检查不验证二进制签名或阻止执行文件在导入后被替换，也不能消除文件检查与启动之间的竞态。分发签名和更新机制暂不在 MVP 中。

## 8. 版本、兼容与非目标

协议版本 major.minor，破坏兼容变更升级 major。当前精确接受 1.0，不猜测解释未知版本；工具自身 version 独立演进。未识别的扩展字段允许存在，但不授予能力。Windows 以外的平台、脚本入口、自动发现、远程市场、登录、更新、分类、搜索、流程编排都不属于当前桌面产品范围。

## 9. 开发验收清单

1. 普通 .exe 无需规范即可导入；确认工具自身能正常启动。
2. 增强工具从 UTF-8 stdin 读取唯一请求，验证 protocolVersion、toolId 与参数类型。
3. stdout 仅 JSONL，每条含正确 runId，普通诊断放 stderr。
4. 成功返回一个 result + exit 0；失败返回 error + 非零退出。
5. file／directory 参数与中文、空格、引号必须正确处理。
6. 产物写入 outputDir，artifacts 使用安全相对路径。
7. 保持输出有界，取消或直接终止时避免损坏已有文件，推荐临时文件加原子替换。
8. 不依赖宿主 API 密钥、shell 插值或后台存活。
