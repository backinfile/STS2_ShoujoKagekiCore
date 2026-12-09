# OBS-052 模型钩子安装修复

## 用户要求

> 你来修复吧，修复告诉我具体修改的代码等

> 合并 清理分支

> 都提升一个小修复版本号

## 计划

核对 Android 上报所用 Core 及第三方程序集线索，复现安装阶段的失败。将改动限定在可验证的模型钩子安装边界，沿用现有初始化回归。

## 结果

OBS-052 的 Core 诊断改动完成。Android 原故障仍待定点修复。

- `src/Modules/Execution/ModelExecutionModule.cs` 在自动模型扫描的 `Harmony.Patch` 失败处附加现场信息，保留原异常及重抛路径。
- `src/Modules/Execution/BoundaryDiagnostics.cs` 记录目标方法全签名、程序集、MVID、元数据令牌、目标方法及 `PatchProcessor.Patch` 上已登记的前缀、后缀、transpiler、finalizer 与 owner。诊断字段不包含本地加载路径。
- `src/Runtime/RuntimeEntry.cs` 将上述信息写进现有 `runtime/models.failed`，无需把多条新日志另行关联。外部安装失败继续按原语义中止，避免在不知道目标方法和依赖时跳过执行作用域。
- `tests/InitializationBoundaryChecks/Program.cs` 增加受控包装失败。目标原始 IL 可读，已安装的 transpiler 在重建包装时抛出原 `MissingMethodException`，断言启动错误记录含目标、MVID、令牌和已安装补丁 owner，且 Harmony 未登记失败的 Core 补丁。

### 验证

- Windows 游戏 v0.107.1（stable ABI）、v0.114.0（beta ABI）分别通过初始化边界检查 6/6。
- 隔离 Windows v0.114.0 使用 BaseLib、RitsuLib 0.6.17、Core Beta 候选、Karen OBS-067 候选及 KarenSTS2MCP，正常到达主菜单和 Karen 战斗。核心 Beta 候选 DLL 的 SHA-256 为 `37038c91dced9117462c3306702354ab23ee1f14a757fa6102d880874b20709d`。测试将候选 DLL 放入隔离的 Core 2.0.9 清单并重算校验值，复用该包资源。
- Android 原组合未复验。已核对 TheFinale 工坊元数据，公开接口未返回下载 URL；下载并启动 SteamCMD 的命令被自动审批拦截。现有证据仍不含上报设备实际加载的 TheFinale DLL、被补丁目标及失效引用来源。由于缺少这些证据，没有引入跳过模型钩子或吞掉异常的兼容分支。

### Core 2.0.10

同步已发布 2.0.9 的来源提交 `ca92da5`，保留 RitsuLib 0.6.17 兼容和卡图导出改动，再将当前构建、清单、README 与发布示例提升到 2.0.10。两个兼容源码与 2.0.9 发行提交逐字节一致。版本一致性核对通过，v0.114.0 初始化边界检查 6/6。验证日志归档于 `artifacts/task-deliverables/fix-obs-052-20261209/`。
