# ChatGPT 更新助手

Windows x64 和 ARM64 的第三方单文件工具，适合能够访问 OpenAI 官方下载源、但 Microsoft Store 更新不便的电脑。工具不需要 ChatGPT 账号，不读取聊天记录，不修改 Windows Update、商店策略或代理。

## 使用

1. 把 `dist\ChatGPT-Updater.exe` 放在一个个人可写的本地文件夹，预留安装包和 Windows 部署需要的空间。直接双击即可，不用把源码或其他文件带走。
2. 助手从 Windows 读取当前账户的 `OpenAI.Codex_2p2nqsd0c76g0` 版本，并通过系统代理设置访问 [OpenAI 发布清单](https://persistent.oaistatic.com/codex-app-prod/windows-release.json)。本地版本相同或更高时不会重复安装。
3. 发现新版时，先保存工作、完全退出 ChatGPT，再点击“一键更新”。下载过程中可以取消。短暂断网时同一次操作最多重试两次，服务器支持范围请求时会从中断处继续。手动取消会清理下载，不跨程序启动续传。
4. 助手验证 Windows 签名和包身份、版本、架构，检查许可证 XML 的基本格式。实际部署由 Windows 验证许可证并执行。请核对 Windows 管理员授权提示，遵守所在单位的软件部署要求。
5. 部署完成后，助手重新检查当前账户的应用版本。设备预配成功但尚未注册新版时，请按提示重新登录 Windows 或重启，再打开助手核对。

MSIX 和 XML 直接保存在 EXE 同目录，文件名含本次操作的随机标识。安装结束、失败或取消时自动清理，只处理本次新建的文件。程序被强制终止、电脑断电或文件被其他程序锁定时可能残留。数字签名内嵌于 MSIX，XML 是离线许可证。

## 每日提醒

默认关闭。打开“定时检查提醒”，选择本地时间并保存。启用后创建当前用户的 Windows 计划任务，任务名为 `ChatGPT-Update-Reminder-<用户 SID>`。执行参数为 `--check-silent`，使用普通用户权限，需用户已登录。错过的检查由 Windows 按可用条件补运行。无新版或无网络时静默退出。发现新版会在右下角显示助手自己的提醒窗，约一分钟后消失。可选择查看、明天再提醒或跳过此版。定时检查不自动安装。

关闭开关即可删除计划任务。移动或删除程序前请先关闭提醒。如果已移动，请在新目录打开程序，点击提醒时间重新保存。公司策略限制计划任务时仍可手动检查。

## 部署边界

依据 [OpenAI 的 Windows 离线部署说明](https://learn.chatgpt.com/docs/enterprise/windows-deployment)，仅在安装时通过正常的 UAC 授权调用系统 DISM，执行设备级预配，影响当前账户和以后创建的用户。助手不会强制结束应用、卸载旧版本、强制重启或绕过组织策略。需要管理员许可，家庭和工作设备的实际权限可能不同。

当前构建未使用代码签名证书签署。分享时请提醒接收者核对来源和 SHA-256。工具与 OpenAI 无隶属关系，仓库不包含 OpenAI 安装包或许可证。

## 构建和测试

使用 Windows 10/11、.NET Framework 4.8 及以上、Windows PowerShell 5.1 或 PowerShell 7。构建调用系统自带的 64 位 .NET Framework C# 编译器，不需要安装第三方依赖。

```powershell
.\build.ps1
.\build.ps1 test
.\work\Tests.exe
```

测试程序在 work 目录生成不同状态的界面预览。额外的 `Tests.exe schedule` 仅读取当前用户任务并在内存中创建配置，不注册任务。`build.ps1 online` 编译网络测试程序。直接运行 `work\Online.exe` 检查官方版本，添加 `verify` 参数会下载完整安装包、校验并清理，测试不调用安装。

## 数据来源

- [Windows 版本清单](https://persistent.oaistatic.com/codex-app-prod/windows-release.json)
- [离线许可证](https://persistent.oaistatic.com/codex-app-prod/ChatGPT-License.xml)
- [微软 DISM 设备预配说明](https://learn.microsoft.com/en-us/powershell/module/dism/add-appxprovisionedpackage)
