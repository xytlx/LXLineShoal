# LXLineShoal 指定文件组合搜索

**0.1.1**  调整了窗口颜色，保留原有文件和偏好设置。


[English](README.md) · [测试说明](docs/testing.md) · [版本说明](CHANGELOG.md)

从多个文件夹选取文本文件，保存这组路径，之后可反复检索。结果中包含来源、行号和前后文。

![同名日志和交接记录的英文搜索结果](docs/preview.png)

## 打开程序

1. 在带 .NET Framework 4.8 或更新版本的 Windows x64 电脑上，选择 **LXLineShoal-Windows-x64.zip**。**LXLineShoal-Source.zip** 是源码包。
2. 对照可信来源的 **SHA256SUMS.txt** 核对下载文件。在下载目录打开 Windows PowerShell，可运行 `Get-FileHash .\LXLineShoal-Windows-x64.zip -Algorithm SHA256`。
3. 选择「全部解压」，解压至本地文件夹，双击 **LXLineShoal.exe**。无需安装或管理员权限。文件未签名，Windows 可能显示警告，请先确认来源。
4. 首次打开为英文。点击右上角「简体中文」即可切换。用 English 可切回英文。程序仅记住手动选择，系统文件对话框可能沿用 Windows 的语言。

## 使用流程

- 直接拖入文件，或多次点击「添加文件」。不同目录的同名文件分别保留。
- 输入文字后按 Enter，每次都重新读取文件。需要时勾选「区分大小写」。按 Esc 取消搜索并舍弃部分结果。
- 每个命中行列一次，高亮首次出现的文字。有相邻行时，上下各显示一行。文件下方刻度标出已保留的命中位置。选中文件可筛选，点「显示全部文件」恢复。
- 「文件详情」可查看完整路径及状态。选中命中行后点击「完整上下文」或按 Enter 查看未截短的内容。
- 「保存范围」会写入 UTF-8 格式的 `.shoal` 文件，只含格式标识与完整路径。下次「打开范围」时先核对路径，再确认替换当前列表。文件移动后可移出缺失项，重新添加文件并保存范围。移出不会删除原件。
- 「导出全部」生成 UTF-8 文本报告。即使筛选了单个文件，仍导出全范围内的搜索词、完整路径、从 1 开始的行号、保留的命中行、前后文及跳过的文件。请另选新的输出文件，分享前检查警告和保留数量。
- F1 打开帮助，Ctrl+N 添加文件，Ctrl+O 打开范围，Ctrl+S 保存范围，Ctrl+F 定位到搜索框。

## 支持范围

- 最多 256 个本地固定或可移动磁盘文件，普通盘符路径少于 260 字符，路径比较忽略大小写。不遍历文件夹，不支持网络路径、重解析点和离线占位文件。
- 支持带或不带 BOM 的严格 UTF-8，以及带 BOM 的 UTF-16 小端和大端。解码错误、检测到空字符等二进制特征或读取失败时跳过整个文件。二进制判断有局限。旧编码请先转换为 UTF-8 副本。
- 每个文件最多 256 MiB，单行最多 65,536 个 UTF-16 代码单元。任一超限都会跳过整个文件。日志被占用时请先关闭写入程序或使用快照。
- 单行字面检索，搜索词最多 512 个 UTF-16 代码单元。不支持正则表达式或后台监控。
- 预览与导出最多保留 10,000 个命中行，另受约 800 万个 UTF-16 代码单元的上下文预算约束。超出后仍会继续统计并提示输出不完整，可缩小搜索范围复查。

## 隐私与移除

程序无需联网，不建立索引，不记录最近文件或搜索历史。系统对话框可能保存自己的访问记录。范围文件包含路径，报告还包含原文，请妥善保管。

关闭程序后可直接删除解压文件夹。删除 `%LOCALAPPDATA%\LXLineShoal\language.txt` 可重置语言。已保存的范围和报告由用户自行管理。

## 构建

在源码根目录通过 64 位 Windows PowerShell 5.1 执行以下命令，生成单文件 `bin\LXLineShoal.exe` 并复测。

```powershell
powershell.exe -NoProfile -NonInteractive -STA -ExecutionPolicy Bypass -File .\build.ps1
powershell.exe -NoProfile -NonInteractive -STA -ExecutionPolicy Bypass -File .\tests\verify.ps1 -Exe .\bin\LXLineShoal.exe
```

[MIT 许可](LICENSE) · [权利说明](RIGHTS.md)
