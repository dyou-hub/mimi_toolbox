# 随声翻译

Android ARM64 麦克风听译，支持英语和日语转中文。AudioRecord 采集手机麦克风音频，Whisper Tiny 在本机识别原文，Hy-MT2 在本机生成和修订中文字幕。

## 安装

1. 从 [发布页](https://github.com/dyou-hub/mimi_toolbox/releases/tag/live-translate-v1.3.0) 下载并安装 LiveTranslate.apk。
2. 从 [模型仓库](https://huggingface.co/febilly/Hy-MT2-1.8B-StreamRevise-v4-GGUF) 下载 Hy-MT2-1.8B-StreamRevise-v4-Q4_K_M.gguf。
3. 在应用内选择「导入模型」。复制模型需要约 1.1 GB 额外空间。
4. 模型就绪后选择语言，点击「开始听译」并授予麦克风权限。音量条开始变化后说话。连续说话约 1.25 秒或短句停顿约 0.45 秒后开始识别。语音识别模型已包含在 APK 中。

## 远距离与多人听译

应用根据环境音量调整收音门槛，对轻声片段进行增益补偿。「远距降噪」使用设备支持的降噪效果和本地训练的轻量频谱模型。英语默认开启，日语默认关闭。听译前可手动切换。

如需只听一人，勾选「只听指定的人」再开始听译。请对方先单独说约 3 秒，出现锁定提示后继续说话。应用使用 CAM++ 声纹比对筛选片段，声纹只在进程内存中使用。重新开始听译时需重新采样。短句、重叠人声或距离过远可能导致误判。

## 更新

从 1.1.0 开始，启动时后台读取 [更新清单](../updates/live-translate.json)。当清单中的 versionCode 大于已安装版本时，点击提示即可通过浏览器下载 APK。使用同一签名覆盖安装可保留已导入模型。1.0 用户需手动安装一次。

## 构建

在本目录准备 JDK 17、Android SDK Platform 35、Windows Build Tools 35.0.0 和 [llama.cpp b13866 Android ARM64](https://github.com/ggml-org/llama.cpp/releases/tag/b13866)，分别解压到 jdk-17*、android-35、android-15 和 llama-b13866。使用原签名文件 demo.p12 并在环境变量 LIVE_TRANSLATE_STORE_PASS 中提供密码。

先执行 python get_asr.py 下载 sherpa-onnx、Whisper Tiny、CAM++ 和 Kotlin 运行库。已训练的 denoise.bin 随源码提供。若要复训，将 16 kHz 单声道浮点 WAV 文件放入 train-audio 目录，安装 NumPy 和 SciPy 并执行 python train_denoise.py。执行 python build.py 生成并验证 APK，再执行 python metadata.py 生成更新清单。发布时递增 AndroidManifest.xml 中的 versionCode 和 versionName，先上传 APK 到对应的 live-translate-v版本号 标签，再更新主分支清单。
