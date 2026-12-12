# OBS-046 牌效路由

## 用户原始要求

请立即调查 12 月 12 日巡检中 OBS-046 新增的两次启动失败，重点查明 Windows v0.115.0 下当前工坊测试包 Karen v1.2.0 内嵌 Core 2.2.0 为何在 NativeBoundary.Transpiler → CardPlayRoutingModule.Install 报 effects=0、results=1，导致必需钩子安装失败。用户本次要求先查原因和处理建议。

先按 UTF-8 读本仓库 AGENTS.md、docs/error-watch/README.md、docs/待修复问题.md 的 OBS-046 和既有诊断，核对 artifacts/error-watch/2026-12-12/ 下 directed-observations.json、details.json 的实际栈、补丁顺序、MVID 及启用版本，再对照 src/Modules/Execution/CardPlayRoutingModule.cs、历史修复和本地可用程序集。当前包指纹 a02c947ab7e7，Runtime MVID 与工坊实包一致，含 STS2_Things 3.2.0、RitsuLib 0.6.19、NinjaSlayer、LeiHeng。旧包 cabf9c3bdeb8 使用 Core 2.0.9、STS2_Things 3.1.1 和 RitsuLib 0.6.18。结合 v0.114.0 三例作对照，区分旧百闻牌已修分支和 RitsuBoundary 的历史问题。优先用实际 IL、Harmony 改写顺序或最小离线对照定位哪个改写替换了牌效调用，不能仅凭共装定责。

请在新对话中给出证据、根因和归属、受影响组合及最小处理建议；若证据不足，指出具体缺口和最小验证步骤。Core 属于自有 Mod，外部兼容问题按简单可处理或复杂建议搁置区分。仅做定向排查，保护玩家隐私，保持现有代码、巡检基线和安装环境不变，不提交或发布。

不是我mod的问题吧

大白话讲讲啥问题

为啥要这样做？没有通用的兼容的写法吗？

你看看能接入baselib的接口吗

可以，你按这个方案改改，也查查其他接口

## 计划

核对 BaseLib、RitsuLib 和游戏原生接口，按需安装牌效路由，验证转发、取消、延迟结算和重复安装。

## 实现与验证

从 main 的 `81e4a8b` 创建 `codex/obs046-routing`，保留原检出的巡检文档。后续修改请求授权实现，沿用不提交、不发布的要求。

- `src/Modules/Execution/CardPlayRoutingModule.cs` 在模型就绪并有路由注册时安装，支持晚注册。核对缓存委托的实际目标、调用参数和互斥分支，保留包装器的特殊牌效。既有百闻牌闭包仍单独识别。存在多个独立调用时拒绝识别。
- 游戏 v0.115.0 的 BeforeCardPlayed 和 AfterCardPlayed 提供通知，ModifyCardPlayCount 和 ModifyCardPlayResultLocation 分别修改次数和去向。BaseLib 3.4.9 的 CardModifier.OnPlay 在原牌效之后执行。RitsuLib 0.6.19 的 ICardPlayResultContributor 和 ICardPlayStateContributor 提供牌区、回合结束手牌效果相关能力。ICardOnPlayHookListener 的前置取消结果由所有监听器共同决定，在监听器内提前部署会绕过其他监听器的取消。保留对 RunCardOnPlayHooks 的 Harmony 接入，放在取消判断之后。未新增强制依赖。
- `contracts/runtime-v1.md` 和 `docs/IMPLEMENTATION.md` 更新安装时机与执行顺序。公开签名不变。
- `tests/ObservationChecks/` 增加 `--routing-only`，可附一个《琐事》实现 DLL 路径。无注册、晚注册、重复安装、模拟取消、单次执行、歧义拒绝和百闻牌样例通过。v0.114.0 配 3.1.1、v0.115.0 配 3.1.1 和 3.2.0，均用真实《琐事》补丁分别验证原生和模拟 Ritsu 转发。v0.115.0 ResolutionChecks 的 payloads-only 9 项和 routing-only 两项通过。
- v0.107.1、v0.111.1、v0.113.0、v0.114.0、v0.115.0 引用定向编译通过，零警告和错误。
- Windows v0.115.0 隔离游戏副本使用 BaseLib 3.4.9、纯那 0.2.0、《琐事》3.2.0，分别启用 RitsuLib 0.6.19 和不装 RitsuLib。两次均通过 KarenSTS2MCP 进入战斗，JA15 部署时抽牌堆保持 5 张，第二回合手牌 8 张、抽牌堆 2 张，JA15 进入弃牌堆。启用 RitsuLib 时防御牌增加 5 点格挡。已查看两组截图，日志无 models.failed，两实例均已停止。证据在 `out/tmp/obs046-routing/`。
- 实机使用 main 的开发测试包（清单 2.1.0），Runtime.Beta SHA-256 为 `c1e5403a0d56e3791246b4dbbeb6083b0462d59ed6526c00f1e0149b4c8da720`，core.bundle SHA-256 为 `338a2cb10c64d2d462a3125fa1d82c29199dbbaaa4b63572c78b2ad186a458c1`。最终定向检查无失败。当前工坊内嵌包、NinjaSlayer 与 LeiHeng 全组合及历史 RitsuBoundary 37 Mod 组合未复验。

## 后续用户要求

合并清理，进行发布前测试

## 集成与发布前验证

本次已授权合并和清理。原检出保留巡检文件。开发包验证证据已按哈希复核，归档到 `artifacts/task-deliverables/obs046-routing-20261212/evidence/`。工坊 2.2.0 的打包基线为独立提交 `fc3502e`，发布前测试在临时目录组合该基线与本次修复，使用候选版本 2.2.1。实际集成提交、测试结果及候选包摘要由 `artifacts/task-deliverables/obs046-routing-20261212/release-preflight.md` 记录。
