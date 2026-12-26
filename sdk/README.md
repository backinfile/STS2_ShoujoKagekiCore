# Core SDK

引用发行目录中 core.bundle 的 apiAssembly，关闭引用的复制本地选项。程序集版本固定为 1.0.0.0，命名空间为 ShoujoKageki.Core.V1。

角色清单声明 BaseLib 和 ShoujoKagekiCore 依赖。构建工坊角色包后调用当前分支匹配的 Core SDK。

```powershell
& "$CorePackage-sdk/pack-character.ps1" -CorePackage $CorePackage `
  -CharacterDirectory $CharacterDirectory -OutputDirectory $WorkshopUpload -ModId $ModId
```

工坊包的 SDK 位于包目录同级的 `<包目录>-sdk`，手动兼容包的 SDK 位于包内 `sdk/`。SDK 记录分支、Core 文件和角色文件的哈希，`prepare-role-workshop.ps1` 使用这些数据校验上传内容及分支范围。

角色只引用 Core API，并在清单中声明对 `ShoujoKagekiCore` 的依赖。请勿通过角色的 `extra_dlls` 或 `extra_pcks` 预加载 Core 文件，也不要自行调用 `RuntimeEntry.Initialize`。自 2.3.0 起，工坊包内的 `selector/` 在游戏加载 API 前完成择版。内嵌完整包时需保留该目录。

脚本支持 CharacterDirectory 与 OutputDirectory/ModId 为同一目录，生成 core.requirements 与 core.package.lock。锁文件记录构建时校验的 Core 发行版本与摘要，运行时按所有已启用 Mod 的需求选择兼容 Core。

| 角色 | 打包结果 | 工坊依赖 |
| --- | --- | --- |
| ShoujoKagekiAijoKaren | 角色目录与完整 Core 目录并列 | BaseLib |
| Junna 及其他 Mod | 仅角色目录与需求、锁文件 | BaseLib 和独立 Core 条目 |

只有 ModId 为 ShoujoKagekiAijoKaren 时复制 Core。其他 Mod 的上传目录已存在 Core 时，脚本要求使用新的上传目录。Karen 上传目录已存在不同 Core 时同样要求使用新目录。

游戏清单声明的依赖使用 BaseLib、ShoujoKagekiCore 等 Mod ID。工坊依赖使用条目的数字 ID，写入角色自身的 workshop.json。例如：

```powershell
$workshop.dependencies = @([ulong]3737335127, [ulong]$CoreWorkshopId)
```

3737335127 为 BaseLib 条目 ID，CoreWorkshopId 使用 Core 首次发布后生成的 mod_id.txt 中的 ID。官方 ModUploader 按 workshop.json 同步必需物品。Core 自身的工坊工作区和发布命令见 [发布说明](../docs/RELEASING.md)。

自动编译与模块接线见 contracts/runtime-v1.md。构建 Core 时设置 SHOUJO_STABLE_GAME、SHOUJO_MAIN_GAME、SHOUJO_BETA_GAME 和 GODOT_BIN，或向 build.ps1 传入对应参数。TelemetryEndpointPath 是本机发布输入，接收地址文件进入忽略目录。每次构建指定一个新的 OutputDirectory。

Core 上传端点构建输入可通过 `SHOUJO_TELEMETRY_ENDPOINT_PATH` 指定；未显式指定时，`build.ps1` 读取忽略目录中的 `artifacts/private/CoreTelemetryEndpoint.json`。其中 `Url` 使用生产配置的 `upload_url`，与后台查看域名分离。

公共能力按实际引用传入 RequiredFeatures。Karen 使用 movement-pipeline@1、card-copies@1、card-snapshots@1、card-selection@1、presentation@1、temporary-music@1；Junna 使用 card-play-routing@1、model-execution@1、card-copies@1、card-snapshots@1、card-selection@1、presentation@1。使用本轮快照与选择接口的角色清单要求 Core 1.2.0。

validate-package.ps1 与引导编译同一份 BundleValidation.cs 校验实现，-Strict 同时检查未列出文件与链接。

实际卡牌选择声明 `card-picking@1`，升级后续牌效声明 `card-upgrades@1`，临时曲目与静默租约声明 `music-overrides@1`。这些增量能力要求 Core 1.4.0。角色继续保留各自牌效、箭矢调度和约定牌堆规则。

任选当前手牌使用 `CardPicking.PickFromHand` 并声明 `hand-picking@1`。指定候选列表使用 `CardPicking.Pick`。

按条件选择手牌使用四参数重载并声明 `filtered-hand-picking@1`。例如 `CardPicking.PickFromHand(context, player, request, card => card.Type == CardType.Attack)` 允许选择当前手牌中的攻击牌。

手动兼容包的角色加载器可编译共享源码 sdk/CharacterLoader.cs，通过 CoreLoaderSource 指定该文件，或由官方包内的 CoreApiPath 推导。角色入口提供 Mod ID、初始化类型和版本选择；共享实现负责程序集加载、关联和模型发现桥。此源码编入角色 DLL，不增加运行时加载依赖。

闪耀牌奖励使用 `ShineRewards.Add(player, except)`，声明 `shine-rewards@1` 并要求 Core 1.8.0。候选检查使用 `GetCandidates`，仅抽牌使用 `Roll`；任意指定牌的同款奖励显示使用 `Create`。角色可以实现 `IShineRewardEligibility` 追加掉落条件。具体规则见 [闪耀牌奖励](../docs/shine-card-rewards.md)。
