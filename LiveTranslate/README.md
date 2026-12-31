# 随声翻译

Android ARM64 麦克风听译，支持英语和日语转中文。系统语音识别提供原文，Hy-MT2 在本机生成和修订中文字幕。

## 安装

1. 从 [发布页](https://github.com/dyou-hub/mimi_toolbox/releases/tag/live-translate-v1.1.0) 下载并安装 LiveTranslate.apk。
2. 从 [模型仓库](https://huggingface.co/febilly/Hy-MT2-1.8B-StreamRevise-v4-GGUF) 下载 Hy-MT2-1.8B-StreamRevise-v4-Q4_K_M.gguf。
3. 在应用内选择「导入模型」。复制模型需要约 1.1 GB 额外空间。
4. 模型就绪后选择语言，点击「开始听译」并授予麦克风权限。系统语音服务可能需要联网。

## 更新

从 1.1.0 开始，启动时后台读取 [更新清单](../updates/live-translate.json)。当清单中的 versionCode 大于已安装版本时，点击提示即可通过浏览器下载 APK。使用同一签名覆盖安装可保留已导入模型。1.0 用户需手动安装一次。

## 构建

在本目录准备 JDK 17、Android SDK Platform 35、Windows Build Tools 35.0.0 和 [llama.cpp b13866 Android ARM64](https://github.com/ggml-org/llama.cpp/releases/tag/b13866)，分别解压到 jdk-17*、android-35、android-15 和 llama-b13866。使用原签名文件 demo.p12 并在环境变量 LIVE_TRANSLATE_STORE_PASS 中提供密码。

执行 python build.py 生成并验证 APK，再执行 python metadata.py 生成更新清单。发布时递增 AndroidManifest.xml 中的 versionCode 和 versionName，先上传 APK 到对应的 live-translate-v版本号 标签，再更新主分支清单。
