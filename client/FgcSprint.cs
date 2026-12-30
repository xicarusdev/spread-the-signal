using System;
using EFT;
using EFT.InventoryLogic;
using HarmonyLib;
using SPTushonka.Reflection.Patching;

namespace XicarusPrinter;

static class FgcSprint
{
    const string Tpl = "a83411c646e8a1a8652f603e";
    const float OneHanded = 2f;
    static bool failed;

    internal static void Enable()
    {
        On(() => new FgcSprintTakeOut().Enable());
        On(() => new FgcSprintFold().Enable());
        On(() => new FgcSprintPartOn().Enable());
        On(() => new FgcSprintPartOff().Enable());
    }

    static void On(Action enable)
    {
        try { enable(); }
        catch (Exception e) { Plugin.Log.LogWarning("FGC-9 one handed run is off, it keeps both hands on the gun: " + e.Message); }
    }

    internal static void Set(Player.FirearmController.FirearmOperation operation)
    {
        if (failed) return;
        try
        {
            if (operation?.Weapon?.TemplateId.ToString() != Tpl) return;
            operation.Player.BodyAnimatorCommon.SetFloat(PlayerAnimator.WEAPON_SIZE_MODIFIER_PARAM_HASH, OneHanded);
        }
        catch (Exception e)
        {
            failed = true;
            Plugin.Log.LogWarning("FGC-9 one handed run stopped: " + e);
        }
    }
}

sealed class FgcSprintTakeOut : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() => AccessTools.Method(typeof(Player.FirearmController.SpawnOperation), nameof(Player.FirearmController.SpawnOperation.Start), new[] { typeof(Il2CppSystem.Action) });

    [PatchPostfix]
    static void Postfix(Player.FirearmController.SpawnOperation __instance) => FgcSprint.Set(__instance);
}

sealed class FgcSprintFold : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() => AccessTools.Method(typeof(Player.FirearmController.FoldStockOperation), nameof(Player.FirearmController.FoldStockOperation.SwitchToIdle));

    [PatchPostfix]
    static void Postfix(Player.FirearmController.FoldStockOperation __instance) => FgcSprint.Set(__instance);
}

sealed class FgcSprintPartOn : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() => AccessTools.Method(typeof(Player.FirearmController.AddModOperation), nameof(Player.FirearmController.AddModOperation.OnModChanged));

    [PatchPostfix]
    static void Postfix(Player.FirearmController.AddModOperation __instance) => FgcSprint.Set(__instance);
}

sealed class FgcSprintPartOff : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() => AccessTools.Method(typeof(Player.FirearmController.RemoveModOperation), nameof(Player.FirearmController.RemoveModOperation.OnModChanged));

    [PatchPostfix]
    static void Postfix(Player.FirearmController.RemoveModOperation __instance) => FgcSprint.Set(__instance);
}
