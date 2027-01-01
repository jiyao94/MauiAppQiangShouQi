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

## [ ] 2. 工程结构与版本控制（原第 4 点，后续处理）
- 当前目录尚未纳入 Git 版本控制，后续初始化仓库并做首次提交。
- `MauiAppQiangShouQi/MainPage.xaml.cs` 同时包含棋盘 UI 绘制和全部游戏规则，`BoardSpace` 直接持有 `Label` / `HorizontalStackLayout` 引用。后续可逐步把纯规则（租金、淘汰、机会事件、卡牌条件等）拆成不依赖 UI 控件的类，并补单元测试。

## 已确认保留的设计（不要当作 bug 修改）
- 破产条件是金币严格小于 0（Cash < 0）；金币恰好为 0 不出局，可以保留并做不花钱的操作（买地/建房/购地卡允许刚好花到 0）。
- 建房卡、拆房卡可以对非自己拥有的地产使用：故意设计。
- 淘汰玩家的地产重置为无主（`Owner = -1`）且保留房屋/酒店，其他玩家可以购买：故意设计。
