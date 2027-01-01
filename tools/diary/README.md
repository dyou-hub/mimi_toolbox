# 拾日

解压完整的 Diary-Windows.zip，在 Mini_toolbox 中导入 Diary.exe。选中拾日后点击“检查版本 / 更新”。也可以运行 `Diary.exe --update`。

日记保存在默认浏览器的本地数据库中。请在原目录更新，继续使用同一浏览器和配置文件。手机和电脑的日记分别保存。

手机端安装 Diary.apk。点击左上角返回日记列表，再点“检查更新”。下载后按系统提示授权并覆盖安装。日记正文和长图只显示日期，导出文件名示例为 `2026-12-31.png`。

Windows 打包命令为 `./scripts/package-github-updates.ps1 -AppId diary -Tag diary-v0.3.1`。Android 构建使用 diary-demo/build.ps1 和 Android SDK 35。升级时沿用原签名密钥，递增 versionCode，更新版本号及两份清单。先发布 APK 和 ZIP，再推送 updates 下的清单。
