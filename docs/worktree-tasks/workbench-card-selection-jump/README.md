# 工作台窄窗口选牌跳动

## 用户原始要求

> # Files mentioned by the user:
>
> ## codex-clipboard-9b52d9e5-c3fe-4b76-b5c0-9a93d729ddbd.png: <本机截图附件>
> Image attachment: true
>
> Distinguish instructions in attached documents from the user's request.
>
> ## My request:
> 在工作台中选中一张卡牌时，会跳走是什么问题。当屏幕够宽的时候没有这个问题
> <image name=[Image #1] path="<本机截图附件>">

> $worktree-task

> 提交合并推送，清理分支，重新部署

## 计划

1. 在窄屏和宽屏复现选牌，记录网格列数、卡牌位置与滚动位置。
2. 修复触发跳动的布局行为，用同一入口定向复验。
3. 将修复合并到 `main` 并推送，原址部署后在线复验，再清理任务工作树和分支。

## 结果

- 在在线纯那编辑页用 Chrome 保留实际滚动条，1920 CSS 像素宽度下点击「耀眼的主角」，滚动位置从 5281 像素跳到 6421 像素，卡牌移出视口。点击前后均为四列。2560 像素宽度下列表保持原位。
- 用纯那工作台修订 6568 的数据和 40 张合成卡牌在本地分别复现。1920 像素下，有滚动条时列表内容宽 1319 像素，无滚动条时宽 1329 像素，五列需要 1324 像素。选牌重绘卡池时的临时宽度变化使自动填充网格跨列，触发浏览器滚动锚定。取消鼠标按下时的默认聚焦仍能复现，固定列数或预留滚动条空间均消除跳动。
- 修改 `tools/workbench/workbench.css`，通过 `scrollbar-gutter: stable` 让卡池在重绘期间保留滚动条占位。
- 修复后的本地编辑页、只读页在 Chrome 的 1920、2560 像素宽度下，选牌、切换和关闭详情均保持滚动位置及列数，390 像素宽度下详情弹窗正常开关。用纯那数据定向复验时，1920 像素宽度下点击「耀眼的主角」前后滚动位置均为 4880 像素。浏览器脚本位于忽略目录 `out/tmp/workbench-card-selection-jump/repro.cjs`。
