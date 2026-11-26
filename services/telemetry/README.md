# Core 遥测服务

Python 3.12+ 与 SQLite。源码维护于 services/telemetry，页面位于 web/telemetry，部署入口位于 deploy/telemetry。

## 本地运行

设置 DATABASE_PATH 为隔离数据库文件，RAW_SUBMISSIONS_PATH 为隔离归档目录，READ_KEY 为至少 24 字符的本地读取凭据，PORT 为可用本地端口。执行以下命令。

```powershell
python services/telemetry/app.py
```

服务监听回环地址。GET /healthz 提供健康检查。页面及读取 API 要求 X-Observatory-Access 请求头与 READ_KEY 一致。部署反向代理负责注入读取头及页面访问控制。

交互读取、巡检、统计和上传各有独立并发额度。请求额度满时返回 503 和 `Retry-After`，限频继续使用 429。巡检请求发送 `X-Observatory-Client: error-watch`。回环 `GET /healthz?metrics=1` 提供报错容量和按请求类型汇总的状态、运行数、耗时及写锁等待，输出使用固定类别。只读监控从回环接口取容量，无需直接打开 SQLite。

| 方法 | 路径 | 用途 |
| --- | --- | --- |
| POST | /api/upload | 原生 RunHistory JSON，8 MiB 上限 |
| POST | /api/upload-session | 旧 r6 会话兼容 |
| POST | /api/errors | v1/v2 报错 JSON，64 KiB 上限 |
| GET | /api/runs、/api/stats | 对局、卡牌及语言统计与过滤 |
| GET | /api/character-stats | 按角色聚合对局数、席位数、胜率、胜负结果与平均楼层 |
| GET | /api/language-stats | 按上报语言聚合局数与占比 |
| GET | /api/runs/{id}、/api/runs/{id}/raw | 历史及原始字节 |
| GET | /api/errors、/api/errors/{id} | 报错聚合及调用栈 |

## 数据格式与兼容

原生 schema_version 保持原含义。Core 对局扩展位于 core_telemetry，其 schema_version 为 2，并携带 core_version、api_version、game_target、game_version、source_mods 和 model_sources。可选 `language` 字段记录游戏当前语言代码（如 `zhs`、`eng`、`jpn`），未初始化时为 `unknown`；旧客户端缺少该字段时保留原协议，展示为未知。对局在生成历史时读取语言，报错沿用会话初始化时的环境快照。先升级服务端以接受可选字段，再发布客户端。模型来源记录完整 model_id、source_mod 和 source_version。卡牌附加 model_full_id，完整身份保存在载荷与来源映射。原生 Category.Entry 继续使用既有 Entry 统计键，附带额外命名空间的完整 ID 保持独立。旧模型输入及旧历史字段继续解析。Core 耗尽牌使用 core_shine_exhaust_cards，旧 karen_shine_exhaust_cards 继续参与历史统计。

报错 v1 原样接受，v2 增加相同 core_telemetry。旧 mod_version 仍指 Karen 版本，Core 版本独立保存。错误指纹包含版本及来源，稳定 report_id、session_id 和累计 count 保持重复及乱序幂等。409 表示报错身份冲突。

对局身份继续使用原平台、种子、开始时间和玩家席位，Core 元数据不会更换已有对局 ID。重复与冲突原始请求均按 SHA256 保留。原始归档使用受限目录、原子写入、校验读取和每日 tar.gz，容量不足时拒绝确认新数据。

派生事实格式为 4。新版 `is_custom_game=true` 与旧版 `game_mode="custom"` 均归为自定义局，不推断标准初始牌；Dread、Blitz 可独立筛选。启动发现旧格式后先备份 SQLite，再在事务内重建 facts 和模式索引，保留原 id、digest、payload 和 received。错误聚合复用已有 environment JSON 列保存 Core 上下文，保留旧列及报错身份。数据库缺少旧增量字段时以幂等 ALTER TABLE 补齐。

```powershell
python services/telemetry/app.py --backup <database-backup>
python services/telemetry/app.py --backup-set <new-backup-directory>
python services/telemetry/app.py --restore-backup-set <backup-directory> <new-restore-directory>
python services/telemetry/app.py --rebuild
python services/telemetry/app.py --archive-raw
```

成套备份包含 SQLite、其索引引用的原始文件以及 SHA256 清单。恢复命令写入新目录并校验数据库、文件完整性及索引覆盖。旧 SQLite 备份使用独立副本和原归档目录，执行 `--repair-raw-index` 可从 tar.gz 清单重建缺失的文件定位。只有全部缺失成员通过校验才提交更新。

原始归档以 `RAW_SUBMISSIONS_LIMIT_BYTES` 限制在线原始文件与归档文件占用，缺省 4 GiB。归档压缩会释放额度，备份空间另计。`--archive-status` 可核对历史原始字节、在线占用、剩余量及孤立或缺失文件数。

对局支持原有筛选，以及 core_version、game_target、source_mod、language。`GET /api/stats` 的 `language_distribution` 返回 `language`、`runs`、`share`，`language_total_runs` 为分母；按当前服务端筛选与统计样本计算，每个上报对局计一次，多人席位不重复计数，旧数据计入 `unknown`。语言属于上传端；同一多人局沿用现有对局去重，统计首个成功接收载荷的语言。语言字段不参与对局身份与错误指纹。报错支持原有筛选，以及 core_version、game_target、source_mod。SQL 值使用参数绑定，页面动态字段转义，CSV 保留公式前缀防护。

角色统计沿用对局和卡牌统计的公共筛选。默认排除第 5 层及以前放弃的对局，可用 `sample=all` 查看全部。每个角色的对局数按对局 ID 去重，胜率按胜利席位除以统计席位，平均楼层按同一批席位计算。多人局的胜负和到达楼层沿用该局结果。

语言页使用 `GET /api/language-stats`。它沿用公共筛选和统计样本口径，返回 `language_distribution`、`language_total_runs` 与 `filters`。多人局命中角色条件后仍按一个对局计算，旧上报显示为未知。

初次启动在事务内补齐筛选索引和卡牌统计所需的紧凑席位数据。SQLite 触发器随 `runs` 的插入、事实更新和删除同步这些派生表。备份、旧版服务写入、重开以及重建事实均复用同一数据库记录，原始载荷无需重写。

## 游戏端

TelemetryModule 按 ICoreModule Order 100 初始化。CoreSettings 的 EnableDataUpload、EnableErrorUpload 均默认开启，TelemetryBaseUrl 优先于嵌入默认配置。发布构建通过 TelemetryEndpointPath 注入现行发行配置，嵌入名为 CoreTelemetryEndpoint.json，格式为带 Url 字段的 JSON。真实地址配置由发布方保管。

历史钩子使用原生序列化与 ShineHistory.InjectIntoHistoryJson，队列目录为 Core 数据目录中的 telemetry/pending 和 telemetry/errors。启动时原子迁入旧 Karen pending/errors 队列，保留端点目录、原始载荷及重试记录。对局队列上限为 64 项、64 MiB、单条 8 MiB。报错队列上限为 32 项、2 MiB、单条 64 KiB，每分钟最多一个新请求。按端点分隔、内容去重、原子落盘、有限重试及 Retry-After 均保留。对局 409 完成投递，报错 409 保留为 rejected 文件。开关关闭时暂停对应队列，报错同时停止新采集并清空内存聚合。退出卸载日志回调和定时器。

ExportsModule 按 Order 200 初始化。模型与角色来源使用本体发现快照，PNG 渲染由作者命令启动。

```text
core exportcards [path] [scale]
core exportjson [path]
```

默认输出 user://CoreCardExports/，PNG 缩放范围为 0.25 至 4。完整导出生成基础/升级 PNG、引用卡牌、cards.json、game_info.json 与转义后的 index.html。文件名包含完整模型 ID 的摘要。exportjson 只生成 JSON 资料。

## 定向验证

```powershell
python -m unittest discover -s services/telemetry -p test_core_protocol.py
dotnet run --project tools/telemetry/upload-tests/UploadTests.csproj -- <temporary-queue-root>
dotnet run --project tools/telemetry/error-tests/ErrorTests.csproj -- <temporary-queue-root>
node tools/telemetry/test_web.cjs
```

旧服务回归用例保留在 test_app.py 和 test_errors.py，按本次改动选择具体 unittest 方法。各测试使用临时数据库与本地随机端口。

## 报错容量与压缩

默认接收上限为 20,000 类错误、250,000 条报告，可通过 `ERROR_MAX_GROUPS`、`ERROR_MAX_REPORTS` 配置。完整环境按摘要共享并 gzip 压缩，筛选元数据单独存放。首次迁移会生成 `backups/before-error-compression-*.sqlite3` 并在事务内完成。报告身份、累计计数、乱序重试和 Mod/Core 版本信息保持原有含义。

报错页面使用 `GET /api/errors?compact=1` 获取摘要，打开详情时再还原环境和调用栈。容量保护、每日预算及请求限流继续生效。

## 旧报错生命周期

`ERROR_RETENTION_MODE=age` 按每份报告最后一次事件时间 `last_seen` 清理完整报告，期限由 `ERROR_RETENTION_DAYS` 控制，默认 7 天。同一指纹下分别判断每份报告，巡检标签和保护状态均采用同一期限。指纹最后一次事件也到期且没有未到期报告时，退役该分类并释放活动名额。去重回执和累计统计继续保留。可通过停止清理定时器暂停定时执行。

默认 `policy` 模式按巡检策略处理，普通报错连续 7 天没有有效新上报后淘汰正文，明确忽略的指纹为 3 天。`ERROR_RETENTION_DAYS` 和 `ERROR_IGNORED_RETENTION_DAYS` 可配置为 1 至 3650 天。

`policy` 模式的 `last_activity` 使用服务端实际接受新报告或累计次数增长的时间，重复及乱序重试保持原值。历史日志补传在 `policy` 模式中从本次有效接收开始计时，在 `age` 模式中按报告原有事件时间计时。

首次升级先生成 `backups/before-error-retention-*.sqlite3`。旧库缺少计数更新的接收时间，`policy` 模式下既有类别从迁移时起获得完整宽限期。迁移和清理均使用事务，上传、策略导入和清理通过同一 SQLite 写锁串行提交。

在 `policy` 模式中，待处理、待上线核验及待原包核验记录按指纹保留。管理员通过 `--sync-error-policy <policy-file>` 原子导入巡检策略。格式如下。

```json
{
  "schema_version": 1,
  "generated_at": 1794272400,
  "valid_until": 1794294000,
  "groups": {
    "<64-character-fingerprint>": {"status": "protected", "closed_at": 0}
  }
}
```

`status` 支持 `ordinary`、`ignored`、`protected`、`closed`。结案条目记录稳定的 Unix 秒 `closed_at`，按最近服务端活动与结案时间的较晚值，再保留普通报错期限。已保护的映射只能显式结案或继续保护。已结案的时间必须稳定，重新打开时改为保护。缺失或过期策略、未映射指纹、未知活动时间均保留。策略最大有效期 72 小时，Karen 导出器使用成功巡检后 6 小时，保证次日巡检失败时旧忽略策略已经失效。`--suspend-error-retention` 使巡检策略失效，成功重导入后恢复。此命令用于 `policy` 模式。

```powershell
python services/telemetry/app.py --prune-errors --dry-run
python services/telemetry/app.py --prune-errors
```

维护命令读取 `DATABASE_PATH`。首次创建 `Store` 会执行必要的数据库迁移，生产只读评估使用 SQLite 只读连接，迁移与清理预览在副本执行。dry-run 输出候选和保留原因、正文 UTF-8 字节数、扣除保留摘要后的预计清除字节数、报告条数、可移除环境及压缩字节数、空闲页和耗时。正式执行额外输出实际淘汰类别、删除报告及环境数量。事务内保存最近 90 次成功结果，异常记录 `failure_scope=transaction_rolled_back` 并由服务日志保留。

清理将正文缩为首行最多 160 字的摘要，清空调用栈和环境引用。完整报告的会话、首次接收及每报告时间明细被移除，报告 ID、累计次数、身份哈希保存在 `error_receipts`，会话只保留不可逆摘要供精确去重。环境只在确认没有类别引用时删除。旧报告重试保持幂等，累计数增长或新报告复发时恢复完整可观察状态，同时保留历史累计、首次和最近事件时间。旧报告重新建立完整明细时，`received=0` 表示原接收时间已淘汰，服务端活动仍记录当前时间，累计次数续传继续免于新报告的每日预算。

`stored_groups`、`stored_reports` 和容量限制统计活动类别及完整报告。`retired_groups`、`receipt_reports` 单独统计已淘汰摘要和重试凭据。历史摘要与去重状态继续计入数据库实际大小。默认列表只列活动类别。指纹详情返回 `data_state=retired`、`retired_at` 和 `retention_reason`，页面显示“正文已淘汰”。

巡检使用 `GET /api/errors?inventory=1`，读取活动和已淘汰指纹的轻量清单。每页最多 500 项，下一页携带 `after=<next>` 与首屏 `revision`。有效上传或清理改变清单后返回 `inventory_changed`，采集器重新读取完整分页。历史指纹缺失、计数倒退、访问失败及分页不完整均不能推进成功基线。详情采集可合并同指纹的较新计数和淘汰状态，完整性边界以已通过校验的清单修订号为准。修订号之后才出现的新指纹留给下一次巡检，服务端对其保守保留。

固定快照从 `inventory=1&snapshot=start` 获取。后续页带回返回的 `snapshot`、`revision` 和 `after`。快照有效期最长五分钟，跨页一致，过期返回 409 并从首屏重新开始。未要求快照的读取仍沿用修订号校验。Core 的巡检采集器支持两种分页和旧版普通列表。

### 空间回收

清理释放的 SQLite 页会供后续写入复用。结果中的 `space_after` 给出实际空闲页和字节数。空闲空间同时达到 16 MiB、数据库页数的 20% 时，`vacuum_recommended` 为真。维护窗口先备份，停止采集服务和清理定时器，再使用 SQLite `VACUUM` 回收文件空间，完成后核对 `PRAGMA integrity_check`、类别及报告数量并恢复服务。预留至少一个数据库文件大小的可用空间。每日清理只做生命周期淘汰和空闲页统计。
