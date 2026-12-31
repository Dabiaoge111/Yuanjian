<div align="center">
  <img src="assets/mark.svg" width="76" alt="原笺图标">
  <h1>原笺 · Yuanjian</h1>
  <p><strong>随手记下今天，写给以后的自己。</strong></p>
  <p>一款常驻 Windows 托盘的中文日记本。无需注册，离线可用，日记留在本机。</p>
  <p><a href="https://github.com/Dabiaoge111/Yuanjian/releases/latest/download/Yuanjian.exe"><img src="assets/download.svg" width="238" alt="下载 Windows 免安装版"></a></p>
  <p>Windows 11 x64　·　约 318 KB　·　MIT 开源</p>
  <p><a href="https://github.com/Dabiaoge111/Yuanjian/releases/latest">发行说明与校验值</a>　 · 　<a href="docs/guide.md">使用与备份</a>　 · 　<a href="docs/english.md">English</a></p>
</div>

<p align="center"><img src="assets/mini.png" width="580" alt="迷你随手记，写下风从河面吹来，带着草木的清香。"></p>

在电脑前忙了一天，忽然想起傍晚路过河边时的风。按 <kbd>Ctrl</kbd> + <kbd>Alt</kbd> + <kbd>J</kbd>，写下一句话，按 <kbd>Ctrl</kbd> + <kbd>Enter</kbd>，回到刚才的窗口。

## 写给一年后的自己

「再过一年，你还会记得今天的晚风吗？」

点信封，选一个未来的日子。寄出的信会安静地待在时光信箱，和日常笔记分开。到那天，打开「回看」，可以给过去的自己写一封回信。

<p align="center"><img src="assets/letter-writing.png" width="780" alt="写给未来的自己，右上角显示约定开启日"></p>

## 从一条记录，回到当时的生活

| 原笺簿 · 找某一天 | 回看 · 随机翻一页 |
| --- | --- |
| [![按日历查看图文记录](assets/shelf.png)](assets/shelf.png) | [![在回看页原地翻出往日笔记](assets/random.png)](assets/random.png) |
| 按写作日期、关键词、标签或收藏查找。点开清单，看看周末想去的地方。 | 点「翻开一页」，读一条以前的记录。想说的话可以写在下面，原文和回信各自保留。 |

**还有些事，值得多写几行。** 按 <kbd>Ctrl</kbd> + <kbd>Alt</kbd> + <kbd>K</kbd> 打开完整随手记，拖进照片，写份清单，加一个 `#周末`。如果只想过段时间再看，在笔记详情里预约重读就好。

## 现在试一条

1. 下载 **[Yuanjian.exe](https://github.com/Dabiaoge111/Yuanjian/releases/latest/download/Yuanjian.exe)**，双击启动。首次可选「体验演示」，与个人空间分开。
2. 写一句话，按 Ctrl + Enter 记下。打开「原笺簿」，就能找到它。
3. 关闭窗口后，原笺仍在托盘待命。右键托盘图标可完全退出。

> 当前为未签名的 Windows 体验版，系统可能提示未知发布者。请从本仓库下载，在 PowerShell 运行 `Get-FileHash .\Yuanjian.exe`，与[发行页](https://github.com/Dabiaoge111/Yuanjian/releases/latest)的 SHA-256 核对。

## 日记跟着谁走？

日记保存在当前 Windows 用户的本地目录，**复制程序不会带走记录**。没有云同步或自动备份。请在设置中定期创建并验证加密备份，特别是升级或换机前。明文导出适合自行阅读和迁移，可能包含未拆信与照片原图。

[了解数据位置、隐私边界和恢复步骤 →](docs/guide.md)

## 从源码运行

Windows 11 x64，使用 .NET Framework 4.8、WPF 和系统 SQLite。无需还原 NuGet 包。在仓库根目录打开 PowerShell。

```powershell
.\build.ps1 -Test
.\dist\Yuanjian.exe
```

`-Test` 会运行随手记、存储和回看检查。自行编译的程序默认使用相同的本机数据目录，调试时请先在当前 PowerShell 会话设置 `$env:YUANJIAN_TEST_ID = [guid]::NewGuid().ToString('N')`，再启动程序。

从 [数据接口](src/core/Contracts.cs) 或 [应用入口](src/Program.cs) 开始阅读。[MIT 许可证](LICENSE) · [提交反馈](https://github.com/Dabiaoge111/Yuanjian/issues/new/choose)

截图均为 0.4.8 发布版实拍，内容为虚构示例。反馈时请用虚构内容，避免公开真实日记与备份。
