# Rim DPS Analysis

**RimWorld 1.7 · v0.8.0 · 简体中文界面**

打开地图右下角的「DPS 显示」，将光标停在一个格子上，就能查看己方火力覆盖和各攻击者的伤害贡献。计算思路来自独立桌面应用 [Rim-data-analysis](https://github.com/AFNW7/Rim-data-analysis)。模组直接读取当前地图、装备和角色，无需安装桌面应用。

安装后在游戏的模组列表中启用 **Rim DPS Analysis**。如果使用 Harmony，请把它排在本模组前面。未加载 Harmony 时，模组使用备用开关。

## 当前交互

1. 只有处于征召状态的己方小人会计入。己方防御炮台也会计入。
2. 地图原版控制按钮行中会出现“DPS 显示”按钮，默认关闭。它使用和肥沃度显示相同的灰底黑边样式，点击后开始绘制光标周围的格子 DPS。
3. 在「选项 → 模组设置 → RimDpsAnalysis」中调整显示半径，关闭设置窗口后自动保存。每格显示能对该格开火的单位合计期望 DPS。
4. 将光标停在某格时，黑色说明框列出当前模式、计算目标、整体护甲和承伤倍率，以及可攻击该格的殖民者和炮台、各自命中率、理论 DPS 与期望 DPS。黑框优先显示在格子左下方，屏幕空间不足时自动调整。
5. 关闭按钮会停止计算并隐藏网格。光标停下 0.35 秒后开始扫描。每帧分批筛选小人和建筑，重绘时最多读取一个攻击者的武器、估算一组目标与武器的防护，或做一次射击检查。先显示光标格，再向外扩展。整圈完成后至少间隔 5 秒更新。刷新期间旧值持续显示，每格的新结果算完后再单独替换该格，旧格仍标明其计算时使用的参考对象。目标筛选不随光标移动重新开始。

## 显示半径

- **显示半径**滑条可选 1–64 格，默认 8 格。已有设置会保留。
- **自定义半径（格）**可直接输入更大的整数，例如 100。只有地图内的格子参与计算。
- 勾选**不限半径（整张地图）**后，从光标所在格向外扫描到地图边界。全图扫描期间移动光标，停稳后优先计算新的光标格，本轮已经完成的其他格子会保留。取消勾选后恢复之前设定的半径。

光标位置不变时，调大半径会接着计算外圈，调小半径会立即隐藏范围外的数字。半径 8 格最多覆盖 197 格，64 格最多覆盖 12,853 格，250 × 250 的整张地图共有 62,500 格。每帧的射击和防护计算上限保持不变，只绘制镜头范围内的数字。大范围拉远镜头时会自动间隔显示数字，光标格始终优先显示，拉近后恢复逐格显示。所有格子仍会参与计算。全图刷新可能耗时很长，先算出的数值可能已过时。需要快速查看局部火力时建议调小半径。

## 计算目标

在「选项 → 模组设置 → RimDpsAnalysis → 计算目标」中单选。关闭设置窗口后保存，下次启动时沿用。手动切换模式会清除上一种模式的数值并从光标格开始重算。同一模式内的正常刷新仍逐格替换旧值。

| 模式 | 目标和命中率 | 适合检查 |
|---|---|---|
| 最强敌人（全网格统一，默认） | 选择最能抵挡己方当前武器组合的敌人。假设他站在每一格，统一使用他的体型和防护，即使格内已有其他小人也一样。 | 重甲或高减伤敌人经过哪些位置时受到的集火最少 |
| 逐格小人（含友军） | 有小人时，用同一个小人的原生射击报告、体型、姿态及防护。无人时，按标准体型、站立、0% 护甲、100% 承伤估算。 | 格内小人此刻会受到多少伤害，以及无甲目标经过空格时面临的火力 |

最强敌人模式只比较本地图可见、存活、未倒地的敌方小人。比较时按所有纳入计算的武器的理论 DPS 加权，选出假设全部命中时受伤最少的一名，排名不受距离、体型和掩体影响。没有合适的敌人时，全网格采用标准无甲目标。网格仅估算各点的持续火力，不预测寻路和能否存活。

逐格小人模式直接读取格内存活且可见的小人，包括倒地者、友军和中立单位。同格有多人时优先敌人，再取格内第一个符合条件的小人。换人时，同一格未完成的计算会从头开始。这里的数值只估算射击结果，不会命令任何单位开火。

## 计算口径

- 理论 DPS 是每发伤害乘连发数，再除以完整攻击周期。
- 攻击周期从游戏的 Verb、装备暖机修正、Pawn 瞄准延迟和冷却数据读取。
- 对参考对象，使用其受伤部位权重、各层衣物覆盖和自身护甲，以及武器穿甲来估算护甲后的伤害。读取 `IncomingDamageFactor` 的最终值来计入坚韧及其他通过此属性生效的效果，也读取针对伤害类型的原版健康、基因和种族倍率。黑框的整体护甲与游戏装备面板的显示口径相同，供对照使用，计算本身仍按部位和层次分别处理。
- 对真实目标先检查射击可达性，再使用游戏原生射击报告。对假想站立目标，通过原版探头及射线 API 检查双方射击位置，再估算掩体、射手、武器、天气、光照和体型因素。完全被墙阻挡的目标不会因为射击报告自身返回非零命中率而被计入。
- 同一格的集火 DPS 是所有可命中该格的征召殖民者和己方炮台结果相加。
- 小机枪塔等 Building_TurretGun 使用建筑定义中的炮塔连发冷却，并计入连发内子弹间隔。原版小机枪塔按 12 伤害、2 连发、4.8 秒冷却估算理论输出约 4.86 DPS。
- 数值表示持续攻击的伤害估算，不模拟目标倒地后的停止攻击、部位毁损、伤害传播或集火过量伤害。

当前版本先覆盖常规远程攻击。近战、复杂多段伤害、爆炸范围伤害、特殊 Beam、护盾、其他 Mod 直接修改受伤流程的特殊补丁，以及逐部位致死判断尚未覆盖。跨帧计算期间装备或状态发生变化时，各格可能暂时显示较早一轮的结果。

## 开发与验证

以下命令均在含 `About/` 和 `source/` 的 `RimDpsAnalysis` 目录中运行。需要 .NET 10 SDK。三组测试用模拟输入执行实际计算代码，无需启动游戏。

```powershell
dotnet run --project .\tests\Defense\Defense.csproj -c Release
dotnet run --project .\tests\HitChance\HitChance.csproj -c Release
dotnet run --project .\tests\Modes\Modes.csproj -c Release
```

构建需要本机 RimWorld 1.7 的 `Assembly-CSharp.dll`、`UnityStubs.dll` 和 `Waylith.dll`。将示例路径改为游戏安装目录。

```powershell
$game = 'D:\SteamLibrary\steamapps\common\RimWorld'
dotnet build .\source\RimDpsAnalysis\RimDpsAnalysis.csproj -c Release "-p:RimWorldDir=$game"
```

编译产物是 `1.7/Assemblies/RimDpsAnalysis.dll`。手动安装时，将 `1.7/`、`About/`、`Languages/`、`LoadFolders.xml` 和 `LICENSE` 复制到游戏的 `Mods/RimDpsAnalysis/` 下。源码目录留在游戏和工坊目录以外。

### 本地部署和工坊预演

使用 [RimDevTools 1.5.15.0](https://github.com/1264600905/RimDevTools/releases/tag/v1.5.15.0) 的 Tools 包，将包中的 `.tools/` 解压到本项目下。首次配置时复制 `mod_config.example.jsonc` 为 `mod_config.jsonc`，填写游戏、工坊和 `ModsConfig.xml` 的实际路径。保留已有本机配置和工坊绑定。

```powershell
.\.tools\RimDevTools.exe doctor
.\.tools\RimDevTools.exe deploy --dry-run
```

确认目标为游戏的 `Mods/RimDpsAnalysis`，关闭游戏后再执行本地部署。下列命令会写入本机游戏目录并校验工坊上传计划，不会在 Steam 创建或更新条目。

```powershell
.\.tools\RimDevTools.exe deploy
.\.tools\RimDevTools.exe steamworkshops status
.\.tools\RimDevTools.exe steamworkshops upload --dry-run --text-language schinese --change-note "v0.8.0 支持集火 DPS 网格、两种计算目标和自定义显示半径。"
```

预演会核对部署收据与文件内容。修改代码、资源或部署配置后需重新部署。首次上传计划为 `create_private`。更新已有条目时应确认 `About/PublishedFileId.txt` 中的 ID 与工坊页面一致，预演为 `update_content_only`。换机后先恢复绑定，避免重复创建。

### 可选的游戏启动测试

示例配置的 `min_active_mods` 只用于自动测试。它包含 Harmony、Camera+、LogSyncMod 和 Biotech。LogSyncMod 1.2.10 的测试定义引用了 Biotech 的 `MechBandwidth`，缺少该 DLC 时会报错。日常使用 Rim DPS Analysis 无需安装这些测试依赖。

关闭游戏，确认已安装 Harmony、Camera+ 和 Biotech。以下命令会先预览，再安装 LogSyncMod 到本机游戏的 `Mods/`，最后在隔离桌面启动游戏。

```powershell
.\.tools\RimDevTools.exe mods install-tools --dry-run
.\.tools\RimDevTools.exe mods install-tools
.\.tools\RimDevTools.exe test run --mode quick --isolated-desktop
```

测试会临时替换 `ModsConfig.xml` 中的启用列表，结束时恢复列表，版本字段可能被改写。检查输出里的 `logSummary` 和原始日志。启动通过后，仍需在地图中检查 DPS 开关、墙角射线、炮台贡献、两种目标模式和半径切换。
