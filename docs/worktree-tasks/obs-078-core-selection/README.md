# OBS-078 工坊 Core 择版

## 用户原始要求

> 请现在调查巡检新增 P1 问题 OBS-078，优先找根因。本次做诊断，先在本对话给出结论、证据和最小修复建议，暂不改代码、不部署或提交。按仓库约定读取 AGENTS.md、docs/error-watch/README.md、docs/待修复问题.md 的 OBS-078 及 artifacts/error-watch/2026-12-26/ 内相关证据（含 pick-metadata.json、pick-release-check.json、原始详情），跨仓库按配置找到 Karen 并读其 AGENTS.md。保护本地原始信息。只做必要的定向验证。
> Windows v0.115.0，Karen v1.2.3。北京时间 12-25 13:52:17 的 8b871a00d1ca 和 e2df6b5bb63b 来自同次出牌。KarenFall.OnPlay → PromisePileManager.AddFromPileAsync → SelectCards → CardPicking.PickFromHand 抛 MissingMethodException。Core 运行时遥测为 2.2.1，来源清单为 2.2.3。同一版本差异另见于 39 个变化指纹，不能把它们直接算作同一故障。归档两版的 API AssemblyVersion 都为 1.0.0.0，仅 2.2.3 提供该三参方法。Karen 声明要求 Core ≥ 2.2.3 和 hand-picking@1。
> 请用实际发布包、源码和调用栈核实以上线索，从启动发现、独立包与内嵌包选择、API／Runtime 程序集绑定、最低版本及必需功能检查跟到出牌，查明为何该组合能运行至缺方法。区分遥测字段含义与实际 DLL 身份，排查其他解释。指出最早失效的环节、影响范围及重现条件。若仍缺玩家端证据，明确给出能区分各假设的最少日志或核验步骤。

> 查查核心问题

> core设计不是任何版本启动都会加载最新版吗？

> 你看看怎么改？

> 这样现在可以直接兼容 Banana了吗？

> 如果巴拿拿更新过我的coret会不会直接自己兼容了？

> 你来修整吧，你来修改吧。

> 怎么提示的

> 截图我看看，这个逻辑写在哪了

> 打印全名

> 为啥写在core中的逻辑能用？不是banana中的提前加载了吗

> 合并，提交推送

## 计划

1. 工坊包在游戏原生加载共享程序集之前按角色需求择版，保留兼容包的动态择版流程。
2. 引导复用时验证实际绑定与需求，避免旧 Core 导致角色在出牌时才失败。
3. 更新打包校验和说明，定向验证两分支加载顺序与旧包冲突。
4. 将本次修复汇成一个提交，合入 `main` 并推送，保留主检出中原有的巡检文档改动。

## 结果

### 诊断

12 月 25 日的两个指纹来自同一次「坠落」结算。Karen 1.2.3 需要 Core 2.2.3 和 `hand-picking@1`。2.2.1 和 2.2.3 的 API 程序集版本均为 1.0.0.0，前者缺少对应三参方法。运行时上报的版本来自 CoreContext，来源列表采用游戏发现的清单。另 39 个指纹只有版本差异这一共同线索。

BANANA v0.1.267 测试版清单只依赖 BaseLib，通过 `extra_dlls` 声明的两份 DLL 分别与官方 Core 2.2.1 的 API 和 Runtime 逐字节相同。其入口会复用已就绪的 Core，否则自行初始化并设置同一协议的就绪标记。游戏可在执行官方 Core 入口前绑定旧 DLL，旧引导又在检查最低版本和必需功能之前看到 `ready` 就返回。游戏仍按 2.2.3 清单放行 Karen，直到编译选牌方法时才发现缺失成员。

玩家端实际加载顺序待确认。最少需要同一次启动中 Core、BANANA 的加载与跳过额外 DLL 记录，以及 BANANA 使用内嵌或复用宿主、Core 启动阶段的日志。若来源不清，再核对相应 API 和 Runtime 的模块标识或文件哈希。只保留相关行，去掉个人目录。

### 修改

- 将本地候选版本定为 2.3.0，保持现有 API 身份。两个工坊分支均随包附带独立 Selector，在共享程序集绑定前按角色需求和游戏目标选取完整发行包。正式版的 API 条目随 Core 同步择版。
- 选择器和入口都检查已就绪宿主。复用要求 API、Runtime 的实际文件和模块身份、版本、指纹与初始化状态一致。冲突时输出来源和处理方式，标记 Core 和依赖角色加载失败。SDK 拒绝角色预加载 Core 文件。
- 旧安装若先启动不依赖 Selector 的 Core，当前进程只能复核已绑定版本。要实现自动择版，应同步更新独立条目和 Karen 的内嵌包。第三方角色推荐改用清单依赖。

### 定向验证

测试仅使用隔离目录与本地测试包。证据根目录为 `out/tmp/obs078/`。两个分支的 `core.bundle` SHA-256 如下。

| 分支 | 游戏 | BaseLib | SHA-256 |
| --- | --- | --- | --- |
| public | v0.111.1 | 3.4.9 | `5AF03095D4534BE8F20FEF0DE0CE0CBAD4C6080A6B72FD9C0E00EBFDE73AB920` |
| public-beta | v0.115.0 | 3.4.10 | `B7183D3EBAA2429E2B70D13C6FAF190FCA5C2334718326423CA3701BE59BE707` |

- 两个工坊分支构建、严格校验、Karen 内嵌复制和拒绝额外 API 声明通过。BootstrapChecks 10 项通过，SelectorChecks 在模拟本体遍历中验证了 Core 与 API 两类条目、重复来源和不可替换状态。
- KarenSTS2MCP 隔离实机使用 Karen 1.2.3。正式版与 2.2.3 并存、测试版与 2.2.1 并存时，选择器先运行均选中 2.3.0。测试版两份 2.3.0 只初始化一次。日志分别见 `maincheck/`、`mixedcheck/`、`twincheck/`。
- 测试用宿主按 BANANA 的加载流程使用官方归档 DLL。旧宿主在选择器之前或在选择器与入口之间抢先启动，两次均拦截冲突，Karen 未加载。相同 2.3.0 宿主被验证并复用。见 `earlycheck/`、`oldcheck/`、`samecheck/`。
- Core 在模拟宿主前启动时，实际打出「坠落」，选择「打击」进入约定牌堆，格挡增加 8，手牌由 6 张变为 4 张。已核对模型、可见节点与截图，见 `play2/`。未运行完整 BANANA 游戏包。
- 旧排序对照中，归档 2.2.3 引用 BaseLib 3.4.10，在 3.4.9 下发生引用加载错误。换用 3.4.10 后确认旧包可在选择器之前启动，日志记录 `alreadyLoaded=True`，见 `normal310/`。此时无法在同一进程切换 DLL。

### 弹窗全名

冲突提示读取两个 Mod 的清单显示名，名称为空时使用 ID。日志保留冲突来源的 ID 与名称。两分支重新构建并通过严格校验，SelectorChecks 覆盖显示名和空名称。

- `fullname/public` 的 `core.bundle` SHA-256 为 `697E4493754C2156404843DD5CCF7DF7BDB6C86ACD933CB7FAD8CB1675451477`。
- `fullname/public-beta` 的 `core.bundle` SHA-256 为 `2BA3E4ADD03E42F30DEEEE0159CA956C2169C34BBBEA9346914AC68DEE8B9038`。
- v0.115.0 使用归档 Core 2.2.1 和读取 BANANA 真实清单名称的模拟宿主复现。见 `out/tmp/obs078/popupname/`。游戏日志第 57、58 行加载旧 API 和 Runtime，第 103 行确认旧宿主启动，第 105 行独立加载 Selector，第 107 行识别冲突。随后 BaseLib 在主菜单显示提示，见 `popup0.png`。此路径未执行新版 Core 主入口，Selector 已将共享检查源码编入自身程序集。
