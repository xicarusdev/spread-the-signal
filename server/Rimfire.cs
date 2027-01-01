using System.Reflection;
using Path = System.IO.Path;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Helpers.Items;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Spt.Tables;

namespace SpreadTheSignal;

// Register our ammunition before the items which consume it. Box templates
// reference the rounds, and must exist before trader assortments and quests.
[Injectable(TypePriority = OnLoadOrder.Preload + 3)]
public sealed class Rimfire(WTTServerCommonLib.WTTServerCommonLib wttCommon, TemplateTable templates, ItemHelper items) : IOnLoad
{
    public async Task OnLoadAsync(CancellationToken cancellationToken)
    {
        var assembly = Assembly.GetExecutingAssembly();
        await wttCommon.CustomItemServiceExtended.CreateCustomItems(assembly, Path.Combine("db", "CustomAmmo22"));
        await wttCommon.CustomItemServiceExtended.CreateCustomItems(assembly, Path.Combine("db", "CustomItems22"));
        await wttCommon.CustomItemServiceExtended.CreateCustomItems(assembly, Path.Combine("db", "CustomBoxes"));
        PrintedBox.Bind(items, templates);
        await wttCommon.CustomAssortSchemeService.CreateCustomAssortSchemes(assembly, Path.Combine("db", "CustomAssortSchemes22"));
        await wttCommon.CustomHideoutRecipeService.CreateHideoutRecipes(assembly, Path.Combine("db", "CustomHideoutRecipes22"));
        await wttCommon.CustomQuestService.CreateCustomQuests(assembly, Path.Combine("db", "CustomQuests22"));
    }
}

internal static class PrintedBox
{
    static ItemHelper? items;
    static TemplateTable? table;
    internal static bool IsRecipe(string? recipe) => recipe is "b2da1d37da8ae87d266ba54e" or "2e9dbce4f0b8c6da79a5f2b3";

    internal static void Bind(ItemHelper helper, TemplateTable templates)
    {
        items = helper;
        table = templates;
    }

    internal static void Fill(string recipe, List<Item> group)
    {
        var(boxId, contentId) = recipe switch
        {
            "b2da1d37da8ae87d266ba54e" => ("e7d104f6b317706793b6d9e2", "66b7a6ec1459d20d1be09d79"),
            "2e9dbce4f0b8c6da79a5f2b3" => ("8cf3e5e4e71df2d5912903c4", "d47f7afb9ce669ffa2f3fdb0"),
            _ => throw new InvalidOperationException("Unrecognized box recipe")};
        if (items == null || table == null)
            throw new InvalidOperationException("Printer services are not available");
        FillGroup(items, table, group, boxId, contentId);
    }

    internal static void FillGroup(ItemHelper items, TemplateTable table, List<Item> group, string boxId, string contentId)
    {
        if (group.Count != 1
            || group[0].Template.ToString() != boxId
            || !table.Items.TryGetValue(group[0].Template, out var box)
            || !table.Items.TryGetValue(new MongoId(contentId), out var round)
            || round.Properties?.StackMaxSize is not > 0)
            throw new InvalidOperationException("Printer box or contents unavailable");
        var slot = box.Properties?.StackSlots?.SingleOrDefault();
        var filter = slot?.Properties?.Filters?.SingleOrDefault()?.Filter;
        double count = slot?.MaxCount ?? 0;
        if (count is < 1 or > 1000 || !double.IsInteger(count) || filter?.Count != 1 || !filter.Contains(new MongoId(contentId)))
            throw new InvalidOperationException("Incorrect printer box contents");
        items.AddCartridgesToAmmoBox(group, box);
        var children = group.Skip(1).ToList();
        if (children.Any(i => i.ParentId != group[0].Id.ToString()
            || i.SlotId != "cartridges"
            || i.Template.ToString() != contentId
            || i.Upd?.StackObjectsCount is not > 0)
            || children.Sum(i => i.Upd!.StackObjectsCount) != count)
            throw new InvalidOperationException("Incorrect printer box quantity");
    }
}

// SPT purchases clone an offer and its child rows. Unlike mail delivery,
// buying an empty root does not fill its StackSlots automatically.
[Injectable(TypePriority = OnLoadOrder.TraderCallbacks - 1)]
public sealed class BoxOffers(TradersTable traders, TemplateTable templates, ItemHelper items) : IOnLoad
{
    static readonly (string Merchant, string Offer, string Box, string Round)[] Packs =
    [
        ("58330581ace78e27b8b10cee", "0346c809551759148e43c838", "7deee0d4ae571af4ac9cfd34", "ad683cd5bdf05f1eb56f903a"),
        ("58330581ace78e27b8b10cee", "44c37135d1855d2bb8b93002", "3d63b6d8d9ff4a476f7e3fa5", "94e45430a43c744d30fe0b7d"),
        ("58330581ace78e27b8b10cee", "07d2ddbd56c9517fbd81cb9c", "d3251a5c1a931fef1a5cce92", "da1ba2052e34e70c859b659b"),
        ("58330581ace78e27b8b10cee", "b1e4ec95bf2a57dcacf5a231", "ad55f5bfe98de5863db604b7", "ef369e2679b0971204209033"),
        ("58330581ace78e27b8b10cee", "93f7512dbf1a57178e06a59b", "24b29fa080b4eb3deaf4869c", "c2a2a3053cf291278ddf6d73"),
        ("5935c25fb3acc3127c3d8cd9", "b581a947eaa55c3f89e9aa3f", "7d04900afc27b748a0c67c39", "3d95fa3a55248ec034fae38c"),
        ("5a7c2eca46aef81a7ca2145d", "1dacb53410575089b4d180f0", "31049f635e2b7fa55a459328", "2b1a0e90cbab5a1196b74751"),
    ];

    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        foreach (var(merchant, offer, box, round)in Packs)
        {
            if (!traders.TryGetValue(new MongoId(merchant), out var trader) || trader.Assort?.Items is not { } rows)
                continue;
            var root = rows.FirstOrDefault(x => x.Id.ToString() == offer
                && x.Template.ToString() == box
                && x.ParentId == "hideout");
            if (root == null || rows.Any(x => x.ParentId == offer))
                continue;
            var group = new List<Item>
            {
                root
            };
            PrintedBox.FillGroup(items, templates, group, box, round);
            rows.AddRange(group.Skip(1));
        }

        return Task.CompletedTask;
    }
}

// Accept the subset registered in the current game. Never append absent IDs,
// require a particular mod, change defaults, or expand unrelated weapon filters.
[Injectable(TypePriority = int.MaxValue - 84)]
public sealed class RimfireCompatibility(TemplateTable templates) : IOnLoad
{
    static readonly MongoId Ammo = new("5485a8684bdc2da71d8b4567");
    static readonly MongoId Standard = new("ad683cd5bdf05f1eb56f903a");
    static readonly MongoId CzechStandard = new("6b4c5a000000000000002526");
    static readonly string[] AdditionalRounds =
    [
        "2b6a06054693ed3fa9c47542",
        "42fb193ffb1315101b1d0441",
        "694c796b42ae52a1a940f8ba",
        "694ef9c8bc499b141d40f8d7",
        "694efa39da82e820e540f8da",
        "69504d179eec4a16c140f8df",
        "b972903f30708cd41c8265ba",
        "e8e8cdc108d343708aa07b2d",
        "6b4c5a000000000000002526", // Czech Guns, S&B Club
        "6b4c5a000000000000002527", // S&B HV
        "6b4c5a000000000000002528", // S&B HV HP
        "6b4c5a000000000000002529", // S&B Subsonic
        "6b4c5a00000000000000252a", // CCI Stinger
    ];

    // The CZ 457 rifles and magazines of Czech Guns take our rounds as well.
    static readonly string[] CzechItems =
    [
        "6b4c5a000000000000002510",
        "6b4c5a000000000000002610",
        "6b4c5a000000000000002710",
        "6b4c5a000000000000002810",
        "6b4c5a000000000000002523",
        "6b4c5a000000000000002524",
    ];
    static readonly string[] OurRounds =
    [
        "ad683cd5bdf05f1eb56f903a",
        "94e45430a43c744d30fe0b7d",
        "da1ba2052e34e70c859b659b",
        "ef369e2679b0971204209033",
        "c2a2a3053cf291278ddf6d73",
        "3d95fa3a55248ec034fae38c",
    ];
    static readonly string[] OurItems =
    [
        "354216558a29d4d275914045",
        "3f16949b3b0e6280d502ea74",
        "4429e2399ac263ccc9a5b399",
        "4c768f36631b610b655be495",
        "4fe065c3f69c3330cce6930b",
        "673a8ddcde6710b14709ea84",
        "bae377bf256136ea9f10471c",
        "c155b2b6cba92bb314cfdbc7",
        "dffc9a1acbc39fca8b1743a4",
        "ef2d9d6f4ea728f9b504f65e",
    ];

    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        Accept(OurItems, AdditionalRounds, Standard);
        Accept(CzechItems, OurRounds, CzechStandard);
        return Task.CompletedTask;
    }

    // adds the rounds the game knows to the chambers and magazines that already take the usual one
    void Accept(string[] targets, string[] rounds, MongoId usual)
    {
        var extra = rounds.Select(id => new MongoId(id)).Where(id => templates.Items.TryGetValue(id, out var item)
            && item.Parent == Ammo
            && item.Properties?.Caliber == "Caliber22LR").ToArray();
        if (extra.Length == 0)
            return;

        foreach (var id in targets)
        {
            if (!templates.Items.TryGetValue(new MongoId(id), out var item) || item.Properties == null)
                continue;
            foreach (var slot in (item.Properties.Chambers ?? []).Concat(item.Properties.Cartridges ?? []))
                foreach (var slotFilter in slot.Properties?.Filters ?? [])
                    if (slotFilter.Filter?.Contains(usual) == true)
                        slotFilter.Filter.UnionWith(extra);
        }
    }
}
