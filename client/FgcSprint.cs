using System;
using EFT;
using EFT.InventoryLogic;
using HarmonyLib;
using SPTushonka.Reflection.Patching;

namespace XicarusPrinter;

// The FGC-9 runs one handed, like the MP5K. The body animator picks the arms of the run by WeapSizeModifier, and the game sets
// that
// to the gun's width in the inventory: 2 cells run in the right hand with the left arm free, 3 or more with both hands on the
// gun.
// The FGC-9 is 3 to 6 wide with its stock on. These four places are all that set it for a gun in the hands (taking it out,
// folding,
// a part added, a part removed); after each one the value goes back to 2 for the FGC-9. The size in the stash is not touched, and
// nothing but the run reads the value. Player and bots share this code.
static class FgcSprint
{
    const string Tpl = "a83411c646e8a1a8652f603e";
    const float OneHanded = 2f;
    static bool failed;

    // Plugin.Load: one line, FgcSprint.Enable();
    internal static void Enable()
    {
        On(() => new FgcSprintTakeOut().Enable());
        On(() => new FgcSprintFold().Enable());
        On(() => new FgcSprintPartOn().Enable());
        On(() => new FgcSprintPartOff().Enable());
    }

    static void On(Action enable)
    {
        try
        {
            enable();
        }
        catch (Exception error)
        {
            Plugin.Log.LogWarning("FGC-9 one handed run is off, it keeps both hands on the gun: " + error.Message);
        }
    }

    internal static void Set(Player.FirearmController.FirearmOperation operation)
    {
        if (failed)
            return;
        try
        {
            if (operation?.Weapon?.TemplateId.ToString() != Tpl)
                return;
            operation.Player.BodyAnimatorCommon.SetFloat(PlayerAnimator.WEAPON_SIZE_MODIFIER_PARAM_HASH, OneHanded);
        }
        catch (Exception error)
        {
            failed = true; // once in the log, then the normal run
            Plugin.Log.LogWarning("FGC-9 one handed run stopped: " + error);
        }
    }
}

sealed class FgcSprintTakeOut : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod()
        => AccessTools.Method(
            typeof(Player.FirearmController.SpawnOperation),
            nameof(Player.FirearmController.SpawnOperation.Start),
            new[] { typeof(Il2CppSystem.Action) });

    [PatchPostfix]
    static void Postfix(Player.FirearmController.SpawnOperation __instance) => FgcSprint.Set(__instance);
}

sealed class FgcSprintFold : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod()
        => AccessTools.Method(
            typeof(Player.FirearmController.FoldStockOperation),
            nameof(Player.FirearmController.FoldStockOperation.SwitchToIdle));

    [PatchPostfix]
    static void Postfix(Player.FirearmController.FoldStockOperation __instance) => FgcSprint.Set(__instance);
}

sealed class FgcSprintPartOn : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod()
        => AccessTools.Method(
            typeof(Player.FirearmController.AddModOperation),
            nameof(Player.FirearmController.AddModOperation.OnModChanged));

    [PatchPostfix]
    static void Postfix(Player.FirearmController.AddModOperation __instance) => FgcSprint.Set(__instance);
}

sealed class FgcSprintPartOff : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod()
        => AccessTools.Method(
            typeof(Player.FirearmController.RemoveModOperation),
            nameof(Player.FirearmController.RemoveModOperation.OnModChanged));

    [PatchPostfix]
    static void Postfix(Player.FirearmController.RemoveModOperation __instance) => FgcSprint.Set(__instance);
}
