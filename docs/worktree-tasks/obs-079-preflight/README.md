# OBS-079 华恋工坊发布前检查

## 原始要求

用户要求“创建一个新对话查查根本原因，修复下”。请立即处理最新巡检新增的 P1 OBS-079。先查明根因，证据支持后直接做最小修复和针对性验证，完成后同步巡检文档。请实际推进至修复和验证，不要只给排查计划。

先读取本仓库 AGENTS.md 和 <Core 仓库>/AGENTS.md、docs/error-watch/README.md、docs/待修复问题.md 的 OBS-079，按仓库约定使用 worktree-task 进行源码修改。工作树按各仓库根目录的 ../worktrees/<projectName>/<task-slug> 组织。保留已有工作区和文档未提交内容。巡检证据在 Core 主检出的 artifacts/error-watch/2026-12-28/，重点查 details.json、directed-observations.json、karen-load-check.json、publication-verification.json 与两分支实际发行包。注意保护私有地址、凭据、玩家信息和个人目录。

两条 macOS 报告均为 Karen v1.2.3、Core 2.2.3、BaseLib v3.4.10、RitsuLib 0.6.27。12-27 20:31:49 正式版 v0.111.1（cc1f9462，指纹前缀 168bc5fd2601），20:38:13 测试版 v0.115.0（5b7e59a8，8f377f3bead0）。ModManager.TryLoadMod → AssemblyLoadContext.LoadFromAssemblyPath 抛 FileLoadException，尚未进入华恋初始化。两份清单都有 ModLaunchManager 0.5.6，仅测试版栈经过 CollectibleModAssemblyLoader。原始上报路径已脱敏，未见 OBS-062 同名程序集提示。请区分已确认的失败点和潜在原因，不预设是重复安装、第三方冲突或 Core 择版。

请对照两分支实际包、构建与打包设置、DLL 身份与依赖、加载顺序和 macOS 环境证据，寻找两条栈共同的触发条件。优先做能区分假设的最小对照，定位在哪一层修复最有效。Karen 和 Core 都是自有项目，若证据指向 Core 或 SDK，在对应仓库按约定修复。避免吞异常或无依据的兜底。第三方兼容若无法简单处理，按约定写明明确依据后搁置。若本机无 macOS，尽量完成可执行的离线对照和修复前后验证，并明确哪些仍需真机核验。证据仍不足时保留待定位，给出已排除项和还需的最少证据。

完成后更新 Core 主检出 docs/待修复问题.md 中 OBS-079 的处理状态、证据、改动、验证和剩余事项，保留编号、两条原报告、人工备注及其他巡检改动。不要改动全量采集基线。不自动合并、推送、部署或发版。请在本对话汇报实际结果。

合并提交推送，进行推送到创意工坊前检查

## 计划

从 Core 2.3.0 主线构建带发行配置的双分支包，核对 Karen 内嵌包、选择器和角色加载。只同步 OBS-079 巡检记录，保留其他巡检内容。

## 结果

华恋架构修复 00f7302f 和工坊预检版本 126083e1 已合入并推送到 Karen 主线。依据 Core 主线 66bd90a 及正式发行配置在本任务工作树构建双分支，核心代码无改动。巡检文档只提交 OBS-079 条目。

- 正式版 v0.111.1 · cc1f9462 的 core.bundle SHA-256 为 65ef77fce48f66fc86729a02bc0ada3d6f13e9208b978db629d35bdc946e409a。
- 测试版 v0.115.0 · 5b7e59a8 的 core.bundle SHA-256 为 d0d1d5c8ddc2120a0dc548cdf7577f62bb24f21dce1bc68bd817b43faaa3073c。
- 两分支 Core 严格校验通过，内嵌的 8 个 Core 文件与独立构建一致。QEMU Linux ARM64 上 .NET 9.0.15 加载所有交付 DLL 成功。Windows x64 隔离单人选角分别验证单份内嵌、另装同版独立 Core，四次选择和启动指纹一致，Core 和华恋各初始化一次。华恋 v1.2.4 的 ZIP 与入口哈希见 <Karen 仓库>/docs/worktree-tasks/obs-079-macos-load/README.md。
- 工坊尚未上传。macOS 真机和原玩家组合待验。
