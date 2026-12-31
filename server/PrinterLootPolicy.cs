using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Spt.Config;
using SPTarkov.Server.Core.Services.Items;

namespace SpreadTheSignal;

// Before templates are registered and before the first cached PMC pool is built.
// The blacklist affects random generators, never the template, recipe or saved item.
[Injectable(TypePriority = OnLoadOrder.Preload - 1)]
public sealed class PrinterLootPolicy(PmcConfig pmc, ItemFilterService items) : IOnLoad
{
    static readonly MongoId[] General = [new("66b7a6ec1459d20d1be09d79"), // Printer batch only
 new("d47f7afb9ce669ffa2f3fdb0"), // Printer batch only
 new("e7d104f6b317706793b6d9e2"), // Printer batch only
 new("8cf3e5e4e71df2d5912903c4"), // Printer batch only
 new("656569482180abd68f33f710"), // Build plate print job
 ];

    // Keep station equipment and design drives out of random PMC inventory.
    static readonly MongoId[] PmcOnly = [new("0b9f2088c68a43629993c47e"), // Creality Space Pi filament dryer
 new("1c93f72d0d0b4f1cb08ac9b0"), // Hardened printer hotend
 new("500dc7c79501360a270d672c"), // Bambu Lab P1S 3D printer
 new("8a103877de90fe79915c7fec"), // Bambu Lab AMS
 new("1b924c54b82adf3fc9443991"), // FGC-9 MkII design files
 new("208c76149816bf15a0ffc64b"), // SL-308 V3.9 design files
 new("2b2e0cc064720c6c461b3bb2"), // Grozn't design files
 new("32c12f61369716e9479438e2"), // Typewriter foregrip design files
 new("51e7d2d2d209956f6f829731"), // Super Safety design files
 new("5e72b768ce81642ba274419f"), // Plastikov V4 design files
 new("9ca0626fd2a90df980f55c45"), // LSW handguard design files
 new("a43a6f75ee30a025029d98f4"), // FTN.6 suppressor design files
 new("a4a88a2a113b597da7df5d01"), // SL-15 V4.8 design files
 new("c2ab0dd89ba022b09fac3edc"), // Folding PDW foregrip design files
 new("c3800822d7a40a762709fbaa"), // PVS Nachtmahr design files
 new("c44207c30cfa5ebdfd47ea35"), // Beer Brat angled grip design files
 new("d3dc9ea80e43cb3407040013"), // Orca V5.3 design files
 new("e45d5369f8b5c878d166b9f7"), // 3DSS Printorez design files
 new("e95007766c464c1d5b716957"), // FOSS Dot design files
 new("ed727e3ed859799f0988513b"), // Nylaug design files
 new("eef90c96e4adc2dcca61b406"), // AR-VAL design files
 new("f7d76c325b03347b57187005"), // Picatinny grip adapter design files
 new("fb809fbfd1ad99d6ca3e216d"), // STNKR handguard design files
 new("3a9eebc9a6d2f8c4b9e2a798"), // Hitchhiker design files
 new("44696d577a6b75093f9dfe62"), // Guinea Pig XL design files
 new("9267232469cfe2390b335d71"), // Not-A-Glock design files
 ];

    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        // PMCLootGenerator reads the configuration set directly. Other generators
        // call IsItemBlacklisted, which reads an independent snapshot of that set.
        items.GetBlacklistedItems().UnionWith(General);
        items.AddItemToBlacklistCache(General);
        var list = pmc.GlobalLootBlacklist ??= [];
        foreach (var id in PmcOnly.Concat(General))
            if (!list.Contains(id))
                list.Add(id);
        return Task.CompletedTask;
    }
}
