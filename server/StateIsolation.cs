// Quarantined records retain their original JSON when an unrelated change
// saves the profile. They are excluded from stock, scheduling and delivery.
using System.Text.Json;
using System.Text.Json.Serialization;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Eft.Profile;

namespace SpreadTheSignal;

[JsonConverter(typeof(RetainedWriter))]
internal sealed record RetainedState : PrinterState
{
    internal RetainedState(PrinterState source) : base(source)
    {
    }

    internal readonly Dictionary<string, JsonElement> Fields = new();
    internal readonly SortedDictionary<int, JsonElement> Rows = new();
    internal readonly HashSet<string> HeldIds = new(StringComparer.Ordinal);
    internal bool UnsafeReservations;
}

internal sealed class RetainedWriter : JsonConverter<RetainedState>
{
    public override RetainedState Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        => throw new NotSupportedException("Read the original printer state through the profile loader.");

    public override void Write(Utf8JsonWriter writer, RetainedState state, JsonSerializerOptions options)
    {
        var current = JsonSerializer.SerializeToElement<PrinterState>(state, options);
        writer.WriteStartObject();
        foreach (var field in current.EnumerateObject())
        {
            if (state.Fields.ContainsKey(field.Name))
                continue;
            if (field.Name != nameof(PrinterState.Jobs) || state.Rows.Count == 0)
            {
                field.WriteTo(writer);
                continue;
            }

            // Records with no valid item tree are preserved even if every
            // healthy finished print was taken out of the list meanwhile.
            writer.WriteStartArray(field.Name);
            int index = 0;
            foreach (var job in field.Value.EnumerateArray())
            {
                while (state.Rows.TryGetValue(index, out var held))
                {
                    held.WriteTo(writer);
                    ++index;
                }

                job.WriteTo(writer);
                ++index;
            }

            foreach (var row in state.Rows)
                if (row.Key >= index)
                    row.Value.WriteTo(writer);
            writer.WriteEndArray();
        }

        foreach (var entry in state.Fields)
        {
            writer.WritePropertyName(entry.Key);
            entry.Value.WriteTo(writer);
        }

        writer.WriteEndObject();
    }
}

public static partial class Printer
{
    static bool Held(PrinterState? st, string member) => st is RetainedState safe && safe.Fields.ContainsKey(member);
    static bool ReservationsUnknown(PrinterState? st) => st is RetainedState safe && safe.UnsafeReservations;
    static readonly HashSet<string> CheckedSections = new(StringComparer.Ordinal)
    {
        nameof(PrinterState.Jobs),
        nameof(PrinterState.DryBox),
        nameof(PrinterState.Lost),
        nameof(PrinterState.Recent)
    };

    // Top-level area identity and version checks still apply. Only separable
    // pieces of a recognized current-format state may be held aside.
    static PrinterState ReadSections(SptProfile full, PmcData pmc, object? saved)
    {
        if (saved is PrinterState cached && cached.Reviewed)
            return cached;
        var fields = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        var typed = saved as PrinterState;
        if (typed == null)
        {
            if (saved is not JsonElement { ValueKind: JsonValueKind.Object } element)
                throw new InvalidOperationException("Unreadable printer state.");
            var remainder = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var member in element.EnumerateObject())
            {
                if (!names.Add(member.Name)
                    || CheckedSections.Any(s => !s.Equals(member.Name, StringComparison.Ordinal)
                        && s.Equals(member.Name, StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidOperationException("Ambiguous printer state fields.");
                (CheckedSections.Contains(member.Name) ? fields : remainder).Add(member.Name, member.Value);
            }

            typed = Json.Deserialize<PrinterState>(JsonSerializer.Serialize(remainder))
                ?? throw new InvalidOperationException("Unknown printer state.");
        }

        var snapshot = new RetainedState(typed);
        var jobs = new List<PrintJob>();
        var rawJobs = new List<JsonElement>();
        var inventory = pmc.Inventory?.Items ?? [];
        var occupied = new HashSet<MongoId>(inventory.Where(x => x != null).Select(x => x.Id));
        foreach (var slot in pmc.Hideout?.Areas?.Where(a => a != null && (int)a.Type == PrinterArea.Number).SelectMany(a => a.Slots
            ?? [])
            ?? [])
            foreach (var roll in slot?.Items ?? [])
                if (roll != null)
                    occupied.Add(roll.Id);

        JsonElement Keep<T>(T value)
            => JsonSerializer.SerializeToElement(value, SPTarkov.Server.Core.Utils.JsonUtil.JsonSerializerOptionsNoIndent);
        void Isolate<T>(string field, T original, Func<T, bool> valid, Action<T> assign)
        {
            bool raw = fields.TryGetValue(field, out var value);
            try
            {
                var parsed = raw ? Json.Deserialize<T>(value.GetRawText())! : original;
                if (valid(parsed))
                {
                    assign(parsed);
                    return;
                }
            }
            catch (Exception)
            {
            }

            snapshot.Fields.Add(field, raw ? value.Clone() : Keep(original));
            WarnOnce(full, field, "This entry is unreadable and was kept as saved.");
        }

        bool ValidBox(HideoutSlot? box)
        {
            if (box == null)
                return true;
            if (box.LocationIndex != 0 || box.Items?.Count > 1)
                return false;
            if (box.Items is not { Count: 1 } rows)
                return true;
            var roll = rows[0];
            return SpoolValid(roll) && !occupied.Contains(roll.Id);
        }

        snapshot.DryBox = null;
        snapshot.Lost = null;
        snapshot.Recent = [];
        Isolate(nameof(PrinterState.DryBox), typed.DryBox, ValidBox, v => snapshot.DryBox = v);
        Isolate(nameof(PrinterState.Lost), typed.Lost, v => v == null || ValidOrder(v), v => snapshot.Lost = v);
        Isolate(nameof(PrinterState.Recent), typed.Recent, v => v != null && v.All(ValidOrder), v => snapshot.Recent = v);
        if (snapshot.DryBox?.Items?.FirstOrDefault()is { } held)
            occupied.Add(held.Id);
        if (Held(snapshot, nameof(PrinterState.DryBox)))
            ReserveIds(snapshot, snapshot.Fields[nameof(PrinterState.DryBox)]);

        bool fromDisk = fields.TryGetValue(nameof(PrinterState.Jobs), out var queue);
        if (fromDisk ? queue.ValueKind != JsonValueKind.Array : typed.Jobs == null)
        {
            snapshot.Fields.Add(nameof(PrinterState.Jobs), fromDisk ? queue.Clone() : Keep(typed.Jobs));
            snapshot.UnsafeReservations = true;
            WarnOnce(full, "the print queue", "Unreadable orders were retained.");
        }
        else if (fromDisk)
        {
            foreach (var entry in queue.EnumerateArray())
            {
                rawJobs.Add(entry);
                PrintJob? job = null;
                try
                {
                    if (entry.ValueKind == JsonValueKind.Object)
                        job = Json.Deserialize<PrintJob>(entry.GetRawText());
                }
                catch (Exception)
                {
                }

                jobs.Add(job!);
            }
        }
        else
            jobs.AddRange(typed.Jobs!);

        // Duplicates implicate both jobs. Never award the first one simply
        // because it happened to appear earlier in the save.
        var orderIds = new HashSet<string>(StringComparer.Ordinal);
        var repeatedOrders = new HashSet<string>(StringComparer.Ordinal);
        var outputs = new HashSet<MongoId>();
        var conflicts = new HashSet<MongoId>();
        foreach (var job in jobs)
        {
            if (job?.Order?.Id is string id && !orderIds.Add(id))
                repeatedOrders.Add(id);
            foreach (var group in job?.Output ?? [])
                foreach (var item in group ?? [])
                    if (item != null && !outputs.Add(item.Id))
                        conflicts.Add(item.Id);
        }

        var accepted = new List<PrintJob>();
        for (int i = 0; i < jobs.Count; ++i)
        {
            var job = jobs[i];
            if (job != null
                && job.Order != null
                && !repeatedOrders.Contains(job.Order.Id)
                && ValidJob(job, occupied, conflicts, snapshot))
            {
                accepted.Add(job);
                continue;
            }

            var raw = fromDisk ? rawJobs[i].Clone() : Keep(job);
            snapshot.Rows.Add(i, raw);
            ReserveIds(snapshot, raw);
            if (job == null || !double.IsFinite(job.Left) || job.Left != 0 || job.Order == null)
                snapshot.UnsafeReservations = true;
            WarnOnce(full, "damaged print jobs", "They were kept in the save and excluded from delivery.");
        }

        if (snapshot.Fields.Count == 0 && snapshot.Rows.Count == 0)
        {
            if (fromDisk)
                typed.Jobs = accepted;
            typed.DryBox = snapshot.DryBox;
            typed.Lost = snapshot.Lost;
            typed.Recent = snapshot.Recent;
            return typed;
        }

        if (typed.LadderVersion != 1)
            throw new InvalidOperationException("Legacy printer data needs review before migration.");
        snapshot.Jobs = accepted;
        return snapshot;
    }

    static void ReserveIds(RetainedState held, JsonElement token)
    {
        switch (token.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var pair in token.EnumerateObject())
                    ReserveIds(held, pair.Value);
                break;
            case JsonValueKind.Array:
                foreach (var entry in token.EnumerateArray())
                    ReserveIds(held, entry);
                break;
            case JsonValueKind.String:
                if (token.GetString()is { Length: 24 } id)
                    held.HeldIds.Add(id);
                break;
        }
    }

    static bool ValidOrder(PrintOrder? order)
    {
        if (order == null
            || string.IsNullOrWhiteSpace(order.Id)
            || order.Name == null
            || order.Picture == null
            || order.Colour == null
            || order.Count < 1
            || order.Builds == null
            || order.Plates == null
            || order.Kind is not ("Print" or "Plate" or "Recycle" or "Return"))
            return false;
        if (order.Kind is "Print" or "Plate" && order.Builds.Count == 0)
            return false;
        foreach (var build in order.Builds)
        {
            if (build is not { Count: > 0 })
                return false;
            for (int i = 0; i < build.Count; ++i)
            {
                var node = build[i];
                if (node == null
                    || string.IsNullOrEmpty(node.Tpl)
                    || node.Slot == null
                    || node.Parent < -1
                    || node.Parent >= build.Count
                    || node.Spools?.Any(string.IsNullOrEmpty) == true
                    || node.Look?.Any(string.IsNullOrEmpty) == true)
                    return false;
                int steps = 0;
                for (int n = i; n != -1;)
                {
                    if (n < 0 || n >= build.Count || ++steps > build.Count || build[n] == null)
                        return false;
                    n = build[n].Parent;
                }
            }
        }

        return true;
    }

    static bool ValidGroup(List<Item>? group)
    {
        if (group is not { Count: > 0 })
            return false;
        var parents = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var item in group)
            if (item == null
                || item.Id.IsEmpty
                || item.Template.IsEmpty
                || !Templates.Items.ContainsKey(item.Template)
                || !parents.TryAdd(item.Id.ToString(), item.ParentId))
                return false;
        var root = group[0].Id.ToString();
        if (parents[root] is string parent && parents.ContainsKey(parent))
            return false;
        foreach (var id in parents.Keys)
        {
            int remaining = parents.Count;
            for (string? name = id; name != root;)
            {
                if (--remaining < 0 || name == null || !parents.TryGetValue(name, out name))
                    return false;
            }
        }

        return true;
    }

    static bool ValidJob(PrintJob j, HashSet<MongoId> occupied, HashSet<MongoId> conflicts, RetainedState snapshot)
    {
        if (!ValidOrder(j.Order)
            || j.Printer is < 0 or > 2
            || j.Bed is < 0 or > 2
            || !double.IsFinite(j.Seconds)
            || j.Seconds < 0
            || !double.IsFinite(j.Left)
            || j.Left < 0
            || j.Left > j.Seconds
            || !double.IsFinite(j.Grams)
            || j.Grams < 0
            || !double.IsFinite(j.Base)
            || j.Base < 0
            || !double.IsFinite(j.Ended)
            || j.Output is not { Count: > 0 }
            || j.TakenItems == null
            || j.TakenSpools == null
            || j.Parts == null
            || j.Missing == null
            || j.Raid == null
            || j.Own == null
            || j.Paints == null)
            return false;
        if (j.Parts.Any(p => p == null || string.IsNullOrEmpty(p.Recipe) || p.Spools == null || p.Spools.Any(string.IsNullOrEmpty))
            || j.TakenSpools.Any(t => t == null
                || !PrinterPatch.IsFilament(t.Tpl)
                || !double.IsFinite(t.Grams)
                || t.Grams < 0
                || string.IsNullOrEmpty(t.From))
            || j.Paints.Values.Any(v => v == null || v.Any(string.IsNullOrEmpty))
            || j.Missing.Any(string.IsNullOrEmpty)
            || j.TakenItems.Any(g => !ValidGroup(g)))
            return false;
        foreach (var group in j.Output)
            if (!ValidGroup(group)
                || group.Any(i => occupied.Contains(i.Id)
                    || conflicts.Contains(i.Id)
                    || snapshot.HeldIds.Contains(i.Id.ToString())))
                return false;
        return true;
    }
}
