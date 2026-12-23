# Antigravity Text Drag | Windows 文字快捷拖拽

[English](README.en.md) · MIT License · v1.1.1 · Windows x64

<img src="assets/icon.png" alt="Antigravity Text Drag" width="96" />

**让选中的文字像文件一样拖到 Antigravity 对话框里。** 这是一个非官方、轻量的 Windows 本地托盘助手。它为 Google Antigravity Desktop 添加选中文字的快捷拖放，并在部分原生文字拖放未生效的情况下尝试补救。不需要修改 Antigravity 安装文件，不需要 API 密钥，不自动发送消息。

## 为什么做这个项目？

从网页、编辑器、文档或其他 Windows 应用中选取代码、报错或提示词时，有时将选中文字直接拖入 Antigravity 的原生消息输入框，光标显示可放下，但草稿没有变化。反复复制、切换窗口、粘贴会打断工作流。这个工具提供一个低干扰的快捷方式，同时保留用户对最终消息的发送权。

## 功能

| 功能 | 行为 |
|---|---|
| 普通文字拖放补救 | 选中文字并拖入 Antigravity 原生消息输入框；仅在识别出源选区且检查草稿未变化时尝试一次粘贴。 |
| 快捷文字卡片 | Ctrl+Alt+D 读取当前选区，弹出浮动文字卡片，可直接拖放。 |
| 手动复制兼容模式 | Ctrl+C 后按 Ctrl+Alt+Shift+D，从剪贴板取出本次主动复制的文字。 |
| TXT 附件 | 在浮动卡片中拖动「拖入 TXT」，生成 UTF-8 TXT 文件作为附件；不修改原文。 |
| 开机自启 | 从托盘菜单勾选或取消「开机自启（Windows 登录时）」，当前用户生效。新安装默认关闭。 |
| 托盘控制 | 可关闭自动补救，仍保留手动卡片、复制和 TXT 功能。 |
| 保留草稿与剪贴板 | 补救前检查草稿、目标和输入焦点；尝试恢复原剪贴板，不主动重试或自动发送。 |

## 安装

### 方法 A：直接运行（推荐）

1. 从本仓库的 [bin/AntigravityTextDrag.exe](bin/AntigravityTextDrag.exe) 下载 Windows x64 可执行文件，或下载整个仓库 ZIP 后解压。
2. 可先用 SHA-256 核对文件（见 [SHA256SUMS.txt](SHA256SUMS.txt)）。
3. 双击运行。程序在 Windows 右下角通知区域显示图标；如果图标被折叠，展开托盘。
4. 打开本机 Google Antigravity Desktop，选中一段非敏感测试文字，尝试拖入消息输入框。
5. 如需退出，在托盘菜单选择退出。

程序未做 Authenticode 代码签名。请从本项目仓库下载并核对哈希，或使用源码自行编译。无需以管理员身份运行。不要关闭 Windows 安全功能来运行此工具。

### 方法 B：以本地 Sidecar 插件运行（可选）

Windows 托盘助手可以通过 Antigravity 的本地 Sidecar 机制启动。安装前请确认官方 Antigravity CLI（`agy`）已安装且正常运行，并退出手动启动的助手。

下载并解压整个仓库，在 PowerShell 中进入解压目录：

```powershell
.\Install-Sidecar.ps1
```

脚本将助手复制到当前用户的本地应用数据目录，并用当前用户的真实路径生成配置，调用官方 CLI 验证和安装。若发现同名插件或安装目录已存在，会停止而不会覆盖。仅需独立运行时不必安装 Sidecar。

查看插件：`agy plugin list`。禁用：`agy plugin disable windows-text-drag`。卸载：先退出托盘助手，再运行 `agy plugin uninstall windows-text-drag`；脚本创建的版本目录可在确认不再使用后手动移除。详见 [Google Sidecar 文档](https://antigravity.google/docs/sidecars/)。

## 怎样使用

### 直接拖动普通文字

1. 在源应用中先选中文字，再按住已选中的文字拖动。
2. 把它拖到 Antigravity 的消息输入框中并松手。
3. 如果原生输入框已接受文字，助手通常无需干预；如果草稿没有改变且安全条件满足，助手将尝试补救。
4. 检查草稿后，按自己的意愿发送。

### 快捷卡片

| 快捷键 | 用途 |
|---|---|
| Ctrl+Alt+D | 从当前可访问选区获取文字并展示卡片 |
| Ctrl+C → Ctrl+Alt+Shift+D | 兼容不提供可访问选区的源应用 |
| 托盘右键 | 开关自动补救、打开 TXT 文件夹、退出 |

若源应用不提供可访问选区、快速拖放被漏检或文字卡片未被原生输入框接收，可以使用「复制文字」后 Ctrl+V，或使用 TXT 附件。

## 开机自启（可选）

先把 EXE 放在长期使用的位置，再右键通知区域图标，勾选「开机自启（Windows 登录时）」。取消勾选即可关闭。仅添加或移除本应用当前用户的 Windows Run 项，不需要管理员权限，不修改其他启动项；同名条目指向其他安装路径时会拒绝覆盖。Windows 任务管理器也可能单独禁用启动项。若以后移动 EXE，请先关闭自启，再在新位置开启。卸载前关闭自启。

Sidecar 启动与 Windows 自启可同时使用，单实例锁会阻止两个助手同时运行。

## 技术原理

项目使用 C# / WinForms、Windows UI Automation 和本地剪贴板。

1. 35 ms 的计时器只观察左键状态、鼠标位置和候选拖动；不会安装全局键盘钩子。
2. 仅当拖动进入已识别的 Antigravity 进程时，尝试读取起点所在的选中范围。
3. 使用可访问性控件名称 `Message input` 识别目标，通过 ValuePattern、TextPattern 检查草稿、选择状态和输入焦点。
4. 原生拖放完成后等待并核对草稿是否发生变化；不变时，在确认焦点后尝试一次原生 Ctrl+V。
5. 若结果不确定，保留手动卡片或提示；不再次尝试，也不触发 Enter。

该实现是外部辅助，不是 Antigravity 原生输入框的官方拖放扩展，也不使用 CDP 注入、浏览器 DOM 修改或客户端补丁。

## 隐私、兼容性与边界

- 无账号登录、网络上传、遥测服务或 API 调用。助手不主动发送聊天消息。
- 自动补救仅在候选拖动达到目标后读取源应用提供的选区；密码控件被跳过。用户按快捷键时显式获取选区或剪贴板文字。
- 普通选区仅在内存中处理；用户明确使用 TXT 功能时才写入 `%LOCALAPPDATA%\AntigravityTextDrag\Attachments`。这些附件不会自动清除；不需要时可自行删除。
- 补救会临时使用 Windows 剪贴板并尝试恢复之前的内容。如果系统剪贴板历史已打开，临时文字仍可能进入 Windows 剪贴板历史。不要用敏感文本进行测试。
- 已在 Windows x64 + Antigravity Desktop 2.43.0 环境进行合成测试。对其他版本、ARM64、自定义安装位置、所有源应用或极快拖动不作兼容保证。
- 目标为默认安装路径 `%LOCALAPPDATA%\Programs\antigravity\Antigravity.exe`，且需要唯一可读的消息输入框。若目标控件变化、源选区不可读或候选拖动不成立，会安全跳过。
- 支持最长 262,144 字符的文字处理；不会自动拆分长文字。
- **实验性功能**：1.1.0 通过目标 ValuePattern 判断草稿变化，某些多段落富文本编辑器的可访问性值可能不完整。不能保证所有情况下准确识别原生成功或失败；重要草稿建议先关闭自动补救，使用显式卡片或手动复制。不要在含重要未保存草稿的窗口内首次试用。
- 本版本是文字拖放 1.1.1；不包含原图模式、图像压缩修改或任何账号/额度功能。

## 从源码编译

要求 Windows x64、PowerShell，以及系统的 .NET Framework 4.x / C# 编译器（通常由 Windows 提供）：

```powershell
.\Build.ps1
```

输出 `build\AntigravityTextDrag.exe`，脚本会运行 `--self-test`。主要源码：`src/AntigravityTextDrag.cs`（卡片、托盘与入口）和 `src/DropRecovery.cs`（防护式自动补救）。1.1.1 基于文字拖放 1.1.0，增加应用图标和自启开关，新增 Startup.cs；不含原图模式。安装脚本和文档已同步更新。

## 测试与问题反馈

- 内置自检覆盖 Unicode 拖放、TXT 文件载荷、成功/失败判断、目标变化、选区和修饰键防护、追加及换行归一化。
- 在 Antigravity 2.43.0 中使用合成样例验证中文、多行文字、Emoji，以及空白与已有草稿的插入；未发送测试消息。
- 若遇到问题，请在 Issues 附上 Antigravity 版本、Windows 版本、源应用名、重现步骤和脱敏截图。不要提交聊天全文、私人路径、剪贴板内容、账号凭据或密钥。

## 许可与声明

本仓库代码采用 MIT License。项目是独立社区工具，与 Google、Google Antigravity 无官方隶属或背书关系；Google Antigravity 的名称和商标归相关权利人所有。
