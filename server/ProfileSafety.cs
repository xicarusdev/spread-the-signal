// Profile checks run at the game boundary and inside the printer's own routes.
// The disabled state is attached to the live profile object only. It never
// becomes part of a save and it cannot follow another character into a session.
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Eft.ItemEvent;
using SPTarkov.Server.Core.Models.Eft.Hideout;
using SPTarkov.Server.Core.Models.Eft.Profile;
using SPTarkov.Server.Core.Models.Enums;

namespace SpreadTheSignal;

public static partial class Printer
{
    sealed class Health
    {
        internal readonly HashSet<string> Reported = new();
        internal volatile bool Paused;
        internal volatile bool WaitingForBackup;
    }

    static readonly ConditionalWeakTable<object, Health> Sessions = new();
    static readonly object NoOwner = new();
    sealed class PausedPrinter() : Exception("Printer is paused. Check the server log and a profile backup.");
    internal static bool Paused(SptProfile? p) => p != null && Sessions.TryGetValue(p, out var health) && health.Paused;

    // A bad log sink must never take down a standard game request either.
    internal static void WarnOnce(object? owner, string part, string reason)
    {
        try
        {
            var health = Sessions.GetOrCreateValue(owner ?? NoOwner);
            lock (health.Reported)
                if (!health.Reported.Add(part))
                    return;
            Log?.LogWarning(
                "Spread the Signal paused {Part}. {Reason} Check the server log and a profile backup before retrying.",
                part,
                reason);
        }
        catch (Exception)
        {
        }
    }

    static void Pause(SptProfile? full, Exception problem)
    {
        if (full != null)
        {
            // Temporary I/O failure must block native slot repair, but a later successful
            // verified backup in this session must still be able to migrate the profile.
            void Hold(object key)
            {
                var status = Sessions.GetOrCreateValue(key);
                if (problem is BackupUnavailable)
                    status.WaitingForBackup = true;
                else
                    status.Paused = true;
            }

            Hold(full);
            if (full.CharacterData?.PmcData is { } pmc)
                Hold(pmc);
        }

        var reason = problem switch
        {
            BackupUnavailable => "The printer backup could not be verified. Check backup folder access.",
            SlotCheck slotCheck => slotCheck.Message,
            InvalidOperationException => "Unrecognized printer area or saved state. Original data retained.",
            _ => "Printer data could not be prepared. Original data retained."
        };
        WarnOnce(full, "the printer for this session", reason);
    }

    static bool PendingBackup(object owner) => Sessions.TryGetValue(owner, out var status) && status.WaitingForBackup;
    static void BackupReady(SptProfile full, PmcData pmc)
    {
        if (Sessions.TryGetValue(full, out var first))
            first.WaitingForBackup = false;
        if (Sessions.TryGetValue(pmc, out var second))
            second.WaitingForBackup = false;
    }

    // SPT's normal slot repair also runs after our GameStart prefix. It would
    // shrink a quarantined printer even if our own validation made no writes.
    public static bool AllowSlotUpdate(PmcData pmcData, BotHideoutArea area)
    {
        return area == null
            || (int)area.Type != PrinterArea.Number
            || pmcData == null
            || !Sessions.TryGetValue(pmcData, out var health)
            || !(health.Paused || health.WaitingForBackup);
    }

    // Keep a denial local even when another plugin has reset the event holder.
    internal static ItemEventRouterResponse Reject(MongoId session, string reason, ItemEventRouterResponse? output = null)
    {
        if (output == null && !session.IsEmpty)
        {
            try
            {
                output = PrinterPatch.Output?.GetOutput(session);
            }
            catch (Exception)
            {
            }
        }

        output ??= new ItemEventRouterResponse();
        (output.Warnings ??= []).Add(new Warning { Code = BackendErrorCodes.ItemsMissingFromStash, ErrorMessage = reason });
        return output;
    }

    // The stock loader replaces an occupied slot, and processes the rows one
    // at a time. Validate the entire request before any inventory item moves.
    internal static bool CanLoad(SptProfile full, PmcData pmc, HideoutPutItemInRequestData request)
    {
        if (request.Items is not { Count: >= 1 and <= 4 } entries
            || Area(pmc)?.Slots is not { Count: > 0 } slots
            || pmc.Inventory?.Items is not { } items)
            return false;
        var state = StateOf(full);
        if (ReservationsUnknown(state) || Held(state, nameof(PrinterState.DryBox)))
            return false;
        var blocked = PourBlocks(pmc, state).ToHashSet();
        var stock = Look(pmc, state, pinned: true); // picked by hand, and the game offers pinned spools
        var ids = new HashSet<MongoId>();
        foreach (var(key, row)in entries)
        {
            if (key.Length != 1
                || key[0] < '0'
                || key[0] > '3'
                || key[0] - '0' >= slots.Count
                || slots[key[0] - '0'].Items is { Count: > 0 }
                || row == null
                || row.Id.IsEmpty
                || row.Count is not (null or 1)
                || !ids.Add(row.Id)
                || blocked.Contains(row.Id.ToString()))
                return false;
            var item = stock.Spools.SingleOrDefault(s => s.Item?.Id == row.Id)?.Item;
            if (item == null
                || item.Upd?.UnlimitedCount == true
                || items.Any(i => i?.ParentId == row.Id.ToString())
                || !SpoolValid(new HideoutItem { Id = item.Id, Template = item.Template, Upd = item.Upd }))
                return false;
        }

        return true;
    }

    internal static bool TryPrepare(SptProfile full)
    {
        if (full == null || Paused(full))
            return false;
        try
        {
            StateOf(full);
            return true;
        }
        catch (Exception error)
        {
            Pause(full, error);
            return false;
        }
    }

    // A valid reservation belongs to exactly one slot. A spent spool can be
    // empty, and a fresh spool may have no explicit resource value.
    internal sealed class SlotCheck(string message) : InvalidOperationException(message);
    static bool SpoolValid(HideoutItem? item)
    {
        if (item == null || item.Id.IsEmpty || !PrinterPatch.IsFilament(item.Template.ToString()))
            return false;
        if (item.Upd?.StackObjectsCount is { } count && count != 1)
            return false;
        return item.Upd?.Resource?.Value is not { } amount || (double.IsFinite(amount) && amount >= 0 && amount <= Full);
    }

    // Build in memory first. Do not touch the original slots on any rejection.
    // Native startup has no transaction for a safe return to a possibly full
    // stash. Keep any displaced spool exactly where the save put it.
    internal static List<HideoutSlot> CheckedSlots(PmcData pmc, BotHideoutArea area, int level)
    {
        int count = level >= 2 ? 4 : level >= 1 ? 1 : 0;
        var before = area.Slots;
        var seen = new HashSet<int>();
        var filled = new HashSet<MongoId>();
        var selected = new HideoutSlot? [count];
        bool changed = before == null || before.Count != count;
        foreach (var slot in before ?? new())
        {
            if (slot?.LocationIndex is not int i || i < 0 || !seen.Add(i))
                throw new SlotCheck("Missing, invalid or duplicate printer slot index. Slots were left in place.");
            if (i >= count)
            {
                if (slot.Items is { Count: > 0 })
                    throw new SlotCheck("A loaded spool belongs to a higher printer level. Restore that level before unloading the spool.");
                continue;
            }

            if (slot.Items is { Count: > 0 } list && (list.Count != 1 || !SpoolValid(list[0]) || !filled.Add(list[0].Id)))
                throw new SlotCheck("Unrecognized or repeated loaded spool. Slots were left in place.");
            selected[i] = slot;
            if (!changed && !ReferenceEquals(before![i], slot))
                changed = true;
        }

        if (filled.Count > 0 && pmc.Inventory?.Items?.Any(x => x != null && filled.Contains(x.Id)) == true)
            throw new SlotCheck("The same spool appears in inventory and in a printer slot. Both entries were retained.");
        if (!changed)
            return before!;
        var result = new List<HideoutSlot>(count);
        for (int i = 0; i < count; ++i)
            result.Add(selected[i] ?? new HideoutSlot { LocationIndex = i });
        return result;
    }
}
