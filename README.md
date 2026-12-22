# 拾页 · Shiye

拾页是一个用 C# 和 WPF 编写的 Windows 桌面应用。左侧收集和搜索待办，右侧编辑笔记。任务、笔记和图片都保存在本机。

## 构建和运行

在 64 位 Windows 上使用 Windows PowerShell 5.1 和 .NET Framework 4.8。构建脚本直接调用系统的 C# 编译器，无需安装 Visual Studio 或下载 NuGet 包。

在仓库根目录运行以下命令。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Build.ps1
& ".\bin\拾页.exe"
```

同一 Windows 会话只运行一个实例。若本机已安装拾页，新编译的程序会使用现有的本地数据目录。要独立验证代码，可以只运行下方测试。

## 测试

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Build.ps1 -Test
```

脚本先编译应用，再依次运行两组测试。测试使用 `bin/` 下的独立样例数据，不改动日常使用的任务。两组测试均输出 `PASS` 即表示通过。

- [Verify.cs](tests/Verify.cs) 检查存储、完成时间排序、拖动、笔记撤销与重做、选区、日历和北京时间换算。
- [Smoke.cs](tests/Smoke.cs) 检查新增任务、切换笔记、自动保存和关闭时保存，并在 `bin/` 中生成清单、日历和提醒窗口的预览图。

## 使用说明

- **清单**　回车添加待办，右键设置优先级。可搜索标题和笔记，切换添加顺序和提醒时间排序。
- **已完成**　新完成的任务按完成时间倒序显示。缺少完成时间的旧任务保留相对顺序，其后是按时间倒序排列的滴答清单历史记录。取消完成后再次勾选会刷新完成时间。
- **笔记**　支持按字符拖选、粘贴图片和自动保存。点击正文后用 Ctrl+Z 撤销、Ctrl+Y 重做。每条笔记的撤销记录相互独立，退出应用后清空。
- **日历**　按北京时间（UTC+8）查看提醒，也可选择日期直接创建待办。

## 数据与备份

首次启动时，若本机没有已有数据，清单为空。数据目录为 `%LOCALAPPDATA%\ShiyeTasks\`。

| 文件或目录 | 内容 |
| --- | --- |
| `tasks.json` | 任务、笔记正文、状态和时间 |
| `tasks.json.bak` | 上一次替换任务文件时保留的副本 |
| `attachments/` | 笔记图片和已有附件 |

备份或换机时先关闭拾页，再复制整个数据目录，以保留图片和附件。仓库只保存程序源码、资源及测试，不同步个人数据。

## 源码导航

| 位置 | 职责 |
| --- | --- |
| [App.cs](src/App.cs) | 启动、主窗口、视图切换和自动保存 |
| [Store.cs](src/Store.cs) | 数据模型、JSON 读写、完成时间和时区换算 |
| [Inbox.cs](src/Inbox.cs) | 搜索、排序、拖动和已完成列表分页 |
| [Editor.cs](src/Editor.cs) | 笔记、撤销记录、图片和原始详情 |
| [Calendar.cs](src/Calendar.cs) | 月历、当日提醒和时间设置 |
| [Ui.cs](src/Ui.cs) | 共享样式、图标和提示音 |
| [Build.ps1](Build.ps1) | 构建应用和运行测试 |
