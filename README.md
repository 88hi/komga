# Komga for Jellyfin 12+（原生 C# 插件）

将 Komga 的书架浏览、合集（Collections）、阅读列表（ReadLists）、漫画扫描与在线阅读体验直接集成进 Jellyfin 12+ 的原生 `.NET 10` 插件（无 JVM 依赖）。

## 已实现功能

- **复用 Jellyfin 账号与权限**
  - 自动读取当前 Jellyfin Web 登录凭证并映射 `/komga/api/v2/users/me`，未登录时跳转至 Jellyfin 登录页 `/web/`。
  - Jellyfin 管理员自动拥有 `ADMIN` 权限（触发扫描、管理合集/阅读列表、编辑元数据）。
  - 书库可见性自动遵循 Jellyfin 用户的媒体库访问权限及年龄分级/标签限制。
- **自动扫描 Jellyfin Books 媒体库（CBZ / ZIP / CBR / RAR）**
  - 自动发现 Jellyfin 中所有 `Books` 类型媒体库路径，无需在插件中重复配置目录。
  - 沿用 Komga 目录识别规则（子目录 -> 系列 Series，根目录文件 -> Oneshot 短篇），解析 `ComicInfo.xml` 元数据，并自动提取第 1 页生成封面缩略图缓存。
  - Jellyfin 扫描完成后自动同步更新索引，支持通过 SSE 实时刷新界面。
- **原生 Vue 3 在线漫画阅读器（Next-UI 内置）**
  - 单页 / 双页（支持智能跨页与封面单页偏移）/ 长条瀑布流（Webtoon）三种模式。
  - 从左到右（LTR）/ 日漫从右到左（RTL）阅读方向、四种缩放模式、背景色切换、页面缩略图浏览、快捷键翻页。
  - 精确到页码的阅读进度持久化（SQLite），并同步已读/未读状态回 Jellyfin `UserDataManager`。
- **合集（Collections）与阅读列表（ReadLists）**
  - 完整支持新建、编辑、排序、自定义封面与按阅读列表顺序连读上/下一本。
- **Jellyfin Web 集成**
  - 在 Jellyfin 左侧导航栏自动注入 `漫画 / Komga` 入口，点击后在 Jellyfin 框架内全屏加载 `/komga/`。

## 构建与打包（Windows / Linux）

### 方式一：Linux / WSL 下构建 Windows 插件包
```bash
./build-plugin.sh
```

### 方式二：Windows PowerShell 下构建插件包
```powershell
.\build-plugin.ps1
```

产物将生成在：`dist/Jellyfin.Plugin.Komga_1.0.0.0.zip`

> 原版 Komga 项目已完整备份在 Git 分支 `backup/komga-legacy` 与标签 `legacy-komga-backup`。

## Windows Jellyfin 12 安装步骤

1. 打开 Jellyfin 插件目录（通常为 `%ProgramData%\Jellyfin\Server\plugins\` 或便携版的 `config\plugins\`）。
2. 将压缩包解压到 `plugins\Komga\` 目录中（确保 `Jellyfin.Plugin.Komga.dll` 与 `meta.json` 位于 `plugins\Komga\` 目录下）。
3. 重启 Jellyfin Server。
4. 在 Jellyfin 后台添加（或确认已有）类型为 **书籍（Books）** 的媒体库并指向你的 CBZ/CBR 漫画文件夹。
5. 刷新浏览器，点击左侧菜单栏中的 **漫画 / Komga** 即可使用（也可在 `控制台 -> 插件 -> Komga` 手动触发全量扫描）。
