using System;
using System.Reflection;
using RimWorld;
using UnityEngine;
using Verse;

namespace RimDpsAnalysis;

/// <summary>
/// Adds the toggle to RimWorld's own map-controls row. The patch is optional so
/// the mod still works when a user starts without Harmony loaded.
/// </summary>
internal static class DpsMapControlsPatch
{
    private const string HarmonyId = "rimdpsanalysis.overlay.mapcontrols";
    private static Command_Toggle? fallbackCommand;

    public static bool IsInstalled { get; private set; }

    public static void Install()
    {
        try
        {
            var harmonyType = FindLoadedType("HarmonyLib.Harmony");
            var harmonyMethodType = FindLoadedType("HarmonyLib.HarmonyMethod");
            if (harmonyType == null || harmonyMethodType == null)
            {
                return;
            }

            var original = typeof(PlaySettings).GetMethod(
                "DoMapControls",
                BindingFlags.Instance | BindingFlags.NonPublic);
            var postfix = typeof(DpsMapControlsPatch).GetMethod(
                nameof(Postfix),
                BindingFlags.Static | BindingFlags.NonPublic);
            if (original == null || postfix == null)
            {
                return;
            }

            var harmony = Activator.CreateInstance(harmonyType, HarmonyId);
            var harmonyMethod = Activator.CreateInstance(harmonyMethodType, postfix);
            var patchMethod = harmonyType.GetMethod(
                "Patch",
                BindingFlags.Instance | BindingFlags.Public,
                null,
                new[]
                {
                    typeof(MethodBase),
                    harmonyMethodType,
                    harmonyMethodType,
                    harmonyMethodType,
                    harmonyMethodType,
                },
                null);
            patchMethod?.Invoke(harmony, new[] { original, null, harmonyMethod, null, null });
            IsInstalled = patchMethod != null;
        }
        catch (Exception ex)
        {
            LogUtil.Warning($"无法接入原版地图按钮栏，将使用备用按钮：{ex.Message}");
        }
    }

    private static Type? FindLoadedType(string fullName)
    {
        var direct = Type.GetType(fullName + ", 0Harmony");
        if (direct != null)
        {
            return direct;
        }

        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            var type = assembly.GetType(fullName, false);
            if (type != null)
            {
                return type;
            }
        }

        return null;
    }

    private static void Postfix(WidgetRow row)
    {
        var enabled = RimDpsAnalysisMod.Settings.ShowCellOverlay;
        row.ToggleableIcon(
            ref enabled,
            TexButton.ShowFertilityOverlay,
            "DPS 显示",
            SoundDefOf.Mouseover_ButtonToggle,
            "显示光标周围每个格子的集火期望 DPS");
        if (enabled != RimDpsAnalysisMod.Settings.ShowCellOverlay)
        {
            SetOverlayState(enabled);
        }
    }

    public static void DrawFallback()
    {
        fallbackCommand ??= new Command_Toggle
        {
            defaultLabel = "DPS 显示",
            defaultDesc = "显示光标周围每个格子的集火期望 DPS",
            icon = TexButton.ShowFertilityOverlay,
            isActive = () => RimDpsAnalysisMod.Settings.ShowCellOverlay,
            toggleAction = ToggleFallback,
        };

        var result = fallbackCommand.GizmoOnGUI(
            new Vector2(UI.screenWidth - 142f, UI.screenHeight - 124f),
            75f,
            default);
        if (result.State == GizmoState.Interacted)
        {
            fallbackCommand.ProcessInput(result.InteractEvent);
            Event.current.Use();
        }
    }

    private static void ToggleFallback()
    {
        SetOverlayState(!RimDpsAnalysisMod.Settings.ShowCellOverlay);
    }

    private static void SetOverlayState(bool enabled)
    {
        RimDpsAnalysisMod.Settings.ShowCellOverlay = enabled;
        if (enabled)
        {
            RimDpsAnalysisMod.Settings.Enabled = true;
        }

        RimDpsAnalysisMod.Settings.Write();
    }
}
