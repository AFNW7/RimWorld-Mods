# 防御计算回归测试

独立控制台程序直接编译项目中的 `DpsDefenseCalculator.cs` 和 `DpsReferenceSelector.cs`。游戏类型由最小测试桩提供，不需要启动游戏、联网、登录或安装额外测试包。

在 `RimDpsAnalysis` 项目目录中使用 .NET 10 SDK 运行

```powershell
dotnet run --project .\tests\Defense\Defense.csproj --configuration Release
```

测试覆盖护甲、穿甲、衣物覆盖与层数、缺失部位、击中权重、特性受伤系数、健康和基因的特定伤害倍率、种族伤害倍率、护甲伤害转换和装备界面整体护甲。目标选择测试覆盖武器组合变化、目标在扫描期间失效，以及没有可用参考对象。返回码为零代表全部通过。

桩的用途是为真实生产计算器提供可控输入，不能验证游戏程序集 API、其他 Mod 的补丁或游戏内表现。对游戏版本的兼容性需要另行编译项目及在游戏内验证。
