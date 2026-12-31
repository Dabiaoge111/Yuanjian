![原笺 · 写给未来的自己。再过一年，你还会记得今天的晚风吗？](assets/letterhead.svg)

<div align="center">
  <p><strong>一款能给未来的自己寄信的 Windows 日记本。</strong><br>今天写下，选个日子拆开。读到那封信时，再给过去的自己回几句。</p>
  <a href="https://github.com/Dabiaoge111/Yuanjian/releases/latest/download/Yuanjian.exe"><img src="assets/download.svg" width="238" alt="下载 Windows 免安装版"></a>
  <p>Windows 11 x64　·　约 318 KB　·　无需注册　·　离线可用</p>
  <p><a href="https://github.com/Dabiaoge111/Yuanjian/releases/latest">发行说明与校验值</a>　 · 　<a href="docs/guide.md">使用与备份</a>　 · 　<a href="docs/english.md">English</a></p>
</div>

## 第一封信，写给一年后的你

> 再过一年，你还会记得今天的晚风吗？  
> 我沿河走到桥的另一头，发现了一家小小的面包店。后来，你带谁去过？

在随手记里点 **信封**，就能开始写信。点日历选一个日子，可以是 100 天后、下个生日，或是你在等的某一天。

[![写信时选择一年后开启，右上角显示约定日期](assets/view-calendar.svg)](assets/calendar.png)

**寄出以后**，信会留在本机的「回看 → 时光信箱」。它和日常笔记分开，未拆时也不会被随机翻出来。想提前拆信，需要再次确认。

**到了那天**，打开「待开启」，读一读当时的心情。你可以给那时的自己回信。原来的话和今天的回答会各自保留。

## 平常的日子，也可以只写一句

**随手记**　按 <kbd>Ctrl</kbd> + <kbd>Alt</kbd> + <kbd>J</kbd> 唤起小窗，写一句，按 <kbd>Ctrl</kbd> + <kbd>Enter</kbd> 保存并回到刚才的窗口。想加照片、列清单，用 <kbd>Ctrl</kbd> + <kbd>Alt</kbd> + <kbd>K</kbd> 打开完整编辑器。

**原笺簿**　还记得是哪天，就打开日历。只记得「面包店」三个字，也能搜到那篇散步清单。

**随机重逢**　没有特别想找的，就在「回看」里点「翻开一页」。一条过去的记录会在下方展开。

<p align="center"><a href="assets/shelf.png"><img src="assets/view-shelf.svg" width="49%" alt="原笺簿 · 按日期翻找"></a> <a href="assets/random.png"><img src="assets/view-random.svg" width="49%" alt="回看 · 随机重逢"></a></p>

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
