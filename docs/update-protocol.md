# 工具版本检查与 GitHub 自动更新规范

这是 Mini Tool Protocol 1.0 的兼容扩展。普通 .exe 无需实现本规范仍可导入；实现后可提供自己的版本检查、下载提示和自动更新。当前工具箱、NearDesk、磁盘监控和黑鲨工具共享 `shared/Updates/` 的实现，不要求第三方工具使用同一语言。

## 用户行为

每个程序都有“版本与更新”入口，显示当前版本与 GitHub 检查状态。检测到较新稳定版时提示下载，允许手动“下载并在退出后更新”。自动检查默认开启，只在启动时检查是否距上次尝试已满 24 小时，不定时轮询；手动检查可绕过间隔。自动下载和安装默认关闭，用户在更新窗口勾选后才启用。

开启自动更新后，程序发现新版会后台下载、校验并准备更新，正常退出后自动替换程序文件；不会强制关闭正在使用的程序，不自动重启。重新打开即运行新版。关闭设置后不影响已经准备好的安装计划，需要保留当前版本时请在下载前关闭自动更新。当前仅提供稳定版 `major.minor.patch`，不支持预发布或自动降级。

网络失败、404、限流、无效清单、无法解析版本，都表示“无法确认最新版本”，不能显示“已是最新版”。自动检查失败不阻止程序启动；手动打开更新窗口可查看错误并重试。没有账号登录、遥测或需要用户 GitHub Token 的读取请求。

## 工具声明

协议工具可在 mini-tool.json 中增加：

```json
{
  "updates": {
    "provider": "github",
    "appId": "blackshark-cooler",
    "repository": "dyou-hub/mimi_toolbox",
    "manifestPath": "updates/blackshark-cooler.json",
    "currentVersion": "1.1.0",
    "mode": "shared",
    "autoCheck": true,
    "autoUpdate": false
  }
}
```

`mode=shared` 表示工具自身和工具箱都可以主动检查与更新；`toolbox-managed` 表示由工具箱提供入口；`self-managed` 表示只由工具自身管理。在工具箱选中工具后点击“检查版本 / 更新”，即可检查最新状态、下载与准备安装。未适配工具会明确提示没有更新信息，仍可正常启动，不误报为最新版。

自带 SDK 的普通 GUI 工具通过 EXE 旁的 update.json 或 `<程序名>.exe.update.json` 识别，同样可以在工具箱更新。宿主先验证选中工具的真实入口与声明入口一致；协议已改变时要求显式重新读取协议（ID 改变时重新导入），避免绕过原来的协议快照保护。安装前等待该工具的运行进程退出，不必退出工具箱。通过启动器运行的 Python GUI 还会验证 data/gui-process.json 中的 PID 与 Windows 进程创建时间，避免只等已退出的启动器。

普通 GUI 工具可在启动器旁放置 update.json：

```json
{"provider":"github","appId":"mini-toolbox","version":"0.2.0","repository":"dyou-hub/mimi_toolbox","manifestPath":"updates/mini-toolbox.json","executable":"Mini_toolbox.exe"}
```

appId 必须稳定、互不混用；repository 是 GitHub owner/repo；manifestPath 必须在 `updates/` 内，格式为 `updates/<id>.json`。executable 为安装目录内的安全相对 .exe 路径。sidecar 的 installRoot 默认为 `.`，可为 `..`；黑鲨更新声明位于 bin/，使用 installRoot=`..`、executable=`bin/BlackSharkCooler.exe`、ownerPidFile=`data/gui-process.json`。宿主不会把相邻的其他工具更新声明用于当前选中的程序。

## 在线版本清单

客户端读取：`https://raw.githubusercontent.com/<owner>/<repo>/main/<manifestPath>`。清单不超过 64 KiB，检查超时 15 秒，JSON 深度受限。

```json
{
  "schemaVersion": 1,
  "appId": "mini-toolbox",
  "version": "0.2.0",
  "downloadUrl": "https://github.com/dyou-hub/mimi_toolbox/releases/download/v0.2.0/Mini_toolbox-Windows.zip",
  "releaseUrl": "https://github.com/dyou-hub/mimi_toolbox/releases/tag/v0.2.0",
  "sha256": "此处必须是实际更新包的64位十六进制SHA-256",
  "sizeBytes": 12345,
  "notes": "本次版本说明"
}
```

上例 SHA 为说明占位符，不能直接作为真实清单使用；`updates/*.json` 由打包脚本用实际 ZIP 自动生成。Schema 为 `docs/update-release.schema.json`。

必须校验 appId 与本地登记相同；版本按三段整数比较（1.10.0 > 1.9.9），只下载严格更新的版本。downloadUrl 必须指向同一 repository 的 GitHub Releases ZIP；releaseUrl 必须为该仓库发布页，不允许跳转到其他仓库、HTTP、带用户信息或非 GitHub 下载地址。

网络重定向仅接受 GitHub 官方下载域名，最多 5 次；下载超时 5 分钟、单包最多 256 MiB。下载后的字节数必须与 sizeBytes 一致，并通过 SHA-256；失败时删除暂存，不能执行或替换任何现有文件。SHA-256 用于完整性校验，信任根仍然是 HTTPS 与配置的 GitHub 仓库，不等同于代码签名或对仓库被接管的防护。

## 更新包布局

ZIP 使用安装根目录相对路径，不额外包一层目录，包含 `update-package.json`：

```json
{"schemaVersion":1,"appId":"mini-toolbox","version":"0.2.0","executable":"Mini_toolbox.exe","files":{"Mini_toolbox.exe":"该文件的SHA-256","MiniToolbox.Updates.dll":"该文件的SHA-256"}}
```

每个 ZIP 文件必须存在于 files 中，入口必须存在于 files 中。身份、版本、入口、整包哈希与逐文件哈希都必须匹配。禁止重复文件名、绝对路径、驱动器前缀、反斜杠路径、点路径、`..`、尾随空格／点以及符号链接／junction。最多 5,000 项、单文件最多 128 MiB、声明解压总量最多 512 MiB。自带打包脚本只写入普通文件条目。

用户数据不能进入替换清单：`data/`、`tools/`、`.venv/`、`bin/sensors/`、`runtime.json`、`catalog.json` 与 `.bak`。包内出现这些路径时拒绝更新。未知的旧程序文件不会自动删除，避免误删用户放置的内容。

## 安装生命周期

1. 下载到 `%LOCALAPPDATA%/Mini_toolbox/updates/<appId>/staging/<id>/`。
2. 校验包与文件清单，预解压到暂存目录，不修改运行中的程序。
3. 将当前本地更新助手和库复制到暂存目录，助手不依赖安装目录内仍被占用的 DLL。
4. 记录当前进程 PID 和启动时间；助手等待该进程退出，避免误等待复用 PID。
5. 安装前重新校验包；逐文件备份并替换，失败时恢复已经替换的文件。
6. 保留 result.txt、备份和暂存以供诊断；用户重新启动程序，不自动发起提权或重启。

黑鲨程序的 GUI 由 Python 进程长期运行，其启动器检查更新时必须传入 GUI 的 PID；仅等待短命启动器退出是不正确的。黑鲨关闭主窗口通常是收起到托盘，必须通过托盘“退出并恢复设备配置”完全退出后才安装，温控保护继续使用原有退出恢复流程。更新包不包含 Python、个人 runtime.json 或第三方传感器组件，依赖已有环境。

安装不是跨多个文件的文件系统事务。应用内错误会尝试回滚，但断电、强制杀死助手或外部同时修改文件仍可能留下部分状态；保留备份与重新解压发布包用于恢复。安装目录只读、程序文件被别的进程占用或权限不足时显示失败，不静默以管理员身份绕过。更新代码以当前用户权限执行。

## 适配已有与第三方工具

- 工具箱：窗口顶部更新入口，启动时按间隔检查。
- NearDesk：侧栏更新入口，保留其设备、证书和密码数据目录。
- 磁盘监控：窗口顶部更新入口，退出后安装，不改变监听行为。
- 黑鲨工具：运行状态页更新入口，启动后调用一次短生命周期版本检查器；没有常驻更新进程。
- 其他普通工具：不适配时仍可启动；提供匹配的 sidecar 或在协议声明 mode=shared / toolbox-managed 后，可通过工具箱主动检测与更新，也可采用 shared/Updates 源码自行检查。不能声称任意未改造的 .exe 已自动获得更新能力。

更新偏好位于 `%LOCALAPPDATA%/Mini_toolbox/updates/<appId>/settings.json`，各程序互相独立。旧版未内置更新器的二进制需先手动安装一次此版本，之后才可自动检查和更新。

## 发布流程

更新本地 update.json 中的版本 → 构建与测试 → `npm run updates:package` → 审核生成的 `updates/*.json` 和四个 ZIP → 提交源码与清单到 main → 在对应 GitHub Release 上传相同 ZIP。不得在计算哈希后重新打包或改写同名附件；重新打包必须重新生成并提交清单。

`scripts/package-github-updates.ps1 -Tag v0.2.0` 生成真实清单和 `release/github-assets.json`。发布包只收集显式程序文件与源码资源，不包含本机运行数据、凭据、虚拟环境或测试结果。新客户端只在清单和附件均可读且校验一致时准备安装。

单独发布某个工具时可指定 `-AppId`，例如 `scripts/package-github-updates.ps1 -AppId neardesk -Tag v1.3.0 -SkipBuild`；此时只更新所选工具的 ZIP 和版本清单，其他工具的下载地址保持不变。发布脚本支持 `-Title` 和 `-NotesFile`，可为单工具发布提供对应标题与更新说明。发布前仍需提交源码及清单、推送 main，并确认上传附件与清单的哈希一致。
