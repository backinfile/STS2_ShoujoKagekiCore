# Core 发布流程

Core 作为独立创意工坊 Mod 发布，仅 Karen 内嵌完整 Core；Junna 及其他 Mod 使用独立 Core 条目依赖。独立发布与 Karen 内嵌使用同一份官方构建产物。

## 1. 构建完整 Mod

使用 PowerShell 7、.NET 9、MegaDot 4.5.1 和对应分支的真实游戏目录。Core 与角色从同一目标的发行包构建。工坊的 `public` 与 `public-beta` 版本使用同一个条目 ID，Steam 按玩家选择的游戏分支下载相应内容。

```powershell
./build.ps1 -WorkshopBranch public -MainGameDir $MainGame -Godot $MegaDot
./build.ps1 -WorkshopBranch public-beta -BetaGameDir $BetaGame -Godot $MegaDot
./sdk/validate-package.ps1 -CorePackage dist/public/ShoujoKagekiCore -Strict
./sdk/validate-package.ps1 -CorePackage dist/public-beta/ShoujoKagekiCore -Strict
```

`public` 使用 v0.111.1 引用，游戏按普通清单加载 Core DLL、PCK 和随包交付的 Core API V1。API 的程序集身份保持为 `ShoujoKagekiCore.Api.V1, Version=1.0.0.0`。它由本体识别为 Core 的游戏内依赖，包含在同一个工坊条目内。`public-beta` 使用 v0.115.0 或以上的实际游戏引用，由本体按 `extra_dlls`、`extra_pcks` 加载组件。`-ManifestLoading` 是测试版构建的别名。

两份工坊包均在各自的 `<包目录>-sdk` 提供构建 SDK。严格校验检查发行身份、API、资源、分支所需文件及 SHA-256，并拒绝未列入摘要的文件及链接。工坊构建由已经运行的游戏初始化 Godot，省去独立游戏工程的本机初始化入口。

从 2.3.0 起，两分支均随完整 Core 交付 `selector/ShoujoKagekiCore.Selector.json` 和同名 DLL。核对正式版依赖顺序为 BaseLib → Selector → API V1 → Core，测试版为 BaseLib → Selector → Core。独立包与 Karen 内嵌包并存时，检查日志中 `[Core selection]` 和 `[Core startup]` 的发行版本和指纹一致，且实际只初始化一次 Runtime。旧清单没有 Selector 依赖，升级时需同时检查旧排序。

兼容手动安装包使用 `-StableGameDir <旧正式版> -MainGameDir <正式版> -BetaGameDir <旧测试版> -Godot <编辑器>` 构建。该包适用于维护旧游戏与开发实例。

## 2. 准备发行文件与工坊工作区

根目录 `workshop.json` 保存 Core 的标题、简介、可见性、标签与 BaseLib 工坊依赖。预览图通过本地参数传入，使用小于 1 MB 的 PNG。

首次发布先提交其中一个分支，由上传器生成条目 ID。制备第二个分支和后续更新时沿用此 ID。

```powershell
./prepare-release.ps1 -CorePackage dist/public/ShoujoKagekiCore `
  -PreviewImage $PreviewPng -OutputDirectory out/releases/2.3.0/public `
  -ChangeNote '首次发布'
```

更新现有条目时传入已有 Core 工坊 ID，脚本将其写入新工作区的 `mod_id.txt`：

```powershell
./prepare-release.ps1 -CorePackage dist/public/ShoujoKagekiCore `
  -PreviewImage $PreviewPng -OutputDirectory out/releases/2.3.0/public-update `
  -WorkshopId $CoreWorkshopId -ChangeNote $ReleaseNotes
```

`-WorkshopConfig` 可指定其他本地工坊配置。输出目录必须是新目录，且位于源 Core 包之外。

```text
out/releases/<release>/
  ShoujoKagekiCore-<version>-<branch>.zip
  checksums.sha256
  release.json
  workshop/
    workshop.json
    image.png
    mod_id.txt               更新条目时存在
    content/
      ShoujoKagekiCore/   完整 Mod
```

ZIP 内以 `ShoujoKagekiCore/` 为顶层目录，可用于手动安装和 Karen 内嵌。`checksums.sha256` 记录 ZIP 与工坊内容中 `core.bundle` 的摘要，`release.json` 记录发行号、接口版本及游戏目标。工坊元数据、预览图和条目 ID 位于 `content/` 外，上传内容只包含完整 Core。生成的 `workshop.json` 将 `minBranch` 和 `maxBranch` 都绑定到包的分支。旧动态加载兼容包、缺失分支或内容与分支不一致的工作区会被拒绝。

## 3. 上传或更新工坊条目

使用 [Mega Crit 官方 ModUploader](https://github.com/megacrit/sts2-mod-uploader)，启动并登录 Steam。脚本从上传器目录执行官方 `upload -w` 命令并检查退出码，调用前重新严格校验内容、预览图和工坊依赖。

首次创建条目：

```powershell
./publish-workshop.ps1 -Workspace out/releases/2.3.0/public/workshop `
  -Uploader $ModUploader -CreateNew
```

成功后，官方上传器在工作区生成 `mod_id.txt`。保存这个 Core 条目 ID，后续发布时传入 `prepare-release.ps1 -WorkshopId`，并交给其他 Mod 作者声明工坊依赖。

更新已有条目：

```powershell
./publish-workshop.ps1 -Workspace out/releases/2.3.0/public-update/workshop `
  -Uploader $ModUploader
```

更新要求工作区已有有效 `mod_id.txt`。`-CreateNew` 用于首次创建，有条目 ID 的工作区不能使用该参数。上传失败保留工作区和条目 ID，日志由官方上传器写入其目录。若上传器提示需要接受工坊协议，按提示完成后在工坊页面核对可见性。

Core 的工坊必需物品为 [BaseLib](https://steamcommunity.com/sharedfiles/filedetails/?id=3737335127)。Junna 及其他角色在各自 `workshop.json` 的 `dependencies` 中填写 BaseLib 和 Core 的数字工坊 ID，同时在游戏 Mod 清单中保留 BaseLib、ShoujoKagekiCore 的 Mod ID 与最低版本。

## 4. Karen 内嵌与发布核对

Karen 构建使用本次完整 Core 包中的 SDK：

```powershell
$CorePackage = 'dist/public/ShoujoKagekiCore'
& "$CorePackage-sdk/pack-character.ps1" -CorePackage $CorePackage `
  -CharacterDirectory $KarenModDirectory -OutputDirectory $KarenUploadContent `
  -ModId ShoujoKagekiAijoKaren
```

SDK 生成 Karen 的需求与锁文件，并将 Core 完整目录复制到 Karen 上传内容。其他 Mod 使用同一命令及自己的 ModId 时，只生成角色目录、需求和锁文件。

发布记录写明工坊条目、分支、审核结果、游戏版本、BaseLib 版本、`core.bundle` SHA256、ZIP SHA256，以及实际通过项、失败项和待验项。核对独立 Core 与 Karen 内嵌包的摘要一致，清单依赖顺序为 BaseLib → Core → 角色。本地定向验证通过后提交各分支。审核通过后，使用同一订阅切换 Steam 游戏分支，核对安装文件 SHA-256，并进入实际战斗。

维护打包或上传脚本时，可对已有完整 Core 包运行离线定向检查。检查在 `out/tmp/` 内复制测试夹具，替换为当前 SDK，并使用本地上传器桩验证发布分支和失败路径：

```powershell
./tests/PackagingChecks.ps1 -CorePackage $ExistingCorePackage
```
