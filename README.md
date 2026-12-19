# 栖模 QiMo 1.2

栖模是用 C# 和 WPF 开发的 Windows x64 本地模型工作台。它根据可用内存、显卡和磁盘空间推荐模型，支持从 Hugging Face 和魔搭选取模型、导入 GGUF、流式对话、渲染 Markdown，以及在本机生成图片和短视频。

## 从源码运行

使用 Windows x64 和 PowerShell 7。首次构建先在项目根目录还原依赖，脚本从 NuGet 和 GitHub 下载约 34 MB，核对 SHA-256 后写入 `lib`。已有文件若校验不符，脚本会停止并保留原文件。模型权重和对话引擎需另备。

```powershell
./restore.ps1
```

**使用 .NET 8 SDK** 时运行以下命令。发布或复制时保留整个输出目录。

```powershell
dotnet build QiMo.csproj -c Release
./bin/Release/net8.0-windows/QiMo.exe
```

**构建单文件启动器** 需要 PowerShell 7.7 自带的 Roslyn、Windows .NET Framework 4.x 编译器和 .NET 8 Desktop Runtime x64。已还原依赖时可以离线构建。

```powershell
./build.ps1
./bin/QiMo.exe
```

启动器按内容摘要将组件展开到 `%LOCALAPPDATA%\QiMo\app`，用已安装的 .NET 8 桌面运行时打开窗口。可单独复制这个 EXE，目标电脑也需要该运行时。

## 第一次使用

1. 在「下载与设置」选模型目录。对话可复用 LM Studio 已安装的兼容后端，也可选择可信的 [llama-server.exe](https://github.com/ggml-org/llama.cpp/releases)，保留同目录的运行库。
2. 在「本地模型」导入单文件文本 GGUF，或在「模型推荐」选择适合本机的量化模型。点击「启动对话」。自动模式若遇到显卡兼容问题，可改用 CPU 和较短上下文。
3. 想尝试图像生成时，先停止对话模型以释放内存，进入「生图与视频」，查看并下载所需组件。分辨率、帧数和可用内存都会影响实际运行结果。

模型下载会检查物理网卡与文件来源。HF 目录查询可以经过系统代理。模型文件传输使用直连，失败时不会自动切换到代理。对话服务仅绑定本机回环地址，每次启动使用随机端口和临时密钥。设置保存在 `%LOCALAPPDATA%\QiMo\settings.json`。关闭前请复制需要保留的对话。

## 代码导览

| 文件 | 用途 |
| --- | --- |
| Main.cs、Kit.cs | 桌面窗口、推荐页、图标和配色 |
| Library.cs、Repo.cs、Chat.cs | 模型文件、下载与设置、魔搭仓库浏览和流式对话 |
| Market.cs、MarketApi.cs | 在线市场、推荐排序、限定为 HF 目录 API 的 JSON 客户端、跨平台文件匹配 |
| Machine.cs、Model.cs | 硬件读取、模型目录、内存预算和排序 |
| Direct.cs | 物理网卡识别、TLS 连接、加密 DNS、分段续传和 SHA-256 |
| Engine.cs | 启停本地 llama-server、进程清理、流式生成和临时访问密钥 |
| MarkdownView.cs | Markdig 解析 Markdown，原生 WPF 排版、代码复制与原文切换 |
| MediaPack.cs | 媒体模型、编码器和 VAE 的清单、固定版本、完整性校验值与资源估算 |
| MediaEngine.cs | 校验内置引擎，生成本地命令行参数，执行和取消图片或视频任务 |
| Studio.cs、StudioActions.cs | 生图与视频界面、组件校验与直连下载、输出预览 |

## 第三方组件

- [Markdig 0.41.3](https://www.nuget.org/packages/Markdig/0.41.3) 使用 .NET 8 版本，保留[许可文本](lib/markdig-license.txt)。Markdown 内容只映射到固定的 WPF 元素，原始 HTML 和外链图片不执行或自动加载。
- [stable-diffusion.cpp Windows x64 Vulkan 版本](https://github.com/leejet/stable-diffusion.cpp/releases/tag/master-1260-4aaf34b) 的原始归档为 lib/sd.zip。上游引擎与依赖的许可文本随归档保留。MediaEngine.Ensure 检查归档 SHA-256 后，按需展开 sd-cli.exe、DLL 和许可文本。程序不启动 sd-server。需要更新时同时核实上游摘要、CLI 参数、目标模型架构并更新 MediaEngine.Digest。
- 媒体权重只由 Direct 下载。模型和编码器的摘要及大小来自魔搭与 Hugging Face 的同名文件记录。更换模型时请复核所有组件的大小、哈希、子目录、HF 提交版本和命令行参数。组件相对模型路径为 media 子目录，和聊天模型分开。

## 调整建议

目录和文件传输相互独立。只有 MarketApi.Read 可以使用系统代理，它只读取限定大小的官方 JSON 目录，不接受文件链接。Direct.Open 对每次跳转重新检查域名、物理接口和协议。试读、下载、续传和镜像入口都必须走 Direct。新增来源时请同时更新域名白名单、持久化字段校验、来源提示和网络测试。避免在 Direct 失败后调用系统 HTTP 客户端。

内置模型记录位于 `Model.All`。增添模型时要同时更新作者及仓库路径、单文件名、精确字节数和完整 SHA-256。请保留下载时的域名与接口校验。显存和内存使用估值不代表性能基准。调试日志不要记录会话密钥、模型托管站的带签名地址或用户消息。

本版本已通过 PowerShell 单文件构建验证。SDK 构建路径尚未在同一环境中验证。
