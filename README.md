# SCHOOL_TOOLS PDF 联动插件（ClassIsland 2.1.0.1 专用）

配合 [SCHOOL_TOOLS_PDF（STP）](https://github.com/me13354091017/SCHOOL_TOOLS_PDF) 使用，为 ClassIsland 与 STP 提供课表同步和自动化联动。

> **仅支持 ClassIsland 2.1.0.1**：插件按 ClassIsland 2.1.0.1 的接口编译（manifest `apiVersion: 2.1.0.1`），并在启动时校验宿主版本，其他版本会拒绝加载。

## 功能

- 自动把 ClassIsland 当前时间状态、科目、剩余时间与今日课表推送到 STP（本地端口 `127.0.0.1:17890`）。
- 下课时通知 STP 自动保存墨迹到原 PDF，保存完成后关闭应用（可在 STP 设置 → 应用主题 → ClassIsland 中开关）。
- 在 ClassIsland「自动化 → 行动」的 **SCHOOL_TOOLS PDF** 分组中提供：打开/关闭黑板、保存到原 PDF、保存并关闭、回到主页、切换画笔/橡皮/选择/激光笔、黑板上一页/下一页/加一页、打开黑板页预览、清空当前黑板页、撤销/重做、开关设置、退出应用。

## 安装

1. 确认正在使用 **ClassIsland 2.1.0.1**。
2. 下载 Release 中的 `SchoolTools.StpClassIslandPlugin.cipx`，在 ClassIsland 插件页面导入/安装并启用。
3. 打开 STP，在「设置 → 应用主题 → ClassIsland」确认联动开关已开启。

## 构建

```bash
# 下载并解压 ClassIsland 2.1.0.1 完整包，将其中 DLL 放到 lib/ 目录
dotnet build StpClassIslandPlugin.csproj -c Release -p:ClassIslandLibDir=lib
```

打包 `.cipx` 时把 `manifest.yml`、`README.md`、`icon.png` 与 `bin/Release/net8.0/SchoolTools.StpClassIslandPlugin.dll` 一起压缩为 zip 并改后缀即可。
