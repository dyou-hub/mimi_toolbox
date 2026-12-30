# 工具收纳目录

新增 [近桌局域网远程桌面](lan-desk/README.md)：支持启动授权、自定义英文密码、主屏幕与键鼠控制、右 Ctrl 释放。`npm run remote:package` 生成独立 Windows x64 ZIP；将 `lan-desk/bin/NearDesk.exe` 作为普通 GUI 工具导入即可。

新增 [黑鲨散热控制 Tool](blackshark-cooler/README.md)：保留原自定义 app 的界面和温控功能，新增小屏幕控制。执行 `npm run cooler:build` 后，将 `blackshark-cooler/bin/BlackSharkCooler.exe` 作为普通 GUI 工具导入；其 `mini-tool.json` 仅用于可选的状态查询任务。

这里用于存放你为 Mini_toolbox 开发或收集的工具。已有 [磁盘监控 demo](disk-monitor/README.md)，可执行 `npm run monitor:build` 构建，再将 `disk-monitor/bin/DiskMonitor.exe` 作为普通工具导入。桌面版首启列表仍为空；网页原型中的卡片仅为演示登记信息。

推荐每个工具独占一个子目录：`tools/<tool-id>/mini-tool.json`、`tools/<tool-id>/bin/`、`tools/<tool-id>/README.md`。普通可执行工具也可直接放入子目录，不要求协议文件。

工具不必存放在这里：外部绝对路径同样可以登记。桌面版通过“导入工具”选择 .exe 或 mini-tool.json，校验真实入口并登记，不移动、不复制、不自动扫描或执行文件。发布程序旁也会保留独立 tools/。项目 tools/ 内的程序不会被构建脚本自动打包。

协议模板位于 `docs/examples/mini-tool.json`，不是可执行工具。
