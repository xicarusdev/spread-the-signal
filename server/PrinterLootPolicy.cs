using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Spt.Config;
using SPTarkov.Server.Core.Services.Items;

namespace SpreadTheSignal;

[Injectable(TypePriority = OnLoadOrder.Preload - 1)]
public sealed class PrinterLootPolicy(PmcConfig pmc, ItemFilterService items) : IOnLoad
{
    static readonly MongoId[] General =
    [
        new("66b7a6ec1459d20d1be09d79"),
        new("d47f7afb9ce669ffa2f3fdb0"),
        new("e7d104f6b317706793b6d9e2"),
        new("8cf3e5e4e71df2d5912903c4"),
        new("656569482180abd68f33f710"),
    ];

    static readonly MongoId[] PmcOnly =
    [
        new("0b9f2088c68a43629993c47e"),
        new("1c93f72d0d0b4f1cb08ac9b0"),
        new("500dc7c79501360a270d672c"),
        new("8a103877de90fe79915c7fec"),
        new("1b924c54b82adf3fc9443991"),
        new("208c76149816bf15a0ffc64b"),
        new("2b2e0cc064720c6c461b3bb2"),
        new("32c12f61369716e9479438e2"),
        new("51e7d2d2d209956f6f829731"),
        new("5e72b768ce81642ba274419f"),
        new("9ca0626fd2a90df980f55c45"),
        new("a43a6f75ee30a025029d98f4"),
        new("a4a88a2a113b597da7df5d01"),
        new("c2ab0dd89ba022b09fac3edc"),
        new("c3800822d7a40a762709fbaa"),
        new("c44207c30cfa5ebdfd47ea35"),
        new("d3dc9ea80e43cb3407040013"),
        new("e45d5369f8b5c878d166b9f7"),
        new("e95007766c464c1d5b716957"),
        new("ed727e3ed859799f0988513b"),
        new("eef90c96e4adc2dcca61b406"),
        new("f7d76c325b03347b57187005"),
        new("fb809fbfd1ad99d6ca3e216d"),
        new("3a9eebc9a6d2f8c4b9e2a798"),
        new("44696d577a6b75093f9dfe62"),
        new("9267232469cfe2390b335d71"),
    ];

    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        items.GetBlacklistedItems().UnionWith(General);
        items.AddItemToBlacklistCache(General);
        var list = pmc.GlobalLootBlacklist ??= [];
        foreach (var id in PmcOnly.Concat(General))
            if (!list.Contains(id)) list.Add(id);
        return Task.CompletedTask;
    }
}
