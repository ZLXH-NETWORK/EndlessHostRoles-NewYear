# EndlessHostRoles-NewYear (EHRN)

**Fork from [EHR (Endless Host Roles)](https://github.com/Gurge44/EndlessHostRoles).**

EndlessHostRoles-NewYear 是 Among Us 的新年主题模组。原项目作者：**Gurge44**；新年版改制：**中立小黑**。本分支以 [EHR v8.2.0](https://github.com/Gurge44/EndlessHostRoles/releases/tag/v8.2.0) 为基础，内部版本为 8.2.0。请不要混用 EHR、EHRN 8.1.2 和 EHRN 8.2.0 的模组端 DLL。

## 新年版内容

- **年兽讨伐（NianHunt）**：讨伐者合力投掷鞭炮，击败年兽后撑过守岁倒计时。房主可调整年兽狂暴、驱离、讨伐者复活上限和复活保护，也可开启地图道具（年糕、冰冻鞭炮、红包和灯笼）。结算按阵营显示伤害、年兽击杀数、最后一击和胜方 MVP；原版玩家回到大厅也可用 `/l` 查看。
- **刘德华**：公开船员职业，移动碰到其他玩家时送出红包和祝福。
- **新年主菜单**：节日期间使用新年背景，主菜单提供「小黑の私服」网站入口。
- **F2 拍照模式（Windows）**：在大厅或对局场景中按 F2，将 PNG 保存到桌面的「EHRN游戏截图」文件夹。截图会移除 HUD 和模组名牌装饰，保留玩家原始昵称；可在模组客户端设置中关闭。

## 安装

发布 ZIP 是 **Windows IL2CPP 插件包**，不包含 Among Us 本体或 BepInEx。请先为你的游戏安装兼容的 BepInEx IL2CPP。

1. 关闭游戏，并先备份现有插件。
2. 将解压后的 `BepInEx` 目录合并到含有 `Among Us.exe` 的游戏目录，确认插件位于 `BepInEx/plugins/EHRN.dll`。
3. 不要同时加载旧版 `EHR.dll` 和 `EHRN.dll`。如在同一安装目录替换旧版，请先把旧 DLL 移出插件目录，再启动游戏。

本分支不使用 EHR 上游自动更新，更新时请手动替换 EHRN 插件。房主与已安装模组的玩家请使用同一份 EHRN 构建，原版端玩家不需要安装插件。更新后请重新确认年兽讨伐的设定（如开局禁行时间、道具开关和刷新数量），新版使用独立选项编号，旧预设里的年兽讨伐参数不会自动迁移。编译通过并不代表已验证所有游戏版本或联机端的兼容性。

## 从源码构建

在源码根目录使用 .NET SDK 运行：

```powershell
dotnet build EHR.csproj -c IL2CPP -p:GitVersion=false
```

构建产物为 `bin/IL2CPP/net6.0/EHRN.dll`。项目文件和内部资源命名空间仍沿用 EHR。

## 源码与许可证

源码和发布包应指向同一版本。发布到 GitHub 时，先推送对应源码并打标签，再将插件 ZIP 上传到同一标签的 Release。许可证见 [LICENSE](LICENSE)（GNU GPL v3）；上游项目与贡献者信息见 [EHR](https://github.com/Gurge44/EndlessHostRoles)。
