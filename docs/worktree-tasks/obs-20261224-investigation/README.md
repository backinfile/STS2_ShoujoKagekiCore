# 2026-12-24 巡检报错根因调查

## 原始要求

请直接开始分析 2026-12-24 巡检发现的三项报错。用户要先查清本质问题，这轮只做根因调查，给出结论与最小修复建议，先不改源码、部署、提交或发布。

从本仓库 AGENTS.md、docs/error-watch/README.md、docs/待修复问题.md 及 artifacts/error-watch/2026-12-24/ 的原始详情和 directed-observations.json 入手，通过 artifacts/error-watch/config.json 找到相关仓库，读各仓库的 AGENTS.md，结合实际玩家版本的调用栈、Mod 清单、发行包和现有源码交叉核实。Karen、Core、Junna 都是自有 Mod。先处理两项 P1，再看启动问题。

1. OBS-076 华恋《续写》出牌空引用。Windows v0.115.0，Karen v1.2.1、Core 2.2.1，12-23 18:57:20 的 3ce689e90404 和 8428ae61e4f5 属于同一次出牌。检查 KarenRewrite.OnPlay 的实际空引用点，追踪攻击结算前后、耗尽区、战斗状态与复制流程，用证据检验首击结束战斗等假设。
2. OBS-077 Core 联机主机读取玩家存档字符串失败。Windows v0.111.1，指纹 577b0c61e693。SyncPlayerDataMessage.Deserialize → BaseLib ExtendedSaveHandlers.Read → CorePlayerSave.ReadNetwork → PacketReader.ReadString 中 UTF-8 count 为负。检查读写顺序、包长度与偏移、双方版本和扩展字段，确定首个可证实的分歧。与已有的指纹不一致拦截分开判断，对端版本尚未知。
3. OBS-052 新增 Android v0.115.0、Core 2.2.1 与 Aetheroth 0.3.5 联用时启动失败。追踪 BeadChain.OnPlay 生成 Harmony 包装时缺失 CannonPayload.set_Kind 的来源，查清为何传播到启动失败，区分第三方版本兼容与 Core 钩子安装责任，以及能否小范围处理。与已处理的泛型重载分开。

逐项给出简明结论、关键证据与源码位置、触发条件、未确认之处和最小验证方案，不能靠增加判空或捕获异常替代根因判断。沿用用户的兼容约定，第三方兼容改动复杂且证据充分时建议搁置并说明原因。按此前约定，若有已核实的新结论，最小化补充在 Core 仓库 docs/待修复问题.md 对应编号下，保留现有巡检记录、计数、人工备注与其他未提交改动。注意脱敏。

查查根因，修复下

不要表面修复，要求深度查bug

联机存档那个是别的mod问题吗？

可以，全部修好后 合并到main，清理分支 提交推送

提升一个修订版本号

## 计划

按确认安排搁置 OBS-077，Core 与 Karen 各提升一个修订版本号。复核修复后分别提交、合入并推送 main，核对远端再清理本次工作树和任务分支。

修复阶段在隔离工作树复核数据和调用边界，对已定位的问题做最小修复并定向验证。

按 OBS-076、OBS-077、OBS-052 的顺序核对原始报告、发行包和对应版本实现。区分能够复核的失败机制与仍需现场数据确认的触发条件。按巡检约定在原有问题记录补入已证实的结论并核对增量。

## 初查结果

按巡检约定，仅在主检出 `docs/待修复问题.md` 的 OBS-076、OBS-077 和 OBS-052 原行末尾补入结论。前两项原本在未提交的巡检增量中。去掉三处新增文字后，文档与调查前逐字节一致。原编号、状态列、观察计数和人工记录保留。`git diff --check` 通过。未改源码、部署、提交或发布。

### OBS-076　首击击杀不足以解释空引用

- Windows v0.115.0（`5b7e59a8`）。`3ce689e90404` 为出牌动作失败，`8428ae61e4f5` 为同秒的内部异常，目标编号 1。两栈首帧均是 `KarenRewrite.OnPlay`，没有源码行号或 IL 偏移。原档案数、战斗事件、牌堆和实际玩家 DLL 哈希未知。
- `<Karen 仓库>/src/Core/Models/Cards/shine/KarenRewrite.cs:51–83` 在发行来源 `3aa13ef`、当前 `41e42fb` 与检出文件一致。RitsuLib 0.6.26 在调用前校验 `cardPlay`，目标为空时第 53 行会抛 `ArgumentNullException`。第 55 行取的是打击前的闪耀耗尽档案。Core 通过 `src/Modules/Shine/ShineArchive.cs:36–44` 重建归属该玩家的快照，当前牌的扣点与批次结束后的移除分开处理。
- 无同名档案或为副本时，首击后直接返回。其余情况按每轮减少一张生成副本。发行 DLL 的 `MoveNext` 在 `IL_0198` 重取原牌的 `CombatState`，`IL_019F` 调 `Shine.Copy(Reacquire)`，`IL_01A4` 调 `ICombatState.CloneCard`。`src/Modules/Shine/CardCopyService.cs:28–44` 先重建满次数副本，原生 `CloneCard` 再将克隆注册到战斗。第 76 行的私有 `IsDupe` setter 在本版存在。每轮先入打出堆，再对原目标自动出牌。第 75 行是优先验证点，尚无证据证明玩家走到了该行。
- v0.115.0 的 `CardModel.CombatState` 取决于原牌所在牌堆与所有者的战斗状态，普通实牌脱离战斗牌堆即可返回空。原生 `ActionExecutor.ExecuteActions` 常规路径等待当前动作返回再 `CheckWinCondition`。结束中 `CardPileCmd.Add` 可返回失败，`CardCmd.AutoPlay` 会提前返回。杀死最后一敌与原牌丢失战斗状态是两个条件。
- 隔离 KarenSTS2MCP 实测使用同版本游戏、Karen v1.2.1、Core 2.2.1 Beta、BaseLib v3.4.10 和 [RitsuLib 0.6.26](https://github.com/BAKAOLC/STS2-RitsuLib/releases/tag/v0.6.26)。用隔离测试存档设置耗尽区，未载入玩家其余 7 个 Mod。0 张时敌人 44 → 34，2 张时 44 → 4，两个样本弃牌中的原牌均剩 5 闪耀，手牌模型和画面均 4 张。再对最后 4 血的单敌出牌，首击致死后进入奖励。先前 0.6.23 对照结果相同。
- 最小复验取原组合，记录第一次异常的 IL 偏移、攻击前后与每轮入堆及自动打出前后的战斗 ID、原牌堆、目标存活、档案数和入堆结果。若同一战斗中确认原牌离堆使第 75 行失效，沿用本次结算所属的战斗作用域。若战斗已结束或切换，停止启动后续批次。不要跨战斗复用旧状态。

### OBS-077　读到非法长度，首个错位字段待查

- Windows v0.111.1（`cc1f9462`），主机 Karen v1.2.1、Core 2.2.1 Main、BaseLib v3.4.10、RitsuLib 0.6.26。原报告的 “packet 1 of 2” 是本次 Steam 接收循环的第一个包，未给出包长。对端版本、清单、双方字段注册表及各段偏移均缺失。
- `SyncPlayerDataMessage` 读写 `SerializablePlayer`。原生段至发现的遗物列表结束，BaseLib 在序列化、反序列化后置补丁中按 ID 的 Ordinal 顺序遍历注册字段。每项先传 1 位存在标记，流中没有逐项 ID。Core 在 `src/Modules/Shine/Saves/CorePlayerSave.cs:44–52,65–70` 注册单个字符串 `ShoujoKagekiAijoCore.player-state@1`，两端顺序相符。设本项起点为 b，存在时从 b+1 读 32 位小端有符号 UTF-8 字节数，正文从 b+33 开始。
- 调到 `ReadNetwork` 说明主机按自己的位置读到了 1。第 67 行长度符号位已为 1，这是首个可证实的非法值。第 68 行解码和比较指纹尚未执行。历史 5 条 `InvalidDataException` 保持分开。RitsuLib 0.6.26 消息尾读取在消息反序列化成功后执行，[联机模组同步 0.3.3](https://steamcommunity.com/sharedfiles/filedetails/?id=3762348066) 的 Beta111 实现补丁涉及握手，均无证据指向本字段读写。
- 离线调用正式版 Core 注册给 BaseLib 的实际委托及游戏读写器。242 字节测试正文连同标记和长度占 1969 位，按正确位置读取内容一致，离线运行时指纹不同才触发旧拦截。使用匹配的空运行时指纹时 178 字节往返通过。相同 242 字节样本将起读位置后移 2 位，标记仍为 1，长度变成 −1073741764，复现相同的四个内层栈帧。单独截断长度或正文均报数组越界。上述位点、长度均为实验值。
- 最小复验在一局双端战斗开始时比对游戏、包哈希、BaseLib、字段 ID 与类型列表、实际包长、原生段末位点、逐项起止位与长度，不采集存档正文。修复首个不对称的注册或编码环节，避免在未知边界跳过字段。

### OBS-052　移动端包装丢失 init 签名

- Android v0.115.0，Core 2.2.1 Beta、BaseLib v3.4.10。`7b367e6be523`、`c7d15e09ec56`、`f83ee3ad60ad` 是一次启动失败的 Core 诊断、游戏任务和未观察任务报告。`f8a302a33ad0` 是启动错误对话框的旁证。Core 指纹与工坊 Beta 归档一致。
- [Aetheroth 0.3.5](https://steamcommunity.com/sharedfiles/filedetails/?id=3838348076) 的 MVID 为 `c4f67105-f9a3-4f6d-8fe4-098b59277ae4`。[移动端 v0.1.15](https://github.com/ModinMobileSTS/Sts2MobileLauncher/releases/tag/v0.1.15) 内置 v0.115.0 兼容包的 STS2Mobile MVID 为 `a98fb84b-9e69-49a3-929a-f0bcddf48b33`。两者分别匹配上报。
- `BeadChain.OnPlay`（`0x06000B8F`）在 `IL_002C` 首次调用同模块 `CannonPayload.set_Kind`（`0x0600053B`）。它与 `set_TitleKey` 返回类型均含 `modreq(IsExternalInit)`。同 DLL 有 13 个 `OnPlay` 直接调用这组方法，每个 setter 共 32 处调用。原方法和引用均存在。
- 在 Windows 离线使用该移动端包的 `MMReflectionImporter` 和 `HarmonyMethodReferenceImporterShim.ProbeSetterImport`，两方法的返回修饰符均从 1 个变为 0 个。`IsSupportedMethod` 只覆盖 sts2 与 System.Text.Json。经现有导入后置处理，两引用均无法解析。离线对照中调用其 `ApplyMethodReferenceModifiers` 后，均解析到原元数据令牌。普通 `Countdown` 和 `PrimaryValue` 前后都能解析。`DeferredModPatchQueue.ShouldDeferTarget` 对 BeadChain 返回 false，队列只考虑 sts2 程序集。
- `src/Modules/Execution/ModelExecutionModule.cs:45–53,63–113` 预读原始 IL 后调用 Harmony。包装更新在 Harmony 记录补丁及 Core 加入成功集合前失败，目标已登记补丁为空与此吻合。经 `src/Runtime/CoreDiscovery.cs:41` 的 `ModelsChanged` 回到 `src/Runtime/RuntimeEntry.cs:77–90,112–115`，记录必需钩子失败后重抛，打断 `ModelDb.InitIds` 和启动任务。与已修复的泛型重载筛选分开。
- 初查时曾建议搁置本子项的 Core 侧兼容，后续已验证可以小范围修复。单卡跳过不能覆盖其余直接调用者，跳过整包会丢失模型执行与牌效路由。优先在移动端保留外部方法必需的签名修饰符，或由 Aetheroth 把两项初始化移入构造函数。原 Android 真机仍需用同组合核对启动进入主菜单、钩子安装成功及 BeadChain 的四个载荷正常生成。

## 证据与核验

- 原报告来自 `artifacts/error-watch/2026-12-24/`。发行来源为 Karen `3aa13ef` 和 Core `9ce44a6`，工坊候选目录在 `artifacts/task-deliverables/core-221-karen-121-20261214/`。定向验证留在本工作树忽略目录 `out/tmp/obs-1224/`，包括 `control26/`、`repeat26/`、`field-checks.json`、`import-checks.json`、`resolve-control.json`。
- 下列 SHA-256 对应核验和测试使用的文件。

| 文件 | SHA-256 |
| --- | --- |
| Karen Beta | `8C94FC147D4F2F8A7BD2BE000435D0CDD38BCD9F09EB9A17CB4FA1B7FA0EB826` |
| Core Beta | `EC35EDB441FE53DA085D6E52C290418B357B4EA01569C791CD09757BE2489921` |
| Core Main | `F75089DF309B11179B23E71C51975191881F4EBC3C6D2A124A4BA6F949C8A5B4` |
| BaseLib | `584832B77CA07DDD103DDDAE0030FAEC793DF8504C4C0E43932EAD6210C91487` |
| RitsuLib 0.6.26 variant-pack | `0F79CD6D7BAD1DC5EEFE1CC4B39E6BDC61D966C1380121927038F67B24BAB8A7` |
| Aetheroth | `66F808B5F22586926DDE20D00B488E584CD2C724D622C502107CDCD1AD57708F` |
| STS2Mobile v0.115.0 | `24EDAA0DD009C147CFC55FF2165C16C385DA8943646270DFC30F19CCE3F76974` |

## 后续修复与复验

### OBS-076　《续写》的战斗归属

隔离游戏用原生 `RemoveFromCombat` 在首击后移走原牌。玩家仍属于原战斗，原牌的 `CombatState` 已为空，旧版首抛定位到 `IL_0196` 开始的复制语句，`IL_01A4` 对空接收者调用 `CloneCard`。实测剩余 34 血。这个受控条件复现了相同调用栈，原玩家移牌来源仍未知。

Karen 工作树改为按出牌时玩家与战斗结算。用满次数的档案来源调用原生 `CreateDupe`，保留副本来源。首击后离堆、第一张副本攻击后离堆及自然耗尽最后 1 闪耀三个场景都打满 40 点伤害，实际手牌与可见节点均为 4。单敌首击致死时旧版在三份档案下创建了 6 张不会打出的副本，修复后为 0。详见 <Karen 仓库>/docs/worktree-tasks/obs-20261224-investigation/README.md。

### OBS-077　整包复现与证据边界

- 在 Windows v0.111.1 正式版隔离战斗内，对实际 `Player.ToSerializable()` 经 `NetMessageBus` 序列化和反序列化，保留 72 位消息头、原生玩家数据、BaseLib 与 Core 回调。使用 Karen v1.2.1、Core 2.2.1、BaseLib 3.4.10、RitsuLib 0.6.26。本组玩家扩展只有 Core。242 字节正文的整包为 1023 字节，读写终点均为第 8177 位。补 2048 字节合法尾部空白触发扩容，3071 字节整包在第 24561 位读写一致。
- 在同一进程分别模拟两端注册表。仅在读取时增加一个排在 Core 之前、存在时占用 1 位数据的测试字段。发送端第 6208 位是 Core 存在位，接收端却把它认成测试字段存在位，再读 1 位数据。第 6210 位被当作 Core 存在位，长度变成 −1073741764。完整复现从 `UTF8Encoding.GetString` 到 `NetMessageBus.TryDeserializeMessage` 的原异常栈。两端都注册该字段后，第 8179 位读写一致。没有手动移动消息读取游标。
- 早期实验直接给 BaseLib 泛型方法加探针导致卡牌与玩家共用钩子，出现了原报告没有的 `SerializableCard.Deserialize` 栈帧，已弃用。以上结果取自移除泛型钩子后的 `out/tmp/obs-1224/net-real2/`，探针在相邻 `netprobe/`。没有原包或对端清单，实验字段和位点不能归因到具体玩家。尚需双端的版本及扩展注册顺序、包长和各字段位点。保持原协议和指纹拦截。

### OBS-052　移动端导入器兼容

跳过单卡仍会漏掉其他调用者。新增试验表明可用移动端既有修复逻辑保留两个方法的签名。已在 `src/Modules/Execution/ModelExecutionModule.cs` 扫描模型前调用 `src/Compatibility/MobileCannonPayload.cs`，只将未被启动器覆盖、带 `IsExternalInit` 的 `CannonPayload.Kind` 与 `TitleKey` setter 纳入其过滤范围。原模型和必要钩子照常安装，异常传播策略不变。

- Windows 离线载入匹配上报的移动端兼容程序集、Aetheroth 0.3.5 和移动端 Harmony 2.4.2。强制使用 Cecil 路径，以实际 `ModelExecutionModule.Patch` 对照。关闭兼容时在 `BeadChain` 的 `PatchFunctions.UpdateWrapper` 复现原 `MissingMethodException`，开启时 13 个相关 `OnPlay` 均安装 1 个前置、1 个后置和 1 个收尾钩子。测试生成的初始化方法可执行，并读回正确的两项属性值。普通 setter 未纳入，重复安装仅保留一个过滤补丁。缺任一目标程序集时不安装。离线对照不覆盖 Android 原设备的启动和实战。
- `tests/ModelInstallationChecks/` 在 v0.115.0 引用下的 4 项默认检查通过，覆盖业务异常传播、继承牌效、泛型返回值和泛型重载。证据位于 `out/tmp/obs-1224/mobile/` 和 `out/tmp/obs-1224/model-install.log`。
- 三个目标的 Runtime 定向编译通过，测试 DLL 的 SHA-256 如下。巡检复验阶段仅追加 3 项结论，并核验可逐字节恢复原文。未部署或发布。

| 目标 | SHA-256 |
| --- | --- |
| v0.107.1 | `969235A74244662A1CBA7774BDB99899676CA8CC6680AACB4DA5EB56334621A3` |
| v0.111.1 | `967DDD09F65BA8F001D0F8C226A7CAA614F717F966CAEBAB2E6BE3312EF06DD0` |
| v0.115.0 | `5088E8776345F0CF3B3709AC99444EAC8A30BBD60D59548D2D1801BFB34BAE3F` |

## 修订版本与合入核对

Core 升至 2.2.3，更新构建默认值、清单、说明和工坊更新记录。保留 V1 的程序集身份。仅同步 `docs/待修复问题.md` 的 OBS-052、OBS-076、OBS-077，其他日期的本地巡检增量保留。按用户决定搁置 OBS-077，待双端证据，尚未认定第三方责任。

最终源码使用 v0.107.1、v0.111.1、v0.115.0 引用编译通过。用项目脚本构建 v0.115.0 定向验证包，严格检查 Core 清单并核对内嵌文件与锁文件的哈希。用最终 Beta Runtime 重跑移动端 Cecil 包装对照，未启用兼容时复现缺失 setter，启用后 13 张牌各有三类钩子。模型安装的四项默认检查通过。Android 真机待验。

本次仅向 Git 仓库交付源码和记录，未发布工坊。清理前已将实测包、主要日志、截图和校验清单保存在忽略目录 `artifacts/task-deliverables/obs-20261224-v223/`。下表为最终验证文件的 SHA-256。

| 文件 | SHA-256 |
| --- | --- |
| `beta/ShoujoKagekiCore/core.bundle` | `C4D8E58601C4F743536507C29892082AD87B37EDEFA31326C9E826EA32524537` |
| `beta/ShoujoKagekiCore/Core.Resources.pck` | `BB227427D5A6B38F6CD53B9DF14EA87E03054F872EB491A20294AAB9FDBDFB91` |
| `beta/ShoujoKagekiCore/ShoujoKagekiCore.Api.V1.dll` | `88D7BF152AB0CB7C141AFDB3EE8F510383311C40E95668576F1D1DE0A3E7C01F` |
| `beta/ShoujoKagekiCore/ShoujoKagekiCore.dll` | `B6E8B2F954F260509FAD89DE470BC76BE14E421CE199EFFAADDEF3042CC78DD6` |
| `beta/ShoujoKagekiCore/ShoujoKagekiCore.Runtime.Beta.dll` | `31935EB585CA97F6880CA92C6DF3F99888E18104C4ACC7D8AA1325E79D1AD4A6` |
| `checks/v223/bld-main/ShoujoKagekiCore.Runtime.Main.dll` | `E7CCC315D4649B366ED80E08068DA2481556CF31C72086E322FB34A4CAC5FEAE` |
| `checks/v223/bld-stable/ShoujoKagekiCore.Runtime.Stable.dll` | `23C6D97DCB6B778CC05152D47952CF06D610C8FD92F3FD9EA9B612B228DC0877` |
