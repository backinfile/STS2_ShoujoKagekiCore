# 卡牌自身牌效入口

## 用户原文

review下修改

怎么办呢，你再分析分析怎么解决一开始的问题

你来修改并测试

之前的修改可以先撤回

## 计划

从 main 的 6d34801 开始，在独立分支撤回上次委托扫描。复用模型执行钩子，通过正常出牌批次区分原始牌效、箭矢结算和直接调用，独立处理去向。验证兼容包装、复制、重放、闪耀和取消。

## 结果

撤回上次针对委托缓存和 Ritsu 包装方法的识别逻辑。CardPlayRoutingModule 按需安装去向补丁，ShineService 在原生出牌批次记录一次性许可，ModelExecutionModule 在实际 OnPlay 入口按卡牌和 CardPlay 实例消费许可。同步更新实现文档、V1 契约和离线检查。完全绕过 OnPlay 或另外构造 CardPlay 的外部替换仍超出此入口的覆盖范围。

- ObservationChecks 路由定向验证在 v0.107.1、v0.111.1、v0.113.0、v0.114.0、v0.115.0 通过，覆盖安装失败重试、混合委托、缓存清空、独立调用、取消、复制、重放和异常。ResolutionChecks 载荷 9 项、路由 2 项、InitializationBoundaryChecks 3 项通过。
- Windows v0.115.0 隔离实机使用 BaseLib 3.4.9、Karen 1.2.0、Junna 0.3.0、STS2_Things 3.2.0 和 Core 2.2.1 测试包。RitsuLib 0.6.19、无 RitsuLib、0.6.21 分别对应 run-10097、run-8583、run-13356，均正常启动，防御获得 5 格挡，JA15 部署后下回合结算进入弃牌堆，各通过 49 项角色检查。0.6.19 使用作者发布的变体包，Runtime MVID 前缀 6077447c 与报错现场 4a93bb17 不同。未复现含 NinjaSlayer、LeiHeng 的完整组合，未跑多人矩阵。
- 本地证据位于主检出 artifacts/task-deliverables/model-effect-route-20261214/。测试 Runtime.Beta.dll SHA256 为 f36d0580ccc606072d576032d3e536cfa1a349bfdb31172e8785573f4fa15e70，core.bundle SHA256 为 98c4082e853b8c027e513b1f5cb842c4cd45accec030262cb97166ba2e801550。发布前需从合并后源码重新打包。
