# 图标资源

同一套几何矢量设计，专为本项目绘制，不使用第三方品牌标志。

| 文件名 | 程序 | 图形与配色 |
| --- | --- | --- |
| toolbox | Mini_toolbox | 紫色工具盒 |
| neardesk | NearDesk | 青色双屏与双向连接 |
| disk-monitor | DiskMonitor | 绿色磁盘与事件脉冲 |
| cooler | BlackSharkCooler | 蓝色三叶风扇 |

SVG 为可编辑源设计；PNG 为 256×256；ICO 包含 16、24、32、48、64、128、256 多尺寸透明图像。`npm run icons:build` 使用本地 Windows System.Drawing 重新渲染与封装，不调用外部生成服务，不在应用运行时生成图片。

构建脚本将 ICO 嵌入 EXE。原生窗口使用程序关联图标，NearDesk 附带 app.ico，Python 控制页与托盘使用其 assets/app.ico。工具箱侧栏优先展示工具 EXE 的真实关联图标，无法提取时保留占位图形。
