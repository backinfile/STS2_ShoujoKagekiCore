# 遥测部署产物

从仓库生成完整服务目录。

```powershell
python deploy/telemetry/build_release.py --output <new-release-directory>
```

输出包含遥测服务、Web 资源、安装器及其配置回退模块。输出目录必须尚不存在。

发布方将目录作为既有服务的一个新 release 保存，在部署主机运行 install.py。已有 access.json 中的页面路径、上传路径、读取凭据、数据库与服务身份继续使用。首次安装通过 --public-origin 或 TELEMETRY_PUBLIC_ORIGIN 提供 HTTPS 域名，之后从既有 upload_url 恢复。安装脚本保留反向代理路径映射、页面控制、限流、SQLite 备份、原始归档及监控服务。

真实 access.json、service.env、客户端 endpoint 和生产数据独立保管。仓库只维护配置格式及生成程序。部署前备份数据库与归档，记录发行提交。回退选择同时识别旧、新请求格式的服务发行目录。

安装器先验证 Nginx 配置，再暂停维护定时器和现有采集进程，保存迁移前的 SQLite。安装器以服务身份单独执行迁移，再启动受常态资源配额限制的采集服务。候选启动期间上传返回可重试的 503。安装器从回环和 HTTPS 源站核对页面、列表及清单，再确认备份和监控。候选失败时恢复原链接、配置文件、服务及定时器状态。维护任务仍暂停时，安装器另存失败的数据库快照并恢复升级前版本。

生产升级前用副本验证迁移、回退和代表性上传。每日备份附带原始提交文件及校验清单，按现有每日七份轮换。正式报错清理通过独立的定时器启用步骤切换。已有清理定时器沿用安装前状态。

## 上传与查看域名

查看页面和上传使用不同域名。先为独立上传域名配置 DNS，并通过 Certbot nginx 认证器签发名为 `karen-telemetry-upload` 的证书，再运行安装脚本：

```sh
python3 install.py --public-origin https://<page-host> --upload-origin https://<upload-host>
```

`--page-origin` 是 `--public-origin` 的别名。也可使用 `TELEMETRY_PUBLIC_ORIGIN`、`TELEMETRY_UPLOAD_ORIGIN`。重装分别沿用 `access.json` 中的页面与上传域名；更改上传域名保留既有查看入口。相同主机名会在写入访问配置前被拒绝。

安装器维护独立上传虚拟主机及页面主机限制：上传域名仅开放对局、报错和旧客户端会话的 POST 入口；查看页面仅在查看域名提供。已发布客户端使用的原上传路径保留兼容，新客户端仅携带独立上传地址。客户端端点文件的 `Url` 使用 `access.json` 的 `upload_url`。

## Web 资料

安装 Pillow 后，从作者导出的目录构建卡牌缩略图及完整身份索引。

```powershell
python tools/telemetry/build_assets.py --export <author-export-directory>
```

可重复提供 --export 合并多个来源，或通过 --web 指向隔离资料目录。只更新华恋和纯那时，可附加 `--source-mod ShoujoKagekiAijoKaren --source-mod ShoujoKagekiJunna`。原生资料可使用 export_native_metadata.ps1 从本体程序集生成定义，再通过 build_native_assets.py 读取本体 PCK 生成图片。所有模型渲染与图片处理均发生在作者资料构建阶段。

## 页面加载与 PWA

页面按当前视图请求统计或分页对局，完整卡牌和遗物资料在打开对局详情时加载。卡牌按 60 张分批显示，CSV 仍导出全部筛选结果。手机端支持收起筛选、底部导航和独立详情面板。

对比模式从「卡牌统计」进入，原有对比深链接继续生效。语言统计有独立入口。连续改筛选项会合并请求，近期相同条件共享缓存，同条件的对比两侧共享在途请求。「刷新」直接重新查询。

PWA 清单及 Worker 使用相对作用域，沿用现有页面访问路径。支持安装提示的浏览器显示“安装”；iOS 使用 Safari 的“添加到主屏幕”。发行构建按 Web 文件摘要生成缓存版本，新版就绪后显示“更新”。静态缓存最多保留 80 项，按使用加载；API 与受保护页面始终请求服务端，断网导航显示重新连接入口。

服务端为文本响应提供 gzip，静态资源使用私有缓存和 ETag，API 保持 `no-store`。安装脚本保留应用缓存头，并允许同源 Worker 和清单；更新既有部署时需同时应用新安装脚本。

## 错误容量与存储

错误默认上限为 20,000 类、250,000 条报告，部署时可用 `--error-max-groups`、`--error-max-reports` 调整，既有容量配置会保留。对应服务环境变量为 `ERROR_MAX_GROUPS`、`ERROR_MAX_REPORTS`；最大可配 100,000 类、1,000,000 条，数据库仍受 1 GiB 容量保护。页面同时显示类别和报告占用。

相同的完整环境按内容摘要去重并以 gzip 保存，错误记录通过摘要引用；筛选使用独立轻量元数据，调用栈保持全文可搜索。首次升级自动备份数据库并在事务内迁移环境，保留指纹、报告 ID、会话和累计次数。`api/errors?compact=1` 只返回列表摘要，详情接口还原完整环境；原列表格式继续支持。

生产升级前使用数据库副本核对记录与内容，再进行部署；迁移后的 SQLite 空闲页可通过维护窗口中的 `VACUUM` 回收。回退需使用支持 `error_environments` 的发行，或在停止服务后恢复升级前备份。

## 旧报错清理的部署与恢复

安装器保留既有容量与期限配置，新增 `--error-retention-days`、`--error-ignored-retention-days`，默认分别为 7 和 3 天。发行目录包含 `error_retention.py`。

`karen-observatory-error-retention.timer` 每天 UTC 02:30 执行，对应北京时间 10:30，另有 0 至 10 分钟随机延迟，补跑由 `Persistent=true` 控制。

使用 `python3 install.py --error-retention-mode age --error-retention-days 7` 选择纯时间模式。定时器逐份按报告的最后一次事件时间 `last_seen` 清理，满 7 天即符合条件。同一指纹下的旧报告和新报告分别判断。待修、忽略和结案标签均采用同一时限。

默认 `policy` 模式使用有效的指纹策略，定时任务安排在北京时间 09:00 巡检之后。该模式要求导入巡检策略。

上线依次执行以下步骤。

1. 从已确认的源码提交生成新 release，记录文件哈希。备份数据库、访问配置和当前 release 指向。
2. 使用只读一致副本验证迁移，核对原正文、指纹、累计次数、事件时间和环境内容。保存 dry-run 输出，核对当前模式的清理条件。
3. 按现有授权流程复制 release 并执行 `install.py`。安装器为旧库生成迁移前备份，启动新服务并安装每日清理定时器单元。
4. 使用 `policy` 模式时，Karen 按 `docs/error-watch-retention.md` 完成一次全分页巡检及审阅，导入指纹策略。同步先暂停清理，再原子导入。失败时保持暂停，下一次成功同步恢复。
5. 在生产主机以服务用户执行 `app.py --prune-errors --dry-run`，核对候选、保留、预计正文及环境释放量，再按批准的上线安排执行 `systemctl enable --now karen-observatory-error-retention.timer`。`systemctl start karen-observatory-error-retention.service` 可手动触发已安装的清理入口。
6. 核对服务、定时器、清理日志、容量计数及下一次巡检。`policy` 模式下，首次迁移的旧记录经过完整宽限期后进入候选。

同步策略通过现有 SSH 管理连接及本地 CLI 完成，公开上传与只读 API 路由保持现有权限。Karen `tools/error_watch.py sync --ssh-host <production-ssh-config>` 使用服务身份导入，SSH 身份需要能够调用 `runuser`。

清理会永久移除数据库中的完整正文。恢复正文使用迁移或清理前数据库备份，并在停止服务后恢复整个一致 SQLite 文件。回滚前先保存当前数据库以保留新增报告，停止清理定时器和服务，再恢复旧 release 及其兼容备份，处理旧 WAL/SHM 后启动并核对健康及计数。已经完成清理的数据库应由支持 `error_receipts` 的发行读取，避免旧服务把重试计入新报告。单纯切回旧代码无法恢复已淘汰正文。

空间回收按 `services/telemetry/README.md` 的空闲页门槛在维护窗口执行。服务端备份仍按现有每日七份策略轮换，备份中的正文保留到对应备份轮换完成。
