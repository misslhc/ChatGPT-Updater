<h1 align="center">ChatGPT 更新助手</h1>

<p align="center">
  选择 OpenAI 官方离线源或微软商店，首次安装可选磁盘，后续更新沿用 ChatGPT 原安装位置。
</p>

<p align="center">
  <strong><a href="https://github.com/misslhc/ChatGPT-Updater/releases/latest/download/ChatGPT-Updater.exe">↓ 下载最新版助手（EXE）</a></strong>
  · <a href="https://github.com/misslhc/ChatGPT-Updater/releases">所有版本</a>
  · <a href="https://github.com/misslhc/ChatGPT-Updater/issues">报告问题</a>
</p>

<p align="center">
  Windows 10 / 11 · x64 / ARM64 · 单文件免安装 · <a href="https://github.com/misslhc/ChatGPT-Updater/blob/main/LICENSE">MIT</a>
</p>

<p align="center">
  <img src="docs/images/store.png" width="46%" alt="发现新版本后，显示当前版本和微软商店版本，点击一键更新">
  <img src="docs/images/current.png" width="46%" alt="当前版本与官方版本一致，已启用每天 10 点 45 分检查">
  <br>
  <sub>界面示例 · 图中版本号和时间仅供演示</sub>
</p>

**这是第三方开源工具，与 OpenAI 无隶属关系。** 检查版本无需管理员权限。安装时根据目标磁盘和当前配置，Windows 可能会请求管理员授权。公司电脑请先确认允许安装。

## 第一次使用

1. **下载助手。** 只需保存 `ChatGPT-Updater.exe`，放在个人可写的本地文件夹中。助手需要 .NET Framework 4.8 或更高版本。
2. **选择更新源。** 默认检查 OpenAI 官方离线源。点击顶部“微软商店”即可切换并重新检查。只比较所选源和本机版本，失败时不自动换源，本地版本更高时不降级。
3. **安装或更新。** 当前账户未安装 ChatGPT 时，点击“下载安装”，选择磁盘并确认。已安装时，保存工作并从系统托盘退出 ChatGPT，点击“一键更新”，助手会沿用原安装位置。
4. **核对结果。** 看到“安装成功”或“更新成功”即可重新打开 ChatGPT。若显示“等待系统生效”，按提示注销并重新登录 Windows，或重启后再次检查。

## 选择安装磁盘

首次安装时可选择本机可用的 NTFS 固定磁盘。Windows 管理应用目录，助手不会更改其他应用的默认安装盘。

- **系统盘**使用 DISM 和 OpenAI 离线许可证进行设备预配，需要管理员授权，也会影响以后创建的账户。
- **其他磁盘**使用 Windows PowerShell 的 [Add-AppxPackage -Volume](https://learn.microsoft.com/powershell/module/appx/add-appxpackage) 为当前账户安装。首次创建应用存储卷时可能需要管理员授权，Windows 会在该盘建立 WindowsApps 目录。这条路径不导入离线许可证，可能需要有效的 Microsoft Store 许可。
- **更新时**不再弹出选盘窗口。助手会核对原磁盘和应用目录。若原盘不可用、下载期间安装状态变化，或同一版本的包已在其他磁盘上，助手会提示检查，不会自动改装到其他盘。

## 两个更新源

- **OpenAI 官方离线** 读取 [OpenAI 版本清单](https://persistent.oaistatic.com/codex-app-prod/windows-release.json)，按架构下载对应版本。
- **微软商店** 读取 [ChatGPT](https://apps.microsoft.com/detail/9PLM9XGG6VKS) 的美国区目录，点击更新时向微软零售服务获取匹配版本、架构和摘要的临时下载地址。整个过程无需第三方索引、WinGet 或本机商店扫描。接口或发布进度变化可能导致暂时无法下载，请稍后重新检查。

检查期间可切换，下载和部署时会锁定选择。手动检查和每日提醒共用用户设置 `%LOCALAPPDATA%\ChatGPT-Update-Helper\source.txt`。

## 每天自动提醒

打开 **定时检查提醒**，选好时间后点击 **保存并启用**。发现新版时，桌面右下角会出现提醒，由你决定何时安装。

<p align="center">
  <img src="docs/images/reminder.png" width="390" alt="桌面提醒提供查看更新、明天提醒和跳过此版三个选项">
</p>

- 提醒默认关闭。启用后，Windows 计划任务每天在指定时间启动助手，只在当前用户已登录时运行。助手无需常驻后台。
- 每个用户只保留一个任务。覆盖原 EXE 后任务继续有效。换路径运行新版会接管已启用的旧版任务，并保留时间和跳过的版本。重复保存只更新这一个任务。若提示路径已变化，请点击时间重新保存。关闭开关会删除任务。
- 如果单位限制计划任务，仍可双击助手手动检查。

## 下载与安全

| 常见问题 | 说明 |
| --- | --- |
| 文件从哪里下载？ | 助手来自本仓库的 [GitHub Releases](https://github.com/misslhc/ChatGPT-Updater/releases)。安装包来自 OpenAI 或微软。系统盘部署使用的[离线许可证](https://persistent.oaistatic.com/codex-app-prod/ChatGPT-License.xml) 来自 OpenAI 的 `persistent.oaistatic.com`。 |
| 哪些文件有签名？ | 助手本身未做代码签名。微软可能返回 HTTP 临时链接，助手仅接受限定的微软分发域名，禁止重定向，使用微软 HTTPS 目录的大小和 SHA-256 核对商店包。安装 ChatGPT 前，助手会调用 Windows 验证 MSIX 数字签名，核对包名、发布者、版本和架构。XML 是离线许可证，由 Windows 在部署时验证。 |
| 为什么需要管理员权限？ | 按照 [OpenAI 离线部署说明](https://learn.chatgpt.com/docs/enterprise/windows-deployment)，助手调用 Windows DISM 进行设备级预配，也会影响以后创建的用户。 |
| 会改变哪些设置？ | 助手不修改 Windows Update、商店策略或系统代理，不读取聊天记录，无需登录 ChatGPT。只有启用提醒才会创建计划任务。 |
| 安装文件会留下来吗？ | MSIX 和所需的 XML 暂存在助手同目录。安装结束、失败或取消后，助手只清理本次创建的文件。断电、强制结束进程或文件被占用时可能有残留。 |

<details>
<summary>核对历史发布版 v1.0.0 的 SHA-256</summary>

在下载目录打开 PowerShell，执行以下命令。

```powershell
Get-FileHash -Algorithm SHA256 -LiteralPath .\ChatGPT-Updater.exe
```

[助手 v1.0.0](https://github.com/misslhc/ChatGPT-Updater/releases/tag/v1.0.0) 的文件大小为 80,384 字节，对应的 SHA-256 为

```text
771177D9E73719CA5A83D9F7BCE2786B5A7B20C52CA919E1E59C7B91FE7BFC33
```

其他版本请对照相应发布页的校验值。若校验值不一致，请勿运行。

</details>

## 遇到问题

- **检查未完成** — 检查所选来源的网络连接。官方离线源使用 `persistent.oaistatic.com`。商店模式需访问 `displaycatalog.mp.microsoft.com`、`tas01.cwsapp.update.microsoft.com` 和微软分发服务器。
- **下载中断** — 同一次下载中，助手最多自动重试两次。服务器支持时会从断点继续。手动取消后再次更新会重新下载。
- **无法写入助手目录** — 把 EXE 移到自己的可写文件夹，并确认磁盘有足够空间容纳完整安装包。
- **部署失败** — 确认 ChatGPT 已完全退出，记录错误代码。受管理设备请联系 IT 确认安装权限。

[提交问题](https://github.com/misslhc/ChatGPT-Updater/issues) 时，请附 Windows 版本、系统架构、助手版本和错误提示。截图前请遮挡用户名、公司域名和本地路径等隐私信息。

## 从源码构建

<details>
<summary>展开查看构建命令和测试方法</summary>

在装有 .NET Framework 4.8 或更高版本的 64 位 Windows 上，用 Windows PowerShell 5.1 或 PowerShell 7 进入仓库根目录。脚本调用系统自带的 C# 编译器，无需安装第三方依赖。

```powershell
.\build.ps1
.\build.ps1 test
.\work\Tests.exe
```

- 编译结果位于 `dist\ChatGPT-Updater.exe`。测试程序在 `work\` 下生成界面预览。
- `.\work\Tests.exe disks` 只读检查本机候选盘、当前账户的包路径和安装盘选择逻辑，不安装或移动应用。
- `.\work\Tests.exe schedule` 读取当前用户的任务并在内存中构造计划任务定义，不注册任务。
- `.\build.ps1 online` 编译联网测试程序。运行 `.\work\Online.exe` 检查 OpenAI 清单，`.\work\Online.exe store` 检查商店版本，`.\work\Online.exe store link` 验证取链。两种模式均可追加 `verify` 下载、验证并清理完整安装包，例如 `.\work\Online.exe store verify`。不会安装 ChatGPT。
- `.\work\Tests.exe replace <旧版EXE路径> <新版EXE路径>` 在内存中模拟新版接管、重复启用和关闭，不写入真实任务。

</details>
