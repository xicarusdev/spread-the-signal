// Printer jobs and generated recipe data for Spread the Signal.
//
// A job is ordered in one server call that checks everything, takes everything and starts it: filament from the printer's
// slots, then from the stash at any depth, part used spools first; other parts a print uses up (quickprint.HARDWARE); and, if
// the player lets it, loose factory parts the gun needs. Nothing is taken when anything is missing. What was taken is written
// down in the job: one that still waits can be cancelled and gives exactly that back, one that prints cannot.
// The things a job makes are fixed when it is ordered and lie in the job until they are in the stash, so a full stash, a crash
// or a restart loses nothing and makes nothing twice. Jobs live in the profile file itself (extension data "xicarusPrinter"),
// so they and the stash are always saved together.
//
// The game sends its orders as item events (PrinterEvents): their answers carry the stash changes the game applies.
using System.Reflection;
using System.Text.Json;
using HarmonyLib;
using Microsoft.Extensions.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.DI.Routing;
using SPTarkov.Server.Core.Extensions;
using SPTarkov.Server.Core.Helpers.Commerce;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Helpers.Traders;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Request;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Eft.Hideout;
using SPTarkov.Server.Core.Models.Eft.Inventory;
using SPTarkov.Server.Core.Models.Eft.ItemEvent;
using SPTarkov.Server.Core.Models.Eft.Match;
using SPTarkov.Server.Core.Models.Eft.Profile;
using SPTarkov.Server.Core.Models.Eft.Trade;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Enums.Hideout;
using SPTarkov.Server.Core.Models.Spt.Config;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Utils;

namespace SpreadTheSignal;

// ---------------------------------------------------------------- what the generator bakes in (quickprint.data)
// The names are the keys of the json in Printer.DataJson. They are short because every one of them is there hundreds of times.
public record ProductData
{
    public string t { get; set; } = ""; // item template
    public string r { get; set; } = ""; // its recipe
    public string f { get; set; } = ""; // the part, whatever its colour
    public string l { get; set; } = ""; // its colour's name
    public int k { get; set; } // paint regions (0: only the filaments of its recipe; 2: body and grip panels)
    public double q { get; set; } = 0.5; // how much of its filament the grip panels are
    public int e { get; set; } // prints in TPU as well
    public Dictionary<string, int> h { get; set; } = new(); // hardware one print uses up
}

public record NodeData
{
    public string? f { get; set; } // printed: its part
    public string? t { get; set; } // bought, or x: comes with the print
    public int p { get; set; } = -1; // index of the part it sits on, -1: none
    public string s { get; set; } = ""; // slot on that part
    public int x { get; set; } // 1: comes with the print, nobody pays for it
}

public record TileData
{
    public string id { get; set; } = "";
    public string n { get; set; } = ""; // name on the row
    public string g { get; set; } = ""; // group it is listed under
    public string k { get; set; } = ""; // kind of row, one part or a whole build
    public List<NodeData> nodes { get; set; } = new();
}

public record FilamentData
{
    public string c { get; set; } = ""; // its short color name
    public string t { get; set; } = ""; // item template of the spool
    public string n { get; set; } = ""; // name the player sees
    public string h { get; set; } = ""; // the color as rrggbb
    public int x { get; set; } // fiber filled, level 3
    public int b { get; set; } // prints wherever black does
    public int soft { get; set; } // TPU
}

// a named look: a filament for the body and one for the grip panels, p the same as paint (Plates.PaintsOf)
public record SchemeData
{
    public string n { get; set; } = ""; // name of the look
    public List<string> s { get; set; } = new(); // filament of the body, then of the grip panels
    public List<string> p { get; set; } = new();
}

public record PrintData
{
    public List<SchemeData> schemes { get; set; } = new();
    public List<ProductData> products { get; set; } = new();
    public List<TileData> tiles { get; set; } = new();
    public List<FilamentData> filaments { get; set; } = new();
    public Dictionary<string, List<string>> sources { get; set; } = new();
}

// ---------------------------------------------------------------- what a profile keeps
public record PrintNode
{
    public string Tpl { get; set; } = "";
    public string Slot { get; set; } = "";
    public int Parent { get; set; } = -1;
    public string? Recipe { get; set; } // printed; null: a factory part
    public List<string>? Spools { get; set; } // a filament per colour; null: whichever of its own the player has
    public bool Paint { get; set; } // another filament than the item's own: the game paints it
    public List<string>? Look { get; set; } // the paint, where a named look has a tone of its own ("<spool>#<rrggbb>"); null: the spools

    [System.Text.Json.Serialization.JsonIgnore]
    public List<string>? Painted => Paint ? Look ?? Spools : null;
    public bool Free { get; set; } // comes with the print
}

public record PrintOrder
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Picture { get; set; } = "";
    public string Kind { get; set; } = "Print"; // Print, Plate, Recycle; Return: a cancelled job's things on their way back
    public string Colour { get; set; } = ""; // the colour's name; empty: told from the filaments
    public int Count { get; set; } = 1;
    public List<List<PrintNode>> Builds { get; set; } = new();
    public List<int> Plates { get; set; } = new(); // custom plate: how many of the builds lie on each plate
}

public record JobPart
{
    public string Recipe { get; set; } = "";
    public List<string> Spools { get; set; } = new();
}

// filament a job took off one spool
public record TakenSpool
{
    public string Tpl { get; set; } = "";
    public string From { get; set; } = ""; // the spool's id: it gets the filament back if it is still there
    public double Grams { get; set; }
    public bool Raid { get; set; } // found in raid
    public bool Box { get; set; } // taken in the dry box
}

public record PrintJob
{
    public int Printer { get; set; } // occupied machine, 1-based; 0 for waiting or done
    public int Bed { get; set; } // the machine it is or was printed on: a finished print stays there until it is taken
    public double Ended { get; set; } // when it was finished (seconds)
    public bool Started { get; set; } // disallow refunds after a downgrade or restart
    public PrintOrder Order { get; set; } = new();
    public double Seconds { get; set; }
    public double Left { get; set; }
    public double Base { get; set; } // before skill and level: what the Crafting skill counts
    public double Grams { get; set; }
    public List<JobPart> Parts { get; set; } = new();
    public List<List<Item>> Output { get; set; } = new(); // what it hands over, each entry an item with what is on it
    public Dictionary<string, List<string>> Paints { get; set; } = new();
    public List<string> Own { get; set; } = new(); // items that were the player's and not found in raid
    public List<string> Raid { get; set; } = new(); // Return: the ones that were
    public List<TakenSpool> TakenSpools { get; set; } = new(); // everything the order took, for Cancel
    public List<List<Item>> TakenItems { get; set; } = new();
    public List<string> Missing { get; set; } = new(); // factory parts it goes without
}

public record PrinterState
{
    internal bool Reviewed; // only the running process has checked these records
    // Absent on old profiles. An already upgraded printer keeps both attachments.
    public int LadderVersion { get; set; }

    [System.Text.Json.Serialization.JsonExtensionData]
    public Dictionary<string, JsonElement>? Extra { get; set; }
    public int? Modules { get; set; }
    public int Adding { get; set; }
    public long FitAt { get; set; }
    public int? ActiveLimit { get; set; } // last observed working machine count, null on old saves
    public List<PrintJob> Jobs { get; set; } = new();
    public List<PrintOrder> Recent { get; set; } = new();
    public Dictionary<string, string> Colours { get; set; } = new(); // tile -> colour the player set
    public HashSet<string> Favourites { get; set; } = new();
    public List<string> Mixes { get; set; } = new(); // looks the player mixed: "mix:<body>+<grip>" (filament keys)
    public Dictionary<string, int> Printed { get; set; } = new();
    public bool UseStash { get; set; } = true;
    public PrintOrder? Lost { get; set; }
    public HideoutSlot? DryBox { get; set; } // the spool in the dry box, null on old saves
    public long Last { get; set; } // when the clock was last read (seconds)
    public double CraftSeconds { get; set; }
    public string LastName { get; set; } = "";
}

// ---------------------------------------------------------------- requests
public record PrinterEventRequest : BaseInteractionRequestData
{
    public string Do { get; set; } = ""; // print, again, lost, plates, recycle, cancel, move, deliver, buy, box, unbox
    public string Token { get; set; } = ""; // comes back in the state's answer, with what went wrong if anything
    public string Tile { get; set; } = "";
    public string Order { get; set; } = ""; // again: the recent job; cancel, move: the waiting job
    public int Count { get; set; } = 1;
    public string? Colour { get; set; } // print: this once in another colour than the tile's
    public int Index { get; set; } // move: its new place among the waiting jobs, 0 is next
    public string What { get; set; } = ""; // buy: all, or one item's template
    public string Stamp { get; set; } = ""; // buy: the stamp of the total the player saw
    public List<List<PlatePart>> Plates { get; set; } = new();
    public List<string> Items { get; set; } = new();
}

public record PrinterStateRequest : SPTarkov.Server.Core.Models.Utils.IRequestData
{
    public bool Full { get; set; } = true; // false: jobs only (the poll in the menu)
}

// what a print of this many would still need bought, and from whom. Tile "": every tile, this many of each
public record PrinterShopRequest : SPTarkov.Server.Core.Models.Utils.IRequestData
{
    public string Tile { get; set; } = "";
    public int Count { get; set; } = 1;
    public string? Colour { get; set; }
}

public record PrinterSetRequest : SPTarkov.Server.Core.Models.Utils.IRequestData
{
    public string Tile { get; set; } = "";
    public string? Colour { get; set; }
    public bool? Favourite { get; set; }
    public bool? UseStash { get; set; }
    public bool ForgetLost { get; set; }
    public string? ForgetMix { get; set; } // a look the player mixed: taken off the list
}

[Injectable]
public class PrinterEvents()
    : ItemEventRouter([new ItemRouteAction<PrinterEventRequest>(
        Printer.Event,
        (url, pmc, body, session, output, ct) => new ValueTask<ItemEventRouterResponse>(Printer.Act(session, pmc, body, output)))])
{
}

[Injectable(TypePriority = int.MaxValue - 84)]
public class PrinterSetup(
    HideoutTable hideout,
    TemplateTable templates,
    TradersTable traders,
    GlobalTable globals,
    HideoutConfig config,
    HideoutHelper helper,
    ProfileHelper profiles,
    InventoryHelper inventory,
    TradeHelper trade,
    TraderHelper traderHelper,
    TraderAssortHelper assorts,
    TraderConfig traderConfig,
    TimeUtil time,
    JsonUtil json,
    BackupConfig backup,
    ILogger<PrinterSetup> log) : IOnLoad
{
    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        Printer.Hideout = hideout;
        Printer.Templates = templates;
        Printer.Traders = traders;
        Printer.Globals = globals;
        Printer.Config = config;
        Printer.Helper = helper;
        Printer.Profiles = profiles;
        Printer.Inventory = inventory;
        Printer.Trade = trade;
        Printer.TraderInfo = traderHelper;
        Printer.Assorts = assorts;
        Printer.TraderConfig = traderConfig;
        Printer.Now = () => time.GetTimeStamp();
        Printer.Json = json;
        Printer.Log = log;
        Printer.BackupDir = backup.Directory;
        Printer.Load();
        var harmony = new Harmony("dev.xicarus.printer.jobs");
        PaintCarry.Patch(harmony);
        // the hideout's own clock moves the jobs on, before the generator's fuel is counted for the same stretch
        harmony.Patch(
            AccessTools.Method(typeof(HideoutHelper), nameof(HideoutHelper.UpdatePlayerHideout)),
            prefix: new HarmonyMethod(typeof(Printer), nameof(Printer.Tick)));
        // printed things that did not come back from a raid (Replace what I lost)
        var end = AccessTools.Method(typeof(SPTarkov.Server.Core.Services.InRaid.LocationLifecycleService), "HandlePostRaidPmc");
        if (end != null)
            harmony.Patch(
                end,
                prefix: new HarmonyMethod(typeof(Printer), nameof(Printer.BeforeRaidEnd)),
                postfix: new HarmonyMethod(typeof(Printer), nameof(Printer.AfterRaidEnd)));
        else
            log.LogWarning("xicarus: the raid end was not found, lost prints cannot be listed");
        return Task.CompletedTask;
    }
}

// The server gives items new ids in two places: a weapon build that is saved, and everything that comes by mail (insurance, flea
// returns). A part's paint is kept by its id, so it is written down for the new id too.
public static class PaintCarry
{
    internal static readonly object Gate = new();
    static Dictionary<MongoId, string>? owner; // painted item -> profile

    static Dictionary<MongoId, string> Owner()
    {
        if (owner != null)
            return owner;
        var read = new Dictionary<MongoId, string>();
        if (System.IO.Directory.Exists(Plates.FolderPath))
            foreach (var text in System.IO.Directory.GetFiles(Plates.FolderPath, "paint_*.json"))
            {
                var session = System.IO.Path.GetFileNameWithoutExtension(text)[6..];
                try
                {
                    foreach (var id in Plates.PaintsOf(session).Keys)
                        if (id.Length == 24)
                            read[new MongoId(id)] = session;
                }
                catch (Exception error)
                {
                    Printer.Log.LogWarning("xicarus: {F} could not be read: {E}", text, error.Message);
                }
            }

        return owner = read;
    }

    public static void Know(string session, IEnumerable<string> ids)
    {
        lock (Gate)
            foreach (var id in ids)
                if (id.Length == 24)
                    Owner()[new MongoId(id)] = session;
    }

    public static void Patch(Harmony h)
    {
        var(pre, post) = (
            new HarmonyMethod(typeof(PaintCarry), nameof(Before)),
            new HarmonyMethod(typeof(PaintCarry), nameof(After)));
        h.Patch(AccessTools.Method(typeof(SPTarkov.Server.Core.Extensions.ItemExtensions), "ReplaceIDs"), pre, post);
        h.Patch(AccessTools.Method(typeof(SPTarkov.Server.Core.Helpers.Items.ItemHelper), "ReplaceIDs"), pre, post);
    }

    public static void Before(object[] __args, out List<(Item item, MongoId was, string session)>? __state)
    {
        try
        {
            __state = null;
            if (__args[0] is not ICollection<Item> items)
                return;
            lock (Gate)
            {
                var lookup = Owner();
                if (lookup.Count == 0)
                    return;
                foreach (var i in items)
                    if (lookup.TryGetValue(i.Id, out var session))
                        (__state ??= new()).Add((i, i.Id, session));
            }
        }
        catch (Exception)
        {
            __state = null;
            Printer.WarnOnce(null, "colour transfer", "Check the saved paint file.");
        }
    }

    public static void After(List<(Item item, MongoId was, string session)>? __state)
    {
        try
        {
            if (__state == null)
                return;
            foreach (var grouping in __state.GroupBy(x => x.session))
            {
                var paints = Plates.PaintsOf(grouping.Key);
                Plates.KeepPaints(
                    grouping.Key,
                    grouping.Where(x => x.item.Id != x.was && paints.ContainsKey(x.was.ToString())).Select(x => new KeyValuePair<string, List<string>>(
                        x.item.Id.ToString(),
                        paints[x.was.ToString()])).ToList());
            }
        }
        catch (Exception)
        {
            Printer.WarnOnce(null, "colour transfer", "Check the saved paint file.");
        }
    }
}

public static partial class Printer
{
    public const string Event = "XicarusPrinter";
    const string Key = "xicarusPrinter";
    const double Full = 1000.0;
    const double Fast = 0.75;
    const int MaxCount = 10, MaxPlates = 10, MaxParts = 80, MaxRecent = 8;
    static readonly MongoId SecureContainer = new("5448bf274bdc2dfc2f8b456a");
    static readonly Dictionary<int, int> Waiting = new()
    {
        [1] = 1,
        [2] = 3,
        [3] = 3,
        [4] = 10
    };
    // every print there is: looks, products, menu rows and filaments. The records at the top of this file say what the keys mean
    const string DataJson = 
        """{"""
        + "\"schemes\":["
        + """{"n":"Classic black","s":["2d58af1ed706146d969017eb","2d58af1ed706146d969017eb"],"""
        + "\"p\":[\"2d58af1ed706146d969017eb#1e1e20\",\"2d58af1ed706146d969017eb#1e1e20\"]},"
        + """{"n":"SS1 gray","s":["7667f53c7acbfde9bda7ede4","7667f53c7acbfde9bda7ede4"],"""
        + "\"p\":[\"7667f53c7acbfde9bda7ede4#acb0b4\",\"7667f53c7acbfde9bda7ede4\"]},"
        + """{"n":"SS2 olive","s":["0731781351be2610f5ef7939","2d58af1ed706146d969017eb"],"""
        + "\"p\":[\"0731781351be2610f5ef7939\",\"2d58af1ed706146d969017eb#1e1e20\"]},"
        + """{"n":"SS3 black and white","s":["2d58af1ed706146d969017eb","c075e8f7645a816aba964ba7"],"""
        + "\"p\":[\"2d58af1ed706146d969017eb#1e1e20\",\"c075e8f7645a816aba964ba7\"]}"
        + """],"""
        + "\"products\":["
        + """{"t":"6ad3271e730fb296804bba37","r":"2997316fe0da0762a4107885","f":"FTN.6 Rifle printed suppressor","""
        + "\"l\":\"\",\"k\":1,\"h\":{\"61bf7b6302b3924be92fa8c3\":1}},"
        + """{"t":"787e0aff6d14a6748348dd96","r":"9bda7be51e0c2e169b71288d","f":"FTN.6 9mm printed suppressor","""
        + "\"l\":\"\",\"k\":1,\"h\":{}},"
        + """{"t":"a637de44035baf0dde8a25f9","r":"cc6ae06a2bd15da654a0805e","""
        + "\"f\":\"FTN.6.1 Air 556 printed suppressor\",\"l\":\"\",\"k\":1,\"h\":{\"61bf7b6302b3924be92fa8c3\":1}},"
        + """{"t":"c34880599acab064aacd2777","r":"3dd8ef378ce4d28b92222994","""
        + "\"f\":\"FTN.6 Blackout printed suppressor\",\"l\":\"\",\"k\":1,\"h\":{\"61bf7b6302b3924be92fa8c3\":1}},"
        + """{"t":"a0ff8c6a755cb2e5836f6c02","r":"2e3f0b8062df9c9ff8508086","""
        + "\"f\":\"FTN.6 Boosterless 9mm K can printed suppressor\",\"l\":\"\",\"k\":1,\"h\":{}},"
        + """{"t":"8512ce5aa527d3888cd8b7d1","r":"56ea3adc8afd68231fde71a5","""
        + "\"f\":\"FTN.6 Boosterless 9mm XL printed suppressor\",\"l\":\"\",\"k\":1,\"h\":{}},"
        + """{"t":"027336ab7c797cf8dfc13a32","r":"f859b9a3d40a6fe8c2886267","f":"Wave .22 LR printed suppressor","""
        + "\"l\":\"\",\"k\":1,\"h\":{}},"
        + """{"t":"df8b29c28d117e5b9606398f","r":"a4031c99d0cf923e27a94ed2","f":"3DBenchy","l":"","k":1,"h":{},"""
        + "\"e\":1},"
        + """{"t":"f67afba70527c1e218aae045","r":"c77dc110a050a2a5eb772a3f","""
        + "\"f\":\"Orca V5.3 printed AR-15 carbine\",\"l\":\"\",\"k\":2,\"h\":{},\"q\":0.14},"
        + """{"t":"4f6a79c7efb335b888136aa2","r":"3a1ec1e3565854fde030f26a","""
        + "\"f\":\"Orca V5.3 printed upper receiver\",\"l\":\"\",\"k\":2,\"h\":{},\"q\":0.05},"
        + """{"t":"bdb12d8bb1c8b15d3469b83b","r":"62d442db509ffca2984b7817","f":"Orca V5.3 printed handguard","""
        + "\"l\":\"\",\"k\":2,\"h\":{},\"q\":0.24},"
        + """{"t":"d94cad50040558a21cff8c8e","r":"38f097014d6beeea20123522","""
        + "\"f\":\"Orca V5.3 printed short handguard\",\"l\":\"\",\"k\":2,\"h\":{},\"q\":0.28},"
        + """{"t":"b5da603d2553d9f31499382e","r":"2dac8e86b5f7a50c60b48b44","f":"Orca V5.3 printed stock","l":"","""
        + "\"k\":2,\"h\":{},\"q\":0.25},"
        + """{"t":"91fef592413a1dd4a19fa29b","r":"6485acf5a47f6c7d37bf8c1b","f":"Orca V5.3 printed short stock","""
        + "\"l\":\"\",\"k\":2,\"h\":{},\"q\":0.25},"
        + """{"t":"44dd5e5abfcc4276be23a658","r":"13a93e1592e12d8a4aded881","f":"Orca V5.3 printed brace","l":"","""
        + "\"k\":2,\"h\":{},\"q\":0.22},"
        + """{"t":"7163dc53b7ea3fa607bad126","r":"02e346f7b3258102df34c9c8","""
        + "\"f\":\"Orca V5.3 printed TPU hose clamp covers\",\"l\":\"\",\"k\":0,\"h\":{}},"
        + """{"t":"a83411c646e8a1a8652f603e","r":"b8bbcb0f79a0f19afa5f8d03","""
        + "\"f\":\"FGC-9 MkII printed 9x19 carbine\",\"l\":\"\",\"k\":1,\"h\":{}},"
        + """{"t":"7f2925a85e1b11421003c861","r":"9eac5fb05cdb625d6b92032c","""
        + "\"f\":\"FGC-9 MkII printed upper receiver\",\"l\":\"\",\"k\":1,\"h\":{}},"
        + """{"t":"f0fb1a331bb7fca2ec3484d6","r":"516241232d0a24e455979717","f":"FGC-9 MkII printed stock","""
        + "\"l\":\"\",\"k\":1,\"h\":{}},"
        + """{"t":"b99bbcf78398c2eea6ff8904","r":"77a43925f6d6287897680d00","""
        + "\"f\":\"FGC-9 MkII printed 9x19 magazine\",\"l\":\"\",\"k\":1,\"h\":{}},"
        + """{"t":"9769a995b6c0badab2e1a693","r":"9a0a181b86e539792d7c3599","""
        + "\"f\":\"3DSS \\\"Printorez\\\" 9x19 carbine\",\"l\":\"\",\"k\":1,\"h\":{}},"
        + """{"t":"ee22f7a72a45aebfa44292bf","r":"07904cadd04501c4526487ad","""
        + "\"f\":\"3DSS printed VSS-style upper receiver\",\"l\":\"\",\"k\":1,\"h\":{}},"
        + """{"t":"03a9dce634b8c464ddb1bdd2","r":"5e6db16c46e940603ce67d3b","""
        + "\"f\":\"3DSS printed single-piece stock\",\"l\":\"\",\"k\":1,\"h\":{}},"
        + """{"t":"f23594b00ba6326f196c2deb","r":"29b607873842bf826c8a2341","""
        + "\"f\":\"3DSS FTN x PK printed integral suppressor\",\"l\":\"\",\"k\":2,\"h\":{},\"q\":0.26},"
        + """{"t":"ed2320e6a99f08437629b835","r":"17ea9e5a2f0d70ab40bc7388","""
        + "\"f\":\"Plastikov V4 7.62x39 printed AKM\",\"l\":\"\",\"k\":1,\"h\":{}},"
        + """{"t":"764762ab7f5a0ae4bc1ed407","r":"0a5186c87b28e008a1ced7a2","""
        + "\"f\":\"Middleton Made Beer Brat angled foregrip\",\"l\":\"\",\"k\":1,\"h\":{}},"
        + """{"t":"a75fe70c77696ba51d4419e9","r":"b924a64370214d7c4cf06581","f":"SL-15 V4.8 printed AR-15","""
        + "\"l\":\"\",\"k\":1,\"h\":{}},"
        + """{"t":"0b0eb8b378fd78b0006d972e","r":"e50382a250c6028e7cfac970","f":"Nylaug printed AUG receiver","""
        + "\"l\":\"\",\"k\":1,\"h\":{}},"
        + """{"t":"097f41bfdc4d226b91dfca45","r":"fe1bbc5571b77f5acc06e94a","""
        + "\"f\":\"Damascus_2a Stubby handguard for the Nylaug\",\"l\":\"\",\"k\":1,\"h\":{}},"
        + """{"t":"f12950a7055512e656d2eb56","r":"6a5bf597d96a9cc1ac9ac820","""
        + "\"f\":\"Damascus_2a top rail for the Nylaug\",\"l\":\"\",\"k\":1,\"h\":{}},"
        + """{"t":"c603967716a93a32f05e2820","r":"88f31a597181e5d108fba1e3","f":"SL-308 V3.9 printed LR-308","""
        + "\"l\":\"\",\"k\":1,\"h\":{}},"
        + """{"t":"ff10658a6896d83bfec7fb3e","r":"393892f098276cfd4fe5afb5","""
        + "\"f\":\"Hoffman Tactical Stock System V1.9\",\"l\":\"\",\"k\":1,\"h\":{}},"
        + """{"t":"083cd9e2b0cb639b3cf172df","r":"5bd903baf87efdf8200164de","""
        + "\"f\":\"STNKR 7.9 inch printed M-LOK handguard\",\"l\":\"\",\"k\":1,\"h\":{}},"
        + """{"t":"82c3e14b032f3148e2da91e9","r":"6e62edab94d9c30d8819cd28","""
        + "\"f\":\"Dinka Roubles Grozn't 7.62x39 printed bullpup AKM\",\"l\":\"\",\"k\":1,\"h\":{}},"
        + """{"t":"29d6c22c28258e2792ca923b","r":"ef5d70786a7492738b0495cf","""
        + "\"f\":\"Dinka Roubles Grozn't printed foregrip\",\"l\":\"\",\"k\":1,\"h\":{}},"
        + """{"t":"8b109a53834374e52de1853c","r":"08bc0e67dac108e3b6ff03bb","f":"FFFTech Typewriter foregrip","""
        + "\"l\":\"\",\"k\":1,\"h\":{}},"
        + """{"t":"112e2ca3995da8873f8db1d8","r":"34ab36c27ea38243227b23b2","""
        + "\"f\":\"QwermMakes folding PDW foregrip\",\"l\":\"\",\"k\":1,\"h\":{}},"
        + """{"t":"107464fcc6b64d9ed6cec8e5","r":"21e09db0e47d54b6a5d1f460","""
        + "\"f\":\"AR-15 Stubbs Customs LSW rifle length handguard\",\"l\":\"\",\"k\":1,\"h\":{}},"
        + """{"t":"471879bccf6f5f713b7a7e18","r":"bb5401bb24b98f09dac0a26f","""
        + "\"f\":\"Stuff I Done Did Picatinny to AR-15 pistol grip adapter\",\"l\":\"\",\"k\":1,\"h\":{}},"
        + """{"t":"4443ced243a16508393e66c9","r":"b82baba70e9c50f2b8690bfb","""
        + "\"f\":\"AR-15 Ocean Juice AR-VAL thumbhole stock\",\"l\":\"\",\"k\":1,\"h\":{}},"
        + """{"t":"3031e2c0531e1daef74039cd","r":"4e2950cb61b67069aff1f2be","""
        + "\"f\":\"AR-15 Ocean Juice AR-VAL fairing on a MK10 rifle length handguard\",\"l\":\"\",\"k\":1,\"h\":{}},"
        + """{"t":"e8e0c46d28183a491bbf4297","r":"e4895c2eb734ddd3107faae8","""
        + "\"f\":\"Blue Printz Tactical FOSS Dot reflex sight\",\"l\":\"\",\"k\":1,"
        + "\"h\":{\"6389c70ca33d8c4cdf4932c6\":1,\"59e366c186f7741778269d85\":1,\"5672cb124bdc2d1a0f8b4568\":1,"
        + "\"59e35ef086f7741777737012\":1}"
        + """},"""
        + """{"t":"0e186aea34c10567558c07f3","r":"df378dd360188cc9b6bf104a","""
        + "\"f\":\"PVS Nachtmahr printed thermal monocular\",\"l\":\"\",\"k\":1,"
        + "\"h\":{\"5d0377ce86f774186372f689\":1,\"5d1b2ffd86f77425243e8d17\":1,\"6389c70ca33d8c4cdf4932c6\":1,"
        + "\"590a358486f77429692b2790\":1}"
        + """},"""
        + """{"t":"cc8e149704f0d259f4915ae8","r":"a5640b6d9fa09d2460ab090e","f":"Hoffman Tactical Super Safety","""
        + "\"l\":\"\",\"k\":0,\"h\":{}},"
        + """{"t":"4429e2399ac263ccc9a5b399","r":"ff18805c13c3852dea942d9e","""
        + "\"f\":\"Hitchhiker .22 LR printed single-shot carbine\",\"l\":\"\",\"k\":1,\"h\":{}},"
        + """{"t":"ceb28dac5aab56fa67a4fd06","r":"b41495137c918ca8e112282f","""
        + "\"f\":\"Hitchhiker 10 inch barrel assembly\",\"l\":\"\",\"k\":1,\"h\":{}},"
        + """{"t":"2f35fda9e19bcce042a53053","r":"fe0d2b370e1fac09253f677a","f":"Hitchhiker captive brace","""
        + "\"l\":\"\",\"k\":2,\"h\":{},\"q\":0.05},"
        + """{"t":"b2c4efd22b60ac9892e815ca","r":"0d536e32c20b1047dfbaeb95","""
        + "\"f\":\"Hitchhiker pistol barrel assembly\",\"l\":\"\",\"k\":1,\"h\":{}},"
        + """{"t":"afaabce4c0b8131b102aab24","r":"0b43ce2bc41dd25d2cdbced6","""
        + "\"f\":\"Hitchhiker HTRD27 barrel assembly\",\"l\":\"\",\"k\":1,\"h\":{}},"
        + """{"t":"354216558a29d4d275914045","r":"93e725e5930bf4e58f1e0745","""
        + "\"f\":\"Ruger 10/22 Guinea Pig XL .22 LR bullpup rifle\",\"l\":\"\",\"k\":1,\"h\":{}},"
        + """{"t":"bae377bf256136ea9f10471c","r":"413080bafce2ac1857b6bbae","f":"Not-A-Glock .22 LR pistol","""
        + "\"l\":\"\",\"k\":1,\"h\":{}},"
        + """{"t":"cfef06faa528d35272a66518","r":"53c92359e4e0217df52ceb2d","""
        + "\"f\":\"Not-A-Glock .22 LR printed slide\",\"l\":\"\",\"k\":1,\"h\":{}},"
        + """{"t":"4fe065c3f69c3330cce6930b","r":"02ebd9785596393a92d543e3","""
        + "\"f\":\"Not-A-Glock .22 LR 10-round magazine\",\"l\":\"\",\"k\":1,\"h\":{}},"
        + """{"t":"e7d104f6b317706793b6d9e2","r":"b2da1d37da8ae87d266ba54e","f":"Uranium Glass","l":"","k":0,"""
        + "\"h\":{\"590de7e986f7741b096e5f32\":1,\"5d0379a886f77420407aa271\":1,\"5d6fc87386f77449db3db94e\":1}},"
        + """{"t":"8cf3e5e4e71df2d5912903c4","r":"2e9dbce4f0b8c6da79a5f2b3","f":"Icarus","l":"","k":0,"""
        + "\"h\":{\"5e54f62086f774219b0f1937\":1,\"60391a8b3364dc22b04d0ce5\":1,\"590c5a7286f7747884343aea\":1}}"
        + """],"""
        + "\"tiles\":["
        + """{"id":"gun:ruger-10-22-guinea-pig-xl","n":"Ruger 10/22 Guinea Pig XL","g":"Guns","k":"Gun","""
        + "\"nodes\":[{\"f\":\"Ruger 10/22 Guinea Pig XL .22 LR bullpup rifle\",\"p\":-1,\"s\":\"\"},"
        + """{"t":"c155b2b6cba92bb314cfdbc7","p":0,"s":"mod_magazine"},"""
        + """{"t":"1383b9db3475c20a332798df","p":0,"s":"mod_stock","x":1},"""
        + """{"t":"1d6bcf31c1ab0e11285e6364","p":0,"s":"mod_barrel"}]"""
        + """},"""
        + """{"id":"gun:ruger-10-22-guinea-pig-xl-suppressed","n":"Ruger 10/22 Guinea Pig XL suppressed","""
        + "\"g\":\"Guns\",\"k\":\"Gun\","
        + "\"nodes\":[{\"f\":\"Ruger 10/22 Guinea Pig XL .22 LR bullpup rifle\",\"p\":-1,\"s\":\"\"},"
        + """{"t":"c155b2b6cba92bb314cfdbc7","p":0,"s":"mod_magazine"},"""
        + """{"t":"1383b9db3475c20a332798df","p":0,"s":"mod_stock","x":1},"""
        + """{"t":"558022b54bdc2dac148b458d","p":2,"s":"mod_scope"},"""
        + """{"t":"5b7be4895acfc400170e2dd5","p":2,"s":"mod_mount_000"},"""
        + """{"t":"5b057b4f5acfc4771e1bd3e9","p":4,"s":"mod_foregrip"},"""
        + """{"t":"7a911cdc2a0bfe9e1140732f","p":0,"s":"mod_barrel"},"""
        + """{"f":"Wave .22 LR printed suppressor","p":6,"s":"mod_muzzle"}]"""
        + """},"""
        + """{"id":"gun:hitchhiker-rifle","n":"Hitchhiker Rifle","g":"Guns","k":"Gun","""
        + "\"nodes\":[{\"f\":\"Hitchhiker .22 LR printed single-shot carbine\",\"p\":-1,\"s\":\"\"},"
        + """{"t":"4c768f36631b610b655be495","p":0,"s":"mod_magazine","x":1},"""
        + """{"f":"Hitchhiker captive brace","p":0,"s":"mod_stock"},"""
        + """{"f":"Hitchhiker 10 inch barrel assembly","p":0,"s":"mod_barrel"}]"""
        + """},"""
        + """{"id":"gun:hitchhiker-pistol","n":"Hitchhiker Pistol","g":"Guns","k":"Gun","""
        + "\"nodes\":[{\"f\":\"Hitchhiker .22 LR printed single-shot carbine\",\"p\":-1,\"s\":\"\"},"
        + """{"t":"4c768f36631b610b655be495","p":0,"s":"mod_magazine","x":1},"""
        + """{"f":"Hitchhiker captive brace","p":0,"s":"mod_stock"},"""
        + """{"f":"Hitchhiker pistol barrel assembly","p":0,"s":"mod_barrel"}]"""
        + """},"""
        + """{"id":"gun:hitchhiker-htrd27","n":"Hitchhiker HTRD27","g":"Guns","k":"Gun","""
        + "\"nodes\":[{\"f\":\"Hitchhiker .22 LR printed single-shot carbine\",\"p\":-1,\"s\":\"\"},"
        + """{"t":"4c768f36631b610b655be495","p":0,"s":"mod_magazine","x":1},"""
        + """{"f":"Hitchhiker captive brace","p":0,"s":"mod_stock"},"""
        + """{"f":"Hitchhiker HTRD27 barrel assembly","p":0,"s":"mod_barrel"},"""
        + """{"t":"77f70a59c1989b96d2619d38","p":3,"s":"mod_sight_rear","x":1}]"""
        + """},"""
        + """{"id":"gun:not-a-glock","n":"Not-A-Glock","g":"Guns","k":"Gun","""
        + "\"nodes\":[{\"f\":\"Not-A-Glock .22 LR pistol\",\"p\":-1,\"s\":\"\"},"
        + """{"t":"f3cd8dc9cc46be48bfa7f2af","p":0,"s":"mod_barrel"},"""
        + """{"f":"Not-A-Glock .22 LR printed slide","p":0,"s":"mod_reciever"},"""
        + """{"f":"Not-A-Glock .22 LR 10-round magazine","p":0,"s":"mod_magazine"}]"""
        + """},"""
        + """{"id":"gun:not-a-glock-suppressed","n":"Not-A-Glock suppressed","g":"Guns","k":"Gun","""
        + "\"nodes\":[{\"f\":\"Not-A-Glock .22 LR pistol\",\"p\":-1,\"s\":\"\"},"
        + """{"t":"f3cd8dc9cc46be48bfa7f2af","p":0,"s":"mod_barrel"},"""
        + """{"f":"Wave .22 LR printed suppressor","p":1,"s":"mod_muzzle"},"""
        + """{"f":"Not-A-Glock .22 LR printed slide","p":0,"s":"mod_reciever"},"""
        + """{"f":"Not-A-Glock .22 LR 10-round magazine","p":0,"s":"mod_magazine"}]"""
        + """},"""
        + """{"id":"gun:3dss-printorez","n":"3DSS Printorez","g":"Guns","k":"Gun","""
        + "\"nodes\":[{\"f\":\"3DSS \\\"Printorez\\\" 9x19 carbine\",\"p\":-1,\"s\":\"\"},"
        + """{"t":"5a7ad2e851dfba0016153692","p":0,"s":"mod_magazine"},"""
        + """{"f":"3DSS FTN x PK printed integral suppressor","p":0,"s":"mod_muzzle"},"""
        + """{"f":"3DSS printed VSS-style upper receiver","p":0,"s":"mod_reciever"},"""
        + """{"f":"3DSS printed single-piece stock","p":0,"s":"mod_stock"},"""
        + """{"t":"4685fe537cf7e936d8ebd88a","p":0,"s":"mod_handguard","x":1}]"""
        + """},"""
        + """{"id":"gun:fgc-9-mkii","n":"FGC-9 MkII","g":"Guns","k":"Gun","""
        + "\"nodes\":[{\"f\":\"FGC-9 MkII printed 9x19 carbine\",\"p\":-1,\"s\":\"\"},"
        + """{"f":"FGC-9 MkII printed 9x19 magazine","p":0,"s":"mod_magazine"},"""
        + """{"f":"FGC-9 MkII printed upper receiver","p":0,"s":"mod_reciever"},"""
        + """{"t":"cdad2576b16e9497fce35062","p":2,"s":"mod_barrel"},"""
        + """{"f":"FGC-9 MkII printed stock","p":0,"s":"mod_stock_001"}]"""
        + """},"""
        + """{"id":"gun:grozn-t","n":"Grozn't","g":"Guns","k":"Gun","""
        + "\"nodes\":[{\"f\":\"Dinka Roubles Grozn't 7.62x39 printed bullpup AKM\",\"p\":-1,\"s\":\"\"},"
        + """{"t":"c3ad25a2d160aa0092a7cc83","p":0,"s":"mod_gas_block"},"""
        + """{"f":"Dinka Roubles Grozn't printed foregrip","p":0,"s":"mod_foregrip"},"""
        + """{"t":"59d6507c86f7741b846413a2","p":0,"s":"mod_reciever"},"""
        + """{"t":"59d650cf86f7741b846413a4","p":0,"s":"mod_sight_rear"},"""
        + """{"t":"59d64fc686f774171b243fe2","p":0,"s":"mod_muzzle"},"""
        + """{"t":"59d625f086f774661516605d","p":0,"s":"mod_magazine"},"""
        + """{"t":"5b30b0dc5acfc400153b7124","p":0,"s":"mod_scope"}]"""
        + """},"""
        + """{"id":"gun:nylaug","n":"Nylaug","g":"Guns","k":"Gun","""
        + "\"nodes\":[{\"f\":\"Nylaug printed AUG receiver\",\"p\":-1,\"s\":\"\"},"
        + """{"t":"a8abaa0a185b29dff65a4038","p":0,"s":"mod_barrel"},"""
        + """{"t":"544a38634bdc2d58388b4568","p":1,"s":"mod_muzzle"},"""
        + """{"t":"671883292e2eeb98d406f3b8","p":1,"s":"mod_foregrip"},"""
        + """{"f":"Damascus_2a Stubby handguard for the Nylaug","p":0,"s":"mod_handguard"},"""
        + """{"f":"Damascus_2a top rail for the Nylaug","p":0,"s":"mod_mount"}]"""
        + """},"""
        + """{"id":"gun:orca-v5-3","n":"Orca V5.3","g":"Guns","k":"Gun","""
        + "\"nodes\":[{\"f\":\"Orca V5.3 printed AR-15 carbine\",\"p\":-1,\"s\":\"\"},"
        + """{"t":"55d4887d4bdc2d962f8b4570","p":0,"s":"mod_magazine"},"""
        + """{"f":"Orca V5.3 printed upper receiver","p":0,"s":"mod_reciever"},"""
        + """{"t":"55d3632e4bdc2d972f8b4569","p":2,"s":"mod_barrel"},"""
        + """{"t":"56eabcd4d2720b66698b4574","p":3,"s":"mod_gas_block"},"""
        + """{"t":"544a38634bdc2d58388b4568","p":3,"s":"mod_muzzle"},"""
        + """{"f":"Orca V5.3 printed handguard","p":2,"s":"mod_handguard"},"""
        + """{"f":"Orca V5.3 printed stock","p":0,"s":"mod_stock"},"""
        + """{"t":"55d44fd14bdc2d962f8b456e","p":0,"s":"mod_charge"}]"""
        + """},"""
        + """{"id":"gun:plastikov-v4","n":"Plastikov V4","g":"Guns","k":"Gun","""
        + "\"nodes\":[{\"f\":\"Plastikov V4 7.62x39 printed AKM\",\"p\":-1,\"s\":\"\"},"
        + """{"t":"59c6633186f7740cf0493bb9","p":0,"s":"mod_gas_block"},"""
        + """{"t":"5cbda9f4ae9215000e5b9bfc","p":1,"s":"mod_handguard"},"""
        + """{"t":"59d64fc686f774171b243fe2","p":0,"s":"mod_muzzle"},"""
        + """{"t":"5b30ac585acfc433000eb79c","p":0,"s":"mod_pistol_grip"},"""
        + """{"t":"59d650cf86f7741b846413a4","p":0,"s":"mod_sight_rear"},"""
        + """{"t":"59d6272486f77466146386ff","p":0,"s":"mod_magazine"},"""
        + """{"t":"6529348224cbe3c74a05e5c4","p":0,"s":"mod_stock"},"""
        + """{"t":"6529366450dc782999054ba0","p":7,"s":"mod_stock"},"""
        + """{"t":"56eabf3bd2720b75698b4569","p":8,"s":"mod_stock_000"}]"""
        + """},"""
        + """{"id":"gun:sl-15-v4-8","n":"SL-15 V4.8","g":"Guns","k":"Gun","""
        + "\"nodes\":[{\"f\":\"SL-15 V4.8 printed AR-15\",\"p\":-1,\"s\":\"\"},"
        + """{"t":"55d4887d4bdc2d962f8b4570","p":0,"s":"mod_magazine"},"""
        + """{"t":"55d355e64bdc2d962f8b4569","p":0,"s":"mod_reciever"},"""
        + """{"t":"55d3632e4bdc2d972f8b4569","p":2,"s":"mod_barrel"},"""
        + """{"t":"544a38634bdc2d58388b4568","p":3,"s":"mod_muzzle"},"""
        + """{"t":"5ae30e795acfc408fb139a0b","p":3,"s":"mod_gas_block"},"""
        + """{"t":"5ae30db85acfc408fb139a05","p":2,"s":"mod_handguard"},"""
        + """{"t":"637f57a68d137b27f70c4968","p":6,"s":"mod_handguard"},"""
        + """{"t":"5ae30bad5acfc400185c2dc4","p":2,"s":"mod_sight_rear"},"""
        + """{"t":"5649be884bdc2d79388b4577","p":0,"s":"mod_stock"},"""
        + """{"t":"55d4ae6c4bdc2d8b2f8b456e","p":9,"s":"mod_stock_000"},"""
        + """{"t":"55d44fd14bdc2d962f8b456e","p":0,"s":"mod_charge"}]"""
        + """},"""
        + """{"id":"gun:sl-15-v4-8-hoffman-stock-stnkr","n":"SL-15 V4.8 Hoffman stock, STNKR","g":"Guns","""
        + "\"k\":\"Gun\","
        + "\"nodes\":[{\"f\":\"SL-15 V4.8 printed AR-15\",\"p\":-1,\"s\":\"\"},"
        + """{"t":"55d4887d4bdc2d962f8b4570","p":0,"s":"mod_magazine"},"""
        + """{"t":"55d355e64bdc2d962f8b4569","p":0,"s":"mod_reciever"},"""
        + """{"t":"55d3632e4bdc2d972f8b4569","p":2,"s":"mod_barrel"},"""
        + """{"t":"544a38634bdc2d58388b4568","p":3,"s":"mod_muzzle"},"""
        + """{"t":"56eabcd4d2720b66698b4574","p":3,"s":"mod_gas_block"},"""
        + """{"f":"STNKR 7.9 inch printed M-LOK handguard","p":2,"s":"mod_handguard"},"""
        + """{"f":"Hoffman Tactical Stock System V1.9","p":0,"s":"mod_stock"},"""
        + """{"t":"55d44fd14bdc2d962f8b456e","p":0,"s":"mod_charge"}]"""
        + """},"""
        + """{"id":"gun:sl-308-v3-9","n":"SL-308 V3.9","g":"Guns","k":"Gun","""
        + "\"nodes\":[{\"f\":\"SL-308 V3.9 printed LR-308\",\"p\":-1,\"s\":\"\"},"
        + """{"t":"5df8f541c41b2312ea3335e3","p":0,"s":"mod_magazine"},"""
        + """{"t":"5649be884bdc2d79388b4577","p":0,"s":"mod_stock"},"""
        + """{"t":"5ae30c9a5acfc408fb139a03","p":2,"s":"mod_stock_000"},"""
        + """{"t":"5df8e4080b92095fd441e594","p":0,"s":"mod_reciever"},"""
        + """{"t":"5df917564a9f347bc92edca3","p":4,"s":"mod_barrel"},"""
        + """{"t":"5dfa3cd1b33c0951220c079b","p":5,"s":"mod_muzzle"},"""
        + """{"t":"5dfa3d45dfc58d14537c20b0","p":5,"s":"mod_gas_block"},"""
        + """{"t":"5df916dfbb49d91fb446d6b9","p":4,"s":"mod_handguard"},"""
        + """{"t":"5dfa3d950dee1b22f862eae0","p":8,"s":"mod_sight_front"},"""
        + """{"t":"5dfa3d7ac41b2312ea33362a","p":4,"s":"mod_sight_rear"},"""
        + """{"t":"5df8e053bb49d91fb446d6a6","p":0,"s":"mod_charge"}]"""
        + """},"""
        + """{"id":"part:ftn-6-rifle-printed-suppressor","n":"FTN.6 Rifle","g":"Suppressors","k":"Part","""
        + "\"nodes\":[{\"f\":\"FTN.6 Rifle printed suppressor\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:ftn-6-9mm-printed-suppressor","n":"FTN.6 9mm","g":"Suppressors","k":"Part","""
        + "\"nodes\":[{\"f\":\"FTN.6 9mm printed suppressor\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:ftn-6-1-air-556-printed-suppressor","n":"FTN.6.1 Air 556","g":"Suppressors","k":"Part","""
        + "\"nodes\":[{\"f\":\"FTN.6.1 Air 556 printed suppressor\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:ftn-6-blackout-printed-suppressor","n":"FTN.6 Blackout","g":"Suppressors","k":"Part","""
        + "\"nodes\":[{\"f\":\"FTN.6 Blackout printed suppressor\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:ftn-6-boosterless-9mm-k-can-printed-suppressor","n":"FTN.6 9mm K","g":"Suppressors","""
        + "\"k\":\"Part\",\"nodes\":[{\"f\":\"FTN.6 Boosterless 9mm K can printed suppressor\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:ftn-6-boosterless-9mm-xl-printed-suppressor","n":"FTN.6 9mm XL","g":"Suppressors","""
        + "\"k\":\"Part\",\"nodes\":[{\"f\":\"FTN.6 Boosterless 9mm XL printed suppressor\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:wave-22-lr-printed-suppressor","n":"Wave .22 LR","g":"Suppressors","k":"Part","""
        + "\"nodes\":[{\"f\":\"Wave .22 LR printed suppressor\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:3dbenchy","n":"3DBenchy","g":"Benchy","k":"Part","""
        + "\"nodes\":[{\"f\":\"3DBenchy\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:orca-v5-3-printed-ar-15-carbine","n":"Orca receiver","g":"Gun parts","k":"Part","""
        + "\"nodes\":[{\"f\":\"Orca V5.3 printed AR-15 carbine\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:orca-v5-3-printed-upper-receiver","n":"Orca upper receiver","g":"Gun parts","k":"Part","""
        + "\"nodes\":[{\"f\":\"Orca V5.3 printed upper receiver\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:orca-v5-3-printed-handguard","n":"Orca handguard","g":"Gun parts","k":"Part","""
        + "\"nodes\":[{\"f\":\"Orca V5.3 printed handguard\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:orca-v5-3-printed-short-handguard","n":"Orca short handguard","g":"Gun parts","""
        + "\"k\":\"Part\",\"nodes\":[{\"f\":\"Orca V5.3 printed short handguard\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:orca-v5-3-printed-stock","n":"Orca stock","g":"Gun parts","k":"Part","""
        + "\"nodes\":[{\"f\":\"Orca V5.3 printed stock\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:orca-v5-3-printed-short-stock","n":"Orca short stock","g":"Gun parts","k":"Part","""
        + "\"nodes\":[{\"f\":\"Orca V5.3 printed short stock\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:orca-v5-3-printed-brace","n":"Orca brace","g":"Gun parts","k":"Part","""
        + "\"nodes\":[{\"f\":\"Orca V5.3 printed brace\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:orca-v5-3-printed-tpu-hose-clamp-covers","n":"Orca TPU clamp covers","g":"Gun parts","""
        + "\"k\":\"Part\",\"nodes\":[{\"f\":\"Orca V5.3 printed TPU hose clamp covers\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:fgc-9-mkii-printed-9x19-carbine","n":"FGC-9 receiver","g":"Gun parts","k":"Part","""
        + "\"nodes\":[{\"f\":\"FGC-9 MkII printed 9x19 carbine\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:fgc-9-mkii-printed-upper-receiver","n":"FGC-9 upper receiver","g":"Gun parts","""
        + "\"k\":\"Part\",\"nodes\":[{\"f\":\"FGC-9 MkII printed upper receiver\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:fgc-9-mkii-printed-stock","n":"FGC-9 stock","g":"Gun parts","k":"Part","""
        + "\"nodes\":[{\"f\":\"FGC-9 MkII printed stock\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:fgc-9-mkii-printed-9x19-magazine","n":"FGC-9 magazine","g":"Gun parts","k":"Part","""
        + "\"nodes\":[{\"f\":\"FGC-9 MkII printed 9x19 magazine\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:3dss-printorez-9x19-carbine","n":"3DSS receiver","g":"Gun parts","k":"Part","""
        + "\"nodes\":[{\"f\":\"3DSS \\\"Printorez\\\" 9x19 carbine\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:3dss-printed-vss-style-upper-receiver","n":"3DSS upper receiver","g":"Gun parts","""
        + "\"k\":\"Part\",\"nodes\":[{\"f\":\"3DSS printed VSS-style upper receiver\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:3dss-printed-single-piece-stock","n":"3DSS stock","g":"Gun parts","k":"Part","""
        + "\"nodes\":[{\"f\":\"3DSS printed single-piece stock\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:3dss-ftn-x-pk-printed-integral-suppressor","n":"3DSS integral suppressor","""
        + "\"g\":\"Gun parts\",\"k\":\"Part\",\"nodes\":[{\"f\":\"3DSS FTN x PK printed integral suppressor\",\"p\":-1,\"s\":\"\"}]"
        + """},"""
        + """{"id":"part:plastikov-v4-7-62x39-printed-akm","n":"Plastikov receiver","g":"Gun parts","k":"Part","""
        + "\"nodes\":[{\"f\":\"Plastikov V4 7.62x39 printed AKM\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:middleton-made-beer-brat-angled-foregrip","n":"Beer Brat angled foregrip","""
        + "\"g\":\"Accessories\",\"k\":\"Part\","
        + "\"nodes\":[{\"f\":\"Middleton Made Beer Brat angled foregrip\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:sl-15-v4-8-printed-ar-15","n":"SL-15 receiver","g":"Gun parts","k":"Part","""
        + "\"nodes\":[{\"f\":\"SL-15 V4.8 printed AR-15\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:nylaug-printed-aug-receiver","n":"Nylaug receiver","g":"Gun parts","k":"Part","""
        + "\"nodes\":[{\"f\":\"Nylaug printed AUG receiver\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:damascus-2a-stubby-handguard-for-the-nylaug","n":"Nylaug stubby handguard","""
        + "\"g\":\"Gun parts\",\"k\":\"Part\","
        + "\"nodes\":[{\"f\":\"Damascus_2a Stubby handguard for the Nylaug\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:damascus-2a-top-rail-for-the-nylaug","n":"Nylaug top rail","g":"Gun parts","k":"Part","""
        + "\"nodes\":[{\"f\":\"Damascus_2a top rail for the Nylaug\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:sl-308-v3-9-printed-lr-308","n":"SL-308 receiver","g":"Gun parts","k":"Part","""
        + "\"nodes\":[{\"f\":\"SL-308 V3.9 printed LR-308\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:hoffman-tactical-stock-system-v1-9","n":"Hoffman stock","g":"Gun parts","k":"Part","""
        + "\"nodes\":[{\"f\":\"Hoffman Tactical Stock System V1.9\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:stnkr-7-9-inch-printed-m-lok-handguard","n":"STNKR handguard","g":"Accessories","""
        + "\"k\":\"Part\",\"nodes\":[{\"f\":\"STNKR 7.9 inch printed M-LOK handguard\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:dinka-roubles-grozn-t-7-62x39-printed-bullpup-akm","n":"Grozn't receiver","""
        + "\"g\":\"Gun parts\",\"k\":\"Part\","
        + "\"nodes\":[{\"f\":\"Dinka Roubles Grozn't 7.62x39 printed bullpup AKM\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:dinka-roubles-grozn-t-printed-foregrip","n":"Grozn't foregrip","g":"Gun parts","""
        + "\"k\":\"Part\",\"nodes\":[{\"f\":\"Dinka Roubles Grozn't printed foregrip\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:ffftech-typewriter-foregrip","n":"Typewriter foregrip","g":"Accessories","k":"Part","""
        + "\"nodes\":[{\"f\":\"FFFTech Typewriter foregrip\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:qwermmakes-folding-pdw-foregrip","n":"Folding foregrip","g":"Accessories","k":"Part","""
        + "\"nodes\":[{\"f\":\"QwermMakes folding PDW foregrip\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:ar-15-stubbs-customs-lsw-rifle-length-handguard","n":"LSW handguard","g":"Accessories","""
        + "\"k\":\"Part\",\"nodes\":[{\"f\":\"AR-15 Stubbs Customs LSW rifle length handguard\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:stuff-i-done-did-picatinny-to-ar-15-pistol-grip-adapter","n":"AR grip adapter","""
        + "\"g\":\"Accessories\",\"k\":\"Part\","
        + "\"nodes\":[{\"f\":\"Stuff I Done Did Picatinny to AR-15 pistol grip adapter\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:ar-15-ocean-juice-ar-val-thumbhole-stock","n":"AR-VAL thumbhole stock","g":"Gun parts","""
        + "\"k\":\"Part\",\"nodes\":[{\"f\":\"AR-15 Ocean Juice AR-VAL thumbhole stock\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:ar-15-ocean-juice-ar-val-fairing-on-a-mk10-rifle-length-handguard","""
        + "\"n\":\"AR-VAL handguard with fairing\",\"g\":\"Gun parts\",\"k\":\"Part\","
        + "\"nodes\":[{\"f\":\"AR-15 Ocean Juice AR-VAL fairing on a MK10 rifle length handguard\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:blue-printz-tactical-foss-dot-reflex-sight","n":"FOSS Dot","g":"Accessories","k":"Part","""
        + "\"nodes\":[{\"f\":\"Blue Printz Tactical FOSS Dot reflex sight\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:pvs-nachtmahr-printed-thermal-monocular","n":"PVS Nachtmahr","g":"Accessories","""
        + "\"k\":\"Part\",\"nodes\":[{\"f\":\"PVS Nachtmahr printed thermal monocular\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:hoffman-tactical-super-safety","n":"Super Safety","g":"Accessories","k":"Part","""
        + "\"nodes\":[{\"f\":\"Hoffman Tactical Super Safety\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:hitchhiker-22-lr-printed-single-shot-carbine","n":"Hitchhiker receiver","g":"Gun parts","""
        + "\"k\":\"Part\",\"nodes\":[{\"f\":\"Hitchhiker .22 LR printed single-shot carbine\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:hitchhiker-10-inch-barrel-assembly","n":"Hitchhiker barrel assembly","g":"Gun parts","""
        + "\"k\":\"Part\",\"nodes\":[{\"f\":\"Hitchhiker 10 inch barrel assembly\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:hitchhiker-captive-brace","n":"Hitchhiker brace","g":"Gun parts","k":"Part","""
        + "\"nodes\":[{\"f\":\"Hitchhiker captive brace\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:hitchhiker-pistol-barrel-assembly","n":"Hitchhiker pistol barrel assembly","""
        + "\"g\":\"Gun parts\",\"k\":\"Part\",\"nodes\":[{\"f\":\"Hitchhiker pistol barrel assembly\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:hitchhiker-htrd27-barrel-assembly","n":"Hitchhiker HTRD27 barrel assembly","""
        + "\"g\":\"Gun parts\",\"k\":\"Part\",\"nodes\":[{\"f\":\"Hitchhiker HTRD27 barrel assembly\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:ruger-10-22-guinea-pig-xl-22-lr-bullpup-rifle","n":"Guinea Pig XL receiver","""
        + "\"g\":\"Gun parts\",\"k\":\"Part\","
        + "\"nodes\":[{\"f\":\"Ruger 10/22 Guinea Pig XL .22 LR bullpup rifle\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:not-a-glock-22-lr-pistol","n":"Not-A-Glock receiver","g":"Gun parts","k":"Part","""
        + "\"nodes\":[{\"f\":\"Not-A-Glock .22 LR pistol\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:not-a-glock-22-lr-printed-slide","n":"Not-A-Glock printed slide","g":"Gun parts","""
        + "\"k\":\"Part\",\"nodes\":[{\"f\":\"Not-A-Glock .22 LR printed slide\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:not-a-glock-22-lr-10-round-magazine","n":"Not-A-Glock 10-round magazine","""
        + "\"g\":\"Gun parts\",\"k\":\"Part\",\"nodes\":[{\"f\":\"Not-A-Glock .22 LR 10-round magazine\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:uranium-glass","n":"Uranium Glass","g":"Accessories","k":"Part","""
        + "\"nodes\":[{\"f\":\"Uranium Glass\",\"p\":-1,\"s\":\"\"}]},"
        + """{"id":"part:icarus","n":"Icarus","g":"Accessories","k":"Part","nodes":[{"f":"Icarus","p":-1,"s":""}]"""
        + """}"""
        + """],"""
        + "\"filaments\":["
        + """{"c":"black","t":"efb84068944f2fa33a9c89b3","n":"PA6-CF black","h":"262628","x":1,"b":1},"""
        + """{"c":"bone","t":"fcd21a4e5e5b258c430e2d48","n":"PPA-GF bone white","h":"dcd5c0","x":1},"""
        + """{"c":"lime","t":"19032346373afe22de8fbab5","n":"PPA-GF lime green","h":"8ac430","x":1},"""
        + """{"c":"rainbow","t":"8b6faca7d8eec6b78e1372f3","n":"Silk PLA rainbow","h":"b48cc8"},"""
        + """{"c":"tpu","t":"7a4f7fc4dbd93af2e452ef8f","n":"TPU black","h":"232325","soft":1},"""
        + """{"c":"white","t":"c075e8f7645a816aba964ba7","n":"PLA white","h":"e2e2e0"},"""
        + """{"c":"grey","t":"7667f53c7acbfde9bda7ede4","n":"PLA gray","h":"808387"},"""
        + """{"c":"olive","t":"0731781351be2610f5ef7939","n":"PLA olive green","h":"767a2e"},"""
        + """{"c":"fde","t":"b4251e3e0748a60e90259dae","n":"PLA flat dark earth","h":"927c5c"},"""
        + """{"c":"coyote","t":"2c0bd8a944c8fd6c19a56939","n":"ASA coyote brown","h":"7a5c3e"},"""
        + """{"c":"ranger","t":"360c5c04d016fc86b35dd484","n":"PETG-CF ranger green","h":"444c38","x":1},"""
        + """{"c":"gold","t":"c1ffaf2d0e70f77c862db984","n":"Silk PLA gold","h":"c9a13b"},"""
        + """{"c":"pink","t":"df59a31cc46861bed4afe547","n":"PLA hot pink","h":"e8459a"},"""
        + """{"c":"recycled","t":"df5cbb66b2dfb2cbcd6fa544","n":"Recycled black","h":"2b2b2d","b":1},"""
        + """{"c":"plablack","t":"2d58af1ed706146d969017eb","n":"PLA black","h":"262628","b":1}],"""
        + "\"sources\":{"
        + "\"a43a6f75ee30a025029d98f4\":["
        + "\"Found in raids: PC blocks, drawers, jackets, safes, technical supply crates and plastic suitcases\""
        + """],"""
        + "\"1b924c54b82adf3fc9443991\":["
        + "\"Found in raids: PC blocks, drawers, jackets, safes, technical supply crates and plastic suitcases\""
        + """],"""
        + "\"d3dc9ea80e43cb3407040013\":["
        + "\"Found in raids: PC blocks, drawers, jackets, safes, technical supply crates and plastic suitcases\""
        + """],"""
        + "\"e45d5369f8b5c878d166b9f7\":["
        + "\"Found in raids: PC blocks, drawers, jackets, safes, technical supply crates and plastic suitcases\""
        + """],"""
        + "\"5e72b768ce81642ba274419f\":["
        + "\"Found in raids: PC blocks, drawers, jackets, safes, technical supply crates and plastic suitcases\""
        + """],"""
        + "\"3a9eebc9a6d2f8c4b9e2a798\":["
        + "\"Found in raids: PC blocks, drawers, jackets, safes, technical supply crates and plastic suitcases\""
        + """],"""
        + "\"c44207c30cfa5ebdfd47ea35\":["
        + "\"Found in raids: PC blocks, drawers, jackets, safes, technical supply crates and plastic suitcases\""
        + """],"""
        + "\"a4a88a2a113b597da7df5d01\":["
        + "\"Found in raids: PC blocks, drawers, jackets, safes, technical supply crates and plastic suitcases\""
        + """],"""
        + "\"ed727e3ed859799f0988513b\":["
        + "\"Found in raids: PC blocks, drawers, jackets, safes, technical supply crates and plastic suitcases\""
        + """],"""
        + "\"208c76149816bf15a0ffc64b\":["
        + "\"Found in raids: PC blocks, drawers, jackets, safes, technical supply crates and plastic suitcases\""
        + """],"""
        + "\"fb809fbfd1ad99d6ca3e216d\":["
        + "\"Found in raids: PC blocks, drawers, jackets, safes, technical supply crates and plastic suitcases\""
        + """],"""
        + "\"2b2e0cc064720c6c461b3bb2\":["
        + "\"Found in raids: PC blocks, drawers, jackets, safes, technical supply crates and plastic suitcases\""
        + """],"""
        + "\"eef90c96e4adc2dcca61b406\":["
        + "\"Found in raids: PC blocks, drawers, jackets, safes, technical supply crates and plastic suitcases\""
        + """],"""
        + "\"32c12f61369716e9479438e2\":["
        + "\"Found in raids: PC blocks, drawers, jackets, safes, technical supply crates and plastic suitcases\""
        + """],"""
        + "\"c2ab0dd89ba022b09fac3edc\":["
        + "\"Found in raids: PC blocks, drawers, jackets, safes, technical supply crates and plastic suitcases\""
        + """],"""
        + "\"9ca0626fd2a90df980f55c45\":["
        + "\"Found in raids: PC blocks, drawers, jackets, safes, technical supply crates and plastic suitcases\""
        + """],"""
        + "\"f7d76c325b03347b57187005\":["
        + "\"Found in raids: PC blocks, drawers, jackets, safes, technical supply crates and plastic suitcases\""
        + """],"""
        + "\"e95007766c464c1d5b716957\":["
        + "\"Found in raids: PC blocks, drawers, jackets, safes, technical supply crates and plastic suitcases\""
        + """],"""
        + "\"44696d577a6b75093f9dfe62\":["
        + "\"Found in raids: PC blocks, drawers, jackets, safes, technical supply crates and plastic suitcases\""
        + """],"""
        + "\"c3800822d7a40a762709fbaa\":["
        + "\"Found in raids: PC blocks, drawers, jackets, safes, technical supply crates and plastic suitcases\""
        + """],"""
        + "\"51e7d2d2d209956f6f829731\":["
        + "\"Found in raids: PC blocks, drawers, jackets, safes, technical supply crates and plastic suitcases\""
        + """],"""
        + "\"9267232469cfe2390b335d71\":["
        + "\"Found in raids: PC blocks, drawers, jackets, safes, technical supply crates and plastic suitcases\"]"
        + """}"""
        + """}""";

    public static HideoutTable Hideout = null!;
    public static TemplateTable Templates = null!;
    public static TradersTable Traders = null!;
    public static GlobalTable Globals = null!;
    public static HideoutConfig Config = null!;
    public static HideoutHelper Helper = null!;
    public static ProfileHelper Profiles = null!;
    public static InventoryHelper Inventory = null!;
    public static TradeHelper Trade = null!;
    public static TraderHelper TraderInfo = null!;
    public static TraderAssortHelper Assorts = null!;
    public static TraderConfig TraderConfig = null!;
    public static Func<long> Now = () => 0;
    public static JsonUtil Json = null!;
    public static ILogger Log = null!;

    static PrintData Data = new();
    static readonly Dictionary<string, ProductData> ByTpl = new(), ByRecipe = new();
    static readonly Dictionary<string, List<ProductData>> Family = new();
    static readonly Dictionary<string, FilamentData> Filament = new(), Colour = new(); // by template, by key
    static readonly Dictionary<string, HideoutProduction> Recipe = new();
    static readonly Dictionary<string, string> PartTile = new(); // a part -> the tile that prints it alone
    static readonly object Gate = new();
    static readonly Dictionary<string, (string token, string? error)> Answer = new();

    public static void Load()
    {
        lock (Gate)
        {
            Data = Json.Deserialize<PrintData>(DataJson)!;
            Cached.Clear();
            ByTpl.Clear();
            ByRecipe.Clear();
            Family.Clear();
            Filament.Clear();
            Colour.Clear();
            Recipe.Clear();
            foreach (var hideoutProduction in Hideout.Production.Recipes)
                if (PrinterPatch.IsPrint(hideoutProduction.Id.ToString()))
                    Recipe[hideoutProduction.Id.ToString()] = hideoutProduction;
            foreach (var productData in Data.products)
            {
                if (!Recipe.ContainsKey(productData.r) || !Templates.Items.ContainsKey(new MongoId(productData.t)))
                    continue; // Skip recipes missing their template.
                if (!PrintedBox.IsRecipe(productData.r))
                    ByTpl[productData.t] = productData; // A box is not modular equipment.
                ByRecipe[productData.r] = productData;
                if (!Family.TryGetValue(productData.f, out var productDatas))
                    Family[productData.f] = productDatas = new();
                productDatas.Add(productData);
            }

            foreach (var filamentData in Data.filaments)
            {
                Filament[filamentData.t] = filamentData;
                Colour[filamentData.c] = filamentData;
            }

            Data.tiles.RemoveAll(t => t.nodes.Any(n => n.f != null
                ? !Family.ContainsKey(n.f)
                : !Templates.Items.ContainsKey(new MongoId(n.t!))));
            PartTile.Clear();
            foreach (var tileData in Data.tiles)
                if (tileData.k == "Part" && tileData.nodes.Count == 1)
                    PartTile[tileData.nodes[0].f!] = tileData.id;
        }

        // Count actual printable recipes after all item groups have loaded.
        Log.LogInformation(
            "Spread the Signal loaded {Prints} prints and {Choices} menu entries for the 3D printer.",
            ByRecipe.Count,
            Data.tiles.Count);
    }

    // ---------------------------------------------------------------- the profile's state
    public static void ValidateProfile(SptProfile full)
    {
        lock (Gate)
            StateOf(full);
    }

    static PrinterState? ReadState(SptProfile full)
    {
        if (full.CharacterData?.PmcData is not { } pmc || pmc.Hideout?.Areas == null || pmc.Hideout.Areas.Count == 0)
            throw new InvalidOperationException("Printer profile not ready.");
        var state = full.ExtensionData?.TryGetValue(Key, out var raw) == true ? ReadSections(full, pmc, raw) : null;
        PrinterPatch.EnsurePrinter(pmc, validateOnly: true);
        return state;
    }

    // Match SPT's own relative profile path and configured backup directory.
    // Use a file in the backup root. SPT reserves date-named subfolders for rotation.
    public static string BackupDir = "";
    sealed class BackupUnavailable(Exception reason) : Exception("Printer backup unavailable", reason)
    {
    }

    static void Backup(SptProfile full)
    {
        try
        {
            var id = full.ProfileInfo?.ProfileId ?? throw new InvalidOperationException("Missing profile id");
            if (id.IsEmpty || string.IsNullOrWhiteSpace(BackupDir))
                throw new InvalidOperationException("Missing printer backup path");
            var profiles = System.IO.Path.GetFullPath(System.IO.Path.Combine("user", "profiles"));
            var folder = System.IO.Path.GetFullPath(BackupDir);
            if (string.Equals(System.IO.Path.TrimEndingDirectorySeparator(folder), profiles, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Backup directory cannot be the active profile directory");
            var file = System.IO.Path.Combine(profiles, id + ".json");
            // No write sharing while verifying the source, writing and reading the complete backup.
            using var original = new System.IO.FileStream(
                file,
                System.IO.FileMode.Open,
                System.IO.FileAccess.Read,
                System.IO.FileShare.Read);
            var bytes = new byte[checked((int)original.Length)];
            original.ReadExactly(bytes);
            using var parsed = JsonDocument.Parse(
                bytes.AsMemory(bytes.AsSpan().StartsWith(System.Text.Encoding.UTF8.Preamble) ? 3 : 0),
                new JsonDocumentOptions { MaxDepth = 256 });
            if (parsed.RootElement.ValueKind != JsonValueKind.Object
                || !parsed.RootElement.TryGetProperty("info", out var info)
                || info.GetProperty("id").GetString() != id.ToString())
                throw new InvalidOperationException("Check printer backup identity");
            System.IO.Directory.CreateDirectory(folder);
            var path = System.IO.Path.Combine(
                folder,
                $"{id}-before-ladder-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.json");
            using var backup = new System.IO.FileStream(
                path,
                System.IO.FileMode.CreateNew,
                System.IO.FileAccess.ReadWrite,
                System.IO.FileShare.None);
            backup.Write(bytes);
            backup.Flush(true);
            backup.Position = 0;
            var read = new byte[bytes.Length];
            backup.ReadExactly(read);
            if (backup.Length != bytes.Length || !bytes.AsSpan().SequenceEqual(read))
                throw new System.IO.IOException("Backup mismatch");
        }
        catch (Exception error)
        {
            throw new BackupUnavailable(error);
        }
    }

    internal static int Ladder(int old, bool building, int? modules, int adding)
    {
        if (old is < 0 or > 4)
            throw new InvalidOperationException("Unknown printer stage");
        if (old >= 3 || (old == 2 && building))
            return 4;
        if (old == 0)
            return building ? 1 : 0;
        if (old == 1 && !building && adding == 0)
            return 1;
        return (((modules ?? (old == 2 ? 3 : 1)) | adding) & Dryer) != 0 ? 3 : 2;
    }

    static PrinterState StateOf(SptProfile full)
    {
        lock (Gate)
        {
            if (Paused(full))
                throw new PausedPrinter();
            var saved = ReadState(full);
            var printerState = saved ?? new PrinterState
            {
                Last = Now()
            };
            var pmc = full.CharacterData!.PmcData!;
            var botHideoutArea = PrinterPatch.CheckedArea(pmc);
            // A save editor or another mod can drop our notes and keep the printer. Its level is the current kind, not the
            // old one that the ladder below converts.
            if (saved == null && botHideoutArea != null)
                printerState.LadderVersion = 1;
            if (printerState.LadderVersion is < 0 or > 1
                || printerState.Modules is < 0 or > 3
                || printerState.Adding is < 0 or > 2
                || printerState.Jobs == null
                || printerState.Jobs.Any(job => job == null || job.Order == null)
                || printerState.Recent == null
                || printerState.Mixes == null
                || printerState.Colours == null
                || printerState.Favourites == null
                || printerState.Printed == null)
                throw new InvalidOperationException("Unreadable printer state. Original retained.");
            if (botHideoutArea == null)
            {
                if (printerState.LadderVersion == 0 && (printerState.Adding != 0 || printerState.Modules is> 0))
                    throw new InvalidOperationException("Printer area missing. Check a backup.");
                // With our notes still there, the hideout was reset by something else. The printer can be built again.
                // A new, empty area changes nothing that was there, so a backup that fails must not keep the printer away.
                try
                {
                    Backup(full);
                }
                catch (BackupUnavailable)
                {
                    WarnOnce(full, "the profile backup", "The printer was added without one.");
                }

                PrinterPatch.EnsurePrinter(pmc);
                printerState.LadderVersion = 1;
                BackupReady(full, pmc);
            }
            else if (printerState.LadderVersion == 0)
            {
                int old = botHideoutArea.Level ?? throw new InvalidOperationException("Missing printer level");
                if (old is < 0 or > 3 || old == 0 && (printerState.Jobs.Count != 0 || printerState.Lost != null))
                    throw new InvalidOperationException("Unexpected old printer level");
                var target = Ladder(old, botHideoutArea.Constructing == true, printerState.Modules, printerState.Adding);
                var slots = CheckedSlots(pmc, botHideoutArea, target);
                Backup(full);
                botHideoutArea.Level = target;
                botHideoutArea.Slots = slots;
                if (botHideoutArea.Constructing == true)
                {
                    botHideoutArea.Constructing = false;
                    botHideoutArea.CompleteTime = 0;
                }

                printerState.Adding = 0;
                printerState.FitAt = 0;
                printerState.Modules = null;
                printerState.LadderVersion = 1;
                BackupReady(full, pmc);
            }
            else if (botHideoutArea.Level is null or < 0 or > 4 || printerState.Adding != 0)
                throw new InvalidOperationException("Invalid printer upgrade state");
            else
                botHideoutArea.Slots = CheckedSlots(pmc, botHideoutArea, botHideoutArea.Level.Value);
            full.ExtensionData ??= new();
            printerState.Reviewed = true;
            full.ExtensionData[Key] = printerState;
            return printerState;
        }
    }

    static BotHideoutArea? Area(PmcData pmc) => PrinterPatch.OwnedPrinter(pmc);
    static int Level(PmcData pmc) => Area(pmc)?.Level ?? 0;
    const int Feeder = 1, Dryer = 2;
    static int Fitted(PmcData pmc, PrinterState st) => Level(pmc) switch
    {
        >= 3 => Feeder | Dryer,
        2 => Feeder,
        _ => 0
    };
    static void Equipment(Dictionary<string, object?> output, MongoId session, PmcData pmc, PrinterState st, Stock? stock)
    {
        output["hasAms"] = Level(pmc) >= 2;
        output["hasDryBox"] = Level(pmc) >= 3;
        output["fitting"] = 0;
        output["fitAt"] = output["fitLeft"] = 0L;
        output["equipment"] = Array.Empty<object>();
    }

    internal static object SlotGate => Gate;

    internal static void EnterSlots(ref bool held) => System.Threading.Monitor.Enter(Gate, ref held);

    public static void NativeExit(ref bool __state)
    {
        if (!__state)
            return;
        __state = false;
        if (System.Threading.Monitor.IsEntered(Gate))
            System.Threading.Monitor.Exit(Gate);
    }

    static bool NativeError(ItemEventRouterResponse output, string reason)
    {
        Reject(default, reason, output);
        return false;
    }

    // Stock StartUpgrade removes whole non-money items one by one without comparing
    // them with the stage. Validate the entire list first. Normal item references have
    // only id and count. The inventory, not optional client _tpl, identifies each part.
    // The game has checked the requirements itself and runs the timer even after a refusal here, which ends in a level only
    // the screen knows about. So this refuses nothing the game offers by its own rules: pinned parts are fine, and another
    // mod may have taken requirements away. It only guards what the player would lose.
    // Part of a stack is taken here, because SPT would remove the whole stack for it.
    static bool NativeBill(PmcData pmc, HideoutUpgradeRequestData request, Stage plan)
    {
        var items = request.Items ?? new();
        var need = new Dictionary<string, int>();
        foreach (var stageRequirement in plan.Requirements ?? new())
            if (stageRequirement.Type == "Item" && stageRequirement.Count is int count && count > 0)
            {
                var tpl = stageRequirement.TemplateId.ToString();
                need[tpl] = checked(need.GetValueOrDefault(tpl) + count);
            }

        var inventory = pmc.Inventory?.Items ?? new();
        var used = new HashSet<MongoId>();
        var split = new List<(HideoutItem Part, Item Stack)>();
        foreach (var part in items)
        {
            if (part == null
                || !used.Add(part.Id)
                || part.Count is not double count
                || !(count >= 1 && count <= int.MaxValue && count == Math.Truncate(count)))
                return false;
            var actual = inventory.FirstOrDefault(i => i?.Id == part.Id);
            if (actual == null
                || (actual.Upd?.StackObjectsCount ?? 1) < count
                || actual.Upd?.PinLockState == PinLockState.Locked
                || (!part.Template.Equals(default(MongoId)) && part.Template != actual.Template))
                return false;
            var tpl = actual.Template.ToString();
            if (!need.TryGetValue(tpl, out var required)
                || count > required
                || inventory.Any(i => i?.ParentId == actual.Id.ToString()))
                return false;
            need[tpl] -= (int)count;
            if (actual.Upd?.StackObjectsCount > count)
                split.Add((part, actual));
        }

        // Nothing is taken before every part has passed.
        foreach (var (part, stack) in split)
        {
            stack.Upd!.StackObjectsCount -= part.Count;
            items.Remove(part);
        }

        request.Items = items;
        return true;
    }

    public static bool NativeStart(
        PmcData pmcData,
        HideoutUpgradeRequestData request,
        MongoId sessionID,
        ItemEventRouterResponse output,
        ref bool __state)
    {
        try
        {
            if ((int? )request.AreaType != PrinterArea.Number)
                return Hollow.Build(pmcData, request, sessionID, output);
            System.Threading.Monitor.Enter(Gate, ref __state);
            if (output.Warnings?.Any() == true)
                return false;
            if (Profiles.GetFullProfile(sessionID)is not { } full
                || !ReferenceEquals(full.CharacterData?.PmcData, pmcData)
                || !TryPrepare(full))
                return NativeError(output, "Check printer backup");
            var area = Area(pmcData);
            if (area?.Level is not (0 or 1 or 2 or 3) || area.Constructing == true)
                return NativeError(output, "Upgrade unavailable");
            var plan = Hideout.Areas.FirstOrDefault(a => a.Type == area.Type)?.Stages?.GetValueOrDefault((Level(pmcData) + 1).ToString());
            if (plan == null || !NativeBill(pmcData, request, plan))
                return NativeError(output, "Use empty, unlocked parts");
            return true;
        }
        catch (Exception)
        {
            WarnOnce(pmcData, "printer upgrade", "The items and printer could not be checked.");
            Reject(sessionID, "Check printer backup", output);
            return false;
        }
    }

    public static void NativeStarted(
        PmcData pmcData,
        HideoutUpgradeRequestData request,
        MongoId sessionID,
        ItemEventRouterResponse output,
        bool __runOriginal,
        bool __state)
    {
        try
        {
            if (!__state || !__runOriginal || output.Warnings?.Any() == true || Area(pmcData)is not { } area)
                return;
            if (area.Constructing != true)
            {
                var plan = Hideout.Areas.FirstOrDefault(a => a.Type == area.Type);
                if (plan?.Stages?.GetValueOrDefault((Level(pmcData) + 1).ToString())?.ConstructionTime != 0)
                    return;
                area.CompleteTime = checked((int)Now());
                area.Constructing = true;
            }

        }
        catch (Exception)
        {
            WarnOnce(pmcData, "printer upgrade progress", "The upgrade could not be verified.");
        }
    }

    public static bool CompleteAllowed(
        PmcData pmcData,
        HideoutUpgradeCompleteRequestData request,
        MongoId sessionID,
        ItemEventRouterResponse output,
        ref bool __state)
    {
        try
        {
            if ((int? )request.AreaType != PrinterArea.Number)
                return true;
            System.Threading.Monitor.Enter(Gate, ref __state);
            if (output.Warnings?.Any() == true)
                return false;
            if (Profiles.GetFullProfile(sessionID)is not { } full
                || !ReferenceEquals(full.CharacterData?.PmcData, pmcData)
                || !TryPrepare(full))
                return NativeError(output, "Check printer backup");
            var area = Area(pmcData);
            if (area?.Constructing == true && area.Level is 0 or 1 or 2 or 3)
                return true;
            return NativeError(output, "Upgrade pending");
        }
        catch (Exception)
        {
            WarnOnce(pmcData, "printer upgrade", "The items and printer could not be checked.");
            Reject(sessionID, "Check printer backup", output);
            return false;
        }
    }

    public static void NativeCompleted(
        PmcData pmcData,
        MongoId sessionID,
        ItemEventRouterResponse output,
        bool __runOriginal,
        bool __state)
    {
        try
        {
            // Settle with the previous number of machines, then activate the new bed
            // immediately. A save before the next poll must retain its offline progress.
            if (__state && __runOriginal && output.Warnings?.Any() != true && Level(pmcData) == 4)
                Tick(sessionID);
        }
        catch (Exception)
        {
            WarnOnce(pmcData, "printer upgrade progress", "The upgrade could not be verified.");
        }
    }

    static string? ModuleReason(IEnumerable<string> spools, int mask)
    {
        var box = (mask & Dryer) == 0 && spools.Any(k => Filament.TryGetValue(k, out var filamentData) && filamentData.x == 1);
        var ams = (mask & Feeder) == 0 && spools.Distinct().Skip(1).Any();
        if (box)
            return "Dry box · level 3";
        if (ams)
            return "AMS · level 2";
        return null;
    }

    // Each optional request uses its own quest and objective. The original validation
    // still checks item type, count, inventory ownership and quest state.
    public static string? MissingEquipment(MongoId session, PmcData pmc, MongoId quest, MongoId objective)
    {
        var bit = (quest.ToString(), objective.ToString()) switch
        {
            ("679e5f78d23ea792cd67b472", "c215b0492889667192a924af") => Feeder,
            ("ab4d95a53ff24b11594d9ddd", "b63fa182d0dcca99f9ee9e76") => Dryer,
            _ => 0
        };
        if (bit == 0)
            return null;
        try
        {
            lock (Gate)
            {
                if (Profiles.GetFullProfile(session)is { } owner
                    && ReferenceEquals(pmc, owner.CharacterData?.PmcData)
                    && (Fitted(pmc, StateOf(owner)) & bit) != 0)
                    return null;
            }
        }
        catch (PausedPrinter)
        {
            return "Check printer backup";
        }
        catch (Exception)
        {
            WarnOnce(pmc, "printer equipment", "The requested upgrade could not be verified.");
            return "Check printer backup";
        }

        return bit == Feeder ? "AMS · level 2" : "Dry box · level 3";
    }

    static bool Powered(PmcData pmc) => pmc.Hideout?.Areas?.FirstOrDefault(a => a.Type == HideoutAreas.Generator)?.Active == true;

    static int ActiveMax(int level) => level >= 4 ? 2 : level >= 1 ? 1 : 0;
    static bool WaitingJob(PrintJob j) => j.Printer == 0 && j.Left > 0;
    static bool Unstarted(PrintJob j) => WaitingJob(j) && !j.Started && j.Left == j.Seconds;

    // Advance each existing printer along the same time interval. A machine that becomes
    // free at t may only spend the remaining (elapsed - t) on the next job. A tie goes
    // to the lower number. A partially completed job never switches to the other machine.
    static void Schedule(PrinterState st, int lanes, double elapsed)
    {
        if (st.Jobs.Count == 0)
            return;
        var running = new PrintJob? [lanes];
        var freeAt = new double[lanes];
        var pending = new List<PrintJob>();
        foreach (var j in st.Jobs)
        {
            if (j.Left <= 0)
            {
                j.Printer = 0;
                continue;
            }

            if (j.Printer > 0 || j.Left < j.Seconds)
                j.Started = true;
            if (j.Printer >= 1 && j.Printer <= lanes && running[j.Printer - 1] == null)
                running[j.Printer - 1] = j;
            else
            {
                j.Printer = 0;
                pending.Add(j);
            }
        }

        void Run(int k, PrintJob j)
        {
            j.Started = true;
            var use = Math.Min(j.Left, Math.Max(0, elapsed - freeAt[k]));
            j.Left -= use;
            j.Bed = k + 1;
            if (j.Left <= 0)
                j.Ended = st.Last + freeAt[k] + use;
            j.Printer = j.Left > 0 ? k + 1 : 0;
            freeAt[k] = j.Left > 0 ? double.PositiveInfinity : freeAt[k] + use;
        }

        for (var k = 0; k < lanes; ++k)
            if (running[k] is { } j)
                Run(k, j);
        // Resume any started but displaced work first (e.g. if a save lost an upgrade).
        if (lanes > 0)
            foreach (var j in pending.OrderByDescending(j => j.Started))
            {
                var first = lanes == 2 && freeAt[1] < freeAt[0] ? 1 : 0;
                if (double.IsPositiveInfinity(freeAt[first]))
                    break;
                Run(first, j);
            }

        // Stable ordering for the wire and the next tick. Done and refunded items are
        // retained until delivered and cannot block a machine, even with a full stash.
        var ordered = st.Jobs.OrderBy(j => j.Left <= 0 ? 5 : j.Printer > 0 ? j.Printer : j.Started ? 3 : 4).ToList();
        st.Jobs = ordered;
    }

    static void Advance(PmcData pmc, PrinterState st)
    {
        if (Held(st, nameof(PrinterState.Jobs)))
            return;
        var now = Now();
        double dt = st.Last > 0 ? Math.Max(0, now - st.Last) : 0;
        if (!Powered(pmc))
            dt *= Math.Max(0, Hideout.Settings.GeneratorSpeedWithoutFuel ?? 1.0);
        var capacity = ActiveMax(Level(pmc));
        // Old saves had one working machine. Never retroactively award the upgraded
        // capacity for an interval before a second printer was observed.
        var previous = Math.Clamp(st.ActiveLimit ?? 1, 0, capacity);
        Schedule(st, previous, dt);
        if (capacity != previous)
            Schedule(st, capacity, 0);
        st.ActiveLimit = capacity;
        st.Last = Math.Max(st.Last, now);
    }

    // the hideout's tick (Harmony, before SPT's own)
    public static void Tick(MongoId sessionId)
    {
        try
        {
            lock (Gate)
            {
                var full = Profiles.GetFullProfile(sessionId);
                if (full?.CharacterData?.PmcData is not { Hideout: not null } pmc || PendingBackup(full) || !TryPrepare(full))
                    return;
                var printerState = StateOf(full);
                Migrate(sessionId, pmc, printerState);
                Advance(pmc, printerState);
            }
        }
        catch (PausedPrinter)
        {
        }
        catch (Exception)
        {
            WarnOnce(null, "the printer clock", "The saved queue was unavailable.");
        }
    }

    // ---------------------------------------------------------------- jobs from before this version
    // The menu used to run one hideout production at a time, a build plate with its parts in plates/<profile>.json. One that
    // is printing or waits to be taken off becomes a job here, with the time it still needs. The file stays: if the server
    // stops before the profile is saved, the production is still there next time, and so are its parts.
    static readonly HashSet<string> MigrationWarnings = new();
    static void Migrate(MongoId session, PmcData pmc, PrinterState st)
    {
        if (Held(st, nameof(PrinterState.Jobs)) || ReservationsUnknown(st))
            return;
        var prod = pmc.Hideout?.Production;
        if (prod == null || prod.Count == 0)
            return;
        foreach (var key in prod.Keys.Where(k => PrinterPatch.IsPrint(k.ToString())).ToList())
        {
            var production = prod[key];
            if (production == null || ((production.SptIsComplete ?? false) && !(production.InProgress ?? false)))
            {
                prod.Remove(key); // taken off already
                continue;
            }

            var id = key.ToString();
            try
            {
                var parts = new List<PlatePart>();
                var job = new PrintJob
                {
                    Started = true,
                    Seconds = production.ProductionTime ?? 0,
                    Base = production.ProductionTime ?? 0
                };
                job.Left = (production.SptIsComplete ?? false)
                    ? 0
                    : Math.Max(0, (production.ProductionTime ?? 0.0) - (production.Progress ?? 0));
                if (id == Recycler.Recipe)
                {
                    var path = System.IO.Path.Combine(Plates.FolderPath, "recycle_" + session + ".json");
                    if (!System.IO.File.Exists(path))
                        continue;
                    job.Order = new PrintOrder
                    {
                        Id = NewId(),
                        Name = "Recycling",
                        Kind = "Recycle",
                        Picture = Recycler.Spool
                    };
                    job.Output = Recycler.SpoolsOf(Json.Deserialize<double>(System.IO.File.ReadAllText(path)));
                }
                else
                {
                    if (id == Plates.Recipe)
                    {
                        var path = System.IO.Path.Combine(Plates.FolderPath, session + ".json");
                        var plate = System.IO.File.Exists(path)
                            ? Json.Deserialize<PlateRequest>(System.IO.File.ReadAllText(path))
                            : null;
                        if (plate != null)
                            parts = plate.Parts.Concat(plate.Queued.SelectMany(q => q)).ToList();
                    }
                    else
                        parts.Add(new PlatePart { Recipe = id, Spools = PrinterPatch.GroupsOf(id).Select(g => g[0]).ToList() });
                    if (parts.Count == 0 || parts.Any(x => PrintedBox.IsRecipe(x.Recipe) || !Recipe.ContainsKey(x.Recipe)))
                        continue;
                    job.Order = PlateOrder(new List<List<PlatePart>> { parts });
                    Fill(job, new Plan());
                }

                if (job.Output.Count == 0)
                    continue;
                st.Jobs.Insert(0, job);
                prod.Remove(key);
                Log.LogInformation(
                    "xicarus: a print from before the update goes on as a job ({N} parts, {S} s left)",
                    parts.Count,
                    (int)job.Left);
            }
            catch (Exception error)
            {
                // Unavailable or unreadable old plate data must not freeze the entire clock.
                if (MigrationWarnings.Add(id))
                    Log.LogWarning(error, "xicarus: preserving unreadable legacy printer production {Id}", id);
            }
        }
    }

    // in a grid (what lies in a case or the stash), not in a slot and not a round in a magazine
    static bool InGrid(Item i)
    {
        object? at = i.Location.HasValue ? i.Location.Value.Value : null;
        return at is ItemLocation;
    }

    static string NewId() => new MongoId().ToString();

    // ---------------------------------------------------------------- what the player has
    sealed class Spool
    {
        public string Tpl = "";
        public double Grams;
        public Item? Item; // in the stash
        public HideoutItem? Loaded; // in the printer
        public HideoutSlot? Slot;
        public bool Box; // in the dry box
    }

    sealed class Stock
    {
        public readonly List<Spool> Spools = new();
        public readonly Dictionary<string, List<Item>> Loose = new();
        public readonly Dictionary<string, List<Item>> Kids = new();
        public readonly HashSet<string> Everything = new(); // templates anywhere on the profile: design files
        public double Grams(string tpl) => Spools.Where(s => s.Tpl == tpl).Sum(s => s.Grams);
        public int Count(string tpl) => Loose.TryGetValue(tpl, out var items) ? items.Sum(Stack) : 0;
    }

    static int Stack(Item i) => (int)Math.Max(1, i.Upd?.StackObjectsCount ?? 1);
    static double GramsOn(Upd? u) => u?.Resource?.Value is { } v ? double.IsFinite(v) ? Math.Clamp(v, 0, Full) : 0 : Full; // no amount written: a new, full spool

    static Stock Look(PmcData pmc, PrinterState? st = null, bool pinned = false)
    {
        var stock = new Stock();
        foreach (var slot in SpoolSlots(pmc, st))
            foreach (var i in slot.Items ?? new())
                if (Filament.ContainsKey(i.Template.ToString()))
                    stock.Spools.Add(new Spool
                    {
                        Tpl = i.Template.ToString(),
                        Grams = GramsOn(i.Upd),
                        Loaded = i,
                        Slot = slot,
                        Box = ReferenceEquals(slot, st?.DryBox)
                    });
        var items = pmc.Inventory?.Items ?? new();
        var byId = new Dictionary<string, Item>();
        var ambiguous = new HashSet<MongoId>();
        foreach (var i in items)
        {
            if (i == null || i.Id.IsEmpty || !byId.TryAdd(i.Id.ToString(), i))
            {
                if (i != null)
                    ambiguous.Add(i.Id);
                continue;
            }

            if (i.ParentId != null)
            {
                if (!stock.Kids.TryGetValue(i.ParentId, out var itemsL))
                    stock.Kids[i.ParentId] = itemsL = new();
                itemsL.Add(i);
            }
        }

        var stash = pmc.Inventory?.Stash?.ToString();
        if (stash == null)
            return stock;
        // loose in the stash: in its grid, or in the grid of something that itself lies loose there and is not a secure
        // container.
        // A part on a gun sits in a slot, not in a grid, and what the character wears or carries hangs on the equipment.
        var known = new Dictionary<string, bool>();
        bool Loose(Item i, int depth)
        {
            if (depth > 40 || i.ParentId == null)
                return false;
            if (i.ParentId == stash)
                return true;
            if (known.TryGetValue(i.Id.ToString(), out var k))
                return k;
            var ok = InGrid(i)
                && byId.TryGetValue(i.ParentId, out var up)
                && !(Templates.Items.TryGetValue(up.Template, out var templateItem) && templateItem.Parent == SecureContainer)
                && Loose(up, depth + 1);
            return known[i.Id.ToString()] = ok;
        }

        foreach (var i in items)
        {
            if (i == null
                || i.Id.IsEmpty
                || ambiguous.Contains(i.Id)
                || (st is RetainedState safe && safe.HeldIds.Contains(i.Id.ToString())))
            {
                if (i != null && Plates.IsDesign(i.Template.ToString()))
                    WarnOnce(pmc, "a design drive", "Its item identity is missing or ambiguous. The drive is still in inventory.");
                continue;
            }

            if (Plates.IsDesign(i.Template.ToString())
                && (!Templates.Items.ContainsKey(i.Template) || (i.Upd?.StackObjectsCount ?? 1) != 1))
            {
                WarnOnce(pmc, "a design drive", "Its item template or stack is invalid. The drive is still in inventory.");
                continue;
            }

            stock.Everything.Add(i.Template.ToString());
            if (i.Upd?.PinLockState == PinLockState.Locked
                || (i.Upd?.PinLockState == PinLockState.Pinned && !pinned)
                || !Loose(i, 0))
                continue; // the player set it aside
            var tpl = i.Template.ToString();
            if (Filament.ContainsKey(tpl))
            {
                stock.Spools.Add(new Spool { Tpl = tpl, Grams = GramsOn(i.Upd), Item = i });
                continue;
            }

            if (!stock.Loose.TryGetValue(tpl, out var itemsL))
                stock.Loose[tpl] = itemsL = new();
            itemsL.Add(i);
        }

        // what was not found in raid goes first: found in raid things are wanted by quests
        foreach (var itemsL in stock.Loose.Values)
            itemsL.Sort((a, b) => (a.Upd?.SpawnedInSession == true).CompareTo(b.Upd?.SpawnedInSession == true));
        return stock;
    }

    // ---------------------------------------------------------------- the plan of a job: what it takes, before anything is taken
    sealed class Plan
    {
        public readonly Dictionary<string, double> Need = new(); // filament -> grams
        public readonly List<(Spool spool, double grams)> Filament = new();
        public readonly Dictionary<string, int> Hardware = new();
        public readonly List<(Item item, int count)> HardwareItems = new();
        public readonly Dictionary<(int build, int node), Item> Bought = new();
        public readonly Dictionary<string, List<Item>> Cut = new(); // that part's id -> a copy of it and the rounds in it
        public readonly List<string> Missing = new(), Have = new();
        public double Seconds, Grams;
        public string? Error; // the first thing in the way
        public string Kind = "";
    }

    // what each of a part's filaments weighs: the body, then the grip panels
    static double Share(string recipe, int colours, int which)
        => Math.Ceiling(PrinterPatch.GramsOf(recipe)
            * (colours < 2
                ? 1.0
                : ByRecipe.TryGetValue(recipe, out var productData)
                    ? which == 0 ? 1 - productData.q : productData.q
                    : 1.0 / colours));

    // a printed part whose filament is left open takes the first of its own that is enough for all of them, else the one with
    // most
    static void Settle(PrintOrder order, Stock stock, bool hasDryBox)
    {
        var open = order.Builds.SelectMany(b => b).Where(n => n.Recipe != null && n.Spools == null).ToList();
        if (open.Count == 0)
            return;
        var need = new Dictionary<string, double>();
        foreach (var printNode in open)
        {
            var groups = PrinterPatch.GroupsOf(printNode.Recipe!);
            for (var i = 0; i < groups.Length; i++)
            {
                var k = string.Join('|', groups[i]);
                need[k] = need.GetValueOrDefault(k) + Share(printNode.Recipe!, groups.Length, i);
            }
        }

        var pick = need.Keys.ToDictionary(k => k, k =>
        {
            var all = k.Split('|');
            var can = all.Where(t => hasDryBox || Filament.TryGetValue(t, out var filamentData) && filamentData.x == 0).DefaultIfEmpty(all[0]).ToList();
            return can.FirstOrDefault(t => stock.Grams(t) >= need[k] * Math.Max(1, order.Count))
                ?? can.OrderByDescending(stock.Grams).First();
        });
        foreach (var printNode in open)
            printNode.Spools = PrinterPatch.GroupsOf(printNode.Recipe!).Select(g => pick[string.Join('|', g)]).ToList();
    }

    static double Speed(PmcData pmc, double seconds)
    {
        if (Profiles.IsDeveloperAccount(pmc.Id!.Value))
            return Math.Min(seconds, 40);
        var skill = Helper.GetSkillProductionTimeReduction(
            pmc,
            seconds,
            SkillTypes.Crafting,
            Globals.Configuration.SkillsSettings.Crafting.ProductionTimeReductionPerLevel);
        return Math.Max(5, Math.Round((seconds - skill) * (Level(pmc) >= 4 ? Fast : 1)));
    }

    // Resolve printed carton labels through the shipped item locale. Quantities
    // and names can change with item data without a client or server rebuild.
    static string TileLabel(TileData tile)
    {
        if (tile.nodes.Count == 1
            && tile.nodes[0].f is { } family
            && Family.TryGetValue(family, out var entries)
            && entries.Count != 0
            && PrintedBox.IsRecipe(entries[0].r))
        {
            string title = LocaleName(entries[0].t);
            if (title != entries[0].t && !string.IsNullOrWhiteSpace(title))
                return title;
        }

        return tile.n;
    }

    static string Name(string tpl) => Filament.TryGetValue(tpl, out var filamentData) ? filamentData.n : LocaleName(tpl);
    static readonly Dictionary<string, string> Named = new();
    public static Func<string, string?> Locale = _ => null;
    static string LocaleName(string tpl)
        => Named.TryGetValue(tpl, out var name) ? name : Named[tpl] = Locale(tpl + " Name") ?? tpl;

    static Plan Make(PmcData pmc, PrintOrder order, Stock stock, PrinterState st, bool useStash)
    {
        var level = Level(pmc);
        var plan = new Plan();
        void Stop(string kind, string why)
        {
            if (plan.Error == null)
            {
                plan.Error = why;
                plan.Kind = kind;
            }
        }

        var modules = Fitted(pmc, st);
        Settle(order, stock, (modules & Dryer) != 0);
        var n = Math.Clamp(order.Count, 1, MaxCount);
        var printed = order.Builds.SelectMany(b => b).Where(x => x.Recipe != null).ToList();
        if (level < 1)
            Stop("level", "Build the 3D printer first");
        if (printed.Count == 0)
        {
            Stop("order", "Nothing to print");
            return plan;
        }

        if (printed.Count * n > MaxParts)
            Stop("order", $"One job holds up to {MaxParts} parts");
        foreach (var x in printed)
        {
            if (!Recipe.ContainsKey(x.Recipe!) || !ByRecipe.TryGetValue(x.Recipe!, out var productData))
            {
                Stop("order", "Unknown print");
                return plan;
            }

            if (PrintedBox.IsRecipe(x.Recipe))
            {
                if (level < 3)
                    Stop("level", "Requires level 3 (dry box)");
                if (x.Tpl != productData.t || x.Parent >= 0 || x.Paint || x.Spools is not ["efb84068944f2fa33a9c89b3"])
                {
                    Stop("order", "Invalid box order");
                    return plan;
                }
            }

            if (x.Spools is not { Count: 1 or 2 } || x.Spools.Any(s => !Filament.ContainsKey(s)))
            {
                Stop("order", "Pick a filament for each color of every part");
                return plan;
            }

            if (!Takes(productData, x.Spools))
            {
                Stop(
                    "order",
                    $"{LocaleName(productData.t)} does not print in {string.Join(" and ", x.Spools.Distinct().Select(Name))}");
                return plan;
            }
        }

        // Every family starts at level one. Check design ownership and the actual spools below.
        foreach (var text in printed.Select(x => Plates.DesignOf(x.Recipe!)).Where(d => d != null).Distinct())
            if (!stock.Everything.Contains(text!))
                Stop("design", $"Needs the {Plates.DesignTitle(text!)}");
        // Separate plates can change spools by hand. Mixed TPU and rigid parts in
        // an ordinary assembly are printed separately. On a hand-built plate every spool counts.
        var needsBox = (modules & Dryer) == 0 && printed.Any(p => p.Spools!.Any(k => Filament[k].x == 1));
        var needsAms = false;
        if ((modules & Feeder) == 0)
        {
            needsAms = printed.Any(p => p.Spools!.Distinct().Skip(1).Any());
            if (order.Kind != "Plate")
                needsAms |= printed.SelectMany(p => p.Spools!).Where(k => Filament[k].soft == 0).Distinct().Skip(1).Any();
            else
            {
                int first = 0;
                foreach (var length in order.Plates)
                {
                    needsAms |= order.Builds
                        .Skip(first)
                        .Take(length)
                        .SelectMany(b => b)
                        .SelectMany(n => n.Spools ?? new())
                        .Distinct()
                        .Skip(1)
                        .Any();
                    first += length;
                }
            }
        }

        if (needsBox)
            Stop("level", "Dry box · level 3");
        else if (needsAms)
            Stop("level", "AMS · level 2");
        foreach (var x in printed)
        {
            for (var i = 0; i < x.Spools!.Count; i++)
                plan.Need[x.Spools[i]] = plan.Need.GetValueOrDefault(x.Spools[i]) + Share(x.Recipe!, x.Spools.Count, i) * n;
            foreach (var(tpl, count)in ByRecipe[x.Recipe!].h)
                plan.Hardware[tpl] = plan.Hardware.GetValueOrDefault(tpl) + count * n;
            plan.Seconds += Recipe[x.Recipe!].ProductionTime * n;
        }

        plan.Grams = plan.Need.Values.Sum();
        foreach (var(tpl, grams)in plan.Need)
        {
            var have = stock.Grams(tpl);
            if (have + 1e-6 < grams)
            {
                Stop(
                    "filament",
                    have < 1
                        ? $"No {Name(tpl)} filament: needs {grams:0} g"
                        : $"Not enough {Name(tpl)} filament: needs {grams:0} g, you have {Math.Floor(have):0} g");
                continue;
            }

            var left = grams;
            // the printer's own spools first, then the stash; the emptiest first
            foreach (var s in stock.Spools
                .Where(s => s.Tpl == tpl && s.Grams > 0)
                .OrderBy(s => s.Loaded == null)
                .ThenBy(s => s.Grams))
            {
                var take = Math.Min(s.Grams, left);
                plan.Filament.Add((s, take));
                left -= take;
                if (left <= 1e-6)
                    break;
            }
        }

        var used = new HashSet<string>();
        foreach (var(tpl, count)in plan.Hardware)
        {
            var left = count;
            foreach (var i in stock.Loose.GetValueOrDefault(tpl) ?? new())
            {
                if (left <= 0)
                    break;
                if (stock.Kids.ContainsKey(i.Id.ToString()))
                    continue;
                var take = Math.Min(left, Stack(i));
                plan.HardwareItems.Add((i, take));
                used.Add(i.Id.ToString());
                left -= take;
            }

            if (left > 0)
                Stop("hardware", $"Missing {LocaleName(tpl)}" + (count > 1 ? $" ({count} needed)" : ""));
        }

        // factory parts: only where they join a printed part, only loose ones, never a gun
        for (var copy = 0; copy < n; copy++)
            for (var b = 0; b < order.Builds.Count; b++)
            {
                var nodes = order.Builds[b];
                for (var k = 0; k < nodes.Count; k++)
                {
                    var x = nodes[k];
                    if (x.Recipe != null || x.Free || !UnderPrint(nodes, k))
                        continue;
                    var at = copy * order.Builds.Count + b;
                    var up = nodes[x.Parent];
                    var joined = up.Recipe != null || up.Free || plan.Bought.ContainsKey((at, x.Parent));
                    var found = useStash && joined && SlotTakes(up.Tpl, x.Slot, x.Tpl)
                        ? stock.Loose.GetValueOrDefault(x.Tpl)?.Where(i => !used.Contains(i.Id.ToString()) && Bare(stock, i))
                            .OrderBy(i => stock.Kids.ContainsKey(i.Id.ToString()))
                            .ThenBy(i => i.Upd?.SpawnedInSession == true)
                            .FirstOrDefault()
                        : null;
                    if (found == null)
                    {
                        plan.Missing.Add(x.Tpl);
                        continue;
                    }

                    used.Add(found.Id.ToString());
                    plan.Bought[(at, k)] = found;
                    var own = new List<Item>
                    {
                        found
                    };
                    own.AddRange(stock.Kids.GetValueOrDefault(found.Id.ToString()) ?? new());
                    plan.Cut[found.Id.ToString()] = Json.Deserialize<List<Item>>(Json.Serialize(own))!;
                    plan.Have.Add(x.Tpl);
                }
            }

        return plan;
    }

    // the filaments a part prints in: its own colours, or any hard one where it has a paint kit
    static bool Takes(ProductData p, List<string> spools)
    {
        var groups = PrinterPatch.GroupsOf(p.r);
        if (spools.Count == groups.Length && spools.Select((s, i) => groups[i].Contains(s)).All(x => x))
            return true;
        return p.k > 0 && spools.Count <= Math.Max(p.k, 1) && spools.All(s => Filament[s].soft == 0 || p.e == 1);
    }

    static bool UnderPrint(List<PrintNode> nodes, int k)
    {
        for (var(i, guard) = (nodes[k].Parent, 0); i >= 0 && i < nodes.Count && guard < 64; i = nodes[i].Parent, guard++)
            if (nodes[i].Recipe != null)
                return true;
        return false;
    }

    // a loose part with nothing on it; rounds in a magazine come along with it
    static bool Bare(Stock stock, Item i)
        => Stack(i) == 1
            && !(Templates.Items.TryGetValue(i.Template, out var templateItem) && templateItem.Properties?.WeapClass != null)
            && (stock.Kids.GetValueOrDefault(i.Id.ToString())?.All(c => c.SlotId == "cartridges") ?? true);

    static bool SlotTakes(string parent, string slot, string child)
    {
        if (!Templates.Items.TryGetValue(new MongoId(parent), out var templateItem))
            return false;
        var slotS = templateItem.Properties?.Slots?.FirstOrDefault(x => x.Name == slot);
        if (slotS == null)
            return false;
        var filters = slotS.Properties?.Filters?.ToList();
        if (filters == null || filters.Count == 0)
            return true;
        return filters.Any(f =>
        {
            var guard = 0;
            for (var id = new MongoId(child); guard++ < 32 && Templates.Items.TryGetValue(id, out var templateItemC); id = templateItemC.Parent)
                if (f.Filter?.Contains(id) == true)
                    return true;
            return false;
        });
    }

    // ---------------------------------------------------------------- what a job makes
    static void Fill(PrintJob job, Plan plan)
    {
        var n = Math.Clamp(job.Order.Count, 1, MaxCount);
        for (var copy = 0; copy < n; copy++)
            for (var b = 0; b < job.Order.Builds.Count; b++)
                Assemble(job, plan, copy * job.Order.Builds.Count + b, job.Order.Builds[b]);
        PrinterPatch.Fit(job.Output);
        job.Missing = plan.Missing.ToList();
        job.Grams = plan.Grams;
    }

    // one build: each printed part on what it hangs on when that is there and takes it, else a piece of its own
    static void Assemble(PrintJob job, Plan plan, int at, List<PrintNode> nodes)
    {
        var made = new Dictionary<int, (List<Item> group, Item item)>();
        for (var k = 0; k < nodes.Count; k++)
        {
            var x = nodes[k];
            var on = x.Parent >= 0 && x.Parent < k && made.TryGetValue(x.Parent, out var up)
                ? up
                : ((List<Item> group, Item item)? )null;
            var room = on is { } o
                && !o.group.Any(i => i.ParentId == o.item.Id.ToString() && i.SlotId == x.Slot)
                && SlotTakes(o.item.Template.ToString(), x.Slot, x.Tpl);
            if (x.Recipe != null)
            {
                var items = Plates.Made(new MongoId(x.Tpl));
                if (PrintedBox.IsRecipe(x.Recipe))
                    PrintedBox.Fill(x.Recipe!, items);
                job.Parts.Add(new JobPart { Recipe = x.Recipe, Spools = x.Spools!.ToList() });
                if (x.Painted is { } paint)
                    foreach (var i in items)
                        job.Paints[i.Id.ToString()] = paint.ToList();
                if (room)
                {
                    Hang(items[0], on!.Value.item, x.Slot);
                    on.Value.group.AddRange(items);
                    made[k] = (on.Value.group, items[0]);
                }
                else
                {
                    job.Output.Add(items);
                    made[k] = (items, items[0]);
                }
            }
            else if (x.Free)
            {
                if (on is not { } p)
                    continue;
                var there = p.group.FirstOrDefault(i => i.ParentId == p.item.Id.ToString() && i.SlotId == x.Slot);
                if (there == null)
                {
                    there = new Item
                    {
                        Id = new MongoId(),
                        Template = new MongoId(x.Tpl),
                        Upd = new Upd
                        {
                            StackObjectsCount = 1
                        }
                    };
                    Hang(there, p.item, x.Slot);
                    p.group.Add(there);
                }

                made[k] = (p.group, there);
            }
            else if (plan.Bought.TryGetValue((at, k), out var item) && on is { } entry)
            {
                // the player's own part, with the rounds in it if it is a magazine: Take removes it from the stash
                var own = plan.Cut[item.Id.ToString()];
                Hang(own[0], entry.item, x.Slot);
                entry.group.AddRange(own);
                foreach (var i in own)
                    if (i.Upd?.SpawnedInSession != true)
                        job.Own.Add(i.Id.ToString());
                made[k] = (entry.group, own[0]);
            }
        }
    }

    static void Hang(Item item, Item on, string slot)
    {
        item.ParentId = on.Id.ToString();
        item.SlotId = slot;
        item.Location = null;
    }

    static void SetGrams(Spool s, double grams)
    {
        var upd = s.Item != null ? s.Item.Upd ??= new Upd
        {
            StackObjectsCount = 1
        }

        : s.Loaded!.Upd ??= new Upd
        {
            StackObjectsCount = 1
        };
        upd.Resource ??= new UpdResource();
        upd.Resource.Value = Math.Round(grams, 3);
    }

    // everything the plan names leaves the stash and the printer's slots, in the answer the game applies
    static void Take(PmcData pmc, MongoId session, Plan plan, ItemEventRouterResponse output)
    {
        foreach (var(spool, grams)in plan.Filament)
        {
            var left = Math.Round(spool.Grams - grams, 3);
            if (left <= 0.0005)
            {
                if (spool.Loaded != null)
                    spool.Slot!.Items = null; // the empty core goes out of the slot
                else
                    Inventory.RemoveItem(pmc, spool.Item!.Id, session, output);
                continue;
            }

            SetGrams(spool, left);
            if (spool.Item != null)
                output.ProfileChanges[session].Items!.ChangedItems!.Add(spool.Item);
        }

        foreach (var(item, count)in plan.HardwareItems)
            Inventory.RemoveItemByCount(pmc, item.Id, count, session, output);
        foreach (var item in plan.Bought.Values)
            Inventory.RemoveItem(pmc, item.Id, session, output);
    }

    // ---------------------------------------------------------------- orders
    static string? Room(PmcData pmc, PrinterState st)
    {
        var max = Waiting.GetValueOrDefault(Math.Clamp(Level(pmc), 1, 4), 1);
        var busy = st.Jobs.Count(j => j.Left > 0);
        return busy >= max + ActiveMax(Level(pmc))
            ? max == 1 ? "One job can wait at this printer level" : $"{max} jobs can wait at this printer level"
            : null;
    }

    static string? Start(PmcData pmc, MongoId session, PrinterState st, PrintOrder order, ItemEventRouterResponse output)
    {
        if (order.Count < 1 || order.Count > MaxCount)
            return $"Print 1 to {MaxCount} at a time";
        var stock = Look(pmc, st);
        var plan = Make(pmc, order, stock, st, st.UseStash && order.Kind == "Print");
        if (plan.Error != null)
            return plan.Error;
        var last = Joins(st, order);
        if (last == null && Room(pmc, st)is { } full)
            return full;
        // the job is made up before anything is taken, so a mistake in here costs nobody anything
        var job = new PrintJob
        {
            Order = order,
            Base = plan.Seconds
        };
        job.Seconds = job.Left = Speed(pmc, plan.Seconds);
        Note(job, plan);
        Fill(job, plan);
        var recent = Copy(order);
        Take(pmc, session, plan, output);
        if (last == null)
            Queue(st, job, Level(pmc));
        else
            Add(last, job);
        SelfLoad(pmc, session, st, job, output);
        // kept for Print again: the same colours, whatever is on the tile by then
        if (Held(st, nameof(PrinterState.Recent)))
            return null;
        st.Recent.RemoveAll(r => Same(r, recent));
        st.Recent.Insert(0, recent);
        if (st.Recent.Count > MaxRecent)
            st.Recent.RemoveRange(MaxRecent, st.Recent.Count - MaxRecent);
        return null;
    }

    static void Queue(PrinterState st, PrintJob job, int level)
    {
        // behind every job that still prints, before the finished ones that wait for room in the stash
        var at = st.Jobs.FindLastIndex(j => j.Left > 0) + 1;
        st.Jobs.Insert(at, job);
        Schedule(st, ActiveMax(level), 0);
    }

    // the same thing in the same colour again goes onto the last waiting job instead of taking a new place
    static PrintJob? Joins(PrinterState st, PrintOrder order)
    {
        if (order.Kind != "Print" || st.Jobs.LastOrDefault(WaitingJob)is not { } last || !Unstarted(last))
            return null;
        var parts = order.Builds.Sum(b => b.Count(n => n.Recipe != null));
        return last.Order.Kind == "Print"
            && last.Order.Count + order.Count <= MaxCount
            && parts * (last.Order.Count + order.Count) <= MaxParts
            && last.Order.Name == order.Name
            && Json.Serialize(last.Order.Builds) == Json.Serialize(order.Builds)
            ? last
            : null;
    }

    static void Add(PrintJob to, PrintJob job)
    {
        to.Order.Count += job.Order.Count;
        to.Seconds += job.Seconds;
        to.Left += job.Left;
        to.Base += job.Base;
        to.Grams += job.Grams;
        to.Parts.AddRange(job.Parts);
        to.Output.AddRange(job.Output);
        foreach (var(id, spools)in job.Paints)
            to.Paints[id] = spools;
        to.Own.AddRange(job.Own);
        to.Missing.AddRange(job.Missing);
        to.TakenSpools.AddRange(job.TakenSpools);
        to.TakenItems.AddRange(job.TakenItems);
    }

    // what the plan takes, written down before it is: the parts as they are now, not as they end up on the gun
    static void Note(PrintJob job, Plan plan)
    {
        foreach (var(spool, grams)in plan.Filament)
        {
            var id = spool.Item?.Id.ToString() ?? spool.Loaded!.Id.ToString();
            job.TakenSpools.Add(new TakenSpool
            {
                Tpl = spool.Tpl,
                From = id,
                Grams = grams,
                Raid = (spool.Item?.Upd ?? spool.Loaded?.Upd)?.SpawnedInSession == true,
                Box = spool.Box
            });
        }

        foreach (var(item, count)in plan.HardwareItems)
        {
            var one = Clone(new List<Item> { item });
            if (count < Stack(item))
            {
                one[0].Id = new MongoId();
                one[0].Upd!.StackObjectsCount = count;
            }

            job.TakenItems.Add(Free(one));
        }

        foreach (var own in plan.Cut.Values)
            job.TakenItems.Add(Free(Clone(own)));
    }

    static List<Item> Clone(List<Item> items) => Json.Deserialize<List<Item>>(Json.Serialize(items))!;
    static List<Item> Free(List<Item> items)
    {
        items[0].ParentId = null;
        items[0].SlotId = null;
        items[0].Location = null;
        return items;
    }

    // ---------------------------------------------------------------- the list: another order, and the way back from a wrong
    // click
    static string? Find(PrinterState st, string id, out PrintJob? job, out List<PrintJob> waiting)
    {
        waiting = st.Jobs.Where(WaitingJob).ToList();
        job = null;
        if (string.IsNullOrEmpty(id) || st.Jobs.Count(j => j.Order.Id == id) != 1)
            return "That job is no longer in the list";
        job = st.Jobs.FirstOrDefault(j => j.Order.Id == id);
        if (job == null)
            return "That job is no longer in the list";
        if (job.Left <= 0)
            return "That job is finished";
        if (!Unstarted(job))
            return "That job is already printing";
        return null;
    }

    static string? Move(PrinterState st, string id, int index)
    {
        if (Find(st, id, out var job, out var waiting)is { } error)
            return error;
        if (index < 0 || index >= waiting.Count || !Unstarted(waiting[index]))
            return "That waiting position is unavailable";
        var at = st.Jobs.FindIndex(WaitingJob);
        st.Jobs.Remove(job!);
        st.Jobs.Insert(at + index, job!);
        return null;
    }

    // filament goes back on the spool it came from, else on a new spool with just that much; parts come back as they were. What
    // finds no room in the stash waits in the list like a finished job
    static string? Cancel(PmcData pmc, MongoId session, PrinterState st, string id, ItemEventRouterResponse output)
    {
        if (Find(st, id, out var job, out _)is { } error)
            return error;
        if (job!.TakenSpools.Count + job.TakenItems.Count == 0)
            return "That job is from before the update and cannot be canceled";
        var back = new PrintJob
        {
            Order = new PrintOrder
            {
                Id = NewId(),
                Name = job.Order.Name,
                Picture = job.Order.Picture,
                Kind = "Return",
                Count = job.Order.Count
            }
        };
        back.Output.AddRange(job.TakenItems);
        var stock = Look(pmc, st);
        foreach (var g in job.TakenSpools.GroupBy(t => t.From))
        {
            var(tpl, grams) = (g.First().Tpl, g.Sum(t => t.Grams));
            var spool = stock.Spools.FirstOrDefault(s => s.Tpl == tpl
                && (s.Item?.Id.ToString() ?? s.Loaded!.Id.ToString()) == g.Key);
            if (spool != null)
            {
                var add = Math.Min(grams, Full - spool.Grams);
                if (add > 0)
                {
                    SetGrams(spool, spool.Grams + add);
                    if (spool.Item != null)
                        output.ProfileChanges[session].Items!.ChangedItems!.Add(spool.Item);
                    grams -= add;
                }
            }

            for (; grams > 0.0005; grams -= Full)
            {
                var item = new Item
                {
                    Id = new MongoId(),
                    Template = new MongoId(tpl),
                    Upd = new Upd
                    {
                        StackObjectsCount = 1,
                        SpawnedInSession = g.All(t => t.Raid),
                        Resource = new UpdResource
                        {
                            Value = Math.Round(Math.Min(grams, Full), 3)
                        }
                    }
                };
                back.Output.Add(new List<Item> { item });
            }
        }

        foreach (var i in back.Output.SelectMany(x => x))
            if (i.Upd?.SpawnedInSession == true)
                back.Raid.Add(i.Id.ToString());
        st.Jobs.Remove(job);
        if (back.Output.Count == 0)
            return null;
        st.Jobs.Add(back);
        Deliver(session, pmc, st, output, back);
        return null;
    }

    static bool Same(PrintOrder a, PrintOrder b)
        => a.Kind == b.Kind && a.Count == b.Count && Json.Serialize(a.Builds) == Json.Serialize(b.Builds);
    static PrintOrder Copy(PrintOrder o)
    {
        var printOrder = Json.Deserialize<PrintOrder>(Json.Serialize(o))!;
        printOrder.Id = NewId();
        return printOrder;
    }

    static PrintOrder PlateOrder(List<List<PlatePart>> plates)
    {
        var order = new PrintOrder
        {
            Id = NewId(),
            Kind = "Plate"
        };
        foreach (var plate in plates)
        {
            order.Plates.Add(plate.Count);
            foreach (var platePart in plate)
            {
                var tpl = Recipe.TryGetValue(platePart.Recipe, out var hideoutProduction)
                    ? hideoutProduction.EndProduct.ToString()
                    : "";
                order.Builds.Add(new()
                {
                    new PrintNode
                    {
                        Tpl = tpl,
                        Recipe = platePart.Recipe,
                        Spools = platePart.Spools.ToList(),
                        Paint = Plates.Custom(platePart)
                    }
                });
            }
        }

        var n = order.Builds.Count;
        order.Picture = n > 0 ? order.Builds[0][0].Tpl : "";
        order.Name = n == 1
            ? LocaleName(order.Picture)
            : plates.Count > 1 ? $"{plates.Count} plates, {n} parts" : $"Plate with {n} parts";
        return order;
    }

    // one order from the game. The answer to the player goes with the next state, never as an error of the event: the game
    // treats a failed event as its own profile out of step.
    public static ItemEventRouterResponse Act(
        MongoId session,
        PmcData pmcData,
        PrinterEventRequest r,
        ItemEventRouterResponse output)
    {
        lock (Gate)
        {
            // the same order come twice (sent again by the game) is carried out once
            if (r.Token != "" && Answer.TryGetValue(session.ToString(), out var before) && before.token == r.Token)
                return output;
            string? error;
            try
            {
                var full = Profiles.GetFullProfile(session);
                var pmc = full.CharacterData!.PmcData!;
                var printerState = StateOf(full);
                Migrate(session, pmc, printerState);
                Advance(pmc, printerState);
                if (Held(printerState, nameof(PrinterState.Jobs)) && r.Do is not ("box" or "unbox" or "buy"))
                    error = "The saved queue needs review. Check your server log.";
                else if (Held(printerState, nameof(PrinterState.Recent)) && r.Do == "again"
                    || Held(printerState, nameof(PrinterState.Lost)) && r.Do == "lost")
                    error = "This saved order is unavailable. Check your server log.";
                else
                    error = r.Do switch
                    {
                        "install" => "Use Upgrade",
                        "print" => TileOrder(full, pmc, printerState, r.Tile, r.Count, r.Colour, out var printOrder)
                            ?? Start(pmc, session, printerState, printOrder!, output),
                        "again" => printerState.Recent.FirstOrDefault(x => x.Id == r.Order)is { } printOrderA
                            ? Start(pmc, session, printerState, Copy(printOrderA), output)
                            : "That job is no longer in the list",
                        "lost" => Lost(pmc, session, printerState, output),
                        "plates" => StartPlates(pmc, session, printerState, r.Plates, output),
                        "recycle" => Recycle(pmc, session, printerState, r.Items, output),
                        "cancel" => Cancel(pmc, session, printerState, r.Order, output),
                        "move" => Move(printerState, r.Order, r.Index),
                        "buy" => Buy(full, pmc, session, printerState, r, output),
                        "box" => BoxIn(pmc, session, printerState, r.Items.Count == 1 ? r.Items[0] : "", output),
                        "unbox" => BoxOut(pmc, session, printerState, output),
                        "deliver" => null,
                        _ => "Unknown order: " + r.Do,
                    };
                if (Level(pmc) < 3 && !Held(printerState, nameof(PrinterState.DryBox)))
                    Unload(pmc, session, printerState, output); // no box any more: its spool comes back as soon as it fits
                // whatever is finished goes along, but never on top of an order: a full stash must not hide its answer
                if (r.Do == "deliver")
                {
                    // named jobs, or all that is finished
                    var ids = r.Order.Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
                    if (ids.Count == 0)
                        Deliver(session, pmc, printerState, output);
                    else
                        foreach (var job in printerState.Jobs.Where(j => ids.Contains(j.Order.Id)).ToList())
                            Deliver(session, pmc, printerState, output, job);
                }
            }
            catch (PausedPrinter pausedPrinter)
            {
                error = pausedPrinter.Message;
            }
            catch (Exception errorE)
            {
                Log.LogError(errorE, "xicarus: printer order {Do}", r.Do);
                error = "The printer could not take that order (see the server log)";
            }

            Answer[session.ToString()] = (r.Token, error);
        }

        return output;
    }

    static string? StartPlates(
        PmcData pmc,
        MongoId session,
        PrinterState st,
        List<List<PlatePart>> plates,
        ItemEventRouterResponse output)
    {
        plates = plates.Where(p => p.Count > 0).ToList();
        if (plates.Count == 0)
            return "The plate is empty";
        if (plates.Count > MaxPlates)
            return $"One job holds up to {MaxPlates} plates";
        return Start(pmc, session, st, PlateOrder(plates), output);
    }

    static string? Lost(PmcData pmc, MongoId session, PrinterState st, ItemEventRouterResponse output)
    {
        if (st.Lost == null)
            return "Nothing printed was lost in the last raid";
        var error = Start(pmc, session, st, Copy(st.Lost), output);
        if (error == null)
            st.Lost = null;
        return error;
    }

    static List<Item> Tree(PmcData pmc, string id)
    {
        var set = new List<Item>
        {
            pmc.Inventory!.Items!.First(i => i.Id.ToString() == id)
        };
        for (var k = 0; k < set.Count; k++)
            set.AddRange(pmc.Inventory.Items!.Where(i => i.ParentId == set[k].Id.ToString()));
        return set;
    }

    static string? Recycle(PmcData pmc, MongoId session, PrinterState st, List<string> ids, ItemEventRouterResponse output)
    {
        if (Level(pmc) < 4)
            return "Recycler · level 4";
        ids = ids.Distinct().ToList();
        var error = Recycler.Check(pmc, ids, out var grams) ?? Room(pmc, st);
        if (error != null)
            return error;
        var taken = ids.Select(id => Free(Clone(Tree(pmc, id)))).ToList();
        foreach (var id in ids)
            Inventory.RemoveItem(pmc, new MongoId(id), session, output);
        var job = new PrintJob
        {
            Order = new PrintOrder
            {
                Id = NewId(),
                Name = "Recycling",
                Kind = "Recycle",
                Picture = Recycler.Spool
            },
            Base = Recycler.SecondsFor(grams),
            Grams = grams,
            TakenItems = taken
        };
        job.Seconds = job.Left = Speed(pmc, job.Base);
        job.Output = Recycler.SpoolsOf(grams);
        Queue(st, job, Level(pmc));
        return null;
    }

    // ---------------------------------------------------------------- finished jobs to the stash
    static bool Fits(MongoId session, List<Item> group)
        => Inventory.CanPlaceItemsInInventory(session, new List<List<Item>> { group });

    static void Deliver(MongoId session, PmcData pmc, PrinterState st, ItemEventRouterResponse output, PrintJob? only = null)
    {
        foreach (var job in st.Jobs.Where(j => j.Left <= 0 && (only == null || j == only)).ToList())
        {
            foreach (var group in job.Output.ToList())
            {
                if (!ValidGroup(group) || group.Any(part => pmc.Inventory!.Items!.Any(x => x.Id == part.Id)))
                {
                    WarnOnce(pmc, "a finished print", "A stored item is invalid or already present. The print has been retained.");
                    continue;
                }

                if (!Fits(session, group))
                    continue;
                Inventory.AddItemsToStash(
                    session,
                    new AddItemsDirectRequest
                    {
                        ItemsWithModsToAdd = new List<List<Item>> { group },
                        FoundInRaid = job.Order.Kind is "Print" or "Plate",
                        UseSortingTable = false,
                        Callback = null
                    },
                    pmc,
                    output);
                if (!group.All(p => pmc.Inventory!.Items!.Any(i => i.Id == p.Id)))
                    continue; // not placed after all: it stays in the job
                job.Output.Remove(group);
                foreach (var i in pmc.Inventory!.Items!.Where(i => i.Upd != null && group.Any(g => g.Id == i.Id)))
                    if (job.Own.Contains(i.Id.ToString()))
                        i.Upd!.SpawnedInSession = false;
                    else if (job.Raid.Contains(i.Id.ToString()))
                        i.Upd!.SpawnedInSession = true;
                Plates.KeepPaints(session.ToString(), job.Paints.Where(p => group.Any(i => i.Id.ToString() == p.Key)));
            }

            if (job.Output.Count > 0)
                continue;
            st.Jobs.Remove(job);
            if (job.Order.Kind == "Return")
                continue; // nothing was made
            foreach (var jobPart in job.Parts)
                st.Printed[jobPart.Recipe] = st.Printed.GetValueOrDefault(jobPart.Recipe) + 1;
            Skills(pmc, st, job);
        }
    }

    // what a hideout craft trains when it is taken (HideoutController.HandleRecipe)
    static void Skills(PmcData pmc, PrinterState st, PrintJob job)
    {
        Profiles.AddSkillPointsToPlayer(
            pmc,
            SkillTypes.HideoutManagement,
            Globals.Configuration.SkillsSettings.HideoutManagement.SkillPointsPerCraft,
            true);
        var craft = job.Order.Name != st.LastName ? Config.CraftingExpAmount : 0;
        st.LastName = job.Order.Name;
        st.CraftSeconds += job.Base;
        if (Config.HoursForSkillCrafting > 0)
        {
            var n = Math.Floor(st.CraftSeconds / Config.HoursForSkillCrafting);
            craft += n;
            st.CraftSeconds -= n * Config.HoursForSkillCrafting;
        }

        if (craft > 0)
            Profiles.AddSkillPointsToPlayer(pmc, SkillTypes.Crafting, craft, true);
    }

    // ---------------------------------------------------------------- where things come from: read from the quests and the
    // traders' stock as the server has them, so no text here can fall behind them
    static readonly Dictionary<string, string?> Sold = new();

    static string TraderName(MongoId id)
        => Locale(id + " Nickname") ?? (Traders.TryGetValue(id, out var trader) ? trader.Base.Nickname : null) ?? "a trader";

    // the quests that hand a design file out
    static Dictionary<string, List<(string name, string trader)>>? given;
    static List<(string name, string trader)> Given(string tpl)
    {
        if (given == null)
        {
            var found = new Dictionary<string, List<(string, string)>>();
            foreach (var quest in Templates.Quests.Values)
                foreach (var when in new[]
                {
                    "Started",
                    "Success"
                }

                )
                    foreach (var reward in quest.Rewards?.GetValueOrDefault(when) ?? new())
                        foreach (var i in reward.Items ?? new())
                        {
                            var text = i.Template.ToString();
                            if (!Plates.IsDesign(text))
                                continue;
                            if (!found.TryGetValue(text, out var entries))
                                found[text] = entries = new();
                            var from = (Locale(quest.Id + " name") ?? "a quest", TraderName(quest.TraderId));
                            if (!entries.Contains(from))
                                entries.Add(from);
                        }

            given = found;
        }

        return given.GetValueOrDefault(tpl) ?? new();
    }

    static List<string> Sources(string tpl)
    {
        var list = Given(tpl).Select(q => $"Quest: {q.name} ({q.trader})").ToList();
        if (Seller(tpl)is { } text)
            list.Add(text);
        list.AddRange(Data.sources.GetValueOrDefault(tpl) ?? new()); // the containers it lies in
        return list;
    }

    const string Fence = "579dc571d53a0658a154fbec"; // his table lists everything he might get, not what he has

    // the cheapest offer for money, by loyalty level first; an offer behind a quest names it
    static string? Seller(string tpl)
    {
        if (Sold.TryGetValue(tpl, out var known))
            return known;
        (int level, double price, string text)? best = null;
        foreach (var(id, trader)in Traders)
            foreach (var i in id.ToString() == Fence ? new() : trader.Assort?.Items ?? new())
            {
                if (i.Template.ToString() != tpl || i.ParentId != "hideout")
                    continue;
                if (trader.Assort!.BarterScheme?.GetValueOrDefault(i.Id)?.FirstOrDefault()is not { Count: 1 } pay
                    || !Money.TryGetValue(pay[0].Template.ToString(), out var unit))
                    continue;
                var level = trader.Assort.LoyalLevelItems?.GetValueOrDefault(i.Id) ?? 1;
                var price = pay[0].Count ?? 0;
                if (best is { } entry && (entry.level, entry.price * 1.0).CompareTo((level, price * unit.rate)) <= 0)
                    continue;
                var quest = trader.QuestAssort?.GetValueOrDefault("success")is { } locks
                    && locks.TryGetValue(i.Id, out var mongoId)
                    ? $", after {Locale(mongoId + " name") ?? "a quest"}"
                    : "";
                best = (
                    level,
                    price * unit.rate,
                    $"{TraderName(id)}, loyalty level {level}, {price.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} {unit.name}{quest}");
            }

        return Sold[tpl] = best?.text;
    }

    static readonly Dictionary<string, (string name, double rate)> Money = new()
    {
        ["5449016a4bdc2d6f028b456f"] = ("roubles", 1),
        ["5696686a4bdc2da3298b456a"] = ("dollars", 140),
        ["569668774bdc2da2298b4568"] = ("euros", 155)
    };

    // ---------------------------------------------------------------- buying what a print is missing
    // The parts, filament and hardware a tile's print would still need, at the traders' real offers as this player has them: the
    // server's own list of a trader's stock for the profile says what is unlocked, its own purchase takes the money, counts the
    // limits, the stock and what was spent. Traders only for now: Source says so, for a flea market offer to stand beside them.
    sealed class Offer
    {
        public string Source = "Trader";
        public string Trader = "", Id = "", Money = "";
        public double Price, Grams = Full; // one unit, in the trader's money; a spool: how much is on it
        public int Level = 1; // the trader loyalty level it needs
        public Offer? Change; // sold for dollars or euros: the offer those are bought from first, for roubles
        public int Left; // stock and buy limit, whichever is less
        public string? Shut; // why the player cannot buy it
        public double Value => Price * (Change?.Price ?? 1);

        public double Cost(int n) => Math.Ceiling(Math.Round(Price * n, 4)); // never less than the trader asks
        public double Roubles(int n) => Change?.Cost((int)Cost(n)) ?? Cost(n); // what the player pays
    }

    sealed class Line
    {
        public string Tpl = "", Kind = ""; // Part, Filament, Hardware
        public double Need, Have; // pieces, or grams of filament
        public readonly List<(Offer offer, int count)> Buy = new();
        public string? Reason; // why some or all of what is missing cannot be bought now
        public double Missing => Math.Max(0, Need - Have);
        public int Count => Buy.Sum(b => b.count);
    }

    const string Roubles = "5449016a4bdc2d6f028b456f";

    // every trader's single items by template. Offers that come with things on them are left out: a print takes bare parts only
    static Dictionary<string, List<(MongoId trader, MongoId id)>>? shelf;
    static Dictionary<string, List<(MongoId trader, MongoId id)>> Shelf()
    {
        if (shelf != null)
            return shelf;
        var made = new Dictionary<string, List<(MongoId trader, MongoId id)>>();
        foreach (var(id, trader)in Traders)
        {
            if (id.ToString() == Fence || trader.Assort?.Items == null)
                continue;
            var loaded = trader.Assort.Items.Where(i => i.ParentId != null).Select(i => i.ParentId!).ToHashSet();
            foreach (var i in trader.Assort.Items)
            {
                if (i.ParentId != "hideout" || loaded.Contains(i.Id.ToString()))
                    continue;
                var tpl = i.Template.ToString();
                if (!made.TryGetValue(tpl, out var entries))
                    made[tpl] = entries = new();
                entries.Add((id, i.Id));
            }
        }

        return shelf = made;
    }

    // the traders as one player finds them, looked up once per answer
    sealed class Market(MongoId session, PmcData pmc)
    {
        readonly Dictionary<string, List<Offer>> offers = new();
        readonly Dictionary<MongoId, Dictionary<MongoId, Item>> open = new();
        double? purse;

        // the roubles a purchase can use, counted as PaymentService does: every stack that is not locked
        public double Purse
            => purse ??= Math.Floor(pmc.Inventory!.Items!.Where(i => i.Template.ToString() == Roubles
                && i.Upd?.PinLockState != PinLockState.Locked).Sum(i => i.Upd?.StackObjectsCount ?? 1));

        Dictionary<MongoId, Item> Open(MongoId trader)
        {
            if (open.TryGetValue(trader, out var lookup))
                return lookup;
            var made = new Dictionary<MongoId, Item>();
            foreach (var i in Assorts.GetAssort(session, trader).Items)
                if (i.ParentId == "hideout")
                    made[i.Id] = i;
            return open[trader] = made;
        }

        public List<Offer> For(string tpl)
        {
            if (offers.TryGetValue(tpl, out var known))
                return known;
            var list = new List<Offer>();
            foreach (var(id, item)in Shelf().GetValueOrDefault(tpl) ?? new())
            {
                var assort = Traders[id].Assort!;
                var offer = new Offer
                {
                    Trader = id.ToString(),
                    Id = item.ToString()
                };
                list.Add(offer);
                var name = TraderName(id);
                if (assort.BarterScheme?.GetValueOrDefault(item)?.FirstOrDefault()is not { Count: 1 } pay
                    || !Money.ContainsKey(pay[0].Template.ToString())
                    || pay[0].Count is not > 0)
                {
                    list.Remove(offer);
                    continue;
                } // only for other items

                (offer.Money, offer.Price) = (pay[0].Template.ToString(), pay[0].Count!.Value);
                var level = offer.Level = assort.LoyalLevelItems?.GetValueOrDefault(item) ?? 1;
                if (offer.Money != Roubles)
                {
                    // dollars and euros are bought first, from the trader that sells them for roubles. The player's own stay
                    // where they are
                    if (Money.ContainsKey(tpl)
                        || (offer.Change = For(offer.Money).FirstOrDefault(c => c.Money == Roubles)) == null)
                    {
                        list.Remove(offer);
                        continue;
                    }
                }

                var info = pmc.TradersInfo?.GetValueOrDefault(id);
                if (info == null || info.Unlocked != true || info.Disabled == true)
                {
                    offer.Shut = $"{name} is locked";
                    continue;
                }

                if ((info.LoyaltyLevel ?? 1) < level)
                {
                    offer.Shut = $"Needs {name} loyalty level {level}";
                    continue;
                }

                if (!Open(id).TryGetValue(item, out var there))
                {
                    var quest = Traders[id].QuestAssort?.Values.Select(q => q.TryGetValue(item, out var x) ? x.ToString() : null).FirstOrDefault(q => q
                        != null);
                    offer.Shut = quest != null
                        ? $"{name} sells it after the quest {Locale(quest + " name") ?? "that unlocks it"}"
                        : $"{name} does not offer it to you";
                    continue;
                }

                if (offer.Change?.Shut != null)
                {
                    offer.Shut = $"{TraderName(new MongoId(offer.Change.Trader))} sells no {Money[offer.Money].name} yet";
                    continue;
                }

                offer.Grams = GramsOn(there.Upd);
                var stock = there.Upd?.StackObjectsCount ?? int.MaxValue;
                if (stock < 1)
                {
                    offer.Shut = $"{name} is sold out until the next restock";
                    continue;
                }

                var limit = there.HasBuyRestrictions()
                    ? TraderInfo.GetAccountTypeAdjustedTraderPurchaseLimit(
                        (double)there.Upd!.BuyRestrictionMax!,
                        pmc.Info!.GameVersion!)
                        - (double)there.Upd.BuyRestrictionCurrent!
                    : int.MaxValue;
                if (limit < 1)
                {
                    offer.Shut = $"Your limit for it at {name} is reached until the next restock";
                    continue;
                }

                offer.Left = (int)Math.Min(stock, limit);
            }

            // what can be bought first, then the cheapest. Of those that cannot, the one with the lowest loyalty level
            return offers[tpl] = list.OrderBy(o => o.Shut != null)
                .ThenBy(o => o.Shut != null ? o.Level : 0)
                .ThenBy(o => o.Value)
                .ThenBy(o => o.Change != null)
                .ToList();
        }
    }

    sealed class Shop
    {
        public readonly List<Line> Lines = new();
        public Market Market = null!;
        public IEnumerable<Line> Of(string what) => Lines.Where(l => what == "all" || l.Tpl == what);
    }

    static Shop ShopFor(Market market, PrintOrder order, Stock stock, Plan plan)
    {
        var shop = new Shop
        {
            Market = market
        };
        var taken = new Dictionary<string, int>();
        Line LineOf(string tpl, string kind)
        {
            var line = shop.Lines.FirstOrDefault(x => x.Tpl == tpl && x.Kind == kind);
            if (line == null)
                shop.Lines.Add(line = new Line { Tpl = tpl, Kind = kind });
            return line;
        }

        // one more of it from the best offer that has one
        Offer? One(Line l)
        {
            string? why = null;
            foreach (var o in market.For(l.Tpl))
            {
                if (o.Shut != null)
                {
                    why ??= o.Shut;
                    continue;
                }

                if (taken.GetValueOrDefault(o.Id) >= o.Left)
                {
                    why ??= $"{TraderName(new MongoId(o.Trader))} has only {o.Left} for you until the next restock";
                    continue;
                }

                taken[o.Id] = taken.GetValueOrDefault(o.Id) + 1;
                var at = l.Buy.FindIndex(b => b.offer.Id == o.Id);
                if (at < 0)
                    l.Buy.Add((o, 1));
                else
                    l.Buy[at] = (o, l.Buy[at].count + 1);
                return o;
            }

            l.Reason ??= why ?? "No trader sells it";
            return null;
        }

        foreach (var(tpl, grams)in plan.Need)
        {
            var line = LineOf(tpl, "Filament");
            (line.Need, line.Have) = (grams, stock.Grams(tpl));
            for (var left = line.Missing; left > 1e-6;)
            {
                if (One(line)is not { Grams: > 0 } offerO)
                    break;
                left -= offerO.Grams;
            }
        }

        foreach (var(tpl, count)in plan.Hardware)
        {
            var line = LineOf(tpl, "Hardware");
            (line.Need, line.Have) = (count, plan.HardwareItems.Where(h => h.item.Template.ToString() == tpl).Sum(h => h.count));
            if (line.Missing <= 0)
                line.Have = Math.Max(line.Have, stock.Count(tpl));
            for (var left = line.Missing; left > 0; left--)
                if (One(line) == null)
                    break;
        }

        // the factory parts in the order the print takes them (Make): one that hangs on a part nobody has would not be used
        var used = plan.HardwareItems.Select(h => h.item.Id.ToString()).ToHashSet();
        var loose = new Dictionary<string, int>();
        for (var copy = 0; copy < Math.Clamp(order.Count, 1, MaxCount); copy++)
            foreach (var nodes in order.Builds)
            {
                var there = new bool[nodes.Count];
                for (var k = 0; k < nodes.Count; k++)
                {
                    var x = nodes[k];
                    if (x.Recipe != null || x.Free)
                    {
                        there[k] = true;
                        continue;
                    }

                    if (!UnderPrint(nodes, k))
                        continue;
                    var line = LineOf(x.Tpl, "Part");
                    line.Need++;
                    if (!SlotTakes(nodes[x.Parent].Tpl, x.Slot, x.Tpl))
                    {
                        line.Reason ??= "Does not fit this print";
                        continue;
                    }

                    if (!there[x.Parent])
                    {
                        line.Reason ??= $"Goes on the {LocaleName(nodes[x.Parent].Tpl)}, which is missing";
                        continue;
                    }

                    if (!loose.TryGetValue(x.Tpl, out var n))
                        n = stock.Loose.GetValueOrDefault(x.Tpl)?.Count(i => !used.Contains(i.Id.ToString()) && Bare(stock, i))
                            ?? 0;
                    if (n > 0)
                    {
                        loose[x.Tpl] = n - 1;
                        line.Have++;
                        there[k] = true;
                    }
                    else
                    {
                        loose[x.Tpl] = 0;
                        there[k] = One(line) != null;
                    }
                }
            }

        return shop;
    }

    static List<(Offer offer, int count)> Purchases(IEnumerable<Line> lines)
        => lines.SelectMany(l => l.Buy).GroupBy(b => b.offer.Id).Select(g => (g.First().offer, g.Sum(b => b.count))).ToList();
    static double Total(IEnumerable<Line> lines) => Purchases(lines).Sum(b => b.offer.Roubles(b.count));

    // what a purchase is, in short: the same offers, numbers and prices give the same stamp. An order carries the one the player
    // saw, so a changed price or stock, or a second click after the first went through, buys nothing
    static string Stamp(IEnumerable<Line> lines)
    {
        var text = string.Join(
            ";",
            lines.SelectMany(l => l.Buy).Select(b => FormattableString.Invariant($"{b.offer.Trader}/{b.offer.Id}x{b.count}@{b.offer.Price:R}{b.offer.Money}{b.offer.Change?.Price:R}")).Order(StringComparer.Ordinal));
        return text == ""
            ? ""
            : Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text)))[..16];
    }

    // the total of some lines. What nobody sells to this player is not in it
    static object? Bill(Shop shop, IEnumerable<Line> of)
    {
        var lines = of.ToList();
        var count = lines.Sum(l => l.Count);
        if (count == 0)
            return null;
        var roubles = Total(lines);
        return D(
            ("count", count),
            ("roubles", roubles),
            ("shortBy", Math.Max(0, roubles - shop.Market.Purse)),
            ("complete", lines.All(l => l.Reason == null)),
            ("stamp", Stamp(lines)));
    }

    // the offer to show beside a part: the best the player can use, else the one that opens first. Null: no trader sells it for
    // money
    static object? Best(Market market, string tpl)
        => market.For(tpl).FirstOrDefault()is not { } offer
            ? null
            : D(
                ("source", offer.Source),
                ("trader", offer.Trader),
                ("name", TraderName(new MongoId(offer.Trader))),
                ("portrait", Traders[new MongoId(offer.Trader)].Base.Avatar),
                ("level", offer.Level),
                ("unlocked", offer.Shut == null),
                ("reason", offer.Shut),
                ("roubles", offer.Roubles(1)));

    static object Show(Shop shop)
        => D(
            ("buy", Bill(shop, shop.Lines)),
            (
                "lines",
                shop.Lines.Select(l => D(
                    ("tpl", l.Tpl),
                    ("kind", l.Kind),
                    ("need", Math.Ceiling(l.Need)),
                    ("have", Math.Floor(l.Have)),
                    ("missing", Math.Ceiling(l.Missing)),
                    ("reason", l.Reason),
                    ("offer", Best(shop.Market, l.Tpl)),
                    ("buy", Bill(shop, new[] { l })),
                    (
                        "from",
                        l.Buy.Select(b => D(
                            ("trader", b.offer.Trader),
                            ("offer", b.offer.Id),
                            ("count", b.count),
                            ("price", b.offer.Price),
                            ("money", b.offer.Money),
                            ("roubles", b.offer.Roubles(b.count)))).ToList()))).ToList()));

    public static string ShopState(MongoId session, PrinterShopRequest r)
    {
        lock (Gate)
        {
            try
            {
                var full = Profiles.GetFullProfile(session);
                if (full?.CharacterData?.PmcData is not { Hideout: not null } pmc)
                    return Json.Serialize(D(("ok", false), ("err", "No profile")))!;
                var printerState = StateOf(full);
                var(market, stock) = (new Market(session, pmc), Look(pmc, printerState));
                var shops = new Dictionary<string, object?>();
                foreach (var tile in r.Tile != "" ? new()
                {
                    r.Tile
                }

                : Data.tiles
                    .Select(t => t.id)
                    .Concat((full.UserBuildData?.WeaponBuilds ?? new()).Select(b => "build:" + b.Id))
                    .ToList())
                {
                    if (ShopOrder(market, stock, full, pmc, printerState, tile, r.Count, r.Colour, out var shop, out var order)is { } error)
                    {
                        if (r.Tile != "")
                            return Json.Serialize(D(("ok", false), ("err", error)))!;
                        continue;
                    }

                    var one = (Dictionary<string, object?>)Show(shop!);
                    if (r.Colour != null)
                        one["nodes"] = Drawn(order!.Builds[0]);
                    shops[tile] = one;
                }

                return Json.Serialize(D(("ok", true), ("roubles", market.Purse), ("shops", shops)))!;
            }
            catch (PausedPrinter pausedPrinter)
            {
                return Json.Serialize(D(("ok", false), ("err", pausedPrinter.Message)))!;
            }
            catch (Exception errorE)
            {
                Log.LogError(errorE, "xicarus: printer shop");
                return Json.Serialize(D(("ok", false), ("err", "The traders' offers could not be read (see the server log)")))!;
            }
        }
    }

    static string? ShopOrder(
        Market market,
        Stock stock,
        SptProfile full,
        PmcData pmc,
        PrinterState st,
        string tile,
        int count,
        string? colour,
        out Shop? shop,
        out PrintOrder? order)
    {
        shop = null;
        order = null;
        if (count < 1 || count > MaxCount)
            return $"Print 1 to {MaxCount} at a time";
        if (TileOrder(full, pmc, st, tile, count, colour, out order)is { } error)
            return error;
        shop = ShopFor(market, order!, stock, Make(pmc, order!, stock, st, true));
        return null;
    }

    static string? Buy(
        SptProfile full,
        PmcData pmc,
        MongoId session,
        PrinterState st,
        PrinterEventRequest r,
        ItemEventRouterResponse output)
    {
        var market = new Market(session, pmc);
        var stockNow = Look(pmc, st);
        if (ShopOrder(market, stockNow, full, pmc, st, r.Tile, r.Count, r.Colour, out var shop, out var selected)is { } error)
            return error;
        if (Make(pmc, selected!, stockNow, st, true)is { Kind: "level", Error: { } blocked })
            return blocked;
        var lines = shop!.Of(r.What == "" ? "all" : r.What).ToList();
        if (lines.All(l => l.Missing <= 0))
            return "Nothing missing";
        if (lines.All(l => l.Buy.Count == 0))
            return lines.FirstOrDefault(l => l.Reason != null)?.Reason ?? "No trader sells it";
        if (r.Stamp == "" || r.Stamp != Stamp(lines))
            return "Price changed";
        if (Total(lines) > market.Purse)
            return "Not enough rubles";
        var buys = Purchases(lines);
        // room for all of it at once, in the stacks the purchase makes, the dollars and euros on their way through as well
        var boxes = new List<List<Item>>();
        void Box(string tpl, double left)
        {
            for (var most = Math.Max(1, Templates.Items[new MongoId(tpl)].Properties?.StackMaxSize ?? 1); left > 0; left -= most)
                boxes.Add(new()
                {
                    new Item
                    {
                        Id = new MongoId(),
                        Template = new MongoId(tpl),
                        Upd = new Upd { StackObjectsCount = Math.Min(left, most) }
                    }
                });
        }

        foreach (var line in lines)
            Box(line.Tpl, line.Count);
        foreach (var(offerO, n)in buys)
            if (offerO.Change != null)
                Box(offerO.Money, offerO.Cost(n));
        if (!Inventory.CanPlaceItemsInInventory(session, boxes))
            return "Stash full";

        // one purchase after another, as if each had been made at the trader's. Should one fail after all, everything is as
        // before
        var undo = Remember(
            full,
            pmc,
            session,
            output,
            buys.Select(b => b.offer).Concat(buys.Where(b => b.offer.Change != null).Select(b => b.offer.Change!)).ToList());
        bool Purchase(Offer o, int count, List<(string id, double count)> pay)
        {
            var warned = output.Warnings?.Count ?? 0;
            Trade.BuyItem(
                pmc,
                new ProcessBuyTradeRequestData
                {
                    Action = "TradingConfirm",
                    Type = "buy_from_trader",
                    TransactionId = new MongoId(o.Trader),
                    ItemId = new MongoId(o.Id),
                    Count = count,
                    SchemeId = 0,
                    SchemeItems = pay.Select(x => new IdWithCount { Id = new MongoId(x.id), Count = x.count }).ToList(),
                },
                session,
                TraderConfig.PurchasesAreFoundInRaid,
                output);
            if ((output.Warnings?.Count ?? 0) <= warned)
                return true;
            Log.LogWarning(
                "xicarus: {Trader} refused a purchase for the printer: {Why}",
                TraderName(new MongoId(o.Trader)),
                output.Warnings![^1].ErrorMessage);
            return false;
        }

        try
        {
            foreach (var(o, count)in buys)
            {
                var pay = new List<(string id, double count)>
                {
                    (Roubles, o.Roubles(count))
                };
                if (o.Change != null)
                {
                    // the dollars or euros for this one, then exactly those stacks to the trader
                    var had = pmc.Inventory!.Items!.Select(i => i.Id).ToHashSet();
                    if (!Purchase(o.Change, (int)o.Cost(count), pay))
                    {
                        undo();
                        return "Purchase failed";
                    }

                    pay = pmc.Inventory.Items!
                        .Where(i => i.Template.ToString() == o.Money && !had.Contains(i.Id))
                        .Select(i => (i.Id.ToString(), i.Upd!.StackObjectsCount!.Value))
                        .ToList();
                }

                if (!Purchase(o, count, pay))
                {
                    undo();
                    return "Purchase failed";
                }
            }

            // the dollars came and went within one answer: the game is told of neither
            var change = output.ProfileChanges[session].Items!;
            var passed = change.NewItems!.Where(i => Money.ContainsKey(i.Template.ToString())).Select(i => i.Id).ToHashSet();
            change.NewItems = change.NewItems!.Where(i => !passed.Contains(i.Id)).ToList();
            change.DeletedItems = change.DeletedItems.Where(i => !passed.Contains(i.Id)).ToList();
        }
        catch (Exception errorE)
        {
            undo();
            Log.LogError(errorE, "xicarus: a purchase for the printer failed");
            return "Purchase failed";
        }

        if (lines.Any(l => l.Kind == "Part"))
            st.UseStash = true; // bought for the next print, so that one takes them
        return null;
    }

    // everything a purchase touches, and the way back to it
    static Action Remember(SptProfile full, PmcData pmc, MongoId session, ItemEventRouterResponse output, List<Offer> offers)
    {
        var items = pmc.Inventory!.Items!;
        var were = items.ToList();
        var stacks = were.Where(i => Money.ContainsKey(i.Template.ToString()) && i.Upd != null).Select(i => (
            i.Upd!,
            i.Upd!.StackObjectsCount)).ToList();
        var level = pmc.Info!.Level;
        var ids = offers.Select(o => new MongoId(o.Trader)).Distinct().ToList();
        var infos = ids.Select(t => (
            pmc.TradersInfo![t],
            pmc.TradersInfo[t].SalesSum,
            pmc.TradersInfo[t].LoyaltyLevel,
            pmc.TradersInfo[t].Standing)).ToList();
        var counts = ids.Select(t => (
            t,
            full.TraderPurchases?.GetValueOrDefault(t)?.ToDictionary(x => x.Key, x => x.Value with { }))).ToList();
        var shelves = offers.Select(o => Traders[new MongoId(o.Trader)].Assort!.Items.FirstOrDefault(i => i.Id.ToString() == o.Id)?.Upd)
            .Where(u => u != null)
            .Select(u => (u!, u!.StackObjectsCount))
            .ToList();
        var change = output.ProfileChanges[session].Items!;
        var(made, changed, gone, warned) = (
            change.NewItems?.ToList(),
            change.ChangedItems?.ToList(),
            change.DeletedItems?.ToList(),
            output.Warnings?.ToList());
        return () =>
        {
            items.Clear();
            items.AddRange(were);
            foreach (var(upd, n)in stacks)
                upd.StackObjectsCount = n;
            foreach (var(upd, n)in shelves)
                upd.StackObjectsCount = n;
            pmc.Info.Level = level;
            foreach (var(i, sum, loyalty, standing)in infos)
                (i.SalesSum, i.LoyaltyLevel, i.Standing) = (sum, loyalty, standing);
            foreach (var(mongoId, lookup)in counts)
                if (full.TraderPurchases != null)
                {
                    if (lookup == null)
                        full.TraderPurchases.Remove(mongoId);
                    else
                        full.TraderPurchases[mongoId] = lookup;
                }

            (change.NewItems, change.ChangedItems, change.DeletedItems, output.Warnings) = (
                made,
                changed,
                gone ?? [],
                warned ?? []);
        };
    }

    // ---------------------------------------------------------------- tiles and colours
    sealed class Choice
    {
        public string Id = "";
        public string Name = "";
        public List<string> Spools = new();
        public int Level = 1;
        public bool Painted;
        public Dictionary<int, (ProductData p, List<string> spools, bool paint, List<string>? look)> Parts = new();
        public List<string> Look = new(); // what its swatches show, where that is not the spools' own color
    }

    static readonly Dictionary<string, List<Choice>> Cached = new();

    static bool Soft(string f) => Family[f].All(p => PrinterPatch.GroupsOf(p.r).All(g => g.All(s => Filament[s].soft == 1)));

    // every colour a set of printed parts can take: a filament all of them print in (TPU parts keep their own), then the looks: a
    // filament for the bodies and one for the grip panels. Named ones first, then those the player mixed, and also (asked for)
    static IEnumerable<Choice> Choices(IReadOnlyList<string?> parts, PrinterState st, string? also = null)
    {
        var fixedOnes = Choices(parts);
        if (!fixedOnes.Any(c => c.Look.Count > 0))
            return fixedOnes; // no grip panels anywhere on it
        var mixes = also?.StartsWith("mix:") == true && !st.Mixes.Contains(also) ? st.Mixes.Append(also) : st.Mixes;
        return fixedOnes.Concat(mixes.Select(m => Mixed(parts, m)).OfType<Choice>());
    }

    static Choice? Mixed(IReadOnlyList<string?> parts, string id)
    {
        var keys = id.StartsWith("mix:") ? id[4..].Split('+') : Array.Empty<string>();
        if (keys.Length != 2
            || keys[0] == keys[1]
            || !keys.All(k => Colour.TryGetValue(k, out var filamentData) && filamentData.soft == 0))
            return null;
        var spools = keys.Select(k => Colour[k].t).ToList();
        return Look(parts, id, $"{Colour[keys[0]].n} + {Colour[keys[1]].n}", spools, spools);
    }

    // null: a printed part of it cannot be painted
    static Choice? Look(IReadOnlyList<string?> parts, string id, string name, List<string> spools, List<string> paint)
    {
        var choice = new Choice
        {
            Id = id,
            Name = name,
            Spools = spools.Distinct().ToList(),
            Look = paint,
            Painted = true,
            Level = spools.Any(s => Filament[s].x == 1) ? 3 : spools.Distinct().Count() > 1 ? 2 : 1
        };
        var tones = !paint.SequenceEqual(spools);
        for (var i = 0; i < parts.Count; i++)
        {
            if (parts[i] is not { } text)
                continue;
            var p = Family[text][0];
            if (Soft(text))
                choice.Parts[i] = (p, PrinterPatch.GroupsOf(p.r).Select(g => g[0]).ToList(), false, null);
            else if (p.k > 0)
                choice.Parts[i] = (p, spools.Take(p.k).ToList(), true, tones ? paint.Take(p.k).ToList() : null);
            else
                return null;
        }

        return choice;
    }

    static List<Choice> Choices(IReadOnlyList<string?> parts)
    {
        var key = string.Join('|', parts.Select(p => p ?? ""));
        if (Cached.TryGetValue(key, out var known))
            return known;
        var list = new List<Choice>();
        var hard = parts.Any(f => f != null && !Soft(f));
        var rigid = parts.Any(f => f != null && !Soft(f) && Family[f][0].e == 0);
        foreach (var filamentData in Data.filaments)
        {
            if (filamentData.soft == 1 && rigid)
                continue;
            var choice = new Choice
            {
                Id = filamentData.c,
                Name = filamentData.n,
                Spools =
                {
                    filamentData.t
                },
                Level = filamentData.x == 1 ? 3 : 1
            };
            for (var i = 0; i < parts.Count && choice != null; i++)
            {
                if (parts[i] is not { } text)
                    continue;
                var p = Family[text][0];
                var groups = PrinterPatch.GroupsOf(p.r);
                if (hard && Soft(text))
                    choice.Parts[i] = (p, groups.Select(g => g[0]).ToList(), false, null);
                else if (groups.Length == 1 && groups[0].Contains(filamentData.t))
                    choice.Parts[i] = (p, new() { filamentData.t }, false, null);
                else if (p.k > 0 && (filamentData.soft == 0 || p.e == 1))
                {
                    choice.Parts[i] = (
                        p,
                        p.k > 1 ? new() { filamentData.t, filamentData.t } : new() { filamentData.t },
                        true,
                        null);
                    choice.Painted = true;
                }
                else
                    choice = null!;
            }

            if (choice != null)
                list.Add(choice);
        }

        if (parts.Any(f => f != null && Family[f][0].k > 1))
            foreach (var schemeData in Data.schemes)
                if (Look(parts, "look:" + schemeData.n, schemeData.n, schemeData.s, schemeData.p)is { } look)
                    list.Add(look);
        Cached[key] = list;
        return list;
    }

    static List<PrintNode> Nodes(List<NodeData> nodes, Choice c)
        => nodes.Select((n, i) => n.f != null
            ? new PrintNode
            {
                Tpl = c.Parts[i].p.t,
                Slot = n.s,
                Parent = n.p,
                Recipe = c.Parts[i].p.r,
                Spools = c.Parts[i].spools.ToList(),
                Paint = c.Parts[i].paint,
                Look = c.Parts[i].look
            }
            : new PrintNode { Tpl = n.t!, Slot = n.s, Parent = n.p, Free = n.x == 1 }).ToList();

    static Dictionary<string, double> NeedOf(Choice c)
    {
        var need = new Dictionary<string, double>();
        foreach (var(productData, spools, _, _)in c.Parts.Values)
            for (var i = 0; i < spools.Count; i++)
                need[spools[i]] = need.GetValueOrDefault(spools[i]) + Share(productData.r, spools.Count, i);
        return need;
    }

    static double Short(Choice c, Stock stock) => NeedOf(c).Sum(n => Math.Max(0, n.Value - stock.Grams(n.Key)));

    const int MaxMixes = 6;
    const string Plain = "plablack"; // shown when the player has no filament at all: cheap, sold from the start, any printer takes it

    // the colour the player set, else one there is enough of: what is loaded in the printer first, then one the parts have
    // items for, then whichever is most
    static Choice Pick(List<Choice> choices, string? set, Stock stock, int modules, bool explicitRequest = false)
    {
        // Auto can recover from a remembered level-two choice. Never substitute an
        // explicitly requested material. Make will explain a locked selection before spending.
        if (set != null
            && choices.FirstOrDefault(c => c.Id == set)is { } chosen
            && (explicitRequest || ModuleReason(chosen.Spools, modules) == null))
            return chosen;
        double Have(Choice c) => c.Spools.Min(stock.Grams);
        bool InPrinter(Choice c) => c.Spools.All(t => stock.Spools.Any(s => s.Loaded != null && s.Tpl == t && s.Grams > 0));
        var can = choices.Where(c => ModuleReason(c.Spools, modules) == null).DefaultIfEmpty(choices[0]).ToList();
        return can.Where(c => Short(c, stock) <= 0)
                .OrderByDescending(InPrinter)
                .ThenBy(c => c.Painted)
                .ThenByDescending(Have)
                .FirstOrDefault()
            ?? can.OrderByDescending(Have)
                .ThenBy(c => c.Painted)
                .ThenBy(c => c.Id == Plain ? 0 : c.Id == "recycled" ? 2 : 1)
                .First();
    }

    // the weapon builds saved in the game, as tiles of their own
    static IEnumerable<(string id, string name, string picture, List<PrintNode> nodes)> Saved(SptProfile full, string session)
    {
        Dictionary<string, List<string>>? paints = null;
        foreach (var b in full.UserBuildData?.WeaponBuilds ?? new())
        {
            if (b.Items == null || !b.Items.Any(i => ByTpl.ContainsKey(i.Template.ToString())))
                continue;
            paints ??= Plates.PaintsOf(session);
            var nodes = FromItems(b.Items, _ => true, paints);
            if (nodes.Any(n => n.Recipe != null))
                yield return ("build:" + b.Id, b.Name ?? "Build", b.Items[0].Template.ToString(), nodes);
        }
    }

    // items as nodes, parents first
    static List<PrintNode> FromItems(List<Item> items, Func<Item, bool> with, Dictionary<string, List<string>> paints)
    {
        var ids = items.Select(i => i.Id.ToString()).ToHashSet();
        var place = new Dictionary<string, int>();
        var nodes = new List<PrintNode>();
        void Walk(Item i, int parent)
        {
            var tpl = i.Template.ToString();
            var here = -1;
            if (with(i) && Templates.Items.ContainsKey(i.Template))
            {
                var printNode = new PrintNode
                {
                    Tpl = tpl,
                    Slot = i.SlotId ?? "",
                    Parent = parent
                };
                if (ByTpl.TryGetValue(tpl, out var productData))
                {
                    printNode.Recipe = productData.r;
                    if (paints.TryGetValue(i.Id.ToString(), out var texts)
                        && texts.Select(x => x.Split('#')[0]).ToList()is { } plain
                        && plain.All(Filament.ContainsKey)
                        && Takes(productData, plain))
                    {
                        printNode.Spools = plain;
                        printNode.Paint = true;
                        if (texts.Any(x => x.Contains('#')))
                            printNode.Look = texts.ToList();
                    }
                }
                else if (PrinterPatch.BuiltInPart(tpl)
                    || (parent >= 0
                        && PrinterPatch.Fitted.TryGetValue(nodes[parent].Tpl, out var fit)
                        && fit.Any(f => f.tpl == tpl)))
                    printNode.Free = true;
                nodes.Add(printNode);
                here = nodes.Count - 1;
            }

            foreach (var item in items.Where(c => c.ParentId == i.Id.ToString()
                && c.SlotId != "cartridges"
                && c.SlotId != "patron_in_weapon"
                && !InGrid(c)))
                Walk(item, here);
        }

        foreach (var i in items.Where(i => i.ParentId == null || !ids.Contains(i.ParentId)))
            Walk(i, -1);
        return nodes;
    }

    static string? TileOrder(
        SptProfile full,
        PmcData pmc,
        PrinterState st,
        string id,
        int count,
        string? once,
        out PrintOrder? order)
    {
        order = null;
        var colour = string.IsNullOrEmpty(once) ? st.Colours.GetValueOrDefault(id) : once;
        var stock = Look(pmc, st);
        if (id.StartsWith("build:"))
        {
            var entry = Saved(full, full.ProfileInfo!.ProfileId.ToString()!).FirstOrDefault(x => x.id == id);
            if (entry.nodes == null)
                return "That build is no longer saved";
            order = new PrintOrder
            {
                Id = NewId(),
                Name = entry.name,
                Picture = entry.picture,
                Count = count,
                Builds =
                {
                    Coloured(entry.nodes, colour, st, out var all)
                }
            };
            order.Colour = all.FirstOrDefault(x => x.Id == colour)?.Name ?? "As saved";
            return null;
        }

        var tileData = Data.tiles.FirstOrDefault(x => x.id == id);
        if (tileData == null)
            return "Unknown print";
        var choice = Pick(
            Choices(tileData.nodes.Select(n => n.f).ToList(), st, colour).ToList(),
            colour,
            stock,
            Fitted(pmc, st),
            !string.IsNullOrEmpty(once));
        if (!string.IsNullOrEmpty(once) && choice.Id != once)
            return $"{tileData.n} does not print in that color";
        var nodes = Nodes(tileData.nodes, choice);
        order = new PrintOrder
        {
            Id = NewId(),
            Name = TileLabel(tileData),
            Picture = nodes[0].Tpl,
            Count = count,
            Colour = choice.Name,
            Builds =
            {
                nodes
            }
        };
        return null;
    }

    // a saved build in another colour; "saved" or none: as it was built
    static List<PrintNode> Coloured(List<PrintNode> nodes, string? colour, PrinterState st, out List<Choice> choices)
    {
        choices = Choices(nodes.Select(n => n.Recipe != null ? ByRecipe[n.Recipe].f : null).ToList(), st, colour).ToList();
        var c = colour == null || colour == "saved" ? null : choices.FirstOrDefault(x => x.Id == colour);
        if (c == null)
            return nodes;
        return nodes.Select((n, i) => c.Parts.TryGetValue(i, out var entry)
            ? n with
            {
                Tpl = entry.p.t,
                Recipe = entry.p.r,
                Spools = entry.spools.ToList(),
                Paint = entry.paint,
                Look = entry.look
            }
            : n).ToList();
    }

    // ---------------------------------------------------------------- lost in a raid
    // the character's gear before the server takes over what came back
    public static void BeforeRaidEnd(SptProfile fullServerProfile, out List<Item>? __state)
    {
        try
        {
            __state = Paused(fullServerProfile) ? null : Gear(fullServerProfile?.CharacterData?.PmcData);
        }
        catch (Exception)
        {
            __state = null;
            WarnOnce(fullServerProfile, "lost print history", "The equipment snapshot was unavailable.");
        }
    }

    static List<Item>? Gear(PmcData? pmc)
    {
        if (pmc?.Inventory?.Items == null || pmc.Inventory.Equipment is not { } root)
            return null;
        var kids = pmc.Inventory.Items.Where(i => i.ParentId != null).ToLookup(i => i.ParentId!);
        var list = new List<Item>();
        var todo = new Stack<string>();
        var seen = new HashSet<string>();
        todo.Push(root.ToString());
        while (todo.Count > 0)
        {
            var id = todo.Pop();
            if (!seen.Add(id))
                throw new InvalidOperationException("Ambiguous equipment tree");
            foreach (var i in kids[id])
            {
                list.Add(i);
                todo.Push(i.Id.ToString());
            }
        }

        return Json.Deserialize<List<Item>>(Json.Serialize(list));
    }

    public static void AfterRaidEnd(SptProfile fullServerProfile, EndLocalRaidRequestData request, List<Item>? __state)
    {
        try
        {
            if (__state == null || Gear(fullServerProfile?.CharacterData?.PmcData)is not { } after)
                return;
            lock (Gate)
            {
                var sent = (request?.TransferItems?.Values ?? Enumerable.Empty<IEnumerable<Item>>())
                    .SelectMany(x => x)
                    .Select(i => i.Id.ToString())
                    .ToHashSet();
                Missed(fullServerProfile!, __state, after, sent);
            }
        }
        catch (Exception)
        {
            WarnOnce(fullServerProfile, "lost print history", "The equipment snapshot was unavailable.");
        }
    }

    static void Missed(SptProfile full, List<Item> before, List<Item> after, HashSet<string> sent)
    {
        var back = after.Select(i => i.Id.ToString()).ToHashSet();
        var gone = before.Where(i => !back.Contains(i.Id.ToString()) && !sent.Contains(i.Id.ToString())).ToList();
        var lost = new HashSet<string>();
        foreach (var g in gone.Where(i => ByTpl.ContainsKey(i.Template.ToString())).GroupBy(i => i.Template.ToString()))
            // by number as well, in case the game gave something it brought back a new id
            foreach (var i in g.Take(Math.Max(
                0,
                before.Count(x => x.Template.ToString() == g.Key) - after.Count(x => x.Template.ToString() == g.Key))))
                lost.Add(i.Id.ToString());
        if (lost.Count == 0)
            return;
        var byId = gone.ToDictionary(i => i.Id.ToString());
        static bool Mod(Item i) => i.SlotId?.StartsWith("mod_") == true;
        var tops = new List<Item>();
        foreach (var id in lost)
        {
            var i = byId[id];
            while (Mod(i) && i.ParentId != null && byId.TryGetValue(i.ParentId, out var up))
                i = up;
            if (!tops.Contains(i))
                tops.Add(i);
        }

        var paints = Plates.PaintsOf(full.ProfileInfo!.ProfileId.ToString()!);
        var order = new PrintOrder
        {
            Id = NewId()
        };
        foreach (var top in tops)
        {
            var set = new List<Item>
            {
                top
            };
            for (var k = 0; k < set.Count; k++)
                set.AddRange(gone.Where(i => i.ParentId == set[k].Id.ToString() && Mod(i)));
            var nodes = FromItems(set, i => lost.Contains(i.Id.ToString()) || !ByTpl.ContainsKey(i.Template.ToString()), paints);
            if (nodes.Any(n => n.Recipe != null))
                order.Builds.Add(nodes);
        }

        if (order.Builds.Count == 0)
            return;
        var names = order.Builds.Select(b => LocaleName(b.First(n => n.Recipe != null).Tpl)).ToList();
        order.Name = names.Count == 1 ? names[0] : $"Lost in the last raid ({names.Count})";
        order.Picture = order.Builds[0].First(n => n.Recipe != null).Tpl;
        var state = StateOf(full);
        if (!Held(state, nameof(PrinterState.Lost)))
            state.Lost = order;
    }

    // ---------------------------------------------------------------- what the menu shows
    static Dictionary<string, object?> D(params (string k, object? v)[] x) => x.ToDictionary(p => p.k, p => p.v);

    public static string State(MongoId session, PrinterStateRequest r)
    {
        lock (Gate)
        {
            try
            {
                var full = Profiles.GetFullProfile(session);
                if (full?.CharacterData?.PmcData is not { Hideout: not null } pmc)
                    return Json.Serialize(D(("ok", false), ("err", "No profile")))!;
                var st = StateOf(full);
                Migrate(session, pmc, st);
                Advance(pmc, st);
                var level = Level(pmc);
                var active = st.Jobs.Count(j => j.Printer > 0);
                bool fits = false, stuck = false;
                foreach (var items in st.Jobs.Where(j => j.Left <= 0).SelectMany(j => j.Output))
                    if (Fits(session, items))
                        fits = true;
                    else
                        stuck = true;
                Answer.TryGetValue(session.ToString(), out var answer);
                var lookup = D(
                    ("ok", true),
                    ("level", level),
                    ("powered", Powered(pmc)),
                    ("speed", Powered(pmc) ? 1.0 : Hideout.Settings.GeneratorSpeedWithoutFuel ?? 1.0),
                    ("waitingMax", level < 1 ? 0 : Waiting.GetValueOrDefault(Math.Clamp(level, 1, 4), 1)),
                    ("waitingNow", st.Jobs.Count(WaitingJob)),
                    ("activeMax", ActiveMax(level)),
                    ("activeNow", active),
                    ("deliver", fits),
                    ("stashFull", stuck),
                    ("token", answer.token),
                    ("error", answer.error),
                    ("jobs", st.Jobs.Select(j => Show(st, j)).ToList()),
                    (
                        "slots",
                        (Area(pmc)?.Slots ?? new()).Select((s, i) => D(
                            ("i", s.LocationIndex),
                            ("id", s.Items?.FirstOrDefault()?.Id.ToString()),
                            ("tpl", s.Items?.FirstOrDefault()?.Template.ToString()),
                            ("grams", s.Items?.FirstOrDefault()is { } hideoutItem ? GramsOn(hideoutItem.Upd) : 0.0))).ToList()));
                if (st is RetainedState held)
                {
                    lookup["heldJobs"] = held.Rows.Count;
                    lookup["heldFields"] = held.Fields.Keys.ToArray();
                    lookup["notice"] = "Some printer records were kept aside. Check the server log and a profile backup.";
                }

                PublishPour(pmc, st, lookup);
                PublishBox(pmc, st, r.Full ? Look(pmc) : null, lookup);
                if (r.Full)
                    Everything(session, full, pmc, st, lookup);
                else
                    Equipment(lookup, session, pmc, st, null);
                return Json.Serialize(lookup)!;
            }
            catch (PausedPrinter pausedPrinter)
            {
                return Json.Serialize(D(("ok", false), ("err", pausedPrinter.Message)))!;
            }
            catch (Exception errorE)
            {
                Log.LogError(errorE, "xicarus: printer state");
                return Json.Serialize(D(("ok", false), ("err", "The printer's data could not be read (see the server log)")))!;
            }
        }
    }

    // the colour's name for a job in the list: what the tile was set to, else its filaments
    static string ColourOf(PrintOrder o)
    {
        if (o.Colour != "")
            return o.Colour;
        var names = o.Builds
            .SelectMany(b => b)
            .SelectMany(n => n.Spools ?? new())
            .Distinct()
            .Where(Filament.ContainsKey)
            .Select(Name)
            .ToList();
        return names.Count > 2 ? $"{names.Count} colors" : string.Join(" and ", names);
    }

    // a build as the menu draws it: the whole gun, in its colors
    static object Drawn(List<PrintNode> nodes)
        => nodes.Select(n => D(("tpl", n.Tpl), ("slot", n.Slot), ("parent", n.Parent), ("spools", n.Painted))).ToList();

    // how many of a tile lie loose in the stash: whole guns with the same printed parts on them, or the bare part
    static int Owned(Stock stock, List<PrintNode> nodes)
    {
        if (nodes.Count == 1 && PrintedBox.IsRecipe(nodes[0].Recipe))
            return stock.Count(nodes[0].Tpl);
        string? Family(string tpl) => ByTpl.TryGetValue(tpl, out var productData) ? productData.f : null;
        var root = Family(nodes[0].Tpl);
        if (root == null)
            return 0;
        var parts = nodes.Skip(1).Select(n => Family(n.Tpl)).Where(f => f != null).ToHashSet();
        IEnumerable<Item> Under(Item item)
        {
            var seen = new HashSet<MongoId>
            {
                item.Id
            };
            var pending = new Stack<Item>();
            pending.Push(item);
            while (pending.TryPop(out var part))
                if (stock.Kids.TryGetValue(part.Id.ToString(), out var kids))
                    foreach (var child in kids)
                        if (child.SlotId != "cartridges" && seen.Add(child.Id))
                        {
                            yield return child;
                            pending.Push(child);
                        }
        }

        return stock.Loose
            .Where(x => Family(x.Key) == root)
            .SelectMany(x => x.Value)
            .Count(i => nodes.Count > 1 ? parts.IsSubsetOf(Under(i).Select(c => Family(c.Template.ToString()))) : !Under(i).Any());
    }

    static object Show(PrinterState st, PrintJob j)
        => D(
            ("printer", j.Printer),
            ("bed", j.Bed),
            ("ended", j.Ended),
            ("nodes", j.Order.Builds.Count == 1 ? Drawn(j.Order.Builds[0]) : null),
            ("colour", ColourOf(j.Order)),
            ("waiting", Find(st, j.Order.Id, out _, out _) == null),
            ("canCancel", Find(st, j.Order.Id, out _, out _) == null && j.TakenSpools.Count + j.TakenItems.Count > 0),
            ("id", j.Order.Id),
            ("name", j.Order.Name),
            ("picture", j.Order.Picture),
            ("kind", j.Order.Kind),
            ("count", j.Order.Count),
            ("seconds", j.Seconds),
            ("left", j.Left),
            ("grams", j.Grams),
            ("parts", j.Parts),
            ("plates", j.Order.Plates),
            ("missing", j.Missing.Distinct().ToList()),
            ("missingCount", j.Missing.Count),
            ("spools", j.Parts.SelectMany(p => p.Spools).Distinct().ToList()),
            ("outputs", j.Output.Count));

    static void Everything(MongoId session, SptProfile full, PmcData pmc, PrinterState st, Dictionary<string, object?> o)
    {
        var stock = Look(pmc, st);
        Equipment(o, session, pmc, st, stock);
        var level = Level(pmc);
        var room = Room(pmc, st);
        var market = new Market(session, pmc);
        o["roubles"] = market.Purse;
        o["useStash"] = st.UseStash;
        o["stock"] = stock.Spools
            .Where(s => s.Item != null)
            .Select(s => D(("id", s.Item!.Id.ToString()), ("grams", s.Grams)))
            .ToList();
        o["filaments"] = Data.filaments.Select(f => D(
            ("tpl", f.t),
            ("key", f.c),
            ("name", f.n),
            ("hex", f.h),
            ("fibre", f.x == 1),
            ("grams", Math.Floor(stock.Grams(f.t))),
            ("spools", stock.Spools.Count(s => s.Tpl == f.t)),
            ("seller", Seller(f.t)),
            ("offer", Best(market, f.t)))).ToList();
        var used = new Dictionary<string, Choice>();
        var tiles = new List<object>();
        foreach (var t in Data.tiles)
        {
            var choices = Choices(t.nodes.Select(n => n.f).ToList(), st, st.Colours.GetValueOrDefault(t.id)).ToList();
            var pick = Pick(choices, st.Colours.GetValueOrDefault(t.id), stock, Fitted(pmc, st));
            foreach (var choice in choices)
                used.TryAdd(choice.Id, choice);
            tiles.Add(Tile(
                market,
                pmc,
                st,
                stock,
                room,
                t.id,
                TileLabel(t),
                t.g,
                t.k,
                "",
                Nodes(t.nodes, pick),
                pick.Id,
                choices,
                level,
                c => Nodes(t.nodes, c)));
        }

        foreach (var b in Saved(full, session.ToString()).ToList())
        {
            var set = st.Colours.GetValueOrDefault(b.id);
            var nodes = Coloured(b.nodes, set, st, out var choices);
            foreach (var choice in choices)
                used.TryAdd(choice.Id, choice);
            tiles.Add(Tile(
                market,
                pmc,
                st,
                stock,
                room,
                b.id,
                b.name,
                "My builds",
                "Build",
                b.picture,
                nodes,
                choices.Any(c => c.Id == set) ? set! : "saved",
                choices,
                level,
                c => Coloured(b.nodes, c.Id, st, out _)));
        }

        o["tiles"] = tiles;
        o["colours"] = used.Values.Select(c => D(
            ("id", c.Id),
            ("name", c.Name),
            ("spools", c.Spools),
            ("look", c.Look.Count > 0 ? c.Look : null),
            ("fibre", c.Spools.Any(s => Filament[s].x == 1)))).ToList();
        o["recent"] = st.Recent.Select(x => Repeat(pmc, stock, st, room, x)).ToList();
        o["lost"] = st.Lost == null ? null : Repeat(pmc, stock, st, room, st.Lost);
    }

    static object Repeat(PmcData pmc, Stock stock, PrinterState st, string? room, PrintOrder order)
    {
        var plan = Make(pmc, Copy(order), stock, st, st.UseStash && order.Kind == "Print");
        return D(
            ("id", order.Id),
            ("builds", order.Builds.Select(Drawn).ToList()),
            ("seconds", Speed(pmc, plan.Seconds)),
            ("name", order.Name),
            ("picture", order.Picture),
            ("count", order.Count),
            ("colour", ColourOf(order)),
            ("grams", plan.Grams),
            ("reason", plan.Error ?? (Joins(st, order) != null ? null : room)),
            ("names", order.Builds.Select(b => b.First(n => n.Recipe != null).Tpl).ToList()),
            ("spools", plan.Need.Keys.ToList()));
    }

    static object Tile(
        Market market,
        PmcData pmc,
        PrinterState st,
        Stock stock,
        string? room,
        string id,
        string name,
        string group,
        string kind,
        string picture,
        List<PrintNode> nodes,
        string colour,
        List<Choice> choices,
        int level,
        Func<Choice, List<PrintNode>> variation)
    {
        var order = new PrintOrder
        {
            Name = name,
            Builds =
            {
                nodes
            }
        };
        var plan = Make(pmc, order, stock, st, st.UseStash);
        string? joinId = null;
        var joinMax = 0;
        var joinChoices = new List<string>();
        if (room != null && st.Jobs.LastOrDefault(WaitingJob)is { } last && Unstarted(last) && last.Order.Name == name)
        {
            var extra = Math.Min(MaxCount, MaxParts / Math.Max(1, nodes.Count(n => n.Recipe != null))) - last.Order.Count;
            if (extra > 0)
            {
                if (Joins(st, order) != null)
                {
                    room = null;
                    joinChoices.Add(colour);
                }

                foreach (var choice in choices)
                {
                    if (choice.Id == colour)
                        continue;
                    var other = new PrintOrder
                    {
                        Name = name,
                        Builds =
                        {
                            variation(choice)
                        }
                    };
                    Settle(other, stock, (Fitted(pmc, st) & Dryer) != 0);
                    if (Joins(st, other) != null)
                        joinChoices.Add(choice.Id);
                }

                if (joinChoices.Count > 0)
                {
                    joinId = last.Order.Id;
                    joinMax = extra;
                }
            }
        }

        var printed = nodes.Where(n => n.Recipe != null).ToList();
        var designs = printed.Select(n => Plates.DesignOf(n.Recipe!)).Where(d => d != null).Distinct().ToList();
        // The minimum is for the tile. A chosen color can have a higher requirement.
        var needs = choices.Count == 0 ? 1 : choices.Min(c => c.Level);
        return D(
            ("id", id),
            ("name", name),
            ("group", group),
            ("kind", kind),
            ("picture", picture == "" ? nodes[0].Tpl : picture),
            ("colour", colour),
            (
                "choices",
                choices.Select(c => D(
                    ("id", c.Id),
                    ("level", c.Level),
                    ("reason", ModuleReason(c.Spools, Fitted(pmc, st))),
                    ("missing", Math.Ceiling(Short(c, stock))))).ToList()),
            ("grams", plan.Grams),
            ("seconds", Speed(pmc, plan.Seconds)),
            ("level", needs),
            (
                "designs",
                designs.Select(d => D(
                    ("tpl", d),
                    ("name", Plates.DesignTitle(d!)),
                    ("owned", stock.Everything.Contains(d!)),
                    ("sources", Sources(d!)),
                    ("quests", Given(d!).Select(q => q.name).ToList()),
                    ("places", Data.sources.GetValueOrDefault(d!) ?? new()),
                    ("offer", Best(market, d!)))).ToList()),
            ("locked", level < needs || designs.Any(d => !stock.Everything.Contains(d!))),
            (
                "filament",
                plan.Need.Select(n => D(("tpl", n.Key), ("need", n.Value), ("have", Math.Floor(stock.Grams(n.Key))))).ToList()),
            ("hardware", plan.Hardware.Select(h => D(("tpl", h.Key), ("need", h.Value), ("have", stock.Count(h.Key)))).ToList()),
            (
                "bought",
                plan.Have
                    .Select(t => D(("tpl", t), ("have", true)))
                    .Concat(plan.Missing.Select(t => D(("tpl", t), ("have", false), ("seller", Seller(t)))))
                    .ToList()),
            (
                "parts",
                printed.Select(n => D(
                    ("recipe", n.Recipe),
                    ("tpl", n.Tpl),
                    ("tile", PartTile.GetValueOrDefault(ByRecipe[n.Recipe!].f)),
                    ("grams", PrinterPatch.GramsOf(n.Recipe!)),
                    ("seconds", Speed(pmc, Recipe[n.Recipe!].ProductionTime)))).ToList()),
            ("nodes", Drawn(nodes)),
            ("own", Owned(stock, nodes)),
            ("joinId", joinId),
            ("joinMax", joinMax),
            ("joinColours", joinChoices),
            ("reason", plan.Error ?? room),
            ("why", plan.Error != null ? plan.Kind : room != null ? "full" : null),
            ("shop", Show(ShopFor(market, order, stock, plan))),
            ("favourite", st.Favourites.Contains(id)),
            ("printed", printed.Min(n => st.Printed.GetValueOrDefault(n.Recipe!))));
    }

    public static string Set(MongoId session, PrinterSetRequest r)
    {
        try
        {
            lock (Gate)
            {
                var full = Profiles.GetFullProfile(session);
                if (full == null)
                    return Json.Serialize(D(("ok", false), ("err", "No profile")))!;
                var printerState = StateOf(full);
                if (r.Tile.Length is> 0 and < 200)
                {
                    if (r.Colour is { Length: < 100 } text)
                    {
                        if (text == "")
                            printerState.Colours.Remove(r.Tile);
                        else
                            printerState.Colours[r.Tile] = text;
                        // a look the player mixed goes on the list for every other gun too, the newest first
                        if (text.StartsWith("mix:")
                            && text[4..].Split('+')is { Length: 2 } two
                            && two[0] != two[1]
                            && two.All(Colour.ContainsKey)
                            && !printerState.Mixes.Contains(text))
                        {
                            printerState.Mixes.Insert(0, text);
                            if (printerState.Mixes.Count > MaxMixes)
                                printerState.Mixes.RemoveRange(MaxMixes, printerState.Mixes.Count - MaxMixes);
                        }
                    }

                    if (r.Favourite is { } f)
                    {
                        if (f)
                            printerState.Favourites.Add(r.Tile);
                        else
                            printerState.Favourites.Remove(r.Tile);
                    }
                }

                if (r.UseStash is { } u)
                    printerState.UseStash = u;
                if (r.ForgetLost && !Held(printerState, nameof(PrinterState.Lost)))
                    printerState.Lost = null;
                if (r.ForgetMix is { } gone)
                {
                    printerState.Mixes.Remove(gone);
                    foreach (var tile in printerState.Colours.Where(x => x.Value == gone).Select(x => x.Key).ToList())
                        printerState.Colours.Remove(tile);
                }
            }

            return State(session, new PrinterStateRequest());
        }
        catch (Exception)
        {
            WarnOnce(null, "printer options", "The printer settings were unavailable.");
            return "{\"ok\":false,\"err\":\"Check printer backup\"}";
        }
    }
}
