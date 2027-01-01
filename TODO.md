# TODO

## [x] 1. 移除硬编码的 Android 签名密码、清理重复 keystore（2026-12-31 已完成）
- 原问题：`MauiAppQiangShouQi.csproj` 的 Debug/Release 配置中明文写有签名密码，且根目录与项目子目录各有一份相同的 `android-release.keystore`。
- 处理方式：
  - 已从 `.csproj` 删除 `AndroidSigningStorePass`、`AndroidSigningKeyPass`。
  - 密码已写入 Windows 当前用户环境变量 `AndroidSigningStorePass` 和 `AndroidSigningKeyPass`（MSBuild 会自动把同名环境变量作为属性读取）。
  - 删除了未被引用的根目录 `android-release.keystore`，保留 `MauiAppQiangShouQi/android-release.keystore`（`.csproj` 相对路径引用的就是它，两份文件哈希一致）。
  - 新增 `.gitignore`，忽略 `.vs/`、`bin/`、`obj/`、`artifacts/`、`*.user`、`*.keystore`。
- 注意事项：
  - 需要**重启 Visual Studio 或命令行终端**后再构建；已运行的进程不会自动读取新设置的用户环境变量。
  - 换电脑构建时需重新设置这两个用户环境变量，并放好 `android-release.keystore`（keystore 已配置为不入库）。
  - 修改前的源码已备份到 `../MauiAppQiangShouQi_backup_20261231_110916/`。

## [x] 2. 工程结构与版本控制（2027-01-01 已完成）
- Git：已初始化仓库（`main` 分支）并完成基线提交，作者使用本仓库专用身份 `jiyao94 <jiyao94@users.noreply.github.com>`；`.gitignore` 已忽略 `bin/`、`obj/`、`artifacts/`、`.vs/`、`*.user`、`*.keystore` 和本地 `Screenshot*.png`。
  - 仓库级配置 `github.user=jiyao94`，并清空了 `github.com` 的凭证 helper，避免误用 WSL 中登录的旧账号 `yao-ji`。
  - 尚未配置远端仓库和推送；推送前需要用 `jiyao94` 账号完成 GitHub 认证并添加远端。
- 规则拆分：
  - 新增 `MauiAppQiangShouQi/Game/GameTypes.cs`（`PlayerState`、`BoardSpaceState`、`MoneyChange`、`LandingOutcome`、`StepOutcome`、枚举），不依赖任何 MAUI 控件。
  - 新增 `MauiAppQiangShouQi/Game/GameEngine.cs`：棋盘初始化、开局/重置、逐格移动与过起点 +2000/过间谍解除身份、落点结算、租金、购房/建房、5 种卡牌条件与效果、淘汰破产、下一位未出局玩家等纯规则。
  - `MainPage.xaml.cs` 只保留 UI 绘制、动画和交互编排；`BoardSpace` 不再直接持有 `Label`/`HorizontalStackLayout`/`Border`，这些 UI 引用改由 `MainPage` 的独立列表维护。
- 单元测试：新增 `MauiAppQiangShouQi.Tests`（xUnit，`net10.0`，链接编译 `Game/` 下的规则源码），并加入 `MauiAppQiangShouQi.slnx`；共 27 个测试全部通过，覆盖租金、起点/间谍、破产边界、付款只付剩余金币、机会事件、卡牌与抢钱卡限制、开局设置等。
- 测试命令（Windows）：`dotnet test MauiAppQiangShouQi.Tests\MauiAppQiangShouQi.Tests.csproj`（如遇代理环境变量，先在当前进程清除 `HTTP_PROXY`/`HTTPS_PROXY`）。
## 已确认保留的设计（不要当作 bug 修改）
- 破产条件是金币严格小于 0（Cash < 0）；金币恰好为 0 不出局，可以保留并做不花钱的操作（买地/建房/购地卡允许刚好花到 0）。
- 建房卡、拆房卡可以对非自己拥有的地产使用：故意设计。
- 淘汰玩家的地产重置为无主（`Owner = -1`）且保留房屋/酒店，其他玩家可以购买：故意设计。