# RimWorld Mods

这里集中维护我的《环世界》模组。每个模组独立构建，游戏版本、安装步骤和使用说明见各自的项目目录。

| 模组 | 游戏版本 | 功能 |
| --- | --- | --- |
| [Rim DPS Analysis](Dpsanalysis/RimDpsAnalysis/) | 1.7 | 在地图上查看征召殖民者和防御炮台对每个格子的集火伤害，比较掩体、命中率与护甲的影响。 |

## 使用与开发

- 仓库提供源码。GitHub 的 **Download ZIP** 不含编译好的模组 DLL，请按项目说明构建并只部署对应模组。
- 新模组放入独立目录，保留各自的 `About/`、版本目录、源码、测试和许可证。构建输出、本机路径、参考资料和工坊发布记录在本地管理。
- 项目可使用 [RimDevTools](https://github.com/1264600905/RimDevTools) 部署和检查发布内容。工具和游戏程序集需要单独安装。

## 相关项目

[Rim-data-analysis](https://github.com/AFNW7/Rim-data-analysis) 是独立的武器数据分析桌面应用。Rim DPS Analysis 沿用了它的远程伤害分析思路，在游戏内直接读取当前地图和装备。运行模组无需安装桌面应用。
