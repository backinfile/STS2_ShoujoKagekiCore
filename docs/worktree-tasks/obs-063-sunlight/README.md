# OBS-063 《耀眼的阳光》永久牌残留调查

## 用户原始要求

请开始调查 OBS-063 的最新玩家证据，查清《耀眼的阳光》闪耀耗尽后为什么仍留在永久牌组、下一场复制为空壳。先读 Core 的 AGENTS.md、docs/error-watch/README.md、docs/待修复问题.md 的 OBS-063、相关历史调查和剃刀牙修复记录。按本地 artifacts/error-watch/config.json 找到 Karen 仓库，跨仓库核对前读对应 AGENTS.md。Core、Karen 都是自有 Mod。

重点读 artifacts/error-watch/2026-12-18/directed-observations.json 与 details.json 中 OBS-063 对应的完整栈、版本、启用清单，结合实际游戏版本及发行包对应源码对比当前实现。12-17 Windows v0.115.0、Karen v1.2.1／Core 2.2.1 新增 82 次上报、27 指纹，累计 168 次，不能把各阶段重复观测当成独立故障。第 28 层战斗结束保存 f08611c648ed 和第 29 层开战复制 4984392e0ae7 记录了同样的原生出牌从 1 扣至 0 的 lastWrite，永久牌显示 0/3、depleted=True、removed=False。同步 569e51f16137、读档 b45f708bfeb5、空壳 44b42f4ee304 可交叉核实。

请追踪 ShineService.Batch.FlushAsync、FinishDepletion、耗尽回调及归档、永久牌 RemoveFromState、EndCombatInternal 存档和原生战斗复制的顺序，区分原牌残留、回收产生新牌、存档时序等路径。独立检验推断，依据实际证据判断与剃刀牙修复 2357269 的关系。仅做调查所需的最小验证。给出已确认事实、根因或仍缺的关键证据、源码位置和最小修复建议。完成后将有证据的新结论脱敏更新到 Core 的 docs/待修复问题.md 原 OBS-063 条目，保留已有未提交改动、人工结论与历史记录。此次以调查为主，不改产品代码，不覆盖巡检基线，不提交、推送或发布。

> 你深度排查问题

> 你来修复吧

> review下，继续深度查查，看看找到问题根源了吗

> 全部合并推送，清理分支

## 计划

核对原始上报与历史证据，追踪对应发行版及当前源码、游戏原生调用顺序，定向交叉检验后更新原条目。继续检查全部历史指纹的实际调用方、批次内其他牌和监听器，以及联机选牌的恢复条件。

修复阶段先用定向回归捕获档案通知时原牌仍在牌组的问题，在 Core 完成永久牌移除后再通知，配合华恋对联机回收选择的修改复测队友致胜。

## 结论与玩家证据

12 月 17 日的证据指向已归档的永久原牌残留。实际双人战斗已复现一种触发方式。华恋仍在选择是否回收时，队友结束战斗，暂停的出牌在存档后被取消，Core 一直等不到回调返回。原局没有选牌、最后一击和动作取消的逐步记录，这个触发顺序是高可信推断。

- 逐一核对 `artifacts/error-watch/2026-12-18/` 的定向清单与 27 个指纹的完整详情。新增 82 次，累计 168 次、72 指纹。同步 38 次（主机与客户端各 19 次），保存 20 次（战斗结束 1、进入地图节点 18、续玩计数 1），读档 8 次（含菜单探测），原生复制 16 次。各阶段和各端会重复观察同一残留。
- 全部为 Windows v0.115.0（`5b7e59a8`）、Core Beta 2.2.1、Karen v1.2.1。两套未截断的清单均有 BaseLib v3.4.10、KirbyCopy 1.13.1、MintySpire2 v1.4.1、RitsuLib 0.6.23、TeammateStatuses v1.5、WhoCarried 2.2.0、YuWanCard v0.5.13。较长的一套另有 MoreNecrobinderAnimations 0.1.29、QuickRestart v2.0.0、RegentFX 0.5.4 和 ShieldOnly v1.9.62-stone.7。Core 版本取自 `core_telemetry`，未列出 Junna。
- 第 28 层保存 `f08611c648ed` 和第 29 层复制 `4984392e0ae7` 均有非嵌套原生扣次记录，战斗牌与永久来源均从 1 到 0。全部详情均为第 21 层加入、未升级、档案数 7、永久牌 0/3、已耗尽、未移除。其余 25 个指纹为 `lastWrite=unknown`。[记录按对象引用保存，每阶段去重](../../../src/Modules/Shine/ShineService.Diagnostics.cs#L22)。`CombatStateSynchronizer.WaitForSync` 只重建远端牌组，读档也会新建对象。同步 `569e51f16137`、读档 `b45f708bfeb5` 和第 46 层复制 `44b42f4ee304` 都与此吻合。
- 按版本、时间、角色组合及第 28、29、31、33、42、45、46 层遭遇只读匹配到一份三人终局历史。无共享对局标识可直接关联报错。华恋第 13、18、21 层的三张阳光分别在耗尽档案第 1、4、7 项。终局唯一的阳光来自第 21 层，仍标为耗尽，第 28 层无阳光获得记录。第 36 层另获的一张已在第 43 层移除。终局永久牌组没有空壳。历史上传[剔除计数](../../../src/Modules/Telemetry/RunHistorySanitizer.cs#L9)，0/3 来自报错快照。该记录未见剃刀牙，棒球猫第 42 层才获得。

## 顺序与归因

对照 [Core 2.2.1 与 Karen v1.2.1 发行记录](../core-221-karen-121-20261214/README.md)、归档的测试分支 DLL 和游戏同提交程序集。Core `9ce44a6` 至 `22edb85`、Karen `3aa13ef` 至 `6725192` 的相关耗尽、单牌选择及回收逻辑一致。

1. [Enter](../../../src/Modules/Shine/ShineService.cs#L190) 在战斗牌上标记待耗尽并回写永久余量，此处尚未给原牌标记耗尽。[WrapperPatch](../../../src/Modules/Shine/ShineService.cs#L538) 等待批次处理完毕才完成出牌任务。[FlushAsync](../../../src/Modules/Shine/ShineService.cs#L146) 调用 [FinishDepletion](../../../src/Modules/Shine/ShineService.cs#L315)，标记永久牌已耗尽并由 [旧版 ShineArchive.Add（现为 MoveFromDeck）](../../../src/Modules/Shine/ShineArchive.cs#L71) 写入快照，随后播放表现、等待卡牌回调和遗物监听。最后才清理战斗牌并调用永久牌的 `RemoveFromState`。原生实现先从当前牌堆删除，再设移除标记。
2. `<Karen>/src/Core/Models/Cards/KarenBaseCardModel.cs:81` 以 `IsInProgress && !IsEnding` 区分战斗状态。`<Karen>/src/Core/Models/Cards/shine/KarenSunlight.cs:63` 在战斗仍继续时调用 [ChooseCore](../../../src/Modules/Execution/CardSelectionModule.cs#L114)，直接打出致胜一击且战斗已在结束时走战后奖励或直接获得分支。正常回收通过 [Reacquire](../../../src/Modules/Shine/CardCopyService.cs#L28) 新建实例并 [ResetLifecycle](../../../src/Modules/Shine/ShineService.cs#L261) 到 3/3，清除耗尽标记和写入记录。原有扣次记录及第 21 层身份排除了正常回收新牌作为此次空壳来源。
3. 原生 `CardSelectCmd.FromChooseACardScreen` 通过 [ScopedChoiceContext](../../../src/Modules/Execution/ScopedChoiceContext.cs#L28) 转发给 `GameActionPlayerChoiceContext`。`GameAction.Execute` 等待执行或暂停任一完成。进入 `GatheringPlayerChoice` 即交还队列，队友可继续出牌。队友获胜时，`ActionExecutor.ExecuteActions → CheckWinCondition → EndCombatInternal` 在战后钩子之后保存，随后切换到 `NotInCombat`。`ActionQueueSet.CombatEnded` 取消并移出尚未恢复的战斗动作。`GameAction.Cancel` 取消完成信号，未释放 `WaitForActionToResumeExecutingAfterPlayerChoice` 等待的恢复信号。迟到的恢复请求找不到该动作。卡牌回调因此挂起，移牌所在的 `finally` 和其后的 `deck.cleanup` 检查均未执行。
4. 原生 `Player.PopulateCombatState` 逐张调用 `CombatState.CloneCard`，由 [ClonePatch](../../../src/Modules/Shine/ShineService.cs#L419) 将耗尽来源替换为 [空壳](../../../src/Modules/Shine/ShineService.cs#L300)。这条路径已进入归档，[剃刀牙旧故障](../razor-tooth-shine-depletion/README.md) 在归档前即跳过收尾。发行 DLL 仍含 `2357269` 的 [待耗尽升级保护](../../../src/Modules/Shine/ShineService.cs#L480)。

## 最小定向验证与建议

使用 KarenSTS2MCP 在 Windows v0.115.0、BaseLib v3.4.10、Karen v1.2.1 内嵌 Core 2.2.1 做一场本机双人对照及下一战检查。仅加载上述依赖、MCP 和隔离探针。探针准备两张 1/3 阳光和队友致胜牌，订阅动作事件并按引用检查原牌。第一次启动因探针误声明直接依赖 Core，触发角色包校验，修正测试清单后重启。双端游戏通信均绑定回环，静默最小化，关闭遥测上传。

| 同场对照 | 原牌和档案 | 后续 |
| --- | --- | --- |
| 第一张正常跳过 | 动作恢复并完成，移除原牌，档案数 1 | 胜利存档不含该原牌 |
| 第二张等待选择，队友击杀最后一敌 | 暂停时已归档，档案数 2。胜利保存后动作被取消，原牌仍在牌组 | 存档有且仅有一张 0/3 阳光，已耗尽、未待耗尽。迟到的恢复请求只进入等待列表。下一战双端生成空壳，华恋抽到一张 |

主机保存、华恋端下一战复制保留相同扣次记录，主机同步后复制为 `unknown`。已核对日志、胜利存档、选牌与手牌截图。四次 `karen_check_hand` 的模型数与节点数分别为 7、6、5、10，均一致。双端 213 次窗口采样均最小化，焦点违规 0。证据在工作树忽略目录 `out/tmp/obs-063-sunlight/cases/sun/`。

- 游戏 `sts2.dll` SHA-256 为 `395dc11003ea6abed934d9ce13cec62c151715b30399a0d7805978a4e3bdbbf0`。
- 两端均核对工坊下载哈希。Core Beta Runtime 为 `ec35edb441fe53da085d6e52c290418b357b4ea01569c791cd09757be2489921`，Karen DLL 为 `8c94fc147d4f2f8a7bd2be000435d0cdd38bcd9f09eb9a17cb4fa1b7fa0eb826`。

建议按 [耗尽事务约定](../../IMPLEMENTATION.md#L714)，将独立永久原牌的移除提前到归档快照写入后、通知订阅者和等待选牌前。保留回调的原牌引用和战斗副本，后者仍按原流程清理。原牌与战斗牌为同一实例时只移除一次。回收继续创建新生命周期。若需保障被中断的回收选择本身，还需单独核对获胜时选择的完成方式。

已在 `docs/待修复问题.md` 原 OBS-063 行末补充脱敏结论，保留原状态、人工结论和历史。初次调查只改文档，保留巡检基线，后续按授权修复。

## 12 月 18 日追查

### 已点回收仍会失效

同一发行包在另一场双人战斗中复现了第二种时序。**分界点是阳光的出牌动作是否重新执行。** 选项送达主机、双方收到恢复请求时，牌效仍可能停在等待中。

| 选择和队友行动 | 主机与华恋端的证据 | 结果 |
| --- | --- | --- |
| 正常跳过或接受，阳光先恢复 | 两场各有一次对照，均依次出现准备恢复、实际恢复、出牌完成 | 原牌移除。接受时产生独立的 3/3 新牌 |
| 未选择时队友获胜 | 第一场主机等待远端选择。华恋端没有发送该选项，退出界面后才请求恢复，两端已取消动作 | 0/3 原牌写入胜利存档，下一战两端各自复制为空壳 |
| 队友已开始致胜动作，华恋此时确认回收 | 第二场主机收到选项 0，两端进入 `ReadyToResumeExecuting`。随后队友结算完毕、主机保存、两端取消阳光，无实际恢复和出牌完成 | 胜利存档保留 0/3 原牌，本次未生成新牌。测试中加入的棒球猫计数为 0，没有额外闪耀牌奖励 |

第二场的第一张阳光通过公开接口 `Shine.DepleteAfterCurrentResolution` 预置本次强制耗尽。正常出牌从 3/3 扣至 2/3，在回收选择中已标记耗尽、档案数 1、仍在永久牌组。确认后原对象移除，另一个满次对象加入牌组并产生手牌。此后才给华恋加入棒球猫，再正常打出另一张仅剩 1 次的阳光。其档案数已升至 2，队友打出致胜牌后华恋选回收。探针按对象引用核对，胜利存档里的两张阳光同层加入，分别是前一次成功回收的 3/3 新牌和本次中断的 0/3 原牌。后者已耗尽、无待耗尽标记，仍有从 1 扣至 0 的原生扣次记录。

这是对机制的定向验证。12 月 17 日匹配的玩家历史中，第 28 层没有棒球猫。该局缺少选择结果、恢复执行及击杀动作的顺序，无法区分未选和已选待恢复。两种时序都能产生相同的战后检查点。

### 暂停和取消的边界

- 原生 v0.115.0 的 `CardSelectCmd.FromChooseACardScreen` 先同步选择结果，再等 `SignalPlayerChoiceEnded`。未选择即关闭时，`NChooseACardSelectionScreen._ExitTree` 取消本地等待，未到发送选项那一步。远端仍可停在 `PlayerChoiceSynchronizer.WaitForRemoteChoice`。本地 [ScopedChoiceContext.DisposeAsync](../../../src/Modules/Execution/ScopedChoiceContext.cs#L43) 尝试结束未关闭的选择，迟到的恢复请求不能唤醒已出队动作。
- 已选择时，`GameAction.ResumeAfterGatheringPlayerChoice` 只将动作设为可恢复。要再次轮到 `GameAction.Execute`，它才会完成 `_executeAfterResumptionTaskSource`。队友动作完成时，`ActionExecutor.ExecuteActions` 在取下一动作前先检查胜利。`CombatManager.EndCombatInternal` 的 `SaveRun` 在切换到 `NotInCombat` 之前。阳光是 `CombatPlayPhaseOnly` 动作，待选和待恢复两个状态都符合 `ActionQueueSet.CombatEnded` 的取消条件。
- `GameAction.Cancel` 取消的是 `_completionSource`，`PlayCardAction.CancelAction` 处理界面队列。两者均未完成等待恢复的信号。因而 [选牌](../../../src/Modules/Execution/CardSelectionModule.cs#L125) 无法返回给 `<Karen>/src/Core/Models/Cards/shine/KarenSunlight.cs:82–84`。后续的获得新牌、[遗物通知和移牌](../../../src/Modules/Shine/ShineService.cs#L342) 均未执行。[批次](../../../src/Modules/Shine/ShineService.cs#L146) 也未到 `ReportRetainedDeckCard`，这解释了没有 `deck.cleanup` 报错的原因。仅将清理搬到战斗动作的取消事件会晚于胜利存档。

### 重新核对累计 72 个指纹

按指纹去重，采用各组最新详情的累计上报次数。以下匹配使用版本、时间、卡牌、加入层数、档案位置等字段，报错与终局历史之间没有直接关联键。11 月较早的两份历史样本仍单列。

| 观测 | 调用栈与终局对照 | 归因 |
| --- | --- | --- |
| 11 月 24 日，Core 2.0.4，16 指纹、22 次 | 全部为余量 0、未标记耗尽。8 次保存中 7 次为单人续玩初始化，1 次为战斗结束。7 次读档。7 次原生复制中 2 次为牌组预览，5 次为开战。匹配到一份单人记录，第 26 层获得剃刀牙，第 37 层遭遇和 6 项档案与 `a26495979ec5` 一致。第 2 层的《迈向那个舞台》在终局仍未标记耗尽，6 项档案均无此牌。第 1 层的闪耀打击在第 46 层被变化 | 前者符合 [2357269 的旧故障](../razor-tooth-shine-depletion/README.md)。未取得玩家逐次升级事件。闪耀打击没有首次归零记录，无法单独定因 |
| 12 月 10 日，Core 2.0.9，29 指纹、64 次 | 全部由 `FullMapPreview.FullMapPreviewOverlay.PredictNormalCombatCardQueue → CloneMerchantPlayer → RunState.FromSerializable → Player.FromSerializable` 触发。按时段匹配四份终局历史，档案数分别为 63、93、86、78。设观测时档案数为 N，20 个已耗尽指纹（45 次）与第 N 项吻合，9 个未标记指纹（19 次）与第 N+1 项吻合。29 项的卡牌 ID、加入层数和升级等级逐一相符，终局牌组均无对应同名同加入层的牌 | 这些 `path=load` 来自预览用的玩家副本，支持采到归档前后两个中间状态。没有这组牌持续残留或下一战变空壳的证据 |
| 12 月 17 日，Core 2.2.1，27 指纹、82 次 | 0/3、已耗尽，胜利存档、下一战复制与终局残留互相印证 | 与未归档的旧故障分开。联机回收被中断已复现 |

12 月 10 日的 45 次已耗尽观测中 35 次余量为正，10 次为零。四份历史的牌组均有《Starlight第二幕》。Karen v1.0.7（`3b6b5c0`）的 `<Karen>/src/Core/Models/Powers/KarenStarlight02Power.cs:48` 可在重放时要求强制耗尽。Core 2.0.9（`ca92da5`）与 2.2.1 的 `DepleteAfterCurrentResolution` 均只设待耗尽标记。归档时可以保留正余量，直至原牌移出。第二场对照验证了这个中间状态。终局持有能力牌无法证明每次均在战斗中使用了它。

### 修复边界

1. 防止原牌残留时，在写好快照和生命周期后、[派发档案变更](../../../src/Modules/Shine/ShineArchive.cs#L71)和等待外部回调前，完成独立永久原牌的移除。保留战斗副本和上下文引用。核对过 [回收实现](../../../src/Modules/Shine/CardCopyService.cs#L28)，它使用战斗牌重建新对象。现有 Karen 棒球猫按战斗牌和牌名结算，Junna 的耗尽处理会读取永久牌引用和生命周期，需保留这些信息。批次逐张等待，若同批有多张需耗尽，首张挂起会阻止后续处理。可先统一提交该批实际耗尽的永久牌，再按原顺序派发。原局没有同批多张受影响的证据。
2. 保住回收和遗物效果时，最小候选是在阳光的联机战斗回收选择中局部使用原生 `BlockingPlayerChoiceContext`。原生选牌仍会同步结果，选择时不让出当前动作。代价是队友已排队的动作要等玩家选择完成。若需允许队友继续出牌，应让未决选择和一次性奖励按生命周期进入战后结算。已确认、已跳过和尚未作答需分开处理。两种设计尚未实测，不能用自动回收或读档删牌代替。
3. 对后续观测，区分实际续玩、预测克隆和战斗复制。要在单局中确定取消时序，记录耗尽事件、选项同步、动作实际恢复、胜利保存与取消时的阶段即可。无需记录玩家身份。

第二场沿用首场版本、隔离设置和工具，两个游戏实例的游戏、Core 和 Karen DLL 哈希与前述逐项一致。双端窗口分别采样 116、111 次，全部最小化，焦点违规 0。核对了出牌前、两次选牌、正常回收后和胜利奖励截图，回收前后手牌检查均为 7 个模型、7 个节点。主机与华恋端动作日志、模型检查及胜利存档位于工作树忽略目录 `out/tmp/obs-063-sunlight/deep/cases/sun/`。两个测试进程均已关闭。

复核阶段交叉核对主机与客户端的保存和复制，检查联机选择期间断线对队伍的影响，并定向验证胜利存档与续玩。

合并阶段分别将两仓库的本任务改动合入 `main` 并推送。核对远端提交和本地巡检改动后，清理两个任务工作树和本地分支。测试证据和实测包已按文件核对 SHA-256，保留在 Core 本地忽略目录 `out/tmp/obs-063-sunlight/` 与 `artifacts/task-deliverables/obs-063-sunlight/`。

## 联机回收修复

修复阶段沿用 Core `22edb85`、华恋 `6725192`，两仓库均在 `codex/obs-063-sunlight` 工作树完成修改。合入范围只包含本任务的代码、回归和记录。原检出的日常巡检改动保留在本地。

- [ShineArchive.MoveFromDeck](../../../src/Modules/Shine/ShineArchive.cs#L71) 在保存快照和生命周期后同步移除永久牌，随后派发变更。[FinishDepletion](../../../src/Modules/Shine/ShineService.cs#L315) 将归档、表现和回调放在战斗副本的清理保护内，原牌与结算牌相同时只移除一次。保留原有批次顺序及临时复制规则。
- `<Karen>/src/Core/Models/Cards/shine/KarenSunlight.cs` 仅在多人战斗回收选择时使用 `BlockingPlayerChoiceContext`。队友仍可提交出牌，待华恋选择、回收和耗尽监听完成后执行。单人和战斗已结束时的处理沿用原逻辑。
- [复制生命周期回归](../../../tests/ResolutionChecks/Program.cs#L311) 在档案通知中检查移除顺序并抛出指定异常。修改前原牌仍在牌组，断言失败。修改后原牌已移除，战斗副本仍可用。异常向调用方传播，收尾清理了战斗副本，档案仅一项。离线环境直接初始化原生序列化缓存会调用 Godot，旧版也没有新版缓存标记。测试仅在存在该标记时为无原生持久化属性的测试牌临时设置并还原，实际游戏使用原生缓存。

此修复针对新结算。未改写已有存档，未调整历史预览观测分类或巡检基线。双端证据保存在工作树忽略目录 `out/tmp/obs-063-sunlight/fix/cases/sun/`。

### 定向验证

使用 Windows v0.115.0（`5b7e59a8`）、BaseLib v3.4.10、工作树构建的 Core 2.2.2 和华恋 v1.2.2。两端使用 KarenSTS2MCP 和隔离探针，双人回环联机，铁甲战士主机、华恋客户端。探针只准备牌、遗物和记录事件，出牌和选择走游戏入口。

- 第一张阳光预设本次强制耗尽，以 2/3 归档。队友提交防御，华恋跳过回收。双方都先完成阳光结算，再执行防御。原牌移除，未生成新牌。
- 加入棒球猫后，正常打出第二张仅剩 1 次的阳光。队友提交致胜的匕首雨，两端都已接收入队消息。选择同步时两张原牌都已移除，档案有两项。华恋确认回收，双方都先获得一张独立的 3/3 新牌，棒球猫计数变为 1，随后匕首雨执行。奖励界面有一份闪耀牌奖励。双端日志无阳光动作暂停或取消、牌组残留报错、校验不一致或运行异常。
- 主机胜利存档仅有一张阳光，余量 3/3，两项耗尽标记均为假，永久牌组无空壳。经过商店进入下一战，抽牌堆中有一张满次阳光，再通过探针命令抽到手中。出牌前、跳过后、下场首抽完成后和补抽后的 `karen_check_hand` 手牌模型与节点分别为 7、6、5、10，均一致。确认回收后队友已立即致胜，该场此时已无法检查手牌，核对了动作记录、奖励界面、胜利存档与下一战的手牌。已查看移牌前后截图，两端均最小化，焦点违规 0。
- v0.107.1、v0.111.1、v0.113.0 使用对应游戏程序集完成两仓库构建和 Core 的 `ResolutionChecks --copies-only`。这三个版本未做联机实机测试。v0.115.0 还通过 `--save-only`，覆盖存档恢复和最后一次闪耀扣除后升级的保护。

### 首版修复实测包 SHA-256

Core 严格包校验通过，独立目录与华恋内嵌的 6 个文件逐一相符。双端均核对了下列文件。保留原有版本号，未发布。

| 文件 | SHA-256 |
| --- | --- |
| `core.bundle` | `57794899428332f92f97098054672622216be53cf0d5c2ce25777caa9eeac250` |
| `ShoujoKagekiCore.Runtime.Beta.dll` | `006dcc8d46183387fe64ac1bafaa82ff3c55351824d4249aff3bca2fb5b140b2` |
| `ShoujoKagekiAijoKaren.dll` | `66a83b273c1daa7480a77675c27c490bc4089c5c80fb575db0f12df4df896968` |
| `ShoujoKagekiAijoKaren.pck` | `fb9c57d0c16682fe847e115679400da3bf232b8b0451343be4550263476f42db` |
| `core.package.lock` | `47f2f8f08e95ae9eb5b582a7d74ed83caf5c42193b1454443e34c6fed9d352d0` |

## 复核与断线验证

### 第 29 层三条复制记录

按首报顺序，战斗结束保存 `f08611c648ed` 后约一分钟，先出现客户端和主机的远端同步 `569e51f16137`、`69afcc4d6623`，再出现第 29 层原生复制。复制 `1efaf0411e34`、`3c4472eb3b57` 的写入为未知，`4984392e0ae7` 保留第 28 层的原生 1→0。

- 原生 v0.115.0 的 `RunSaveManager.SaveRun(AbstractRoom)` 在联机时由主机保存。`CombatStateSynchronizer.StartSync` 发送本端玩家快照，`WaitForSync` 只对其他玩家调用 `Player.SyncWithSerializedPlayer`，后者重建牌组对象。[写入记录](../../../src/Modules/Shine/ShineService.Diagnostics.cs#L22) 随旧对象失效。
- 对照匹配的三人历史，两个未知值符合主机与另一客户端重建华恋的牌组，保留写入的复制符合持牌端。主机与持牌端都启用 8 个 Mod，仅凭清单或相同扣次不能把保存与复制当成同一进程的同一引用。持牌端直到下一战仍有这张原牌，单靠主机存早了一帧解释不了。原局没有直接关联键、选择结果或恢复动作顺序，仍无法从两种已复现时序中选定一种。
- 本次断线问题只在审查本地阻塞选择改动时复现，不用于推定玩家原局发生过断线。

### 持牌人断线

复核首版修复时发现，`BlockingPlayerChoiceContext` 保持阳光动作执行，`CardSelectCmd.FromChooseACardScreen` 等待 `PlayerChoiceSynchronizer.WaitForRemoteChoice`。原生 `RunLobby` 移除掉线玩家并发出通知，未完成上述等待。v0.115.0 双人局中，华恋在选择期间掉线。主机记录断线超过 120 秒后，已入队的致胜牌仍未执行，再提交打击也只能入队，敌人生命一直为 79。

`<Karen>/src/Core/Models/Cards/shine/KarenSunlight.cs:92` 的 `ChooseRecovery` 只处理这次联机选牌。通过原生选择前后的编号确认其已申请一个选择。主机先转发已接收的选择，再广播玩家离开，两者均走可靠通道。收到持牌人离线事件或发现其在开始等待前已离线时，仍在等待的各端用 `ReceiveReplayChoice` 将这次可选回收按跳过完成，沿用原生回调和清理，不另发消息。结束时解除监听。其他玩家掉线、正常选择、单人和回放不触发这条处理。

### 最终定向复测

Windows v0.115.0 和前述联机环境，铁甲战士主机、华恋客户端，使用 KarenSTS2MCP。初次启动时测试盘空间不足，两个独立游戏目录改为硬链接共享本次测试的程序和资源大文件，保留独立用户目录、日志和端口。两端包内文件与构建哈希一致。

1. 第一张阳光在余量 2 时强制耗尽，主机先排队防御。华恋正常确认回收，两端均先完成阳光、生成一张新牌再执行防御。手牌检查在出牌前、回收后均为 7 个模型和 7 个节点。
2. 添加棒球猫后第二张从 1 扣至 0，双端已将主机的匕首雨入队。华恋停在选择界面时断开客户端。主机确认断线后，本次选择以 `-1` 结束一次，两张原牌均已移除，棒球猫计数从 0 到 1。阳光动作完成后匕首雨执行并获胜。胜利存档保留一张 3/3 非耗尽新牌、两个不同生命周期的耗尽档案，以及一份闪耀牌奖励。
3. 以胜利存档副本重新开双人续玩房间，加载次数变为 1。华恋端显示一份闪耀牌奖励。首张档案余量由 2 变成 0，符合 [Restore](../../../src/Modules/Shine/ShineArchive.cs#L54) 重建档案时 [MarkArchived](../../../src/Modules/Shine/ShineService.cs#L242) 归零的既有规则。永久牌组中的回收新牌仍为 3/3。下一战抽牌堆有一张阳光，补抽后手牌中是满次阳光，无空壳。补抽前后模型和节点数分别为 5、10，均一致。已查看出牌前、回收后、选牌、胜利、续玩奖励与补抽前后截图。两场各端的窗口均最小化，焦点违规 0。未发现结算异常或校验不一致。
4. 修正后华恋在 v0.107.1、v0.111.1、v0.113.0 分别编译通过，v0.115.0 完成上述实测。未做三人联机实测。证据位于 `out/tmp/obs-063-sunlight/` 的 `review/cases/sun/`、`left/cases/sun/`、`left/cases/restore/`。前者为修正前卡住的对照，后两者为最终实测。

最终华恋 DLL 的 SHA-256 为 `2359ba1da0fda2fe59ac5551389c8fbbd52c2255b5f7008148e7975004aa422c`，`core.package.lock` 为 `f8f929c84cb464173c56da8b923eb2fee6e467d8b5d9cc1948b738e0510b3358`。Core、华恋 PCK 和版本号与首版修复相同。
