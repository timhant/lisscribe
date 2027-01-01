# 聆书 · Lisscribe

Windows 纯离线中文语音输入。按住热键说话，松手即上屏。

[![CI](https://github.com/timhant/lisscribe/actions/workflows/ci.yml/badge.svg)](https://github.com/timhant/lisscribe/actions/workflows/ci.yml)
[![许可：MIT](https://img.shields.io/badge/许可-MIT-blue.svg)](LICENSE)
![Windows x64](https://img.shields.io/badge/平台-Windows%20x64-lightgrey)

![用法示意：按住热键说话，松手，文字上屏](docs/images/usage.gif)

## 特点

- **离线**：识别全在本机 CPU，运行不联网。
- **通用**：凡可打字之窗口皆可用。
- **私密**：不存录音，听写文字不落盘、不入日志。
- **免装**：解压即用，无须另装 .NET。
- **转写**：录音文件可转为带时间之 txt。

仅支持 Windows x64，无实时字幕。

## 上手

于 [Releases](https://github.com/timhant/lisscribe/releases) 择一包：

| 包 | 体积 | 内容 |
| --- | --- | --- |
| `…-win-x64-sense-voice.zip` | 约 216 MB | 程序与默认模型，**多数人宜选** |
| `…-win-x64-qwen3.zip` | 约 869 MB | 程序与高精度模型 |
| `…-win-x64.zip` | 约 63 MB | 仅程序，模型依 `models\README.txt` 自取 |

1. 解压，运行 `Lisscribe.App.exe`。
2. 按住 `Ctrl + Alt + Space` 说话，松手上屏。

屏幕右下角示其状态：

![悬浮条：录音中、倒数、识别中、转写中](docs/images/overlay.png)

程序驻于托盘，右键可开设置、转写录音、暂停热键、查看日志。

| 改热键 | 改上屏方式 |
| --- | --- |
| ![设置窗热键页](docs/images/settings-hotkey.png) | ![设置窗上屏页](docs/images/settings-output.png) |

上屏方式默认「模拟键入」，可改「剪贴板粘贴」。Windows Terminal、VS Code 等含终端之程序，一律用粘贴，以防丢字。

## 模型

| | SenseVoice（默认） | Qwen3-ASR 0.6B |
| --- | --- | --- |
| 体积 | 229 MB | 982 MB |
| 单次录音上限 | 60 秒 | 25 秒 |
| 5 秒语音出字 | 约 0.3 秒 | 约 3 秒 |
| 转写 1 小时 49 分录音 | 约 3 分半 | 约 21 分钟 |
| 中文数字转阿拉伯数字 | 模型自带 | 程序转换，覆盖稍窄 |
| 粤语、中英混说、嘈杂 | 弱 | 强 |

耗时为一机实测，因机而异。

取高精度模型：

```powershell
powershell -ExecutionPolicy Bypass -File scripts\fetch-models.ps1 -Engine qwen3
```

再于设置中将「识别引擎」改为「Qwen3-ASR（高精度）」，重启生效。

模型置于程序旁：

```
models\sense-voice\{model.int8.onnx, tokens.txt}
models\qwen3-asr\{conv_frontend.onnx, encoder.int8.onnx, decoder.int8.onnx, tokenizer\}
```

欲置他处，可改设置之「模型目录」，或设环境变量 `LISSCRIBE_MODEL_DIR`，后者优先。

## 转写录音

右键托盘，选「转写音频文件…」。每段一行，行首为时间：

```
[00:00:00] 大家好，今天我们先过一下上周的进度。
[00:00:19] 第一件事是……
```

- **格式**：m4a、mp3、wav、wma、aac。Windows N 版须先装 Media Feature Pack。
- **存处**：默认 `transcripts\`，可于设置中更改。
- **其间**：热键不录音，可随时取消，不留残件。
- **所限**：不分说话人，不出 srt。远离话筒或众人同语之处，识别欠佳。

## 构建

须装 [.NET 10 SDK](https://dotnet.microsoft.com/download)。

```powershell
powershell -ExecutionPolicy Bypass -File scripts\fetch-models.ps1   # 取模型
dotnet run --project src/Lisscribe.App                              # 运行
powershell -ExecutionPolicy Bypass -File scripts\publish.ps1        # 打包至 dist\
```

## 许可

代码为 [MIT](LICENSE)，识别引擎 [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx) 为 Apache-2.0。模型权重另有许可：

- **SenseVoiceSmall**：[FunASR 模型开源协议 v1.1](licenses/FunASR-MODEL_LICENSE.txt)，乃自定义条款，非 MIT 亦非 Apache。可再分发，须注明出处与作者，并保留模型名。留意 §4.2：诋毁该软件即视为放弃许可。§6：协议可由权利人单方修订，自动生效。
- **Qwen3-ASR-0.6B**：[Apache-2.0](licenses/Apache-2.0.txt)。

余者见 [第三方组件声明](THIRD-PARTY-NOTICES.md)。
