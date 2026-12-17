# 当前手牌选择与水族馆回合开始时机

## 用户原始要求

1. 水族馆的触发时机在齿轮后面吗
2. 为什么呢，这样设计有啥道理吗
3. 十字弓生成攻击牌 为啥需要水族馆
4. 十字弓生成的牌已经出现在手牌里确无法选中是什么原因
5. 2. Core 通过 `candidates.Distinct().ToArray()` 保存当前手牌快照。 这是在干啥
6. 为啥要保存？
7. 修下Core 的选牌接口，把水族馆的生效顺序改回

## 计划

为 Core 增加从当前手牌选择的入口，保留已有指定候选接口。华恋的约定牌堆接入新入口，并恢复水族馆的回合开始钩子。在隔离游戏中检查十字弓生成牌的可选性、移牌结果和命运的齿轮的先后顺序。

## 结果

在 `src/Api.V1/CardPicking.cs` 和 `src/Modules/Execution/CardSelectionModule.cs` 增加 `CardPicking.PickFromHand`。原生手牌选取使用空过滤器，返回时核对数量、重复项、归属及所在牌堆。指定候选的 `Pick` 继续使用快照。`build.ps1`、`contracts/runtime-v1.md` 和 `sdk/README.md` 登记 `hand-picking@1`。

配套华恋改动在角色仓库。约定牌堆从手牌选取时使用新入口，水族馆恢复到 `AfterPlayerTurnStart`，与命运的齿轮按能力获得顺序结算。

Core 2.2.1 和华恋 v1.2.1 本地构建通过，三个目标均使用同一兼容包。已用 KarenSTS2MCP 进行单人定向验证，开局约定牌堆为空。

| 游戏版本 | 测试 | 结果 |
| --- | --- | --- |
| v0.107.1 | 先水族馆，后命运的齿轮 | 通过。十字弓生成的 RevueDuet 可选。水族馆放入防御后，齿轮立即打出该牌，获得 5 点格挡，防御进入弃牌堆。 |
| v0.111.1 | 水族馆与十字弓 | 通过。选中十字弓生成的落地，约定牌堆显示落地。 |
| v0.113.0 | 先命运的齿轮，后水族馆 | 通过。齿轮结算时约定牌堆为空，随后选入的十字弓生成牌上挑留在约定牌堆。 |

三次选牌均为 8 张手牌全部可选。已查看移牌前后截图，动画结束后 `karen_check_hand` 均为模型与可见节点各 7 张，无缺失或多余节点。三份日志中均无相关异常。首次核查误用约定牌堆能力层数计数，改按牌堆内容、弃牌、格挡和移牌日志复核通过。多人及完整矩阵不在本次定向验证范围内。

已核对 Core 文件清单及华恋锁文件。SHA-256 如下。

| 文件 | SHA-256 |
| --- | --- |
| `core.bundle` | `55d6c123bcc83a55398e3bc8f7b5cb1a4d407c5f0ca30daa29b1a7eebcf2a2ff` |
| `core.package.lock` | `1d6567f8570f1fdff9630daa364afc218260269394ff0ae176a6fd18885702ae` |
| `ShoujoKagekiAijoKaren.pck` | `2ba9a80f447753dcc4100a99e1b95a4f7c0448ffb8763bf9cf3e229a78406cf2` |
| `ShoujoKagekiAijoKaren.Stable.dll` | `e1975fc705f6f10caeef6edc2edc0da4e7cccae017b9c2d973e5aba424e82e43` |
| `ShoujoKagekiAijoKaren.Main.dll` | `eac87da8d14023892d261cb401988f5283d510d496a691ad8b595c21f00fb635` |
| `ShoujoKagekiAijoKaren.Beta.dll` | `2e00e8dee42940b39d23d21f8010f225d186748152271c070faed793e9beb68c` |
