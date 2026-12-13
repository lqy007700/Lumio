<div align="center">

# Lumio

**在 Windows 托盘里调亮度，一键切换办公、游戏、影音和夜间场景。**

[Full 完整版安装包](https://github.com/lqy007700/Lumio/releases/latest/download/Lumio-Setup-x64.exe) · [Lite 轻量版安装包](https://github.com/lqy007700/Lumio/releases/latest/download/Lumio-Lite-Setup-x64.exe) · [版本说明与校验文件](https://github.com/lqy007700/Lumio/releases/latest) · [反馈问题](https://github.com/lqy007700/Lumio/issues)

Windows 10 / 11 x64　·　简体中文　·　Full / Lite 功能相同　·　[MIT](LICENSE)

<img src="docs/images/office.png" width="45%" alt="浅色面板，办公场景下亮度为 54%"> <img src="docs/images/scene-night.png" width="45%" alt="深色面板，夜间场景下亮度为 10%">

</div>

点击任务栏右侧的橙色太阳，拖动滑块，山景会从星夜过渡到日出。调好后点一下窗口外，面板就会收起。Lumio 在本机运行，无需账号，常亮到期也不会弹窗或响铃。

## 安装与首次使用

**不确定选哪个？下载 Full 完整版。** 两个版本的界面、插画和功能完全相同。已安装 .NET 10 桌面运行时（x64）的电脑可以选择 Lite，减少约 92% 的安装包下载量。

| 版本 | 安装包 | 便携包 | 运行环境 |
| --- | --- | --- | --- |
| **Full 完整版** | [约 75 MB](https://github.com/lqy007700/Lumio/releases/latest/download/Lumio-Setup-x64.exe) | [约 74 MB](https://github.com/lqy007700/Lumio/releases/latest/download/Lumio-Portable-x64.zip) | 自带运行时，可离线安装 |
| **Lite 轻量版** | [约 6.2 MB](https://github.com/lqy007700/Lumio/releases/latest/download/Lumio-Lite-Setup-x64.exe) | [约 4.2 MB](https://github.com/lqy007700/Lumio/releases/latest/download/Lumio-Lite-Portable-x64.zip) | 需要 [.NET 10 Desktop Runtime x64](https://dotnet.microsoft.com/download/dotnet/10.0) |

- 安装包默认安装到当前用户的 `%LOCALAPPDATA%\Programs\Lumio`，创建开始菜单入口，桌面快捷方式可选。便携包解压到固定目录后运行 `Lumio.exe`。文件名带 `-Lite-` 的是轻量版。GitHub 自动生成的 `Source code` 压缩包供开发使用。
- Lite 安装器会先检测运行环境。若无法启动，可以选择打开微软官方下载页，安装 **.NET Desktop Runtime 10.x 的 Windows x64 版本** 后重新运行安装包，或直接改用 Full。Lite 的标注体积不包含额外下载的运行时。
- 两个安装版共用一个安装位置。先从托盘退出，再运行另一版的安装包即可切换，原有场景与偏好会保留。
- 打开 Lumio 后，在任务栏右侧找到太阳图标。如果看不到，请展开隐藏图标。左键打开或收起面板，右键进入设置。开机启动默认关闭。

发布文件目前没有代码签名，Windows 可能提示发布者未知。请从本仓库的 [Releases](https://github.com/lqy007700/Lumio/releases) 下载，在下载目录用 PowerShell 核对文件与同一版本 `SHA256SUMS.txt` 中的哈希值。

```powershell
Get-FileHash .\Lumio-Setup-x64.exe -Algorithm SHA256
```

## 面板操作

| 想做什么 | 如何操作 |
| --- | --- |
| 调整亮度 | 拖动滑块或按方向键。在山景上滚动鼠标，每格调整 2 个百分点。点击两端的太阳，每次调整 5 个百分点。 |
| 选择显示器 | 点击左上角的显示器名称。亮度只作用于选中的屏幕。 |
| 开启护眼模式 | 打开护眼开关，点击「暖色强度」调节所有屏幕的暖色滤镜。 |
| 临时保持常亮 | 选择 15、30、60、120 分钟或持续开启。到期后静默恢复系统电源策略，不会主动关屏。退出应用也会解除常亮。 |
| 关闭显示器 | 倒计时结束后关闭所有屏幕并结束本次常亮。可设 3、5、10 秒，按 Esc 可取消，移动鼠标或按键可唤醒。 |
| 调整外观或退出 | 点击齿轮选择浅色、深色或跟随系统。在设置底部选择「退出 Lumio」可完全退出。 |

## 一键场景

<img src="docs/images/scene-editor.png" align="right" width="32%" alt="场景编辑器，可设置名称、图标、亮度、暖色与常亮时间">

把鼠标停在场景上查看预设，单击应用。手动微调不会改写预设，橙色小点表示当前参数与预设不同。再次单击可恢复预设并重新计时。

| 默认场景 | 亮度 | 暖色 | 常亮 |
| --- | ---: | ---: | ---: |
| 办公 | 54% | 20% | 关 |
| 游戏 | 72% | 关 | 30 分钟 |
| 影音 | 44% | 关 | 30 分钟 |
| 夜间 | 10% | 60% | 关 |

右键单击场景或聚焦后按 `Shift + F10` 编辑，保存后下次点击生效。通过「设置 → 编辑场景与排序」调整四个位置。场景组合的是 Lumio 自身的控制项，不切换显示器内置的电竞、ECO 或 HDR 模式。

<br clear="both">

## 兼容性与常见问题

**关屏后几秒又亮了怎么办？** 先试试「设置 → 关屏兼容模式」。开启后，Lumio 会在面板收起约 400 毫秒后广播一次关屏命令，不自动重试。等待期间如果检测到新输入或重新打开面板，会取消发送。这个选项会自动保存，关屏方式参考了 [LumiBar](https://github.com/rodvay/LumiBar)。

默认模式下，若 Windows 在发出关屏请求后 5 秒内报告屏幕已关闭又亮起，且未检测到新输入，Lumio 会静默重试一次。两种模式都会等亮度调节完成再关屏。若仍反复亮屏，请检查其他程序是否正在请求保持屏幕常亮。

**为什么显示「软件调光」？** 笔记本内屏通过 WMI 调光，外接屏优先通过 DDC/CI 调节背光。请先检查显示器菜单中的 DDC/CI 开关。如果经过扩展坞或转接器，可尝试直连电脑。复制显示模式也可能无法单独控制每块屏幕。

**软件调光有什么限制？** 软件调光通过黑色遮罩降低视觉亮度，无法提高物理背光。100% 表示无遮罩，0% 时最多遮暗 75%。暖色和调暗滤镜可能出现在截图中，也可能无法覆盖独占全屏或受保护的视频。退出后滤镜消失，写入硬件的亮度会保留。

**如何在线升级？** 从 v0.3.0 起，打开「设置 → 检查更新」。有新版时可查看版本号和下载大小，点击「更新并重启」后，Lumio 会下载对应的 Full 或 Lite 安装包并校验，再在原目录更新。便携版只替换 `Lumio.exe`，请保留这个文件名。下载时可取消，收起面板后可从设置查看进度。升级会保留场景和偏好设置，结束本次常亮。

**会自动联网吗？** 只有主动检查或下载更新时才会访问 GitHub。没有定时检查或更新弹窗。更新清单和安装包均来自本项目的 GitHub Releases，客户端会核对文件大小、SHA-256 和版本号。哈希用于检查完整性，发布文件目前没有代码签名。

**旧版怎么升级？** v0.2.x 需要手动升级一次。先从托盘退出 Lumio，安装版直接覆盖安装，便携版解压后替换原目录里的 `Lumio.exe`。无需卸载。

**如何卸载？** 安装版可通过 Windows「设置 → 应用」卸载。便携版关闭开机启动后退出，删除解压目录即可。移动便携版目录前请关闭开机启动，在新位置重新启用。

**设置保存在哪里？** 两个版本共用 `%LOCALAPPDATA%\Lumio\settings.json`，卸载时保留。想重置偏好，可在退出后备份并移走该文件。启动时会重新读取硬件亮度，恢复护眼设置，不自动套用场景或开启常亮。

## 从源码构建

需要 Windows x64 和 [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)。在仓库根目录运行以下 PowerShell 命令。

```powershell
dotnet build Lumio.slnx -c Release
dotnet run --project Lumio/Lumio.csproj -c Release --no-build -- --self-test artifacts/tests
Get-Content artifacts/tests/test.log
dotnet run --project Lumio/Lumio.csproj -c Release --no-build
```

自检需要桌面会话。它会读取可用显示器，短暂创建测试托盘图标和透明窗口。场景、计时和关屏使用模拟设备，测试输出位于 `artifacts/tests`，不写入真实背光、常亮或开机启动设置。
将 `--self-test` 换成 `--simulate` 可跳过真实显示器的硬件亮度读取。

### 打包与发版

安装 [Inno Setup 6](https://jrsoftware.org/isdl.php) 后运行 `./tools/package.ps1`。编译器不在默认位置时，传入 `-Iscc` 指定 `ISCC.exe` 的完整路径。传入 `-Simulate` 可跳过硬件亮度读取。脚本会校验简体中文翻译文件，分别构建 Full 和 Lite，运行自检，再将两套安装包、便携包、校验值和在线更新清单 `update.json` 写入 `artifacts/release`。两个版本都会读取清单并校验各自的安装包。

维护者发布新版本时，更新 `Lumio/Lumio.csproj` 中的版本号，添加 `docs/releases/vX.Y.Z.md`，提交后推送对应的 `vX.Y.Z` 标签。[发布工作流](.github/workflows/release.yml) 会核对版本、打包，验证缺少运行时的提示逻辑、版本切换与卸载，再创建 GitHub Release。Lite 安装包必须小于 Full 安装包的 10%。也可以在 Actions 中选择普通分支手动运行，只检查构建，不发布。

项目已包含插画资源。`index.html` 是最初的交互原型，仅在重新导出插画时需要 Node.js、Chrome 和 `playwright-core`，运行 `node tools/export-art.cjs` 即可。

## 反馈与许可

欢迎通过 [Issues](https://github.com/lqy007700/Lumio/issues) 提交兼容性反馈。请附上 Windows 版本、显示器型号、连接方式、是否启用 DDC/CI 以及复现步骤。请先遮挡截图中的个人信息，无需提供设备序列号或完整配置文件。

Lumio 使用 [MIT 许可证](LICENSE)。发行包中附带运行时和依赖的许可及第三方声明。
