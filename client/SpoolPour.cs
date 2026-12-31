using System;
using System.Collections.Generic;
using System.Text.Json;
using BepInEx.Unity.IL2CPP;
using Comfort.Common;
using EFT;
using EFT.Hideout;
using EFT.InventoryLogic;
using EFT.UI;
using EFT.UI.DragAndDrop;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using SPTushonka.Reflection.Utils;
using UnityEngine;
using UnityEngine.EventSystems;

namespace XicarusPrinter;

// A supported server opts this session into a separate printer item event.
// Nothing is consumed, removed, or predicted on the client.
internal static class SpoolPour
{
    const string GuidKey = "com.lacyway.mc";
    static IntPtr backend, profile;
    static HashSet<string> templates, blocked;
    static bool installed, attempted;
    static string pending;
    static double expires;
    static int lastDrop = -1;
    static InventoryScreen screen;

    internal static void Read(JsonElement state, IEftSession session)
    {
        backend = IntPtr.Zero;
        try
        {
            if (session?.Profile == null
                || !state.TryGetProperty("spoolPour", out var allowed)
                || allowed.ValueKind != JsonValueKind.True
                || !state.TryGetProperty("pourBlock", out var list)
                || list.ValueKind != JsonValueKind.Array
                || IL2CPPChainloader.Instance?.Plugins.TryGetValue(GuidKey, out var pluginInfo) != true
                || pluginInfo.Instance == null)
                return;
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var jsonElement in list.EnumerateArray())
                ids.Add(jsonElement.GetString());
            var rolls = new HashSet<string>(StringComparer.Ordinal);
            foreach (var filament in PrinterData.Filaments)
                if (!string.IsNullOrEmpty(filament.Template))
                    rolls.Add(filament.Template);
            if (rolls.Count == 0)
                return;
            if (!attempted)
            {
                attempted = true;
                new PourDrop().Enable();
                new PourColour().Enable();
                installed = true;
            }

            if (!installed)
                return;
            if (profile != session.Profile.Pointer)
            {
                pending = null;
                screen = null;
            }

            blocked = ids;
            templates = rolls;
            profile = session.Profile.Pointer;
            backend = session.Pointer;
        }
        catch
        {
            backend = IntPtr.Zero;
        }
    }

    static bool Free(Item item)
        => item != null && !item.QuestItem && item.PinLockState == EItemPinLockState.Free && !blocked.Contains(item.Id);

    static bool Owned(Inventory inventory, Item item)
    {
        if (item.CurrentAddress?.TryCast<GridItemAddress>() == null)
            return false;
        var stash = inventory.Stash;
        var equipment = inventory.Equipment;
        for (int depth = 0; depth <= 40 && Free(item); depth++)
        {
            var parent = item.CurrentAddress?.TryCast<GridItemAddress>()?.Grid?.ParentItem;
            if (parent == null)
            {
                var slot = item.CurrentAddress?.TryCast<SlotItemAddress>()?.Slot;
                return slot != null
                    && equipment != null
                    && slot.ParentItem?.Pointer == equipment.Pointer
                    && slot.ContainedItem?.Pointer == item.Pointer
                    && (equipment.GetSlot(EquipmentSlot.Pockets)?.Pointer == slot.Pointer
                        || equipment.GetSlot(EquipmentSlot.TacticalVest)?.Pointer == slot.Pointer
                        || equipment.GetSlot(EquipmentSlot.Backpack)?.Pointer == slot.Pointer);
            }

            if (parent.Pointer == stash?.Pointer)
                return true;
            if (parent.Template == null
                || (parent.Template.ParentId.HasValue && parent.Template.ParentId.Value.ToString() == "5448bf274bdc2dfc2f8b456a"))
                return false;
            item = parent;
        }

        return false;
    }

    static bool Amount(Item item, out double grams)
    {
        var resourceComponent = item.GetItemComponent<ResourceComponent>();
        grams = 0;
        if (resourceComponent == null
            || resourceComponent.MaxResource != 1000
            || !float.IsFinite(resourceComponent.Value)
            || resourceComponent.Value < 0
            || resourceComponent.Value > 1000)
            return false;
        grams = Math.Round((double)resourceComponent.Value, 3);
        return Math.Abs(grams - resourceComponent.Value) < 0.0001;
    }

    static bool Pair(
        GridView grid,
        DragItemContext from,
        ItemContext target,
        out ClientBackendSession session,
        out double sourceAmount,
        out double targetAmount)
    {
        session = null;
        sourceAmount = targetAmount = 0;
        if (backend == IntPtr.Zero
            || from?.Item == null
            || target?.Item == null
            || from.Item.TemplateId != target.Item.TemplateId
            || !templates.Contains(from.Item.TemplateId.ToString())
            || grid == null
            || !grid.isActiveAndEnabled
            || from.Cancelled
            || from.Source == null
            || from.Source.ViewType != EItemViewType.Inventory
            || target.ViewType != EItemViewType.Inventory
            || !from.MergeAvailable
            || !target.ModificationAvailable
            || !from.Source.Searched
            || !target.Searched
            || !PrinterData.Ready
            || PrinterData.Busy
            || pending != null && Time.realtimeSinceStartupAsDouble < expires
            || Singleton<AbstractGame>.Instantiated && Singleton<AbstractGame>.Instance.TryCast<HideoutGame>() == null)
            return false;
        var item = from.Item;
        var itemB = target.Item;
        if (item.Id == itemB.Id
            || item.StackObjectsCount != 1
            || itemB.StackObjectsCount != 1
            || item.StackMaxSize != 1
            || itemB.StackMaxSize != 1
            || from.ItemAddress?.Pointer != item.CurrentAddress?.Pointer
            || itemB.CurrentAddress?.TryCast<GridItemAddress>()?.Grid?.Pointer != grid.Grid?.Pointer
            || !Amount(item, out sourceAmount)
            || !Amount(itemB, out targetAmount)
            || sourceAmount <= 0
            || targetAmount >= 1000)
            return false;
        session = PatchConstants.BackEndSession?.TryCast<ClientBackendSession>();
        if (session == null || session.Pointer != backend || session.Profile?.Pointer != profile)
            return false;
        var inv = session.Profile.Inventory;
        var ctrl = grid._itemController?.TryCast<InventoryController>();
        if (inv == null
            || ctrl == null
            || ctrl.Locked
            || ctrl.Inventory?.Pointer != inv.Pointer
            || !Owned(inv, item)
            || !Owned(inv, itemB)
            || !ctrl.TryFindItem(item.Id, out var itemAi)
            || itemAi?.Pointer != item.Pointer
            || !ctrl.TryFindItem(itemB.Id, out var itemBi)
            || itemBi?.Pointer != itemB.Pointer)
            return false;
        if (screen == null || !screen.isActiveAndEnabled)
            screen = grid.GetComponentInParent<InventoryScreen>() ?? UnityEngine.Object.FindFirstObjectByType<InventoryScreen>();
        var panel = screen != null && screen.isActiveAndEnabled ? screen._itemsPanel : null;
        return panel != null
            && !screen._isInventoryBlocked
            && panel.isActiveAndEnabled
            && !panel._wasClosed
            && panel._currentTab == ItemsPanel.EItemsTab.Gear
            && panel._inventoryController?.Pointer == ctrl.Pointer
            && panel._inventory?.Pointer == inv.Pointer;
    }

    sealed class PourColour : ModulePatch
    {
        protected override System.Reflection.MethodBase GetTargetMethod()
            => AccessTools.DeclaredMethod(typeof(GridView), nameof(GridView.GetHighlightColor));
        [PatchPostfix]
        static void Postfix(GridView __instance, DragItemContext __0, ItemContext __2, ref Color __result)
        {
            try
            {
                if (!Pair(__instance, __0, __2, out _, out _, out _))
                    return;
                __2.InventoryError = null;
                __result = GridView.ValidMoveColor;
            }
            catch
            {
            }
        }
    }

    sealed class PourDrop : ModulePatch
    {
        protected override System.Reflection.MethodBase GetTargetMethod()
            => AccessTools.DeclaredMethod(typeof(ItemView), nameof(ItemView.ProcessItem));
        [PatchPrefix]
        static bool Prefix(ItemView __instance, DragItemContext __0, PointerEventData __1)
        {
            bool consumed = false;
            try
            {
                if (backend == IntPtr.Zero
                    || __1 == null
                    || __1.button != PointerEventData.InputButton.Left
                    || !Application.isFocused
                    || !Input.GetMouseButtonUp(0)
                    || __1.pointerEnter == null
                    || !__instance.isActiveAndEnabled
                    || __1.pointerCurrentRaycast.gameObject == null
                    || __0?.Item == null
                    || !templates.Contains(__0.Item.TemplateId.ToString()))
                    return true;
                var over = __1.pointerEnter.GetComponentInParent<ItemView>();
                var grid = __1.pointerEnter.GetComponentInParent<GridView>();
                if (over == null
                    || !over.isActiveAndEnabled
                    || grid == null
                    || !over.transform.IsChildOf(grid.transform)
                    || __1.pointerCurrentRaycast.gameObject.GetComponentInParent<ItemView>() != over
                    || __instance.ItemContext?.Item?.Pointer != __0.Item.Pointer
                    || !Pair(grid, __0, over.ItemContext, out var session, out var a, out var b))
                    return true;
                var id = Guid.NewGuid().ToString("N");
                var data = Newtonsoft.Json.Linq.JObject.Parse(JsonSerializer.Serialize(new
                {
                    Action = "XicarusSpoolPour",
                    requestId = id,
                    sourceId = __0.Item.Id,
                    targetId = over.ItemContext.Item.Id,
                    sourceAmount = a,
                    targetAmount = b
                }));
                consumed = true;
                __0.DragCancelled();
                if (lastDrop == Time.frameCount)
                    return false;
                lastDrop = Time.frameCount;
                pending = id;
                expires = Time.realtimeSinceStartupAsDouble + 30;
                Callback reply = (Action<IResult>)(_ =>
                {
                    if (pending == id)
                        pending = null;
                });
                session.SendOperationQueued(data, reply);
                _ = session.FlushOperationQueue();
                return false;
            }
            catch
            {
                return !consumed;
            }
        }
    }
}
