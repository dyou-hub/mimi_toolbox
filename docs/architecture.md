# Mini_toolbox 架构

> 本文保留浏览器设计原型的架构记录。正式 Windows 桌面应用的 DDD、持久化和真实进程实现见 [desktop-architecture.md](desktop-architecture.md)。浏览器原型不是桌面执行层，以下模拟限制不适用于原生应用。

## 范围与决策

当前交付为前端交互 MVP，无实际工具或本地执行服务。采用模块化单体、DDD 战略边界与端口适配器结构。为保持原型可直接运行，选择原生 JavaScript ES Modules 和 JSDoc 端口，而不是引入框架或构建依赖。DDD 不依赖语言或框架；端口目前使用抽象基类约定，未来可迁移 TypeScript 接口。

## 统一语言

| 术语 | 含义 |
| --- | --- |
| Tool / 工具 | 具有稳定 ID 的登记聚合，不等同于磁盘上的程序 |
| Standard / 普通接入 | 只需启动位置，完全不要求协议 |
| Enhanced / 增强接入 | 有合法协议声明，获得自动参数表单等能力 |
| Manifest / 协议声明 | mini-tool.json，描述一个工具的契约 |
| Location / 工具位置 | 默认 tools/ 下目录或外部路径；不表示可信度 |
| Run / 运行 | 一次独立任务及其输入、状态、输出 |
| Executor / 执行器 | 运行端口的实现；当前只有模拟执行器 |

## 限界上下文与关系

```mermaid
flowchart LR
  UI[展示层] --> LIB[工具库上下文]
  UI --> RUN[执行上下文]
  LIB --> PORT[ManifestReader 公开端口]
  JSON[协议集成适配器] -.实现.-> PORT
  JSON --> MANIFEST[协议领域校验]
  STORE[浏览器仓储适配器] -.实现.-> LIB
  STORE -.实现.-> RUN
  MOCK[模拟执行适配器] -.实现.-> RUN
```

工具库拥有 Tool 聚合、登记、不重复 ID 与手动顺序规则。move 用例调整仓储集合中的相邻位置，首尾越界保持不变，新导入工具追加至末尾。协议集成上下文拥有 Manifest 校验，公开 ManifestReader 端口；适配器输出普通 DTO，作为工具库的防腐边界。执行上下文拥有 Run 聚合及运行生命周期，不导入 Tool 聚合。展示层构造执行请求快照，包含 toolId、toolName、parameters 与 values。旧版分类／收藏字段与查询用例保留兼容性，当前展示层不使用。

当前仅使用同步调用与结果 DTO，不增加没有消费者的事件总线或微服务。以后引入工具删除、并发任务与调度时，再明确事件发布和一致性规则。

## 目录分层

```text
src/
  bootstrap.js                         # 组合根
  contexts/
    tool-library/
      domain/tool.js                   # Tool 聚合与不变量
      domain/tool-repository.js        # 仓储端口
      application/tool-library.js      # 登记、查询、上下移动用例
    integration/
      domain/manifest.js               # 纯协议规则
      application/manifest-reader.js   # 对外公开契约
      infrastructure/json-manifest-reader.js
    execution/
      domain/run.js                    # Run 聚合与状态转换
      application/ports.js             # Executor / RunRepository
      application/run-tool.js          # 校验、开始、执行、记录结果
  infrastructure/
    browser-storage.js                 # localStorage 适配器
    demo-executor.js                   # 模拟执行器
    seed-tools.js                      # 演示登记数据
  presentation/
    app.js                             # 视图控制器 / DOM / 交互状态
    import-dialog.js                   # 按需创建和销毁导入弹窗
    icons.js
    styles.css
tools/                                 # 可选工具收纳目录
docs/
tests/
```

依赖只能向内：领域层无浏览器、仓储实现和应用层依赖；应用层依赖领域与抽象端口，不依赖 DOM 或具体基础设施；展示层只接收组合根注入的用例。跨上下文只允许依赖明确公开的应用契约，不直接引用彼此的聚合。`npm run check` 静态检查这些约束，包括组合根以外的具体适配器引用。

展示层只保存所选工具、运行中状态、表单输入与弹窗等临时状态。工具顺序的修改与持久化由应用层 move 用例完成，UI 不直接访问 localStorage。排序不会重置当前表单；运行期间禁用导航与重复提交。导入表单独立为 import-dialog.js，切换模式保留草稿，关闭即销毁 DOM。

## 数据、事务和失败

ToolRepository 一次读写整个工具有序登记集合，满足小型本地启动器的唯一 ID 校验与排序保存。BrowserToolRepository 使用原有 localStorage 键，兼容旧工具信息；TransientRunRepository 只在内存中保留当前一条任务，不读取或追加旧版运行历史。多窗口并发可能覆盖排序，不承诺跨窗口事务。

模拟任务先保存 running，再通过 Run.complete 或 Run.fail 更新当前任务。刷新或关闭页面会清空内存任务。当前不提供历史、取消、调度或后台恢复。未来真实执行层必须处理进程生命周期，不能将页面内的模拟状态当作进程状态。

浏览器存储禁用、损坏或容量耗尽时可能读取／写入失败；Demo 在交互层显示错误，尚未提供存储迁移与恢复界面。此限制不能带入生产宿主。

## 替换为真实执行层

1. 桌面宿主实现 Executor：不用 shell 拼接命令，参数数组启动进程、JSON 请求经 stdin 发送。
2. 实现 RunRepository / ToolRepository 的 SQLite 或文件适配器；保持端口调用契约。
3. 在宿主增加目录发现服务：用户触发扫描 tools/ 或选定目录，只登记，不自动执行。
4. 对绝对路径、符号链接、权限与能力授权在宿主边界校验；相对路径只以工具根目录解析。
5. 原子地验证 manifest 与进程身份，不信任前端传回的执行路径或参数定义。
6. 为长任务扩展异步事件／订阅端口、取消与队列；新增明确状态迁移后实现 UI。

## 验证策略

纯领域测试验证不变量、协议边界和状态机；应用测试通过内存适配器验证导入重复 ID、收藏、表单参数校验和执行失败落库。架构检查保证依赖方向。HTTP 集成测试在随机本地端口启动服务，验证入口、模块、样式、协议文件、404 和目录逃逸拒绝。无需实际可执行工具和外部服务。

精简版共 9 项测试通过，16 个模块的依赖边界检查通过。浏览器已验证深色布局、上下移动、刷新保留顺序、模拟启动完成、普通导入空名称校验与协议导入表单切换。静态资源体积通过 npm run size 检查；浏览器与未来桌面宿主的实际内存尚未测量。
