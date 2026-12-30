using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using BepInEx;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using BepInEx.Unity.IL2CPP.Utils.Collections;
using static UnityEngine.Object;
using BepInEx.Unity.IL2CPP;
using EFT;
using EFT.Communications;
using EFT.Hideout;
using EFT.InventoryLogic;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using Il2CppInterop.Runtime.Injection;
using NativeTask = Il2CppSystem.Threading.Tasks.Task;
using UnityEngine;

namespace XicarusPrinter;

public class PrinterWatch : MonoBehaviour {
    public PrinterWatch(IntPtr ptr) : base(ptr) { }
    void Update() => Plugin.EachFrame();
 }

[BepInPlugin("com.xicarus.spreadthesignal", "xicarus-SpreadTheSignal", "1.0.0")]
public class Plugin : BasePlugin
{

    public const EAreaType Area = (EAreaType)28;
    public const string AreaId = "6b31ff5e55a4db5bee003d28";
    internal static AreaTemplate Registered;
    internal static bool IsPrinter(AreaTemplate t) => t != null && Registered != null &&
        t.Pointer == Registered.Pointer && t.Type == Area && t.Id == AreaId;
    public const string PrinterTpl = "656569482180abd68f33f710";
    public static readonly Dictionary<string, int> Grams = new() { ["b2da1d37da8ae87d266ba54e"] = 40, ["2e9dbce4f0b8c6da79a5f2b3"] = 40, ["2997316fe0da0762a4107885"] = 120, ["9bda7be51e0c2e169b71288d"] = 70, ["cc6ae06a2bd15da654a0805e"] = 100, ["3dd8ef378ce4d28b92222994"] = 130, ["2e3f0b8062df9c9ff8508086"] = 60, ["56ea3adc8afd68231fde71a5"] = 80, ["f859b9a3d40a6fe8c2886267"] = 55, ["a4031c99d0cf923e27a94ed2"] = 13, ["a5640b6d9fa09d2460ab090e"] = 5, ["c77dc110a050a2a5eb772a3f"] = 190, ["3a1ec1e3565854fde030f26a"] = 150, ["62d442db509ffca2984b7817"] = 140, ["38f097014d6beeea20123522"] = 95, ["2dac8e86b5f7a50c60b48b44"] = 230, ["6485acf5a47f6c7d37bf8c1b"] = 190, ["13a93e1592e12d8a4aded881"] = 120, ["02e346f7b3258102df34c9c8"] = 20, ["b8bbcb0f79a0f19afa5f8d03"] = 160, ["9eac5fb05cdb625d6b92032c"] = 140, ["516241232d0a24e455979717"] = 180, ["77a43925f6d6287897680d00"] = 45, ["9a0a181b86e539792d7c3599"] = 210, ["07904cadd04501c4526487ad"] = 160, ["5e6db16c46e940603ce67d3b"] = 260, ["29b607873842bf826c8a2341"] = 120, ["17ea9e5a2f0d70ab40bc7388"] = 230, ["0a5186c87b28e008a1ced7a2"] = 60, ["b924a64370214d7c4cf06581"] = 200, ["e50382a250c6028e7cfac970"] = 260, ["fe1bbc5571b77f5acc06e94a"] = 110, ["6a5bf597d96a9cc1ac9ac820"] = 70, ["88f31a597181e5d108fba1e3"] = 290, ["393892f098276cfd4fe5afb5"] = 230, ["5bd903baf87efdf8200164de"] = 120, ["6e62edab94d9c30d8819cd28"] = 720, ["ef5d70786a7492738b0495cf"] = 62, ["08bc0e67dac108e3b6ff03bb"] = 111, ["34ab36c27ea38243227b23b2"] = 72, ["21e09db0e47d54b6a5d1f460"] = 262, ["bb5401bb24b98f09dac0a26f"] = 26, ["b82baba70e9c50f2b8690bfb"] = 430, ["4e2950cb61b67069aff1f2be"] = 485, ["e4895c2eb734ddd3107faae8"] = 170, ["df378dd360188cc9b6bf104a"] = 90, ["ff18805c13c3852dea942d9e"] = 140, ["b41495137c918ca8e112282f"] = 90, ["fe0d2b370e1fac09253f677a"] = 70, ["0d536e32c20b1047dfbaeb95"] = 75, ["0b43ce2bc41dd25d2cdbced6"] = 260, ["93e725e5930bf4e58f1e0745"] = 950, ["413080bafce2ac1857b6bbae"] = 210, ["53c92359e4e0217df52ceb2d"] = 55, ["02ebd9785596393a92d543e3"] = 24 };
    public static HideoutArea Scene;
    public static string Dir;
    public new static BepInEx.Logging.ManualLogSource Log;
    static Sprite icon;
    internal static BepInEx.Configuration.ConfigEntry<bool> NewMenu;

    static PrinterWatch watch;
    internal static void Run(IEnumerator routine) => watch.StartCoroutine(routine.WrapToIl2Cpp());

    public override void Load()
    {
        Dir = System.IO.Path.GetDirectoryName(typeof(Plugin).Assembly.Location);
        Log = base.Log;
        DriveWindow.Install();
        NewMenu = Config.Bind("Menu", "New printer menu", true, "false: the old build plate page");
        ClassInjector.RegisterTypeInIl2Cpp<Figurine>();
        ClassInjector.RegisterTypeInIl2Cpp<StagedProp>();
        ClassInjector.RegisterTypeInIl2Cpp<LaptopScreen>();
        ClassInjector.RegisterTypeInIl2Cpp<PrinterItemMenu>();
        ClassInjector.RegisterTypeInIl2Cpp<PlateDrag>();
        ClassInjector.RegisterTypeInIl2Cpp<PlateKeys>();
        ClassInjector.RegisterTypeInIl2Cpp<PrinterMenuHost>();
        ClassInjector.RegisterTypeInIl2Cpp<TmagState>();
        ClassInjector.RegisterTypeInIl2Cpp<PrinterTriggerPoint>();
        ClassInjector.RegisterTypeInIl2Cpp<FoldTween>();
        watch = AddComponent<PrinterWatch>();
        PrintTracers.Install(Config);
        new PrinterTrophies().Enable();
        try { new PaintArrivals().Enable(); }
        catch (Exception e) { Log.LogWarning("Paint notifications unavailable, using periodic refresh. " + e.Message); }
        new PaintPartMounted().Enable();
        new PaintPartRemoved().Enable();
        new PaintModelPatchCreateItem4().Enable();
        new PaintModelPatch_GetCreateItemMethodByControllerType_b__0().Enable();
        new PaintModelPatchCreateCleanLootPrefab().Enable();
        new PaintModelPatchCreateLootPrefab().Enable();
        new PaintModelAsyncPatchCreateItemUsablePrefabAsync().Enable();
        new PaintModelAsyncPatchCreateItemAsync().Enable();
        new PaintModelAsyncPatchCreateCleanLootPrefabAsync().Enable();
        new PaintCopyRead().Enable();
        new PaintCopyMade().Enable();
        new PaintIconListPatchGetAllItemHashes().Enable();
        new PaintIconPatchGetItemHash().Enable();
        new PrinterDoorsPatch().Enable();
        new AreasPatch().Enable();
        new PrinterAreaIcon().Enable();
        new ConsumptionPatch().Enable();
        new SpoolTimePatch().Enable();
        new PrinterScenePatch().Enable();
        new PrintPatch().Enable();
        new AreaHighlight().Enable();
        new PrinterTabsPatch().Enable();
        new PrinterRowPatch().Enable();
        new PrinterSchemesPatch().Enable();
        new PrinterSearchPatch().Enable();
        new PrinterMenuKeys().Enable();
        new TmagFollower().Enable();
        new HitchhikerNoFoldEquipped().Enable();
        new HitchhikerSingleRound().Enable();
        new HitchhikerNoOpticFolded().Enable();
        new HitchhikerPreviewUnfolded().Enable();
        new HitchhikerFoldMotion().Enable();
        new PrinterItemPrompt().Enable();
        new PrinterItemNoFold().Enable();
        new PrinterItemButtons().Enable();
        new TmagGlance().Enable();
        new TmagGlanceInventory().Enable();
        new AutoSear().Enable();
        new AutoSearNext().Enable();
        new AutoSearForce().Enable();
        new AutoSearSelected().Enable();
        new TriggerController().Enable();
        new TriggerBot().Enable();
        new TriggerAvailable().Enable();
        new TriggerInspect().Enable();
        new TriggerChanged().Enable();
        new TriggerAnchor().Enable();
        new TriggerFitted().Enable();
        new TriggerTaken().Enable();
        FgcSprint.Enable();
        Log.LogInfo("Paint model and icon hooks enabled");
        Run(Watch());

    }

    internal static int ShownLevel()
    {

        return Data()?.CurrentLevel ?? 0;
    }

    public static AreaData Data() =>
        Comfort.Common.Singleton<HideoutRepresentation>.Instantiated
            ? Comfort.Common.Singleton<HideoutRepresentation>.Instance.AreaDatas.FirstOrDefault(d => IsPrinter(d?.Template))
            : null;

    public static Sprite Icon()
    {
        if (icon != null) return icon;
        var path = System.IO.Path.Combine(Dir, "printer_icon.png");
        if (!System.IO.File.Exists(path)) return null;
        var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        ImageConversion.LoadImage(tex, System.IO.File.ReadAllBytes(path));
        return icon = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
    }

    static string PlacePath => System.IO.Path.Combine(Dir, "printer_place.txt");

    internal static List<KeyValuePair<string, string>> PlaceLines()
    {
        var lines = new List<KeyValuePair<string, string>>();
        if (!System.IO.File.Exists(PlacePath)) return lines;
        foreach (var line in System.IO.File.ReadAllLines(PlacePath))
        {
            var l = Uncomment(line);
            if (l.Length == 0 || l.StartsWith("#") || !l.Contains("=")) continue;
            var i = l.IndexOf('=');
            lines.Add(new KeyValuePair<string, string>(l.Substring(0, i).Trim(), l.Substring(i + 1).Trim()));
        }
        return lines;
    }

    public static Dictionary<string, string> Place()
    {
        var path = System.IO.Path.Combine(Dir, "printer_place.txt");
        var d = new Dictionary<string, string>();
        if (!System.IO.File.Exists(path)) return d;
        foreach (var line in System.IO.File.ReadAllLines(path))
        {
            var l = Uncomment(line);
            if (l.Length == 0 || l.StartsWith("#") || !l.Contains("=")) continue;
            var i = l.IndexOf('=');
            d[l.Substring(0, i).Trim()] = l.Substring(i + 1).Trim();
        }
        return d;
    }

    static string Uncomment(string line)
    {
        var l = line.Trim();
        var c = l.IndexOf(" #", StringComparison.Ordinal);
        return c > 0 ? l.Substring(0, c).Trim() : l;
    }

    internal static Quaternion Turn(string s) =>
        s.Contains(",") ? Quaternion.Euler(V(s)) : Quaternion.Euler(0f, float.Parse(s.Trim(), System.Globalization.CultureInfo.InvariantCulture), 0f);

    internal static Vector3 V(string s)
    {
        var p = s.Split(',').Select(x => float.Parse(x.Trim(), System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        return new Vector3(p[0], p[1], p[2]);
    }

    static float F(Dictionary<string, string> d, string k, float def) =>
        d.TryGetValue(k, out var v) ? float.Parse(v, System.Globalization.CultureInfo.InvariantCulture) : def;

    internal static HideoutArea built;
    static DateTime placeStamp;
    static int builtLevel = -1;
    internal static readonly Dictionary<int, string> lineLevel = new Dictionary<int, string>();
    static readonly List<GameObject> staged = new List<GameObject>();
    sealed class BenchLoad
    {
        readonly Dictionary<string, string[]> colors = new();
        readonly List<Action> releases = new();
        bool closed;
        internal bool Current => !closed && activeBench == this && Scene != null && built == Scene;

        internal void Paint(string id, string[] spools)
        {
            colors[id] = spools;
            Painter.Paints[id] = Painter.Pinned[id] = spools;
        }
        internal void Unpaint(string id)
        {
            if (id == null || !colors.Remove(id, out var own)) return;
            if (Painter.Pinned.TryGetValue(id, out var pin) && ReferenceEquals(pin, own)) Painter.Pinned.Remove(id);
            if (Painter.Paints.TryGetValue(id, out var paint) && ReferenceEquals(paint, own)) Painter.Paints.Remove(id);
        }
        internal void Keep(Action release) => releases.Add(release);
        internal static void Drop(Action release)
        {
            try { release?.Invoke(); }
            catch (Exception e) { Log.LogWarning("Could not release a bench bundle. " + e.Message); }
        }
        internal void Close()
        {
            if (closed) return;
            closed = true;
            foreach (var id in colors.Keys.ToArray()) Unpaint(id);
            foreach (var release in releases) Drop(release);
            releases.Clear();
        }
    }
    static BenchLoad activeBench;
    static void ClearStaged()
    {
        var prior = activeBench;
        activeBench = null;
        try
        {
            foreach (var g in staged) if (g != null) Destroy(g);
        }
        finally
        {
            staged.Clear();
            prior?.Close();
        }
    }

    internal static GameObject printer, table;
    internal static Vector3? posterAt;
    internal static Quaternion posterRot = Quaternion.identity;
    internal static Vector3 benchTop;
    internal static Quaternion benchFrame = Quaternion.identity;
    static readonly List<Transform> hiddenByBench = new List<Transform>();
    static readonly List<(Transform t, Vector3 pos, Quaternion rot, Vector3 scale)> movedByBench = new List<(Transform, Vector3, Quaternion, Vector3)>();
    static StashItemModelSpawnPoint[] displays = new StashItemModelSpawnPoint[0];
    static readonly Dictionary<StashItemModelSpawnPoint, int> seen = new Dictionary<StashItemModelSpawnPoint, int>();
    static int shownMeshes = -1;

    static Il2CppSystem.Collections.Generic.ICollection<ResourceKey> ResourcesFor(ResourceKey key)
    {
        var keys = new Il2CppSystem.Collections.Generic.List<ResourceKey>();
        keys.Add(key);
        return keys.Cast<Il2CppSystem.Collections.Generic.ICollection<ResourceKey>>();
    }

    static float frameWarn;
    internal static void EachFrame()
    {
        DriveWindow.Tick();
        if (Scene == null) return;
        try { PrintView.TickVisuals(); PrinterTabs.Tick(); PrinterAreaIcon.Tick(); }
        catch (Exception e) { if (Time.realtimeSinceStartup > frameWarn) { frameWarn = Time.realtimeSinceStartup + 30f; Log.LogWarning("printer, every frame: " + e); } }
    }

    IEnumerator Watch()
    {
        while (true)
        {
            yield return new WaitForSecondsRealtime(2f);
            try { WatchStep(); }
            catch (Exception e) { Log.LogError("printer watch: " + e); }
        }
    }

    void WatchStep()
    {
        SmokeIcon.Step();
        if (Scene == null && activeBench != null)
        {
            built = null;
            ClearStaged();
        }
        {
            Painter.Fetch();
            if (Scene != null && Data() is { } native) PrinterData.NoticeNativeLevel(native.CurrentLevel, native.Pointer);
            PrinterData.Poll();
            if (Scene == null) return;
            var stamp = System.IO.File.Exists(PlacePath) ? System.IO.File.GetLastWriteTimeUtc(PlacePath) : DateTime.MinValue;
            var level = ShownLevel();
            if (built != Scene || stamp != placeStamp || level != builtLevel)
            {
                var fresh = built != Scene;
                built = Scene;
                placeStamp = stamp;
                builtLevel = level;
                Build(Scene, fresh);
                displays = FindObjectsOfType<StashItemModelSpawnPoint>();
                seen.Clear();
            }
            var ams = level >= 2;
            if (printer != null)
            {
                var slots = Desk.Slots(ams, PrintView.First, PrinterTabs.SlotSpools());
                foreach (var mf in printer.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf.gameObject != printer && mf.name.StartsWith("xicarus_")) continue;
                    var fig = Figurine.For(mf);
                    if (fig == null) continue;
                    fig.Apply(ams);
                    fig.ShowSpools(ams, slots);
                    fig.PickRoll(ams, slots);
                }
            }
            Desk.Look(ams);
            PrinterTrophies.Place();
            TmagTune.Tick();

            if (printer != null)
            {
                var meshes = new HashSet<Mesh>(printer.GetComponentsInChildren<Figurine>(true).Select(f => f.Original));
                if (shownMeshes != meshes.Count) { shownMeshes = meshes.Count; seen.Clear(); }
                foreach (var point in displays)
                {
                    if (point == null) continue;
                    var n = point.transform.childCount;
                    if (seen.TryGetValue(point, out var was) && was == n) continue;
                    seen[point] = n;
                    foreach (var mf in point.GetComponentsInChildren<MeshFilter>(true))
                            if (meshes.Contains(mf.sharedMesh))
                            {
                                var r = mf.GetComponent<Renderer>();
                                if (r != null && r.enabled) r.enabled = false;
                            }
                }
            }
        }
    }

    static void Build(HideoutArea area, bool fresh)
    {
        Desk.Clear();
        ClearStaged();
        activeBench = new BenchLoad();
        foreach (var t in hiddenByBench) if (t != null) Show(t, true);
        hiddenByBench.Clear();
        foreach (var m in movedByBench) if (m.t != null) { m.t.position = m.pos; m.t.rotation = m.rot; m.t.localScale = m.scale; Redraw(m.t); }
        movedByBench.Clear();
        if (printer != null) { Destroy(printer); printer = null; }
        if (table != null) { Destroy(table); table = null; }
        var lines = PlaceLines();
        var treeVisible = Comfort.Common.Singleton<HideoutRepresentation>.Instantiated &&
            Comfort.Common.Singleton<HideoutRepresentation>.Instance.AreaDatas.Any(x =>
                x?.Template != null && x.Template.Type == EAreaType.ChristmasIllumination && x.Enabled);
        var d = new Dictionary<string, string>();
        foreach (var kv in lines) d[kv.Key] = kv.Value;
        posterAt = null;
        if (!d.ContainsKey("table_pos")) { Plugin.Log.LogInfo("no printer_place.txt placement yet"); return; }
        var floor = V(d["table_pos"]);
        var yaw = F(d, "table_rot", 0f);
        var frame = Quaternion.Euler(0f, yaw, 0f);
        var top = floor;
        if (d.TryGetValue("table_source", out var src))
        {
            table = Clone(src, frame);
            if (table != null)
            {
                table.name = "xicarus_printer_table";
                table.transform.localScale *= F(d, "table_scale", 1f);
                top = Sit(table, floor);
            }
        }
        Vector3 At(Vector3 local) => top + frame * local;
        benchTop = top;
        benchFrame = frame;
        var pAt = d.TryGetValue("printer_at", out var pa) ? V(pa) : Vector3.zero;
        spawned++;
        if (ShownLevel() > 0) SpawnPrinter(At(pAt), yaw + F(d, "printer_rot", 0f), spawned);
        Desk.Build(d, top, frame, ShownLevel());
        var n = 0;
        var perTemplate = new Dictionary<string, int>();
        var parts = new BenchBatch(activeBench);
        lineLevel.Clear();
        var areaLevel = ShownLevel();
        foreach (var kv in lines)
        {
            if (treeVisible && kv.Key == "prop" && kv.Value.StartsWith("11_intelligence_center/level3/highlight_transform/chair2 (4)", StringComparison.Ordinal)) continue;
            if (kv.Key == "hide")
            {
                if (!Desk.Hides(kv.Value, areaLevel, out var hp)) continue;
                var h = FindPath(hp);
                if (h != null) { Show(h, false); hiddenByBench.Add(h); }
                else Plugin.Log.LogWarning("hide: not found: " + kv.Value);
                continue;
            }
            if (kv.Key == "move")
            {
                var mf = kv.Value.Split('|').Select(x => x.Trim()).ToArray();
                var h = mf.Length >= 3 ? FindPath(mf[0]) : null;
                if (h == null) { Plugin.Log.LogWarning("move: not found: " + kv.Value); continue; }
                movedByBench.Add((h, h.position, h.rotation, h.localScale));
                h.position = V(mf[1]);
                h.rotation = Quaternion.Euler(V(mf[2]));
                if (mf.Length > 3) h.localScale = V(mf[3]);
                Redraw(h);
                continue;
            }
            if (areaLevel < 1) continue;
            if (kv.Key == "light")
            {
                var lf = kv.Value.Split('|').Select(x => x.Trim()).ToArray();
                if (lf.Length >= 4 && (lf.Length < 5 || !lf[4].StartsWith("level") || AtLevel(lf[4], areaLevel)))
                {
                    var lg = new GameObject("xicarus_bench_light").AddComponent<Light>();
                    lg.transform.position = At(V(lf[0]));
                    lg.type = LightType.Point;
                    var lc = V(lf[1]);
                    lg.color = new Color(lc.x, lc.y, lc.z);
                    lg.intensity = float.Parse(lf[2], System.Globalization.CultureInfo.InvariantCulture);
                    lg.range = float.Parse(lf[3], System.Globalization.CultureInfo.InvariantCulture);
                    lg.shadows = LightShadows.None;
                    staged.Add(lg.gameObject);
                }
                continue;
            }
            if (kv.Key == "tone")
            {
                var tf = kv.Value.Split('|').Select(x => x.Trim()).ToArray();
                if (tf.Length < 3) continue;
                var tc = V(tf[1]);
                var by = float.Parse(tf[2], System.Globalization.CultureInfo.InvariantCulture);
                foreach (var g in staged)
                    if (g != null && g.GetComponent<StagedProp>() is { } sp && sp.source == tf[0])
                        foreach (var l in g.GetComponentsInChildren<Light>(true)) { l.color = new Color(tc.x, tc.y, tc.z); l.intensity *= by; }
                continue;
            }
            if (kv.Key == "poster")
            {
                var pf = kv.Value.Split('|').Select(x => x.Trim()).ToArray();
                posterAt = At(V(pf[0]));
                posterRot = frame * (pf.Length > 1 ? Turn(pf[1]) : Quaternion.identity);
                continue;
            }
            if (kv.Key != "prop" && kv.Key != "item" && kv.Key != "bundle") continue;
            var f = kv.Value.Split('|').Select(x => x.Trim()).ToArray();
            if (f.Length < 2) continue;
            var onFloor = f[1].Contains("floor");
            var off = V(f[1].Replace("floor", "0"));
            var turn = f.Length > 2 ? Turn(f[2]) : Quaternion.identity;
            var spot = At(off);
            if (onFloor) spot.y = floor.y;
            var line = n++;
            if (f.Length > 3 && f[3].StartsWith("level"))
            {
                lineLevel[line] = f[3];
                if (!AtLevel(f[3], areaLevel)) continue;
            }
            if (kv.Key == "prop")
            {
                var go = Clone(f[0], frame * turn);
                if (go == null) continue;
                Sit(go, spot);
                if (go.name.IndexOf("laptop", StringComparison.OrdinalIgnoreCase) >= 0) go.AddComponent<LaptopScreen>();
                go.AddComponent<StagedProp>().Set("prop", f[0], line);
                staged.Add(go);
            }
            else if (kv.Key == "bundle") SpawnBundle(f[0], spot, frame * turn, line);
            else
            {
                var tpl = f[0].Split(' ')[0];
                var k = perTemplate.TryGetValue(tpl, out var c) ? c + 1 : 1;
                perTemplate[tpl] = k;
                parts.Parts.Add(new BenchPart { Template = tpl, Source = f[0], Spot = spot,
                    Turn = frame * turn, Number = k, Line = line });
            }
        }
        SpawnItems(parts);
        if (fresh) Relocate(area, top);

        if (area._areaCamera != null)
        {
            var camPos = At(d.TryGetValue("camera_at", out var ca) ? V(ca) : new Vector3(0.5f, 0.7f, -1.6f));
            var look = At(d.TryGetValue("camera_look", out var cl) ? V(cl) : new Vector3(0.45f, 0.15f, 0f));
            area._areaCamera.LookAt = null;
            area._areaCamera.Follow = null;
            area._areaCamera.transform.SetPositionAndRotation(camPos, Quaternion.LookRotation(look - camPos, Vector3.up));
        }
        AreaHighlight.Register(area.HighlightTransform, BenchRenderers);
    }

    static IEnumerable<Renderer> BenchRenderers()
    {
        foreach (var g in new[] { printer, table }.Concat(Desk.Objects()).Concat(staged))
            if (g != null)
                foreach (var r in g.GetComponentsInChildren<Renderer>(false)) yield return r;
    }

    internal static bool AtLevel(string spec, int level)
    {
        var r = spec.Substring(5).Trim();
        int P(string x) => int.Parse(x.Trim(), System.Globalization.CultureInfo.InvariantCulture);
        if (r.EndsWith("+")) return level >= P(r.TrimEnd('+'));
        var dash = r.IndexOf('-');
        return dash > 0 ? level >= P(r.Substring(0, dash)) && level <= P(r.Substring(dash + 1)) : level == P(r);
    }

    internal static GameObject Clone(string path, Quaternion turn)
    {
        var source = FindPath(path);
        if (source == null) { Plugin.Log.LogWarning("prop not found: " + path); return null; }
        var go = Instantiate(source.gameObject);
        go.name = "xicarus_stage_" + source.name;
        go.transform.rotation = turn * source.rotation;
        go.transform.localScale = source.lossyScale;
        go.SetActive(true);
        return go;
    }

    internal static Transform FindPath(string path)
    {
        Transform cur = null;
        foreach (var part in path.Split('/'))
        {
            IEnumerable<Transform> level = cur == null
                ? Enumerable.Range(0, UnityEngine.SceneManagement.SceneManager.sceneCount)
                    .Select(UnityEngine.SceneManagement.SceneManager.GetSceneAt).Where(sc => sc.isLoaded)
                    .SelectMany(sc => sc.GetRootGameObjects()).Select(g => g.transform)
                : Enumerable.Range(0, cur.childCount).Select(cur.GetChild);
            var next = level.FirstOrDefault(t => t.name == part);
            if (next == null && cur != null && part == "laptop_open (2)")
            {
                var laptops = cur.GetComponentsInChildren<Transform>(true)
                    .Where(t => t != null && t.name.StartsWith("laptop_open", StringComparison.OrdinalIgnoreCase))
                    .OrderBy(t => t.name.Length).ToList();
                next = laptops.FirstOrDefault();
                if (next != null) Plugin.Log.LogInfo("Bench laptop source: " + next.name);
                else Plugin.Log.LogInfo("Intelligence centre laptop candidates: " + string.Join(", ",
                    cur.GetComponentsInChildren<Transform>(true).Where(t => t != null && t.name.IndexOf("laptop", StringComparison.OrdinalIgnoreCase) >= 0).Select(t => t.name).Take(12)));
            }
            cur = next;
            if (cur == null) return null;
        }
        return cur;
    }

    sealed class BenchPart
    {
        internal string Source, Template;
        internal Vector3 Spot;
        internal Quaternion Turn;
        internal int Number, Line;
        internal Item Item;
    }

    sealed class BenchBatch
    {
        internal readonly BenchLoad Owner;
        internal readonly List<BenchPart> Parts = new();
        internal BenchBatch(BenchLoad owner) { Owner = owner; }
    }

    static BenchBatch pendingParts;
    static bool buildingParts;

    static string FailureLine(Exception e)
    {
        var message = (e.Message ?? "").Split('\n', '\r')[0].Trim();
        return e.GetType().Name + (message.Length > 0 ? " " + message.Substring(0, Math.Min(message.Length, 168)) : "");
    }

    static async void SpawnItems(BenchBatch incoming)
    {
        pendingParts = incoming;
        if (buildingParts) return;
        buildingParts = true;
        try
        {
            while (pendingParts != null)
            {
                var batch = pendingParts;
                pendingParts = null;
                var mine = batch.Owner;
                if (!mine.Current || batch.Parts.Count == 0) continue;
                try
                {
                    var objects = Comfort.Common.Singleton<ObjectsFactory>.Instance;
                    var factory = Comfort.Common.Singleton<ItemFactory>.Instance;
                    var keys = new Il2CppSystem.Collections.Generic.List<ResourceKey>();
                    var copies = new Dictionary<(string, string), int>();
                    var seen = new HashSet<string>();
                    foreach (var part in batch.Parts)
                    {
                        if (!mine.Current) break;
                        try
                        {
                            part.Item = factory.CreateItem(MongoID.Generate().ToString(), part.Template, null);
                            var key = part.Item.Prefab;
                            var resource = (key.path, key.rcid ?? "");
                            copies.TryGetValue(resource, out var n);
                            copies[resource] = n + 1;
                            if (seen.Add(part.Template) && n == 0) keys.Add(key);
                        }
                        catch (Exception) { part.Item = null; }
                    }
                    if (!mine.Current) continue;

                    var warm = false;
                    if (keys.Count != 0)
                    {
                        try
                        {
                            await objects.LoadBundlesAndCreatePools(ObjectsFactory.PoolsCategory.Raid, ObjectsFactory.AssemblyType.Local,
                                keys.Cast<Il2CppSystem.Collections.Generic.ICollection<ResourceKey>>(), Diz.Jobs.JobYieldPriority.General, null, default);
                            warm = true;
                        }
                        catch (Exception) { }
                    }

                    foreach (var part in batch.Parts)
                    {
                        if (!mine.Current) break;
                        for (int attempt = warm && part.Item != null ? 0 : 1; attempt < 2 && mine.Current; attempt++)
                        {
                            GameObject go = null;
                            string pin = null;
                            try
                            {
                                var item = attempt == 0 ? part.Item : factory.CreateItem(MongoID.Generate().ToString(), part.Template, null);
                                var key = item.Prefab;
                                if (attempt != 0)
                                {
                                    await objects.LoadBundlesAndCreatePools(ObjectsFactory.PoolsCategory.Raid, ObjectsFactory.AssemblyType.Local,
                                        ResourcesFor(key), Diz.Jobs.JobYieldPriority.General, null, default);
                                    if (!mine.Current) break;
                                }

                                var resource = (key.path, key.rcid ?? "");
                                int needed = copies.TryGetValue(resource, out var count) ? count : 1;
                                if (needed > 1 || attempt != 0)
                                {
                                    var pools = objects.GetPools(ObjectsFactory.PoolsCategory.Raid);
                                    if (pools.PoolsDictionary.TryGetValue(key, out var data) && data.Source != null)
                                    {
                                        var pool = await data.Source.Task;
                                        if (!mine.Current) break;
                                        var extra = needed - pool.FuturePoolSize;
                                        if (extra > 0)
                                        {
                                            await pool.ExpandPool(extra, Diz.Jobs.JobYieldPriority.General, default, "Printer bench");
                                            if (!mine.Current) break;
                                        }
                                    }
                                    copies.Remove(resource);
                                }

                                var color = part.Source.IndexOf(" in ", StringComparison.Ordinal);
                                if (color > 0)
                                {
                                    pin = item.Id.ToString();
                                    mine.Paint(pin, part.Source.Substring(color + 4).Trim().Split('+'));
                                }
                                go = await objects.CreateItemAsync(item, EFT.CameraControl.ECameraType.Default, null, false, Diz.Jobs.JobYieldPriority.General);
                                if (!mine.Current) break;
                                if (go == null) throw new InvalidOperationException("empty item model");
                                go.name = part.Number > 1 ? $"xicarus_stage_item_{part.Template}_{part.Number}" : $"xicarus_stage_item_{part.Template}";
                                go.transform.SetParent(null, false);
                                go.transform.rotation = part.Turn;
                                go.SetActive(true);
                                foreach (var c in go.GetComponentsInChildren<Collider>(true)) c.enabled = false;
                                foreach (var rb in go.GetComponentsInChildren<Rigidbody>(true)) rb.isKinematic = true;
                                Sit(go, part.Spot);
                                go.AddComponent<StagedProp>().Set("item", part.Source, part.Line);
                                if (!mine.Current) break;
                                staged.Add(go);
                                go = null;
                                pin = null;
                                break;
                            }
                            catch (Exception e)
                            {
                                if (attempt == 1 && mine.Current)
                                    Plugin.Log.LogError($"bench item {part.Template} #{part.Number} failed after retry: " + FailureLine(e));
                            }
                            finally
                            {
                                mine.Unpaint(pin);
                                if (go != null) Destroy(go);
                            }
                        }
                    }
                }
                catch (Exception e)
                {
                    if (mine.Current) Plugin.Log.LogError("bench load failed: " + FailureLine(e));
                }
            }
        }
        finally { buildingParts = false; }
    }
    static async void SpawnBundle(string key, Vector3 spot, Quaternion turn, int line)
    {
        var mine = activeBench;
        if (mine == null || !mine.Current) return;
        Action release = null;
        GameObject go = null;
        try
        {
            var assets = Comfort.Common.Singleton<Diz.Resources.IEasyAssets>.Instance;
            var token = EFT.EasyAssetsExtensions.Retain(assets, key, null, null);
            release = () => token.Release();
            await EFT.EasyAssetsExtensions.LoadBundles(new[] { token });
            if (!mine.Current) return;
            var prefab = EFT.EasyAssetsExtensions.GetAsset<GameObject>(assets, key);
            if (prefab == null) { Plugin.Log.LogWarning("bundle prop not found: " + key); return; }
            go = UnityEngine.Object.Instantiate(prefab);
            go.name = "xicarus_stage_bundle_" + System.IO.Path.GetFileNameWithoutExtension(key);
            go.transform.rotation = turn;
            go.SetActive(true);
            foreach (var rb in go.GetComponentsInChildren<Rigidbody>(true)) rb.isKinematic = true;
            Sit(go, spot);
            PropLights.Attach(go, key, Plugin.Dir);
            PropGlass.Attach(go, key, Plugin.Dir);
            var lit = go.GetComponentInChildren<Light>(true);
            if (lit != null) Plugin.Log.LogInfo($"bench light: {key} {lit.type} {lit.intensity} at {lit.transform.position}");
            go.AddComponent<StagedProp>().Set("bundle", key, line);
            if (!mine.Current) return;
            staged.Add(go);
            mine.Keep(release);
            release = null;
            go = null;
        }
        catch (Exception e) { if (mine.Current) Plugin.Log.LogError("bundle " + key + " failed: " + e.Message); }
        finally
        {
            try { if (go != null) Destroy(go); }
            finally { BenchLoad.Drop(release); }
        }
    }

    internal static Vector3 Sit(GameObject go, Vector3 floor)
    {
        var bb = Box(go);
        if (!bb.HasValue) { go.transform.position = floor; return floor; }
        go.transform.position += floor - new Vector3(bb.Value.center.x, bb.Value.min.y, bb.Value.center.z);
        return floor + Vector3.up * bb.Value.size.y;
    }

    internal static Bounds? Box(GameObject go)
    {
        Bounds? bb = null;
        foreach (var r in go.GetComponentsInChildren<Renderer>(false))
        {
            if (!r.enabled || !(r is MeshRenderer || r is SkinnedMeshRenderer)) continue;
            var b = r.bounds;
            if (b.size.sqrMagnitude < 1e-8f) continue;
            if (bb.HasValue) { var x = bb.Value; x.Encapsulate(b); bb = x; } else bb = b;
        }
        return bb;
    }

    static void Show(Transform t, bool on)
    {
        foreach (var r in t.GetComponentsInChildren<Renderer>(true)) r.enabled = on;
        foreach (var c in t.GetComponentsInChildren<Collider>(true)) if (!c.isTrigger) c.enabled = on;
        foreach (var d in Decals(t)) d.enabled = on;
    }

    static IEnumerable<Behaviour> Decals(Transform t) =>
        t.GetComponentsInChildren<Behaviour>(true).Where(b => b != null && b.GetIl2CppType().Name == "StaticDeferredDecal");
    static void Redraw(Transform t) { foreach (var d in Decals(t).Where(d => d.enabled).ToList()) { d.enabled = false; d.enabled = true; } }

    static int spawned;
    static async void SpawnPrinter(Vector3 top, float rot, int mine)
    {
        try
        {
            var item = Comfort.Common.Singleton<ItemFactory>.Instance.CreateItem(MongoID.Generate().ToString(), PrinterTpl, null);
            var objects = Comfort.Common.Singleton<ObjectsFactory>.Instance;
            await objects.LoadBundlesAndCreatePools(ObjectsFactory.PoolsCategory.Raid, ObjectsFactory.AssemblyType.Local,
                ResourcesFor(item.Prefab), Diz.Jobs.JobYieldPriority.General, null, default);
            var go = await objects.CreateItemAsync(item, EFT.CameraControl.ECameraType.Default, null, false, Diz.Jobs.JobYieldPriority.General);
            if (mine != spawned) { Destroy(go); return; }
            go.name = "xicarus_printer_area_model";
            go.transform.SetParent(null, false);
            go.transform.rotation = Quaternion.Euler(0f, rot, 0f);
            go.SetActive(true);
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) c.enabled = false;
            foreach (var rb in go.GetComponentsInChildren<Rigidbody>(true)) rb.isKinematic = true;
            var mf = go.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault();
            go.transform.position += top - (mf != null ? mf.transform.position : go.transform.position);
            printer = go;
            Plugin.Log.LogInfo($"printer placed on {top}");
        }
        catch (Exception e) { Plugin.Log.LogError("printer spawn failed: " + e); }
    }

    public static string Path(Transform t) => t.parent == null ? t.name : Path(t.parent) + "/" + t.name;

    static void Relocate(HideoutArea area, Vector3 target)
    {
        var trigger = area._trigger;
        if (trigger == null) { Plugin.Log.LogWarning("area has no trigger"); return; }
        var cols = trigger.GetComponentsInChildren<Collider>(true);
        var from = cols.Length > 0 ? cols[0].bounds.center : trigger.transform.position;
        var flat = new Vector3(target.x - from.x, 0f, target.z - from.z);
        var full = target + Vector3.up * 0.25f - from;
        var moved = new HashSet<Transform>();
        void Move(Transform t, Vector3 d)
        {
            if (t == null || moved.Any(m => t.IsChildOf(m))) return;
            moved.Add(t);
            t.position += d;
        }
        Move(trigger.transform, flat);
        foreach (var lt in trigger._levelTriggers ?? new Il2CppSystem.Collections.Generic.List<HideoutInteractionTrigger>()) if (lt != null) Move(lt.transform, flat);
        if (area._areaCamera != null) Move(area._areaCamera.transform, full);
        if (area._specialActionCamera != null) Move(area._specialActionCamera.transform, full);
        if (area._areaIconPoint != null) area._areaIconPoint.position = target + Vector3.up * 0.75f;
        Plugin.Log.LogInfo($"area moved by {flat} to {target}");
    }

    static bool HasPrinterParent(Transform t)
    {
        for (; t != null; t = t.parent)
            if (t.name.StartsWith("item_xicarus_3d_printer")) return true;
        return false;
    }
}

public class Figurine : MonoBehaviour
{
    public Figurine(IntPtr ptr) : base(ptr) { }

    public class Hinge
    {
        public string key, label;
        public int[] ranges;
        public Vector3 pivot;
        public Quaternion open, closed;
        public Transform t;
        public bool isOpen;
        public float k, v;
    }
    static Hinge[] Spec() => new Hinge[] { new Hinge { key = "door", label = "door", ranges = new[] { 3794, 1614, 36340, 92 }, pivot = new Vector3(0.16100f, 0.04200f, 0.19300f), open = new Quaternion(0.000000f, 0.528438f, 0.000000f, 0.848972f), closed = Quaternion.identity }, new Hinge { key = "lid", label = "AMS lid", ranges = new[] { 30716, 1180, 36468, 584 }, pivot = new Vector3(0.00000f, 0.56950f, -0.14350f), open = Quaternion.identity, closed = new Quaternion(0.798636f, 0.000000f, 0.000000f, 0.601815f) } };
    static readonly (string key, int[] ranges)[] MoverSpec = { ("toolhead", new[] { 16876, 3192 }), ("gantry", new[] { 14160, 668 }), ("bed", new[] { 22440, 1902 }), ("spool0", new[] { 31896, 856 }), ("spool1", new[] { 32752, 856 }), ("spool2", new[] { 33608, 856 }), ("spool3", new[] { 34464, 856 }), ("spool4", new[] { 35320, 856 }), ("fixedtop", new[] { 2344, 1450 }) };
    readonly Dictionary<string, Transform> movers = new Dictionary<string, Transform>();
    readonly Dictionary<string, Renderer> rolls = new Dictionary<string, Renderer>();
    string rollsShown;
    Material windingSource;
    public Transform Mover(string key) => movers.TryGetValue(key, out var t) ? t : null;
    public static Figurine Main, Second;
    bool secondary;
    PrintView.Lane View => secondary ? PrintView.Second : PrintView.First;
    public static readonly Dictionary<string, bool> Open = new Dictionary<string, bool>();
    public readonly List<Hinge> Hinges = new List<Hinge>();

    Mesh asset, full, noAms;
    public Mesh Original => asset;
    static Material glass;
    const string OwnGlass = "item_xicarus_3d_printer_glass";
    static Material ownPane, ownHinged;
    Material Pane(bool hinged = false)
    {
        if (ownPane == null || ownPane.mainTexture == null)
        {
            ownPane = ownHinged = null;
            var root = filter.transform;
            for (var up = 0; up < 3 && root != null && ownPane == null; up++, root = root.parent)
                foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                {
                    foreach (var m in r.sharedMaterials)
                        if (ownPane == null && m != null && m.name.StartsWith(OwnGlass) && m.mainTexture != null && m.shader != null && m.shader.isSupported)
                        {
                            ownPane = new Material(m) { name = "xicarus_printer_pane", renderQueue = 3050 };
                            ownHinged = new Material(m) { name = "xicarus_printer_pane_hinged", renderQueue = 3051 };
                        }
                    if (ownPane != null) break;
                }
            if (ownPane != null) Plugin.Log.LogInfo($"printer glass: its own ({ownPane.shader.name}, {ownPane.mainTexture.name} {ownPane.mainTexture.width})");
        }
        return ownPane != null ? (hinged ? ownHinged : ownPane) : Glass();
    }
    bool ShadowCopy => filter.GetComponent<Renderer>().shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
    MeshFilter filter;
    bool? shown;

    public static Figurine For(MeshFilter mf, bool other = false)
    {
        var f = mf.GetComponent<Figurine>();
        if (f != null) return f;
        var renderer = mf.GetComponent<Renderer>();
        if (renderer == null || renderer.sharedMaterial == null || mf.sharedMesh == null) return null;
        f = mf.gameObject.AddComponent<Figurine>();
        f.secondary = other;
        f.filter = mf;
        f.asset = mf.sharedMesh;
        f.full = f.SplitGlass();
        mf.sharedMesh = f.full;
        if (!f.movers.ContainsKey("bed") || renderer.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly) return f;
        if (other) Second = f;
        else Main = f;
        f.chamber = Lamp(mf, "xicarus_printer_light", new Vector3(0f, 0.2215f, 0.0170f),
                         0.40f, StandbyIntensity, new Color(1f, 0.97f, 0.90f));
        f.panel = Lamp(mf, "xicarus_printer_display", new Vector3(0.1051f, 0.4576f, 0.2478f),
                      0.076f, PanelIntensity, new Color(0.67f, 0.87f, 1f));
        return f;
    }

    static float StandbyIntensity => PrinterData.Powered ? 6.4f : 5.0f;
    static float PanelIntensity => PrinterData.Powered ? 2.4f : 1.8f;
    static Light Lamp(MeshFilter mf, string name, Vector3 pos, float range, float intensity, Color color)
    {
        var light = new GameObject(name).AddComponent<Light>();
        light.transform.SetParent(mf.transform, false);
        light.transform.localPosition = pos;
        light.type = LightType.Point;
        light.color = color;
        light.range = range;
        light.intensity = intensity;
        light.shadows = LightShadows.None;
        light.renderMode = LightRenderMode.ForcePixel;
        return light;
    }

    Light chamber, panel;
    bool wasPrinting;
    static void FadeLight(Light lamp, float target)
    {
        if (lamp == null) return;
        float current = lamp.intensity;
        if (current != target)
            lamp.intensity = Mathf.MoveTowards(current, target, Time.unscaledDeltaTime * 4f);
    }
    internal void Glow(bool prints)
    {
        if (chamber == null) return;
        if (wasPrinting != prints)
        {
            wasPrinting = prints;
            chamber.color = prints ? new Color(0.89f, 0.96f, 1f) : new Color(1f, 0.97f, 0.90f);
        }
        FadeLight(chamber, prints ? 6.9f : StandbyIntensity);
        FadeLight(panel, prints ? 2.7f : PanelIntensity);
    }

    Mesh SplitGlass()
    {
        const int start = 108528;
        if (asset == null || !asset.isReadable || asset.subMeshCount != 1 || start <= 0) return asset;
        var idx = asset.GetTriangles(0);
        if (start >= idx.Length) return asset;
        var mat = Pane();
        var m = Instantiate(asset);
        idx = CutHinges(idx, mat, start, out var glassAt);
        m.subMeshCount = 2;
        m.SetTriangles(idx.Take(glassAt).ToArray(), 0);
        var r = filter.GetComponent<Renderer>();
        var pane = idx.Skip(glassAt).ToArray();
        if (ShadowCopy) { m.SetTriangles(Array.Empty<int>(), 1); return m; }
        if (mat == null) HoldPane(m, r, 1, pane);
        else m.SetTriangles(pane, 1);
        r.sharedMaterials = new[] { r.sharedMaterial, mat != null ? mat : r.sharedMaterial };
        return m;
    }

    int[] CutHinges(int[] idx, Material mat, int start, out int glassAt)
    {
        glassAt = start;
        var spec = Spec();
        if (spec.Length == 0 && MoverSpec.Length == 0) return idx;
        var cut = new bool[idx.Length / 3];
        var verts = asset.vertices;
        var normals = asset.normals;
        var tangents = asset.tangents;
        var uvs = asset.uv;
        var src = filter.GetComponent<Renderer>();
        Transform Part(string key, int[] ranges, Vector3 pivot, Material material, Material solidFor = null)
        {
            var tris = new List<int>();
            for (var r = 0; r + 1 < ranges.Length; r += 2)
                for (var i = ranges[r]; i < ranges[r] + ranges[r + 1] && i < cut.Length; i++) { cut[i] = true; tris.Add(i); }
            if (tris.Count == 0) return null;
            var map = new Dictionary<int, int>();
            var pv = new List<Vector3>(); var pn = new List<Vector3>(); var pt = new List<Vector4>(); var pu = new List<Vector2>();
            var pi = new List<int>(tris.Count * 3);
            var po = new List<int>();
            foreach (var tri in tris)
                for (var c = 0; c < 3; c++)
                {
                    var o = idx[tri * 3 + c];
                    if (!map.TryGetValue(o, out var n))
                    {
                        n = map[o] = pv.Count;
                        pv.Add(verts[o] - pivot);
                        if (normals.Length > o) pn.Add(normals[o]);
                        if (tangents.Length > o) pt.Add(tangents[o]);
                        if (uvs.Length > o) pu.Add(uvs[o]);
                    }
                    (solidFor != null && tri * 3 < start ? po : pi).Add(n);
                }
            if (solidFor != null && po.Count > 0 && ShadowCopy) pi.Clear();
            var mesh = new Mesh { name = "xicarus_printer_" + key };
            mesh.SetVertices(pv.ToArray());
            if (pn.Count == pv.Count) mesh.SetNormals(pn.ToArray());
            if (pt.Count == pv.Count) mesh.SetTangents(pt.ToArray());
            if (pu.Count == pv.Count) mesh.SetUVs(0, pu.ToArray());
            var mats = new List<Material>();
            if (po.Count > 0 && pi.Count > 0)
            {
                mesh.subMeshCount = 2;
                mesh.SetTriangles(po.ToArray(), 0);
                mesh.SetTriangles(pi.ToArray(), 1);
                mats.Add(solidFor); mats.Add(material);
            }
            else if (po.Count > 0) { mesh.SetTriangles(po.ToArray(), 0); mats.Add(solidFor); }
            else { mesh.SetTriangles(pi.ToArray(), 0); mats.Add(material); }
            mesh.RecalculateBounds();
            var go = new GameObject("xicarus_printer_" + key);
            go.layer = filter.gameObject.layer;
            go.transform.SetParent(filter.transform, false);
            go.transform.localPosition = pivot;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r2 = go.AddComponent<MeshRenderer>();
            if (material == null && solidFor != null && pi.Count != 0)
            {
                var pane = mats.Count - 1;
                mats[pane] = solidFor;
                HoldPane(mesh, r2, pane, pi.ToArray(), true);
            }
            r2.sharedMaterials = mats.ToArray();
            if (src != null) { r2.shadowCastingMode = src.shadowCastingMode; r2.receiveShadows = src.receiveShadows; }
            if (src != null && solidFor != null) { r2.lightProbeUsage = src.lightProbeUsage; r2.reflectionProbeUsage = src.reflectionProbeUsage; }
            return go.transform;
        }
        var opaque = src != null ? src.sharedMaterial : null;
        foreach (var h in spec)
        {
            var t = Part(h.key, h.ranges, h.pivot, mat != null ? Pane(true) : null, opaque);
            if (t == null) continue;
            t.localRotation = h.closed;
            h.t = t;
            Hinges.Add(h);
        }
        var solid = src != null ? src.sharedMaterial : mat;
        windingSource = solid;
        bool windVisibleRolls = !ShadowCopy;
        foreach (var (key, ranges) in MoverSpec)
        {
            var roll = windVisibleRolls && key.StartsWith("spool");
            var t = Part(key, ranges, Vector3.zero, roll ? SpoolLook.Make(solid) : solid);
            if (t == null) continue;
            movers[key] = t;
            if (roll) { SpoolLook.Body(t.GetComponent<Renderer>().sharedMaterial); rolls[key] = SpoolLook.Winding(t, solid); }
        }
        var keep = new List<int>(idx.Length);
        var before = 0;
        for (var i = 0; i < cut.Length; i++)
        {
            if (!cut[i]) keep.AddRange(new[] { idx[i * 3], idx[i * 3 + 1], idx[i * 3 + 2] });
            else if (i * 3 < start) before++;
        }
        glassAt = start - before * 3;
        return keep.ToArray();
    }

    internal const float HingeW = 9f;
    internal const float HingeZOpen = 0.7f, HingeZClose = 0.6f;
    internal const float HingeBounce = 0.2f;
    void Update()
    {
        if (movers.Count > 0)
        {
            View.motion.Step();
            if (movers.TryGetValue("toolhead", out var th)) th.localPosition = new Vector3(View.motion.Tool.x, 0f, View.motion.Tool.z);
            if (movers.TryGetValue("gantry", out var gy)) gy.localPosition = new Vector3(0f, 0f, View.motion.Tool.z);
            if (movers.TryGetValue("bed", out var bd)) bd.localPosition = new Vector3(0f, View.motion.Bed, 0f);
            TurnRoll();
        }
        var dt = Mathf.Min(Time.deltaTime, 0.1f);
        foreach (var h in Hinges)
        {
            if (h.t == null) continue;
            var open = !secondary && Open.TryGetValue(h.key, out var requested) && requested;
            h.isOpen = open;
            var target = open ? 1f : 0f;
            if (h.k == target && h.v == 0f) continue;
            var z = open ? HingeZOpen : HingeZClose;
            for (var left = dt; left > 0f; left -= 1f / 120f)
            {
                var step = Mathf.Min(left, 1f / 120f);
                h.v += (HingeW * HingeW * (target - h.k) - 2f * z * HingeW * h.v) * step;
                h.k += h.v * step;
                if (!open && h.k < 0f) { h.k = 0f; h.v = -h.v * HingeBounce; }
            }
            if (Mathf.Abs(h.k - target) < 0.0005f && Mathf.Abs(h.v) < 0.005f) { h.k = target; h.v = 0f; }
            h.t.localRotation = Quaternion.SlerpUnclamped(h.closed, h.open, h.k);
        }
    }

    public static string Swing(string key, string to)
    {
        if (to != "open" && to != "close") return key + " open|close";
        Open[key] = to == "open";
        return key + (to == "open" ? " open" : " closed");
    }

    public static string[] VisibleRolls(bool ams, string[] loaded, string[] feed)
    {
        if (feed.Length == 0) return loaded;
        int n = ams ? 4 : 1;
        string[] result = loaded;
        foreach (var tpl in feed)
        {
            if (string.IsNullOrEmpty(tpl) || Array.IndexOf(result, tpl, 0, Math.Min(result.Length, n)) >= 0) continue;
            var free = 0;
            while (free < n && free < result.Length && !string.IsNullOrEmpty(result[free])) free++;
            if (free == n) break;
            if (ReferenceEquals(result, loaded))
            {
                result = new string[n];
                Array.Copy(loaded, result, Math.Min(n, loaded.Length));
            }
            result[free] = tpl;
        }
        return result;
    }

    public string ActiveRoll;
    const float SpoolTurn = 3f;
    static readonly string[] RollKeys = { "spool0", "spool1", "spool2", "spool3", "spool4" };
    string pickHex;
    string[] pickFeed = Array.Empty<string>();
    string[] pickSlots = new string[0];
    bool pickAms;
    float fedSeen = -1f;
    readonly float[] rollAngle = new float[5], rollR = new float[5];
    readonly Vector3[] rollAxis = new Vector3[5], rollC = new Vector3[5];

    public void PickRoll(bool ams, string[] slots)
    {
        var hex = View.Printing != null && !Desk.FromBox(View) ? View.Hex ?? "" : null;
        var feed = View.Feed;
        var same = hex == pickHex && ReferenceEquals(feed, pickFeed) && ams == pickAms && slots.Length == pickSlots.Length;
        for (var i = 0; same && i < slots.Length; i++) same = slots[i] == pickSlots[i];
        if (same) return;
        pickFeed = feed; pickHex = hex; pickAms = ams; pickSlots = (string[])slots.Clone();
        ActiveRoll = null;
        if (hex == null) return;
        if (feed.Length > 0)
        {
            foreach (var tpl in feed)
            {
                var slot = Array.IndexOf(slots, tpl, 0, Math.Min(slots.Length, ams ? 4 : 1));
                if (slot >= 0) { ActiveRoll = RollKeys[ams ? slot + 1 : slot]; break; }
            }
            return;
        }
        var known = ColorUtility.TryParseHtmlString("#" + hex, out var want);
        var best = float.MaxValue;
        for (var bay = 0; bay < RollKeys.Length; bay++)
        {
            var slot = ams ? bay - 1 : bay == 0 ? 0 : -1;
            var tpl = slot >= 0 && slot < slots.Length ? slots[slot] : null;
            if (tpl == null) continue;
            var d = 4f;
            if (known && ColorUtility.TryParseHtmlString("#" + PrinterTabs.SpoolInfo(tpl).hex, out var c))
                d = (c.r - want.r) * (c.r - want.r) + (c.g - want.g) * (c.g - want.g) + (c.b - want.b) * (c.b - want.b);
            if (d < best) { best = d; ActiveRoll = RollKeys[bay]; }
        }
    }

    void TurnRoll()
    {
        var fed = View.motion.Fed;
        var d = fedSeen < 0f ? 0f : fed - fedSeen;
        fedSeen = fed;
        var key = ActiveRoll;
        if (d <= 0f || key == null || !movers.TryGetValue(key, out var t)) return;
        var bay = key[key.Length - 1] - '0';
        if (rollR[bay] == 0f)
        {
            var b = t.GetComponent<MeshFilter>().sharedMesh.bounds;
            var s = b.size;
            var axis = s.x <= s.y && s.x <= s.z ? 0 : s.y <= s.z ? 1 : 2;
            var a = Vector3.zero; a[axis] = 1f;
            rollAxis[bay] = a;
            rollC[bay] = b.center;
            rollR[bay] = Mathf.Max(0.01f, SpoolLook.Radius(s, axis));
        }
        rollAngle[bay] = Mathf.Repeat(rollAngle[bay] + SpoolTurn * d / rollR[bay] * Mathf.Rad2Deg, 360f);
        var q = Quaternion.AngleAxis(rollAngle[bay], rollAxis[bay]);
        t.localRotation = q;
        t.localPosition = rollC[bay] - q * rollC[bay];
    }

    internal static Material Glass()
    {
        if (glass != null) return glass;
        var d = Plugin.Place();
        var mats = new Dictionary<string, Material>();
        foreach (var r in FindObjectsOfType<Renderer>())
            foreach (var m in r.sharedMaterials)
                if (m != null && m.shader != null && m.renderQueue >= 2900 && !m.name.StartsWith("xicarus_") && !mats.ContainsKey(m.name)) mats[m.name] = m;
        Plugin.Log.LogInfo("transparent materials in the hideout: " + string.Join("; ", mats.Values.Select(m => m.name + " = " + m.shader.name)));
        Material found = null;
        if (d.TryGetValue("glass_source", out var want)) mats.TryGetValue(want, out found);
        bool Has(Material m, string w) => m.shader.name.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0;
        found = found
            ?? mats.Values.FirstOrDefault(m => Has(m, "glass") && !Has(m, "optic") && !Has(m, "scope"))
            ?? mats.Values.FirstOrDefault(m => Has(m, "transparent") && !Has(m, "particle"))
            ?? mats.Values.FirstOrDefault(m => Has(m, "glass"));
        if (found == null) { Plugin.Log.LogWarning("transparent material still loading, panes will be fitted when ready"); return null; }
        glass = new Material(found) { name = "xicarus_printer_glass" };
        var tint = new Color(0.02f, 0.02f, 0.025f, 0.34f);
        if (d.TryGetValue("glass_color", out var c))
        {
            var v = c.Split(',').Select(x => float.Parse(x.Trim(), System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            if (v.Length == 4) tint = new Color(v[0], v[1], v[2], v[3]);
        }
        foreach (var prop in new[] { "_Color", "_TintColor", "_BaseColor", "_GlassColor" })
            if (glass.HasProperty(prop)) glass.SetColor(prop, tint);
        var props = Enumerable.Range(0, glass.shader.GetPropertyCount()).Select(i => glass.shader.GetPropertyName(i));
        Plugin.Log.LogInfo($"printer glass: {found.name} ({glass.shader.name}), tint {tint}; shader properties: {string.Join(", ", props)}");
        return glass;
    }

    public void ShowSpools(bool ams, string[] slots)
    {
        if (rolls.Count == 0) return;
        var sig = (ams ? "A" : "B") + PrinterData.Filaments.Count + ":" + string.Join(",", slots);
        if (sig == rollsShown) return;
        rollsShown = sig;
        foreach (var kv in rolls)
        {
            var bay = kv.Key[kv.Key.Length - 1] - '0';
            var slot = ams ? bay - 1 : bay == 0 ? 0 : -1;
            var tpl = slot >= 0 && slot < slots.Length ? slots[slot] : null;
            kv.Value.transform.parent.gameObject.SetActive(tpl != null);
            if (tpl != null) SpoolLook.Paint(kv.Value.sharedMaterial, windingSource, tpl);
        }
    }

    readonly List<(Mesh mesh, Renderer draw, int index, int[] triangles, bool hinged)> panes = new();
    static float nextGlass;
    void HoldPane(Mesh mesh, Renderer draw, int index, int[] triangles, bool hinged = false)
    {
        mesh.SetTriangles(Array.Empty<int>(), index);
        panes.Add((mesh, draw, index, triangles, hinged));
    }
    void RestorePanes()
    {
        if (panes.Count == 0 || (glass == null && ownPane == null && Time.unscaledTime < nextGlass)) return;
        nextGlass = Time.unscaledTime + 4f;
        var mat = Pane();
        if (mat == null) return;
        foreach (var p in panes)
        {
            if (p.mesh == null || p.draw == null) continue;
            var mats = p.draw.sharedMaterials;
            if (p.index >= mats.Length) continue;
            mats[p.index] = Pane(p.hinged);
            p.draw.sharedMaterials = mats;
            p.mesh.SetTriangles(p.triangles, p.index);
        }
        panes.Clear();
        if (noAms != null) { Destroy(noAms); noAms = null; shown = null; }
    }
    public void Apply(bool ams)
    {
        RestorePanes();
        if (shown == ams || full == null) return;
        shown = ams;
        foreach (var h in Hinges) if (h.key == "lid" && h.t != null) h.t.gameObject.SetActive(ams);
        if (ams) { filter.sharedMesh = full; return; }
        if (noAms == null)
        {
            if (!full.isReadable) { Plugin.Log.LogWarning("printer mesh is not readable, AMS stays"); return; }
            noAms = Instantiate(full);
            var v = full.vertices;
            for (var s = 0; s < full.subMeshCount; s++)
            {
                var t = full.GetTriangles(s);
                var keep = new List<int>(t.Length);
                for (var i = 0; i < t.Length; i += 3)
                    if (v[t[i]].y < 0.4582f || v[t[i + 1]].y < 0.4582f || v[t[i + 2]].y < 0.4582f)
                        keep.AddRange(new[] { t[i], t[i + 1], t[i + 2] });
                noAms.SetTriangles(keep.ToArray(), s);
            }
        }
        filter.sharedMesh = noAms;
    }
}

static class SpoolLook
{
    static Texture2D flat, gloss, rainbow;
    static readonly Dictionary<string, Texture2D> plain = new Dictionary<string, Texture2D>();

    static Texture2D Tex(int w, Func<int, Color> at)
    {
        var t = new Texture2D(w, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat };
        for (var x = 0; x < w; x++) t.SetPixel(x, 0, at(x));
        t.Apply();
        return t;
    }

    public static Material Make(Material solid)
    {
        var m = new Material(solid) { name = "xicarus_spool" };
        Neutral(m);
        return m;
    }

    static void Neutral(Material m)
    {
        flat ??= Tex(1, _ => new Color(1f, 0.5f, 0.5f, 0.5f));
        gloss ??= Tex(1, _ => new Color(0.45f, 0.45f, 0.45f, 1f));
        if (m.HasProperty("_BumpMap")) m.SetTexture("_BumpMap", flat);
        if (m.HasProperty("_SpecMap")) m.SetTexture("_SpecMap", gloss);
        if (m.HasProperty("_Color")) m.SetColor("_Color", Color.white);
    }

    static Texture2D body;

    public static void Body(Material m)
    {
        body ??= Tex(1, _ => new Color(0.11f, 0.11f, 0.12f, 0.25f));
        if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", body);
    }

    public static float Radius(Vector3 s, int axis) => 0.885f * 0.5f * Mathf.Max(s[(axis + 1) % 3], s[(axis + 2) % 3]);

    public static Renderer Winding(Transform roll, Material solid)
    {
        var src = roll.GetComponent<MeshFilter>().sharedMesh;
        var b = src.bounds;
        var s = b.size;
        var axis = s.x <= s.y && s.x <= s.z ? 0 : s.y <= s.z ? 1 : 2;
        var radius = Radius(s, axis);
        var half = 0.5f * s[axis] * 0.88f;
        int a1 = (axis + 1) % 3, a2 = (axis + 2) % 3;
        const int seg = 64;
        var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
        var tangents = new Vector4[(seg + 1) * 2];
        for (var i = 0; i <= seg; i++)
        {
            var ang = i * 2f * Mathf.PI / seg;
            var d = Vector3.zero; d[a1] = Mathf.Cos(ang); d[a2] = Mathf.Sin(ang);
            var u = Vector3.zero; u[a1] = -d[a2]; u[a2] = d[a1];
            tangents[i * 2] = tangents[i * 2 + 1] = new Vector4(u.x, u.y, u.z, 1f);
            for (var k = 0; k < 2; k++)
            {
                var p = b.center + d * radius; p[axis] += k == 0 ? -half : half;
                v.Add(p); n.Add(d); uv.Add(new Vector2(i / (float)seg, k));
            }
        }
        for (var i = 0; i < seg; i++)
        {
            int q = i * 2;
            t.AddRange(new[] { q, q + 2, q + 1, q + 1, q + 2, q + 3 });
            t.AddRange(new[] { q, q + 1, q + 2, q + 1, q + 3, q + 2 });
        }
        var mesh = new Mesh { name = "xicarus_winding" };
        mesh.SetVertices(v.ToArray()); mesh.SetNormals(n.ToArray()); mesh.SetUVs(0, uv.ToArray()); mesh.SetTriangles(t.ToArray(), 0);
        mesh.tangents = tangents;
        var go = new GameObject("xicarus_winding");
        go.layer = roll.gameObject.layer;
        go.transform.SetParent(roll, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = Make(solid);
        return r;
    }

    public static void Unwrap(Mesh mesh)
    {
        var v = mesh.vertices;
        if (v.Length == 0) return;
        var b = mesh.bounds;
        var s = b.size;
        var axis = s.x <= s.y && s.x <= s.z ? 0 : s.y <= s.z ? 1 : 2;
        var uv = new Vector2[v.Length];
        for (var i = 0; i < v.Length; i++)
        {
            var d = v[i] - b.center;
            float a = axis == 0 ? Mathf.Atan2(d.z, d.y) : axis == 1 ? Mathf.Atan2(d.z, d.x) : Mathf.Atan2(d.y, d.x);
            var across = (axis == 0 ? d.x : axis == 1 ? d.y : d.z) / Mathf.Max(1e-4f, s[axis]) + 0.5f;
            uv[i] = new Vector2(a / (2f * Mathf.PI) + 0.5f, Mathf.Clamp01(across));
        }
        mesh.uv = uv;
    }

    static Texture2D Wound(Color c, bool rainbow)
    {
        const int w = 512, h = 128, strands = 32;
        var t = new Texture2D(w, h, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat };
        var rng = new System.Random(rainbow ? 11 : (int)(c.r * 1000 + c.g * 100 + c.b * 10));
        var jit = Enumerable.Range(0, 64).Select(_ => (float)rng.NextDouble() * 2f - 1f).ToArray();
        float ph1 = (float)rng.NextDouble() * 6.28f, ph2 = (float)rng.NextDouble() * 6.28f;
        var px = new Color[w * h];
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                var u = x / (float)w;
                var P = h / (float)strands;
                var wob = 0.35f * P * Mathf.Sin(2f * Mathf.PI * 2f * u + ph1) + 0.2f * P * Mathf.Sin(2f * Mathf.PI * 5f * u + ph2);
                var tt = (y + wob) / P;
                var f = tt - Mathf.Floor(tt);
                var k = ((int)Mathf.Floor(tt) % 64 + 64) % 64;
                var crown = Mathf.Pow(Mathf.Sin(Mathf.PI * f), 0.6f);
                var col = rainbow ? Color.HSVToRGB(u, 0.85f, 0.95f) : c;
                var lum = (0.74f + 0.26f * crown) * (1f + 0.07f * jit[k] + 0.03f * ((float)rng.NextDouble() * 2f - 1f));
                var o = new Color(col.r * lum, col.g * lum, col.b * lum);
                if (col.maxColorComponent < 0.2f) o += new Color(0.1f, 0.1f, 0.1f) * crown * crown * crown;
                o.a = (rainbow ? 0.55f : 0.3f) * (0.4f + 0.6f * crown * crown);
                px[y * w + x] = o;
            }
        t.SetPixels(px);
        t.Apply(true);
        return t;
    }

    sealed class Surface
    {
        public Texture2D Wind;
        public Color Tint, Spec;
        public float Gloss, Strength;
        public Vector4 Defaults;
    }

    static Dictionary<string, Surface> looks;
    static Texture2D strands, shine;
    static readonly Dictionary<string, Texture2D> pictures = new();
    static Texture2D Picture(string stem, bool linear = false)
    {
        if (pictures.TryGetValue(stem, out var cached) && cached != null) return cached;
        var path = System.IO.Path.Combine(Plugin.Dir, stem + ".png");
        var info = new System.IO.FileInfo(path);
        if (!info.Exists || info.Length > 4 * 1024 * 1024) throw new System.IO.InvalidDataException(stem);
        var bytes = System.IO.File.ReadAllBytes(path);
        if (bytes.Length < 33 || bytes[0] != 137 || bytes[1] != 80 || bytes[2] != 78 || bytes[3] != 71 ||
            bytes[16] != 0 || bytes[17] != 0 || bytes[18] != 4 || bytes[19] != 0 ||
            bytes[20] != 0 || bytes[21] != 0 || bytes[22] != 1 || bytes[23] != 96)
            throw new System.IO.InvalidDataException(stem);
        var tex = new Texture2D(2, 2, TextureFormat.RGBA32, true, linear) { name = "xicarus_" + stem };
        try
        {
            if (!ImageConversion.LoadImage(tex, bytes)) throw new System.IO.InvalidDataException(stem);
            tex.wrapMode = TextureWrapMode.Repeat;
            tex.filterMode = FilterMode.Trilinear;
            tex.anisoLevel = 8;
            return pictures[stem] = tex;
        }
        catch { UnityEngine.Object.Destroy(tex); throw; }
    }

    static void ReadLooks()
    {
        looks = new Dictionary<string, Surface>(StringComparer.Ordinal);
        var path = System.IO.Path.Combine(Plugin.Dir, "roll_look.tsv");
        if (!System.IO.File.Exists(path)) return;
        static float Value(string field)
        {
            var n = float.Parse(field, System.Globalization.CultureInfo.InvariantCulture);
            return n >= 0 && n <= 8 ? n : throw new FormatException("roll value");
        }
        static float[] Group(string field, int size)
        {
            var numbers = field.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (numbers.Length != size) throw new FormatException("roll components");
            return numbers.Select(Value).ToArray();
        }
        static Color Tone(string field)
        {
            var rgb = Group(field, 3);
            return new Color(rgb[0], rgb[1], rgb[2], 1f);
        }
        try
        {
            foreach (var line in System.IO.File.ReadAllLines(path))
            {
                if (string.IsNullOrWhiteSpace(line) || line.StartsWith("#")) continue;
                var f = line.Split('\t');
                if (f.Length != 7 || string.IsNullOrWhiteSpace(f[0]) || (f[1] != "roll_wind" && f[1] != "roll_wind_rainbow"))
                    throw new FormatException("roll row");
                var d = Group(f[6], 2);
                looks.Add(f[0], new Surface { Wind = Picture(f[1]), Tint = Tone(f[2]), Spec = Tone(f[3]),
                    Gloss = Value(f[4]), Strength = Value(f[5]), Defaults = new Vector4(d[0], d[1], 0, 0) });
            }
            strands = Picture("roll_wind_n", true);
            shine = Picture("roll_wind_g");
        }
        catch (Exception e)
        {
            looks.Clear();
            Plugin.Log.LogWarning("Using procedural printer rolls. Incomplete roll artwork: " + e.Message);
        }
    }

    public static void Paint(Material m, Material source, string tpl)
    {
        m.CopyPropertiesFromMaterial(source);
        Neutral(m);
        if (looks == null) ReadLooks();
        var key = PrinterData.Filaments.FirstOrDefault(f => f.Template == tpl)?.Key;
        if (key != null && looks.TryGetValue(key, out var row) && row.Wind != null && strands != null && shine != null && m.HasProperty("_MainTex"))
        {
            m.SetTexture("_MainTex", row.Wind);
            m.SetTextureScale("_MainTex", new Vector2(1f, 1f));
            m.SetTextureOffset("_MainTex", Vector2.zero);
            if (m.HasProperty("_BumpMap")) m.SetTexture("_BumpMap", strands);
            if (m.HasProperty("_SpecMap")) m.SetTexture("_SpecMap", shine);
            if (m.HasProperty("_Color")) m.SetColor("_Color", row.Tint);
            if (m.HasProperty("_SpecColor")) m.SetColor("_SpecColor", row.Spec);
            if (m.HasProperty("_Glossness")) m.SetFloat("_Glossness", row.Gloss);
            if (m.HasProperty("_Specularness")) m.SetFloat("_Specularness", row.Strength);
            if (m.HasProperty("_DefVals")) m.SetVector("_DefVals", row.Defaults);
            if (m.HasProperty("_SpecVals")) m.SetVector("_SpecVals", new Vector4(1, 1, 0, 0));
            return;
        }
        var (name, hex) = PrinterTabs.SpoolInfo(tpl);
        Texture2D tex;
        if (name.IndexOf("rainbow", StringComparison.OrdinalIgnoreCase) >= 0)
            tex = rainbow ??= Wound(Color.white, true);
        else if (!plain.TryGetValue(hex, out tex))
        {
            ColorUtility.TryParseHtmlString("#" + hex, out var c);
            tex = plain[hex] = Wound(c, false);
        }
        if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
    }
}

static class PropLights
{
    static Dictionary<string, string[]> table;

    public static void Attach(GameObject go, string key, string dir)
    {
        if (go == null || key == null) return;
        if (table == null)
        {
            table = new Dictionary<string, string[]>();
            var path = System.IO.Path.Combine(dir, "prop_lights.tsv");
            if (System.IO.File.Exists(path))
                foreach (var line in System.IO.File.ReadAllLines(path))
                {
                    if (line.StartsWith("#")) continue;
                    var f = line.Split('\t');
                    if (f.Length >= 7) table[f[0].ToLowerInvariant()] = f;
                }
        }
        if (!table.TryGetValue(key.ToLowerInvariant(), out var row)) return;
        var mf = go.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(m => m.name.IndexOf("collider", StringComparison.OrdinalIgnoreCase) < 0);
        var host = mf != null ? mf.transform : go.transform;
        if (host.Find("xicarus_light") != null) return;
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        float[] P(string s) => s.Split(' ').Select(x => float.Parse(x, ci)).ToArray();
        var at = P(row[2]);
        var col = P(row[3]);
        var l = new GameObject("xicarus_light").AddComponent<Light>();
        l.transform.SetParent(host, false);
        l.transform.localPosition = new Vector3(at[0], at[1], at[2]);
        l.type = row[1] == "spot" ? LightType.Spot : LightType.Point;
        if (l.type == LightType.Spot)
        {
            var d = row.Length >= 8 ? P(row[7]) : new[] { 0f, -1f, 0f };
            l.transform.localRotation = Quaternion.LookRotation(new Vector3(d[0], d[1], d[2]), Mathf.Abs(d[1]) > 0.9f ? Vector3.forward : Vector3.up);
            l.spotAngle = float.Parse(row[6], ci);
        }
        l.color = new Color(col[0], col[1], col[2]);
        l.intensity = float.Parse(row[4], ci);
        l.range = float.Parse(row[5], ci);
        l.shadows = LightShadows.None;
        if (row.Length >= 9 && int.TryParse(row[8], out var glow) && glow > 0 && mf != null) Glow(mf, glow, l.color);
    }

    static readonly Dictionary<Material, Material> glows = new Dictionary<Material, Material>();

    static void Glow(MeshFilter mf, int start, Color c)
    {
        var r = mf.GetComponent<MeshRenderer>();
        var mesh = mf.sharedMesh;
        if (r == null || mesh == null || !mesh.isReadable) return;
        if (mesh.subMeshCount == 1)
        {
            var t = mesh.triangles;
            if (start * 3 >= t.Length) return;
            mesh.subMeshCount = 2;
            mesh.SetTriangles(t.Take(start * 3).ToArray(), 0);
            mesh.SetTriangles(t.Skip(start * 3).ToArray(), 1);
        }
        var src = r.sharedMaterial;
        if (src == null) return;
        if (!glows.TryGetValue(src, out var g) || g == null)
        {
            var sh = Shader.Find("p0/Reflective/Bumped Emissive Specular SMap");
            g = new Material(src) { name = "xicarus_glow" };
            if (sh != null) g.shader = sh;
            if (g.HasProperty("_EmissionMap")) g.SetTexture("_EmissionMap", Texture2D.whiteTexture);
            if (g.HasProperty("_EmissiveColor")) g.SetColor("_EmissiveColor", c);
            if (g.HasProperty("_EmissionPower")) g.SetFloat("_EmissionPower", 2.5f);
            if (g.HasProperty("_EmissionVisibility")) g.SetFloat("_EmissionVisibility", 1f);
            if (sh == null) g.color = c * 2.5f;
            glows[src] = g;
        }
        r.sharedMaterials = new[] { src, g };
    }
}

static class PropGlass
{
    static Dictionary<string, string[]> table;
    static Material lens;

    public static void Attach(GameObject go, string key, string dir)
    {
        if (go == null || key == null) return;
        if (table == null)
        {
            table = new Dictionary<string, string[]>();
            var path = System.IO.Path.Combine(dir, "prop_glass.tsv");
            if (System.IO.File.Exists(path))
                foreach (var line in System.IO.File.ReadAllLines(path))
                {
                    if (line.StartsWith("#")) continue;
                    var f = line.Split('	');
                    if (f.Length >= 4) table[f[0].ToLowerInvariant()] = f;
                }
        }
        if (!table.TryGetValue(key.ToLowerInvariant(), out var row)) return;
        var mf = go.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(m => m.name.IndexOf("collider", StringComparison.OrdinalIgnoreCase) < 0);
        var host = mf != null ? mf.transform : go.transform;
        if (host.Find("xicarus_glass") != null) return;
        if (lens == null)
        {
            Material g = null;
            foreach (var rr in UnityEngine.Object.FindObjectsOfType<Renderer>())
            {
                foreach (var m in rr.sharedMaterials)
                    if (m != null && m.shader != null && (m.shader.name == "Global Fog/Transparent Reflective Specular" || m.shader.name == "EFT/Glass")) { g = m; break; }
                if (g != null) break;
            }
            g ??= Figurine.Glass();
            if (g == null) return;
            lens = new Material(g) { name = "xicarus_lens_glass" };
            var tint = new Color(0.85f, 0.92f, 1f, 0.12f);
            foreach (var prop in new[] { "_Color", "_TintColor", "_BaseColor", "_GlassColor" })
                if (lens.HasProperty(prop)) lens.SetColor(prop, tint);
        }
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        float[] P(string s) => s.Split(' ').Select(x => float.Parse(x, ci)).ToArray();
        var c = P(row[1]); var n = P(row[2]); var radius = float.Parse(row[3], ci);
        const int seg = 48;
        var v = new List<Vector3> { Vector3.zero };
        for (var i = 0; i < seg; i++) { var a = i * 2f * Mathf.PI / seg; v.Add(new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius)); }
        var count = v.Count;
        v.AddRange(v.ToArray());
        var t = new List<int>();
        for (var i = 0; i < seg; i++)
        {
            int a = 1 + i, b = 1 + (i + 1) % seg;
            t.AddRange(new[] { 0, b, a });
            t.AddRange(new[] { count, count + a, count + b });
        }
        var nrm = Enumerable.Repeat(Vector3.up, count).Concat(Enumerable.Repeat(Vector3.down, count)).ToArray();
        var mesh = new Mesh { name = "xicarus_lens" };
        mesh.SetVertices(v.ToArray()); mesh.SetNormals(nrm.ToArray()); mesh.SetTriangles(t.ToArray(), 0);
        mesh.SetUVs(0, v.Select(p => new Vector2(p.x / radius * 0.5f + 0.5f, p.z / radius * 0.5f + 0.5f)).ToArray());
        var disc = new GameObject("xicarus_glass");
        disc.transform.SetParent(host, false);
        disc.transform.localPosition = new Vector3(c[0], c[1], c[2]);
        disc.transform.localRotation = Quaternion.FromToRotation(Vector3.up, new Vector3(n[0], n[1], n[2]));
        disc.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = disc.AddComponent<MeshRenderer>();
        r.sharedMaterial = lens;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        Plugin.Log.LogInfo($"prop glass on {key}: {lens.shader.name}, r {radius} at {c[0]} {c[1]} {c[2]}");
    }
}

class StagedProp : MonoBehaviour
{
    public StagedProp(IntPtr ptr) : base(ptr) { }

    public string kind, source;
    public int line;
    public void Set(string k, string s, int l) { kind = k; source = s; line = l; }
}

class LaptopScreen : MonoBehaviour
{
    public LaptopScreen(IntPtr ptr) : base(ptr) { }

    static Texture2D idle, printing;
    Renderer screen;
    Material mat;
    int shown = -1;
    float next;

    static Texture2D Load(ref Texture2D tex, string name)
    {
        if (tex != null) return tex;
        var path = System.IO.Path.Combine(Plugin.Dir, "laptop", name);
        if (!System.IO.File.Exists(path)) return null;
        tex = new Texture2D(2, 2, TextureFormat.RGB24, true) { name = "xicarus_laptop_" + name, anisoLevel = 4 };
        ImageConversion.LoadImage(tex, System.IO.File.ReadAllBytes(path));
        return tex;
    }

    public Renderer Screen => screen;

    void Update()
    {
        if (UnityEngine.Time.time < next) return;
        next = UnityEngine.Time.time + 1f;
        if (screen == null)
        {
            var rs = GetComponentsInChildren<MeshRenderer>(true);
            screen = rs.FirstOrDefault(r => r.name == "Quad")
                     ?? rs.Where(r => r.GetComponent<MeshFilter>()?.sharedMesh?.vertexCount <= 8).OrderByDescending(r => r.bounds.size.sqrMagnitude).FirstOrDefault();
            if (screen == null) return;
            mat = new Material(screen.sharedMaterial) { name = "xicarus_laptop_screen" };
            screen.sharedMaterial = mat;
            shown = -1;

        }
        var busy = PrintView.Showing != null ? 1 : 0;
        if (busy == shown) return;
        var tex = busy == 1 ? Load(ref printing, "device_printing.jpg") : Load(ref idle, "slicer_idle.jpg");
        if (tex == null) return;
        foreach (var prop in new[] { "_MainTex", "_EmissionMap", "_Illum", "_EmissionTex" })
            if (mat.HasProperty(prop)) mat.SetTexture(prop, tex);
        if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", new Color(0.85f, 0.85f, 0.85f));
        if (mat.HasProperty("_EmissionPower")) mat.SetFloat("_EmissionPower", 1f);
        mat.color = new Color(0.5f, 0.5f, 0.5f);
        shown = busy;
    }
}

sealed class PrinterTrophies : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() => AccessTools.Method(typeof(HideoutCustomizationItemsInstaller), nameof(HideoutCustomizationItemsInstaller.Init));

    public static readonly List<Transform> Points = new List<Transform>();
    public static Transform Poster;
    static readonly Vector3[] Spots = { new Vector3(-0.08f, 0.0650f, 0.06f), new Vector3(0f, 0.0650f, 0.06f), new Vector3(0.08f, 0.0650f, 0.06f) };

    [PatchPrefix]
    static void Prefix(HideoutCustomizationItemsInstaller __instance)
    {
        if (Plugin.Registered == null) return;
        var src = __instance._statuettesPoint;
        if (src == null || src.Length == 0 || src.Any(p => p != null && p.name.StartsWith("Statuette_Printer"))) return;
        var proto = src.FirstOrDefault(p => p != null);
        if (proto == null) return;
        var list = src.ToList();
        Points.Clear();
        for (var i = 0; i < Spots.Length; i++)
        {
            var go = UnityEngine.Object.Instantiate(proto.gameObject, proto.transform.parent);
            go.name = "Statuette_Printer_" + (i + 1);
            foreach (var m in go.GetComponentsInChildren<StashItemModel>(true)) UnityEngine.Object.Destroy(m.gameObject);
            list.Add(go.GetComponent<HideoutCustomizationItemModelSpawnPoint>());
            Points.Add(go.transform);
        }
        __instance._statuettesPoint = list.ToArray();
        var psrc = __instance._postersPoints;
        var pproto = psrc?.FirstOrDefault(p => p != null);
        if (pproto != null && !psrc.Any(p => p != null && p.name.StartsWith("Poster_Printer")))
        {
            var go = UnityEngine.Object.Instantiate(pproto.gameObject, pproto.transform.parent);
            go.name = "Poster_Printer_1";
            foreach (var m in go.GetComponentsInChildren<StashItemModel>(true)) UnityEngine.Object.Destroy(m.gameObject);
            __instance._postersPoints = psrc.Concat(new[] { go.GetComponent<HideoutCustomizationItemModelSpawnPoint>() }).ToArray();
            Poster = go.transform;
            var wall = Physics.Raycast(pproto.transform.position + pproto.transform.forward * 0.3f, -pproto.transform.forward, out var hit, 0.6f) ? hit.normal : Vector3.zero;
            Plugin.Log.LogInfo($"poster point {pproto.name}: forward {pproto.transform.forward} up {pproto.transform.up} wall normal {wall}");
        }
        Place();
    }

    public static void Place()
    {
        var fig = Figurine.Main;
        if (fig == null) return;
        var t = fig.transform;
        for (var i = 0; i < Points.Count && i < Spots.Length; i++)
        {
            if (Points[i] == null) continue;
            Points[i].position = t.TransformPoint(Spots[i]);
            Points[i].rotation = t.rotation;
        }
        if (Poster != null && Plugin.posterAt.HasValue) { Poster.position = Plugin.posterAt.Value; Poster.rotation = Plugin.posterRot; }
    }
}

public static class PrinterData
{
    public sealed class ColourChoice { public string Id, Reason; public bool Ok; public float MissingGrams; public int Level; }
    public sealed class DesignFile { public string Template, Name; public bool Owned; public List<string> Sources = new List<string>(), Quests = new List<string>(), Places = new List<string>(); public Offer Offer; }
    public sealed class Offer { public string Source, TraderId, TraderName, Portrait, Reason; public int LoyaltyLevel; public bool Unlocked; public float Roubles; }
    public sealed class Buying { public int Count; public float Roubles, ShortBy; public bool Complete; internal string Stamp; public bool Affordable => ShortBy <= 0f; }
    public class Needed { public string Template, Name, Hex, Reason; public float Need, Have; public Offer Offer; public Buying Buy; public float Missing => Math.Max(0f, Need - Have); public bool Enough => Missing <= 0f; }
    public sealed class Material : Needed { }
    public sealed class BoughtPart : Needed { }
    public sealed class Shopping { public Buying Buy; public List<BoughtPart> Bought = new List<BoughtPart>(); public List<Material> Hardware = new List<Material>(), Filament = new List<Material>(); public List<Node> Nodes; }
    public sealed class Part { public string Recipe, Template, Name, TileId; public float Grams, Seconds; }
    public sealed class Node { public string Template, Slot; public int Parent; public string[] Spools; }

    public sealed class Tile
    {
        public string Id, Name, Group, Kind, Picture, Colour, Reason, Blocked;
        public List<ColourChoice> ColourChoices = new List<ColourChoice>();
        public float Grams, Seconds;
        public string JoinId;
        public int JoinMax;
        public List<string> JoinColours = new List<string>();
        public int Level, Printed, Own;
        public bool Locked, Favourite;
        public List<DesignFile> Designs = new List<DesignFile>();
        public List<Material> Filament = new List<Material>(), Hardware = new List<Material>();
        public List<BoughtPart> Bought = new List<BoughtPart>();
        public Buying Buy;
        public List<Part> Parts = new List<Part>();
        public List<Node> Nodes = new List<Node>();
        public bool CanPrint => Reason == null;
        public bool LevelOk => PrinterData.Level >= Level;
        public Item PictureItem() => Pictures.Of(Nodes, Name);
    }

    public sealed class Colour { public string Id, Name; public string[] Hexes, Filaments; public bool Fibre; }
    public sealed class Filament { public string Template, Key, Name, Hex, Seller; public bool Fibre; public float Grams; public int Spools; public Offer Offer; }
    public sealed class JobPart { public string Recipe; public string[] Spools; }

    public static bool HasAms => Level >= 2;
    public static bool HasDryBox => Level >= 3;
    public static int ActiveMax { get; private set; } = 1;
    public static int ActiveNow => Jobs.Count(j => j.Printer > 0);
    static int lastNative = -1;
    static IntPtr nativeArea;
    public static void NoticeNativeLevel(int value, IntPtr handle)
    {
        if (value < 0 || (nativeArea == handle && lastNative == value)) return;
        nativeArea = handle;
        lastNative = value;
        if (value != Level) Ready = false;
        nextPoll = 0;
    }

    static void ReadEquipment(System.Text.Json.JsonElement o)
    {
        int old = Level;
        Level = (int)N(o, "level");
        int limit = Level >= 4 ? 2 : 1;
        ActiveMax = o.TryGetProperty("activeMax", out _) ? Math.Clamp((int)N(o, "activeMax"), 0, limit) : limit;
        if (Level != old) { Ready = false; nextPoll = 0; }
    }

    static void Forecast()
    {
        if (ActiveMax <= 0) { foreach (var j in Jobs) j.Target = 0; return; }
        var lanes = ActiveMax;
        var free = new double[lanes];
        foreach (var j in Jobs)
        {
            if (j.LeftThen <= 0 || j.Target < 1 || j.Target > lanes || free[j.Target - 1] > 0) { j.Target = 0; continue; }
            free[j.Target - 1] = j.LeftThen;
        }
        foreach (var j in Jobs)
        {
            if (j.LeftThen <= 0 || j.Target != 0) continue;
            var bed = lanes > 1 && free[1] < free[0] ? 1 : 0;
            j.Target = bed + 1;
            j.Delay = free[bed];
            free[bed] += j.LeftThen;
        }
    }

    public sealed class Job
    {
        public string Id, Name, Picture, Kind, ColourName;
        public int Count;
        public float Seconds, Grams;
        public string[] Hexes;
        public List<JobPart> Parts = new List<JobPart>();
        public List<int> PlateSizes = new List<int>();
        public List<string> Missing = new List<string>();
        public List<Node> Nodes;
        public int MissingCount;
        internal int Target, LastBed;
        internal int Bed;
        internal double Ended = double.MaxValue;
        internal int DisplayBed => Target > 0 ? Target : LastBed;
        internal double Delay, LeftThen;
        internal double LeftNow => Math.Max(0, LeftThen - Math.Max(0, Clock() - Delay));
        public int Printer => Clock() >= Delay && LeftNow > 0 ? Target : 0;
        bool canCancel, canMove;
        public bool CanCancel { get => canCancel && Printer == 0 && LeftNow > 0; set => canCancel = value; }
        public bool CanMove { get => canMove && Printer == 0 && LeftNow > 0; set => canMove = value; }
        public float Left => (float)(LeftNow / Speed);
        public float Progress => Seconds > 0f ? Mathf.Clamp01(1f - (float)(LeftNow / Seconds)) : 1f;
        public float StartsIn => (float)(Math.Max(0, Delay - Clock()) / Speed);
        internal bool Confirmed => LeftThen <= 0;
        internal bool Syncing => !Confirmed && LeftNow <= 0;
        internal bool FlushRequested;
        public string Status => Confirmed ? "Done" : Syncing ? "Syncing" : Printer == 0 ? "Waiting" : Paused ? "Paused" : "Printing";
        public int Plate => Printer > 0 ? PrintView.PlateFor(Printer) : 0;
        public int Plates => PrintView.PlatesOf(this);
    }

    public sealed class RecentJob { public string Id, Name, Picture, ColourName, Reason; public List<Node> Nodes; public int Count; public string[] Hexes; public bool CanPrint => Reason == null; }
    public sealed class LostSet { public List<string> Names = new List<string>(); public List<List<Node>> Builds = new List<List<Node>>(); public int Count; public float Grams, Seconds; public string Reason; public bool CanPrint => Reason == null; }
    public sealed class PlatePart { public string Recipe; public string[] Spools; public float X, Y, Angle; }

    public static bool Ready { get; private set; }
    public static bool Busy { get; private set; }
    public static string Error { get; private set; }
    public static int Level { get; private set; }
    public static bool Powered { get; private set; } = true;
    public static int WaitingMax { get; private set; }
    public static int WaitingNow => Jobs.Count(j => j.LeftNow > 0 && j.Printer == 0);
    public static bool StashFull { get; private set; }
    public static float Roubles { get; private set; }
    public static int JustBought { get; private set; }
    public static bool UseStashParts { get; private set; } = true;
    public static List<Tile> Tiles { get; private set; } = new List<Tile>();
    public static List<Job> Jobs { get; private set; } = new List<Job>();
    public static List<RecentJob> Recent { get; private set; } = new List<RecentJob>();
    public static LostSet Lost { get; private set; }
    public static List<Filament> Filaments { get; private set; } = new List<Filament>();
    public static Dictionary<string, Colour> Colours { get; private set; } = new Dictionary<string, Colour>();
    public static event Action Changed;
    public static int Revision { get; private set; }
    public static Job Current => CurrentFor(1) ?? CurrentFor(2);
    public static Job CurrentFor(int machine) => machine < 1 || machine > 2 ? null : Jobs.FirstOrDefault(j => j.Printer == machine);

    static double speed = 1, answeredAt;
    public static bool Paused => speed <= 0 || ActiveMax == 0;
    public static double Rate => Paused ? 0d : speed;
    static double Speed => Paused ? 1.0 : speed;
    static double Clock() => Math.Max(0, Time.realtimeSinceStartupAsDouble - answeredAt) * Rate;

    public static void Refresh() => Run(() => Fetch(true));
    public static void Print(string tileId, int count = 1, string colourId = null) => Run(() => Order("print", new() { ["Tile"] = tileId, ["Count"] = count, ["Colour"] = colourId }));
    public static void BuyMissing(string tileId, int count = 1, string colourId = null) => Run(() => Purchase(tileId, "all", count, colourId, s => s.Buy));
    public static void BuyPart(string tileId, string template, int count = 1, string colourId = null) =>
        Run(() => Purchase(tileId, template, count, colourId, s => s.Bought.Cast<Needed>().Concat(s.Hardware).Concat(s.Filament).FirstOrDefault(x => x.Template == template)?.Buy));
    public static void PrintAgain(string recentId) => Run(() => Order("again", new() { ["Order"] = recentId }));
    public static void ReplaceLost() => Run(() => Order("lost", new()));
    public static void Cancel(string jobId) => Run(() => Order("cancel", new() { ["Order"] = jobId }));
    public static void Move(string jobId, int index) => Run(() => Order("move", new() { ["Order"] = jobId, ["Index"] = index }));
    public static void Recycle(IEnumerable<string> itemIds, Action<bool> done = null) { if (Level < 4) { done?.Invoke(false); return; } var ids = itemIds.ToArray(); Run(() => Order("recycle", new() { ["Items"] = ids }), done); }
    public static void Deliver() => Run(() => Order("deliver", new()));
    public static void Box(string spool, Action<bool> done) => Run(() => Order(spool == null ? "unbox" : "box", new() { ["Items"] = spool == null ? null : new[] { spool } }), done);
    public static void ForgetLost() => Run(() => Set(new() { ["ForgetLost"] = true }));
    public static void SetColour(string tileId, string colourId) => Run(() => Set(new() { ["Tile"] = tileId, ["Colour"] = colourId ?? "" }));
    public static void ForgetMix(string colourId) => Run(() => Set(new() { ["ForgetMix"] = colourId }));
    public static void SetFavourite(string tileId, bool on) => Run(() => Set(new() { ["Tile"] = tileId, ["Favourite"] = on }));
    public static void SetUseStashParts(bool on) => Run(() => Set(new() { ["UseStash"] = on }));

    public static void PrintPlates(IEnumerable<IEnumerable<PlatePart>> plates, Action<bool> done = null)
    {
        var all = plates.Select(p => p.ToList()).Where(p => p.Count > 0).ToList();
        Run(async () =>
        {
            var had = new HashSet<string>(Jobs.Select(j => j.Id));
            var ok = await Order("plates", new() { ["Plates"] = all.Select(p => p.Select(x => new Dictionary<string, object> { ["Recipe"] = x.Recipe, ["Spools"] = x.Spools }).ToArray()).ToArray() });
            var job = ok ? Jobs.LastOrDefault(j => j.Kind == "Plate" && !had.Contains(j.Id)) : null;
            if (job != null) PrintView.KeepLayout(job.Id, all.SelectMany(p => p).ToList());
            return ok;
        }, done);
    }

    static readonly Dictionary<string, Shopping> shops = new Dictionary<string, Shopping>();
    static readonly HashSet<string> asked = new HashSet<string>();
    public static Shopping ShoppingFor(string tileId, int count = 1, string colourId = null, bool alone = false)
    {
        var key = ShopKey(tileId, count, colourId);
        if (shops.TryGetValue(key, out var s)) return s;
        AskShops(tileId, count, colourId, alone);
        return null;
    }

    static string ShopKey(string tile, int count, string colour) => tile + "|" + count + "|" + (Tiles.FirstOrDefault(t => t.Id == tile)?.Colour == colour ? "" : colour);

    static async void AskShops(string tile, int count, string colour, bool alone)
    {
        var all = "*|" + count + "|" + colour;
        if (!asked.Add(alone ? ShopKey(tile, count, colour) : all)) return;
        if (!alone) tile = "";
        try { if (await FetchShops(tile, count, colour)) Raise(); }
        catch (Exception e) { Plugin.Log.LogWarning("printer: " + e.Message); }
    }

    static async System.Threading.Tasks.Task<bool> FetchShops(string tile, int count, string colour)
    {
        var body = new Dictionary<string, object> { ["Tile"] = tile, ["Count"] = count };
        if (colour != null) body["Colour"] = colour;
        var round = answers;
        using var doc = System.Text.Json.JsonDocument.Parse(await SPTushonka.Common.Http.RequestHandler.PostJsonAsync("/xicarus/printer/shop", System.Text.Json.JsonSerializer.Serialize(body)));
        if (round != answers || !B(doc.RootElement, "ok")) return false;
        foreach (var x in doc.RootElement.GetProperty("shops").EnumerateObject()) shops[ShopKey(x.Name, count, colour)] = ReadShop(x.Value);
        return true;
    }

    static async System.Threading.Tasks.Task<bool> Purchase(string tile, string what, int count, string colour, Func<Shopping, Buying> of)
    {
        if (!shops.TryGetValue(ShopKey(tile, count, colour), out var s))
        {
            await FetchShops(tile, count, colour);
            Error = "Check the price";
            return false;
        }
        var buy = of(s);
        if (buy == null) { Error = "Nothing to buy"; return false; }
        if (!await Order("buy", new() { ["Tile"] = tile, ["What"] = what, ["Count"] = count, ["Colour"] = colour, ["Stamp"] = buy.Stamp })) return false;
        JustBought = buy.Count;
        return true;
    }

    static async void Run(Func<System.Threading.Tasks.Task<bool>> what, Action<bool> done = null)
    {
        if (Busy) { done?.Invoke(false); return; }
        Busy = true;
        Error = null;
        JustBought = 0;
        Raise();
        var ok = false;
        try { ok = await what(); }
        catch (Exception e) { Error = "The printer could not reach the server"; Plugin.Log.LogWarning("printer: " + e); }
        finally { Busy = false; }
        try { done?.Invoke(ok); } catch (Exception e) { Plugin.Log.LogWarning("printer: " + e); }
        Raise();
    }

    static void Raise()
    {
        Revision++;
        try { Changed?.Invoke(); } catch (Exception e) { Plugin.Log.LogWarning("printer menu: " + e); }
    }

    static async System.Threading.Tasks.Task<bool> Order(string what, Dictionary<string, object> body)
    {
        var token = Guid.NewGuid().ToString("N");
        body["Action"] = "XicarusPrinter";
        body["Do"] = what;
        body["Token"] = token;
        var failed = await Send(System.Text.Json.JsonSerializer.Serialize(body.Where(kv => kv.Value != null).ToDictionary(kv => kv.Key, kv => kv.Value)));
        if (failed != null) { Error = failed; await Fetch(true); return false; }
        var until = Time.realtimeSinceStartupAsDouble + 15.0;
        for (var pause = 50; !(await Fetch(false) && lastToken == token) && Time.realtimeSinceStartupAsDouble < until; pause = Math.Min(pause * 2, 500))
            await System.Threading.Tasks.Task.Delay(pause);
        var answer = await Fetch(true);
        Error = answer && lastToken == token ? lastError : "Printer offline";
        if (Error == null && (what == "deliver" || what == "cancel" || what == "buy")) Painter.Changed();
        return Error == null;
    }

    static async System.Threading.Tasks.Task<string> Send(string json)
    {
        var session = Session?.TryCast<ClientBackendSession>();
        if (session == null) return "Not connected";
        var wait = new System.Threading.Tasks.TaskCompletionSource<string>();
        Comfort.Common.Callback back = (Action<Comfort.Common.IResult>)(r => wait.TrySetResult(r == null || r.Succeed ? null : r.Error ?? "Order declined"));
        session.SendOperationQueued(Newtonsoft.Json.Linq.JObject.Parse(json), back);
        _ = session.FlushOperationQueue();
        var first = await System.Threading.Tasks.Task.WhenAny(wait.Task, System.Threading.Tasks.Task.Delay(30000));
        return first == wait.Task ? wait.Task.Result : "Server offline";
    }

    static async System.Threading.Tasks.Task<bool> Set(Dictionary<string, object> body) =>
        Read(await SPTushonka.Common.Http.RequestHandler.PostJsonAsync("/xicarus/printer/set", System.Text.Json.JsonSerializer.Serialize(body)));

    static async System.Threading.Tasks.Task<bool> Fetch(bool full) => await StateReply(full) == true;

    static async System.Threading.Tasks.Task<bool?> StateReply(bool full) =>
        ReadReply(await SPTushonka.Common.Http.RequestHandler.PostJsonAsync("/xicarus/printer/state", full ? "{\"Full\":true}" : "{\"Full\":false}"));

    static double nextPoll;
    static int silentPolls;
    static bool raid, polling;

    internal static IEftSession Session { get { try { return SPTushonka.Reflection.Utils.PatchConstants.BackEndSession; } catch { return null; } } }

    internal static bool InRaid => Comfort.Common.Singleton<AbstractGame>.Instantiated && Comfort.Common.Singleton<AbstractGame>.Instance.TryCast<HideoutGame>() == null;

    static HashSet<string> told;
    static void Announce()
    {
        var done = Jobs.Where(j => j.LeftThen <= 0 && (j.Kind == "Print" || j.Kind == "Plate")).ToList();
        if (told != null)
            foreach (var name in done.Where(j => !told.Contains(j.Id)).Select(j => j.Name).Distinct())
                NotificationManager.DisplayMessageNotification(name + " ready");
        told = done.Select(j => j.Id).ToHashSet();
    }

    static readonly HashSet<string> taking = new HashSet<string>();
    internal static bool Taking(Job j) => taking.Contains(j.Id);
    public static List<Job> Resting => Jobs.Where(j => j.LeftThen <= 0 && !Taking(j) && PrintView.Rests(j)).ToList();
    public static void Take(string id = null)
    {
        var ids = (id == null ? Resting : Jobs.Where(j => j.LeftThen <= 0 && j.Id == id)).Select(j => j.Id).ToArray();
        if (ids.Length == 0 || Busy) return;
        foreach (var i in ids) taking.Add(i);
        Run(() => Order("deliver", new() { ["Order"] = string.Join(",", ids) }), ok =>
        {
            taking.Clear();
            if (Error != null) NotificationManager.DisplayWarningNotification(Error);
            else if (Jobs.Any(j => ids.Contains(j.Id))) NotificationManager.DisplayWarningNotification("Stash full");
        });
    }

    static bool CheckFinish()
    {
        var due = false;
        foreach (var j in Jobs)
        {
            if (j.FlushRequested || !j.Syncing) continue;
            j.FlushRequested = true;
            due = true;
        }
        return due;
    }

    public static async void Poll()
    {
        if (InRaid) { raid = true; return; }
        if (raid) { raid = false; Ready = false; nextPoll = Time.realtimeSinceStartupAsDouble + 5; }
        if (Busy || polling || Session?.Profile == null) return;
        if (silentPolls > 0 && Time.realtimeSinceStartupAsDouble < nextPoll) return;
        if (!(Ready && CheckFinish()) && Time.realtimeSinceStartupAsDouble < nextPoll) return;
        polling = true;
        try
        {
            var reply = await StateReply(!Ready);
            if (reply == true && !Ready && !Busy && !InRaid) reply = await StateReply(true);
            if (!reply.HasValue)
            {
                silentPolls = Math.Min(3, silentPolls + 1);
                nextPoll = Time.realtimeSinceStartupAsDouble + 30 * silentPolls;
                return;
            }
            silentPolls = 0;
            var ok = reply.Value;
            var next = Jobs.Where(j => j.Printer > 0).Select(j => (double)j.Left).DefaultIfEmpty(120).Min();
            if (ActiveNow > 0 && (Paused || !Powered)) next = Math.Min(next, 9);
            nextPoll = Time.realtimeSinceStartupAsDouble + (ok ? Math.Clamp(next + 1, 3, StashFull ? 20 : 60) : 15);
            if (ok) Announce();
            var off = Jobs.Where(j => j.LeftThen <= 0 && !PrintView.Rests(j)).Select(j => j.Id).ToArray();
            if (ok && deliverable && off.Length > 0 && !Busy && !InRaid)
            {
                Run(() => Order("deliver", new() { ["Order"] = string.Join(",", off) }));
                nextPoll = Math.Max(nextPoll, Time.realtimeSinceStartupAsDouble + 10);
            }
        }
        catch (Exception e) { nextPoll = Time.realtimeSinceStartupAsDouble + 30; Plugin.Log.LogWarning("printer poll: " + e.Message); }
        finally { polling = false; }
    }

    static bool deliverable;
    static string lastToken, lastError, seen;

    static string S(System.Text.Json.JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.String ? v.GetString() : null;
    static float N(System.Text.Json.JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.Number ? (float)v.GetDouble() : 0f;
    static bool B(System.Text.Json.JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.True;
    static IEnumerable<System.Text.Json.JsonElement> L(System.Text.Json.JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.Array ? v.EnumerateArray().ToList() : new List<System.Text.Json.JsonElement>();
    static string[] Strings(System.Text.Json.JsonElement e, string k) => L(e, k).Select(x => x.GetString()).ToArray();

    static readonly Dictionary<string, string> hexes = new Dictionary<string, string>(), names = new Dictionary<string, string>();
    static string Hex(string tpl) => tpl != null && tpl.IndexOf('#') is var tone and > 0 ? tpl.Substring(tone + 1) : hexes.TryGetValue(tpl ?? "", out var h) ? h : PrinterTabs.SpoolInfo(tpl ?? "").hex;
    static string[] HexesOf(IEnumerable<string> spools) => spools.Select(Hex).Distinct().ToArray();

    public static string NameOf(string tpl)
    {
        if (string.IsNullOrEmpty(tpl)) return "";
        if (names.TryGetValue(tpl, out var n)) return n;
        try { n = new MongoID(tpl).LocalizedName(); } catch { n = tpl; }
        return names[tpl] = n;
    }

    static List<Node> ReadNodes(System.Text.Json.JsonElement e) => e.ValueKind != System.Text.Json.JsonValueKind.Array ? null : e.EnumerateArray().Select(p => new Node
    { Template = S(p, "tpl"), Slot = S(p, "slot"), Parent = (int)N(p, "parent"), Spools = p.TryGetProperty("spools", out var x) && x.ValueKind == System.Text.Json.JsonValueKind.Array ? Strings(p, "spools") : null }).ToList();
    static List<Node> NodesIn(System.Text.Json.JsonElement e, string k) => e.TryGetProperty(k, out var v) ? ReadNodes(v) : null;
    public static Item PictureOf(List<Node> nodes, string name) => nodes == null || nodes.Count == 0 ? null : Pictures.Of(nodes, name);

    static bool Read(string json) => ReadReply(json) == true;

    static bool? ReadReply(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        using var doc = System.Text.Json.JsonDocument.Parse(json);
        var o = doc.RootElement;
        if (o.ValueKind == System.Text.Json.JsonValueKind.Null) return null;
        if (o.ValueKind != System.Text.Json.JsonValueKind.Object)
            throw new System.Text.Json.JsonException("Unexpected printer state response");
        if (!B(o, "ok")) { Plugin.Log.LogWarning("printer: " + (S(o, "err") ?? "no answer")); return false; }
        Powered = B(o, "powered");
        speed = o.TryGetProperty("speed", out var rate) && rate.ValueKind == System.Text.Json.JsonValueKind.Number
            && rate.TryGetDouble(out double measured) && double.IsFinite(measured) ? Math.Max(0d, measured) : 1d;
        answeredAt = Time.realtimeSinceStartupAsDouble;
        ReadEquipment(o);
        WaitingMax = (int)N(o, "waitingMax");
        deliverable = B(o, "deliver");
        StashFull = B(o, "stashFull");
        (lastToken, lastError) = (S(o, "token"), S(o, "error"));
        foreach (var f in L(o, "filaments")) hexes[S(f, "tpl")] = S(f, "hex");
        var previousJobs = Jobs;
        Jobs = L(o, "jobs").Select(j => new Job
        {
            Id = S(j, "id"), Name = S(j, "name"), Picture = S(j, "picture"), Nodes = NodesIn(j, "nodes"), Kind = S(j, "kind"), ColourName = S(j, "colour"), Count = (int)N(j, "count"),
            Seconds = N(j, "seconds"), LeftThen = N(j, "left"), Target = (int)N(j, "printer"), Grams = N(j, "grams"), Hexes = HexesOf(Strings(j, "spools")),
            Parts = L(j, "parts").Select(p => new JobPart { Recipe = S(p, "Recipe"), Spools = Strings(p, "Spools") }).ToList(),
            PlateSizes = L(j, "plates").Select(p => p.GetInt32()).ToList(), Missing = Strings(j, "missing").Select(NameOf).ToList(), MissingCount = (int)N(j, "missingCount"),
            CanCancel = B(j, "canCancel"), CanMove = B(j, "waiting"), Bed = (int)N(j, "bed"),
            Ended = N(j, "left") <= 0 && j.TryGetProperty("ended", out var ended) && ended.TryGetDouble(out var at) ? at : double.MaxValue,
        }).ToList();
        Forecast();
        foreach (var j in Jobs)
            if (j.LeftThen <= 0 && !string.IsNullOrEmpty(j.Id))
                j.LastBed = j.Bed > 0 ? j.Bed : previousJobs.FirstOrDefault(old => old.Id == j.Id)?.DisplayBed ?? 0;
        var full = o.TryGetProperty("tiles", out _);
        if (full) { ReadAll(o); Ready = true; }
        SpoolPour.Read(o, Session);
        DryBox.Read(o);
        PrinterTabs.Sync(L(o, "slots").Select(x => ((int)N(x, "i"), S(x, "id"), N(x, "grams"))).ToList(), full ? L(o, "stock").ToDictionary(x => S(x, "id"), x => N(x, "grams")) : null);
        var now = $"{Level}|{Powered}|{Rate}|{StashFull}|{HasAms}|{HasDryBox}|{ActiveMax}|" + string.Join(",", Jobs.Select(j => j.Id + j.Count + j.Printer + (j.LeftThen <= 0)));
        if (silentPolls != 0) { silentPolls = 0; nextPoll = 0; }
        if (full || now != seen) { seen = now; Raise(); }
        return true;
    }

    static int answers;

    static Offer ReadOffer(System.Text.Json.JsonElement e) => !e.TryGetProperty("offer", out var o) || o.ValueKind != System.Text.Json.JsonValueKind.Object ? null : new Offer
    { Source = S(o, "source"), TraderId = S(o, "trader"), TraderName = S(o, "name"), Portrait = S(o, "portrait"), LoyaltyLevel = (int)N(o, "level"), Unlocked = B(o, "unlocked"), Reason = S(o, "reason"), Roubles = N(o, "roubles") };

    static Buying ReadBuy(System.Text.Json.JsonElement e) => !e.TryGetProperty("buy", out var b) || b.ValueKind != System.Text.Json.JsonValueKind.Object ? null : new Buying
    { Count = (int)N(b, "count"), Roubles = N(b, "roubles"), ShortBy = N(b, "shortBy"), Complete = B(b, "complete"), Stamp = S(b, "stamp") };

    static Shopping ReadShop(System.Text.Json.JsonElement e)
    {
        T Line<T>(System.Text.Json.JsonElement l, T n) where T : Needed
        {
            (n.Template, n.Need, n.Have, n.Reason, n.Offer, n.Buy) = (S(l, "tpl"), N(l, "need"), N(l, "have"), S(l, "reason"), ReadOffer(l), ReadBuy(l));
            var spool = S(l, "kind") == "Filament";
            n.Name = spool ? Filaments.FirstOrDefault(f => f.Template == n.Template)?.Name ?? NameOf(n.Template) : NameOf(n.Template);
            if (spool) n.Hex = Hex(n.Template);
            return n;
        }
        List<T> Of<T>(string kind) where T : Needed, new() => L(e, "lines").Where(l => S(l, "kind") == kind).Select(l => Line(l, new T())).ToList();
        return new Shopping { Buy = ReadBuy(e), Bought = Of<BoughtPart>("Part"), Hardware = Of<Material>("Hardware"), Filament = Of<Material>("Filament"), Nodes = NodesIn(e, "nodes") };
    }

    static void ReadAll(System.Text.Json.JsonElement o)
    {
        answers++;
        shops.Clear();
        asked.Clear();
        Roubles = N(o, "roubles");
        UseStashParts = B(o, "useStash");
        Filaments = L(o, "filaments").Select(f => new Filament { Template = S(f, "tpl"), Key = S(f, "key"), Name = S(f, "name"), Hex = S(f, "hex"), Seller = S(f, "seller"), Offer = ReadOffer(f), Fibre = B(f, "fibre"), Grams = N(f, "grams"), Spools = (int)N(f, "spools") }).ToList();
        var called = Filaments.ToDictionary(f => f.Template, f => f.Name);
        Colours = L(o, "colours").Select(c => new Colour { Id = S(c, "id"), Name = S(c, "name"), Filaments = Strings(c, "spools"), Hexes = HexesOf(Strings(c, L(c, "look").Any() ? "look" : "spools")), Fibre = B(c, "fibre") }).ToDictionary(c => c.Id);
        Tiles = L(o, "tiles").Select(t => new Tile
        {
            Id = S(t, "id"), Name = S(t, "name"), Group = S(t, "group"), Kind = S(t, "kind"), Picture = S(t, "picture"), Colour = S(t, "colour"), Reason = S(t, "reason"), Blocked = S(t, "why"),
            JoinId = S(t, "joinId"), JoinMax = (int)N(t, "joinMax"), JoinColours = Strings(t, "joinColours").ToList(),
            ColourChoices = L(t, "choices").Select(c => new ColourChoice { Id = S(c, "id"), Level = (int)N(c, "level"), Reason = S(c, "reason"), MissingGrams = N(c, "missing"), Ok = N(c, "missing") <= 0f && N(c, "level") <= Level && S(c, "reason") == null }).ToList(),
            Grams = N(t, "grams"), Seconds = N(t, "seconds"), Level = (int)N(t, "level"), Printed = (int)N(t, "printed"), Locked = B(t, "locked"), Favourite = B(t, "favourite"),
            Designs = L(t, "designs").Select(d => new DesignFile { Template = S(d, "tpl"), Name = S(d, "name"), Owned = B(d, "owned"), Sources = Strings(d, "sources").ToList(), Quests = Strings(d, "quests").ToList(), Places = Strings(d, "places").ToList(), Offer = ReadOffer(d) }).ToList(),
            Parts = L(t, "parts").Select(p => new Part { Recipe = S(p, "recipe"), Template = S(p, "tpl"), Name = NameOf(S(p, "tpl")), TileId = S(p, "tile"), Grams = N(p, "grams"), Seconds = N(p, "seconds") }).ToList(),
            Nodes = NodesIn(t, "nodes") ?? new List<Node>(), Own = (int)N(t, "own"),
        }).ToList();
        foreach (var (t, x) in Tiles.Zip(L(o, "tiles"), (t, x) => (t, x)))
        {
            var shop = shops[ShopKey(t.Id, 1, null)] = ReadShop(x.GetProperty("shop"));
            (t.Buy, t.Bought, t.Hardware, t.Filament) = (shop.Buy, shop.Bought, shop.Hardware, shop.Filament);
        }
        Recent = L(o, "recent").Select(r => new RecentJob { Id = S(r, "id"), Nodes = L(r, "builds").Count() == 1 ? ReadNodes(L(r, "builds").First()) : null, Name = S(r, "name"), Picture = S(r, "picture"), ColourName = S(r, "colour"), Reason = S(r, "reason"), Count = (int)N(r, "count"), Hexes = HexesOf(Strings(r, "spools")) }).ToList();
        Lost = o.TryGetProperty("lost", out var l) && l.ValueKind == System.Text.Json.JsonValueKind.Object
            ? new LostSet { Names = Strings(l, "names").Select(NameOf).ToList(), Count = L(l, "names").Count(), Grams = N(l, "grams"), Seconds = N(l, "seconds"), Builds = L(l, "builds").Select(ReadNodes).Where(x => x != null && x.Count > 0).ToList(), Reason = S(l, "reason") } : null;
    }

    static class Pictures
    {
        static readonly Dictionary<string, Item> made = new Dictionary<string, Item>();

        public static Item Of(List<Node> nodes, string name)
        {
            var key = string.Join(",", nodes.Select(n => n.Template + n.Parent + (n.Spools == null ? "" : string.Join("+", n.Spools))));
            if (made.TryGetValue(key, out var known) && known != null) return known;
            var items = new Item[nodes.Count];
            var factory = Comfort.Common.Singleton<ItemFactory>.Instance;
            for (var i = 0; i < items.Length; i++)
            {
                var n = nodes[i];
                try
                {
                    var it = factory.CreateItem(MongoID.Generate(false).ToString(), n.Template, null);
                    if (it == null) continue;
                    if (n.Parent >= 0)
                    {
                        var slot = items[n.Parent]?.TryCast<CompoundItem>()?.Slots.FirstOrDefault(x => x.ID == n.Slot);
                        if (slot == null || slot.ContainedItem != null || slot.AddWithoutRestrictions(it).Failed) continue;
                    }
                    items[i] = it;
                    if (n.Spools != null) Painter.Paints[it.Id.ToString()] = Painter.Pinned[it.Id.ToString()] = n.Spools;
                }
                catch (Exception e) { Plugin.Log.LogWarning($"printer picture of {name}: {n.Template}: {e.Message}"); }
            }
            return made[key] = items.Length > 0 ? items[0] : null;
        }
    }
}

static class PrintView
{
    public sealed class Sub { public int[] tris; public float[] low, high; public string hex; }
    public sealed class Plate { public Vector3[] v; public List<Sub> subs = new List<Sub>(); public float top; public bool unseen; }
    static bool busyThen;
    static float trophiesAt;
    static Dictionary<string, string[]> table;
    static readonly Dictionary<string, Plate> plates = new Dictionary<string, Plate>();
    static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();
    sealed class Placed { public string recipe, hex; public string[] spools; public Vector2 at; public float angle; }
    sealed class Laid { public string job; public int parts; public float[] weights; public float total; public string[][] feeds; public List<List<Placed>> plates; public Dictionary<int, Plate> meshes = new Dictionary<int, Plate>(); }
    static readonly Dictionary<string, Laid> laid = new Dictionary<string, Laid>();
    public const float LayerH = 0.0004f;
    const float CapPitch = 0.0006f;
    const float CatchStep = 0.1f;
    static readonly Vector3 Bed = new Vector3(0f, 0.0645f, 0f);
    static string Dir => System.IO.Path.Combine(Plugin.Dir, "plates");
    static string LayoutPath => System.IO.Path.Combine(Dir, "job.tsv");

    static void LoadTable()
    {
        table = new Dictionary<string, string[]>();
        var path = System.IO.Path.Combine(Dir, "plates.tsv");
        if (!System.IO.File.Exists(path)) return;
        foreach (var line in System.IO.File.ReadAllLines(path))
        {
            var f = line.Split('\t');
            if (f.Length == 3) table[f[0]] = new[] { f[1], f[2] };
        }
    }

    static Sub Sorted(Vector3[] v, int[] t, int first, int count, string hex)
    {
        var order = Enumerable.Range(first / 3, count / 3).OrderBy(k => Mathf.Min(v[t[3 * k]].y, Mathf.Min(v[t[3 * k + 1]].y, v[t[3 * k + 2]].y))).ToArray();
        var sub = new Sub { tris = new int[order.Length * 3], low = new float[order.Length], high = new float[order.Length], hex = hex };
        for (var k = 0; k < order.Length; k++)
        {
            var o = order[k];
            sub.tris[3 * k] = t[3 * o]; sub.tris[3 * k + 1] = t[3 * o + 1]; sub.tris[3 * k + 2] = t[3 * o + 2];
            sub.low[k] = Mathf.Min(v[t[3 * o]].y, Mathf.Min(v[t[3 * o + 1]].y, v[t[3 * o + 2]].y));
            sub.high[k] = Mathf.Max(v[t[3 * o]].y, Mathf.Max(v[t[3 * o + 1]].y, v[t[3 * o + 2]].y));
        }
        return sub;
    }

    static Plate Load(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        try { return ReadPlate(name); }
        catch (Exception e) when (e is System.IO.IOException || e is System.IO.InvalidDataException ||
                                  e is UnauthorizedAccessException || e is ArgumentException)
        {
            Plugin.Log.LogWarning($"Plate {name} unavailable: {e.Message}");
            return plates[name] = null;
        }
    }

    static Plate ReadPlate(string name)
    {
        if (plates.TryGetValue(name, out var p)) return p;
        var path = System.IO.Path.Combine(Dir, name + ".bin");
        if (!System.IO.File.Exists(path)) return plates[name] = null;
        using (var r = new System.IO.BinaryReader(System.IO.File.OpenRead(path)))
        {
            int nv = r.ReadInt32(), ni = r.ReadInt32();
            if (nv < 3 || ni < 3 || ni % 3 != 0 || nv > 250000 || ni > 1500000 ||
                r.BaseStream.Length != 8L + 12L * nv + 4L * ni)
                throw new System.IO.InvalidDataException("Invalid mesh header");
            var v = new Vector3[nv];
            var top = 0f;
            for (var i = 0; i < nv; i++)
            {
                var p0 = v[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                if (!float.IsFinite(p0.x) || !float.IsFinite(p0.y) || !float.IsFinite(p0.z) ||
                    p0.y < -0.0001f || p0.y > 0.2561f || Math.Abs(p0.x) > 0.2561f || Math.Abs(p0.z) > 0.2561f)
                    throw new System.IO.InvalidDataException("Invalid vertex");
                top = Math.Max(top, p0.y);
            }
            if (top < 0.0001f) throw new System.IO.InvalidDataException("Empty plate");
            var t = new int[ni];
            for (var i = 0; i < ni; i++)
                if ((uint)(t[i] = r.ReadInt32()) >= (uint)nv) throw new System.IO.InvalidDataException("Invalid triangle");
            p = new Plate { v = v, top = v.Length > 0 ? v.Max(x => x.y) : 0f };
            p.subs.Add(Sorted(v, t, 0, ni, null));
        }
        return plates[name] = p;
    }

    static readonly HashSet<string> told = new HashSet<string>();
    static void Lacks(string what) { if (told.Add(what)) Plugin.Log.LogWarning("print view: no plate model for " + what + ", the printer runs without showing it"); }
    static Plate bare;
    static Plate Unseen()
    {
        if (bare != null) return bare;
        const float a = 0.05f, h = 0.03f;
        var v = new[] { new Vector3(-a, 0, -a), new Vector3(a, 0, -a), new Vector3(a, 0, a), new Vector3(-a, 0, a), new Vector3(-a, h, -a), new Vector3(a, h, -a), new Vector3(a, h, a), new Vector3(-a, h, a) };
        var t = new[] { 0, 1, 2, 0, 2, 3, 4, 6, 5, 4, 7, 6, 0, 5, 1, 0, 4, 5, 1, 6, 2, 1, 5, 6, 2, 7, 3, 2, 6, 7, 3, 4, 0, 3, 7, 4 };
        bare = new Plate { v = v, top = h, unseen = true };
        bare.subs.Add(Sorted(v, t, 0, t.Length, null));
        return bare;
    }

    public static Vector2 Footprint(string recipe)
    {
        if (table == null) LoadTable();
        var p = recipe != null && table.TryGetValue(recipe, out var e) ? Load(e[0]) : null;
        if (p == null || p.v.Length == 0) return new Vector2(0.05f, 0.05f);
        float x0 = p.v.Min(v => v.x), x1 = p.v.Max(v => v.x), z0 = p.v.Min(v => v.z), z1 = p.v.Max(v => v.z);
        return new Vector2(x1 - x0, z1 - z0);
    }

    public static void KeepLayout(string job, List<PrinterData.PlatePart> parts)
    {
        try
        {
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            System.IO.Directory.CreateDirectory(Dir);
            var live = new HashSet<string>(PrinterData.Jobs.Select(j => j.Id));
            var lines = (System.IO.File.Exists(LayoutPath) ? System.IO.File.ReadAllLines(LayoutPath) : new string[0]).Where(l => l.Split('\t').Length == 5 && live.Contains(l.Split('\t')[0])).ToList();
            lines.AddRange(parts.Select((p, i) => $"{job}\t{i}\t{p.X.ToString(ci)}\t{p.Y.ToString(ci)}\t{p.Angle.ToString(ci)}"));
            System.IO.File.WriteAllLines(LayoutPath, lines);
            laid.Remove(job);
        }
        catch (Exception e) { Plugin.Log.LogWarning("print view: " + e.Message); }
    }

    static Laid Lay(PrinterData.Job job)
    {
        if (laid.TryGetValue(job.Id, out var l) && l.parts == job.Parts.Count) return l;
        if (laid.Count > 40) laid.Clear();
        l = new Laid { job = job.Id, parts = job.Parts.Count };
        var parts = job.Parts.Select(p => new Placed { recipe = p.Recipe ?? "", spools = p.Spools, hex = p.Spools is { Length: > 0 } ? PrinterTabs.SpoolInfo(p.Spools[0]).hex : "8b8e91" }).ToList();
        if (job.PlateSizes.Count > 0 && job.PlateSizes.All(n => n > 0) && job.PlateSizes.Sum() == parts.Count && Kept(job.Id, parts))
        {
            l.plates = new List<List<Placed>>();
            var at = 0;
            foreach (var n in job.PlateSizes) { l.plates.Add(parts.Skip(at).Take(n).ToList()); at += n; }
        }
        else l.plates = Pack(parts);
        l.weights = l.plates.Select(p => p.Sum(x => Plugin.Grams.TryGetValue(x.recipe, out var g) && g > 0 ? (float)g : 1f)).ToArray();
        l.total = l.weights.Sum();
        l.feeds = l.plates.Select(plate => plate.SelectMany(p => p.spools ?? Array.Empty<string>())
            .Where(t => !string.IsNullOrEmpty(t)).Select(t => t.Split('#')[0]).Distinct().Take(4).ToArray()).ToArray();
        return laid[job.Id] = l;
    }

    static bool Kept(string job, List<Placed> parts)
    {
        if (!System.IO.File.Exists(LayoutPath)) return false;
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        var n = 0;
        foreach (var f in System.IO.File.ReadAllLines(LayoutPath).Select(x => x.Split('\t')).Where(f => f.Length == 5 && f[0] == job))
        {
            if (!int.TryParse(f[1], out var i) || i < 0 || i >= parts.Count) return false;
            float.TryParse(f[2], System.Globalization.NumberStyles.Float, ci, out var x);
            float.TryParse(f[3], System.Globalization.NumberStyles.Float, ci, out var z);
            float.TryParse(f[4], System.Globalization.NumberStyles.Float, ci, out var a);
            parts[i].at = new Vector2(x, z); parts[i].angle = a;
            n++;
        }
        return n == parts.Count;
    }

    static List<List<Placed>> Pack(List<Placed> parts)
    {
        const float bed = 0.256f, gap = 0.008f;
        var plates = new List<List<Placed>>();
        var rows = new List<(int plate, float y, float depth, float x)>();
        var used = new List<float>();
        foreach (var (p, w, d, turn) in parts.Select(p => { var s = Footprint(p.recipe); return s.x >= s.y ? (p, w: s.x, d: s.y, turn: 0f) : (p, w: s.y, d: s.x, turn: 90f); }).OrderByDescending(x => x.d))
        {
            p.angle = turn;
            var r = rows.FindIndex(o => o.depth + 1e-5f >= d && o.x + w <= bed - gap / 2f + 1e-5f);
            if (r < 0)
            {
                var n = used.FindIndex(y => y + d <= bed - gap / 2f + 1e-5f);
                if (n < 0) { n = plates.Count; plates.Add(new List<Placed>()); used.Add(gap / 2f); }
                rows.Add((n, used[n], d, gap / 2f));
                used[n] += d + gap;
                r = rows.Count - 1;
            }
            var row = rows[r];
            p.at = new Vector2(row.x + w / 2f - bed / 2f, row.y + d / 2f - bed / 2f);
            if (w > bed || d > bed) p.at = Vector2.zero;
            plates[row.plate].Add(p);
            rows[r] = (row.plate, row.y, row.depth, row.x + w + gap);
        }
        foreach (var plate in plates.Where(x => x.Count > 0))
        {
            float x0 = 1f, x1 = -1f, z0 = 1f, z1 = -1f;
            foreach (var p in plate)
            {
                var s = Footprint(p.recipe);
                float w = p.angle == 0f ? s.x : s.y, d = p.angle == 0f ? s.y : s.x;
                x0 = Mathf.Min(x0, p.at.x - w / 2f); x1 = Mathf.Max(x1, p.at.x + w / 2f); z0 = Mathf.Min(z0, p.at.y - d / 2f); z1 = Mathf.Max(z1, p.at.y + d / 2f);
            }
            var c = new Vector2((x0 + x1) / 2f, (z0 + z1) / 2f);
            foreach (var p in plate) p.at -= c;
        }
        return plates;
    }

    public static List<(string recipe, string hex, Vector2 at, Vector2 size, float angle)> OnBed(int machine = 1)
    {
        var job = Shown(machine);
        if (job == null || PlatesOf(job) == 0) return new List<(string, string, Vector2, Vector2, float)>();
        var l = Lay(job);
        return l.plates[Mathf.Clamp(PlateFor(machine), 0, l.plates.Count - 1)].Select(p => (p.recipe, p.hex, p.at + new Vector2(0.128f, 0.128f), Footprint(p.recipe), p.angle)).ToList();
    }

    public static int PlatesOf(PrinterData.Job job) => job.Kind == "Recycle" || job.Kind == "Return" || job.Parts.Count == 0 ? 0 : Lay(job).plates.Count;

    static Plate Mesh(Laid l, int i)
    {
        if (i < 0 || i >= l.plates.Count) return null;
        if (!l.meshes.TryGetValue(i, out var p)) { if (l.meshes.Count > 2) l.meshes.Clear(); l.meshes[i] = p = Job(l.plates[i]); }
        return p;
    }

    internal static PrinterData.Job FinishedOn(int machine)
    {
        var job = Shown(machine);
        return job != null && job.LeftNow <= 0 ? job : null;
    }

    public static bool Rests(PrinterData.Job job) => job != null && job.Left <= 0f && (Shown(1) == job || (PrinterData.ActiveMax > 1 && Shown(2) == job));
    static PrinterData.Job Shown(int machine = 1)
    {
        var active = PrinterData.CurrentFor(machine);
        if (active != null) return active.Kind == "Recycle" || active.Kind == "Return" ? null : active;
        return PrinterData.Jobs.Where(j => j.Printer == 0 && j.Left <= 0f && !PrinterData.Taking(j) &&
            (j.Kind == "Print" || j.Kind == "Plate") &&
            (j.DisplayBed == machine || (j.DisplayBed == 0 && machine == 1 && PrinterData.ActiveMax == 1)))
            .OrderByDescending(j => j.Ended).FirstOrDefault();
    }

    static Plate Job(List<Placed> parts1)
    {
        var vs = new List<Vector3>();
        var parts = new List<(int first, int count, string hex)>();
        var ts = new List<int>();
        foreach (var f in parts1)
        {
            var p = f.recipe != null && table.TryGetValue(f.recipe, out var e) ? Load(e[0]) : null;
            if (p == null || p.v.Length == 0) { Lacks(string.IsNullOrEmpty(f.recipe) ? "a part without a recipe" : f.recipe); continue; }
            float x = f.at.x, z = f.at.y, turn = f.angle;
            float cx = (p.v.Min(v => v.x) + p.v.Max(v => v.x)) / 2f, cz = (p.v.Min(v => v.z) + p.v.Max(v => v.z)) / 2f;
            float cos = Mathf.Cos(turn * Mathf.Deg2Rad), sin = Mathf.Sin(turn * Mathf.Deg2Rad);
            var b = vs.Count;
            vs.AddRange(p.v.Select(v => { float dx = v.x - cx, dz = v.z - cz; return new Vector3(dx * cos - dz * sin + x, v.y, dx * sin + dz * cos + z); }));
            var first = ts.Count;
            ts.AddRange(p.subs[0].tris.Select(i => i + b));
            parts.Add((first, ts.Count - first, f.hex));
        }
        if (vs.Count == 0) return Unseen();
        var job = new Plate { v = vs.ToArray(), top = vs.Max(v => v.y) };
        var all = ts.ToArray();
        foreach (var (first, count, hex) in parts) job.subs.Add(Sorted(job.v, all, first, count, hex));
        return job;
    }

    const int RowsPerRepeat = 8;
    static Material LayerMaterial(string hex, Renderer src)
    {
        hex ??= "8b8e91";
        var key = "ridges_" + hex;
        if (mats.TryGetValue(key, out var look) && look != null) return look;
        look = new Material(MatFor(hex, src)) { name = "xicarus_print_" + key };
        if (!look.HasProperty("_MainTex")) return mats[key] = look;
        var c = ColorUtility.TryParseHtmlString("#" + hex, out var tint) ? tint : Color.grey;
        const int width = 16, rows = 64;
        var tex = new Texture2D(width, rows, TextureFormat.RGBA32, true) {
            name = "xicarus_print_" + key, wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Trilinear, anisoLevel = 2
        };
        var pixels = new Color[width * rows];
        for (int y = 0; y < rows; y++)
        {
            float phase = (y + 0.5f) * 2f * Mathf.PI / rows;
            float ridge = -Mathf.Cos(phase * RowsPerRepeat);
            float band = -Mathf.Cos(phase);
            float value = 1f + 0.18f * ridge + 0.095f * band;
            float glint = 0.013f * Mathf.Max(0f, ridge) + 0.008f * Mathf.Max(0f, band);
            for (int x = 0; x < width; x++)
            {
                float light = glint + (x >= width / 2 ? 0.065f : 0f);
                pixels[y * width + x] = new Color(Mathf.Clamp01(c.r * value + light),
                    Mathf.Clamp01(c.g * value + light), Mathf.Clamp01(c.b * value + light), PrintGloss);
            }
        }
        tex.SetPixels(pixels);
        tex.Apply(true, true);
        look.SetTexture("_MainTex", tex);
        look.SetTextureScale("_MainTex", new Vector2(1f, 1f));
        look.SetTextureOffset("_MainTex", Vector2.zero);
        return mats[key] = look;
    }

    static Vector2[] layerUV = Array.Empty<Vector2>();
    public static Material Flat(string hex, Renderer src) => MatFor(hex.ToLowerInvariant(), src, false);

    const float PrintGloss = 0.13f;
    static Material MatFor(string hex, Renderer src, bool plastic = true)
    {
        hex = hex ?? "8b8e91";
        var key = plastic ? "plastic_" + hex : hex;
        if (mats.TryGetValue(key, out var m) && m != null) return m;
        m = new Material(src != null ? src.sharedMaterial : new Material(Shader.Find("Standard"))) { name = "xicarus_print_" + hex };
        var c = ColorUtility.TryParseHtmlString("#" + hex, out var cc) ? cc : Color.grey;
        var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false) { name = "xicarus_print_" + hex };
        if (plastic) c.a = PrintGloss;
        tex.SetPixels(Enumerable.Repeat(c, 16).ToArray());
        tex.Apply();
        foreach (var prop in new[] { "_BumpMap", "_SpecMap", "_GlossMap" }) if (m.HasProperty(prop)) m.SetTexture(prop, null);
        if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
        m.color = Color.white;
        if (plastic)
        {
            if (m.HasProperty("_Glossness")) m.SetFloat("_Glossness", 2f);
            if (m.HasProperty("_Specularness")) m.SetFloat("_Specularness", 0.55f);
            if (m.HasProperty("_SpecColor")) m.SetColor("_SpecColor", Color.white);
            if (m.HasProperty("_SpecVals")) m.SetVector("_SpecVals", new Vector4(1f, 1f, 0f, 0f));
            if (m.HasProperty("_DefVals")) m.SetVector("_DefVals", new Vector4(0.55f, 0f, 0f, 0f));
            if (m.HasProperty("_ReflectColor")) m.SetColor("_ReflectColor", new Color(0.264f, 0.264f, 0.264f, 0.5f));
        }
        return mats[key] = m;
    }

    static Plate forced;
    static string forcedKey;
    static float forceFrom, forceTo, forceSeconds, forceT;
    static int forceN;
    public static bool Forced => forced != null;

    public static string Force(string name, string hex, float from, float to, float seconds)
    {
        if (table == null) LoadTable();
        Plate p = null;
        if (name == "job" || name.StartsWith("job#"))
        {
            var i = name.Length > 4 && int.TryParse(name.Substring(4), out var k) ? k - 1 : 0;
            if (Shown() is { } shown) p = Mesh(Lay(shown), i);
        }
        else p = Load(table.TryGetValue(name, out var e) ? e[0] : name);
        if (p == null) return "no plate " + name + ": a plate in the plates folder, a recipe id, job or job#n";
        var own = string.IsNullOrEmpty(hex) || hex == "-";
        if (!own)
        {
            hex = hex.TrimStart('#').ToLowerInvariant();
            if (hex.Length != 6 || !ColorUtility.TryParseHtmlString("#" + hex, out _)) return "bad colour " + hex + ": six hex digits, or - for the plate's own";
        }
        var def = table.TryGetValue(name, out var row) ? row[1] : table.Values.Where(v => v[0] == name).Select(v => v[1]).FirstOrDefault();
        var plate = new Plate { v = p.v, top = p.top };
        foreach (var s in p.subs) plate.subs.Add(new Sub { tris = s.tris, low = s.low, high = s.high, hex = own ? s.hex ?? def : hex });
        forceFrom = Mathf.Clamp01(from); forceTo = Mathf.Clamp01(to); forceSeconds = Mathf.Max(0f, seconds); forceT = 0f;
        forcedKey = "force#" + ++forceN;
        forced = plate;
        return $"printing {name}: {forceFrom:0.##} to {forceTo:0.##} of its height in {forceSeconds:0.#} s";
    }

    public static string Unforce()
    {
        if (forced == null) return "no forced print";
        forced = null;
        First.showing = null;
        return "forced print cleared";
    }

    public static string Command(string[] f, int at)
    {
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        if (f.Length <= at) return "print <plate|recipe|job|job#n> [hex|-] [from 0-1] [to 0-1] [seconds], or off";
        if (f[at] == "off" || f[at] == "clear") return Unforce();
        float Num(int i, float def) => f.Length > at + i && float.TryParse(f[at + i], System.Globalization.NumberStyles.Float, ci, out var x) ? x : def;
        return Force(f[at], f.Length > at + 1 ? f[at + 1] : "-", Num(2, 0f), Num(3, 1f), Num(4, 60f));
    }

    static string Shade(string hex, float k) =>
        ColorUtility.TryParseHtmlString("#" + hex, out var c) ? ColorUtility.ToHtmlStringRGB(new Color(c.r * k, c.g * k, c.b * k)).ToLowerInvariant() : hex;

    public static void Section(Plate plate, float h, List<float> segs)
    {
        foreach (var s in plate.subs)
            for (var k = 0; k < s.low.Length && s.low[k] <= h; k++)
            {
                if (s.high[k] <= h) continue;
                for (var e = 0; e < 3; e++)
                {
                    Vector3 p = plate.v[s.tris[3 * k + e]], q = plate.v[s.tris[3 * k + (e + 1) % 3]];
                    if ((p.y <= h) == (q.y <= h)) continue;
                    if (p.y > h) { var w = p; p = q; q = w; }
                    var f = (h - p.y) / (q.y - p.y);
                    segs.Add(p.x + (q.x - p.x) * f); segs.Add(p.z + (q.z - p.z) * f);
                }
            }
    }

    public static int Spans(List<float> segs, int from, int to, float nx, float nz, float lo, float hi, float pitch, List<float>[] rows)
    {
        var n = Math.Clamp((int)MathF.Ceiling((hi - lo) / pitch), 0, rows.Length);
        for (var i = 0; i < n; i++)
        {
            if (rows[i] == null) rows[i] = new List<float>();
            rows[i].Clear();
        }
        for (var s = from; s + 3 < to; s += 4)
        {
            float c0 = segs[s] * nx + segs[s + 1] * nz, c1 = segs[s + 2] * nx + segs[s + 3] * nz;
            if (c0 == c1) continue;
            float t0 = segs[s + 1] * nx - segs[s] * nz, t1 = segs[s + 3] * nx - segs[s + 2] * nz;
            var i0 = Math.Max(0, (int)MathF.Floor((MathF.Min(c0, c1) - lo) / pitch - 0.5f));
            var i1 = Math.Min(n - 1, (int)MathF.Ceiling((MathF.Max(c0, c1) - lo) / pitch - 0.5f));
            for (var i = i0; i <= i1; i++)
            {
                var c = lo + (i + 0.5f) * pitch;
                if ((c0 <= c) != (c1 <= c)) rows[i].Add(t0 + (t1 - t0) * (c - c0) / (c1 - c0));
            }
        }
        for (var i = 0; i < n; i++) rows[i].Sort();
        return n;
    }

    static readonly List<Vector3> sliceV = new List<Vector3>();
    static readonly List<List<int>> sliceT = new List<List<int>>();
    static readonly List<int> sliceBack = new List<int>(), sliceCut = new List<int>(), sliceFrom = new List<int>();
    static readonly List<float> sliceSegs = new List<float>();
    static readonly List<float>[] capRows = new List<float>[512];
    static readonly Vector3[] poly = new Vector3[4];

    const float PurgeW = 0.0014f, PurgeH = 0.0005f;
    static readonly Vector3[] purgeV = new Vector3[8];
    static readonly int[] PurgeT = { 1, 2, 6, 1, 6, 5, 2, 3, 7, 2, 7, 6, 0, 1, 5, 0, 5, 4, 0, 3, 2, 0, 2, 1, 4, 5, 6, 4, 6, 7 };

    public static readonly Lane First = new(1), Second = new(2);
    public static int PlateFor(int machine) => machine == 2 ? Second.CurrentPlate : machine == 1 ? First.CurrentPlate : 0;
    public static int CurrentPlate => First.CurrentPlate;
    public static Plate Printing => First.Printing;
    public static float Progress => First.Progress;
    public static float Height => First.Height;
    public static string LayerFor(PrinterData.Job j) =>
        j?.Printer == 1 ? First.LayerLabel(j.Id) : j?.Printer == 2 ? Second.LayerLabel(j.Id) : null;
    public static string Showing => First.Showing;
    public static string Hex => First.Hex;
    public static string[] Feed => First.Feed;
    public static void TickVisuals()
    {
        First.TickVisuals();
        if (Figurine.Second != null) Second.TickVisuals();
        Desk.TickDry();
    }

    public sealed class Lane
    {
        readonly int machine;
        public readonly PrinterMotion motion;
        public Lane(int index) { machine = index; motion = new PrinterMotion(this); }
        public int CurrentPlate;
        float nextWarn;
        GameObject go;
        Mesh mesh;
        internal string showing;
        string lastKey;
        public bool TraceHere { get; private set; } = true;
        bool meshPending;
        static bool InView(Renderer body)
        {
            if (body == null) return true;
            if (!body.isVisible) return false;
            var cam = Camera.main;
            if (cam == null || !cam.isActiveAndEnabled || cam.orthographic) return true;
            var eye = cam.transform.position;
            var center = body.bounds.center;
            float dx = center.x - eye.x, dy = center.y - eye.y, dz = center.z - eye.z;
            float reach = 16f * Math.Max(1f, 60f / Math.Max(1f, cam.fieldOfView));
            return dx * dx + dy * dy + dz * dz <= reach * reach;
        }

        int shownLayer = -2;
        bool catching;
        float nextLayerAt, lastProgress;
        public Plate Printing;
        public float Progress;
        public float Height;
        public float Finished;
        public string Hex;
        public string[] Feed { get; private set; } = Array.Empty<string>();
        public string Showing => showing;
        public bool PausedHere => PrinterData.Paused && (machine != 1 || forced == null);
        public string LayerLabel(string id)
        {
            if (Printing == null || string.IsNullOrEmpty(id) || showing == null ||
                !showing.StartsWith(id + "#", StringComparison.Ordinal)) return null;
            if (motion.Starting || shownLayer < 0) return "Preparing bed";
            var whole = Math.Max(1, Mathf.CeilToInt(Printing.top / LayerH));
            return $"Layer {Math.Clamp(shownLayer + 1, 1, whole)} / {whole}";
        }

        GameObject purgeGo;
        Mesh purgeMesh;
        float purgeShown = -1f;
        string purgeHex;
        float nextVisual;
        public void TickVisuals()
        {
            var fig = machine == 1 ? Figurine.Main : Figurine.Second;
            if (fig == null) return;
            if (machine == 1 && forced != null && !motion.Starting) forceT += Time.deltaTime;
            if (Time.unscaledTime >= nextVisual)
            {
                nextVisual = Time.unscaledTime + 0.1f;
                Update();
            }
            fig.Glow(Printing != null && !PausedHere);
        }

        void Update()
        {
            var fig = machine == 1 ? Figurine.Main : Figurine.Second;
            if (fig == null) return;
            if (table == null) LoadTable();
            float progress = 0f;
            Plate plate = null;
            var feed = Array.Empty<string>();
            string key = null;
            if (machine == 1 && forced != null)
            {
                progress = forceSeconds <= 0f ? forceTo : Mathf.Lerp(forceFrom, forceTo, forceT / forceSeconds);
                plate = forced;
                key = forcedKey;
            }
            else
            {
                try
                {
                    if (Shown(machine) is { } job)
                    {
                        var l = Lay(job);
                        var weight = l.weights;
                        var t = job.Progress * l.total;
                        var i = 0;
                        while (i < weight.Length - 1 && t >= weight[i]) { t -= weight[i]; i++; }
                        plate = Mesh(l, i) ?? Unseen();
                        CurrentPlate = i;
                        if (i < l.feeds.Length) feed = l.feeds[i];
                        progress = job.Progress >= 1f ? 1f : weight.Length > 0 && weight[i] > 0f ? Mathf.Clamp01(t / weight[i]) : job.Progress;
                        key = $"{job.Id}#{l.parts}#{i}";
                    }
                }
                catch (Exception e) { if (Time.realtimeSinceStartup > nextWarn) { nextWarn = Time.realtimeSinceStartup + 30f; Plugin.Log.LogWarning("print view: " + e.Message); } }
            }
            if (plate == null && (machine != 1 || forced == null) && Shown(machine) is { } bare)
            {
                Lacks(bare.Name);
                (plate, progress, key, CurrentPlate) = (Unseen(), bare.Progress, bare.Id + "#unseen", 0);
            }
            if (plate == null) { key = null; CurrentPlate = 0; }
            Printing = plate != null && progress < 1f ? plate : null;
            Finished = plate != null && progress >= 1f ? Mathf.Max(plate.top, 0.001f) : 0f;
            Feed = Printing == null ? Array.Empty<string>() : feed;
            Progress = progress;
            Hex = plate != null && plate.subs.Count > 0 ? plate.subs[0].hex : null;
            if (key != lastKey || progress < lastProgress - 0.5f)
            {
                lastKey = key;
                if (plate != null) motion.NewPrint(progress < PrinterMotion.StartBelow);
            }
            lastProgress = progress;
            if (machine == 1 && (plate != null != busyThen || Time.realtimeSinceStartup > trophiesAt))
            {
                busyThen = plate != null;
                trophiesAt = Time.realtimeSinceStartup + 2f;
                foreach (var t in PrinterTrophies.Points)
                    if (t != null) foreach (var r in t.GetComponentsInChildren<Renderer>(true)) r.forceRenderingOff = busyThen;
            }
            if (plate == null)
            {
                if (go != null) go.SetActive(false);
                if (purgeGo != null) purgeGo.SetActive(false);
                showing = null;
                shownLayer = -2;
                Height = 0f;
                motion.Step();
                return;
            }
            var parent = fig.Mover("bed") ?? fig.transform;
            if (go == null || go.transform.parent != parent)
            {
                if (go != null) UnityEngine.Object.Destroy(go);
                if (mesh != null) UnityEngine.Object.Destroy(mesh);
                go = new GameObject("xicarus_print_view");
                go.layer = fig.gameObject.layer;
                go.transform.SetParent(parent, false);
                go.transform.localPosition = Bed;
                mesh = new Mesh { name = "print_view", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                mesh.MarkDynamic();
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>();
                showing = null;
            }
            go.SetActive(true);
            var src = fig.GetComponent<Renderer>();
            TraceHere = InView(src);
            if (showing != key)
            {
                go.GetComponent<MeshRenderer>().sharedMaterials = plate.subs.Select(s => LayerMaterial(s.hex, src))
                    .Concat(plate.subs.Select(s => MatFor(Shade(s.hex ?? "8b8e91", 0.55f), src))).ToArray();
                showing = key;
                shownLayer = -2;
                catching = false;
            }
            var whole = Mathf.CeilToInt(plate.top / LayerH);
            var target = progress >= 1f ? whole : Mathf.Min(Mathf.FloorToInt(plate.top * progress / LayerH), whole);
            int layer;
            if (motion.Starting && progress < 1f) { layer = -1; catching = true; }
            else if (catching && progress < 1f && shownLayer < target - 1)
                layer = Time.time >= nextLayerAt ? Math.Max(shownLayer + 1, target - 8) : shownLayer;
            else { layer = target; catching = false; }
            if (layer != shownLayer)
            {
                shownLayer = layer;
                nextLayerAt = Time.time + CatchStep;
                Height = Mathf.Clamp(layer * LayerH, 0f, plate.top);
                meshPending = layer >= 0 && !plate.unseen;
                if (!meshPending) mesh.Clear();
            }
            if (TraceHere && meshPending)
            {
                Slice(plate, layer >= whole ? plate.top : layer * LayerH);
                meshPending = false;
            }
            motion.Step();
            PurgeStrip(parent, src);
        }

        void Slice(Plate plate, float h)
        {
            var vs = sliceV;
            vs.Clear();
            vs.AddRange(plate.v);
            while (sliceT.Count < plate.subs.Count) sliceT.Add(new List<int>());
            sliceSegs.Clear(); sliceCut.Clear(); sliceFrom.Clear();
            for (var i = 0; i < plate.subs.Count; i++)
            {
                var s = plate.subs[i];
                var tl = sliceT[i];
                tl.Clear();
                sliceFrom.Add(sliceSegs.Count);
                for (var k = 0; k < s.low.Length && s.low[k] <= h; k++)
                {
                    int a = s.tris[3 * k], b = s.tris[3 * k + 1], c = s.tris[3 * k + 2];
                    if (s.high[k] <= h) { tl.Add(a); tl.Add(b); tl.Add(c); continue; }
                    var n = 0;
                    for (var e = 0; e < 3; e++)
                    {
                        Vector3 p = plate.v[s.tris[3 * k + e]], q = plate.v[s.tris[3 * k + (e + 1) % 3]];
                        bool pin = p.y <= h, qin = q.y <= h;
                        if (pin) poly[n++] = p;
                        if (pin != qin)
                        {
                            var t = Math.Clamp((h - p.y) / (q.y - p.y), 0f, 1f);
                            Vector3 x = default;
                            x.x = p.x + (q.x - p.x) * t;
                            x.y = p.y + (q.y - p.y) * t;
                            x.z = p.z + (q.z - p.z) * t;
                            poly[n++] = x;
                            sliceSegs.Add(x.x); sliceSegs.Add(x.z);
                        }
                    }
                    var b0 = vs.Count;
                    for (var j = 0; j < n; j++) vs.Add(poly[j]);
                    for (var j = 1; j < n - 1; j++) { tl.Add(b0); tl.Add(b0 + j); tl.Add(b0 + j + 1); }
                }
                sliceCut.Add(tl.Count);
            }
            sliceFrom.Add(sliceSegs.Count);
            var nv = vs.Count;
            if (vs.Capacity < nv * 2) vs.Capacity = nv * 2;
            for (var j = 0; j < nv; j++) vs.Add(vs[j]);
            for (var i = 0; i < plate.subs.Count; i++)
            {
                int from = sliceFrom[i], to = sliceFrom[i + 1];
                if (to - from < 12) continue;
                float lo = float.MaxValue, hi = float.MinValue;
                for (var j = from; j < to; j += 2)
                {
                    if (sliceSegs[j] < lo) lo = sliceSegs[j];
                    if (sliceSegs[j] > hi) hi = sliceSegs[j];
                }
                var pitch = MathF.Max(CapPitch, (hi - lo) / capRows.Length);
                var n = Spans(sliceSegs, from, to, 1f, 0f, lo, hi, pitch, capRows);
                var tl = sliceT[i];
                for (var r = 0; r < n; r++)
                {
                    var row = capRows[r];
                    float x0 = lo + r * pitch, x1 = x0 + pitch;
                    for (var j = 0; j + 1 < row.Count; j += 2)
                    {
                        float z0 = row[j], z1 = row[j + 1];
                        if (z1 - z0 < 1e-5f) continue;
                        var b0 = vs.Count;
                        Vector3 v = default;
                        v.x = x0; v.y = h; v.z = z0; vs.Add(v);
                        v.z = z1; vs.Add(v);
                        v.x = x1; vs.Add(v);
                        v.z = z0; vs.Add(v);
                        tl.Add(b0); tl.Add(b0 + 1); tl.Add(b0 + 2); tl.Add(b0); tl.Add(b0 + 2); tl.Add(b0 + 3);
                    }
                }
            }
            mesh.Clear();
            mesh.SetVertices(vs.ToArray());
            if (layerUV.Length < vs.Count) layerUV = new Vector2[Math.Max(vs.Count, layerUV.Length * 2)];
            for (int i = 0; i < 2 * nv; i++)
            {
                layerUV[i].x = 0.25f;
                layerUV[i].y = vs[i].y / (LayerH * RowsPerRepeat);
            }
            for (int i = 2 * nv; i < vs.Count; i++)
            {
                layerUV[i].x = 0.75f;
                layerUV[i].y = vs[i].x / (CapPitch * RowsPerRepeat);
            }
            mesh.SetUVs(0, layerUV, 0, vs.Count);
            mesh.subMeshCount = plate.subs.Count * 2;
            for (var i = 0; i < plate.subs.Count; i++)
            {
                var tl = sliceT[i];
                mesh.SetTriangles(tl.ToArray(), i);
                sliceBack.Clear();
                for (var j = 0; j + 2 < sliceCut[i]; j += 3) { sliceBack.Add(tl[j] + nv); sliceBack.Add(tl[j + 2] + nv); sliceBack.Add(tl[j + 1] + nv); }
                mesh.SetTriangles(sliceBack.ToArray(), plate.subs.Count + i);
            }
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
        }

        void PurgeStrip(Transform parent, Renderer src)
        {
            var k = motion.Purge;
            if (purgeGo == null || purgeGo.transform.parent != parent)
            {
                if (purgeGo != null) UnityEngine.Object.Destroy(purgeGo);
                if (purgeMesh != null) UnityEngine.Object.Destroy(purgeMesh);
                purgeGo = new GameObject("xicarus_print_purge");
                purgeGo.layer = parent.gameObject.layer;
                purgeGo.transform.SetParent(parent, false);
                purgeGo.transform.localPosition = Bed;
                purgeMesh = new Mesh { name = "print_purge" };
                purgeMesh.MarkDynamic();
                purgeGo.AddComponent<MeshFilter>().sharedMesh = purgeMesh;
                purgeGo.AddComponent<MeshRenderer>();
                purgeShown = -1f;
                purgeHex = null;
            }
            var on = k > 0.002f;
            if (purgeGo.activeSelf != on) purgeGo.SetActive(on);
            if (!on) { purgeShown = -1f; return; }
            var hex = Hex ?? "8b8e91";
            if (purgeHex != hex) { purgeHex = hex; purgeGo.GetComponent<MeshRenderer>().sharedMaterial = MatFor(hex, src); }
            if (Mathf.Abs(k - purgeShown) < 0.002f) return;
            var first = purgeShown < 0f;
            purgeShown = k;
            Vector2 a = PrinterMotion.PurgeA, b = Vector2.Lerp(a, PrinterMotion.PurgeB, k);
            var d = (PrinterMotion.PurgeB - a).normalized;
            var side = new Vector2(-d.y, d.x) * (PurgeW * 0.5f);
            for (var i = 0; i < 2; i++)
            {
                var c = i == 0 ? a : b;
                purgeV[i * 4] = new Vector3(c.x - side.x, 0f, c.y - side.y);
                purgeV[i * 4 + 1] = new Vector3(c.x - side.x * 0.5f, PurgeH, c.y - side.y * 0.5f);
                purgeV[i * 4 + 2] = new Vector3(c.x + side.x * 0.5f, PurgeH, c.y + side.y * 0.5f);
                purgeV[i * 4 + 3] = new Vector3(c.x + side.x, 0f, c.y + side.y);
            }
            purgeMesh.vertices = purgeV;
            if (first || purgeMesh.GetIndexCount(0) == 0) purgeMesh.triangles = PurgeT;
            purgeMesh.RecalculateNormals();
            purgeMesh.RecalculateBounds();
        }
    }
}

sealed class PaintArrivals : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() =>
        AccessTools.Method(typeof(EFT.ProfileUpdatesHandler), nameof(EFT.ProfileUpdatesHandler.ManageNewItems));

    [PatchPostfix]
    static void Postfix(Il2CppReferenceArray<JsonType.FlatItem> __0)
    {
        if (__0 != null && __0.Length != 0) Painter.Changed();
    }
}

static class Painter
{
    const float Scale = 1.6f;
    static readonly Dictionary<string, string> Rgb = new() { ["efb84068944f2fa33a9c89b3"] = "262628", ["fcd21a4e5e5b258c430e2d48"] = "dcd5c0", ["19032346373afe22de8fbab5"] = "8ac430", ["8b6faca7d8eec6b78e1372f3"] = "b48cc8", ["7a4f7fc4dbd93af2e452ef8f"] = "232325", ["c075e8f7645a816aba964ba7"] = "e2e2e0", ["7667f53c7acbfde9bda7ede4"] = "808387", ["0731781351be2610f5ef7939"] = "767a2e", ["b4251e3e0748a60e90259dae"] = "927c5c", ["2c0bd8a944c8fd6c19a56939"] = "7a5c3e", ["360c5c04d016fc86b35dd484"] = "444c38", ["c1ffaf2d0e70f77c862db984"] = "c9a13b", ["df59a31cc46861bed4afe547"] = "e8459a", ["df5cbb66b2dfb2cbcd6fa544"] = "2b2b2d", ["2d58af1ed706146d969017eb"] = "262628" };
    const string RainbowSpool = "8b6faca7d8eec6b78e1372f3";
    static Dictionary<string, List<(string tex, string stem)>> kits;
    public static Dictionary<string, string[]> Paints = new Dictionary<string, string[]>();
    public static readonly Dictionary<string, string[]> Pinned = new Dictionary<string, string[]>();
    static readonly Dictionary<string, Texture2D> made = new Dictionary<string, Texture2D>();
    static float next;

    public static bool HasKit(string template)
    {
        if (kits == null) LoadKits();
        return kits.ContainsKey(template);
    }

    static void LoadKits()
    {
        var read = new Dictionary<string, List<(string, string)>>();
        var path = System.IO.Path.Combine(Plugin.Dir, "paint", "paint.tsv");
        if (System.IO.File.Exists(path))
            foreach (var line in System.IO.File.ReadAllLines(path))
            {
                var f = line.Split('\t');
                if (f.Length < 3) continue;
                if (!read.TryGetValue(f[0], out var l)) read[f[0]] = l = new List<(string, string)>();
                l.Add((f[1], f[2]));
            }
        kits = read;
    }

    static int dirty;
    static bool fetching, repeat;
    static int failures;
    static string profile;
    public static void Changed() => System.Threading.Interlocked.Exchange(ref dirty, 1);

    public static void Fetch()
    {
        if (fetching) return;
        if (PrinterData.InRaid)
        {
            profile = null;
            return;
        }
        var id = PrinterData.Session?.Profile?.Id;
        if (string.IsNullOrEmpty(id)) { profile = null; return; }

        float stamp = Time.realtimeSinceStartup;
        bool transition = id != profile;
        if (!transition && failures != 0 && stamp < next) return;
        bool fresh = System.Threading.Interlocked.Exchange(ref dirty, 0) != 0;
        if (!transition && !fresh && stamp < next) return;
        if (transition)
        {
            repeat = false;
            profile = id;
            failures = 0;
        }
        if (fresh) repeat = true;
        fetching = true;
        next = stamp + 2f;
        try { Plugin.Run(Receive(id)); }
        catch (Exception e) { fetching = false; Retry(e.Message); }
    }

    static void Retry(string why)
    {
        if (failures == 0) Plugin.Log.LogWarning("Paint refresh deferred. " + why);
        failures = Math.Min(6, failures + 1);
        next = Time.realtimeSinceStartup + (1 << failures);
    }

    static bool Current(string id) => !PrinterData.InRaid && PrinterData.Session?.Profile?.Id == id;

    static async System.Threading.Tasks.Task<Dictionary<string, string[]>> RequestPaint()
    {
        try
        {
            var json = await SPTushonka.Common.Http.RequestHandler.PostJsonAsync("/xicarus/printer/paint", "{}").ConfigureAwait(false);
            var result = string.IsNullOrEmpty(json) ? null : System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string[]>>(json);
            return result != null && result.Values.All(v => v != null) ? result : null;
        }
        catch (Exception) { return null; }
    }

    static IEnumerator Receive(string id)
    {
        try
        {
            if (!Current(id)) { profile = null; yield break; }
            var pending = RequestPaint();
            float until = Time.realtimeSinceStartup + 15f;
            while (!pending.IsCompleted)
            {
                if (!Current(id)) { profile = null; yield break; }
                if (Time.realtimeSinceStartup > until) { Retry("Timed out"); yield break; }
                yield return new WaitForSecondsRealtime(0.1f);
            }
            if (!Current(id)) { profile = null; yield break; }
            try
            {
                var d = pending.GetAwaiter().GetResult();
                if (d == null) { Retry("No valid paint reply"); yield break; }
                failures = 0;
                next = Time.realtimeSinceStartup + (repeat ? 3f : 180f);
                repeat = false;
                DriveWindow.Prime();
                var changed = new HashSet<string>(d.Where(kv => !Paints.TryGetValue(kv.Key, out var o) || string.Join(",", o) != string.Join(",", kv.Value)).Select(kv => kv.Key));
                changed.UnionWith(Paints.Keys.Where(k => !d.ContainsKey(k) && !Pinned.ContainsKey(k)));
                foreach (var kv in Pinned) d[kv.Key] = kv.Value;
                Paints = d;
                if (changed.Count > 0) Redraw(changed);
            }
            catch (Exception e) { Retry(e.Message); }
        }
        finally { fetching = false; }
    }
    static void Redraw(HashSet<string> ids)
    {
        try
        {
            var n = 0;
            foreach (var v in UnityEngine.Object.FindObjectsOfType<EFT.UI.DragAndDrop.ItemView>())
            {
                var it = v.Item;
                if (it == null || !it.GetAllItems().Any(x => ids.Contains(x.Id.ToString()))) continue;
                v.RefreshIcon();
                n++;
            }
            if (n > 0) Plugin.Log.LogInfo($"paint: {n} icon(s) redrawn for {ids.Count} recoloured part(s)");
        }
        catch (Exception e) { Plugin.Log.LogWarning("paint icons: " + e.Message); }
    }

    static readonly PaintCopies copied = new PaintCopies();
    static int first;

    static string SourceOf(Item it)
    {
        var paints = Paints;
        return paints.Count == 0 ? null : copied.Source(it.Id.ToString(), paints.ContainsKey);
    }

    static string[] SpoolsOf(Item it) => SourceOf(it) is string id && Paints.TryGetValue(id, out var s) ? s : null;

    public static void Copied(string original, string copy, string template)
    {
        copied.Add(original, copy);
        if (System.Threading.Interlocked.Exchange(ref first, 1) == 0) Plugin.Log.LogInfo($"paint: copies are followed, first {template}: {copy} from {original}");
    }

    public static int Hash(Item item)
    {
        if (Paints.Count == 0 || item == null) return 0;
        var parts = new List<(bool, string)>();
        foreach (var it in item.GetAllItems()) parts.Add((HasKit(it.TemplateId.ToString()), SpoolsOf(it) is string[] s ? string.Join(",", s) : null));
        return PaintOwner.Key(parts);
    }

    static readonly Dictionary<IntPtr, (Transform model, string id)> mounted = new Dictionary<IntPtr, (Transform, string)>();

    public static void Mounted(Transform model, Item item)
    {
        if (model == null || item == null) return;
        if (mounted.Count >= 4096)
            foreach (var k in mounted.Where(m => m.Value.model == null).Select(m => m.Key).ToList()) mounted.Remove(k);
        mounted[model.Pointer] = (model, item.Id.ToString());
    }

    public static void Removed(Transform model)
    {
        if (model != null) mounted.Remove(model.Pointer);
    }

    static string[] Owners(string root, GameObject go, Il2CppArrayBase<Renderer> renderers)
    {
        var top = go.transform.Pointer;
        var owners = new string[renderers.Length];
        for (var i = 0; i < owners.Length; i++)
            owners[i] = PaintOwner.Find(renderers[i].transform, t => t.Pointer == top, t => t.parent,
                t => mounted.TryGetValue(t.Pointer, out var m) ? m.id : null, root);
        return owners;
    }

    static string TextureOf(Material m) =>
        m == null || !m.HasProperty("_MainTex") || m.mainTexture == null ? null : m.mainTexture.name;

    public static void Paint(Item root, GameObject go)
    {
        if (go == null || root == null) return;
        var renderers = origin.Count > 0 ? go.GetComponentsInChildren<Renderer>(true) : null;
        if (renderers != null) Unpaint(renderers);
        if (Paints.Count == 0) return;
        if (kits == null) LoadKits();
        var painted = new List<(string id, List<(string tex, string stem)> rows)>();
        var from = new List<(Item item, string[] spools)>();
        foreach (var it in root.GetAllItems())
        {
            if (!(SpoolsOf(it) is string[] spools) || !kits.TryGetValue(it.TemplateId.ToString(), out var list)) continue;
            painted.Add((it.Id.ToString(), list));
            from.Add((it, spools));
        }
        if (painted.Count == 0) return;
        renderers ??= go.GetComponentsInChildren<Renderer>(true);
        var owners = Owners(root.Id.ToString(), go, renderers);
        var slots = new Il2CppReferenceArray<Material>[renderers.Length];
        var plan = PaintOwner.Plan(painted, owners, r => (slots[r] ??= renderers[r].sharedMaterials).Select(TextureOf).ToArray());
        var counts = new int[painted.Count];
        var changed = new HashSet<int>();
        foreach (var hit in plan)
        {
            var kit = painted[hit.Item].rows[hit.Row].stem;
            var spools = from[hit.Item].spools;
            var swatch = kit.StartsWith("swatch:");
            var plain = swatch || (kit.StartsWith("tint:") && Spool(spools, 0) != RainbowSpool);
            Texture2D t = null;
            if (!plain && (t = Texture(kit.StartsWith("tint:") ? kit.Substring(5) : kit, spools)) == null) continue;
            var ms = slots[hit.Renderer];
            ms[hit.Slot] = Painted(ms[hit.Slot], t, spools, kit, swatch);
            changed.Add(hit.Renderer);
            counts[hit.Item]++;
        }
        foreach (var r in changed) renderers[r].sharedMaterials = slots[r];
        for (var i = 0; i < counts.Length; i++)
        {
            var it = from[i].item;
            if (counts[i] > 0)
            {
                var id = it.Id.ToString();
                var source = SourceOf(it) ?? id;
                if (told.Add((source == id ? "ok" : "copy") + source))
                    Plugin.Log.LogInfo($"paint: {counts[i]} material(s) on {it.TemplateId} in {go.name}{(source == id ? "" : " (copy)")}");
                continue;
            }
            var own = Enumerable.Range(0, owners.Length).Where(r => owners[r] == painted[i].id).ToList();
            if (told.Add((own.Count == 0 ? "none" : "") + it.TemplateId))
                Plugin.Log.LogInfo(own.Count == 0 ? $"paint: {it.TemplateId} has no model of its own in {go.name}"
                    : $"paint: nothing matched on {it.TemplateId} ({go.name}); its textures: " + string.Join(", ",
                        own.SelectMany(r => slots[r] ?? renderers[r].sharedMaterials).Select(TextureOf).Where(n => n != null).Distinct().Take(12)));
        }
    }
    static readonly HashSet<string> told = new HashSet<string>();

    static readonly Dictionary<(int, string), Material> copies = new Dictionary<(int, string), Material>();
    static readonly Dictionary<string, Material> byName = new Dictionary<string, Material>();
    static readonly Dictionary<Material, Material> origin = new Dictionary<Material, Material>();

    static readonly Dictionary<string, (Color spec, float strength, float smooth)> Shine = new() { ["efb84068944f2fa33a9c89b3"] = (new Color(1f, 1f, 1f, 1f), 2f, 1f), ["fcd21a4e5e5b258c430e2d48"] = (new Color(1f, 1f, 1f, 1f), 2f, 1.04f), ["19032346373afe22de8fbab5"] = (new Color(1f, 1f, 1f, 1f), 2f, 1.04f), ["8b6faca7d8eec6b78e1372f3"] = (new Color(1f, 1f, 1f, 1f), 2.6f, 1.36f), ["7a4f7fc4dbd93af2e452ef8f"] = (new Color(1f, 1f, 1f, 1f), 1.1f, 0.8f), ["c075e8f7645a816aba964ba7"] = (new Color(1f, 1f, 1f, 1f), 2f, 1.1f), ["7667f53c7acbfde9bda7ede4"] = (new Color(1f, 1f, 1f, 1f), 2f, 1.1f), ["0731781351be2610f5ef7939"] = (new Color(1f, 1f, 1f, 1f), 2f, 1.1f), ["b4251e3e0748a60e90259dae"] = (new Color(1f, 1f, 1f, 1f), 2f, 1.1f), ["2c0bd8a944c8fd6c19a56939"] = (new Color(1f, 1f, 1f, 1f), 1.8f, 1.04f), ["360c5c04d016fc86b35dd484"] = (new Color(1f, 1f, 1f, 1f), 2f, 1.04f), ["c1ffaf2d0e70f77c862db984"] = (new Color(1f, 0.8f, 0.42f, 1f), 2.6f, 1.36f), ["df59a31cc46861bed4afe547"] = (new Color(1f, 1f, 1f, 1f), 2f, 1.1f), ["df5cbb66b2dfb2cbcd6fa544"] = (new Color(1f, 1f, 1f, 1f), 2f, 1f), ["2d58af1ed706146d969017eb"] = (new Color(1f, 1f, 1f, 1f), 2f, 1.1f) };
    static readonly Dictionary<string, (float x, float y)> Swatch = new() { ["efb84068944f2fa33a9c89b3"] = (0.3f, 0.9f), ["fcd21a4e5e5b258c430e2d48"] = (0.7f, 0.7f), ["19032346373afe22de8fbab5"] = (0.9f, 0.7f), ["8b6faca7d8eec6b78e1372f3"] = (0.1f, 0.5f), ["7a4f7fc4dbd93af2e452ef8f"] = (0.3f, 0.9f), ["c075e8f7645a816aba964ba7"] = (0.7f, 0.9f), ["7667f53c7acbfde9bda7ede4"] = (0.3f, 0.5f), ["0731781351be2610f5ef7939"] = (0.5f, 0.5f), ["b4251e3e0748a60e90259dae"] = (0.7f, 0.5f), ["2c0bd8a944c8fd6c19a56939"] = (0.9f, 0.5f), ["360c5c04d016fc86b35dd484"] = (0.1f, 0.3f), ["c1ffaf2d0e70f77c862db984"] = (0.3f, 0.3f), ["df59a31cc46861bed4afe547"] = (0.5f, 0.3f), ["df5cbb66b2dfb2cbcd6fa544"] = (0.3f, 0.9f), ["2d58af1ed706146d969017eb"] = (0.3f, 0.9f) };
    const float RainbowDim = 0.6f;

    static string Spool(string[] spools, int k) { var s = spools.Length > k ? spools[k] : spools.Length > 0 ? spools[0] : null; return s == null ? "" : s.Split('#')[0]; }

    static float Linear(float c) => c <= 0.04045f ? c / 12.92f : Mathf.Pow((c + 0.055f) / 1.055f, 2.4f);
    static float Srgb(float c) => c <= 0.0031308f ? c * 12.92f : 1.055f * Mathf.Pow(c, 1f / 2.4f) - 0.055f;

    static Color Tint(Color32 c)
    {
        float One(byte a, float b) => Mathf.Min(1f, Srgb(Linear(a / 255f) / Linear(b / 255f)));
        return new Color(One(c.r, 226f), One(c.g, 226f), One(c.b, 224f), 1f);
    }

    static Material Painted(Material m, Texture2D t, string[] spools, string kit, bool swatch)
    {
        var key = (m.GetInstanceID(), kit + "|" + string.Join(",", spools));
        if (copies.TryGetValue(key, out var c) && c != null) return c;
        c = new Material(m) { name = $"xicarus_paint {copies.Count} {m.name}" };
        var body = Spool(spools, 0);
        if (t != null) c.SetTexture("_MainTex", t);
        if (kit.StartsWith("tint:") && c.HasProperty("_Color")) c.SetColor("_Color", t != null ? Color.white : Tint(Of(spools[0])));
        if (swatch && Swatch.TryGetValue(body, out var s))
        {
            var rainbow = body == RainbowSpool;
            c.SetTextureScale("_MainTex", rainbow ? Vector2.one : Vector2.zero);
            c.SetTextureOffset("_MainTex", rainbow ? new Vector2(s.x - 0.3f, s.y - 0.9f) : new Vector2(s.x, s.y));
        }
        if (!swatch && Shine.TryGetValue(body, out var shine))
        {
            if (c.HasProperty("_SpecColor")) c.SetColor("_SpecColor", shine.spec);
            if (c.HasProperty("_Glossness")) c.SetFloat("_Glossness", shine.strength);
            if (c.HasProperty("_Specularness")) c.SetFloat("_Specularness", shine.smooth);
        }
        origin[c] = m;
        byName[c.name] = m;
        return copies[key] = c;
    }

    static void Unpaint(Il2CppArrayBase<Renderer> renderers)
    {
        foreach (var r in renderers)
        {
            var ms = r.sharedMaterials;
            var changed = false;
            for (var i = 0; i < ms.Length; i++)
            {
                if (ms[i] == null) continue;
                if (origin.TryGetValue(ms[i], out var o)) { ms[i] = o; changed = true; continue; }
                var name = ms[i].name;
                if (name == null || !name.StartsWith("xicarus_paint ")) continue;
                while (name.EndsWith(" (Instance)")) name = name.Substring(0, name.Length - 11);
                if (!byName.TryGetValue(name, out var g) || g == null) continue;
                if (ms[i].HasProperty("_MainTex") && g.HasProperty("_MainTex"))
                {
                    ms[i].SetTexture("_MainTex", g.GetTexture("_MainTex"));
                    ms[i].SetTextureScale("_MainTex", g.GetTextureScale("_MainTex"));
                    ms[i].SetTextureOffset("_MainTex", g.GetTextureOffset("_MainTex"));
                }
                foreach (var k in new[] { "_Color", "_SpecColor" }) if (ms[i].HasProperty(k) && g.HasProperty(k)) ms[i].SetColor(k, g.GetColor(k));
                foreach (var k in new[] { "_Specularness", "_Glossness" }) if (ms[i].HasProperty(k) && g.HasProperty(k)) ms[i].SetFloat(k, g.GetFloat(k));
            }
            if (changed) r.sharedMaterials = ms;
        }
    }

    static Color32 Of(string spool)
    {
        var hex = spool != null && spool.Contains('#') ? spool.Split('#')[1] : Rgb.GetValueOrDefault(spool ?? "");
        if (hex == null || !ColorUtility.TryParseHtmlString("#" + hex, out var c)) c = new Color(0.5f, 0.5f, 0.5f, 1f);
        var m = Mathf.Max(c.r, Mathf.Max(c.g, c.b));
        if (m <= 0f) return c;
        var k = Mathf.Min(0.54f, Mathf.Max(m / (3.6f * Mathf.Max(0.001f, 1f - m)), Mathf.Min(m, 0.16f))) / m;
        return new Color(c.r * k, c.g * k, c.b * k, 1f);
    }

    static Texture2D Texture(string stem, string[] spools)
    {
        var key = stem + "|" + string.Join(",", spools);
        if (made.TryGetValue(key, out var done)) return done;
        var dir = System.IO.Path.Combine(Plugin.Dir, "paint");
        var shadePath = System.IO.Path.Combine(dir, stem + ".png");
        if (!System.IO.File.Exists(shadePath)) return made[key] = null;
        Texture2D Load(string end)
        {
            var path = System.IO.Path.Combine(dir, stem + end);
            if (!System.IO.File.Exists(path)) return null;
            var x = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (ImageConversion.LoadImage(x, System.IO.File.ReadAllBytes(path))) return x;
            }
            catch (Exception e) { Plugin.Log.LogWarning("Paint kit unavailable: " + e.Message); }
            UnityEngine.Object.Destroy(x);
            return null;
        }
        (Color32[] px, int w, int h) Pixels(string end)
        {
            var x = Load(end);
            if (x == null) return (null, 0, 0);
            (Color32[], int, int) got = (x.GetPixels32(), x.width, x.height);
            UnityEngine.Object.Destroy(x);
            return got;
        }
        var (px, width, height) = Pixels(".png");
        if (px == null || width <= 0 || height <= 0) return made[key] = null;
        var spec = Pixels("_a.png");
        var rg = Pixels("_r.png");
        bool split = spec.px != null;
        if (!split && System.IO.File.Exists(System.IO.Path.Combine(dir, stem + "_a.png"))) return made[key] = null;
        if (rg.px == null && System.IO.File.Exists(System.IO.Path.Combine(dir, stem + "_r.png"))) return made[key] = null;
        var bodySpool = spools.Length > 0 ? spools[0] : null;
        var panelSpool = spools.Length > 1 ? spools[1] : bodySpool;
        var body = Of(bodySpool);
        var panel = Of(panelSpool);
        var hue = bodySpool == RainbowSpool || panelSpool == RainbowSpool ? Pixels("_hue.png") : default;
        int At(int i, int w, int h) => (int)((long)(i / width) * h / height) * w + (int)((long)(i % width) * w / width);
        var count = px.Length;
        var bodyRainbow = bodySpool == RainbowSpool && hue.px != null;
        var panelRainbow = panelSpool == RainbowSpool && hue.px != null;
        const int Band = 65536;
        System.Threading.Tasks.Parallel.For(0, (count + Band - 1) / Band, k =>
        {
            for (int i = k * Band, end = System.Math.Min(count, i + Band); i < end; i++)
            {
                var s = px[i];
                var reg = rg.px == null ? 120 : rg.px[At(i, rg.w, rg.h)].r;
                float r = s.r * Scale, g = s.g * Scale, b = s.b * Scale;
                if (reg > 60)
                {
                    if (split && reg > 120 && reg < 240 && bodySpool != panelSpool)
                    {
                        var t = (reg - 120) / 120f;
                        var silk = bodyRainbow || panelRainbow ? hue.px[At(i, hue.w, hue.h)] : default;
                        var a = bodyRainbow ? silk : body;
                        var b1 = panelRainbow ? silk : panel;
                        var u = (1f - t) * (bodyRainbow ? RainbowDim : 1f) / 255f;
                        var v = t * (panelRainbow ? RainbowDim : 1f) / 255f;
                        r *= a.r * u + b1.r * v; g *= a.g * u + b1.g * v; b *= a.b * u + b1.b * v;
                    }
                    else
                    {
                        var onPanel = reg > 180;
                        var own = onPanel ? panelRainbow : bodyRainbow;
                        var c = own ? hue.px[At(i, hue.w, hue.h)] : onPanel ? panel : body;
                        var by = own ? RainbowDim / 255f : 1f / 255f;
                        r *= c.r * by; g *= c.g * by; b *= c.b * by;
                    }
                }
                s.r = (byte)(r < 255f ? r : 255f);
                s.g = (byte)(g < 255f ? g : 255f);
                s.b = (byte)(b < 255f ? b : 255f);
                if (spec.px != null) s.a = spec.px[At(i, spec.w, spec.h)].r;
                px[i] = s;
            }
        });
        var tex = new Texture2D(width, height, TextureFormat.RGBA32, true) { name = "xicarus_paint_" + stem };
        tex.SetPixels32(px);
        tex.Apply(true, false);
        if (width % 4 == 0 && height % 4 == 0) tex.Compress(false);
        tex.Apply(false, true);
        return made[key] = tex;
    }
}

sealed class PaintCopyRead : ModulePatch
{
    [ThreadStatic] static PaintPair pair;
    internal static PaintPair Pair => pair ??= new PaintPair();

    protected override System.Reflection.MethodBase GetTargetMethod() => AccessTools.Method(typeof(EFT.ItemFactory), nameof(EFT.ItemFactory.GetDiff));
    [PatchPostfix]
    static void Postfix(Item item, UnparsedData __result)
    {
        try
        {
            var template = item?.TemplateId.ToString();
            if (template != null && Painter.HasKit(template))
                Pair.Read(item.Id.ToString(), template, __result?.Pointer ?? IntPtr.Zero, System.Diagnostics.Stopwatch.GetTimestamp());
        }
        catch (Exception e) { Plugin.Log.LogWarning("paint copy: " + e.Message); }
    }
}

sealed class PaintCopyMade : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() => AccessTools.Method(typeof(EFT.ItemFactory), nameof(EFT.ItemFactory.CreateItem));
    [PatchPrefix]
    static void Prefix(string itemId, string templateId, UnparsedData itemDiff)
    {
        var pair = PaintCopyRead.Pair;
        if (!pair.Waiting) return;
        try
        {
            var original = pair.Made(templateId, itemDiff?.Pointer ?? IntPtr.Zero, System.Diagnostics.Stopwatch.GetTimestamp(), System.Diagnostics.Stopwatch.Frequency / 200);
            if (original != null && original != itemId) Painter.Copied(original, itemId, templateId);
        }
        catch (Exception e) { Plugin.Log.LogWarning("paint copy: " + e.Message); }
    }
}

sealed class PaintModelPatchCreateItem4 : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() => AccessTools.Method(typeof(EFT.ObjectsFactory), nameof(EFT.ObjectsFactory.CreateItem), new Type[] { typeof(Item), typeof(EFT.CameraControl.ECameraType), typeof(IPlayer), typeof(bool) });
    [PatchPostfix]
    static void Postfix(Item item, GameObject __result)
    {
        try { Painter.Paint(item, __result); }
        catch (Exception e) { Plugin.Log.LogWarning("paint model: " + e.Message); }
    }
}

sealed class PaintModelPatch_GetCreateItemMethodByControllerType_b__0 : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() => AccessTools.Method(typeof(EFT.NextObservedPlayer.ObservedPlayerHandsController.__c__DisplayClass94_0), nameof(EFT.NextObservedPlayer.ObservedPlayerHandsController.__c__DisplayClass94_0._GetCreateItemMethodByControllerType_b__0));
    [PatchPostfix]
    static void Postfix(Item item, GameObject __result)
    {
        try { Painter.Paint(item, __result); }
        catch (Exception e) { Plugin.Log.LogWarning("paint model: " + e.Message); }
    }
}

sealed class PaintModelPatchCreateCleanLootPrefab : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() => AccessTools.Method(typeof(EFT.ObjectsFactory), nameof(EFT.ObjectsFactory.CreateCleanLootPrefab));
    [PatchPostfix]
    static void Postfix(Item item, GameObject __result)
    {
        try { Painter.Paint(item, __result); }
        catch (Exception e) { Plugin.Log.LogWarning("paint model: " + e.Message); }
    }
}

sealed class PaintModelPatchCreateLootPrefab : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() => AccessTools.Method(typeof(EFT.ObjectsFactory), nameof(EFT.ObjectsFactory.CreateLootPrefab));
    [PatchPostfix]
    static void Postfix(Item item, GameObject __result)
    {
        try { Painter.Paint(item, __result); }
        catch (Exception e) { Plugin.Log.LogWarning("paint model: " + e.Message); }
    }
}

sealed class PaintModelAsyncPatchCreateItemUsablePrefabAsync : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() => AccessTools.Method(typeof(EFT.ObjectsFactory), nameof(EFT.ObjectsFactory.CreateItemUsablePrefabAsync));
    [PatchPostfix]
    static void Postfix(Item item, Il2CppSystem.Threading.Tasks.Task<GameObject> __result)
    {
        if (__result != null) Plugin.Run(Then(__result, item));
    }

    static IEnumerator Then(Il2CppSystem.Threading.Tasks.Task<GameObject> made, Item item)
    {
        while (!made.IsCompleted) yield return null;
        if (made.IsFaulted || made.IsCanceled) yield break;
        var go = made.Result;
        if (go != null) Painter.Paint(item, go);
    }
}

sealed class PaintModelAsyncPatchCreateItemAsync : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() => AccessTools.Method(typeof(EFT.ObjectsFactory), nameof(EFT.ObjectsFactory.CreateItemAsync));
    [PatchPostfix]
    static void Postfix(Item item, Il2CppSystem.Threading.Tasks.Task<GameObject> __result)
    {
        if (__result != null) Plugin.Run(Then(__result, item));
    }

    static IEnumerator Then(Il2CppSystem.Threading.Tasks.Task<GameObject> made, Item item)
    {
        while (!made.IsCompleted) yield return null;
        if (made.IsFaulted || made.IsCanceled) yield break;
        var go = made.Result;
        if (go != null) Painter.Paint(item, go);
    }
}

sealed class PaintModelAsyncPatchCreateCleanLootPrefabAsync : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() => AccessTools.Method(typeof(EFT.ObjectsFactory), nameof(EFT.ObjectsFactory.CreateCleanLootPrefabAsync));
    [PatchPostfix]
    static void Postfix(Item item, Il2CppSystem.Threading.Tasks.Task<GameObject> __result)
    {
        if (__result != null) Plugin.Run(Then(__result, item));
    }

    static IEnumerator Then(Il2CppSystem.Threading.Tasks.Task<GameObject> made, Item item)
    {
        while (!made.IsCompleted) yield return null;
        if (made.IsFaulted || made.IsCanceled) yield break;
        var go = made.Result;
        if (go != null) Painter.Paint(item, go);
    }
}

sealed class PaintIconListPatchGetAllItemHashes : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() => AccessTools.Method(typeof(IconsHash), nameof(IconsHash.GetAllItemHashes));
    [PatchPostfix]
    static void Postfix(Item topLevelItem, ref Il2CppSystem.Collections.Generic.IEnumerable<int> __result)
    {
        var h = Painter.Hash(topLevelItem);
        if (h == 0) return;
        var hashes = new Il2CppSystem.Collections.Generic.List<int>();
        foreach (var value in __result) hashes.Add(value);
        hashes.Add(h);
        __result = hashes.Cast<Il2CppSystem.Collections.Generic.IEnumerable<int>>();
    }
}

sealed class PaintIconPatchGetItemHash : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() => AccessTools.Method(typeof(IconsHash), nameof(IconsHash.GetItemHash));
    [PatchPostfix]
    static void Postfix(Item item, ref int __result)
    {
        var h = Painter.Hash(item);
        if (h != 0) __result = __result * 397 ^ h;
    }
}

sealed class PrinterMotion
{
    readonly PrintView.Lane view;
    public PrinterMotion(PrintView.Lane view) { this.view = view; }
    static readonly Vector3 Nozzle = new Vector3(0.00000f, 0.32000f, 0.00100f);
    const float BedTop = 0.06450f;
    const float Reach = 0.122f;
    static readonly Vector2 Park = new Vector2(0.10f, -0.115f);
    const float VPerim = 0.18f, VInfill = 0.28f, VTravel = 0.40f, VPurge = 0.07f, VWipe = 0.30f;
    const float Acc = 4f;
    const float Junction = 0.0002f;
    const float VCorner = 0.008f;
    const float BedMax = 0.055f, BedSmooth = 0.2f;
    const float Thin = 0.0008f;
    const float MinLoop = 0.003f;
    const int MaxLoops = 400;
    const float InfillMin = 0.004f;
    const int InfillLines = 40;
    const float InfillInset = 0.0006f;
    const float Stale = 0.002f;
    const float RouteEvery = 0.25f;
    const float JoinFar = 0.004f;
    public const float StartBelow = 0.01f;
    const float StartMax = 0.06f;
    const float ProbeGap = 0.002f, ProbeTime = 0.3f, ProbeAt = 0.09f;
    const float WipeX = 0.014f;
    public static readonly Vector2 PurgeA = new Vector2(0.095f, 0.118f), PurgeB = new Vector2(-0.035f, 0.118f);
    const float Feed = 0.035f, PurgeFeed = 0.15f;
    const float FeedSmooth = 0.25f;

    public Vector3 Tool;
    public float Bed;
    public bool Extruding;
    public float Fed;
    public float Purge;
    public bool Starting => phase == Phase.Start || (seen && fresh);

    enum Phase { Idle, Start, Print }
    const int Ext = 1, Tap = 2, PurgeMove = 4, WaitBed = 8;
    Vector2[] P = new Vector2[512];
    float[] V = new float[512], C = new float[512], L = new float[512], Cum = new float[512];
    byte[] K = new byte[512];
    int N, seg, hold, contactFrom, frame = -1;
    bool cyclic, joining, lapDue, inited, fresh, seen, parity;
    Phase phase;
    Vector2 pos, lastPlate;
    float speed, bedBase, bedVel, tapT = -1f, feedRate, pathH, sinceRoute;

    public void NewPrint(bool start) { seen = true; fresh = start; if (start) Purge = 0f; }

    public void Step()
    {
        if (frame == Time.frameCount) return;
        frame = Time.frameCount;
        var dt = Mathf.Min(Time.deltaTime, 0.1f);
        if (!inited) { inited = true; pos = Park; Idle(); }
        var plate = view.Printing;
        var full = Nozzle.y - BedTop;
        if (plate != null && view.PausedHere)
        {
            if (seen && !fresh)
            {
                Drop();
                bedBase = Bed = full - view.Height;
                Tool = new Vector3(pos.x, 0f, pos.y);
            }
            speed = feedRate = bedVel = 0f;
            Extruding = false;
            return;
        }
        float bedAim;
        var go = true;
        sinceRoute += dt;
        if (plate == null)
        {
            if (phase != Phase.Idle) Idle();
            seen = fresh = false;
            bedAim = view.Finished > 0f ? Mathf.Clamp(Mathf.Min(0.12f - view.Finished * 0.4f, full - view.Finished - 0.03f), 0f, 0.12f) : 0f;
            Purge = 1f;
        }
        else
        {
            if (phase == Phase.Idle || seen)
            {
                if (fresh) Begin(); else { Drop(); phase = Phase.Print; N = 0; }
                seen = fresh = false;
            }
            if (phase == Phase.Start && view.Progress > StartMax) { Drop(); phase = Phase.Print; N = 0; }
            if (phase == Phase.Start) bedAim = full - (seg >= contactFrom ? 0f : ProbeGap);
            else
            {
                var h = view.Height;
                bedAim = full - h;
                Purge = 1f;
                if (view.TraceHere)
                {
                    if (N == 0) Route(plate, h, false);
                    else if (sinceRoute >= RouteEvery && (lapDue || Mathf.Abs(h - pathH) > Stale)) Route(plate, h, !lapDue);
                }
                go = view.TraceHere && Mathf.Abs(bedBase - bedAim) <= 0.004f;
            }
        }
        Move(dt, go, bedAim);
        bedBase = Mathf.SmoothDamp(bedBase, bedAim, ref bedVel, BedSmooth, BedMax, dt);
        var s = tapT >= 0f ? Mathf.Sin(Mathf.PI * tapT) : 0f;
        Bed = bedBase + ProbeGap * s * s;
        Tool = new Vector3(pos.x, 0f, pos.y);
    }

    void Move(float dt, bool go, float bedAim)
    {
        var laid = 0f;
        if (hold == 1)
        {
            if (Mathf.Abs(bedBase - bedAim) < 0.0008f)
            {
                if ((K[seg] & Tap) != 0) { hold = 2; tapT = 0f; }
                else { hold = 0; Next(); }
            }
        }
        else if (hold == 2)
        {
            tapT += dt / ProbeTime;
            if (tapT >= 1f) { tapT = -1f; hold = 0; Next(); }
        }
        else if (seg < N)
        {
            if (!go) speed = Mathf.Max(0f, speed - Acc * dt);
            else
            {
                var allow = joining ? VTravel : V[seg];
                var reach = speed + Acc * dt;
                var brake = reach * reach / (2f * Acc);
                var dist = (P[seg] - pos).magnitude;
                var i = seg;
                for (var n = 0; n < 96 && dist <= brake; n++)
                {
                    var vc = joining && i == seg ? VCorner : C[i];
                    allow = Mathf.Min(allow, Mathf.Sqrt(vc * vc + 2f * Acc * dist));
                    var j = i + 1;
                    if (j >= N) { if (!cyclic) break; j = 0; }
                    i = j;
                    dist += L[i];
                }
                speed = Mathf.Min(speed + Acc * dt, allow);
            }
            var left = speed * dt;
            for (var n = 0; n < 64 && left > 0f && seg < N && hold == 0; n++)
            {
                var to = P[seg] - pos;
                var d = to.magnitude;
                var k = joining ? 0 : K[seg];
                var feed = (k & PurgeMove) != 0 ? PurgeFeed : (k & Ext) != 0 ? Feed : 0f;
                if (left < d)
                {
                    pos += to * (left / d);
                    laid += left * feed;
                    if ((k & PurgeMove) != 0) Purge = Mathf.Clamp01(1f - (d - left) / Mathf.Max(L[seg], 1e-5f));
                    break;
                }
                pos = P[seg];
                left -= d;
                laid += d * feed;
                joining = false;
                if ((K[seg] & PurgeMove) != 0) Purge = 1f;
                if ((K[seg] & (Tap | WaitBed)) != 0) { hold = 1; speed = 0f; }
                else Next();
            }
        }
        Extruding = laid > 0f;
        feedRate = Mathf.Lerp(feedRate, laid / Mathf.Max(dt, 1e-4f), 1f - Mathf.Exp(-dt / FeedSmooth));
        Fed += feedRate * dt;
    }

    void Next()
    {
        seg++;
        if (seg < N) return;
        if (cyclic) { seg = 0; lapDue = true; }
        else if (phase == Phase.Start) { phase = Phase.Print; N = 0; }
    }

    void Drop()
    {
        if (tapT >= 0f) { var s = Mathf.Sin(Mathf.PI * tapT); bedBase += ProbeGap * s * s; }
        tapT = -1f;
        hold = 0;
    }

    void Idle()
    {
        Drop();
        phase = Phase.Idle;
        N = 0;
        AddAt(Park, VTravel, 0);
        Finish(false);
        seg = 0;
        joining = false;
    }

    void Begin()
    {
        Drop();
        phase = Phase.Start;
        N = 0;
        Purge = 0f;
        joining = false;
        Add(Vector2.zero, VTravel, WaitBed);
        for (var r = 0; r < 3; r++)
            for (var c = 0; c < 3; c++)
                Add(new Vector2((1 - (r % 2 == 0 ? c : 2 - c)) * ProbeAt, (r - 1) * ProbeAt), VTravel, Tap);
        AddAt(Park, VTravel, 0);
        for (var i = 0; i < 6; i++) AddAt(Park - new Vector2(i % 2 == 0 ? WipeX : 0f, 0f), VWipe, 0);
        contactFrom = N;
        Add(PurgeA, VTravel, WaitBed);
        Add(PurgeB, VPurge, Ext | PurgeMove);
        Finish(false);
        seg = 0;
    }

    static Vector2 XY(float x, float y)
    {
        Vector2 v = default;
        v.x = x; v.y = y;
        return v;
    }

    static float Distance2(Vector2 a, Vector2 b)
    {
        float x = a.x - b.x, y = a.y - b.y;
        return x * x + y * y;
    }

    void AddAt(Vector2 offset, float v, int k)
    {
        if (N > 0 && (k & (Tap | WaitBed | PurgeMove)) == 0 && Distance2(P[N - 1], offset) < 1e-10f) return;
        if (N == P.Length)
        {
            var n = N * 2;
            Array.Resize(ref P, n); Array.Resize(ref V, n); Array.Resize(ref C, n); Array.Resize(ref L, n); Array.Resize(ref Cum, n); Array.Resize(ref K, n);
        }
        P[N] = offset; V[N] = v; K[N] = (byte)k;
        N++;
    }

    void Add(Vector2 at, float v, int k)
    {
        lastPlate = at;
        AddAt(XY(Math.Clamp(at.x - Nozzle.x, -Reach, Reach), Math.Clamp(at.y - Nozzle.z, -Reach, Reach)), v, k);
    }

    void Finish(bool cyc)
    {
        cyclic = cyc;
        for (var i = 0; i < N; i++)
        {
            var a = i > 0 ? P[i - 1] : cyc ? P[N - 1] : pos;
            L[i] = MathF.Sqrt(Distance2(P[i], a));
            Cum[i] = (i > 0 ? Cum[i - 1] : 0f) + L[i];
        }
        for (var i = 0; i < N; i++)
        {
            var j = i + 1 < N ? i + 1 : cyc ? 0 : -1;
            C[i] = VCorner;
            if (j < 0 || L[i] < 1e-6f || L[j] < 1e-6f) continue;
            if (((K[i] ^ K[j]) & Ext) != 0 || (K[i] & (Tap | WaitBed)) != 0) continue;
            var a = i > 0 ? P[i - 1] : cyc ? P[N - 1] : pos;
            var turn = (float)Math.Acos(Math.Clamp((P[i].x - a.x) / L[i] * ((P[j].x - P[i].x) / L[j]) +
                (P[i].y - a.y) / L[i] * ((P[j].y - P[i].y) / L[j]), -1f, 1f));
            var sh = (float)Math.Sin((MathF.PI - turn) * 0.5f);
            var vj = sh > 0.9999f ? VTravel : MathF.Sqrt(Acc * Junction * sh / (1f - sh));
            var vr = turn < 1e-3f ? VTravel : MathF.Sqrt(Acc * MathF.Min(L[i], L[j]) / turn);
            C[i] = Math.Clamp(MathF.Min(vj, vr), VCorner, MathF.Min(V[i], V[j]));
        }
    }

    void Route(PrintView.Plate plate, float h, bool keep)
    {
        var share = keep && N > 0 && seg < N && Cum[N - 1] > 1e-5f ? Math.Clamp((Cum[seg] - MathF.Sqrt(Distance2(P[seg], pos))) / Cum[N - 1], 0f, 1f) : -1f;
        if (!keep) parity = !parity;
        pathH = h;
        sinceRoute = 0f;
        lapDue = false;
        N = 0;
        segs.Clear();
        PrintView.Section(plate, Math.Clamp(h + 0.5f * PrintView.LayerH, 0f, plate.top - 0.00005f), segs);
        if (segs.Count >= 4) { Loops(segs.Count / 4); Infill(); }
        if (N == 0) Add(default(Vector2), VTravel, 0);
        Finish(true);
        seg = 0;
        joining = true;
        if (share < 0f) return;
        var want = share * Cum[N - 1];
        while (seg < N - 1 && Cum[seg] < want) seg++;
        joining = Distance2(P[seg], pos) > JoinFar * JoinFar;
    }

    readonly List<float> segs = new List<float>();
    readonly Dictionary<long, int> ends = new Dictionary<long, int>();
    int[] nextEnd = new int[0];
    bool[] used = new bool[0];
    readonly List<Vector2> lp = new List<Vector2>();
    readonly List<int> lr = new List<int>();
    readonly List<float>[] rows = new List<float>[InfillLines + 4];

    long Key(float x, float z) => ((long)(int)MathF.Round(x * 1e6f) << 32) ^ (uint)(int)MathF.Round(z * 1e6f);

    void Loops(int ns)
    {
        if (nextEnd.Length < ns * 2) { nextEnd = new int[ns * 2]; used = new bool[ns]; }
        ends.Clear();
        for (var e = 0; e < ns * 2; e++)
        {
            var k = Key(segs[e * 2], segs[e * 2 + 1]);
            nextEnd[e] = ends.TryGetValue(k, out var before) ? before : -1;
            ends[k] = e;
        }
        for (var s = 0; s < ns; s++) used[s] = false;
        lp.Clear(); lr.Clear();
        for (var s = 0; s < ns; s++)
        {
            if (used[s]) continue;
            var first = lp.Count;
            var len = 0f;
            var e = s * 2;
            var last = XY(segs[e * 2], segs[e * 2 + 1]);
            lp.Add(last);
            while (true)
            {
                used[e >> 1] = true;
                var o = e ^ 1;
                var q = XY(segs[o * 2], segs[o * 2 + 1]);
                var nx = -1;
                for (var c = ends[Key(q.x, q.y)]; c >= 0; c = nextEnd[c]) if (!used[c >> 1]) { nx = c; break; }
                var d = MathF.Sqrt(Distance2(q, last));
                if (d >= Thin || nx < 0) { len += d; lp.Add(q); last = q; }
                if (nx < 0) break;
                e = nx;
            }
            if (len < MinLoop || lp.Count - first < 3) { lp.RemoveRange(first, lp.Count - first); continue; }
            lr.Add(first); lr.Add(lp.Count - first);
        }
        var at = XY(Park.x + Nozzle.x, Park.y + Nozzle.z);
        var loops = Math.Min(lr.Count / 2, MaxLoops);
        for (var done = 0; done < loops; done++)
        {
            var best = done;
            var bd = float.MaxValue;
            for (var i = done; i < loops; i++)
            {
                var d = Distance2(lp[lr[i * 2]], at);
                if (d < bd) { bd = d; best = i; }
            }
            int f = lr[best * 2], n = lr[best * 2 + 1];
            lr[best * 2] = lr[done * 2]; lr[best * 2 + 1] = lr[done * 2 + 1];
            lr[done * 2] = f; lr[done * 2 + 1] = n;
            var closed = Distance2(lp[f], lp[f + n - 1]) < 1e-8f;
            var m = closed ? n - 1 : n;
            var st = 0;
            if (closed)
            {
                bd = float.MaxValue;
                for (var i = 0; i < m; i++)
                {
                    var d = Distance2(lp[f + i], at);
                    if (d < bd) { bd = d; st = i; }
                }
            }
            Add(lp[f + st], VTravel, 0);
            for (var i = 1; i <= (closed ? m : m - 1); i++) Add(lp[f + (st + i) % m], VPerim, Ext);
            at = lastPlate;
        }
    }

    void Infill()
    {
        const float s = 0.70710678f;
        float nx = s, nz = parity ? -s : s;
        float lo = float.MaxValue, hi = float.MinValue;
        for (var i = 0; i + 1 < segs.Count; i += 2)
        {
            var c = segs[i] * nx + segs[i + 1] * nz;
            if (c < lo) lo = c;
            if (c > hi) hi = c;
        }
        var pitch = MathF.Max(InfillMin, (hi - lo) / InfillLines);
        var n = PrintView.Spans(segs, 0, segs.Count, nx, nz, lo, hi, pitch, rows);
        var fwd = true;
        var linked = false;
        for (var i = 0; i < n; i++)
        {
            var row = rows[i];
            var c = lo + (i + 0.5f) * pitch;
            var cnt = row.Count & ~1;
            var any = false;
            for (var j = 0; j < cnt; j += 2)
            {
                var jj = fwd ? j : cnt - 2 - j;
                float a = row[jj] + InfillInset, b = row[jj + 1] - InfillInset;
                if (b - a < 0.0015f) continue;
                if (!fwd) { var w = a; a = b; b = w; }
                var pa = XY(c * nx - a * nz, c * nz + a * nx);
                var near = linked && Distance2(pa, lastPlate) < 6.25f * pitch * pitch;
                Add(pa, near ? VInfill : VTravel, near ? Ext : 0);
                Add(XY(c * nx - b * nz, c * nz + b * nx), VInfill, Ext);
                linked = true;
                any = true;
            }
            if (any) fwd = !fwd;
        }
    }
}

sealed class PrinterDoorsPatch : ModulePatch
{
    static HideoutPlayerOwner asked;
    static string offered = "";
    internal static void Watch()
    {
        var now = string.Join(",", PrinterData.Resting.Select(j => j.Id)) + DryBox.Offer;
        if (now == offered) return;
        offered = now;
        Refresh();
    }
    static void Refresh()
    {
        try { if (asked != null) asked.InteractionsChangedHandler(); }
        catch (Exception e) { asked = null; Plugin.Log.LogWarning("printer prompt: " + e.Message); }
    }

    protected override System.Reflection.MethodBase GetTargetMethod() => AccessTools.Method(typeof(InteractionContextHelper), nameof(InteractionContextHelper.GetAvailableActions), new Type[] { typeof(HideoutPlayerOwner), typeof(HideoutArea) });

    static void NameSwitch(EFT.UI.AvailableInteractionState state, string type)
    {
        if (state.Actions.Count == 0) return;
        const string key = "hideout_area_28_name";
        var original = type.Localized();
        if (original != type) return;
        var name = key.Localized();
        if (string.IsNullOrWhiteSpace(name) || name == key || name == original) return;
        var format = "Switch to ({0})".Localized();
        if (string.IsNullOrEmpty(format)) return;
        try
        {
            var expected = string.Format(format, original);
            for (int i = 0; i < state.Actions.Count; ++i)
            {
                var action = state.Actions[i];
                if (action != null && action.Name == expected)
                    action.Name = string.Format(format, name);
            }
        }
        catch (FormatException) { }
    }

    [PatchPostfix]
    static void Postfix(HideoutPlayerOwner owner, HideoutArea hideoutArea, EFT.UI.AvailableInteractionState __result)
    {
        if (__result?.Actions == null || !Plugin.IsPrinter(hideoutArea?.Data?.Template)) return;
        NameSwitch(__result, hideoutArea.Data.Template.Type.ToString());
        var fig = Figurine.Main;
        if (fig == null) return;
        if (__result.Actions.Count == 0)
            __result.Actions.Add(new EFT.UI.InteractionAction { Name = "3D Printer", Action = (System.Action)(() => owner.SelectArea(hideoutArea)) });
        asked = owner;
        if (!PrinterData.Busy && PrinterData.Resting.Count > 0)
            __result.Actions.Insert(0, new EFT.UI.InteractionAction { Name = "Take", Action = (System.Action)(() => { PrinterData.Take(); Refresh(); }) });
        foreach (var h in fig.Hinges)
        {
            if (h.t == null || !h.t.gameObject.activeInHierarchy) continue;
            var hinge = h;
            __result.Actions.Add(new EFT.UI.InteractionAction
            {
                Name = (Figurine.Open.TryGetValue(h.key, out var o) && o ? "Close " : "Open ") + h.label,
                Action = (System.Action)(() => { Figurine.Open[hinge.key] = !(Figurine.Open.TryGetValue(hinge.key, out var was) && was); owner.InteractionsChangedHandler(); })
            });
        }
        DryBox.Prompts(owner, __result.Actions);
    }
}

sealed class PrinterItemPrompt : ModulePatch
{
    public const string Tpl = "500dc7c79501360a270d672c";
    public static bool Is(Item item) => item != null && item.TemplateId.ToString() == Tpl;

    protected override System.Reflection.MethodBase GetTargetMethod() => AccessTools.Method(typeof(InteractionContextHelper), nameof(InteractionContextHelper.GetAvailableInteractionState));

    [PatchPostfix, HarmonyPriority(Priority.Last), HarmonyAfter("com.ozen.foldables", "GetActionsPatch")]
    static void Postfix(Item rootItem, string lootItemName, EFT.UI.AvailableInteractionState __result)
    {
        if (__result?.Actions == null || !Is(rootItem)) return;
        for (var i = __result.Actions.Count - 1; i >= 0; i--)
            if (__result.Actions[i].Name is not ("Take" or "Examine")) __result.Actions.RemoveAt(i);
        if (__result.Actions.Count == 0) __result.Error = string.Format("No Space ({0})".Localized(), lootItemName.Localized());
    }
}

sealed class PrinterItemNoFold : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() => AccessTools.Method(typeof(ItemManipulator), nameof(ItemManipulator.CanFold));

    [PatchPostfix, HarmonyPriority(Priority.Last)]
    static void Postfix(Item item, ref bool __result)
    {
        if (__result && PrinterItemPrompt.Is(item) && item.GetItemComponent<FoldableComponent>() is not { Folded: true }) __result = false;
    }
}

sealed class PrinterItemButtons : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() => AccessTools.Method(typeof(EFT.UI.ItemContextInteractionsSwitcher), nameof(EFT.UI.ItemContextInteractionsSwitcher.IsActive));

    [PatchPostfix, HarmonyPriority(Priority.Last)]
    static void Postfix(EFT.UI.ItemContextInteractionsSwitcher __instance, EItemInfoButton button, ref bool __result)
    {
        if (__result && button == EItemInfoButton.Fold && PrinterItemPrompt.Is(__instance._item)) __result = false;
    }
}

sealed class PrinterAreaIcon : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() => AccessTools.Method(typeof(AreaIcon), nameof(AreaIcon.Show), new[] { typeof(AreaData) });

    static readonly List<AreaIcon> icons = new List<AreaIcon>();
    static float next;
    static bool shown;

    [PatchPostfix]
    static void Postfix(AreaIcon __instance, AreaData data)
    {
        icons.RemoveAll(i => i == null || i == __instance);
        if (!Plugin.IsPrinter(data?.Template)) return;
        icons.Add(__instance);
        next = 0f;
    }

    internal static void Tick()
    {
        if (Time.realtimeSinceStartup < next) return;
        next = Time.realtimeSinceStartup + 0.5f;
        icons.RemoveAll(i => i == null);
        var now = PrinterData.Jobs.Where(j => j.Printer > 0).OrderBy(j => j.Left).FirstOrDefault();
        PrinterDoorsPatch.Watch();
        var waits = PrinterData.Jobs.Any(j => j.Status == "Done");
        var busy = now != null || waits;
        if (!busy && !shown) return;
        shown = busy;
        foreach (var i in icons)
        {
            if (i._producingIcon != null) i._producingIcon.SetActive(now != null);
            if (i._producingProgressState != null) i._producingProgressState.SetActive(now != null && !waits);
            if (i._producingReadyState != null) i._producingReadyState.SetActive(waits);
            if (i._producingImage != null) i._producingImage.fillAmount = waits ? 1f : now?.Progress ?? 0f;
        }
    }
}

sealed class AreasPatch : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() => AccessTools.Method(typeof(HideoutRepresentation), nameof(HideoutRepresentation.PrepareAreaData));

    [PatchPrefix]
    static void Prefix(HideoutRepresentation __instance)
    {
        try { Prepare(__instance); }
        catch (Exception e) { Plugin.Log.LogError("Printer template unavailable: " + e); }
    }

    static void Prepare(HideoutRepresentation hideout)
    {
        var local = hideout._areaTemplates;
        var backend = hideout.BackendTemplatesData;
        if (local == null || backend == null) return;
        var original = local.Where(t => !Plugin.IsPrinter(t)).ToList();
        var candidates = backend.Where(t => t is not null && (t.Type == Plugin.Area || t.Id == Plugin.AreaId)).ToList();
        bool eligible = candidates.Count == 1 && candidates[0].Type == Plugin.Area &&
            candidates[0].Id == Plugin.AreaId && candidates[0].Enabled &&
            candidates[0].Stages != null && candidates[0].Stages.Count == 5 &&
            Enumerable.Range(0, 5).All(i => candidates[0].Stages.ContainsKey(i)) &&
            !Enum.IsDefined(typeof(EAreaType), Plugin.Area) &&
            !original.Any(t => t != null && (t.Type == Plugin.Area || t.Id == Plugin.AreaId));
        if (!eligible)
        {
            if (original.Count != local.Length) hideout._areaTemplates = original.ToArray();
            Plugin.Registered = null;
            Plugin.Log.LogWarning("Printer area 28 absent, disabled, incomplete or already claimed. Other areas unchanged.");
            return;
        }
        if (original.Count != local.Length) return;
        var donor = original.FirstOrDefault(t => t != null && t.Type == EAreaType.AirFilteringUnit);
        if (donor == null) { Plugin.Log.LogWarning("No consumable area template for printer."); return; }
        var t = UnityEngine.Object.Instantiate(donor);
        t.name = "xicarus_printer_template";
        t.Type = Plugin.Area;
        t.Id = Plugin.AreaId;
        t.ParentAreaId = null;
        t.Enabled = true;
        t.DisplayLevel = true;
        t.AreaBehaviour = new AirFilteringUnitBehaviour();
        t.Requirements = new RelatedRequirements();
        var icon = Plugin.Icon();
        if (icon != null) t.AreaIcon = icon;
        var stages = new Il2CppSystem.Collections.Generic.Dictionary<int, Stage>();
        var values = new Il2CppSystem.Collections.Generic.List<Stage>();
        var keys = new Il2CppSystem.Collections.Generic.List<int>();
        for (int i = 0; i < 5; i++)
        {
            var level = new Stage { Level = i };
            level.Sounds.FallbackSounds = t.DefaultSounds;
            stages.Add(i, level);
            keys.Add(i);
            values.Add(level);
        }
        t._stagesKeys = keys;
        t._stages = values;
        t.Stages = stages;
        t.Init();
        if (t.Stages.Count != 5 || t.Stages.Pointer == donor.Stages.Pointer)
            throw new InvalidOperationException("Stage isolation check failed");
        original.Add(t);
        hideout._areaTemplates = original.ToArray();
        Plugin.Registered = t;
        Plugin.Log.LogInfo("Registered independent printer area 28 with five stages");
    }
}

sealed class PrinterScenePatch : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() => AccessTools.Method(typeof(HideoutController), nameof(HideoutController.InitHideoutAreas));

    static GameObject Child(Transform parent, string name)
    {
        var obj = new GameObject(name);
        obj.transform.SetParent(parent, false);
        return obj;
    }

    static HideoutAreaLevel Level(Transform root, int index)
    {
        var node = Child(root, "level" + index);
        var level = node.AddComponent<HideoutAreaLevel>();
        level._highlightTransform = Child(node.transform, "highlight_transform").transform;
        level._immediateEnable = Child(node.transform, "immediate");
        level._garbageController = new HideoutAreaLevel.GarbageController();
        level._lightingLevels = new Il2CppSystem.Collections.Generic.Dictionary<ELightingLevel, LightLevel>();
        level._producedObjectsSpawnPoints = Array.Empty<Transform>();
        var audio = node.AddComponent<AudioArray>();
        audio._audioSource2D = node.AddComponent<AudioSource>();
        audio._audioSource2D.playOnAwake = false;
        var world = node.AddComponent<AudioSource>();
        world.playOnAwake = false;
        world.spatialBlend = 1f;
        level._audioAmbiance = node.AddComponent<AreaLevelAudio>();
        return level;
    }

    [PatchPrefix]
    static void Prefix(HideoutController __instance, HideoutRepresentation hideout)
    {
        GameObject root = null;
        try
        {
            var areas = __instance.Areas;
            if (areas == null || hideout?.AreaDatas == null || Plugin.Registered == null) return;
            var data = hideout.AreaDatas.FirstOrDefault(d => Plugin.IsPrinter(d?.Template));
            if (data == null || !data.Enabled) return;
            if (areas.TryGetValue(Plugin.Area, out var prior))
            {
                if (prior != null && Plugin.IsPrinter(prior.AreaTemplate)) Plugin.Scene = prior;
                else Plugin.Log.LogWarning("Printer scene slot 28 already occupied. Leaving existing area intact.");
                return;
            }
            if (!areas.TryGetValue(EAreaType.AirFilteringUnit, out var sample) || sample == null ||
                sample._trigger == null || sample._areaCamera == null)
                throw new InvalidOperationException("Missing consumable area interaction metadata");
            var hint = sample._trigger._levelTriggers?.FirstOrDefault(tr => tr != null);
            if (hint == null) throw new InvalidOperationException("No interaction layer for printer");
            var place = Plugin.Place();
            if (!place.TryGetValue("table_pos", out var pos)) throw new InvalidOperationException("Missing printer_place.txt");
            root = new GameObject("28_xicarus_printer");
            root.SetActive(false);
            root.transform.SetParent(__instance.transform, true);
            root.transform.position = Plugin.V(pos);
            var area = root.AddComponent<HideoutArea>();
            area._areaTemplate = data.Template;
            area._highlightColor = sample._highlightColor;
            var levels = new HideoutAreaLevel[5];
            for (int i = 0; i < levels.Length; i++) levels[i] = Level(root.transform, i);
            area._areaLevels = levels;
            area._areaIconPoint = Child(root.transform, "printer_icon").transform;
            area._areaIconPoint.localPosition = new Vector3(0, 1.65f, 0);
            var cam = Child(root.transform, "printer_camera").AddComponent<Cinemachine.CinemachineVirtualCamera>();
            cam.m_Lens = sample._areaCamera.m_Lens;
            cam.Priority = sample._areaCamera.Priority;
            cam.transform.localPosition = new Vector3(0.45f, 1.85f, -2.3f);
            cam.transform.LookAt(root.transform.position + new Vector3(0.5f, 1f, 0f));
            area._areaCamera = cam;

            var enter = Child(root.transform, "printer_enter");
            enter.layer = sample._trigger.gameObject.layer;
            enter.transform.localPosition = new Vector3(0f, 0.9f, 0f);
            var trigger = area._trigger = enter.AddComponent<HideoutAreaTrigger>();
            var zone = enter.AddComponent<BoxCollider>();
            zone.isTrigger = true;
            zone.size = new Vector3(1.7f, 1.8f, 1.5f);
            var use = Child(enter.transform, "printer_interact");
            use.layer = hint.gameObject.layer;
            var interaction = use.AddComponent<HideoutInteractionTrigger>();
            var reach = use.AddComponent<BoxCollider>();
            reach.isTrigger = true;
            reach.size = new Vector3(1.3f, 1.2f, 1.2f);
            trigger._levelTriggers = new Il2CppSystem.Collections.Generic.List<HideoutInteractionTrigger>();
            trigger._levelTriggers.Add(interaction);

            areas.Add(Plugin.Area, area);
            Plugin.Scene = area;
            root.SetActive(true);
            Plugin.Log.LogInfo("Registered printer scene 28");
        }
        catch (Exception e)
        {
            if (root != null)
            {
                if (__instance.Areas.TryGetValue(Plugin.Area, out var own) && own != null && own.gameObject == root)
                    __instance.Areas.Remove(Plugin.Area);
                if (Plugin.Scene != null && Plugin.Scene.gameObject == root) Plugin.Scene = null;
                UnityEngine.Object.Destroy(root);
            }
            Plugin.Log.LogError("Printer scene unavailable: " + e);
        }
    }
}

sealed class ConsumptionPatch : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() => AccessTools.Method(typeof(HideoutRepresentation), nameof(HideoutRepresentation.UpdateAreaStages));

    [PatchPostfix]
    static void Postfix(Il2CppSystem.Collections.Generic.Dictionary<int, Stage> stages, AreaTemplate areaTemplate)
    {
        if (!Plugin.IsPrinter(areaTemplate) || stages == null) return;
        for (int level = 1; level <= 4; level++)
        {
            if (!stages.TryGetValue(level, out var stage) || stage?.FuelSupply == null) continue;
            var data = new Il2CppSystem.Collections.Generic.List<FuelConsumption>();
            data.Add(new FuelConsumption { AmountPerSecond = 0f });
            stage.FuelSupply.Data = data;
            if (areaTemplate.Stages.TryGetValue(level, out var client) && client?.FuelSupply != null)
                client.FuelSupply.Data = data;
        }
    }
}

sealed class SpoolTimePatch : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() => AccessTools.Method(typeof(EFT.UI.FuelSelectionCell), nameof(EFT.UI.FuelSelectionCell.UpdateDetails));

    [PatchPostfix]
    static void Postfix(EFT.UI.FuelSelectionCell __instance)
    {
        var consumer = __instance._consumer;
        if (consumer != null && consumer.Consumption < Mathf.Epsilon && Plugin.IsPrinter(consumer.TryCast<AirFilteringUnitBehaviour>()?.Data?.Template))
            __instance._timePanel?.SetActive(false);
    }
}

sealed class PrintPatch : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() => AccessTools.Method(typeof(ProduceView), nameof(ProduceView.StartProducing));

    [PatchPrefix]
    static bool Prefix(ProduceView __instance)
    {
        var scheme = __instance.Scheme;
        if (Plugin.Registered == null || scheme == null || (scheme._id != PrinterTabs.PlateRecipe && scheme._id != PrinterTabs.RecycleRecipe && !Plugin.Grams.ContainsKey(scheme._id.ToString()))) return true;
        NotificationManager.DisplayWarningNotification("Print menu only");
        return false;
    }
}

static class UiMouse
{
    static int frame = -1;
    static Transform top;
    static float warnAt;
    static Il2CppSystem.Collections.Generic.List<UnityEngine.EventSystems.RaycastResult> hits;

    public static Vector2 At => (Vector2)Input.mousePosition;

    public static Transform Top()
    {
        if (frame == Time.frameCount) return top;
        frame = Time.frameCount;
        top = null;
        var es = UnityEngine.EventSystems.EventSystem.current;
        if (es == null) return null;
        hits ??= new Il2CppSystem.Collections.Generic.List<UnityEngine.EventSystems.RaycastResult>();
        hits.Clear();
        es.RaycastAll(new UnityEngine.EventSystems.PointerEventData(es) { position = At }, hits);
        if (hits.Count > 0 && hits[0].gameObject != null) top = hits[0].gameObject.transform;
        return top;
    }

    public static T Under<T>() where T : Component
    {
        var t = Top();
        return t == null ? null : t.GetComponentInParent<T>();
    }

    public static bool On<T>(T c) where T : Component
    {
        var u = Under<T>();
        return u != null && u.transform == c.transform;
    }

    public static bool Moved(Vector2 from)
    {
        var es = UnityEngine.EventSystems.EventSystem.current;
        return (At - from).magnitude > (es != null ? es.pixelDragThreshold : 5);
    }

    public static Camera Cam(Transform t)
    {
        var c = t != null ? t.GetComponentInParent<Canvas>()?.rootCanvas : null;
        return c == null || c.renderMode == RenderMode.ScreenSpaceOverlay ? null : c.worldCamera;
    }

    public static void Warn(string what, Exception e)
    {
        if (Time.realtimeSinceStartup < warnAt) return;
        warnAt = Time.realtimeSinceStartup + 10f;
        Plugin.Log.LogWarning($"{what}, mouse: {e}");
    }
}

public class PrinterItemMenu : MonoBehaviour
{
    public PrinterItemMenu(IntPtr ptr) : base(ptr) { }

    public Func<Item> Item;
    bool down;

    void Update()
    {
        try
        {
            if (Input.GetMouseButtonDown(1)) down = UiMouse.On(this);
            if (!down || !Input.GetMouseButtonUp(1)) return;
            down = false;
            if (!UiMouse.On(this)) return;
            var it = Item?.Invoke();
            var ui = EFT.UI.ItemUiContext.Instance;
            if (it != null && ui != null) ui.ShowContextMenu(new EFT.InventoryLogic.DefaultItemContext(it, EFT.InventoryLogic.EItemViewType.Hideout), UiMouse.At);
        }
        catch (Exception x) { UiMouse.Warn("item menu", x); }
    }

    void OnDisable() => down = false;
}

class PlateDrag : MonoBehaviour
{
    public PlateDrag(IntPtr ptr) : base(ptr) { }

    public int Index;
    Vector2 grab;
    Vector2 from;
    bool down, on;

    void Update()
    {
        try
        {
            var over = UiMouse.On(this);
            if (over) PrinterTabs.hovered = Index;
            else if (PrinterTabs.hovered == Index) PrinterTabs.hovered = -1;
            if (Input.GetMouseButtonDown(0)) { down = over; from = UiMouse.At; }
            if (down && !on && UiMouse.Moved(from))
            {
                on = true;
                grab = PrinterTabs.PlatePoint(out var g) ? g - PrinterTabs.CentreOf(Index) : Vector2.zero;
                PrinterTabs.BeginDrag(Index);
            }
            if (on && PrinterTabs.PlatePoint(out var p)) PrinterTabs.DragTo(Index, p - grab);
            var wheel = Input.mouseScrollDelta.y;
            if (Mathf.Abs(wheel) > 0.01f && (PrinterTabs.dragging >= 0 ? on : over)) PrinterTabs.Turn(Index, wheel > 0 ? -15f : 15f);
            if (!Input.GetMouseButtonUp(0)) return;
            down = false;
            if (!on) return;
            on = false;
            PrinterTabs.EndDrag();
        }
        catch (Exception e) { UiMouse.Warn("build plate", e); }
    }

    void OnDisable()
    {
        if (on) PrinterTabs.dragging = -1;
        if (PrinterTabs.hovered == Index) PrinterTabs.hovered = -1;
        down = on = false;
    }
}

class PlateKeys : MonoBehaviour
{
    public PlateKeys(IntPtr ptr) : base(ptr) { }

    void Update() => PrinterTabs.Keys();
}

sealed class AreaHighlight : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() => AccessTools.Method(typeof(HighLightMesh), nameof(HighLightMesh.Update));

    static readonly Dictionary<Transform, Func<IEnumerable<Renderer>>> extra = new Dictionary<Transform, Func<IEnumerable<Renderer>>>();
    const float MaxSize = 8f;

    public static void Register(Transform highlight, Func<IEnumerable<Renderer>> renderers)
    {
        if (highlight != null) extra[highlight] = renderers;
    }

    static string PathOf(Transform t) => t == null ? "" : t.parent == null ? t.name : PathOf(t.parent) + "/" + t.name;

    [PatchPrefix]
    static void Prefix(HighLightMesh __instance)
    {
        var target = __instance.Target;
        if (target == null || __instance._lastTarget == target || !extra.ContainsKey(target)) return;
        try
        {
            IEnumerable<Renderer> rs = target.GetComponentsInChildren<Renderer>(false);
            if (extra.TryGetValue(target, out var more)) rs = rs.Concat(more().Where(r => r != null));
            var list = new List<HighLightMesh.Part>();
            var skipped = 0;
            foreach (var r in rs.Distinct())
            {
                if (!r.enabled) continue;
                var size = r.bounds.size;
                if (Mathf.Max(size.x, Mathf.Max(size.y, size.z)) > MaxSize)
                {
                    skipped++;
                    Plugin.Log.LogWarning($"area outline: skipped {PathOf(r.transform)} ({size.x:0.#} x {size.y:0.#} x {size.z:0.#} m) under {PathOf(target)}");
                    continue;
                }
                if (r is SkinnedMeshRenderer smr) { if (smr.sharedMesh != null) list.Add(new HighLightMesh.Part(null, smr.transform, smr)); }
                else if (r is MeshRenderer)
                {
                    var mf = r.GetComponent<MeshFilter>();
                    if (mf != null && mf.sharedMesh != null) list.Add(new HighLightMesh.Part(mf.sharedMesh, r.transform));
                }
            }
            __instance._lastTarget = target;
            __instance._targetParts = list.ToArray();

        }
        catch (Exception e) { Plugin.Log.LogWarning("area outline: " + e.Message); }
    }
}

static class PrinterTabs
{
    const string Root = "xicarus_tabs";
    public const string PlateRecipe = "c99dbd0718939c1e98dc24ff";
    public const string RecycleRecipe = "28029e9218ec11b97243882e";
    const float Yield = 0.7f;
    static readonly Dictionary<string, int> Printed = new() { ["6ad3271e730fb296804bba37"] = 120, ["787e0aff6d14a6748348dd96"] = 70, ["a637de44035baf0dde8a25f9"] = 100, ["c34880599acab064aacd2777"] = 130, ["a0ff8c6a755cb2e5836f6c02"] = 60, ["8512ce5aa527d3888cd8b7d1"] = 80, ["027336ab7c797cf8dfc13a32"] = 55, ["df8b29c28d117e5b9606398f"] = 13, ["f67afba70527c1e218aae045"] = 190, ["4f6a79c7efb335b888136aa2"] = 150, ["bdb12d8bb1c8b15d3469b83b"] = 140, ["d94cad50040558a21cff8c8e"] = 95, ["b5da603d2553d9f31499382e"] = 230, ["91fef592413a1dd4a19fa29b"] = 190, ["44dd5e5abfcc4276be23a658"] = 120, ["7163dc53b7ea3fa607bad126"] = 20, ["a83411c646e8a1a8652f603e"] = 160, ["7f2925a85e1b11421003c861"] = 140, ["f0fb1a331bb7fca2ec3484d6"] = 180, ["b99bbcf78398c2eea6ff8904"] = 45, ["9769a995b6c0badab2e1a693"] = 210, ["ee22f7a72a45aebfa44292bf"] = 160, ["03a9dce634b8c464ddb1bdd2"] = 260, ["f23594b00ba6326f196c2deb"] = 120, ["ed2320e6a99f08437629b835"] = 230, ["764762ab7f5a0ae4bc1ed407"] = 60, ["a75fe70c77696ba51d4419e9"] = 200, ["0b0eb8b378fd78b0006d972e"] = 260, ["097f41bfdc4d226b91dfca45"] = 110, ["f12950a7055512e656d2eb56"] = 70, ["c603967716a93a32f05e2820"] = 290, ["ff10658a6896d83bfec7fb3e"] = 230, ["083cd9e2b0cb639b3cf172df"] = 120, ["82c3e14b032f3148e2da91e9"] = 720, ["29d6c22c28258e2792ca923b"] = 62, ["8b109a53834374e52de1853c"] = 111, ["112e2ca3995da8873f8db1d8"] = 72, ["107464fcc6b64d9ed6cec8e5"] = 262, ["471879bccf6f5f713b7a7e18"] = 26, ["4443ced243a16508393e66c9"] = 430, ["3031e2c0531e1daef74039cd"] = 485, ["e8e0c46d28183a491bbf4297"] = 170, ["0e186aea34c10567558c07f3"] = 90, ["cc8e149704f0d259f4915ae8"] = 5, ["4429e2399ac263ccc9a5b399"] = 140, ["ceb28dac5aab56fa67a4fd06"] = 90, ["2f35fda9e19bcce042a53053"] = 70, ["b2c4efd22b60ac9892e815ca"] = 75, ["afaabce4c0b8131b102aab24"] = 260, ["354216558a29d4d275914045"] = 950, ["bae377bf256136ea9f10471c"] = 210, ["cfef06faa528d35272a66518"] = 55, ["4fe065c3f69c3330cce6930b"] = 24 };
    static readonly List<string> Hopper = new List<string>();
    static bool recycling;
    const float Full = 1000.0f;
    const float Dust = 0.0005f;
    static ProductionPanel panel;
    static string group, search = "";
    static int selected = -1;
    static Transform root;
    static TMPro.TMP_FontAsset font;

    sealed class Row
    {
        public string group, part, colour, design, designName; public string[] hex;
        public Row(string g, string p, string c, string[] h, string d, string dn) { group = g; part = p; colour = c; hex = h; design = d; designName = dn; }
    }
    public sealed class PlateItem { public string recipe; public string[] spools; public Vector2 at, size; public float angle; public bool own; }
    static readonly Dictionary<string, Row> Rows = new() { ["2997316fe0da0762a4107885"] = new Row("Suppressors", "FTN.6 Rifle", "Standard", new string[] { "1f2124" }, "a43a6f75ee30a025029d98f4", "FTN.6 suppressor design files"), ["9bda7be51e0c2e169b71288d"] = new Row("Suppressors", "FTN.6 9mm", "Standard", new string[] { "1f2124" }, "a43a6f75ee30a025029d98f4", "FTN.6 suppressor design files"), ["cc6ae06a2bd15da654a0805e"] = new Row("Suppressors", "FTN.6.1 Air 556", "Standard", new string[] { "1f2124" }, "a43a6f75ee30a025029d98f4", "FTN.6 suppressor design files"), ["3dd8ef378ce4d28b92222994"] = new Row("Suppressors", "FTN.6 Blackout", "Standard", new string[] { "1f2124" }, "a43a6f75ee30a025029d98f4", "FTN.6 suppressor design files"), ["2e3f0b8062df9c9ff8508086"] = new Row("Suppressors", "FTN.6 9mm K", "Standard", new string[] { "1f2124" }, "a43a6f75ee30a025029d98f4", "FTN.6 suppressor design files"), ["56ea3adc8afd68231fde71a5"] = new Row("Suppressors", "FTN.6 9mm XL", "Standard", new string[] { "1f2124" }, "a43a6f75ee30a025029d98f4", "FTN.6 suppressor design files"), ["f859b9a3d40a6fe8c2886267"] = new Row("Suppressors", "Wave .22 LR", "Standard", new string[] { "1f2124" }, "a43a6f75ee30a025029d98f4", "FTN.6 suppressor design files"), ["a4031c99d0cf923e27a94ed2"] = new Row("Benchy", "3DBenchy", "Standard", new string[] { "1f2124" }, "", ""), ["c77dc110a050a2a5eb772a3f"] = new Row("Orca", "Receiver", "Standard", new string[] { "1f2124" }, "d3dc9ea80e43cb3407040013", "Orca V5.3 design files"), ["3a1ec1e3565854fde030f26a"] = new Row("Orca", "Upper receiver", "Standard", new string[] { "1f2124" }, "d3dc9ea80e43cb3407040013", "Orca V5.3 design files"), ["62d442db509ffca2984b7817"] = new Row("Orca", "Handguard", "Standard", new string[] { "1f2124" }, "d3dc9ea80e43cb3407040013", "Orca V5.3 design files"), ["38f097014d6beeea20123522"] = new Row("Orca", "Short handguard", "Standard", new string[] { "1f2124" }, "d3dc9ea80e43cb3407040013", "Orca V5.3 design files"), ["2dac8e86b5f7a50c60b48b44"] = new Row("Orca", "Stock", "Standard", new string[] { "1f2124" }, "d3dc9ea80e43cb3407040013", "Orca V5.3 design files"), ["6485acf5a47f6c7d37bf8c1b"] = new Row("Orca", "Short stock", "Standard", new string[] { "1f2124" }, "d3dc9ea80e43cb3407040013", "Orca V5.3 design files"), ["13a93e1592e12d8a4aded881"] = new Row("Orca", "Brace", "Standard", new string[] { "1f2124" }, "d3dc9ea80e43cb3407040013", "Orca V5.3 design files"), ["02e346f7b3258102df34c9c8"] = new Row("Orca", "TPU clamp covers", "Standard", new string[] { "2a2a2a" }, "d3dc9ea80e43cb3407040013", "Orca V5.3 design files"), ["b8bbcb0f79a0f19afa5f8d03"] = new Row("FGC-9", "Receiver", "Standard", new string[] { "1f2124" }, "1b924c54b82adf3fc9443991", "FGC-9 MkII design files"), ["9eac5fb05cdb625d6b92032c"] = new Row("FGC-9", "Upper receiver", "Standard", new string[] { "1f2124" }, "1b924c54b82adf3fc9443991", "FGC-9 MkII design files"), ["516241232d0a24e455979717"] = new Row("FGC-9", "Stock", "Standard", new string[] { "1f2124" }, "1b924c54b82adf3fc9443991", "FGC-9 MkII design files"), ["77a43925f6d6287897680d00"] = new Row("FGC-9", "Magazine", "Standard", new string[] { "1f2124" }, "1b924c54b82adf3fc9443991", "FGC-9 MkII design files"), ["9a0a181b86e539792d7c3599"] = new Row("3DSS", "Receiver", "Standard", new string[] { "1f2124" }, "e45d5369f8b5c878d166b9f7", "3DSS Printorez design files"), ["07904cadd04501c4526487ad"] = new Row("3DSS", "Upper receiver", "Standard", new string[] { "1f2124" }, "e45d5369f8b5c878d166b9f7", "3DSS Printorez design files"), ["5e6db16c46e940603ce67d3b"] = new Row("3DSS", "Stock", "Standard", new string[] { "1f2124" }, "e45d5369f8b5c878d166b9f7", "3DSS Printorez design files"), ["29b607873842bf826c8a2341"] = new Row("3DSS", "Integral suppressor", "Standard", new string[] { "1f2124" }, "e45d5369f8b5c878d166b9f7", "3DSS Printorez design files"), ["17ea9e5a2f0d70ab40bc7388"] = new Row("Plastikov", "Receiver", "Standard", new string[] { "1f2124" }, "5e72b768ce81642ba274419f", "Plastikov V4 design files"), ["0a5186c87b28e008a1ced7a2"] = new Row("Accessories", "Beer Brat angled foregrip", "Standard", new string[] { "1f2124" }, "c44207c30cfa5ebdfd47ea35", "Beer Brat angled grip design files"), ["b924a64370214d7c4cf06581"] = new Row("SL-15", "Receiver", "Standard", new string[] { "1f2124" }, "a4a88a2a113b597da7df5d01", "SL-15 V4.8 design files"), ["e50382a250c6028e7cfac970"] = new Row("Nylaug", "AUG receiver", "Standard", new string[] { "1f2124" }, "ed727e3ed859799f0988513b", "Nylaug design files"), ["fe1bbc5571b77f5acc06e94a"] = new Row("Nylaug", "Stubby handguard for the Nylaug", "Standard", new string[] { "1f2124" }, "ed727e3ed859799f0988513b", "Nylaug design files"), ["6a5bf597d96a9cc1ac9ac820"] = new Row("Nylaug", "Top rail for the Nylaug", "Standard", new string[] { "1f2124" }, "ed727e3ed859799f0988513b", "Nylaug design files"), ["88f31a597181e5d108fba1e3"] = new Row("SL-308", "Receiver", "Standard", new string[] { "1f2124" }, "208c76149816bf15a0ffc64b", "SL-308 V3.9 design files"), ["393892f098276cfd4fe5afb5"] = new Row("SL-15", "Hoffman stock", "Standard", new string[] { "1f2124" }, "a4a88a2a113b597da7df5d01", "SL-15 V4.8 design files"), ["5bd903baf87efdf8200164de"] = new Row("Accessories", "STNKR handguard", "Standard", new string[] { "1f2124" }, "fb809fbfd1ad99d6ca3e216d", "STNKR handguard design files"), ["6e62edab94d9c30d8819cd28"] = new Row("Grozn't", "Receiver", "Standard", new string[] { "1f2124" }, "2b2e0cc064720c6c461b3bb2", "Grozn't design files"), ["ef5d70786a7492738b0495cf"] = new Row("Grozn't", "Foregrip", "Standard", new string[] { "1f2124" }, "2b2e0cc064720c6c461b3bb2", "Grozn't design files"), ["08bc0e67dac108e3b6ff03bb"] = new Row("Accessories", "Typewriter foregrip", "Standard", new string[] { "1f2124" }, "32c12f61369716e9479438e2", "Typewriter foregrip design files"), ["34ab36c27ea38243227b23b2"] = new Row("Accessories", "Folding foregrip", "Standard", new string[] { "1f2124" }, "c2ab0dd89ba022b09fac3edc", "Folding PDW foregrip design files"), ["21e09db0e47d54b6a5d1f460"] = new Row("Accessories", "LSW handguard", "Standard", new string[] { "1f2124" }, "9ca0626fd2a90df980f55c45", "LSW handguard design files"), ["bb5401bb24b98f09dac0a26f"] = new Row("Accessories", "AR grip adapter", "Standard", new string[] { "1f2124" }, "f7d76c325b03347b57187005", "Picatinny grip adapter design files"), ["b82baba70e9c50f2b8690bfb"] = new Row("AR-VAL", "Thumbhole stock", "Standard", new string[] { "1f2124" }, "eef90c96e4adc2dcca61b406", "AR-VAL design files"), ["4e2950cb61b67069aff1f2be"] = new Row("AR-VAL", "Handguard with fairing", "Standard", new string[] { "1f2124" }, "eef90c96e4adc2dcca61b406", "AR-VAL design files"), ["e4895c2eb734ddd3107faae8"] = new Row("Accessories", "FOSS Dot", "Standard", new string[] { "1f2124" }, "e95007766c464c1d5b716957", "FOSS Dot design files"), ["df378dd360188cc9b6bf104a"] = new Row("Accessories", "PVS Nachtmahr", "Standard", new string[] { "1f2124" }, "c3800822d7a40a762709fbaa", "PVS Nachtmahr design files"), ["a5640b6d9fa09d2460ab090e"] = new Row("Accessories", "Super Safety", "Standard", new string[] { "262628" }, "51e7d2d2d209956f6f829731", "Super Safety design files"), ["ff18805c13c3852dea942d9e"] = new Row("Hitchhiker", "Receiver", "Standard", new string[] { "1f2124" }, "3a9eebc9a6d2f8c4b9e2a798", "Hitchhiker design files"), ["b41495137c918ca8e112282f"] = new Row("Hitchhiker", "Barrel assembly", "Standard", new string[] { "1f2124" }, "3a9eebc9a6d2f8c4b9e2a798", "Hitchhiker design files"), ["fe0d2b370e1fac09253f677a"] = new Row("Hitchhiker", "Brace", "Standard", new string[] { "1f2124" }, "3a9eebc9a6d2f8c4b9e2a798", "Hitchhiker design files"), ["0d536e32c20b1047dfbaeb95"] = new Row("Hitchhiker", "Pistol barrel assembly", "Standard", new string[] { "1f2124" }, "3a9eebc9a6d2f8c4b9e2a798", "Hitchhiker design files"), ["0b43ce2bc41dd25d2cdbced6"] = new Row("Hitchhiker", "HTRD27 barrel assembly", "Standard", new string[] { "1f2124" }, "3a9eebc9a6d2f8c4b9e2a798", "Hitchhiker design files"), ["93e725e5930bf4e58f1e0745"] = new Row("Guinea Pig XL", "Receiver", "Standard", new string[] { "1f2124" }, "44696d577a6b75093f9dfe62", "Guinea Pig XL design files"), ["413080bafce2ac1857b6bbae"] = new Row("Not-A-Glock", "Receiver", "Standard", new string[] { "1f2124" }, "9267232469cfe2390b335d71", "Not-A-Glock design files"), ["53c92359e4e0217df52ceb2d"] = new Row("Not-A-Glock", "Printed slide", "Standard", new string[] { "1f2124" }, "9267232469cfe2390b335d71", "Not-A-Glock design files"), ["02ebd9785596393a92d543e3"] = new Row("Not-A-Glock", "10-round magazine", "Standard", new string[] { "1f2124" }, "9267232469cfe2390b335d71", "Not-A-Glock design files") };
    static readonly string[] Order = { "Suppressors", "Orca", "SL-15", "SL-308", "FGC-9", "3DSS", "Plastikov", "Hitchhiker", "Nylaug", "Accessories", "Benchy" };
    static readonly Dictionary<string, string[][]> Colours = new() { ["b2da1d37da8ae87d266ba54e"] = new[] { new[] { "efb84068944f2fa33a9c89b3" } }, ["2e9dbce4f0b8c6da79a5f2b3"] = new[] { new[] { "efb84068944f2fa33a9c89b3" } }, ["2997316fe0da0762a4107885"] = new[] { new[] { "efb84068944f2fa33a9c89b3", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb" } }, ["9bda7be51e0c2e169b71288d"] = new[] { new[] { "efb84068944f2fa33a9c89b3", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb" } }, ["cc6ae06a2bd15da654a0805e"] = new[] { new[] { "efb84068944f2fa33a9c89b3", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb" } }, ["3dd8ef378ce4d28b92222994"] = new[] { new[] { "efb84068944f2fa33a9c89b3", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb" } }, ["2e3f0b8062df9c9ff8508086"] = new[] { new[] { "efb84068944f2fa33a9c89b3", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb" } }, ["56ea3adc8afd68231fde71a5"] = new[] { new[] { "efb84068944f2fa33a9c89b3", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb" } }, ["f859b9a3d40a6fe8c2886267"] = new[] { new[] { "efb84068944f2fa33a9c89b3", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb" } }, ["a4031c99d0cf923e27a94ed2"] = new[] { new[] { "efb84068944f2fa33a9c89b3", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb" } }, ["a5640b6d9fa09d2460ab090e"] = new[] { new[] { "2d58af1ed706146d969017eb" } }, ["c77dc110a050a2a5eb772a3f"] = new[] { new[] { "efb84068944f2fa33a9c89b3", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb" } }, ["3a1ec1e3565854fde030f26a"] = new[] { new[] { "efb84068944f2fa33a9c89b3", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb" } }, ["62d442db509ffca2984b7817"] = new[] { new[] { "efb84068944f2fa33a9c89b3", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb" } }, ["38f097014d6beeea20123522"] = new[] { new[] { "efb84068944f2fa33a9c89b3", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb" } }, ["2dac8e86b5f7a50c60b48b44"] = new[] { new[] { "efb84068944f2fa33a9c89b3", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb" } }, ["6485acf5a47f6c7d37bf8c1b"] = new[] { new[] { "efb84068944f2fa33a9c89b3", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb" } }, ["13a93e1592e12d8a4aded881"] = new[] { new[] { "efb84068944f2fa33a9c89b3", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb" } }, ["02e346f7b3258102df34c9c8"] = new[] { new[] { "7a4f7fc4dbd93af2e452ef8f" } }, ["b8bbcb0f79a0f19afa5f8d03"] = new[] { new[] { "efb84068944f2fa33a9c89b3", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb" } }, ["9eac5fb05cdb625d6b92032c"] = new[] { new[] { "efb84068944f2fa33a9c89b3", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb" } }, ["516241232d0a24e455979717"] = new[] { new[] { "efb84068944f2fa33a9c89b3", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb" } }, ["77a43925f6d6287897680d00"] = new[] { new[] { "efb84068944f2fa33a9c89b3", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb" } }, ["9a0a181b86e539792d7c3599"] = new[] { new[] { "efb84068944f2fa33a9c89b3", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb" } }, ["07904cadd04501c4526487ad"] = new[] { new[] { "efb84068944f2fa33a9c89b3", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb" } }, ["5e6db16c46e940603ce67d3b"] = new[] { new[] { "efb84068944f2fa33a9c89b3", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb" } }, ["29b607873842bf826c8a2341"] = new[] { new[] { "efb84068944f2fa33a9c89b3", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb" } }, ["17ea9e5a2f0d70ab40bc7388"] = new[] { new[] { "efb84068944f2fa33a9c89b3", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb" } }, ["0a5186c87b28e008a1ced7a2"] = new[] { new[] { "efb84068944f2fa33a9c89b3", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb" } }, ["b924a64370214d7c4cf06581"] = new[] { new[] { "efb84068944f2fa33a9c89b3", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb" } }, ["e50382a250c6028e7cfac970"] = new[] { new[] { "efb84068944f2fa33a9c89b3", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb" } }, ["fe1bbc5571b77f5acc06e94a"] = new[] { new[] { "efb84068944f2fa33a9c89b3", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb" } }, ["6a5bf597d96a9cc1ac9ac820"] = new[] { new[] { "efb84068944f2fa33a9c89b3", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb" } }, ["88f31a597181e5d108fba1e3"] = new[] { new[] { "efb84068944f2fa33a9c89b3", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb" } }, ["393892f098276cfd4fe5afb5"] = new[] { new[] { "efb84068944f2fa33a9c89b3", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb" } }, ["5bd903baf87efdf8200164de"] = new[] { new[] { "efb84068944f2fa33a9c89b3", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb" } }, ["6e62edab94d9c30d8819cd28"] = new[] { new[] { "efb84068944f2fa33a9c89b3", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb" } }, ["ef5d70786a7492738b0495cf"] = new[] { new[] { "efb84068944f2fa33a9c89b3", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb" } }, ["08bc0e67dac108e3b6ff03bb"] = new[] { new[] { "efb84068944f2fa33a9c89b3", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb" } }, ["34ab36c27ea38243227b23b2"] = new[] { new[] { "efb84068944f2fa33a9c89b3", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb" } }, ["21e09db0e47d54b6a5d1f460"] = new[] { new[] { "efb84068944f2fa33a9c89b3", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb" } }, ["bb5401bb24b98f09dac0a26f"] = new[] { new[] { "efb84068944f2fa33a9c89b3", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb" } }, ["b82baba70e9c50f2b8690bfb"] = new[] { new[] { "efb84068944f2fa33a9c89b3", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb" } }, ["4e2950cb61b67069aff1f2be"] = new[] { new[] { "efb84068944f2fa33a9c89b3", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb" } }, ["e4895c2eb734ddd3107faae8"] = new[] { new[] { "efb84068944f2fa33a9c89b3", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb" } }, ["df378dd360188cc9b6bf104a"] = new[] { new[] { "efb84068944f2fa33a9c89b3", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb" } }, ["ff18805c13c3852dea942d9e"] = new[] { new[] { "efb84068944f2fa33a9c89b3", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb" } }, ["b41495137c918ca8e112282f"] = new[] { new[] { "efb84068944f2fa33a9c89b3", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb" } }, ["fe0d2b370e1fac09253f677a"] = new[] { new[] { "efb84068944f2fa33a9c89b3", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb" } }, ["0d536e32c20b1047dfbaeb95"] = new[] { new[] { "efb84068944f2fa33a9c89b3", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb" } }, ["0b43ce2bc41dd25d2cdbced6"] = new[] { new[] { "efb84068944f2fa33a9c89b3", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb" } }, ["93e725e5930bf4e58f1e0745"] = new[] { new[] { "efb84068944f2fa33a9c89b3", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb" } }, ["413080bafce2ac1857b6bbae"] = new[] { new[] { "efb84068944f2fa33a9c89b3", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb" } }, ["53c92359e4e0217df52ceb2d"] = new[] { new[] { "efb84068944f2fa33a9c89b3", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb" } }, ["02ebd9785596393a92d543e3"] = new[] { new[] { "efb84068944f2fa33a9c89b3", "df5cbb66b2dfb2cbcd6fa544", "2d58af1ed706146d969017eb" } } };
    static readonly Dictionary<string, (string name, string hex)> Spools = new() { ["efb84068944f2fa33a9c89b3"] = ("black", "1f2124"), ["fcd21a4e5e5b258c430e2d48"] = ("bone white", "ddd5c0"), ["19032346373afe22de8fbab5"] = ("lime green", "93c83a"), ["8b6faca7d8eec6b78e1372f3"] = ("rainbow silk", "b98be0"), ["7a4f7fc4dbd93af2e452ef8f"] = ("TPU (flexible)", "2a2a2a"), ["c075e8f7645a816aba964ba7"] = ("white", "eeeeea"), ["7667f53c7acbfde9bda7ede4"] = ("gray", "8b8e91"), ["0731781351be2610f5ef7939"] = ("olive green", "6a6f45"), ["b4251e3e0748a60e90259dae"] = ("flat dark earth", "927c5c"), ["2c0bd8a944c8fd6c19a56939"] = ("ASA coyote brown", "7a5c3e"), ["360c5c04d016fc86b35dd484"] = ("PETG-CF ranger green", "444c38"), ["c1ffaf2d0e70f77c862db984"] = ("silk gold", "c9a13b"), ["df59a31cc46861bed4afe547"] = ("hot pink", "e8459a"), ["df5cbb66b2dfb2cbcd6fa544"] = ("recycled black", "2b2b2d"), ["2d58af1ed706146d969017eb"] = ("PLA black", "262628") };
    public static readonly List<PlateItem> Plate = new List<PlateItem>();
    static readonly Dictionary<string, int> Paintable = new() { ["2997316fe0da0762a4107885"] = 1, ["9bda7be51e0c2e169b71288d"] = 1, ["cc6ae06a2bd15da654a0805e"] = 1, ["3dd8ef378ce4d28b92222994"] = 1, ["2e3f0b8062df9c9ff8508086"] = 1, ["56ea3adc8afd68231fde71a5"] = 1, ["f859b9a3d40a6fe8c2886267"] = 1, ["a4031c99d0cf923e27a94ed2"] = 1, ["c77dc110a050a2a5eb772a3f"] = 2, ["3a1ec1e3565854fde030f26a"] = 2, ["62d442db509ffca2984b7817"] = 2, ["38f097014d6beeea20123522"] = 2, ["2dac8e86b5f7a50c60b48b44"] = 2, ["6485acf5a47f6c7d37bf8c1b"] = 2, ["13a93e1592e12d8a4aded881"] = 2, ["b8bbcb0f79a0f19afa5f8d03"] = 1, ["9eac5fb05cdb625d6b92032c"] = 1, ["516241232d0a24e455979717"] = 1, ["77a43925f6d6287897680d00"] = 1, ["9a0a181b86e539792d7c3599"] = 1, ["07904cadd04501c4526487ad"] = 1, ["5e6db16c46e940603ce67d3b"] = 1, ["29b607873842bf826c8a2341"] = 2, ["17ea9e5a2f0d70ab40bc7388"] = 1, ["ff18805c13c3852dea942d9e"] = 1, ["b41495137c918ca8e112282f"] = 1, ["fe0d2b370e1fac09253f677a"] = 2, ["0d536e32c20b1047dfbaeb95"] = 1, ["0b43ce2bc41dd25d2cdbced6"] = 1, ["b924a64370214d7c4cf06581"] = 1, ["88f31a597181e5d108fba1e3"] = 1, ["e50382a250c6028e7cfac970"] = 1, ["fe1bbc5571b77f5acc06e94a"] = 1, ["6a5bf597d96a9cc1ac9ac820"] = 1, ["6e62edab94d9c30d8819cd28"] = 1, ["ef5d70786a7492738b0495cf"] = 1, ["93e725e5930bf4e58f1e0745"] = 1, ["08bc0e67dac108e3b6ff03bb"] = 1, ["0a5186c87b28e008a1ced7a2"] = 1, ["5bd903baf87efdf8200164de"] = 1, ["bb5401bb24b98f09dac0a26f"] = 1, ["b82baba70e9c50f2b8690bfb"] = 1, ["4e2950cb61b67069aff1f2be"] = 1, ["21e09db0e47d54b6a5d1f460"] = 1 };
    const float Bed = 0.256f, Gap = 0.008f;

    static HashSet<string> Loaded() => new HashSet<string>(LoadedGrams().Where(kv => kv.Value > 0f).Select(kv => kv.Key));

    internal static string[] SlotSpools() => SlotItems().Select(i => i == null ? null : i.TemplateId.ToString()).ToArray();

    static Item[] SlotItems()
    {
        var behaviour = Plugin.Data()?.Template.AreaBehaviour;
        IEnumerable<Item> items = (behaviour as AirFilteringUnitBehaviour)?.UsingItems ?? Array.Empty<BarterItem>();
        if (!items.Any(i => i != null)) items = (behaviour as EFT.Hideout.BaseItemSlotsAreaBehaviour)?.UsingItems ?? new Item[0];
        return items.ToArray();
    }

    internal static (string name, string hex) SpoolInfo(string tpl) => Spools.TryGetValue(tpl, out var s) ? s : ("", "8b8e91");

    static Dictionary<string, float> LoadedGrams()
    {
        var d = new Dictionary<string, float>();
        if (PrinterData.Ready)
        {
            foreach (var roll in PrinterData.Filaments) d[roll.Template] = roll.Grams;
            return d;
        }
        foreach (var item in SlotItems())
        {
            if (item == null) continue;
            var tpl = item.TemplateId.ToString();
            if (!Spools.ContainsKey(tpl)) continue;
            float amount = item.GetItemComponent<ResourceComponent>()?.Value ?? Full;
            if (float.IsFinite(amount)) d[tpl] = (d.TryGetValue(tpl, out var g) ? g : 0f) + Mathf.Clamp(amount, 0f, Full);
        }
        return d;
    }

    static string[][] GroupsOf(string recipe) => Colours.TryGetValue(recipe, out var g) ? g : new[] { Spools.Keys.ToArray() };

    static List<Item> carried;
    static int carriedFrame = -1;

    static IEnumerable<Item> Carried(InventoryController inv)
    {
        var own = inv == null || inv == panel?.InventoryController;
        inv ??= panel?.InventoryController;
        if (inv == null) return Enumerable.Empty<Item>();
        if (own && carried != null && carriedFrame == UnityEngine.Time.frameCount) return carried;
        var all = inv.Inventory.Stash.GetAllItems().Concat(inv.Inventory.Equipment.GetAllItems()).ToList();
        if (own) { carried = all; carriedFrame = UnityEngine.Time.frameCount; }
        return all;
    }

    public static bool HasDesign(string recipe, InventoryController inv, out string name)
    {
        name = null;
        if (!Rows.TryGetValue(recipe, out var r) || string.IsNullOrEmpty(r.design)) return true;
        name = r.designName;
        if ((inv ?? panel?.InventoryController) == null) return true;
        return Carried(inv).Any(i => i.TemplateId.ToString() == r.design);
    }

    static Item Stick(string design) => Carried(null).FirstOrDefault(i => i.TemplateId.ToString() == design);
    public static Item Find(string id) => Carried(null).FirstOrDefault(i => i.Id.ToString() == id);

    static readonly Dictionary<string, string> Products = new Dictionary<string, string>();
    static readonly Dictionary<string, Item> samples = new Dictionary<string, Item>();

    internal static string ProductOf(string recipe) => recipe != null && Products.TryGetValue(recipe, out var t) ? t : null;

    internal static Item Sample(string tpl)
    {
        if (string.IsNullOrEmpty(tpl)) return null;
        var own = Carried(null).FirstOrDefault(i => i.TemplateId.ToString() == tpl);
        if (own != null) return own;
        if (samples.TryGetValue(tpl, out var it) && it != null) return it;
        try { it = Comfort.Common.Singleton<EFT.ItemFactory>.Instance.CreateItem(EFT.MongoID.Generate(false).ToString(), tpl, null); }
        catch (Exception e) { Plugin.Log.LogWarning("item menu: " + e.Message); }
        return samples[tpl] = it;
    }

    static void Menu(Component target, Func<Item> item) => target.gameObject.AddComponent<PrinterItemMenu>().Item = item;

    static TMPro.TextMeshProUGUI Wrap(TMPro.TextMeshProUGUI t, float width)
    {
        t.enableWordWrapping = true;
        t.overflowMode = TMPro.TextOverflowModes.Overflow;
        var le = t.GetComponent<UnityEngine.UI.LayoutElement>();
        le.minHeight = le.preferredHeight = Mathf.Ceil(t.GetPreferredValues(t.text, width, 0f).y) + 2f;
        return t;
    }

    static TMPro.TextMeshProUGUI Keep(TMPro.TextMeshProUGUI t)
    {
        t.GetComponent<UnityEngine.UI.LayoutElement>().minWidth = t.GetPreferredValues(t.text).x + 2f;
        return t;
    }

    static float Seconds(string recipe)
    {
        var s = Schemes().FirstOrDefault(k => k._id == recipe);
        return s != null ? s.productionTime : 0f;
    }

    static ProductionScheme[] schemes;
    static ProductionPanel schemesOf;

    static ProductionScheme[] Schemes()
    {
        if (panel == null) return Array.Empty<ProductionScheme>();
        if (schemes == null || schemesOf != panel)
        {
            schemes = (panel._schemes ?? new BaseHideoutScheme[0]).OfType<ProductionScheme>().ToArray();
            schemesOf = panel;
        }
        return schemes;
    }

    public static bool Keeps(ProductionPanel p, ProductionScheme sch)
    {
        if (sch._id == PlateRecipe || sch._id == RecycleRecipe) return true;
        var producers = p._producers;
        return producers != null && producers.Any(x => x.ProducingItems.ContainsKey(sch._id) || x.CompleteItemsStorage.GetItemsCount(sch._id) > 0);
    }

    static string Label(string recipe) => Rows.TryGetValue(recipe, out var r)
        ? (r.group == "Suppressors" || r.group == "Benchy" || r.group == "Accessories" ? r.part : r.group + " " + r.part.ToLowerInvariant()) : recipe;

    static string Time(float s)
    {
        var m = Mathf.RoundToInt(s / 60f);
        return m >= 60 ? $"{m / 60}h {m % 60:00}m" : $"{Mathf.Max(1, m)} min";
    }

    const float Tolerance = 0.0005f;

    static Vector2[] Corners(PlateItem p, Vector2? at = null)
    {
        var c = at ?? p.at;
        var a = p.angle * Mathf.Deg2Rad;
        var ax = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (p.size.x / 2f);
        var ay = new Vector2(-Mathf.Sin(a), Mathf.Cos(a)) * (p.size.y / 2f);
        return new[] { c + ax + ay, c - ax + ay, c - ax - ay, c + ax - ay };
    }

    static bool Inside(Vector2[] c) => c.All(q => q.x >= -Tolerance && q.y >= -Tolerance && q.x <= Bed + Tolerance && q.y <= Bed + Tolerance);

    static bool Overlap(Vector2[] a, Vector2[] b, float gap)
    {
        foreach (var poly in new[] { a, b })
            for (var i = 0; i < 2; i++)
            {
                var e = poly[i + 1] - poly[i];
                if (e.sqrMagnitude < 1e-12f) continue;
                var n = new Vector2(-e.y, e.x).normalized;
                float amin = float.MaxValue, amax = float.MinValue, bmin = float.MaxValue, bmax = float.MinValue;
                foreach (var q in a) { var d = Vector2.Dot(q, n); if (d < amin) amin = d; if (d > amax) amax = d; }
                foreach (var q in b) { var d = Vector2.Dot(q, n); if (d < bmin) bmin = d; if (d > bmax) bmax = d; }
                if (amax + gap <= bmin || bmax + gap <= amin) return false;
            }
        return true;
    }

    internal static void Problems(out HashSet<int> off, out HashSet<int> clash)
    {
        off = new HashSet<int>(); clash = new HashSet<int>();
        var cs = Plate.Select(p => Corners(p)).ToList();
        for (var i = 0; i < cs.Count; i++)
        {
            if (!Inside(cs[i])) off.Add(i);
            for (var j = i + 1; j < cs.Count; j++)
                if (Overlap(cs[i], cs[j], -Tolerance)) { clash.Add(i); clash.Add(j); }
        }
    }

    static bool Place(PlateItem it, IEnumerable<PlateItem> others)
    {
        var placed = others.Where(o => o != it).Select(o => Corners(o)).ToList();
        const float step = 0.004f, clear = Gap / 2f;
        foreach (var turn in it.size.x >= it.size.y ? new[] { 0f, 90f } : new[] { 90f, 0f })
        {
            it.angle = turn;
            float w = turn == 0f ? it.size.x : it.size.y, h = turn == 0f ? it.size.y : it.size.x;
            for (var y = clear + h / 2f; y + h / 2f <= Bed - clear + 1e-5f; y += step)
                for (var x = clear + w / 2f; x + w / 2f <= Bed - clear + 1e-5f; x += step)
                {
                    var c = Corners(it, new Vector2(x, y));
                    if (placed.Any(o => Overlap(o, c, clear))) continue;
                    it.at = new Vector2(x, y);
                    return true;
                }
        }
        it.angle = 0f;
        it.at = new Vector2(Bed / 2f, Bed / 2f);
        return false;
    }

    sealed class BuildJob { public string name; public List<(string tpl, string slot, string[] spools)> items; }
    static readonly List<BuildJob> Standard = new List<BuildJob> { new BuildJob { name = "Ruger 10/22 Guinea Pig XL", items = new List<(string tpl, string slot, string[] spools)> { ("354216558a29d4d275914045", "", null), ("c155b2b6cba92bb314cfdbc7", "mod_magazine", null), ("1383b9db3475c20a332798df", "mod_stock", null), ("1d6bcf31c1ab0e11285e6364", "mod_barrel", null) } }, new BuildJob { name = "Ruger 10/22 Guinea Pig XL suppressed", items = new List<(string tpl, string slot, string[] spools)> { ("354216558a29d4d275914045", "", null), ("c155b2b6cba92bb314cfdbc7", "mod_magazine", null), ("1383b9db3475c20a332798df", "mod_stock", null), ("7a911cdc2a0bfe9e1140732f", "mod_barrel", null), ("027336ab7c797cf8dfc13a32", "mod_muzzle", null), ("558022b54bdc2dac148b458d", "mod_scope", null), ("5b7be4895acfc400170e2dd5", "mod_mount_000", null), ("5b057b4f5acfc4771e1bd3e9", "mod_foregrip", null) } }, new BuildJob { name = "Hitchhiker Rifle", items = new List<(string tpl, string slot, string[] spools)> { ("4429e2399ac263ccc9a5b399", "", null), ("4c768f36631b610b655be495", "mod_magazine", null), ("2f35fda9e19bcce042a53053", "mod_stock", null), ("ceb28dac5aab56fa67a4fd06", "mod_barrel", null), ("3d95fa3a55248ec034fae38c", "patron_in_weapon", null) } }, new BuildJob { name = "Hitchhiker Pistol", items = new List<(string tpl, string slot, string[] spools)> { ("4429e2399ac263ccc9a5b399", "", null), ("4c768f36631b610b655be495", "mod_magazine", null), ("2f35fda9e19bcce042a53053", "mod_stock", null), ("b2c4efd22b60ac9892e815ca", "mod_barrel", null), ("3d95fa3a55248ec034fae38c", "patron_in_weapon", null) } }, new BuildJob { name = "Hitchhiker HTRD27", items = new List<(string tpl, string slot, string[] spools)> { ("4429e2399ac263ccc9a5b399", "", null), ("4c768f36631b610b655be495", "mod_magazine", null), ("2f35fda9e19bcce042a53053", "mod_stock", null), ("afaabce4c0b8131b102aab24", "mod_barrel", null), ("77f70a59c1989b96d2619d38", "mod_sight_rear", null), ("3d95fa3a55248ec034fae38c", "patron_in_weapon", null) } }, new BuildJob { name = "Not-A-Glock", items = new List<(string tpl, string slot, string[] spools)> { ("bae377bf256136ea9f10471c", "", null), ("f3cd8dc9cc46be48bfa7f2af", "mod_barrel", null), ("cfef06faa528d35272a66518", "mod_reciever", null), ("4fe065c3f69c3330cce6930b", "mod_magazine", null) } }, new BuildJob { name = "Not-A-Glock suppressed", items = new List<(string tpl, string slot, string[] spools)> { ("bae377bf256136ea9f10471c", "", null), ("f3cd8dc9cc46be48bfa7f2af", "mod_barrel", null), ("cfef06faa528d35272a66518", "mod_reciever", null), ("4fe065c3f69c3330cce6930b", "mod_magazine", null), ("027336ab7c797cf8dfc13a32", "mod_muzzle", null) } }, new BuildJob { name = "Ruger 10/22 MOE X-22", items = new List<(string tpl, string slot, string[] spools)> { ("3f16949b3b0e6280d502ea74", "", null), ("dffc9a1acbc39fca8b1743a4", "mod_magazine", null), ("644e8a14054f764c4d7ed0c8", "mod_stock", null), ("7a911cdc2a0bfe9e1140732f", "mod_barrel", null), ("027336ab7c797cf8dfc13a32", "mod_muzzle", null), ("2b9c967ea352aa542ecb5895", "mod_mount", null), ("5b3b99265acfc4704b4a1afb", "mod_scope", null), ("618ba27d9008e4636a67f61d", "mod_scope", null), ("5b7be4895acfc400170e2dd5", "mod_mount", null), ("5b057b4f5acfc4771e1bd3e9", "mod_foregrip", null) } }, new BuildJob { name = "3DSS Printorez", items = new List<(string tpl, string slot, string[] spools)> { ("9769a995b6c0badab2e1a693", "", null), ("5a7ad2e851dfba0016153692", "mod_magazine", null), ("f23594b00ba6326f196c2deb", "mod_muzzle", null), ("ee22f7a72a45aebfa44292bf", "mod_reciever", null), ("03a9dce634b8c464ddb1bdd2", "mod_stock", null), ("4685fe537cf7e936d8ebd88a", "mod_handguard", null) } }, new BuildJob { name = "FGC-9 MkII Standard", items = new List<(string tpl, string slot, string[] spools)> { ("a83411c646e8a1a8652f603e", "", null), ("b99bbcf78398c2eea6ff8904", "mod_magazine", null), ("7f2925a85e1b11421003c861", "mod_reciever", null), ("cdad2576b16e9497fce35062", "mod_barrel", null), ("f0fb1a331bb7fca2ec3484d6", "mod_stock_001", null) } }, new BuildJob { name = "Grozn't Standard", items = new List<(string tpl, string slot, string[] spools)> { ("82c3e14b032f3148e2da91e9", "", null), ("c3ad25a2d160aa0092a7cc83", "mod_gas_block", null), ("29d6c22c28258e2792ca923b", "mod_foregrip", null), ("59d6507c86f7741b846413a2", "mod_reciever", null), ("59d650cf86f7741b846413a4", "mod_sight_rear", null), ("59d64fc686f774171b243fe2", "mod_muzzle", null), ("59d625f086f774661516605d", "mod_magazine", null), ("5b30b0dc5acfc400153b7124", "mod_scope", null) } }, new BuildJob { name = "Nylaug", items = new List<(string tpl, string slot, string[] spools)> { ("6718817435e3cfd9550d2c27", "", null), ("62e7c98b550c8218d602cbb4", "mod_magazine", null), ("62ebbc53e3c1e1ec7c02c44f", "mod_charge", null), ("0b0eb8b378fd78b0006d972e", "mod_reciever", null), ("a8abaa0a185b29dff65a4038", "mod_barrel", null), ("544a38634bdc2d58388b4568", "mod_muzzle", null), ("671883292e2eeb98d406f3b8", "mod_foregrip", null), ("097f41bfdc4d226b91dfca45", "mod_handguard", null), ("f12950a7055512e656d2eb56", "mod_mount", null) } }, new BuildJob { name = "Orca V5.3 Standard", items = new List<(string tpl, string slot, string[] spools)> { ("f67afba70527c1e218aae045", "", null), ("55d4887d4bdc2d962f8b4570", "mod_magazine", null), ("4f6a79c7efb335b888136aa2", "mod_reciever", null), ("55d3632e4bdc2d972f8b4569", "mod_barrel", null), ("56eabcd4d2720b66698b4574", "mod_gas_block", null), ("544a38634bdc2d58388b4568", "mod_muzzle", null), ("bdb12d8bb1c8b15d3469b83b", "mod_handguard", null), ("b5da603d2553d9f31499382e", "mod_stock", null), ("55d44fd14bdc2d962f8b456e", "mod_charge", null) } }, new BuildJob { name = "Plastikov V4 Standard", items = new List<(string tpl, string slot, string[] spools)> { ("ed2320e6a99f08437629b835", "", null), ("59c6633186f7740cf0493bb9", "mod_gas_block", null), ("5cbda9f4ae9215000e5b9bfc", "mod_handguard", null), ("59d64fc686f774171b243fe2", "mod_muzzle", null), ("5b30ac585acfc433000eb79c", "mod_pistol_grip", null), ("59d650cf86f7741b846413a4", "mod_sight_rear", null), ("59d6272486f77466146386ff", "mod_magazine", null), ("6529348224cbe3c74a05e5c4", "mod_stock", null), ("6529366450dc782999054ba0", "mod_stock", null), ("56eabf3bd2720b75698b4569", "mod_stock_000", null) } }, new BuildJob { name = "SL-15 V4.8 Standard", items = new List<(string tpl, string slot, string[] spools)> { ("a75fe70c77696ba51d4419e9", "", null), ("55d4887d4bdc2d962f8b4570", "mod_magazine", null), ("55d355e64bdc2d962f8b4569", "mod_reciever", null), ("55d3632e4bdc2d972f8b4569", "mod_barrel", null), ("544a38634bdc2d58388b4568", "mod_muzzle", null), ("5ae30e795acfc408fb139a0b", "mod_gas_block", null), ("5ae30db85acfc408fb139a05", "mod_handguard", null), ("637f57a68d137b27f70c4968", "mod_handguard", null), ("5ae30bad5acfc400185c2dc4", "mod_sight_rear", null), ("5649be884bdc2d79388b4577", "mod_stock", null), ("55d4ae6c4bdc2d8b2f8b456e", "mod_stock_000", null), ("55d44fd14bdc2d962f8b456e", "mod_charge", null) } }, new BuildJob { name = "SL-15 V4.8 Hoffman stock, STNKR", items = new List<(string tpl, string slot, string[] spools)> { ("a75fe70c77696ba51d4419e9", "", null), ("55d4887d4bdc2d962f8b4570", "mod_magazine", null), ("55d355e64bdc2d962f8b4569", "mod_reciever", null), ("55d3632e4bdc2d972f8b4569", "mod_barrel", null), ("544a38634bdc2d58388b4568", "mod_muzzle", null), ("56eabcd4d2720b66698b4574", "mod_gas_block", null), ("083cd9e2b0cb639b3cf172df", "mod_handguard", null), ("ff10658a6896d83bfec7fb3e", "mod_stock", null), ("55d44fd14bdc2d962f8b456e", "mod_charge", null) } }, new BuildJob { name = "SL-308 V3.9 Standard", items = new List<(string tpl, string slot, string[] spools)> { ("c603967716a93a32f05e2820", "", null), ("5df8f541c41b2312ea3335e3", "mod_magazine", null), ("5649be884bdc2d79388b4577", "mod_stock", null), ("5ae30c9a5acfc408fb139a03", "mod_stock_000", null), ("5df8e4080b92095fd441e594", "mod_reciever", null), ("5df917564a9f347bc92edca3", "mod_barrel", null), ("5dfa3cd1b33c0951220c079b", "mod_muzzle", null), ("5dfa3d45dfc58d14537c20b0", "mod_gas_block", null), ("5df916dfbb49d91fb446d6b9", "mod_handguard", null), ("5dfa3d950dee1b22f862eae0", "mod_sight_front", null), ("5dfa3d7ac41b2312ea33362a", "mod_sight_rear", null), ("5df8e053bb49d91fb446d6a6", "mod_charge", null) } } };
    static readonly HashSet<string> BuiltIn = new HashSet<string> { "1383b9db3475c20a332798df", "4685fe537cf7e936d8ebd88a", "4c768f36631b610b655be495" };
    static List<BuildJob> saved;
    static bool fetching;
    public static readonly List<PlateItem> Waiting = new List<PlateItem>();
    const string BuildsGroup = "Builds";

    static Dictionary<string, string> ByProduct()
    {
        var d = new Dictionary<string, string>();
        foreach (var kv in Products) if (Rows.ContainsKey(kv.Key) && !d.ContainsKey(kv.Value)) d[kv.Value] = kv.Key;
        return d;
    }

    static bool Loose(string slot) => slot == "cartridges" || slot.StartsWith("patron_in_weapon") || slot.StartsWith("camora");

    static List<(string recipe, string[] spools)> PartsOf(BuildJob b, Dictionary<string, string> byProduct, out int bought)
    {
        var parts = new List<(string, string[])>();
        bought = 0;
        foreach (var (tpl, slot, spools) in b.items)
        {
            if (byProduct.TryGetValue(tpl, out var recipe)) parts.Add((recipe, spools));
            else if (!BuiltIn.Contains(tpl) && !Loose(slot ?? "")) bought++;
        }
        return parts;
    }

    static async void FetchBuilds()
    {
        if (fetching) return;
        fetching = true;
        var list = new List<BuildJob>();
        try
        {
            var o = Newtonsoft.Json.Linq.JObject.Parse(await SPTushonka.Common.Http.RequestHandler.PostJsonAsync("/xicarus/printer/builds", "{}"));
            foreach (var b in (o["builds"] as Newtonsoft.Json.Linq.JArray) ?? new Newtonsoft.Json.Linq.JArray())
                list.Add(new BuildJob
                {
                    name = (string)b["name"],
                    items = ((b["items"] as Newtonsoft.Json.Linq.JArray) ?? new Newtonsoft.Json.Linq.JArray()).Select(i => ((string)i["tpl"], (string)i["slot"] ?? "",
                        i["spools"] is Newtonsoft.Json.Linq.JArray s ? s.Select(x => (string)x).ToArray() : null)).ToList(),
                });
        }
        catch (Exception e) { Plugin.Log.LogWarning("printer builds: " + e.Message); }
        finally { fetching = false; }
        saved = list;
        if (group == BuildsGroup) Refresh();
    }

    static void AddBuild(BuildJob b)
    {
        var parts = new List<PlateItem>();
        foreach (var (recipe, spools) in PartsOf(b, ByProduct(), out _))
        {
            var it = new PlateItem { recipe = recipe, spools = Natural(recipe), size = PrintView.Footprint(recipe), own = true };
            if (spools != null && spools.Length > 0)
            {
                var allowed = Allowed(recipe);
                for (var i = 0; i < it.spools.Length && i < allowed.Length; i++)
                {
                    var want = spools[Mathf.Min(i, spools.Length - 1)];
                    if (allowed[i].Contains(want)) it.spools[i] = want;
                }
            }
            parts.Add(it);
        }
        if (parts.Count == 0) { NotificationManager.DisplayWarningNotification(b.name + " · No printable parts"); return; }
        var onPlate = 0;
        foreach (var it in parts.OrderByDescending(p => p.size.x * p.size.y))
        {
            if (Place(it, Plate) || Plate.Count == 0) { Plate.Add(it); onPlate++; }
            else Waiting.Add(it);
        }
        selected = Plate.Count - 1;
        var waiting = parts.Count - onPlate;
        NotificationManager.DisplayMessageNotification(waiting > 0 ? $"{b.name} · {onPlate} on plate · {waiting} waiting" : $"{b.name} · {onPlate} on plate");
        Refresh();
    }

    static void LoadWaiting()
    {
        foreach (var it in Waiting.OrderByDescending(p => p.size.x * p.size.y).ToList())
            if (Place(it, Plate) || Plate.Count == 0) { Plate.Add(it); Waiting.Remove(it); }
    }

    static void BuildRows(Transform left)
    {
        if (saved == null && !fetching) FetchBuilds();
        var byProduct = ByProduct();
        void Section(string title, IEnumerable<BuildJob> jobs, string empty)
        {
            Text(left, title, 12, Muted, caps: true);
            var col = Stack(left, true, 4);
            var any = false;
            foreach (var b in jobs)
            {
                var parts = PartsOf(b, byProduct, out var bought);
                if (parts.Count == 0) continue;
                any = true;
                var row = Node("build", col);
                var img = Fill(row, ChipBg);
                var btn = row.gameObject.AddComponent<UnityEngine.UI.Button>();
                btn.targetGraphic = img;
                var job = b;
                btn.onClick.AddListener(() => AddBuild(job));
                var h = row.gameObject.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
                h.padding = new RectOffset(10, 10, 4, 4);
                h.spacing = 10;
                h.childControlWidth = h.childControlHeight = true;
                h.childForceExpandWidth = h.childForceExpandHeight = false;
                h.childAlignment = TextAnchor.MiddleLeft;
                Size(row, h: 42);
                var names = Stack(row, true, 0);
                Size(names, flexW: 1);
                Text(names, b.name, 16, Ink);
                var grams = parts.Sum(p => Plugin.Grams.TryGetValue(p.recipe, out var g) ? g : 0);
                var secs = parts.Sum(p => Seconds(p.recipe));
                Text(names, $"{parts.Count} printed · {grams} g · {Time(secs)}" + (bought > 0 ? $" · {bought} bought" : ""), 12, Muted);
                var plus = Node("plus", row);
                Fill(plus, new Color(0.13f, 0.13f, 0.11f)).raycastTarget = false;
                Size(plus, 30, 30);
                var pt = Text(plus, "+", 20, Accent, align: TMPro.TextAlignmentOptions.Center);
                ((RectTransform)pt.transform).anchorMin = Vector2.zero; ((RectTransform)pt.transform).anchorMax = Vector2.one; ((RectTransform)pt.transform).sizeDelta = Vector2.zero;
            }
            if (!any) Text(col, empty, 13, Dim);
        }
        Section("Your builds", saved ?? new List<BuildJob>(), saved == null ? "Loading builds" : "No printable builds");
        Section("Standard builds", Standard, "None");
    }

    internal static void Arrange()
    {
        var done = new List<PlateItem>();
        foreach (var it in Plate.OrderByDescending(p => p.size.x * p.size.y).ToList()) { Place(it, done); done.Add(it); }
        Refresh();
    }

    static RectTransform bedRect;
    static readonly List<(RectTransform r, UnityEngine.UI.Image[] edges)> partViews = new List<(RectTransform, UnityEngine.UI.Image[])>();
    internal static int hovered = -1, dragging = -1;

    internal static bool PlatePoint(out Vector2 p)
    {
        p = default;
        if (bedRect == null) return false;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(bedRect, UiMouse.At, UiMouse.Cam(bedRect), out var l)) return false;
        var r = bedRect.rect;
        var k = r.width / Bed;
        p = new Vector2((l.x - r.xMin) / k, (r.yMax - l.y) / k);
        return true;
    }

    internal static Vector2 CentreOf(int i) => i >= 0 && i < Plate.Count ? Plate[i].at : Vector2.zero;

    internal static void BeginDrag(int i)
    {
        if (i < 0 || i >= Plate.Count) return;
        dragging = selected = i;
        Outline();
    }

    internal static void DragTo(int i, Vector2 c)
    {
        if (i < 0 || i >= Plate.Count) return;
        Plate[i].at = new Vector2(Mathf.Clamp(c.x, 0f, Bed), Mathf.Clamp(c.y, 0f, Bed));
        Show(i);
        Outline();
    }

    internal static void EndDrag()
    {
        dragging = -1;
        Refresh();
    }

    internal static void Turn(int i, float by)
    {
        if (i < 0 || i >= Plate.Count) return;
        Plate[i].angle = Mathf.Repeat(Mathf.Round(Plate[i].angle + by), 360f);
        if (dragging >= 0) { Show(i); Outline(); }
        else { selected = i; Refresh(); }
    }

    static void Show(int i)
    {
        if (i < 0 || i >= partViews.Count || partViews[i].r == null || bedRect == null) return;
        var k = bedRect.rect.width / Bed;
        var it = Plate[i];
        partViews[i].r.anchoredPosition = new Vector2(it.at.x * k, -it.at.y * k);
        partViews[i].r.localEulerAngles = new Vector3(0, 0, -it.angle);
    }

    static void Outline()
    {
        Problems(out var off, out var clash);
        for (var i = 0; i < partViews.Count; i++)
        {
            var c = off.Contains(i) || clash.Contains(i) ? Bad : i == selected ? Accent : new Color(0, 0, 0, 0.55f);
            foreach (var e in partViews[i].edges) if (e != null) e.color = c;
        }
    }

    internal static void Keys()
    {
        if (!Input.GetKeyDown(KeyCode.R)) return;
        var sel = UnityEngine.EventSystems.EventSystem.current?.currentSelectedGameObject;
        if (sel != null && (sel.GetComponent<TMPro.TMP_InputField>() != null || sel.GetComponent<UnityEngine.UI.InputField>() != null)) return;
        var i = dragging >= 0 ? dragging : hovered >= 0 ? hovered : selected;
        if (i >= 0 && i < Plate.Count) Turn(i, 90f);
    }

    static string GroupOf(string recipe) => Rows.TryGetValue(recipe, out var r) ? r.group : recipe;
    static PlateItem Leader(string group) => Plate.FirstOrDefault(p => GroupOf(p.recipe) == group);

    static string[][] Allowed(string recipe)
    {
        if (!Paintable.TryGetValue(recipe, out var regions)) return GroupsOf(recipe);
        var any = Spools.Keys.Where(k => Spools[k].name.IndexOf("TPU", StringComparison.OrdinalIgnoreCase) < 0).ToArray();
        return regions == 2 ? new[] { any, any } : new[] { any };
    }

    static List<string> Variants(string recipe) => Rows.TryGetValue(recipe, out var row)
        ? Schemes().Select(s => s._id).Where(id => Rows.TryGetValue(id, out var r) && r.group == row.group && r.part == row.part).ToList()
        : new List<string> { recipe };

    static void Follow(PlateItem it, PlateItem lead)
    {
        if (lead == null || lead == it || lead.spools.Length == 0) return;
        var variants = Variants(it.recipe);
        string pick = null;
        if (variants.Count > 1 && Rows.TryGetValue(lead.recipe, out var lr))
            pick = variants.FirstOrDefault(v => Rows[v].colour == lr.colour)
                ?? variants.FirstOrDefault(v => Natural(v).SequenceEqual(lead.spools))
                ?? variants.FirstOrDefault(v => GroupsOf(v).Length > 0 && GroupsOf(v)[0].Contains(lead.spools[0]));
        if (pick != null && pick != it.recipe) { it.recipe = pick; it.size = PrintView.Footprint(pick); }
        var spools = Natural(it.recipe);
        var allowed = Allowed(it.recipe);
        for (var i = 0; i < spools.Length && i < allowed.Length; i++)
        {
            var s = lead.spools[Mathf.Min(i, lead.spools.Length - 1)];
            if (allowed[i].Contains(s)) spools[i] = s;
        }
        it.spools = spools;
    }

    static void ColoursSet(PlateItem it)
    {
        var group = GroupOf(it.recipe);
        if (Leader(group) != it) { it.own = true; return; }
        foreach (var p in Plate)
            if (p != it && !p.own && GroupOf(p.recipe) == group) Follow(p, it);
    }

    static string GroupNoun(string group, bool many) => group == "Suppressors" ? (many ? "suppressors" : "suppressor")
        : group == "Benchy" ? (many ? "Benchies" : "Benchy") : group == "Accessories" ? (many ? "accessories" : "accessory")
        : group + (many ? " parts" : " part");

    static string[] Natural(string recipe)
    {
        var loaded = Loaded();
        var spools = GroupsOf(recipe).Select(g => g.FirstOrDefault(loaded.Contains) ?? g[0]).ToArray();
        return Paintable.TryGetValue(recipe, out var regions) && regions == 2 && spools.Length == 1 ? new[] { spools[0], spools[0] } : spools;
    }

    static bool Custom(PlateItem it)
    {
        var g = GroupsOf(it.recipe);
        if (it.spools.Length != g.Length) return it.spools.Distinct().Count() > 1 || !g[0].Contains(it.spools[0]);
        return it.spools.Where((s, i) => !g[i].Contains(s)).Any();
    }

    static void Add(string recipe)
    {
        var it = new PlateItem { recipe = recipe, spools = Natural(recipe) };
        Follow(it, Leader(GroupOf(recipe)));
        it.size = PrintView.Footprint(it.recipe);
        Place(it, Plate);
        Plate.Add(it);
        selected = Plate.Count - 1;
        Refresh();
    }

    internal static void AddIn(string recipe, string spool)
    {
        if (spool != null && !Allowed(recipe).Any(g => g.Contains(spool))) recipe = Variants(recipe).FirstOrDefault(v => Allowed(v).Any(g => g.Contains(spool))) ?? recipe;
        var it = new PlateItem { recipe = recipe, spools = Natural(recipe), size = PrintView.Footprint(recipe), own = true };
        var allowed = Allowed(recipe);
        for (var i = 0; spool != null && i < it.spools.Length && i < allowed.Length; i++) if (allowed[i].Contains(spool)) it.spools[i] = spool;
        Place(it, Plate);
        Plate.Add(it);
    }

    internal static void PrintPlate()
    {
        var items = Plate.ToList();
        PrinterData.PrintPlates(new[] { items.Select(p => new PrinterData.PlatePart { Recipe = p.recipe, Spools = p.spools, X = p.at.x - Bed / 2f, Y = p.at.y - Bed / 2f, Angle = p.angle }) }, ok => { if (ok) Plate.RemoveAll(items.Contains); });
    }

    internal static string TileOf(string recipe)
    {
        var one = PrinterData.Tiles.Where(t => t.Kind == "Part" && t.Parts.Count == 1).ToList();
        return (one.FirstOrDefault(t => t.Parts[0].Recipe == recipe) ?? (Rows.TryGetValue(recipe, out var r) ? one.FirstOrDefault(t => Rows.TryGetValue(t.Parts[0].Recipe, out var o) && o.group == r.group && o.part == r.part) : null))?.Id;
    }

    internal static List<PrinterMenu.Scrap> Scraps() => Recyclable().GroupBy(i => i.TemplateId.ToString()).Select(g => new PrinterMenu.Scrap
    { Template = g.Key, Name = PrinterData.Tiles.FirstOrDefault(t => t.Kind == "Part" && t.Picture == g.Key)?.Name ?? g.First().LocalizedShortName(), Grams = Printed[g.Key], Ids = g.Select(i => i.Id.ToString()).ToList() }).OrderBy(s => s.Name).ToList();

    static int Level() => Plugin.Data()?.CurrentLevel ?? 0;

    static string state;

    static int listed;

    public static void Tick()
    {
        if (panel == null || root == null && !PrinterMenuView.On) return;
        var list = List();
        if (list != null && list.Views.Count != listed)
        {
            listed = list.Views.Count;
            list.FilterBy(Match);
        }
        if (root == null || !root.gameObject.activeInHierarchy || UnityEngine.Time.frameCount % 15 != 0) return;
        var s = $"{PrinterData.Revision}|{Running()?.Id}|{PrintView.CurrentPlate}|{Level()}|{List()?.Views.Count}";
        if (s == state) return;
        if (dragging >= 0) return;
        state = s;
        Refresh();
    }

    static PrinterData.Job Running() => PrinterData.Current;

    internal static void Sync(List<(int slot, string id, float grams)> slots, Dictionary<string, float> stock)
    {
        try
        {
            var items = SlotItems();
            foreach (var (slot, id, grams) in slots)
            {
                var it = slot >= 0 && slot < items.Length ? items[slot] : null;
                if (it == null || !Spools.ContainsKey(it.TemplateId.ToString())) continue;
                if (id == null) Unslot(it, slot);
                else if (it.Id.ToString() == id) SetGrams(it, grams);
            }
            if (items.Length > 0 && Plugin.Data()?.Template.AreaBehaviour is AirFilteringUnitBehaviour afu) afu.ResourceConsumer.SetItems(afu.UsingItems);
            var stash = stock == null || stock.Count == 0 ? null : SPTushonka.Reflection.Utils.PatchConstants.BackEndSession?.Profile?.Inventory?.Stash;
            if (stash != null)
                foreach (var it in stash.GetAllItems())
                    if (stock.TryGetValue(it.Id.ToString(), out var g)) SetGrams(it, g);
        }
        catch (Exception e) { Plugin.Log.LogWarning("printer spools: " + e.Message); }
    }

    static bool sending;

    static async System.Threading.Tasks.Task<Newtonsoft.Json.Linq.JObject> AskAsync(string route, string body, string what)
    {
        sending = true;
        Refresh();
        string reply;
        try { reply = await SPTushonka.Common.Http.RequestHandler.PostJsonAsync(route, body); }
        catch (Exception e) { NotificationManager.DisplayWarningNotification("Server offline · " + e.Message); reply = null; }
        finally { sending = false; }
        return reply == null ? null : Reply(reply, what);
    }

    static Newtonsoft.Json.Linq.JObject Reply(string reply, string what)
    {
        Newtonsoft.Json.Linq.JObject o = null;
        try { o = string.IsNullOrEmpty(reply) ? null : Newtonsoft.Json.Linq.JObject.Parse(reply); } catch { }
        if (o != null && o["ok"] != null) return o;
        NotificationManager.DisplayWarningNotification(o?["err"]?.ToString() ?? "Declined · " + what);
        return null;
    }

    static string Missing()
    {
        if (Plate.Count == 0) return "Empty plate · Add parts";
        Problems(out var off, out var clash);
        if (off.Count > 0) return "Part outside plate";
        if (clash.Count > 0) return "Parts overlap";
        foreach (var it in Plate)
            if (!HasDesign(it.recipe, null, out var dn)) return $"Missing · {dn}";
        if (PrinterMenu.PlateLimit(Plate.SelectMany(p => p.spools)) is { } limit) return limit;
        var have = LoadedGrams();
        foreach (var kv in Need())
            if (!have.TryGetValue(kv.Key, out var g) || g < kv.Value)
                return $"{Spools[kv.Key].name} · {(have.TryGetValue(kv.Key, out var h) ? h : 0):0}/{kv.Value:0} g";
        return null;
    }

    internal static Dictionary<string, float> Need()
    {
        var need = new Dictionary<string, float>();
        foreach (var it in Plate)
        {
            var share = Mathf.Ceil((Plugin.Grams.TryGetValue(it.recipe, out var g) ? g : 0) / (float)Mathf.Max(1, it.spools.Length));
            foreach (var s in it.spools) need[s] = (need.TryGetValue(s, out var n) ? n : 0f) + share;
        }
        return need;
    }

    static void Print()
    {
        if (sending || PrinterData.Busy) return;
        var missing = Missing();
        if (missing != null) { NotificationManager.DisplayWarningNotification(missing); return; }
        var parts = Plate.Select(p => new PrinterData.PlatePart { Recipe = p.recipe, Spools = p.spools, X = p.at.x - Bed / 2f, Y = p.at.y - Bed / 2f, Angle = p.angle }).ToList();
        var items = Plate.ToList();
        PrinterData.PrintPlates(new[] { parts }, ok =>
        {
            if (!ok) { NotificationManager.DisplayWarningNotification(PrinterData.Error ?? "Plate declined"); Refresh(); return; }
            Plate.RemoveAll(items.Contains);
            LoadWaiting();
            selected = -1;
            if (PrinterData.WaitingNow > 0) NotificationManager.DisplayMessageNotification($"Queued · {PrinterData.WaitingNow}/{PrinterData.WaitingMax}");
            Refresh();
        });
        Refresh();
    }

    static IEnumerable<Item> Recyclable()
    {
        var inv = panel?.InventoryController;
        if (inv == null) return Enumerable.Empty<Item>();
        return inv.Inventory.Stash.GetAllItems().Where(i => Printed.ContainsKey(i.TemplateId.ToString()) && i.Parent is EFT.InventoryLogic.GridItemAddress);
    }

    static float HopperGrams() => Hopper.Select(Find).Where(i => i != null).Sum(i => Printed.TryGetValue(i.TemplateId.ToString(), out var g) ? g : 0);

    static void Shred()
    {
        if (sending || PrinterData.Busy) return;
        Hopper.RemoveAll(id => Find(id) == null);
        if (Hopper.Count == 0) { NotificationManager.DisplayWarningNotification("Hopper empty"); return; }
        PrinterData.Recycle(Hopper.ToList(), ok =>
        {
            if (ok) Hopper.Clear();
            else NotificationManager.DisplayWarningNotification(PrinterData.Error ?? "Parts declined");
            Refresh();
        });
        Refresh();
    }

    public static bool Is(ProductionPanel p) => p != null && Plugin.IsPrinter(p.AreaData?.Template);

    static string Name(ProductionScheme s) => s.endProduct.LocalizedName();

    static EFT.UI.AsyncViewList<ProductionScheme, ProduceView> List() =>
        panel == null ? null : panel._viewList;

    static bool Match(ProductionScheme s) => false;

    public static bool Hides(ProduceView view, ProductionScheme scheme) =>
        panel != null && (root != null || PrinterMenuView.On) && scheme != null && view.transform.IsChildOf(panel.transform) && !Match(scheme);

    static void Done(Transform parent)
    {
        if (!PrinterData.StashFull) return;
        var card = Stack(parent, true, 0, new RectOffset(8, 8, 8, 8));
        Fill(card, new Color(0.11f, 0.12f, 0.08f, 0.96f));
        Text(card, "Stash full", 17, Bad);
        foreach (var j in PrinterData.Jobs.Where(j => j.Status == "Done")) Text(card, j.Name + (j.Count > 1 ? $"  ×{j.Count}" : ""), 14, Ink);
    }

    public static void Detach(ProductionPanel p)
    {
        PrinterMenuView.Detach(p);
        var old = p != null && p._container != null ? p._container.Find(Root) : null;
        if (old != null) UnityEngine.Object.Destroy(old.gameObject);
    }

    public static void Attach(ProductionPanel p)
    {
        Detach(p);
        if (Plugin.NewMenu.Value) recycling = false;
        panel = p;
        search = "";
        saved = null;
        PrinterData.Refresh();
        if (List() == null) return;
        font = font != null ? font : BodyFont(p);
        if (Plugin.NewMenu.Value)
        {
            foreach (var sch in Schemes()) Products[sch._id] = sch.endProduct.ToString();
            root = null;
            PrinterMenuView.Attach(p, font);
            return;
        }
        var go = new GameObject(Root, new Il2CppReferenceArray<Il2CppSystem.Type>(new[] { Il2CppType.Of<RectTransform>() }));
        go.transform.SetParent(p._container, false);
        go.transform.SetAsFirstSibling();
        root = go.transform;
        go.AddComponent<UnityEngine.UI.LayoutElement>().minHeight = 420;
        var h = go.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
        h.spacing = 0;
        h.padding = new RectOffset(4, 4, 6, 6);
        h.childControlWidth = h.childControlHeight = true;
        h.childForceExpandWidth = false;
        h.childForceExpandHeight = true;
        Refresh();
        p.StartCoroutine(Focus());
    }

    static TMPro.TMP_FontAsset BodyFont(ProductionPanel p)
    {
        bool Bold(TMPro.TMP_FontAsset f) => f == null || f.name.IndexOf("Bold", StringComparison.OrdinalIgnoreCase) >= 0
                                            || f.name.IndexOf("Black", StringComparison.OrdinalIgnoreCase) >= 0 || f.name.IndexOf("Heavy", StringComparison.OrdinalIgnoreCase) >= 0;
        var seen = p.GetComponentsInParent<Canvas>(true).SelectMany(c => c.GetComponentsInChildren<TMPro.TextMeshProUGUI>(true)).Select(t => t.font)
            .Where(f => f != null).GroupBy(f => f).OrderByDescending(g => g.Count()).Select(g => g.Key).ToList();
        var pick = seen.FirstOrDefault(f => !Bold(f))
                   ?? Resources.FindObjectsOfTypeAll<TMPro.TMP_FontAsset>().FirstOrDefault(f => f.name.IndexOf("Bender", StringComparison.OrdinalIgnoreCase) >= 0 && !Bold(f))
                   ?? (p._header != null ? p._header.font : null);

        return pick;
    }

    static IEnumerator Focus()
    {
        yield return null;
        yield return null;
        var sr = panel != null ? panel.GetComponentInParent<UnityEngine.UI.ScrollRect>() : null;
        if (sr == null || root == null) yield break;
        foreach (Transform c in sr.content)
        {
            if (c.name.IndexOf("Bonus", StringComparison.OrdinalIgnoreCase) >= 0) c.gameObject.SetActive(false);

        }
        Canvas.ForceUpdateCanvases();
        var y = -sr.content.InverseTransformPoint(root.position).y;
        sr.content.anchoredPosition = new Vector2(sr.content.anchoredPosition.x, Mathf.Max(0f, y - 60f));
    }

    static string Path(Transform t) { var s = ""; for (var x = t; x != null; x = x.parent) s = x.name + "(" + (x as RectTransform)?.rect.size + ")/" + s; return s; }

    public static void Search(string value)
    {
        search = value ?? "";
        Refresh();
    }

    static readonly Color Ink = new Color(0.91f, 0.90f, 0.84f), Muted = new Color(0.62f, 0.61f, 0.56f), Dim = new Color(0.43f, 0.43f, 0.40f),
                          Accent = new Color(0.85f, 0.79f, 0.54f), Good = new Color(0.65f, 0.78f, 0.42f), Bad = new Color(0.88f, 0.54f, 0.36f),
                          PanelBg = new Color(0.07f, 0.075f, 0.075f, 0.92f), ChipBg = new Color(0.09f, 0.09f, 0.09f, 0.95f), ChipOn = new Color(0.15f, 0.15f, 0.12f, 1f);

    static RectTransform Node(string name, Transform parent)
    {
        var go = new GameObject(name, new Il2CppReferenceArray<Il2CppSystem.Type>(new[] { Il2CppType.Of<RectTransform>() }));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    static UnityEngine.UI.Image Fill(Transform t, Color c)
    {
        var img = t.gameObject.AddComponent<UnityEngine.UI.Image>();
        img.color = c;
        return img;
    }

    static TMPro.TextMeshProUGUI Text(Transform parent, string s, float size, Color c, bool caps = false, TMPro.TextAlignmentOptions align = TMPro.TextAlignmentOptions.MidlineLeft)
    {
        var t = Node("text", parent);
        var tx = t.gameObject.AddComponent<TMPro.TextMeshProUGUI>();
        if (font != null) tx.font = font;
        tx.fontSize = size;
        tx.enableWordWrapping = false;
        tx.overflowMode = TMPro.TextOverflowModes.Ellipsis;
        tx.alignment = align;
        tx.color = c;
        tx.richText = true;
        tx.text = caps ? s.ToUpperInvariant() : s;
        tx.characterSpacing = caps ? 6f : 0f;
        tx.raycastTarget = false;
        var le = t.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
        le.minHeight = le.preferredHeight = Mathf.Ceil(size * 1.45f);
        return tx;
    }

    static RectTransform Stack(Transform parent, bool vertical, float spacing, RectOffset pad = null)
    {
        var t = Node(vertical ? "col" : "row", parent);
        UnityEngine.UI.HorizontalOrVerticalLayoutGroup g = vertical ? t.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>()
                                                                    : t.gameObject.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
        g.spacing = spacing;
        g.padding = pad ?? new RectOffset(0, 0, 0, 0);
        g.childControlWidth = g.childControlHeight = true;
        g.childForceExpandWidth = vertical;
        g.childForceExpandHeight = false;
        g.childAlignment = vertical ? TextAnchor.UpperLeft : TextAnchor.MiddleLeft;
        return t;
    }

    static void Size(Transform t, float w = -1, float h = -1, float flexW = -1)
    {
        var le = t.GetComponent<UnityEngine.UI.LayoutElement>() ?? t.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
        if (w >= 0) le.minWidth = le.preferredWidth = w;
        if (h >= 0) le.minHeight = le.preferredHeight = h;
        if (flexW >= 0) le.flexibleWidth = flexW;
    }

    static RectTransform Chip(Transform parent, string label, bool on, Action click, string[] swatch = null, bool dim = false, float size = 14f)
    {
        var t = Node("chip", parent);
        var img = Fill(t, on ? ChipOn : ChipBg);
        var b = t.gameObject.AddComponent<UnityEngine.UI.Button>();
        b.targetGraphic = img;
        if (click != null) b.onClick.AddListener(() => click());
        var h = t.gameObject.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
        h.padding = new RectOffset(swatch != null ? 8 : 12, 12, 3, 5);
        h.spacing = 7;
        h.childControlWidth = h.childControlHeight = true;
        h.childForceExpandWidth = h.childForceExpandHeight = false;
        h.childAlignment = TextAnchor.MiddleCenter;
        Size(t, h: 30);
        t.GetComponent<UnityEngine.UI.LayoutElement>().minWidth = label.Length * size * 0.6f + 26 + (swatch?.Length ?? 0) * 21;
        foreach (var hex in swatch ?? new string[0])
        {
            var sw = Node("swatch", t);
            Fill(sw, ColorUtility.TryParseHtmlString("#" + hex, out var c) ? c : Color.grey).raycastTarget = false;
            Size(sw, 14, 14);
        }
        Text(t, label, size, on ? new Color(0.97f, 0.95f, 0.85f) : Muted, align: TMPro.TextAlignmentOptions.Center);
        var bar = Node("bar", t);
        var ble = bar.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
        ble.ignoreLayout = true;
        bar.anchorMin = new Vector2(0, 0); bar.anchorMax = new Vector2(1, 0); bar.pivot = new Vector2(0.5f, 0);
        bar.sizeDelta = new Vector2(0, 2); bar.anchoredPosition = Vector2.zero;
        Fill(bar, on ? Accent : new Color(0.18f, 0.18f, 0.17f)).raycastTarget = false;
        if (dim) t.gameObject.AddComponent<CanvasGroup>().alpha = 0.45f;
        return t;
    }

    static void Flow(Transform parent, float width, IEnumerable<(string label, bool on, Action click, string[] swatch, bool dim)> chips)
    {
        var col = Stack(parent, true, 5);
        RectTransform row = null;
        float used = 0;
        foreach (var (label, on, click, swatch, dim) in chips)
        {
            var w = label.Length * 8.2f + 26 + (swatch?.Length ?? 0) * 21;
            if (row == null || used + w > width) { row = Stack(col, false, 5); used = 0; }
            Chip(row, label, on, click, swatch, dim);
            used += w + 5;
        }
    }

    static void Palette(Transform parent, float width, IEnumerable<(string hex, bool on, Action click, bool dim, string tpl)> swatches)
    {
        var col = Stack(parent, true, 4);
        RectTransform row = null;
        float used = 0;
        foreach (var (hex, on, click, dim, tpl) in swatches)
        {
            if (row == null || used + 30 > width) { row = Stack(col, false, 4); used = 0; }
            used += 30 + 4;
            var t = Node("swatch", row);
            Size(t, 30, 30);
            var ring = Fill(t, on ? Accent : new Color(0.16f, 0.16f, 0.15f));
            var b = t.gameObject.AddComponent<UnityEngine.UI.Button>();
            b.targetGraphic = ring;
            if (click != null) b.onClick.AddListener(() => click());
            if (tpl != null) Menu(t, () => Sample(tpl));
            var face = Node("face", t);
            face.anchorMin = Vector2.zero; face.anchorMax = Vector2.one;
            face.sizeDelta = on ? new Vector2(-6, -6) : new Vector2(-2, -2);
            Fill(face, ColorUtility.TryParseHtmlString("#" + hex, out var c) ? c : Color.grey).raycastTarget = false;
            if (dim) t.gameObject.AddComponent<CanvasGroup>().alpha = 0.3f;
        }
    }

    static UnityEngine.UI.Image[] Frame(RectTransform r, Color c, float w)
    {
        var edges = new List<UnityEngine.UI.Image>();
        foreach (var (min, max, size) in new[] { (new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, w)), (new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, w)),
                                                 (new Vector2(0, 0), new Vector2(0, 1), new Vector2(w, 0)), (new Vector2(1, 0), new Vector2(1, 1), new Vector2(w, 0)) })
        {
            var e = Node("edge", r);
            e.anchorMin = min; e.anchorMax = max;
            e.pivot = new Vector2(min.x == max.x ? min.x : 0.5f, min.y == max.y ? min.y : 0.5f);
            e.sizeDelta = size;
            e.anchoredPosition = Vector2.zero;
            var img = Fill(e, c);
            img.raycastTarget = false;
            edges.Add(img);
        }
        return edges.ToArray();
    }

    static float lastClick;
    static int lastIndex = -1;

    static void PlateClick(int idx)
    {
        var now = UnityEngine.Time.unscaledTime;
        if (idx == lastIndex && now - lastClick < 0.4f && idx < Plate.Count)
        {
            Plate.RemoveAt(idx);
            selected = Plate.Count - 1;
            lastIndex = -1;
        }
        else
        {
            selected = idx;
            lastIndex = idx;
            lastClick = now;
        }
        Refresh();
    }

    static RectTransform Column(float w, float flex)
    {
        var c = Stack(root, true, 10, new RectOffset(14, 14, 10, 10));
        Fill(c, PanelBg);
        Size(c, w, flexW: flex);
        return c;
    }

    static void Clear(Transform t)
    {
        for (int i = t.childCount - 1; i >= 0; i--)
        {
            var c = t.GetChild(i).gameObject;
            c.SetActive(false);
            UnityEngine.Object.Destroy(c);
        }
    }

    static void Refresh()
    {
        var list = List();
        if (list == null || root == null) return;
        Clear(root);
        var words = search.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        var searching = words.Length > 0;

        foreach (var sch in Schemes()) Products[sch._id] = sch.endProduct.ToString();
        list.FilterBy(Match);
        var all = Schemes().Select(s => s._id).Where(Rows.ContainsKey).ToList();
        var loaded = Loaded();
        Problems(out var offPlate, out var clashing);
        var fits = offPlate.Count == 0 && clashing.Count == 0;
        partViews.Clear();
        bedRect = null;
        hovered = -1;
        var left = Column(300, 0f);
        Chip(left, "Equipment", false, () =>
        {
            var p = panel;
            if (p == null || root == null || PrinterMenuView.On) return;
            root.gameObject.SetActive(false);
            Detach(p);
            root = null;
            PrinterMenuView.Attach(p, font);
            PrinterMenu.OpenEquipment();
        });
        if (Level() < 4) recycling = false;
        if (Level() >= 4)
        {
            var tabs = new List<(string, bool, Action, string[], bool)>
            {
                ("Print", !recycling, () => { recycling = false; Refresh(); }, null, false),
                ("Recycle", recycling, () => { recycling = true; Refresh(); }, null, false)
            };
            Flow(left, 272, tabs);
        }
        if (recycling) { Recycle(left); return; }
        Text(left, searching ? $"Matching \"{search.Trim()}\"" : "Add to plate", 13, Muted, caps: !searching);
        var gs = Order.Where(g => all.Any(id => Rows[id].group == g)).ToList();
        gs.Add(BuildsGroup);
        if (!gs.Contains(group)) group = gs.FirstOrDefault();
        if (!searching) Flow(left, 272, gs.Select(g => (g, g == group, (Action)(() => { group = g; Refresh(); }), (string[])null, false)));
        bool Matches(string id) => words.All(w => (Rows[id].group + " " + Rows[id].part + " " + Rows[id].colour).IndexOf(w, StringComparison.InvariantCultureIgnoreCase) >= 0);
        if (!searching && group == BuildsGroup) BuildRows(left);
        var parts = all.Where(id => searching ? Matches(id) : Rows[id].group == group).GroupBy(id => Rows[id].group + "\t" + Rows[id].part).ToList();
        if (searching && parts.Count == 0) Text(left, "No matches", 13, Dim);
        var listCol = Stack(left, true, 4);
        foreach (var p in parts)
        {
            var first = p.First();
            var row = Node("part", listCol);
            var img = Fill(row, ChipBg);
            var b = row.gameObject.AddComponent<UnityEngine.UI.Button>();
            b.targetGraphic = img;
            var pick = first;
            b.onClick.AddListener(() => Add(pick));
            Menu(row, () => Sample(ProductOf(pick)));
            var h = row.gameObject.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            h.padding = new RectOffset(10, 10, 4, 4);
            h.spacing = 10;
            h.childControlWidth = h.childControlHeight = true;
            h.childForceExpandWidth = h.childForceExpandHeight = false;
            h.childAlignment = TextAnchor.MiddleLeft;
            Size(row, h: 42);
            var names = Stack(row, true, 0);
            Size(names, flexW: 1);
            Text(names, searching && Rows[first].group != "Suppressors" && Rows[first].group != "Benchy" && Rows[first].group != "Accessories" ? Rows[first].group + " " + Rows[first].part.ToLowerInvariant() : Rows[first].part, 16, Ink);
            var g = Plugin.Grams.TryGetValue(first, out var gr) ? gr : 0;
            var variants = p.Count();
            Text(names, $"{g} g · {Time(Seconds(first))}" + (variants > 1 ? $" · {variants} looks" : ""), 12, Muted);
            var plus = Node("plus", row);
            Fill(plus, new Color(0.13f, 0.13f, 0.11f)).raycastTarget = false;
            Size(plus, 30, 30);
            var pt = Text(plus, "+", 20, Accent, align: TMPro.TextAlignmentOptions.Center);
            ((RectTransform)pt.transform).anchorMin = Vector2.zero; ((RectTransform)pt.transform).anchorMax = Vector2.one; ((RectTransform)pt.transform).sizeDelta = Vector2.zero;
        }

        var mid = Column(290, 0);
        Done(mid);
        var head = Stack(mid, false, 6);
        var ht = Text(head, "Build plate", 13, Muted, caps: true);
        Size(ht.transform, flexW: 1);
        if (Plate.Count > 1) Chip(head, "Arrange", false, Arrange);
        if (Plate.Count > 0) Chip(head, "Clear", false, () => { Plate.Clear(); selected = -1; Refresh(); });
        var bedT = Node("bed", mid);
        Size(bedT, 262, 262);
        Fill(bedT, new Color(0.30f, 0.25f, 0.16f));
        bedT.gameObject.AddComponent<UnityEngine.UI.RectMask2D>();
        bedT.gameObject.AddComponent<PlateKeys>();
        bedRect = bedT;
        for (var i = 1; i < 8; i++)
            foreach (var vertical in new[] { true, false })
            {
                var l = Node("grid", bedT);
                l.anchorMin = vertical ? new Vector2(i / 8f, 0) : new Vector2(0, i / 8f);
                l.anchorMax = vertical ? new Vector2(i / 8f, 1) : new Vector2(1, i / 8f);
                l.sizeDelta = vertical ? new Vector2(1, 0) : new Vector2(0, 1);
                Fill(l, new Color(0.37f, 0.31f, 0.21f)).raycastTarget = false;
            }
        var k = 262f / Bed;
        for (var i = 0; i < Plate.Count; i++)
        {
            var it = Plate[i];
            var r = Node("part", bedT);
            r.anchorMin = r.anchorMax = new Vector2(0, 1);
            r.pivot = new Vector2(0.5f, 0.5f);
            r.anchoredPosition = new Vector2(it.at.x * k, -it.at.y * k);
            r.localEulerAngles = new Vector3(0, 0, -it.angle);
            r.sizeDelta = new Vector2(Mathf.Max(10, it.size.x * k), Mathf.Max(10, it.size.y * k));
            var hex = it.spools.Length > 0 && Spools.TryGetValue(it.spools[0], out var sp) ? sp.hex : "8b8e91";
            ColorUtility.TryParseHtmlString("#" + hex, out var col);
            var img = Fill(r, col);
            var b = r.gameObject.AddComponent<UnityEngine.UI.Button>();
            b.targetGraphic = img;
            var idx = i;
            var made = it.recipe;
            b.onClick.AddListener(() => PlateClick(idx));
            Menu(r, () => Sample(ProductOf(made)));
            r.gameObject.AddComponent<PlateDrag>().Index = i;
            var still = r.gameObject.AddComponent<UnityEngine.UI.ScrollRect>();
            still.content = Node("still", r);
            still.horizontal = still.vertical = still.inertia = false;
            still.scrollSensitivity = 0f;
            float pw = it.size.x * k, ph = it.size.y * k;
            var upright = ph > pw;
            if (upright ? ph > 40 && pw > 14 : pw > 40 && ph > 14)
            {
                var band = Node("label", r);
                if (upright)
                {
                    band.anchorMin = new Vector2(0, 0); band.anchorMax = new Vector2(0, 1); band.pivot = new Vector2(0, 0.5f);
                    band.sizeDelta = new Vector2(16, -4); band.anchoredPosition = new Vector2(2, 0);
                }
                else
                {
                    band.anchorMin = new Vector2(0, 1); band.anchorMax = new Vector2(1, 1); band.pivot = new Vector2(0.5f, 1);
                    band.sizeDelta = new Vector2(-4, 16); band.anchoredPosition = new Vector2(0, -2);
                }
                Fill(band, new Color(0, 0, 0, 0.6f)).raycastTarget = false;
                var lt = Text(band, Rows.TryGetValue(it.recipe, out var rw) ? rw.part : "", 11, Ink);
                var lr = (RectTransform)lt.transform;
                if (upright)
                {
                    lr.anchorMin = lr.anchorMax = new Vector2(0.5f, 0.5f);
                    lr.sizeDelta = new Vector2(ph - 10, 16);
                    lr.localEulerAngles = new Vector3(0, 0, 90);
                }
                else
                {
                    lr.anchorMin = Vector2.zero; lr.anchorMax = Vector2.one; lr.sizeDelta = new Vector2(-6, 0);
                }
            }
            var bad = offPlate.Contains(i) || clashing.Contains(i);
            partViews.Add((r, Frame(r, bad ? Bad : i == selected ? Accent : new Color(0, 0, 0, 0.55f), i == selected || bad ? 3f : 1f)));
        }
        if (Plate.Count == 0)
        {
            var e = Text(bedT, "Add parts", 15, new Color(0.62f, 0.55f, 0.40f), align: TMPro.TextAlignmentOptions.Center);
            var er = (RectTransform)e.transform;
            er.anchorMin = Vector2.zero; er.anchorMax = Vector2.one; er.sizeDelta = Vector2.zero;
        }
        else Text(mid, "Drag · Wheel/R to rotate", 11, Dim);
        var used = Plate.Sum(p => p.size.x * p.size.y) / (Bed * Bed);
        var fill = fits ? Mathf.Clamp01(used * 1.6f) : 1f;
        var fr = Stack(mid, false, 6);
        var fl = Text(fr, "Plate", 12, Muted, caps: true);
        Size(fl.transform, flexW: 1);
        Text(fr, fits ? $"{Mathf.RoundToInt(fill * 100)}% used" : offPlate.Count > 0 ? "part outside plate" : "parts overlap", 12, fits ? Muted : Bad);
        var bar = Node("bar", mid);
        Size(bar, h: 6);
        Fill(bar, new Color(0.11f, 0.11f, 0.11f));
        var barFill = Node("fill", bar);
        barFill.anchorMin = Vector2.zero; barFill.anchorMax = new Vector2(fill, 1); barFill.sizeDelta = Vector2.zero;
        Fill(barFill, fits ? Accent : Bad);
        if (Waiting.Count > 0)
        {
            var wr = Stack(mid, false, 6);
            var wt = Text(wr, $"Next plates: {Waiting.Count} part{(Waiting.Count == 1 ? "" : "s")} waiting · {Waiting.Sum(p => Plugin.Grams.TryGetValue(p.recipe, out var g) ? g : 0)} g", 12, Muted);
            Size(wt.transform, flexW: 1);
            Chip(wr, "Drop", false, () => { Waiting.Clear(); Refresh(); }, size: 12);
        }

        var right = Column(300, 0f);
        if (selected >= Plate.Count) selected = Plate.Count - 1;
        if (selected >= 0)
        {
            var it = Plate[selected];
            var row = Rows.TryGetValue(it.recipe, out var rr) ? rr : null;
            var top = Stack(right, false, 6);
            var names = Stack(top, true, 0);
            Size(names, flexW: 1);
            if (row != null && row.group != "Suppressors" && row.group != "Benchy" && row.group != "Accessories") Text(names, row.group, 12, Muted, caps: true);
            Text(names, row != null ? row.part : Label(it.recipe), 18, Ink);
            Chip(top, "Remove", false, () => { Plate.RemoveAt(selected); selected = Plate.Count - 1; Refresh(); }, size: 13);
            var variants = all.Where(id => row != null && Rows[id].group == row.group && Rows[id].part == row.part).ToList();
            if (variants.Count > 1)
            {
                Text(right, "Color", 12, Muted, caps: true);
                Flow(right, 272, variants.Select(v => (Rows[v].colour, v == it.recipe, (Action)(() =>
                {
                    it.recipe = v;
                    it.spools = Natural(v);
                    it.size = PrintView.Footprint(v);
                    ColoursSet(it);
                    Refresh();
                }), Rows[v].hex, false)));
            }
            var groups = GroupsOf(it.recipe);
            if (Paintable.TryGetValue(it.recipe, out var regions))
            {
                var any = Spools.Keys.Where(k => Spools[k].name.IndexOf("TPU", StringComparison.OrdinalIgnoreCase) < 0).ToArray();
                groups = regions == 2 ? new[] { any, any } : new[] { any };
                if (Custom(it)) Text(right, "Custom colors", 12, Accent);
            }
            for (var gi = 0; gi < groups.Length; gi++)
            {
                var gix = gi;
                var chosen = it.spools[gix];
                var hr = Stack(right, false, 8);
                var hl = Text(hr, groups.Length > 1 ? (gi == 0 ? "Body" : "Grip panels") : "Filament", 12, Muted, caps: true);
                Size(hl.transform, w: groups.Length > 1 ? 110 : 90);
                var hn = Text(hr, Spools.TryGetValue(chosen, out var cs) ? cs.name + (loaded.Contains(chosen) ? "" : " · not loaded") : "", 14,
                              loaded.Contains(chosen) ? Ink : Bad);
                Size(hn.transform, flexW: 1);
                Palette(right, 272, groups[gi].Where(Spools.ContainsKey).Select(s => (Spools[s].hex, chosen == s, (Action)(() => { it.spools[gix] = s; ColoursSet(it); Refresh(); }), !loaded.Contains(s), s)));
            }
            var grp = GroupOf(it.recipe);
            var lead = Leader(grp);
            if (Plate.Count(p => GroupOf(p.recipe) == grp) > 1)
            {
                if (lead == it) Text(right, $"Shared colors · {GroupNoun(grp, true)}", 12, Muted);
                else if (!it.own) Text(right, $"Matched to first {GroupNoun(grp, false)}", 12, Muted);
                else
                {
                    var own = Stack(right, false, 6);
                    var ot = Text(own, "Own colors", 12, Accent);
                    Size(ot.transform, flexW: 1);
                    Chip(own, "Match first part", false, () => { it.own = false; Follow(it, lead); Refresh(); }, size: 12);
                }
            }
            var turn = Stack(right, false, 6, new RectOffset(0, 0, 6, 0));
            var tv = Keep(Text(turn, $"Turned {Mathf.RoundToInt(it.angle)} deg", 13, Muted));
            Size(tv.transform, flexW: 1);
            var sel = selected;
            Chip(turn, "-15", false, () => Turn(sel, -15f), size: 12);
            Chip(turn, "+15", false, () => Turn(sel, 15f), size: 12);
            Chip(turn, "+90", false, () => Turn(sel, 90f), size: 12);
        }
        else Text(right, "Select part for colors", 13, Dim);

        var job = Stack(mid, true, 6, new RectOffset(0, 0, 8, 0));
        Text(job, "This job", 12, Muted, caps: true);
        var need = Need();
        var have = LoadedGrams();
        foreach (var kv in need)
        {
            var r = Stack(job, false, 8);
            var sw = Node("swatch", r);
            Fill(sw, ColorUtility.TryParseHtmlString("#" + Spools[kv.Key].hex, out var c) ? c : Color.grey);
            Size(sw, 14, 14);
            var spool = kv.Key;
            Menu(sw, () => Sample(spool));
            var ok = have.TryGetValue(kv.Key, out var g) && g >= kv.Value;
            var nt = Text(r, $"{Spools[kv.Key].name} · {kv.Value:0} g", 14, Ink);
            Size(nt.transform, flexW: 1);
            Keep(Text(r, ok ? "loaded" : g > 0 ? $"only {g:0} g" : "not loaded", 13, ok ? Good : Bad));
        }
        foreach (var d in Plate.Select(p => Rows.TryGetValue(p.recipe, out var rw) ? rw : null).Where(rw => rw != null && !string.IsNullOrEmpty(rw.design)).GroupBy(rw => rw.design))
        {
            var r = Stack(job, false, 8, new RectOffset(4, 6, 3, 3));
            Fill(r, ChipBg);
            var design = d.Key;
            Menu(r, () => Stick(design) ?? Sample(design));
            var icon = Node("icon", r);
            Size(icon, 30, 30);
            var ii = Fill(icon, new Color(0.04f, 0.04f, 0.04f));
            var stick = Stick(d.Key);
            if (stick != null) Icon(ii, stick);
            else
            {
                var u = Text(icon, "USB", 9, Dim, align: TMPro.TextAlignmentOptions.Center);
                var ur = (RectTransform)u.transform;
                ur.anchorMin = Vector2.zero; ur.anchorMax = Vector2.one; ur.sizeDelta = Vector2.zero;
            }
            var nt = Text(r, d.First().designName.Replace(" design files", " files"), 14, Ink);
            Size(nt.transform, flexW: 1);
            Keep(Text(r, stick != null ? "in stash" : "missing", 13, stick != null ? Good : Bad));
        }
        var foot = Stack(job, false, 10);
        var times = Stack(foot, true, 0);
        Size(times, flexW: 1);
        Text(times, Plate.Count > 0 ? Time(Plate.Sum(p => Seconds(p.recipe))) : "-", 21, Ink).overflowMode = TMPro.TextOverflowModes.Overflow;
        Text(times, Plate.Count > 0 ? $"{Plate.Count} part{(Plate.Count > 1 ? "s" : "")} · {need.Values.Sum():0} g" : "empty plate", 12, Muted);
        var running = Running();
        var room = running == null || PrinterData.WaitingNow < PrinterData.WaitingMax;
        if (running != null) Status(job, running);
        var ready = Plate.Count > 0 && fits && PrinterMenu.PlateLimit(need.Keys) == null && need.All(kv => have.TryGetValue(kv.Key, out var g) && g >= kv.Value)
                    && Plate.All(p => HasDesign(p.recipe, null, out _)) && room;
        if (sending || PrinterData.Busy) { Button(foot, "Sending", false, () => { }); return; }
        Button(foot, running == null ? "Print" : "Queue", ready, room ? Print : (Action)(() => NotificationManager.DisplayWarningNotification("Queue full")));
    }

    static void Status(Transform parent, PrinterData.Job running)
    {
        var what = running.Kind == "Recycle" ? "Recycling" : running.Plates > 1 ? $"Plate {running.Plate + 1} of {running.Plates}" : "Printing";
        Text(parent, PrinterData.Paused ? "Paused" : $"{what} · {Time(running.Left)} left", 13, Accent);
        Text(parent, $"{PrinterData.WaitingNow} of {PrinterData.WaitingMax} jobs wait", 12, Muted);
    }

    static void Button(Transform parent, string label, bool ready, Action click)
    {
        var go = Node("print", parent);
        var gimg = Fill(go, ready ? new Color(0.77f, 0.76f, 0.70f) : new Color(0.12f, 0.12f, 0.12f));
        var gb = go.gameObject.AddComponent<UnityEngine.UI.Button>();
        gb.targetGraphic = gimg;
        gb.onClick.AddListener(() => click());
        Size(go, 120, 46);
        var ptx = Text(go, label, 19, ready ? new Color(0.06f, 0.06f, 0.06f) : Dim, caps: true, align: TMPro.TextAlignmentOptions.Center);
        var pr = (RectTransform)ptx.transform;
        pr.anchorMin = Vector2.zero; pr.anchorMax = Vector2.one; pr.sizeDelta = Vector2.zero;
    }

    static RectTransform ItemRow(Transform parent, Item it, string sub, string mark, Action click)
    {
        var row = Node("item", parent);
        var img = Fill(row, ChipBg);
        var b = row.gameObject.AddComponent<UnityEngine.UI.Button>();
        b.targetGraphic = img;
        b.onClick.AddListener(() => click());
        Menu(row, () => it);
        var h = row.gameObject.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
        h.padding = new RectOffset(6, 10, 4, 4);
        h.spacing = 10;
        h.childControlWidth = h.childControlHeight = true;
        h.childForceExpandWidth = h.childForceExpandHeight = false;
        h.childAlignment = TextAnchor.MiddleLeft;
        Size(row, h: 46);
        var icon = Node("icon", row);
        Size(icon, 62, 38);
        var ii = Fill(icon, new Color(0.04f, 0.04f, 0.04f));
        ii.raycastTarget = false;
        Icon(ii, it);
        var names = Stack(row, true, 0);
        Size(names, flexW: 1);
        Text(names, it.LocalizedShortName(), 15, Ink);
        Text(names, sub, 12, Muted);
        var m = Node("mark", row);
        Fill(m, new Color(0.13f, 0.13f, 0.11f)).raycastTarget = false;
        Size(m, 30, 30);
        var mt = Text(m, mark, 18, Accent, align: TMPro.TextAlignmentOptions.Center);
        ((RectTransform)mt.transform).anchorMin = Vector2.zero; ((RectTransform)mt.transform).anchorMax = Vector2.one; ((RectTransform)mt.transform).sizeDelta = Vector2.zero;
        return row;
    }

    static void Recycle(RectTransform left)
    {
        Hopper.RemoveAll(id => Find(id) == null);
        Text(left, "Printed parts in the stash", 13, Muted, caps: true);
        var kinds = Recyclable().Where(i => !Hopper.Contains(i.Id.ToString())).GroupBy(i => i.TemplateId.ToString()).ToList();
        if (kinds.Count == 0) Text(left, "No loose prints", 13, Dim);
        var listCol = Stack(left, true, 4);
        foreach (var g in kinds.Take(12))
        {
            var it = g.First();
            var id = it.Id.ToString();
            ItemRow(listCol, it, $"{Printed[g.Key]} g printed" + (g.Count() > 1 ? $" · {g.Count()} in the stash" : ""), "+",
                    () => { if (!Hopper.Contains(id)) Hopper.Add(id); Refresh(); });
        }
        if (kinds.Count > 12) Text(left, $"+{kinds.Count - 12} more", 12, Dim);

        var mid = Column(290, 0);
        Done(mid);
        Text(mid, "Hopper", 13, Muted, caps: true);
        if (Hopper.Count == 0) Text(mid, "Select prints", 13, Dim);
        var hop = Stack(mid, true, 4);
        foreach (var id in Hopper.ToList())
        {
            var it = Find(id);
            if (it == null) continue;
            ItemRow(hop, it, $"{(Printed.TryGetValue(it.TemplateId.ToString(), out var g) ? g : 0)} g", "×", () => { Hopper.Remove(id); Refresh(); });
        }
        var grams = HopperGrams();
        var back = Mathf.Floor(grams * Yield);
        var job = Stack(mid, true, 6, new RectOffset(0, 0, 8, 0));
        Text(job, "This job", 12, Muted, caps: true);
        if (Hopper.Count > 0)
        {
            Text(job, $"{Hopper.Count} part{(Hopper.Count > 1 ? "s" : "")}, printed from {grams:0} g", 14, Ink);
            var r = Stack(job, false, 8);
            var sw = Node("swatch", r);
            Fill(sw, new Color(0.17f, 0.17f, 0.18f));
            Size(sw, 14, 14);
            Text(r, $"{back:0} g of recycled filament", 14, Good);
        }
        var running = Running();
        if (running != null) Status(job, running);
        var foot = Stack(job, false, 10);
        var times = Stack(foot, true, 0);
        Size(times, flexW: 1);
        Text(times, Hopper.Count > 0 ? Time(300f + back * 5f) : "-", 21, Ink).overflowMode = TMPro.TextOverflowModes.Overflow;
        Text(times, Hopper.Count > 0 ? "shred, melt, wind" : "empty hopper", 12, Muted);
        var room = running == null || PrinterData.WaitingNow < PrinterData.WaitingMax;
        if (sending || PrinterData.Busy) { Button(foot, "Sending", false, () => { }); return; }
        Button(foot, running == null ? "Shred" : "Queue", Hopper.Count > 0 && room,
               room ? Shred : (Action)(() => NotificationManager.DisplayWarningNotification("Queue full")));

        var right = Column(300, 0f);
        Text(right, "Recycled filament", 13, Muted, caps: true);
        var head = Stack(right, false, 10);
        var spool = Node("spool", head);
        Size(spool, 34, 34);
        Fill(spool, new Color(0.17f, 0.17f, 0.18f));
        Menu(spool, () => Sample(Spools.Keys.FirstOrDefault(k => Spools[k].name.StartsWith("recycled"))));
        Text(head, "Black filament substitute", 15, Ink);
        foreach (var line in new[] { $"~{Mathf.RoundToInt(Yield * 100)}% recovered", "1 kg per spool",
                                     "Loose parts only", "Shared print queue" })
            Text(right, line, 13, Muted);
    }

    static void SetGrams(Item i, float g)
    {
        var r = i?.GetItemComponent<ResourceComponent>();
        if (r != null) r.Value = Mathf.Clamp(g, 0f, Full);
    }

    static void Unslot(Item item, int slot)
    {
        var behaviour = Plugin.Data()?.Template.AreaBehaviour;
        try
        {
            if (behaviour is AirFilteringUnitBehaviour afu) afu.OnItemResourceEndedHandler(item, slot);
            else if (behaviour is EFT.Hideout.BaseItemSlotsAreaBehaviour b)
            {
                var items = b.UsingItems.ToArray();
                if (slot < items.Length) items[slot] = null;
                b.SetItems(items);
            }
        }
        catch (Exception e) { Plugin.Log.LogWarning("printer: slot " + slot + ": " + e.Message); }
    }

    static void Icon(UnityEngine.UI.Image img, Item item)
    {
        try
        {
            var icon = EFT.UI.DragAndDrop.ItemViewFactory.LoadItemIcon(item, 1, false);
            void Set() { if (img != null && icon.Sprite != null) { img.sprite = icon.Sprite; img.color = Color.white; img.preserveAspect = true; } }
            Set();
            icon.Changed.Subscribe(Set);
        }
        catch (Exception e) { Plugin.Log.LogWarning("design icon: " + e.Message); }
    }
}

static class PrinterMenu
{
    public enum Shape { Rect, Frame, Dash, Text, Icon, Item, Trader }
    public sealed class Box
    {
        public Shape Shape;
        public float X, Y, W, H, Size, Angle, Alpha = 1f;
        public uint Color;
        public int Align;
        public string Text;
        public List<PrinterData.Node> Nodes;
    }
    public sealed class Zone
    {
        public int Layer;
        public float X, Y, W, H, Angle;
        public string Id, Tip, Item;
        public Action Click, Right, Twice;
        public Action<int> Wheel;
        public Func<float, float, Action<float, float>> Grab;
        public bool Contains(float x, float y)
        {
            if (Angle != 0f)
            {
                float cx = X + W / 2f, cy = Y + H / 2f, a = Angle * MathF.PI / 180f, dx = x - cx, dy = y - cy;
                (x, y) = (cx + dx * MathF.Cos(a) + dy * MathF.Sin(a), cy - dx * MathF.Sin(a) + dy * MathF.Cos(a));
            }
            return x >= X && y >= Y && x < X + W && y < Y + H;
        }
    }
    public sealed class Layer { public float X, Y, W, H; public readonly List<Box> Boxes = new List<Box>(); }
    public sealed class Scrap { public string Template, Name; public float Grams; public List<string> Ids = new List<string>(); }

    public const float Width = 898f;
    const int Base = 0, List = 1, Queue = 2, Side = 3, Top = 4;
    public static float Height = 640f;

    public const float Margin = 24f;
    const float Tall = 640f, HeadFoot = 130f, Around = 90f, Beside = 50f;

    public static (float scale, float tall, float width, float content) Fit(float wide, float high, float spoolPanel = 0f)
    {
        var content = Math.Max(560f, high - 2f * Margin - HeadFoot);
        var scale = Math.Clamp(Math.Min((content - Around) / Tall, (wide * 0.8f - Beside) / Width), 0.75f, 2f);
        var room = content - Around - Math.Clamp(spoolPanel, 0f, content * 0.35f);
        var fit = spoolPanel > 0f ? Math.Min(scale, room / Tall) : scale;
        return (fit, (float)Math.Floor(room / fit), Width * scale + Beside, content);
    }
    public static readonly Layer[] Layers = { new Layer(), new Layer(), new Layer(), new Layer(), new Layer() };
    public static readonly List<Zone> Zones = new List<Zone>();
    public static Func<string, float, float> Measure = (s, size) => s.Length * size * 0.52f;
    public static Func<DateTime> Now = () => DateTime.Now;
    public static Func<List<Scrap>> Scraps = () => new List<Scrap>();
    public static Func<float> Clock = () => 0f;

    const uint Ink = 0xE8E6D6, Second = 0xA3A195, Dim = 0x77776F, Bad = 0xE08A5C, Good = 0xA6C76B, Accent = 0xD9C98A, On = 0xB8C0CC, OnInk = 0x111416, Heading = 0x222425,
               Edge = 0x454A4A, Panel = 0x101213, RowBg = 0x17191A, HoverBg = 0x202324, Cell = 0x0C0D0D, Line = 0x2A2D2E, Face = 0x1D2021, FaceEdge = 0x7C8181;

    public static string Page = "print", Filter = "All", Query = "", Uses, Bar, Open, Pop, Hover, Hot, Pressed;
    public static bool ByHand, ShowLocked;
    public static int Mark;
    static float popX, popY, scroll, queueScroll, sideScroll, listTall, queueTall, sideTall;
    static readonly Dictionary<string, int> counts = new Dictionary<string, int>(), hopper = new Dictionary<string, int>();
    static string said;
    static int quiet = -1;
    static readonly string[] Filters = { "All", "Guns", "Suppressors", "Parts", "Accessories", "My builds" };
    static readonly int[] Counts = { 1, 2, 3, 5, 10 };

    public static void Reset()
    {
        (Page, Query, Uses, Bar, Open, Pop, Hover, Hot, Pressed, said) = ("print", "", null, null, null, null, null, null, null, null);
        (ByHand, ShowLocked, Mark, scroll, queueScroll, sideScroll) = (false, false, 0, 0f, 0f, 0f);
        (sent, known, flash, ran) = (null, null, null, null);
        savedScroll = 0; bedChoice = 0;
        counts.Clear(); hopper.Clear(); mover = null; down = null; (Mixing, mixBody, mixGrip) = (null, null, null);
    }

    static int at;
    static float cutTop, cutBottom;
    static Box Add(Box b) { if (b.Y + b.H >= cutTop && b.Y <= cutBottom) Layers[at].Boxes.Add(b); return b; }
    static void Rect(float x, float y, float w, float h, uint c, float alpha = 1f) => Add(new Box { Shape = Shape.Rect, X = x, Y = y, W = w, H = h, Color = c, Alpha = alpha });
    static void Frame(float x, float y, float w, float h, uint c, float thick = 1f, float alpha = 1f) => Add(new Box { Shape = Shape.Frame, X = x, Y = y, W = w, H = h, Color = c, Size = thick, Alpha = alpha });
    static void Text(float x, float y, float w, float h, string s, float size, uint c, int align = 0, float alpha = 1f) =>
        Add(new Box { Shape = Shape.Text, X = x, Y = y, W = w, H = h, Text = s ?? "", Size = size, Color = c, Align = align, Alpha = alpha });
    static void Icon(string name, float x, float y, uint c = Second, float size = 13f, float alpha = 1f) => Add(new Box { Shape = Shape.Icon, X = x, Y = y, W = size, H = size, Text = name, Color = c, Alpha = alpha });
    static void Item(float x, float y, float w, float h, string tpl, List<PrinterData.Node> nodes = null, float alpha = 1f, float angle = 0f)
    {
        if (tpl != null || nodes is { Count: > 0 }) Add(new Box { Shape = Shape.Item, X = x, Y = y, W = w, H = h, Text = tpl, Nodes = nodes is { Count: > 0 } ? nodes : null, Alpha = alpha, Angle = angle });
    }
    static void Picture(float x, float y, float w, float h, string tpl, List<PrinterData.Node> nodes = null, float alpha = 1f) { Rect(x, y, w, h, Cell); Item(x + 3, y + 2, w - 6, h - 4, tpl, nodes, alpha); }
    static void Face_(float x, float y, float w, float h, PrinterData.Offer o) { Rect(x, y, w, h, Cell); Add(new Box { Shape = Shape.Trader, X = x, Y = y, W = w, H = h, Text = o.TraderId }); }
    static float Wide(string s, float size) => Measure(s, size) + 1f;

    static Zone Hit(float x, float y, float w, float h, string id, string tip = null, Action click = null)
    {
        var z = new Zone { Layer = at, X = x, Y = y, W = w, H = h, Id = id, Tip = tip, Click = click };
        if (y + h >= cutTop && y <= cutBottom) Zones.Add(z);
        return z;
    }

    static Action Order(string id, Action what) => () => { if (PrinterData.Busy) return; Pressed = id; what(); };
    static float Lit(string id) => PrinterData.Busy && Pressed == id ? 0.45f : 1f;

    static Zone Button(float x, float y, float w, float h, string id, string label, bool on, Action click, string tip = null, float size = 15f, string icon = null)
    {
        var a = on ? Lit(id) : 0.4f;
        Rect(x, y, w, h, on && Hot == id ? HoverBg : Face, a);
        Frame(x, y, w, h, on ? FaceEdge : Edge, 1f, a);
        var wide = Wide(label, size) + (icon != null ? 17f : 0f);
        var left = x + (w - wide) / 2f;
        if (icon != null) { Icon(icon, left, y + (h - 13f) / 2f, Ink, 13f, a); left += 17f; }
        Text(left, y, wide + 2f, h, label, size, Ink, 0, a);
        return Hit(x, y, w, h, id, tip, click);
    }

    sealed class Sent { public string Name, Picture, Colour; public int Count; public List<PrinterData.Node> Nodes; public string[] Hexes; }
    static Sent sent;
    static HashSet<string> known;
    static string flash, ran;
    static float flashAt;
    const float FlashFor = 0.8f;

    static float Shine(string job) => job != null && job == flash ? Math.Clamp(1f - (Clock() - flashAt) / FlashFor, 0f, 1f) * 0.6f : 0f;
    public static bool Moving => sent != null && PrinterData.Busy || flash != null && Clock() - flashAt < FlashFor;

    static void Look()
    {
        if (!PrinterData.Busy) sent = null;
        if (!PrinterData.Ready) return;
        var now = string.Join("|", PrinterData.Jobs.Where(j => j.Printer > 0).Select(j => j.Id));
        var news = known == null ? null : PrinterData.Jobs.LastOrDefault(j => j.Status != "Done" && !known.Contains(j.Id))?.Id ?? (now != ran ? PrinterData.Jobs.FirstOrDefault(j => j.Printer > 0 && !(ran ?? "").Split('|').Contains(j.Id))?.Id : null);
        if (news != null)
        {
            if (known != null && !known.Contains(news)) sent = null;
            (flash, flashAt) = (news, Clock());
        }
        known = new HashSet<string>(PrinterData.Jobs.Select(j => j.Id));
        ran = now;
    }

    static int PlaceOf(PrinterData.Tile t)
    {
        if (ActiveFor(t) != null) return 0;
        int place = 0;
        foreach (var j in PrinterData.Jobs)
        {
            if (j.Status != "Waiting") continue;
            place++;
            if (j.Kind == "Print" && j.Name == t.Name) return place;
        }
        return -1;
    }

    static PrinterData.Job ActiveFor(PrinterData.Tile t) => PrinterData.Jobs.FirstOrDefault(j =>
        j.Printer > 0 && j.Kind == "Print" && j.Name == t.Name);

    static string Percent(PrinterData.Job j) =>
        j.Progress > 0f && j.Progress < 0.01f ? "<1%" : Math.Clamp((int)(j.Progress * 100f), 0, 99) + "%";
    static void OpenPlate(int machine)
    {
        if (machine < 1 || machine > 2 || machine > PrinterData.ActiveMax) return;
        Page = "plate";
        (ByHand, Typing, bedChoice, sideScroll, scroll) = (false, false, machine, 0f, 0f);
        Open = Pop = null;
    }
    static string Countdown(PrinterData.Job job)
    {
        if (PrinterData.Paused) return "Paused";
        int s = (int)Math.Clamp(Math.Ceiling(job.Left), 1d, 2147483646d);
        return s >= 3600 ? $"{s / 3600}:{s / 60 % 60:00}:{s % 60:00} left" : $"{s / 60}:{s % 60:00} left";
    }
    static string Headline(PrinterData.Job job) =>
        PrinterData.Paused ? "PAUSED" : job.Kind == "Recycle" ? "RECYCLING" : job.Kind == "Return" ? "RETURNING" : "PRINTING";
    static string PlateHint(PrinterData.Job job) =>
        job != null && job.Plates > 1 ? $"Plate {job.Plate + 1} of {job.Plates}" : "View plate";
    static string Process(PrinterData.Job job)
    {
        if (PrinterData.Paused) return PrinterData.Powered ? "Waiting to resume" : "Generator off";
        if (job.Kind != "Print" && job.Kind != "Plate") return null;
        var layer = PrintView.LayerFor(job);
        if (layer != null)
        {
            if (layer.StartsWith("Layer ", StringComparison.Ordinal) && job.Plates > 1)
            {
                var both = $"P{job.Plate + 1}/{job.Plates}  L" + layer.Substring(6).Replace(" ", "");
                if (Wide(both, 12f) <= 116f) return both;
            }
            return layer;
        }
        return job.Plates > 1 ? PlateHint(job) : job.ColourName;
    }
    static string Left(float s) => s < 60f ? Math.Max(1, (int)Math.Ceiling(s)) + " s" : Time(s);
    static string Dots() => new string('.', 1 + (int)(Clock() * 3f) % 3);

    static void PlaceFace(PrinterData.Tile tile, float x, float y, float w, float h, int place, float size)
    {
        Rect(x, y, w, h, Cell);
        if (place == 0 && ActiveFor(tile) is { } now)
        {
            Rect(x, y, Math.Max(2f, w * now.Progress), h, Accent, 0.45f);
            Frame(x, y, w, h, Accent);
            Text(x, y, w, h, Percent(now), size, Ink, 1);
            return;
        }
        Frame(x, y, w, h, Accent, 1f, 0.6f);
        var wide = Wide("#" + place, size) + 16f;
        Icon("clock", x + (w - wide) / 2f, y + (h - 12f) / 2f, Accent, 12f);
        Text(x + (w - wide) / 2f + 16f, y, wide - 14f, h, "#" + place, size, Ink);
    }

    static void PrintButton(float x, float y, float w, float h, string id, PrinterData.Tile t, bool on, Action click, float size = 15f)
    {
        if (sent != null && PrinterData.Busy && Pressed == id) { Rect(x, y, w, h, Accent); Text(x, y, w, h, Dots(), size + 3f, OnInk, 1); Hit(x, y, w, h, id, null, () => { }); return; }
        var place = PlaceOf(t);
        if (ListFull && on)
        {
            Button(x, y, w, h, id, "ADD", true, click, "Add to last job", size);
            return;
        }
        if (place < 0 || Hot == id) { Button(x, y, w, h, id, "PRINT", on, click, on ? null : "Queue full", size); return; }
        PlaceFace(t, x, y, w, h, place, size);
        Hit(x, y, w, h, id, on ? "Print another" : "Queue full", on ? click : () => { });
    }

    static float Choice(float x, float y, float h, string id, string label, bool on, Action click, string tip = null, float pad = 10f, float size = 14f)
    {
        var w = Wide(label, size) + pad * 2f;
        Rect(x, y, w, h, on ? On : Hot == id ? HoverBg : RowBg);
        Text(x, y, w, h, label, size, on ? OnInk : Ink, 1);
        Hit(x, y, w, h, id, tip, click);
        return w;
    }

    static readonly uint[] Rainbow = { 0xD9534A, 0xD9B84A, 0x5FAE5A, 0x4A7FD9 };
    static uint Hex(string s) => uint.TryParse(s, System.Globalization.NumberStyles.HexNumber, null, out var v) ? v : 0x8B8E91u;
    static bool IsRainbow(string name) => name != null && name.IndexOf("rainbow", StringComparison.OrdinalIgnoreCase) >= 0;
    static float Swatch(float x, float y, string[] hexes, string name, float size = 13f)
    {
        var from = x;
        if (IsRainbow(name) && hexes.Length <= 1) { for (var i = 0; i < 4; i++) Rect(x + i * size / 4f, y, size / 4f, size, Rainbow[i]); Frame(x, y, size, size, FaceEdge); x += size + 3f; }
        else foreach (var h in hexes ?? new string[0]) { Rect(x, y, size, size, Hex(h)); Frame(x, y, size, size, FaceEdge); x += size + 3f; }
        if (name != null) Hit(from, y - 2f, x - from, size + 4f, "swatch" + from + "/" + y, name);
        return x + 3f;
    }

    static float Value(float x, float y, float h, string icon, string value, string tip = null, uint color = Second, float size = 13f, uint iconColor = Second)
    {
        var from = x;
        if (icon != null) { Icon(icon, x, y + (h - 12f) / 2f, iconColor, 12f); x += 15f; }
        var w = Wide(value, size);
        if (value != "") Text(x, y, w + 2f, h, value, size, color);
        x += w;
        if (tip != null) Hit(from, y, x - from, h, "v" + from + "/" + y, tip);
        return x + 9f;
    }

    static void Head(float x, float y, float w, string s, string icon = null)
    {
        Rect(x, y, w, 20f, Heading);
        if (icon != null) { Icon(icon, x + 6f, y + 4f, Second, 12f); x += 17f; w -= 17f; }
        Text(x + 6f, y, w - 12f, 20f, s, 12f, Second);
    }

    static string Num(float v) => Math.Round(v).ToString("#,0", System.Globalization.CultureInfo.InvariantCulture);
    static string Rub(float v) => "₽ " + Num(v);
    static string Grams(float g) => Num(g) + " g";
    public static string Time(float s) { var m = Math.Max(1, (int)Math.Round(s / 60f)); return m >= 60 ? $"{m / 60} h {m % 60} min" : $"{m} min"; }
    static string At(float seconds)
    {
        var start = Now();
        var end = start.AddSeconds(Math.Clamp((double)seconds, 0d, 315360000d));
        var days = (end.Date - start.Date).Days;
        return end.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture) + (days > 0 ? $" +{days}d" : "");
    }
    static string Short(string design) => design.Replace(" design files", "");

    static PrinterData.Colour ColorOf(string id) => id != null && PrinterData.Colours.TryGetValue(id, out var c) ? c : null;
    static PrinterData.ColourChoice ChoiceOf(PrinterData.Tile t, string id) => t.ColourChoices.FirstOrDefault(c => c.Id == id);
    static string ColorFor(string spool) => PrinterData.Colours.Values.FirstOrDefault(c => c.Filaments.Length == 1 && c.Filaments[0] == spool && !c.Id.Contains(':'))?.Id;
    static readonly Dictionary<string, string[]> Words = new Dictionary<string, string[]>
    {
        ["black"] = new[] { "plablack", "black", "recycled" }, ["bone"] = new[] { "bone" }, ["lime"] = new[] { "lime" }, ["ranger"] = new[] { "ranger" }, ["white"] = new[] { "white" }, ["gray"] = new[] { "grey" },
        ["grey"] = new[] { "grey" }, ["olive"] = new[] { "olive" }, ["fde"] = new[] { "fde" }, ["pink"] = new[] { "pink" }, ["coyote"] = new[] { "coyote" }, ["rainbow"] = new[] { "rainbow" }, ["gold"] = new[] { "gold" }, ["recycled"] = new[] { "recycled" },
    };

    public static (int count, string color, string[] words) Parse(string q)
    {
        int n = 0; string color = null; var words = new List<string>();
        foreach (var w in (q ?? "").ToLowerInvariant().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var d = w.Trim('x', '×');
            if (n == 0 && d.Length is 1 or 2 && w.Length - d.Length <= 1 && int.TryParse(d, out var v) && v >= 1 && v <= 10) n = v;
            else if (color == null && Words.ContainsKey(w)) color = w;
            else words.Add(w);
        }
        return (n, color, words.ToArray());
    }

    const string FibreHint = "Dry box · Level 3";
    const string AmsHint = "AMS · Level 2";
    const string BothHint = "AMS + dry box · Level 3";
    static string ModuleLabel(string reason)
    {
        var s = (reason ?? "").ToLowerInvariant();
        bool ams = s.Contains("ams") || s.Contains("multiple filament") || s.Contains("two color");
        bool dry = s.Contains("dry") || s.Contains("fiber") || s.Contains("fibre");
        return ams && dry ? "AMS + BOX" : dry ? "DRY BOX" : ams ? "AMS" : "EQUIPMENT";
    }
    static string LevelHint(PrinterData.ColourChoice c)
    {
        if (c == null) return null;
        if (!string.IsNullOrWhiteSpace(c.Reason)) return c.Reason;
        var color = ColorOf(c.Id);
        if (color?.Filaments != null && PlateLimit(color.Filaments) is { } hint) return hint;
        if (color?.Fibre == true && !PrinterData.HasDryBox) return FibreHint;
        return c.Level > PrinterData.Level ? "Printer level " + c.Level : null;
    }
    static string RowLevelHint(PrinterData.Tile t, string once, string why)
    {
        if (why == null || why == "NO FILE") return null;
        if (once == null && t.Blocked == "level" && !string.IsNullOrEmpty(t.Reason)) return t.Reason;
        return LevelHint(ChoiceOf(t, once ?? t.Colour));
    }
    internal static string PlateLimit(IEnumerable<string> spools)
    {
        if (PrinterData.HasAms && PrinterData.HasDryBox) return null;
        string first = null;
        bool many = false, fibre = false;
        foreach (var raw in spools)
        {
            if (string.IsNullOrEmpty(raw)) continue;
            var split = raw.IndexOf('#');
            var spool = split < 0 ? raw : raw.Substring(0, split);
            if (!PrinterData.HasDryBox && !fibre) fibre = PrinterData.Filaments.Any(f => f.Template == spool && f.Fibre);
            if (!PrinterData.HasAms && first != null && first != spool) many = true;
            first = spool;
        }
        return many && fibre ? BothHint : many ? AmsHint : fibre ? FibreHint : null;
    }
    static string Once(PrinterData.Tile t, string word)
    {
        string id = null;
        if (word != null)
        {
            var can = Words[word].Select(w => ChoiceOf(t, w)).Where(c => c != null).ToList();
            id = (can.FirstOrDefault(c => LevelHint(c) == null && c.Ok)
                ?? can.FirstOrDefault(c => LevelHint(c) == null) ?? can.FirstOrDefault())?.Id;
        }
        else if (Bar != null) id = ChoiceOf(t, Bar)?.Id;
        return id == t.Colour ? null : id;
    }

    enum Part { Have, Buy, Locked, None }
    sealed class Want { public PrinterData.Needed N; public string Kind; public Part State => N.Enough ? Part.Have : N.Buy != null ? Part.Buy : N.Offer is { Unlocked: false } && !SoldOut ? Part.Locked : Part.None; public bool SoldOut => N.Offer != null && ((N.Offer.Reason ?? N.Reason) ?? "").Contains("sold out"); }

    static PrinterData.Shopping ShopOf(PrinterData.Tile t, int n, string once, bool all = false) =>
        PrinterData.ShoppingFor(t.Id, n, once, n > 1 && !all) ?? new PrinterData.Shopping { Bought = t.Bought, Hardware = t.Hardware, Filament = once == null ? t.Filament : new List<PrinterData.Material>() };

    static List<Want> Wants(PrinterData.Shopping s) => s.Filament.Where(f => !f.Enough).Select(f => new Want { N = f, Kind = "fil" }).Concat(s.Hardware.Select(h => new Want { N = h, Kind = "hw" }))
        .Concat(s.Bought.GroupBy(b => b.Template).Select(g => new Want { N = g.First(), Kind = "part" })).ToList();

    static string TipOf(Want w) => w.N.Name + (w.State switch
    {
        Part.Have => "", Part.Buy => $": {Rub(w.N.Offer?.Roubles ?? w.N.Buy.Roubles)}, {w.N.Offer?.TraderName}", Part.Locked => (w.N.Offer.Reason ?? "").EndsWith("is locked") ? ": " + w.N.Offer.Reason : $": {w.N.Offer.TraderName} loyalty level {w.N.Offer.LoyaltyLevel}",
        _ => w.N.Offer != null && w.N.Reason != null ? ": " + w.N.Reason : ": found in raids",
    });

    static string Why(PrinterData.Tile t, PrinterData.Shopping s, string once, out PrinterData.Needed what)
    {
        what = null;
        if (t.Designs.Any(d => !d.Owned)) return "NO FILE";
        if (once == null && t.Blocked == "level") return ModuleLabel(t.Reason);
        if (LevelHint(ChoiceOf(t, once ?? t.Colour)) is { } issue) return ModuleLabel(issue);
        if (!t.LevelOk) return "PRINTER " + t.Level;
        if ((what = s.Filament.FirstOrDefault(f => !f.Enough)) != null) return "FILAMENT";
        if ((what = s.Hardware.FirstOrDefault(h => !h.Enough)) != null) return "PARTS";
        return once == null && t.Blocked is "order" ? "NOT NOW" : null;
    }

    static bool ListFull => PrinterData.WaitingNow >= PrinterData.WaitingMax &&
        PrinterData.Jobs.Count(j => j.Printer > 0) >= Math.Max(1, PrinterData.ActiveMax);
    static bool Full(PrinterData.Tile t, string once, int quantity)
    {
        if (!ListFull) return false;
        if (quantity < 1 || quantity > t.JoinMax || t.JoinId == null || !t.JoinColours.Contains(once ?? t.Colour)) return true;
        return PrinterData.Jobs.LastOrDefault(j => j.Status == "Waiting")?.Id != t.JoinId;
    }
    static int CountOf(PrinterData.Tile t) => counts.TryGetValue(t.Id, out var n) ? n : 1;

    static void Print(PrinterData.Tile t, int n, string once)
    {
        if (Full(t, once, n))
        {
            said = t.JoinMax > 0 && t.JoinColours.Contains(once ?? t.Colour)
                ? $"Last job · {t.JoinMax} free" : "Queue full";
            return;
        }
        counts.Remove(t.Id);
        var c = ColorOf(once ?? t.Colour);
        sent = new Sent { Name = t.Name, Picture = t.Picture, Nodes = t.Nodes, Count = n, Colour = c?.Name, Hexes = c?.Hexes ?? t.Filament.Select(f => f.Hex).ToArray() };
        PrinterData.Print(t.Id, n, once);
    }

    static bool InFilter(PrinterData.Tile t) => Filter switch
    {
        "All" => true, "Parts" => t.Group == "Gun parts", "Accessories" => t.Group is "Accessories" or "Benchy", _ => t.Group == Filter,
    };

    static List<PrinterData.Tile> Found(out (int count, string color, string[] words) q)
    {
        var p = q = Parse(Query);
        if (Uses != null) return PrinterData.Tiles.Where(t => t.Designs.Any(d => d.Template == Uses)).ToList();
        if (Query.Trim() == "") return PrinterData.Tiles.Where(InFilter).ToList();
        string Hay(PrinterData.Tile t) => (t.Name + " " + t.Group + " " + (t.Group == "Suppressors" ? "can silencer " : "") + string.Join(" ", t.Designs.Select(d => d.Name))).ToLowerInvariant();
        return PrinterData.Tiles.Where(t => p.words.All(Hay(t).Contains)).OrderByDescending(t => p.words.Length > 0 && t.Name.ToLowerInvariant().StartsWith(p.words[0])).ThenBy(t => t.Group == "Gun parts").ToList();
    }

    public static bool Searching => Uses != null || Query.Trim() != "";
    const float RowW = 592f;

    static float Row(PrinterData.Tile t, float y, (int count, string color, string[] words) q, bool marked)
    {
        var once = Once(t, q.color);
        var n = q.count > 0 ? q.count : CountOf(t);
        var shop = ShopOf(t, n, once, q.count > 0);
        var why = Why(t, shop, once, out var lack);
        var gated = why != null && (why is "NO FILE" or "AMS" or "DRY BOX" or "AMS + BOX" or "EQUIPMENT" || why.StartsWith("PRINTER"));
        var wants = gated || !PrinterData.UseStashParts ? Wants(shop).Where(w => !gated && w.Kind != "part").ToList() : Wants(shop);
        var two = wants.Count > 2 || wants.Count > 0 && Wide(t.Name, 16f) > RowW - 292f - (!gated && shop.Buy is { Count: > 0 } ? 98f : 0f) - wants.Count * 40f;
        var tall = two ? 82f : 58f;
        var id = "row:" + t.Id;
        if (y + tall >= cutTop && y <= cutBottom)
        {
            var open = Open == t.Id;
            Rect(0, y, RowW, tall, Hot == id || open ? HoverBg : RowBg);
            if (marked) Frame(0, y, RowW, tall, Accent);
            Hit(0, y, RowW, tall, id, null, () => Open = open ? null : t.Id).Item = t.Picture;
            var a = gated ? 0.55f : 1f;
            Icon("star", 4, y + tall / 2f - 7f, t.Favourite ? Accent : Hot == "fav:" + t.Id ? Second : 0x3A3E3F, 14f);
            Hit(0, y, 22, tall, "fav:" + t.Id, "Favorite", () => PrinterData.SetFavourite(t.Id, !t.Favourite));
            Picture(24, y + 4, 124, tall - 8, t.Picture, once != null ? shop.Nodes ?? t.Nodes : t.Nodes, a);

            var by = y + 11f;
            var right = RowW - 6f;
            var place = PlaceOf(t);
            var tierHint = RowLevelHint(t, once, why);
            if (place == 0) Rect(0, y, 3, tall, Accent);
            if (why != null && place >= 0)
            {
                PlaceFace(t, right - 116, by, 116, 34, place, 15f);
                Hit(right - 116, by, 116, 34, "why:" + t.Id, lack != null ? $"{lack.Name}: {Num(lack.Have)} / {Num(lack.Need)}" : tierHint ?? (why[0] + why.Substring(1).ToLowerInvariant()));
            }
            else if (why != null)
            {
                Rect(right - 116, by, 116, 34, Panel);
                var ww = Wide(why, 13f) + 17f;
                Icon("warn", right - 58 - ww / 2f, by + 11, Bad, 12f);
                Text(right - 58 - ww / 2f + 16, by, ww, 34, why, 13f, Bad);
                if (tierHint != null) Hit(right - 116, by, 116, 34, "why:" + t.Id, tierHint, () => said = tierHint);
                else if (lack != null) Hit(right - 116, by, 116, 34, "why:" + t.Id, $"{lack.Name}: {Num(lack.Have)} / {Num(lack.Need)}");
            }
            else
            {
                var ci = "count:" + t.Id;
                Rect(right - 116, by, 34, 34, Hot == ci ? HoverBg : Panel);
                Frame(right - 116, by, 34, 34, n > 1 ? Accent : Edge);
                Text(right - 116, by, 34, 34, "×" + n, 14f, n > 1 ? Accent : Second, 1);
                var cz = Hit(right - 116, by, 34, 34, ci, "Quantity · Wheel or click", () => { Pop = Pop == t.Id ? null : t.Id; popX = 4f + right - 116; popY = Layers[List].Y + by + 34 - scroll; });
                cz.Wheel = d => { counts[t.Id] = Math.Clamp(n + d, 1, 10); };
                PrintButton(right - 80, by, 80, 34, "print:" + t.Id, t, !Full(t, once, n), Order("print:" + t.Id, () => Print(t, n, once)));
            }
            var end = right - 122f;
            if (!gated && shop.Buy is { Count: > 0 } buy && (PrinterData.UseStashParts || !wants.All(w => w.N.Enough)))
            {
                Buy(end - 92, by - 1, t, n, once, buy, wants);
                end -= 98f;
            }
            if (!two && wants.Count > 0) { Strip(end - wants.Count * 40f, y + 14, wants, 40f); end -= wants.Count * 40f + 4f; }
            if (two) Strip(156, y + 48, wants, Math.Min(40f, (RowW - 160f) / wants.Count));

            var ty = y + (two ? 5f : 9f);
            Text(156, ty, end - 160, 21, t.Name, 16f, gated ? Second : Ink);
            var x = 156f;
            ty += 20f;
            if (why == "NO FILE") Sources(t.Designs.First(d => !d.Owned), x, ty, 18f, end);
            else
            {
                var c = ColorOf(once ?? t.Colour);
                x = c != null ? Swatch(x, ty + 3, c.Hexes, c.Name) : Swatch(x, ty + 3, t.Filament.Select(f => f.Hex).ToArray(), string.Join(", ", t.Filament.Select(f => f.Name)));
                if (why == "FILAMENT") Value(x, ty, 18, "weight", $"{Num(lack.Have)} / {Num(lack.Need)} g", lack.Name, Bad);
                else
                {
                    x = Value(x, ty, 18, "weight", Grams(t.Grams * n), "Filament");
                    if (!gated) x = Value(x, ty, 18, "clock", Time(t.Seconds * n), "Print time");
                    if (t.Own > 0) Value(x, ty, 18, "box", t.Own.ToString(), "In stash");
                }
            }
            if (marked && why == null && !Full(t, once, n)) { Rect(RowW - 46, y + tall - 14, 46, 14, Accent); Text(RowW - 46, y + tall - 14, 46, 14, "ENTER", 11f, OnInk, 1); }
        }
        y += tall;
        if (Open == t.Id) y = Detail(t, y, n, once, shop, wants);
        return y + 2f;
    }

    static void Sources(PrinterData.DesignFile d, float x, float y, float h, float end)
    {
        if (d.Quests.Count > 0) { var q = d.Quests[0]; if (x + 15f + Wide(q, 13f) < end) x = Value(x, y, h, "quest", q, "Quest reward", Second, 13f, Accent); else x = Value(x, y, h, "quest", "", "Quest reward: " + q, Second, 13f, Accent); }
        if (d.Places.Count > 0) x = Value(x, y, h, "bag", "", string.Join(", ", d.Places));
        if (d.Offer != null && x + 30f < end)
        {
            var o = d.Offer;
            if (o.Unlocked) Value(x, y, h, "cart", x + 20f + Wide(Rub(o.Roubles), 13f) < end ? Rub(o.Roubles) : "", $"{o.TraderName}: {Rub(o.Roubles)}");
            else Value(x, y, h, "lock", "", $"{o.TraderName} loyalty level {o.LoyaltyLevel}");
        }
    }

    static void Buy(float x, float y, PrinterData.Tile t, int n, string once, PrinterData.Buying buy, List<Want> wants)
    {
        var id = "buy:" + t.Id;
        var ok = buy.Affordable;
        var a = ok ? Lit(id) : 0.55f;
        Rect(x, y, 92, 36, ok && Hot == id ? HoverBg : Face, a);
        Frame(x, y, 92, 36, ok ? Accent : Edge, 1f, a);
        var label = "BUY " + buy.Count;
        var w = Wide(label, 14f) + 17f;
        Icon("cart", x + (92 - w) / 2f, y + 4, ok ? Accent : Second, 13f, a);
        Text(x + (92 - w) / 2f + 17, y + 2, w, 17, label, 14f, Ink, 0, a);
        Text(x, y + 18, 92, 16, ok ? Rub(buy.Roubles) : "-" + Rub(buy.ShortBy), 12f, ok ? Accent : Bad, 1);
        var names = string.Join(", ", wants.Where(q => q.State == Part.Buy).Select(q => (q.N.Buy.Count > 1 ? q.N.Buy.Count + "× " : "") + q.N.Name));
        Hit(x, y, 92, 36, id, ok ? names : "Money short by " + Rub(buy.ShortBy), ok ? Order(id, () => PrinterData.BuyMissing(t.Id, n, once)) : () => { });
    }

    static void Strip(float x, float y, List<Want> wants, float pitch)
    {
        var w = pitch - 2f;
        foreach (var q in wants)
        {
            var s = q.State;
            Rect(x, y, w, 30, Cell);
            Item(x + 2, y + 2, w - 4, 26, q.N.Template, null, s == Part.Have ? 1f : 0.42f);
            if (s == Part.Have) { Frame(x, y, w, 30, Line); Icon("tick", x + w - 11, y + 19, Good, 10f); }
            else if (s == Part.Buy) { Add(new Box { Shape = Shape.Dash, X = x, Y = y, W = w, H = 30, Color = Accent }); Text(x, y + 16, w - 2, 14, "₽", 12f, Accent, 2); }
            else if (s == Part.Locked)
            {
                Frame(x, y, w, 30, Line);
                Icon("lock", x + 2, y + 2, Second, 10f);
                Face_(x + w - 23, y + 16, 13, 13, q.N.Offer);
                Text(x + w - 9, y + 15, 9, 15, q.N.Offer.LoyaltyLevel.ToString(), 11f, Ink, 1);
            }
            else { Frame(x, y, w, 30, Line); Icon(q.N.Offer != null ? "warn" : "bag", x + w - 13, y + 17, Second, 11f); }
            Hit(x, y, w, 30, "want:" + q.N.Template + "/" + y, TipOf(q)).Item = q.N.Template;
            x += pitch;
        }
    }

    public static string Mixing;
    static string mixBody, mixGrip;

    static float Mixer(PrinterData.Tile t, float y)
    {
        var spools = t.ColourChoices.Where(c => !c.Id.Contains(':')).Select(c => (c, col: ColorOf(c.Id))).Where(x => x.col != null).ToList();
        const int Side = 22; var many = 16;
        var rows = (spools.Count + many - 1) / many; var tall = 2 * (rows * (Side + 4f) + 6f) + 8f;
        Rect(8, y, RowW - 16, tall, RowBg);
        void Pick(string part, string label, float at, string chosen, Action<string> set)
        {
            Text(14, at, 44, Side, label, 12f, Second);
            for (var i = 0; i < spools.Count; i++)
            {
                var (c, col) = spools[i]; float x = 58 + i % many * (Side + 4f), sy = at + i / many * (Side + 4f); var id = "mix" + part + ":" + c.Id;
                if (IsRainbow(col.Name)) for (var k = 0; k < 4; k++) Rect(x + k * Side / 4f, sy, Side / 4f, Side, Rainbow[k]); else Rect(x, sy, Side, Side, Hex(col.Hexes[0]));
                Frame(x, sy, Side, Side, chosen == c.Id ? Accent : Hot == id ? Ink : FaceEdge, chosen == c.Id ? 3f : 1f);
                var gate = LevelHint(c);
                if (gate != null) { Rect(x, sy, Side, Side, Panel, .7f); Icon("lock", x + 5, sy + 5, Ink, 12f); }
                Hit(x, sy, Side, Side, id, gate ?? col.Name, () => { if (gate != null) said = gate; else set(c.Id); });
            }
        }
        Pick("body", "BODY", y + 7, mixBody, c => mixBody = c);
        Pick("grip", "GRIP", y + 7 + rows * (Side + 4f) + 6f, mixGrip, c => mixGrip = c);
        if (mixBody != null && mixGrip != null && mixBody != mixGrip && LevelHint(ChoiceOf(t, mixBody)) == null && LevelHint(ChoiceOf(t, mixGrip)) == null)
        {
            var id = "mix:" + mixBody + "+" + mixGrip; const float W = 146f; var x = RowW - 14 - W;
            Picture(x, y + 6, W, tall - 38, null, PrinterData.ShoppingFor(t.Id, 1, id, true)?.Nodes);
            Button(x, y + tall - 29, W, 23, "mixok", "OK", true, Order("mixok", () => { Mixing = null; PrinterData.SetColour(t.Id, id); }), null, 13f);
        }
        return y + tall + 8f;
    }

    const float CellW = 143f, CellH = 76f;

    static float Detail(PrinterData.Tile t, float y, int n, string once, PrinterData.Shopping shop, List<Want> strip)
    {
        var from = y;
        var behind = Add(new Box { Shape = Shape.Rect, X = 0, Y = y, W = RowW, H = 2000, Color = Panel });
        y += 8f;
        var looks = t.ColourChoices.Where(c => c.Id.Contains(':')).ToList();
        if (looks.Count > 0)
        {
            var own = looks.Where(c => c.Id.StartsWith("mix:")).ToList();
            looks = looks.Except(own).Concat(t.ColourChoices.Where(c => c.Id is "grey" or "rainbow")).Concat(own).ToList();
            const int Row = 7; var w = (RowW - 12f) / Row - 4f;
            for (var i = 0; i <= looks.Count; i++)
            {
                float x = 8f + i % Row * (w + 4f), top = y + i / Row * 52f;
                if (i == looks.Count)
                {
                    var may = PrinterData.HasAms;
                    Rect(x, top, w, 48, Mixing == t.Id ? On : Hot == "mixer" ? HoverBg : RowBg); Frame(x, top, w, 48, Hot == "mixer" ? FaceEdge : Line);
                    if (may) Text(x, top, w, 46, "+", 26f, Mixing == t.Id ? OnInk : Ink, 1);
                    else { Icon("lock", x + w / 2f - 6, top + 8, Second, 12f); Text(x, top + 24, w, 16, "AMS", 12f, Second, 1); }
                    Hit(x, top, w, 48, "mixer", may ? "Mix two colors" : AmsHint, () => { if (!may) said = AmsHint; else (Mixing, mixBody, mixGrip) = (Mixing == t.Id ? null : t.Id, null, null); });
                    break;
                }
                var c = looks[i]; var id = "look:" + c.Id; var col = ColorOf(c.Id); var on = (once ?? t.Colour) == c.Id;
                var nodes = on ? (once != null ? shop.Nodes : t.Nodes) : top + 48 >= cutTop && top <= cutBottom ? PrinterData.ShoppingFor(t.Id, 1, c.Id, true)?.Nodes : null;
                Picture(x, top, w, 48, null, nodes, LevelHint(c) != null ? 0.4f : 1f);
                Frame(x, top, w, 48, on ? Accent : Hot == id ? FaceEdge : Line, on ? 2f : 1f);
                Hit(x, top, w, 48, id, LevelHint(c) ?? col?.Name, () => { if (LevelHint(c) is { } msg) { said = msg; return; } Bar = null; Mixing = null; PrinterData.SetColour(t.Id, c.Id); });
                if (col != null) Swatch(x + 4, top + 35, col.Hexes.Length == 1 && c.Id.Contains(':') ? new[] { col.Hexes[0], col.Hexes[0] } : col.Hexes, null, 9f);
                if (IsRainbow(col?.Name) && col.Hexes.Length == 1) for (var k = 0; k < 4; k++) Rect(x + 4 + k * 2.25f, top + 35, 2.25f, 9f, Rainbow[k]);
                if (LevelHint(c) is { } lockTip) { Rect(x + 2, top + 2, w - 4, 16, Panel, .95f); Text(x + 4, top + 2, w - 8, 16, ModuleLabel(lockTip), 11f, Bad, 1); }
                if (c.Id.StartsWith("mix:"))
                {
                    var drop = "unmix:" + c.Id;
                    if (Hot == id || Hot == drop) Icon("x", x + w - 14, top + 4, Hot == drop ? Ink : Second, 10f);
                    Hit(x + w - 19, top, 19, 18, drop, "Forget", Order(drop, () => PrinterData.ForgetMix(c.Id)));
                }
            }
            y += (looks.Count / Row + 1) * 52f + 4f;
            if (Mixing == t.Id && PrinterData.HasAms) y = Mixer(t, y);
        }
        var wants = Wants(shop);
        if (wants.Count > 0)
        {
            Text(8, y, 100, 18, "BOUGHT", 12f, Second);
            if (t.Bought.Count > 0)
            {
                var on = PrinterData.UseStashParts;
                Rect(RowW - 58, y + 2, 14, 14, Cell); Frame(RowW - 58, y + 2, 14, 14, FaceEdge);
                if (on) Icon("tick", RowW - 57, y + 3, Good, 12f);
                Text(RowW - 40, y, 40, 18, "FIT", 13f, Ink);
                Hit(RowW - 62, y - 2, 62, 22, "fit", "Use stash parts", Order("fit", () => PrinterData.SetUseStashParts(!on)));
            }
            y += 22f;
            for (var i = 0; i < wants.Count; i++) WantCell(8f + i % 4 * (CellW + 2f), y + i / 4 * (CellH + 2f), t, n, once, wants[i]);
            y += (wants.Count + 3) / 4 * (CellH + 2f) + 6f;
        }
        var made = t.Parts.Select(p => PrinterData.Tiles.FirstOrDefault(x => x.Id == p.TileId)).Where(x => x != null && x != t).Distinct().ToList();
        if (made.Count > 0 || t.Kind != "Part")
        {
            var file = t.Designs.FirstOrDefault()?.Template;
            if (file != null) made.AddRange(PrinterData.Tiles.Where(x => x.Group == "Gun parts" && x.Designs.Any(d => d.Template == file) && !made.Contains(x)));
            Text(8, y, 100, 18, "PRINTED", 12f, Second);
            y += 22f;
            for (var i = 0; i < made.Count; i++) PartCell(8f + i % 4 * (CellW + 2f), y + i / 4 * (CellH + 2f), made[i], once ?? t.Colour);
            y += (made.Count + 3) / 4 * (CellH + 2f) + 6f;
        }
        var fx = 8f;
        foreach (var d in t.Designs)
        {
            var name = Short(d.Name); var w = 34f + Wide(name, 13f) + 22f; var id = "file:" + d.Template;
            Rect(fx, y, w, 34, Hot == id ? HoverBg : RowBg);
            Picture(fx + 2, y + 2, 28, 30, d.Template);
            Text(fx + 35, y, w - 52, 34, name, 13f, Ink);
            Icon(d.Owned ? "tick" : "warn", fx + w - 17, y + 11, d.Owned ? Good : Bad, 12f);
            Hit(fx, y, w, 34, id, "Everything from this file", () => { Uses = d.Template; Query = ""; Open = null; scroll = 0; }).Item = d.Template;
            fx += w + 4f;
        }
        foreach (var f in shop.Filament)
        {
            var s = $"{Num(f.Have)} / {Num(f.Need)} g"; var w = 34f + Wide(s, 13f) + 22f;
            if (fx + w > RowW) { fx = 8f; y += 38f; }
            Rect(fx, y, w, 34, RowBg);
            Picture(fx + 2, y + 2, 28, 30, f.Template);
            Text(fx + 35, y, w - 52, 34, s, 13f, Ink);
            Icon(f.Enough ? "tick" : "warn", fx + w - 17, y + 11, f.Enough ? Good : Bad, 12f);
            Hit(fx, y, w, 34, "spool:" + f.Template, f.Name).Item = f.Template;
            fx += w + 4f;
        }
        y += 42f;
        behind.H = y - from;
        return y;
    }

    static void CellBase(float x, float y, string id, string name, bool on) { Rect(x, y, CellW, CellH, on && Hot == id ? HoverBg : RowBg); Text(x + 6, y + 2, CellW - 10, 17, name, 12f, on ? Ink : Second); }

    static void WantCell(float x, float y, PrinterData.Tile t, int n, string once, Want q)
    {
        var id = "part:" + t.Id + "/" + q.N.Template;
        CellBase(x, y, id, q.N.Name, true);
        Item(x + 6, y + 21, 72, 50, q.N.Template, null, q.State == Part.Have ? 1f : 0.6f);
        Hit(x, y, CellW, CellH, id + "/tip", TipOf(q), () => { }).Item = q.N.Template;
        float bx = x + CellW - 64, by = y + CellH - 26;
        if (q.State == Part.Have) { Icon("tick", x + CellW - 22, y + CellH - 21, Good, 14f); return; }
        if (q.State == Part.Buy)
        {
            var b = q.N.Buy;
            if (q.N.Offer != null) Face_(x + CellW - 28, y + 21, 24, 24, q.N.Offer);
            var price = b.Affordable ? Rub(b.Roubles) : "-" + Rub(b.ShortBy);
            var a = b.Affordable ? Lit(id) : 1f;
            Rect(bx, by, 60, 22, b.Affordable && Hot == id ? HoverBg : Face, a);
            Frame(bx, by, 60, 22, b.Affordable ? Accent : Edge, 1f, a);
            Text(bx, by, 60, 22, price, 12f, b.Affordable ? Accent : Bad, 1, a);
            Hit(bx, by, 60, 22, id, b.Affordable ? "Buy " + b.Count : "Money short by " + Rub(b.ShortBy), b.Affordable ? Order(id, () => PrinterData.BuyPart(t.Id, q.N.Template, n, once)) : () => { });
        }
        else if (q.State == Part.Locked)
        {
            Face_(x + CellW - 28, y + 21, 24, 24, q.N.Offer);
            Icon("lock", bx - 4, by + 5, Second, 11f);
            Text(bx + 9, by, 56, 22, "LEVEL " + q.N.Offer.LoyaltyLevel, 12f, Second);
        }
        else { var s = q.SoldOut ? "SOLD OUT" : q.N.Offer != null ? "LATER" : "RAID"; var w = Wide(s, 12f); Icon(q.N.Offer != null ? "warn" : "bag", x + CellW - 22 - w, by + 5, Second, 12f); Text(x + CellW - 6 - w, by, w + 2, 22, s, 12f, Second); }
    }

    static void PartCell(float x, float y, PrinterData.Tile t, string color)
    {
        if (y + CellH < cutTop || y > cutBottom) return;
        var once = color != t.Colour ? ChoiceOf(t, color)?.Id : null;
        var shop = ShopOf(t, 1, once);
        var why = Why(t, shop, once, out var lack);
        var id = "print:" + t.Id + "/part";
        CellBase(x, y, id, t.Name, why == null);
        Item(x + 4, y + 20, 74, 52, t.Picture, once != null ? shop.Nodes ?? t.Nodes : t.Nodes, why == null ? 1f : 0.55f);
        Text(x + 80, y + 20, CellW - 84, 15, Grams(t.Grams), 12f, Second, 2);
        Text(x + 80, y + 34, CellW - 84, 15, Time(t.Seconds), 12f, Second, 2);
        Hit(x, y, CellW, CellH, id + "/tip", t.Name, () => { }).Item = t.Picture;
        if (why != null) { var w = Wide(why, 12f) + 15f; Icon("warn", x + CellW - 4 - w, y + CellH - 20, Bad, 11f); Text(x + CellW - 4 - w + 14, y + CellH - 25, w, 22, why, 12f, Bad); }
        else PrintButton(x + CellW - 60, y + CellH - 26, 56, 22, id, t, !Full(t, once, 1), Order(id, () => Print(t, 1, once)), 12f);
    }

    static float Top_ => 40f;
    static float Bottom => Height - 4f;

    static float savedScroll;
    public static void OpenEquipment() => Workshop(true);
    static void Workshop(bool open)
    {
        if (open) { savedScroll = scroll; scroll = 0; } else scroll = savedScroll;
        Page = open ? "workshop" : "print"; Pop = null; Typing = false;
    }
    static float EquipmentBar(float y)
    {
        const float x = 4, w = 598, h = 32;
        Rect(x, y, w, h, Hot == "workshop" ? HoverBg : Heading);
        Text(x + 9, y, 81, h, "LEVEL " + PrinterData.Level, 13f, Ink);
        void Module(float at, string name, int stage)
        {
            var built = PrinterData.Level >= stage;
            Rect(at, y + 6, 1, 20, Edge);
            Icon(built ? "tick" : "lock", at + 10, y + 10, built ? Good : Second, 12f);
            Text(at + 28, y, 94, h, name, 13f, built ? Ink : Second);
        }
        Module(x + 78, "AMS", 2);
        Module(x + 177, "DRY BOX", 3);
        Module(x + 295, "PRINTER 2", 4);
        Rect(x + 440, y + 2, 156, h - 4, Face);
        Frame(x + 440, y + 2, 156, h - 4, Hot == "workshop" ? Accent : FaceEdge);
        Text(x + 440, y, 156, h, "EQUIPMENT", 14f, Accent, 1);
        Hit(x, y, w, h, "workshop", "Printer levels", () => Workshop(true));
        return y + h + 6;
    }
    static void WorkshopPage()
    {
        var y = Top_;
        Rect(4, y, 598, 38, Heading);
        Text(16, y, 414, 38, "EQUIPMENT   /   LEVEL " + PrinterData.Level, 16f, Accent);
        Button(458, y + 4, 138, 30, "workshop:back", "BACK TO PRINT", true, () => Workshop(false), null, 13f);
        y += 46;
        Area(List, 4, y, RowW, Bottom - y, scroll);
        var fy = 0f;
        void Step(int level, string name, string benefit)
        {
            bool built = level <= PrinterData.Level, next = level == PrinterData.Level + 1;
            var tone = built ? Good : next ? Accent : Second;
            Rect(0, fy, RowW, 62, next ? Heading : RowBg);
            Icon(built ? "tick" : "lock", 12, fy + 13, tone, 14f);
            Text(36, fy + 4, 340, 27, level + "   " + name, 16f, built || next ? Ink : Second);
            Text(36, fy + 29, RowW - 48, 24, benefit, 14f, Second);
            Text(RowW - 180, fy + 4, 168, 27, built ? "INSTALLED" : next ? "NEXT" : "LOCKED", 13f, tone, 2);
            fy += 68;
        }
        Step(1, "P1S", "One color  /  Plain plastic  /  1 waiting");
        Step(2, "AMS", "Multicolor  /  3 waiting");
        Step(3, "DRY BOX", "Carbon and glass fiber");
        Step(4, "SECOND P1S", "2 printers  /  25% less time  /  10 waiting  /  Recycling");
        listTall = fy - 6;
        Scrollbar(List, ref scroll, listTall, "equipment");
    }
    static void PrintPage()
    {
        var q = Parse(Query);
        Rect(4, Top_, 192, 30, Cell);
        Frame(4, Top_, 192, 30, Searching ? Accent : Edge);
        Icon("search", 11, Top_ + 8, Second);
        if (!Searching) Text(30, Top_, 100, 30, "Search", 15f, Dim);
        Hit(4, Top_, 192, 30, "search", null, () => Typing = true);
        if (Searching) { Icon("x", 176, Top_ + 9, Second, 12f); Hit(170, Top_, 26, 30, "clear", "Clear", () => { Query = ""; Uses = null; Mark = 0; scroll = 0; }); }
        var wide = Filters.Select(f => Wide(f, 14f)).ToArray();
        var pad = Math.Max(4f, (598f - 198f - 10f - wide.Sum()) / 12f);
        var x = 202f;
        for (var i = 0; i < Filters.Length; i++)
        {
            var f = Filters[i];
            x += Choice(x, Top_, 30, "filter:" + f, f, !Searching && Filter == f, () => { Filter = f; Query = ""; Uses = null; Open = null; scroll = 0; }, f == "My builds" ? "Weapon builds saved in the build screen" : null, pad) + 2f;
        }
        var y = EquipmentBar(FilamentBar(Top_ + 36, q.color) + 6f);
        if (PrinterData.Lost is { } lost && !Searching) y = Lost(lost, y) + 6f;

        Area(List, 4, y, RowW, Bottom - y, scroll);
        var ly = 0f;
        var found = Found(out _);
        if (!PrinterData.Ready)
        {
            Text(12, ly, RowW - 24, 44, PrinterData.Error == null ? "Loading printer" : "Printer offline · Retrying", 14f, Second);
            ly += 44;
        }
        else if (!Searching && found.Count == 0)
        {
            Text(12, ly, RowW - 24, 44, Filter == "My builds" ? "No printable presets" : "No designs", 14f, Second);
            ly += 44;
        }
        else if (Searching)
        {
            if (Uses != null && found.Count > 0) { Head(0, ly, RowW, Short(found[0].Designs.First(d => d.Template == Uses).Name).ToUpperInvariant()); ly += 22f; }
            Mark = Math.Clamp(Mark, 0, Math.Max(0, found.Count - 1));
            for (var i = 0; i < found.Count; i++) ly = Row(found[i], ly, q, Uses == null && i == Mark);
            if (found.Count == 0) ly = Nothing(q, ly);
        }
        else
        {
            var fav = found.Where(t => t.Favourite).ToList();
            var rest = found.Where(t => !t.Favourite).ToList();
            var later = rest.Where(t => !t.LevelOk).ToList();
            var ok = rest.Where(t => t.LevelOk && t.Designs.All(d => d.Owned)).ToList();
            var files = rest.Where(t => t.LevelOk && !ok.Contains(t)).GroupBy(t => t.Designs.First(d => !d.Owned).Template).ToList();
            foreach (var t in fav) ly = Row(t, ly, q, false);
            if (fav.Count > 0 && ok.Count > 0) { Head(0, ly, RowW, "UNLOCKED"); ly += 22f; }
            foreach (var t in ok) ly = Row(t, ly, q, false);
            if (files.Count > 0) { Head(0, ly, RowW, "FILES TO FIND"); ly += 22f; foreach (var g in files) ly = FileRow(g.ToList(), ly); }
            foreach (var g in later.GroupBy(t => t.Level).OrderBy(g => g.Key))
            {
                var all = g.ToList();
                if (ShowLocked) { Head(0, ly, RowW, "PRINTER " + g.Key, "lock"); ly += 22f; foreach (var t in all) ly = Row(t, ly, q, false); continue; }
                Rect(0, ly, RowW, 40, Hot == "later" ? HoverBg : RowBg);
                Icon("lock", 8, ly + 13, Second);
                Text(26, ly, 100, 40, "PRINTER " + g.Key, 14f, Second);
                var px = 130f;
                foreach (var t in all.Take(6)) { Picture(px, ly + 4, 64, 32, t.Picture, t.Nodes, 0.6f); px += 66f; }
                if (all.Count > 6) Text(px + 4, ly, 50, 40, "+" + (all.Count - 6), 14f, Second);
                Hit(0, ly, RowW, 40, "later", null, () => ShowLocked = true);
                ly += 42f;
            }
        }
        listTall = ly;
        Scrollbar(List, ref scroll, listTall, "scroll");
    }

    static float Nothing((int count, string color, string[] words) q, float y)
    {
        var hit = q.words.Length == 0 ? default : PrinterData.Tiles.Where(t => t.Designs.All(d => d.Owned) && t.LevelOk).SelectMany(t => t.Bought.Select(b => (t, b)))
            .FirstOrDefault(x => q.words.All(w => x.b.Name.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0));
        if (hit.b != null) { Head(0, y, RowW, "TRADERS"); WantCell(0, y + 24, hit.t, 1, null, new Want { N = hit.b, Kind = "part" }); return y + 24 + CellH; }
        Text(8, y, 300, 40, "Nothing found", 14f, Second);
        return y + 40f;
    }

    static float FileRow(List<PrinterData.Tile> all, float y)
    {
        var d = all[0].Designs.First(x => !x.Owned);
        var id = "file:" + d.Template;
        Rect(0, y, RowW, 40, Hot == id ? HoverBg : RowBg);
        Picture(4, y + 4, 30, 32, d.Template);
        Text(42, y, 168, 40, Short(d.Name), 15f, Ink);
        Hit(0, y, RowW, 40, id, null, () => { Uses = d.Template; Query = ""; Open = null; scroll = 0; }).Item = d.Template;
        Sources(d, 212, y, 40f, 412f);
        var x = 414f;
        foreach (var t in all.Take(all.Count > 3 ? 2 : 3)) { Picture(x, y + 5, 56, 30, t.Picture, t.Nodes, 0.7f); Hit(x, y + 5, 56, 30, "opens:" + t.Id, t.Name, () => { Uses = d.Template; Query = ""; Open = null; scroll = 0; }); x += 58f; }
        if (all.Count > 3) Text(x + 2, y, 40, 40, "+" + (all.Count - 2), 13f, Second);
        return y + 42f;
    }

    static string Material(string name) => name.StartsWith("Silk") ? "SILK" : name.StartsWith("Recycled") ? "REC" : name.Split(' ')[0].Split('-')[0];

    static float FilamentBar(float y, string word)
    {
        var all = PrinterData.Filaments;
        Rect(4, y, 64, 48, Bar == null && word == null ? On : Hot == "auto" ? HoverBg : RowBg);
        for (var i = 0; i < 3; i++) Rect(21 + i * 10, y + 9, 10, 12, new uint[] { 0x2B2D31, 0xDDD5C0, 0x6A6F45 }[i]);
        Text(4, y + 25, 64, 18, "AUTO", 13f, Bar == null && word == null ? OnInk : Ink, 1);
        Hit(4, y, 64, 48, "auto", "Last colors", () => Bar = null);
        if (all.Count == 0) return y + 48f;
        var pitch = (598f - 66f) / all.Count;
        for (var i = 0; i < all.Count; i++)
        {
            var f = all[i];
            var color = ColorFor(f.Template);
            float x = 70f + i * pitch, w = pitch - 2f;
            var id = "bar:" + f.Template;
            var soft = f.Name.StartsWith("TPU");
            var locked = f.Fibre && !PrinterData.HasDryBox;
            var on = !locked && !soft && color != null && (word != null ? Words[word].Contains(color) : Bar == color);
            Rect(x, y, w, 48, on ? On : Hot == id && !soft ? HoverBg : RowBg);
            var a = f.Grams > 0 ? 1f : 0.45f;
            Text(x - 1, y + 2, w + 2, 14, Material(f.Name), 11f, on ? OnInk : Second, 1, a);
            var sx = x + (w - 16f) / 2f;
            if (IsRainbow(f.Name)) for (var k = 0; k < 4; k++) Rect(sx + k * 4f, y + 17, 4, 13, Rainbow[k], a); else Rect(sx, y + 17, 16, 13, Hex(f.Hex), a);
            Frame(sx, y + 17, 16, 13, on ? OnInk : FaceEdge, 1f, a);
            if (locked) Text(x, y + 31, w, 15, "DRY", 11f, Bad, 1);
            else Text(x - 1, y + 31, w + 2, 15, Num(f.Grams), 11f, on ? OnInk : f.Grams > 0 ? Ink : Second, 1);
            Hit(x, y, w, 48, id, f.Name + (locked ? " - " + FibreHint : f.Grams <= 0 && f.Offer != null ? $": {f.Offer.TraderName}, {Rub(f.Offer.Roubles)}" : ""),
                locked ? () => said = FibreHint : soft ? () => { } : () => { if (color != null) Bar = Bar == color ? null : color; }).Item = f.Template;
        }
        return y + 48f;
    }

    static float Lost(PrinterData.LostSet l, float y)
    {
        Rect(4, y, 598, 42, RowBg);
        Text(12, y, 40, 42, "LOST", 13f, Second);
        var end = 602f - 34f - 88f;
        var info = Wide(Grams(l.Grams), 13f) + Wide(Time(l.Seconds), 13f) + 52f;
        var room = (int)((end - info - 54f) / 78f);
        var x = 54f;
        for (var i = 0; i < Math.Min(room, l.Builds.Count); i++)
        {
            Picture(x, y + 4, 76, 34, l.Builds[i][0].Template, l.Builds[i]);
            if (i < l.Names.Count) Hit(x, y + 4, 76, 34, "lost:" + i, l.Names[i]);
            x += 78f;
        }
        if (l.Builds.Count > room) Text(x + 2, y, 40, 42, "+" + (l.Builds.Count - room), 13f, Second);
        x = Value(end - info + 6, y, 42, "weight", Grams(l.Grams), "Filament");
        Value(x, y, 42, "clock", Time(l.Seconds), "Print time");
        Button(end, y + 5, 88, 32, "replace", "REPLACE", l.CanPrint, l.CanPrint ? Order("replace", PrinterData.ReplaceLost) : () => { }, l.CanPrint ? "Lost in the last raid" : l.Reason, 13f);
        Icon("x", 580, y + 15, Second, 12f);
        Hit(570, y, 32, 42, "forget", "Hide", Order("forget", PrinterData.ForgetLost));
        return y + 42f;
    }

    static string[] SwatchesOf(string[] h) => h == null ? new string[0] : h.Take(3).ToArray();

    static void JobRow(float x, float y, float w, string name, int count, string picture, List<PrinterData.Node> nodes, string[] hexes, string color, float seconds, string tip, int missing, bool done, float room)
    {
        Rect(x, y, w, 40, RowBg);
        Picture(x + 3, y + 4, 54, 32, picture, nodes);
        var nx = x + 63f;
        if (count > 1) { Text(nx, y + 2, 30, 19, count + "×", 14f, Accent); nx += Wide(count + "×", 14f) + 3f; }
        Text(nx, y + 2, x + w - room - nx, 19, name, 14f, Ink);
        var lx = Swatch(x + 63, y + 23, SwatchesOf(hexes), color, 11f);
        if (done) Icon("tick", lx, y + 22, Good, 12f);
        else if (seconds > 0) lx = Value(lx, y + 20, 17, "clock", Time(seconds), tip, Second, 12f);
        if (missing > 0) Value(lx, y + 20, 17, "warn", "-" + missing, missing == 1 ? "1 purchased part missing" : $"{missing} purchased parts missing", Bad, 12f, Bad);
    }

    static void TwinRail(float x, ref float y, float w, List<PrinterData.Job> active, Sent incoming)
    {
        for (int printer = 1; printer <= 2; printer++)
        {
            var job = active.FirstOrDefault(j => j.Printer == printer);
            var order = job == null ? incoming : null;
            if (order != null) incoming = null;
            var id = "lane:" + printer;
            var busy = job != null || order != null;
            var finished = busy ? null : PrintView.FinishedOn(printer);
            var state = job != null ? Headline(job) : order != null ? "SENDING" :
                finished == null ? "IDLE" : finished.Confirmed ? "READY" : "SYNCING";
            Rect(x, y, w, 22, job != null && PrinterData.Paused ? Bad : busy ? Accent : Heading);
            Text(x + 7, y, 168, 22, "PRINTER " + printer + "   " + state, 12f, busy ? OnInk : finished?.Confirmed == true ? Good : Second);
            if (finished != null)
            {
                int readyBed = printer;
                Text(x + w - 121, y, 114, 22, finished.Name, 12f, Second, 2);
                Hit(x, y, w, 22, id, finished.Name, () => OpenPlate(readyBed));
            }
            if (job != null) Text(x + w - 121, y, 114, 22, PrinterData.Paused ? Process(job) : "Finish at " + At(job.Left), 12f, OnInk, 2);
            y += 22;
            if (!busy) { y += 6; continue; }
            var name = job?.Name ?? order?.Name;
            int count = job?.Count ?? order.Count;
            string label = (count > 1 ? count + "x " : "") + name;
            Rect(x, y, w, 82, HoverBg);
            Picture(x + 5, y + 5, 70, 39, job == null ? order.Picture : job.Picture, job == null ? order.Nodes : job.Nodes);
            Text(x + 82, y + 2, w - 90, 20, label, 14f, Ink);
            Text(x + 82, y + 22, 58, 22, job == null ? Dots() : Percent(job), 18f, Accent);
            if (job != null)
            {
                var left = Countdown(job);
                Text(x + 136, y + 22, w - 144, 22, left, 14f, Ink, 2);
                if (job.MissingCount > 0) Icon("warn", x + 58, y + 6, Bad, 13f);
            }
            var material = job?.ColourName ?? order?.Colour;
            var layer = job != null && !PrinterData.Paused ? Process(job) : null;
            if (layer == material) layer = null;
            var lw = string.IsNullOrEmpty(layer) ? 0f : Wide(layer, 12f) + 6f;
            if (!string.IsNullOrEmpty(material)) Text(x + 6, y + 44, w - 12 - lw, 17, material, 12f, Second);
            if (lw > 0) Text(x + w - lw - 6, y + 44, lw, 17, layer, 12f, Ink, 2);
            Rect(x + 6, y + 63, w - 12, 12, Cell);
            if (job != null) Rect(x + 6, y + 63, Math.Max(3f, (w - 12) * job.Progress), 12, Accent);
            Frame(x + 6, y + 63, w - 12, 12, FaceEdge);
            if (Shine(job?.Id) is > 0f and var glow) Rect(x, y, w, 82, Accent, glow);
            bool printable = job?.Kind == "Print" || job?.Kind == "Plate";
            int selectedPrinter = printer;
            if (printable && Hot == id) Frame(x, y, w, 82, Accent);
            Hit(x, y, w, 82, id, (printable ? PlateHint(job) + " / " : "") + label +
                (string.IsNullOrEmpty(material) ? "" : " / " + material) +
                (job?.MissingCount > 0 ? " / Missing " + string.Join(", ", job.Missing) : ""),
                printable ? () => OpenPlate(selectedPrinter) : null);
            y += 88;
        }
    }

    static void Rail()
    {
        const float X = 608f, W = 286f;
        var jobs = PrinterData.Jobs;
        var active = jobs.Where(j => j.Printer > 0).ToList();
        var now = active.FirstOrDefault();
        var dual = PrinterData.ActiveMax >= 2;
        var waiting = jobs.Where(j => j.Status == "Waiting").ToList();
        var bed1 = PrintView.FinishedOn(1);
        var bed2 = dual ? PrintView.FinishedOn(2) : null;
        var done = jobs.Where(j => j.LeftNow <= 0 && !PrinterData.Taking(j))
            .OrderByDescending(j => j.Confirmed).ThenByDescending(j => j == bed1 || j == bed2).ToList();
        bool confirmed = done.Count > 0 && done[0].Confirmed;
        var y = Top_;
        Look();
        var coming = now == null && PrinterData.Busy ? sent : null;
        if (dual) TwinRail(X, ref y, W, active, active.Count < 2 && PrinterData.Busy ? sent : null);
        else if (now == null && coming == null) { Head(X, y, W, confirmed ? "READY" : done.Count > 0 ? "SYNCING" : "IDLE"); Text(X + 6, y + 22f, W - 6, 34, done.Count > 0 ? done[0].Name : "Select a print", 14f, Second); y += 56f; }
        else
        {
            Rect(X, y, W, 22, now != null && PrinterData.Paused ? Bad : Accent);
            Text(X + 6, y, 126, 22, now == null ? "SENDING ORDER" : Headline(now), 13f, OnInk);
            if (now != null && !PrinterData.Paused) { var done_ = "Finish at " + At(now.Left); var dw = Wide(done_, 13f); Icon("clock", X + W - dw - 23, y + 5, OnInk, 12f); Text(X + W - dw - 7, y, dw + 2, 22, done_, 13f, OnInk); Hit(X + W - dw - 24, y, dw + 24, 22, "doneat", "Done at"); }
            y += 22f;
            const float H = 126f;
            var (name, count, picture, nodes, hexes, color) = now != null ? (now.Name, now.Count, now.Picture, now.Nodes, now.Hexes, now.ColourName) : (coming.Name, coming.Count, coming.Picture, coming.Nodes, coming.Hexes, coming.Colour);
            Rect(X, y, W, H, HoverBg);
            Frame(X, y, W, H, Accent);
            Picture(X + 6, y + 6, 148, 68, picture, nodes, now != null ? 1f : 0.6f);
            if (now?.Kind == "Print" || now?.Kind == "Plate")
            {
                if (Hot == "lane:1") Frame(X + 5, y + 4, W - 10, 72, Accent);
                Hit(X, y, W, 77, "lane:1", PlateHint(now) + (string.IsNullOrEmpty(color) ? "" : " / " + color), () => OpenPlate(1));
            }
            Text(X + 156, y + 4, W - 164, 42, now != null ? Percent(now) : Dots(), 36f, Accent, 2);
            if (now != null)
            {
                var left = Countdown(now);
                var layer = Process(now);
                Text(X + 156, y + (layer == null ? 49 : 39), W - 164, 22, left, Wide(left, 17f) <= W - 164 ? 17f : 14f, Ink, 2);
                if (layer != null) Text(X + 156, y + 60, W - 164, 17, layer, 12f, Second, 2);
            }
            var nx = X + 9f; var ex = X + W - 9f;
            if (now is { MissingCount: > 0 }) { var mw = Wide("-" + now.MissingCount, 13f) + 15f; ex -= mw; Value(ex, y + 79, 18, "warn", "-" + now.MissingCount, "Missing · " + string.Join(", ", now.Missing), Bad, 13f, Bad); ex -= 6f; }
            var many = SwatchesOf(hexes);
            var sw = (IsRainbow(color) && many.Length <= 1 ? 1 : many.Length) * 16f;
            if (sw > 0f) { ex -= sw; Swatch(ex, y + 81, many, color); ex -= 5f; }
            if (count > 1) { Text(nx, y + 78, 40, 20, count + "×", 15f, Accent); nx += Wide(count + "×", 15f) + 3f; }
            Text(nx, y + 78, ex - nx, 20, name, 15f, Ink);
            Rect(X + 8, y + 103, W - 16, 15, Cell);
            if (now != null) Rect(X + 8, y + 103, Math.Max(3f, (W - 16) * now.Progress), 15, Accent);
            Frame(X + 8, y + 103, W - 16, 15, FaceEdge);
            if (Shine(now?.Id) is > 0f and var glow) Rect(X, y, W, H, Accent, glow);
            y += H;
        }
        y += 6f;
        var full = ListFull;
        Head(X, y, W, "WAITING");
        var wx = X + 12f + Wide("WAITING", 12f);
        if (full) { Icon("warn", wx, y + 4, Bad, 11f); wx += 14f; }
        Text(wx, y, 60, 20, $"{PrinterData.WaitingNow}/{PrinterData.WaitingMax}", 12f, full ? Bad : Ink);
        if (!PrinterData.Paused && waiting.Count > 0) { var s = "All done " + At(jobs.Max(j => j.StartsIn + j.Left)); Value(X + W - Wide(s, 12f) - 24, y, 20, "clock", s, "All done at", Second, 12f); }
        y += 22f;

        var again = PrinterData.Recent.Take(dual && done.Count > 0 && waiting.Count > 0 ? 1 : dual || done.Count > 0 ? 2 : 3).ToList();
        var bottom = Bottom;
        if (again.Count > 0)
        {
            bottom -= again.Count * 42f - 2f + 22f;
            var ay = bottom;
            Head(X, ay, W, "PRINT AGAIN");
            ay += 22f;
            foreach (var r in again)
            {
                var id = "again:" + r.Id;
                JobRow(X, ay, W, r.Name, r.Count, r.Picture, r.Nodes, r.Hexes, r.ColourName, 0, null, 0, false, 40f);
                Rect(X + W - 36, ay + 4, 32, 32, Hot == id && r.CanPrint ? HoverBg : Face, r.CanPrint ? Lit(id) : 0.4f);
                Icon("again", X + W - 27, ay + 13, Ink, 14f, r.CanPrint ? Lit(id) : 0.4f);
                Hit(X + W - 36, ay + 4, 32, 32, id, r.CanPrint ? "Print again" : r.Reason, r.CanPrint ? Order(id, () => PrinterData.PrintAgain(r.Id)) : () => { });
                ay += 42f;
            }
            bottom -= 6f;
        }
        if (done.Count > 0)
        {
            var show = done.Take(2).ToList();
            bottom -= show.Count * 42f - 2f + 22f;
            var dy = bottom;
            if (!confirmed) Head(X, dy, W, "SYNCING", "clock");
            else if (PrinterData.StashFull) Head(X, dy, W, "STASH FULL", "warn");
            else Head(X, dy, W, "READY", "tick");
            if (done.Count > 2) Text(X + W - 40, dy, 34, 20, "+" + (done.Count - 2), 12f, Second, 2);
            dy += 22f;
            foreach (var j in show)
            {
                bool canTake = j.Confirmed && !PrinterData.Busy;
                JobRow(X, dy, W, j.Name, j.Count, j.Picture, j.Nodes, j.Hexes, j.ColourName, 0, null, 0, j.Confirmed, 70f);
                Button(X + W - 64, dy + 5, 58, 30, "take:" + j.Id, j.Confirmed ? "TAKE" : "SYNC", canTake,
                    canTake ? Order("take:" + j.Id, () => PrinterData.Take(j.Id)) : null,
                    j.Confirmed ? "Move to stash" : "Waiting for server", 13f);
                dy += 42f;
            }
            bottom -= 6f;
        }

        Area(Queue, X, y, W, Math.Max(20f, bottom - y), queueScroll);
        var qy = 0f;
        for (var i = 0; i < waiting.Count; i++)
        {
            var j = waiting[i]; var k = i;
            JobRow(0, qy, W, j.Name, j.Count, j.Picture, j.Nodes, j.Hexes, j.ColourName, j.Left, PrinterData.Paused ? "Paused · work remaining" : "Starts " + At(j.StartsIn), j.MissingCount, false, 66f);
            Rect(0, qy, 24, 15, Accent, 0.9f);
            Text(0, qy, 24, 15, "#" + (i + 1), 11f, OnInk, 1);
            if (j.CanMove && i > 0)
            {
                var id = "up:" + j.Id;
                Icon("up", W - 56, qy + 14, Hot == id ? Ink : Second, 13f, Lit(id));
                Hit(W - 64, qy, 30, 40, id, "Print sooner", Order(id, () => PrinterData.Move(j.Id, k - 1)));
            }
            if (j.CanCancel)
            {
                var id = "cancel:" + j.Id;
                Icon("x", W - 24, qy + 14, Hot == id ? Ink : Second, 12f, Lit(id));
                Hit(W - 33, qy, 33, 40, id, "Cancel and refund", Order(id, () => PrinterData.Cancel(j.Id)));
            }
            if (Shine(j.Id) is > 0f and var glow) Rect(0, qy, W, 40, Accent, glow);
            qy += 42f;
        }
        if (active.Count >= (dual ? 2 : 1) && sent != null && PrinterData.Busy)
        {
            JobRow(0, qy, W, sent.Name, sent.Count, sent.Picture, sent.Nodes, sent.Hexes, sent.Colour, 0, null, 0, false, 40f);
            Rect(0, qy, W, 40, Panel, 0.4f);
            Text(W - 34, qy, 28, 40, Dots(), 18f, Accent, 1);
            qy += 42f;
        }
        queueTall = qy;
        Scrollbar(Queue, ref queueScroll, queueTall, "queue");
    }

    const float Yield = 0.7f;

    static void RecyclePage()
    {
        var all = Scraps();
        foreach (var k in hopper.Keys.ToList()) { var s = all.FirstOrDefault(x => x.Template == k); if (s == null) hopper.Remove(k); else hopper[k] = Math.Min(hopper[k], s.Ids.Count); }
        var x = 602f;
        x -= Wide("None", 14f) + 20f; Choice(x, Top_, 30, "none", "None", false, hopper.Clear);
        x -= Wide("All", 14f) + 22f; Choice(x, Top_, 30, "all", "All", false, () => { foreach (var s in all) hopper[s.Template] = s.Ids.Count; });
        var sum = Bottom - 56f;
        Area(List, 4, Top_ + 36, RowW, sum - 6 - Top_ - 36, scroll);
        const float W = 146.5f, H = 78f;
        for (var i = 0; i < all.Count; i++)
        {
            var s = all[i]; var n = hopper.TryGetValue(s.Template, out var v) ? v : 0;
            float cx = i % 4 * (W + 2f), cy = i / 4 * (H + 2f);
            var id = "hop:" + s.Template;
            Rect(cx, cy, W, H, Hot == id ? HoverBg : RowBg);
            if (n > 0) Frame(cx, cy, W, H, Accent);
            Picture(cx + 4, cy + 22, 78, 50, s.Template);
            Text(cx + 6, cy + 2, W - 10, 18, s.Name, 12f, Ink);
            Text(cx + 84, cy + 24, W - 90, 20, $"{n} / {s.Ids.Count}", 14f, n > 0 ? Accent : Second, 2);
            Text(cx + 84, cy + 46, W - 90, 18, Grams(s.Grams), 12f, Second, 2);
            var z = Hit(cx, cy, W, H, id, "Click + / Right-click −", () => hopper[s.Template] = n >= s.Ids.Count ? 0 : n + 1);
            z.Right = () => hopper[s.Template] = Math.Max(0, n - 1);
        }
        if (all.Count == 0) Text(8, 0, 300, 40, "Nothing to shred", 14f, Dim);
        listTall = (all.Count + 3) / 4 * (H + 2f);
        Scrollbar(List, ref scroll, listTall, "scroll");
        var into = all.Sum(s => s.Grams * (hopper.TryGetValue(s.Template, out var v) ? v : 0));
        var back = (float)Math.Floor(into * Yield);
        Rect(4, sum, 598, 56, RowBg);
        var fx = Value(16, sum, 56, "weight", Grams(into), "In", Ink, 16f);
        Icon("right", fx + 2, sum + 21, Second, 14f); fx += 26f;
        var spool = PrinterData.Filaments.FirstOrDefault(f => f.Name.StartsWith("Recycled"));
        Picture(fx, sum + 8, 40, 40, spool?.Template); fx += 48f;
        fx = Value(fx, sum, 56, "weight", Grams(back), spool?.Name, Good, 16f) + 6f;
        if (into > 0) Value(fx, sum, 56, "clock", Time(300f + back * 5f), "Time", Second, 14f);
        var ids = all.SelectMany(s => s.Ids.Take(hopper.TryGetValue(s.Template, out var v) ? v : 0)).ToList();
        Button(602 - 108, sum + 10, 100, 36, "shred", "SHRED", ids.Count > 0 && !ListFull, ids.Count == 0 ? () => { } : Order("shred", () => { if (ListFull) said = "List full"; else PrinterData.Recycle(ids, ok => { if (ok) hopper.Clear(); }); }));
    }

    const float BedSize = 0.256f;
    static int bedChoice;
    static int picked = -1;

    static void PlatePage()
    {
        var x = 4f;
        var dual = PrinterData.ActiveMax == 2;
        var bed = dual ? (bedChoice != 0 ? bedChoice : PrinterData.Current?.Printer ?? 1) : 1;
        if (dual)
        {
            x += Choice(x, Top_, 30, "live", "Printer 1", !ByHand && bed == 1, () => { bedChoice = 1; ByHand = false; sideScroll = 0; }, "View printer 1") + 2f;
            x += Choice(x, Top_, 30, "live:2", "Printer 2", !ByHand && bed == 2, () => { bedChoice = 2; ByHand = false; sideScroll = 0; }, "View printer 2") + 2f;
        }
        else x += Choice(x, Top_, 30, "live", "Live", !ByHand, () => ByHand = false, "What is on the printer") + 2f;
        x += Choice(x, Top_, 30, "hand", "By hand", ByHand, () => { ByHand = true; sideScroll = 0; }, "Drag · Wheel/R to rotate · Double-click to remove") + 2f;
        if (ByHand && PrinterTabs.Plate.Count > 0) { Choice(x, Top_, 30, "arrange", "Arrange", false, PrinterTabs.Arrange); }
        var y = Top_ + 36f;
        if (ByHand) y = FilamentBar(y, null) + 6f;
        var foot = ByHand ? 50f : 0f;
        var size = Math.Min(400f, Bottom - y - foot);
        var k = size / BedSize;
        Rect(4, y, size, size, 0x1A1710);
        for (var i = 1; i < 8; i++) { Rect(4 + i * size / 8f, y, 1, size, 0x3A3324); Rect(4, y + i * size / 8f, size, 1, 0x3A3324); }
        Frame(4, y, size, size, 0x5A4F36);
        float sx = 4 + size + 6, sw = 602 - sx;
        if (!ByHand)
        {
            var parts = PrintView.OnBed(bed);
            foreach (var p in parts) Placed(p.recipe, p.hex, p.at, p.size, p.angle, y, k, Edge, 1f, null);
            var now = PrinterData.CurrentFor(bed);
            if (parts.Count == 0)
            {
                var msg = !PrinterData.Ready ? "LOADING" : now == null ? "IDLE" : now.Kind == "Recycle" ? "RECYCLING" :
                    now.Kind == "Return" ? "RETURNING" : "PREVIEW UNAVAILABLE";
                Text(4, y + size / 2 - 16, size, 32, msg, 15f, Ink, 1);
            }
            else if (now == null) Text(sx, Top_, sw, 30, PrintView.FinishedOn(bed)?.Syncing == true ? "SYNCING" : PrinterData.StashFull ? "STASH FULL" : "READY", 13f, Accent, 2);
            if (now != null && now.Plates > 1) Text(sx, Top_, sw, 30, $"{now.Plate + 1} / {now.Plates}", 14f, Second, 2);
            Area(Side, sx, y, sw - 6, Bottom - y, sideScroll);
            var ly = 0f;
            foreach (var g in parts.GroupBy(p => p.recipe))
            {
                var t = TileFor(g.Key);
                SideRow(ly, sw - 6, null, t, g.Count() > 1 ? g.Count() + "×" : t == null ? "?" : Grams(t.Grams), null);
                ly += 34f;
            }
            sideTall = ly;
            Scrollbar(Side, ref sideScroll, sideTall, "side");
            return;
        }
        var plate = PrinterTabs.Plate;
        if (picked >= plate.Count) picked = -1;
        PrinterTabs.Problems(out var off, out var clash);
        for (var i = 0; i < plate.Count; i++)
        {
            var p = plate[i]; var n = i;
            var bad = off.Contains(i) || clash.Contains(i);
            var hex = p.spools.Length > 0 ? PrinterTabs.SpoolInfo(p.spools[0]).hex : null;
            var z = Placed(p.recipe, hex, p.at, p.size, p.angle, y, k, bad ? Bad : i == picked ? Accent : Edge, bad || i == picked ? 2f : 1f, "on:" + i);
            z.Click = () => picked = n;
            z.Twice = () => { if (n < plate.Count) plate.RemoveAt(n); picked = -1; };
            z.Wheel = d => { picked = n; PrinterTabs.Turn(n, d > 0 ? -15f : 15f); };
            z.Grab = (gx, gy) =>
            {
                picked = n;
                var a = plate[n].at;
                return (mx, my) => { if (n < plate.Count) PrinterTabs.DragTo(n, new Vector2(a.x + (mx - gx) / k, a.y + (my - gy) / k)); };
            };
        }
        Area(Side, sx, y, sw - 6, size, sideScroll);
        var sy = 0f;
        foreach (var t in PrinterData.Tiles.Where(t => t.Kind != "Build" && t.LevelOk && t.Designs.All(d => d.Owned)).OrderBy(t => t.Group == "Gun parts" ? 1 : t.Group == "Guns" ? 2 : 0))
        {
            var id = "add:" + t.Id;
            SideRow(sy, sw - 6, id, t, "+", () =>
            {
                var spool = ColorOf(ChoiceOf(t, Bar)?.Id)?.Filaments?.FirstOrDefault();
                var start = plate.Count;
                if (!PrinterData.HasAms || !PrinterData.HasDryBox)
                {
                    if (Bar != null && spool == null) { said = "Incompatible filament"; return; }
                    if (!PrinterData.HasAms) spool ??= plate.FirstOrDefault()?.spools.FirstOrDefault();
                    if (spool == null)
                    {
                        var choice = ChoiceOf(t, t.Colour);
                        if (LevelHint(choice) is { } msg) { said = msg; return; }
                        spool = ColorOf(choice?.Id)?.Filaments.FirstOrDefault();
                    }
                }
                foreach (var p in t.Parts) PrinterTabs.AddIn(p.Recipe, spool);
                if (PlateLimit(plate.SelectMany(p => p.spools)) is { } issue)
                {
                    plate.RemoveRange(start, plate.Count - start);
                    said = issue;
                    return;
                }
                picked = plate.Count - 1;
            });
            sy += 34f;
        }
        sideTall = sy;
        Scrollbar(Side, ref sideScroll, sideTall, "side");
        at = Base; (cutTop, cutBottom) = (0f, Height);
        var fy = y + size + 6f;
        Rect(4, fy, 598, 44, RowBg);
        if (plate.Count == 0)
        {
            Text(14, fy, 574, 44, sy > 0 ? "Select parts · Double-click to remove" :
                !PrinterData.Ready ? "Loading parts" : "No parts · Check designs", 14f, Second);
            return;
        }
        var need = PrinterTabs.Need();
        var fx = Value(14, fy, 44, "weight", Grams(need.Values.Sum()), "Filament", Ink, 14f);
        fx = Value(fx, fy, 44, "clock", Time(plate.Sum(p => TileFor(p.recipe) is { } t ? t.Parts.FirstOrDefault(q => q.Recipe == p.recipe)?.Seconds ?? t.Seconds : 0f)), "Print time", Ink, 14f);
        var over = off.Count + clash.Count > 0;
        var lack = need.FirstOrDefault(q => (PrinterData.Filaments.FirstOrDefault(f => f.Template == q.Key)?.Grams ?? 0f) < q.Value);
        var limit = PlateLimit(need.Keys);
        var gate = PlateFileIssue(out var detail);
        var warn = limit != null ? ModuleLabel(limit) : gate ?? (over ? (off.Count > 0 ? "OUTSIDE BED" : "OVERLAP") : lack.Key != null ? "FILAMENT" : ListFull ? "QUEUE FULL" : null);
        var reason = limit ?? detail ?? (off.Count > 0 ? "Part outside plate" : over ? "Parts overlap" :
            lack.Key != null ? $"{PrinterTabs.SpoolInfo(lack.Key).name}: {Num(lack.Value)} g needed" : ListFull ? "Queue full" : null);
        if (warn != null) Value(fx, fy, 44, "warn", warn, reason, Bad, 14f, Bad);
        else Icon("tick", fx, fy + 15, Good, 14f);
        Button(506, fy + 5, 90, 34, "plate", "PRINT", warn == null, warn != null ? () => said = reason : Order("plate", () =>
        {
            if (PlateFileIssue(out var issue) != null) said = issue;
            else if (ListFull) said = "Queue full";
            else PrinterTabs.PrintPlate();
        }), reason);
    }

    static string PlateFileIssue(out string detail)
    {
        detail = null;
        if (!PrinterData.Ready) { detail = "Waiting for printer data"; return "LOADING"; }
        var batches = new Dictionary<string, int>();
        foreach (var p in PrinterTabs.Plate)
        {
            var tile = TileFor(p.recipe);
            if (tile == null) { detail = "Unknown part · Reselect"; return "UNKNOWN PART"; }
            if (p.recipe is "b2da1d37da8ae87d266ba54e" or "2e9dbce4f0b8c6da79a5f2b3")
            {
                if (PrinterData.Level < 3) { detail = "Requires level 3 (dry box)"; return "LEVEL 3"; }
                foreach (var h in tile.Hardware)
                {
                    batches.TryGetValue(h.Template, out var before);
                    var needed = batches[h.Template] = before + (int)h.Need;
                    if (needed > h.Have) { detail = $"{h.Name}: {needed} needed"; return "PARTS"; }
                }
            }
            if (tile.Designs.FirstOrDefault(d => !d.Owned) is { } missing)
            { detail = "Requires " + missing.Name; return "NO FILE"; }
        }
        return null;
    }

    static readonly Dictionary<string, string> tileOf = new Dictionary<string, string>();
    static PrinterData.Tile TileFor(string recipe)
    {
        if (recipe == null) return null;
        if (tileOf.TryGetValue(recipe, out var id) && PrinterData.Tiles.FirstOrDefault(t => t.Id == id) is { } known) return known;
        var next = PrinterTabs.TileOf(recipe);
        next ??= PrinterData.Tiles.SelectMany(t => t.Parts).FirstOrDefault(p => p.Recipe == recipe && !string.IsNullOrEmpty(p.TileId))?.TileId;
        if (next != null) tileOf[recipe] = next;
        return (next == null ? null : PrinterData.Tiles.FirstOrDefault(t => t.Id == next))
            ?? PrinterData.Tiles.FirstOrDefault(t => t.Parts.Count == 1 && t.Parts[0].Recipe == recipe);
    }

    static Zone Placed(string recipe, string hex, Vector2 at_, Vector2 size, float angle, float top, float k, uint edge, float thick, string id)
    {
        float w = Math.Max(8f, size.x * k), h = Math.Max(8f, size.y * k), x = 4 + at_.x * k - w / 2f, y = top + at_.y * k - h / 2f;
        var t = TileFor(recipe);
        Add(new Box { Shape = Shape.Rect, X = x, Y = y, W = w, H = h, Color = Hex(hex), Alpha = 0.55f, Angle = angle });
        Item(x + 3, y + 3, w - 6, h - 6, PrinterTabs.ProductOf(recipe) ?? t?.Picture, null, 1f, angle);
        Add(new Box { Shape = Shape.Frame, X = x, Y = y, W = w, H = h, Color = edge, Size = thick, Angle = angle });
        var z = Hit(x, y, w, h, id ?? "bed:" + x + "/" + y, t?.Name);
        z.Angle = angle;
        z.Item = PrinterTabs.ProductOf(recipe) ?? t?.Picture;
        return z;
    }

    static void SideRow(float y, float w, string id, PrinterData.Tile t, string mark, Action click)
    {
        Rect(0, y, w, 32, id != null && Hot == id ? HoverBg : RowBg);
        Picture(2, y + 2, 46, 28, t?.Picture, t?.Nodes);
        Text(54, y, w - 54 - Wide(mark, 13f) - 12, 32, t?.Name ?? "Unknown part", 13f, Ink);
        Text(w - 60, y, 54, 32, mark, id != null ? 16f : 12f, id != null ? Accent : Second, 2);
        if (id != null) Hit(0, y, w, 32, id, t?.Name, click);
    }

    public static bool Typing;
    public static readonly float[] SearchBox = { 30f, 40f, 140f, 30f };
    public static bool ShowsSearch => Page == "print";
    public static string SearchText => Uses != null ? "" : Query;
    public static bool KeepsSlots => Page == "plate";

    static void Area(int layer, float x, float y, float w, float h, float scrolled)
    {
        var l = Layers[at = layer];
        (l.X, l.Y, l.W, l.H) = (x, y, w, h);
        (cutTop, cutBottom) = (scrolled, scrolled + h);
    }

    static void Scrollbar(int layer, ref float s, float tall, string id)
    {
        var l = Layers[layer];
        var most = Math.Max(0f, tall - l.H);
        s = Math.Clamp(s, 0f, most);
        at = Base; (cutTop, cutBottom) = (0f, Height);
        if (most <= 0f) return;
        float h = Math.Max(24f, l.H * l.H / tall), y = l.Y + (l.H - h) * s / most, from = s;
        if (layer == Queue) { at = Top; }
        Rect(l.X + l.W + (layer == Queue ? -3f : 1f), y, 5f - (layer == Queue ? 2f : 0f), h, Hot == id ? FaceEdge : Edge);
        Hit(l.X + l.W - (layer == Queue ? 3f : 1f), y, 8f, h, id).Grab = (gx, gy) => (mx, my) => SetScroll(layer, Math.Clamp(from + (my - gy) * most / (l.H - h), 0f, most));
        at = Base;
    }

    static void SetScroll(int layer, float v) { if (layer == List) scroll = v; else if (layer == Queue) queueScroll = v; else sideScroll = v; }
    public static float ScrollOf(int layer) => layer == List ? scroll : layer == Queue ? queueScroll : layer == Side ? sideScroll : 0f;

    public static (string text, bool bad) Message()
    {
        if (said != null) return (said, true);
        if (quiet != PrinterData.Revision)
        {
            if (PrinterData.Error != null) return (PrinterData.Error, true);
            if (PrinterData.JustBought > 0) return ("Bought " + PrinterData.JustBought, false);
        }
        if (!PrinterData.Ready) return (null, false);
        if (PrinterData.ActiveMax > 0 && PrinterData.Paused)
            return (PrinterData.Powered ? "Printing paused" : "Generator off · Printing paused", true);
        if (!PrinterData.Powered && PrinterData.ActiveMax > 0)
        {
            var rate = PrinterData.Rate * 100d;
            var percent = rate < 0.1d ? "<0.1%" : rate.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "%";
            return ("Generator off · " + percent + " speed", true);
        }
        if (PrinterData.StashFull) return ("Stash full", true);
        return ListFull ? ("List full", true) : (null, false);
    }

    public static void Draw()
    {
        for (var i = 0; i < 2; i++) { var was = (scroll, queueScroll, sideScroll); DrawAll(); if (was == (scroll, queueScroll, sideScroll)) break; }
    }

    static void DrawAll()
    {
        foreach (var l in Layers) { l.Boxes.Clear(); l.X = l.Y = l.W = l.H = 0f; }
        Zones.Clear();
        (Layers[Base].W, Layers[Base].H) = (Layers[Top].W, Layers[Top].H) = (Width, Height);
        at = Base; (cutTop, cutBottom) = (0f, Height);
        Rect(0, 0, Width, Height, Panel, 0.96f);
        if (Page == "recycle" && PrinterData.Level < 4) Page = "print";
        var x = 4f;
        foreach (var (id, label) in new[] { ("print", "PRINT"), ("recycle", "RECYCLE"), ("plate", "PLATE & SPOOLS") })
        {
            var gate = id == "recycle" ? 4 : 0;
            var shut = PrinterData.Level < gate;
            var w = Wide(label, 15f) + 28f + (shut ? 26f : 0f);
            var on = Page == id || Page == "workshop" && id == "print";
            Rect(x, 4, w, 30, on ? On : !shut && Hot == "page:" + id ? HoverBg : RowBg);
            Text(x + 14, 4, w, 30, label, 15f, on ? OnInk : shut ? Dim : Ink);
            if (shut) { Icon("lock", x + w - 32, 13, Dim, 12f); Text(x + w - 18, 4, 14, 30, gate.ToString(), 13f, Dim); }
            Hit(x, 4, w, 30, "page:" + id, shut ? "Printer level " + gate : id == "plate" ? "Plate and spools" : null, shut ? () => { } : () => { if (Page != id) { Page = id; scroll = sideScroll = 0f; Open = null; } });
            x += w + 2f;
        }
        var money = Rub(PrinterData.Roubles);
        var mw = Wide(money, 15f);
        Text(894 - mw - 4, 4, mw + 4, 30, money, 15f, Accent);
        Hit(894 - mw - 4, 4, mw + 4, 30, "money", "Rubles in the stash");
        var (say, bad) = Message();
        if (say != null)
        {
            Icon(bad ? "warn" : "tick", x + 14, 12, bad ? Bad : Good);
            Text(x + 32, 4, 894 - mw - 16 - x - 32, 30, say, 14f, bad ? Bad : Good);
            Hit(x + 14, 4, 894 - mw - 16 - x - 14, 30, "message", say);
        }
        if (Page == "workshop") WorkshopPage(); else if (Page == "print") PrintPage(); else if (Page == "recycle") RecyclePage(); else PlatePage();
        at = Base; (cutTop, cutBottom) = (0f, Height);
        Rail();

        at = Top; (cutTop, cutBottom) = (0f, Height);
        if (Pop != null && PrinterData.Tiles.FirstOrDefault(t => t.Id == Pop) is { } of)
        {
            float w = Counts.Length * 36f + 4f, px = Math.Min(popX - w + 34f, Width - w - 4f), py = Math.Min(popY + 2f, Height - 44f);
            Rect(px, py, w, 40, Panel); Frame(px, py, w, 40, FaceEdge);
            for (var i = 0; i < Counts.Length; i++)
            {
                var n = Counts[i]; var id = "set:" + n; var on = CountOf(of) == n;
                Rect(px + 4 + i * 36, py + 4, 32, 32, on ? On : Hot == id ? HoverBg : Face);
                Text(px + 4 + i * 36, py + 4, 32, 32, n.ToString(), 14f, on ? OnInk : Ink, 1);
                Hit(px + 4 + i * 36, py + 4, 32, 32, id, null, () => { counts[of.Id] = n; Pop = null; });
            }
        }
        if (Hover != null && mover == null && Zones.LastOrDefault(z => z.Id == Hover) is { Tip: { Length: > 0 } tip } hz)
        {
            var l = Layers[hz.Layer];
            float hx = l.X + hz.X, hy = l.Y + hz.Y - ScrollOf(hz.Layer), w = Math.Min(Wide(tip, 13f) + 16f, 520f);
            var lines = Wrap(tip, 504f, 13f);
            var h = lines.Count * 17f + 7f;
            var ty = hy + hz.H + 4f;
            if (ty + h > Height - 2f) ty = Math.Max(2f, hy - h - 4f);
            hx = Math.Clamp(hx, 4f, Width - w - 4f);
            Rect(hx, ty, w, h, 0x050606, 0.97f); Frame(hx, ty, w, h, Edge);
            for (var i = 0; i < lines.Count; i++) Text(hx + 8, ty + 3 + i * 17f, w - 10, 17, lines[i], 13f, Ink);
        }
    }

    static List<string> Wrap(string s, float width, float size)
    {
        var lines = new List<string> { "" };
        foreach (var w in s.Split(' '))
        {
            var with = lines[^1] == "" ? w : lines[^1] + " " + w;
            if (lines[^1] != "" && Measure(with, size) > width) lines.Add(w); else lines[^1] = with;
        }
        return lines;
    }

    static Zone down;
    static Action<float, float> mover;
    static float downX, downY, lastClick = -9f;
    static string lastZone;
    static bool moved;

    static bool Inside(Zone z, float x, float y)
    {
        var l = Layers[z.Layer];
        return x >= l.X && y >= l.Y && x < l.X + l.W && y < l.Y + l.H && z.Contains(x - l.X, y - l.Y + ScrollOf(z.Layer));
    }

    static Zone ZoneAt(float x, float y, Func<Zone, bool> which = null)
    {
        Zone best = null;
        foreach (var z in Zones) if ((best == null || z.Layer >= best.Layer) && (which == null || which(z)) && Inside(z, x, y)) best = z;
        return best;
    }

    public static bool Move(float x, float y)
    {
        if (mover != null)
        {
            if (!moved && Math.Abs(x - downX) + Math.Abs(y - downY) < 3f) return false;
            moved = true;
            mover(x, y);
            return true;
        }
        var (id, hot) = (ZoneAt(x, y, z => z.Tip != null || z.Click != null || z.Grab != null)?.Id, Live(x, y)?.Id);
        if (id == Hover && hot == Hot) return false;
        (Hover, Hot) = (id, hot);
        return true;
    }

    public static bool Leave() { var had = Hover != null || Hot != null; if (mover == null) Hover = Hot = null; return had; }

    static Zone Live(float x, float y) => ZoneAt(x, y, z => z.Click != null || z.Grab != null);

    public static bool Down(float x, float y)
    {
        (down, downX, downY, moved) = (Live(x, y), x, y, false);
        mover = down?.Grab?.Invoke(x, y);
        return mover != null;
    }

    public static bool Up(float x, float y)
    {
        var (from, dragged) = (down, mover != null && moved);
        (down, mover) = (null, null);
        if (dragged) { lastZone = null; return true; }
        var z = Live(x, y);
        if (z == null || from == null || z.Id != from.Id) { var had = Pop != null; Pop = null; return had; }
        Click(z);
        return true;
    }

    static void Click(Zone z)
    {
        said = null;
        quiet = PrinterData.Busy ? -1 : PrinterData.Revision;
        if (Pop != null && !z.Id.StartsWith("count:") && !z.Id.StartsWith("set:")) Pop = null;
        var twice = z.Id == lastZone && Clock() - lastClick < 0.4f;
        (lastZone, lastClick) = (twice ? null : z.Id, Clock());
        if (twice && z.Twice != null) z.Twice(); else z.Click?.Invoke();
    }

    public static string RightClick(float x, float y)
    {
        if (ZoneAt(x, y, z => z.Right != null) is { } own) { own.Right(); return ""; }
        return ZoneAt(x, y, z => z.Item != null)?.Item;
    }

    public static bool Wheel(float x, float y, int up)
    {
        if (Live(x, y) is { Wheel: not null } z) { z.Wheel(up); return true; }
        foreach (var layer in new[] { List, Queue, Side })
        {
            var l = Layers[layer];
            if (l.W <= 0 || x < l.X || y < l.Y || x >= l.X + l.W + 8f || y >= l.Y + l.H) continue;
            SetScroll(layer, Math.Max(0f, ScrollOf(layer) - up * 60f));
            Pop = null;
            return true;
        }
        return false;
    }

    public static void Type(string q)
    {
        if (q == Query) return;
        (Query, Uses, Mark, Open, Pop, scroll, said) = (q ?? "", q == "" ? Uses : null, 0, null, null, 0f, null);
    }

    public static bool Tap(string id, bool right = false)
    {
        Draw();
        var z = Zones.LastOrDefault(o => o.Id == id);
        if (z == null) return false;
        if (right) z.Right?.Invoke(); else Click(z);
        Draw();
        return true;
    }

    public static bool Key(string key)
    {
        if (key == "R")
        {
            if (Page != "plate" || !ByHand) return false;
            var i = Hover != null && Hover.StartsWith("on:") ? int.Parse(Hover.Substring(3)) : picked;
            if (i < 0 || i >= PrinterTabs.Plate.Count) return false;
            PrinterTabs.Turn(i, 90f);
            return true;
        }
        if (key == "Escape")
        {
            if (Page == "workshop") { Workshop(false); return true; }
            if (Pop != null) Pop = null;
            else if (Searching) { Query = ""; Uses = null; Mark = 0; scroll = 0; }
            else if (Open != null) Open = null;
            else return false;
            return true;
        }
        if (Page != "print" || Uses != null || !Searching) return false;
        if (key is "Up" or "Down")
        {
            Mark = Math.Max(0, Mark + (key == "Up" ? -1 : 1));
            Draw();
            if (Layers[List].Boxes.FirstOrDefault(b => b.Shape == Shape.Frame && b.W == RowW && b.Color == Accent) is { } f)
            {
                if (f.Y < scroll) scroll = f.Y; else if (f.Y + f.H > scroll + Layers[List].H) scroll = f.Y + f.H - Layers[List].H;
            }
            else scroll += key == "Up" ? -82f : 82f;
            return true;
        }
        if (key != "Enter") return false;
        var found = Found(out var q);
        if (found.Count == 0) return false;
        var t = found[Math.Clamp(Mark, 0, found.Count - 1)];
        var once = Once(t, q.color);
        var n = q.count > 0 ? q.count : CountOf(t);
        said = null;
        if (Why(t, ShopOf(t, n, once, q.count > 0), once, out _) is { } why) { said = RowLevelHint(t, once, why) ?? (why[0] + why.Substring(1).ToLowerInvariant()); return true; }
        if (PrinterData.Busy) return true;
        Print(t, n, once);
        if (said == null) Query = "";
        return true;
    }
    static readonly Dictionary<string, (float wide, string shape)> Shapes = new Dictionary<string, (float, string)>
    {
        ["weight"] = (1.3f, "f3.6,5.2 9.4,5.2 11.2,11.5 1.8,11.5|o6.5,3.1,1.6"), ["clock"] = (1.3f, "o6.5,6.5,5|6.5,3.6 6.5,6.7 8.7,8"), ["tick"] = (2f, "2.5,6.8 5.4,9.7 10.6,3.7"),
        ["lock"] = (1.5f, "2.8,6 10.2,6 10.2,11.4 2.8,11.4 2.8,6|4.4,6 4.4,4.2|a6.5,4.2,2.1,180,360|8.6,4.2 8.6,6"), ["cart"] = (1.4f, "1,2 2.8,2 4.4,8 9.8,8 11.2,3.6 3.4,3.6|o5,10.6,.8|o9.2,10.6,.8"),
        ["quest"] = (2f, "6.5,1.4 6.5,7.6|6.5,10 6.5,11.6"), ["bag"] = (1.1f, "2.8,5.6 2.8,11.8 10.2,11.8 10.2,5.6|a6.5,5.6,3.7,180,360|5,1.9 5,.8 8,.8 8,1.9|4.6,7.6 8.4,7.6 8.4,10 4.6,10 4.6,7.6"),
        ["again"] = (1.5f, "a6.5,6.5,4.3,0,310|9.6,.9 9.6,3.5 7,3.5"), ["box"] = (1.1f, "1.8,4.2 6.5,2 11.2,4.2 11.2,9.2 6.5,11.4 1.8,9.2 1.8,4.2 6.5,6.3 11.2,4.2|6.5,6.3 6.5,11.3"),
        ["x"] = (1.5f, "3,3 10,10|10,3 3,10"), ["up"] = (1.5f, "2.5,8.5 6.5,4.5 10.5,8.5"), ["star"] = (0.1f, "f6.5,1 8.1,4.6 12,5 9.1,7.6 9.9,11.5 6.5,9.5 3.1,11.5 3.9,7.6 1,5 4.9,4.6"),
        ["warn"] = (1.3f, "6.5,1.2 12.2,11.5 .8,11.5 6.5,1.2|6.5,5 6.5,8.2|6.5,9.4 6.5,10.4"), ["search"] = (1.3f, "o5.5,5.5,3.6|8.3,8.3 12,12"), ["right"] = (1.4f, "2,6.5 11,6.5|7.5,3 11,6.5 7.5,10"),
    };
    static readonly Dictionary<string, List<(bool filled, float[] p)>> lines = new Dictionary<string, List<(bool, float[])>>();

    public static float IconAt(string name, float x, float y, float soft)
    {
        if (!lines.TryGetValue(name, out var all))
        {
            lines[name] = all = new List<(bool, float[])>();
            foreach (var s in Shapes[name].shape.Split('|'))
            {
                var kind = char.IsLetter(s[0]) ? s[0] : ' ';
                var n = (kind == ' ' ? s : s.Substring(1)).Split(' ', ',').Select(v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                if (kind is 'o' or 'a')
                {
                    float from = kind == 'a' ? n[3] : 0f, to = kind == 'a' ? n[4] : 360f;
                    var arc = new List<float>();
                    for (var i = 0; i <= 32; i++) { var a = (from + (to - from) * i / 32f) * MathF.PI / 180f; arc.Add(n[0] + n[2] * MathF.Cos(a)); arc.Add(n[1] + n[2] * MathF.Sin(a)); }
                    n = arc.ToArray();
                }
                all.Add((kind == 'f', n));
            }
        }
        var ink = 0f;
        foreach (var (filled, p) in all)
        {
            var far = float.MaxValue; var inside = false; var count = p.Length / 2;
            for (var i = 0; i < (filled ? count : count - 1); i++)
            {
                int a = i * 2, b = (i + 1) % count * 2;
                float dx = p[b] - p[a], dy = p[b + 1] - p[a + 1], t = Math.Clamp(((x - p[a]) * dx + (y - p[a + 1]) * dy) / Math.Max(1e-6f, dx * dx + dy * dy), 0f, 1f);
                float ex = x - p[a] - dx * t, ey = y - p[a + 1] - dy * t;
                far = Math.Min(far, MathF.Sqrt(ex * ex + ey * ey));
                if (filled && p[a + 1] > y != p[b + 1] > y && x < dx * (y - p[a + 1]) / dy + p[a]) inside = !inside;
            }
            var edge = filled ? inside ? far : -far : Shapes[name].wide / 2f - far;
            ink = Math.Max(ink, Math.Clamp(edge / soft + 0.5f, 0f, 1f));
        }
        return ink;
    }
}

static class PrinterMenuView
{
    sealed class Slot
    {
        public GameObject go; public RectTransform rect; public UnityEngine.UI.Image img; public TMPro.TextMeshProUGUI text;
        public float x = float.NaN, y, w, h, angle, size = -1f, alpha = -1f; public uint color; public string said; public int align = -1; public bool shown = true, isText, slotReady; public Sprite sprite; public UnityEngine.UI.Image.Type type;
    }
    sealed class Picture { public Func<Sprite> sprite; }

    static ProductionPanel panel;
    static RectTransform root, board;
    static UnityEngine.UI.LayoutElement size;
    static TMPro.TMP_FontAsset font;
    static TMPro.TextMeshProUGUI probe;
    static TMPro.TMP_InputField input;
    static readonly RectTransform[] windows = new RectTransform[5], contents = new RectTransform[5];
    static readonly List<Slot>[] pools = { new List<Slot>(), new List<Slot>(), new List<Slot>(), new List<Slot>(), new List<Slot>() };
    static readonly List<GameObject> hidden = new List<GameObject>();
    static bool dirty, over;
    static int revision, plate, plate2, typedFrame = -9, usedFrame = -9;
    static float drawnAt, unit = 1f;
    static string typed = "";

    public static bool On => root != null;

    public static void Detach(ProductionPanel p)
    {
        if (p == null || p != panel) return;
        foreach (var g in hidden) if (g != null) g.SetActive(true);
        hidden.Clear();
        Shrink();
        if (root != null) UnityEngine.Object.Destroy(root.gameObject);
        root = board = null; input = null; probe = null; panel = null; over = false;
        foreach (var l in pools) l.Clear();
    }

    static RectTransform Node(string name, Transform parent)
    {
        var go = new GameObject(name, new Il2CppReferenceArray<Il2CppSystem.Type>(new[] { Il2CppType.Of<RectTransform>() }));
        go.layer = parent.gameObject.layer;
        go.transform.SetParent(parent, false);
        var r = (RectTransform)go.transform;
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(0f, 1f);
        r.anchoredPosition = Vector2.zero;
        return r;
    }

    public static void Attach(ProductionPanel p, TMPro.TMP_FontAsset f)
    {
        if (panel != null && panel != p) Detach(panel);
        Detach(p);
        foreach (var l in pools) l.Clear();
        hidden.Clear();
        over = false;
        (panel, font) = (p, f);
        pictures.Clear(); faces.Clear();
        root = Node("xicarus_menu", p._container);
        root.SetAsFirstSibling();
        size = root.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
        size.minWidth = size.preferredWidth = PrinterMenu.Width;
        board = Node("board", root);
        var ground = board.gameObject.AddComponent<UnityEngine.UI.Image>();
        ground.color = new Color(0, 0, 0, 0);
        ground.raycastTarget = true;
        for (var i = 0; i < 5; i++)
        {
            windows[i] = Node("layer" + i, board);
            if (i is > 0 and < 4) windows[i].gameObject.AddComponent<UnityEngine.UI.RectMask2D>();
            contents[i] = Node("content", windows[i]);
        }
        probe = Words(Node("probe", board));
        probe.gameObject.SetActive(false);
        Field();
        windows[4].SetAsLastSibling();
        board.gameObject.AddComponent<PrinterMenuHost>();
        var still = board.gameObject.AddComponent<UnityEngine.UI.ScrollRect>();
        still.content = Node("still", board);
        still.horizontal = still.vertical = still.inertia = false;
        still.scrollSensitivity = 0f;
        PrinterMenu.Reset();
        PrinterMenu.Measure = Measure;
        PrinterMenu.Now = () => DateTime.Now;
        PrinterMenu.Clock = () => Time.realtimeSinceStartup;
        PrinterMenu.Scraps = PrinterTabs.Scraps;
        (typed, dirty) = ("", true);
        fitOnResume = true;
        Fit();
    }

    static TMPro.TextMeshProUGUI Words(RectTransform r)
    {
        var t = r.gameObject.AddComponent<TMPro.TextMeshProUGUI>();
        if (font != null) t.font = font;
        t.raycastTarget = false;
        t.enableWordWrapping = false;
        t.richText = false;
        t.overflowMode = TMPro.TextOverflowModes.Ellipsis;
        return t;
    }

    static readonly Dictionary<string, float> widths = new Dictionary<string, float>();
    static float Measure(string s, float at)
    {
        if (probe == null || string.IsNullOrEmpty(s)) return 0f;
        if (widths.TryGetValue(s, out var w)) return w * at;
        if (widths.Count > 3000) widths.Clear();
        probe.fontSize = 100f;
        return (widths[s] = probe.GetPreferredValues(s).x / 100f) * at;
    }

    static void Field()
    {
        var b = PrinterMenu.SearchBox;
        var r = Node("search", board);
        r.gameObject.SetActive(false);
        r.anchoredPosition = new Vector2(b[0], -b[1]);
        r.sizeDelta = new Vector2(b[2], b[3]);
        var view = Node("view", r);
        (view.anchorMin, view.anchorMax, view.offsetMin, view.offsetMax) = (Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        view.gameObject.AddComponent<UnityEngine.UI.RectMask2D>();
        var line = Node("text", view);
        (line.anchorMin, line.anchorMax, line.offsetMin, line.offsetMax) = (Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var t = Words(line);
        t.overflowMode = TMPro.TextOverflowModes.Overflow;
        t.fontSize = 15f;
        t.alignment = TMPro.TextAlignmentOptions.MidlineLeft;
        t.color = Paint(0xE8E6D6, 1f);
        input = r.gameObject.AddComponent<TMPro.TMP_InputField>();
        input.textViewport = view;
        input.textComponent = t;
        input.fontAsset = t.font;
        input.pointSize = 15f;
        input.lineType = TMPro.TMP_InputField.LineType.SingleLine;
        input.richText = false;
        input.restoreOriginalTextOnEscape = false;
        input.customCaretColor = true;
        input.caretColor = Paint(0xD9C98A, 1f);
        input.selectionColor = Paint(0xD9C98A, 0.35f);
        input.characterLimit = 40;
        r.gameObject.SetActive(true);
    }

    static AreaScreenSubstrate window;
    static Vector2 wasAt, wasSize;
    static float wasMax, savedContent, forcedContent;
    static bool forcedHeight;
    static bool fittedSlots, measureSlots, fitOnResume;

    public static void Suspend(Transform sender)
    {
        if (board == null || sender != board) return;
        fitOnResume = true;
        Shrink();
        Over(false);
    }

    static void RestoreHeight()
    {
        if (!forcedHeight) return;
        forcedHeight = false;
        if (window == null || window._contentLayout == null) return;
        if (Mathf.Abs(window._contentLayout.preferredHeight - forcedContent) <= 0.5f)
            window._contentLayout.preferredHeight = savedContent;
    }

    static void Shrink()
    {
        RestoreHeight();
        if (window == null) { window = null; return; }
        var box = (RectTransform)window.transform;
        box.anchoredPosition = wasAt;
        box.sizeDelta = new Vector2(wasSize.x, box.sizeDelta.y);
        window._maxHeight = wasMax;
        window = null;
    }

    static void Fit()
    {
        void Hide(GameObject g, bool hide)
        {
            if (g == null) return;
            if (hide && g.activeSelf) { g.SetActive(false); if (!hidden.Contains(g)) hidden.Add(g); }
            else if (!hide && !g.activeSelf && hidden.Remove(g)) g.SetActive(true);
        }
        Hide(panel._header != null ? panel._header.gameObject : null, true);
        Hide(panel._searchInputField != null ? panel._searchInputField.gameObject : null, true);
        measureSlots = PrinterMenu.KeepsSlots && (!fittedSlots || fitOnResume);
        fittedSlots = PrinterMenu.KeepsSlots;
        fitOnResume = false;
        float spoolPanel = 0f;
        var beside = panel.transform.parent;
        for (var i = 0; beside != null && i < beside.childCount; i++)
        {
            var c = beside.GetChild(i);
            if (c == panel.transform) continue;
            if (c.GetComponent<FuelSupplyPanel>() != null)
            {
                Hide(c.gameObject, !PrinterMenu.KeepsSlots);
                if (PrinterMenu.KeepsSlots && c.gameObject.activeSelf && c.TryCast<RectTransform>() is { } spools)
                    spoolPanel += Mathf.Max(0f, spools.rect.height) + 8f;
            }
            else if (c.GetComponent<DescriptionPanel>() != null || c.GetComponent<BonusesPanel>() != null || c.GetComponent<GroupBonusPanel>() != null || c.GetComponent<BoostPanel>() != null) Hide(c.gameObject, true);
        }
        var screen = panel.GetComponentInParent<AreaScreenSubstrate>();
        var (scale, tall) = (1f, 630f);
        if (screen != null && screen.transform.parent is { } around && around.TryCast<RectTransform>() is { } space && space.rect.height > 100f)
        {
            var box = (RectTransform)screen.transform;
            if (window != screen) { Shrink(); (window, wasAt, wasSize, wasMax) = (screen, box.anchoredPosition, box.sizeDelta, screen._maxHeight); }
            float wide, content;
            (scale, tall, wide, content) = PrinterMenu.Fit(space.rect.width, space.rect.height, spoolPanel);
            if (box.sizeDelta.x != wide) box.sizeDelta = new Vector2(wide, box.sizeDelta.y);
            if (box.anchoredPosition.y != PrinterMenu.Margin) box.anchoredPosition = new Vector2(wasAt.x, PrinterMenu.Margin);
            screen._maxHeight = content;
            if (screen._contentLayout != null)
            {
                if (!forcedHeight) savedContent = screen._contentLayout.preferredHeight;
                forcedHeight = true;
                forcedContent = content;
                screen._contentLayout.preferredHeight = content;
            }
        }
        if (Mathf.Abs(tall - PrinterMenu.Height) > 1f || Mathf.Abs(size.minHeight - tall * scale) > 0.5f)
        {
            PrinterMenu.Height = tall;
            size.minHeight = size.preferredHeight = tall * scale;
            size.minWidth = size.preferredWidth = PrinterMenu.Width * scale;
            dirty = true;
        }
        board.sizeDelta = new Vector2(PrinterMenu.Width, tall);
        var room = root.rect.width;
        var by = room > 100f ? Mathf.Min(scale, room / PrinterMenu.Width) : scale;
        board.localScale = new Vector3(by, by, 1f);
        var canvas = root.GetComponentInParent<Canvas>();
        var px = (canvas != null ? canvas.rootCanvas.scaleFactor : 1f) * by;
        if (Mathf.Abs(px - unit) > 0.001f && px > 0.1f) { unit = px; dirty = true; foreach (var l in pools) foreach (var s in l) s.x = float.NaN; }
    }

    static bool Pointer(out float x, out float y)
    {
        (x, y) = (0f, 0f);
        var canvas = root.GetComponentInParent<Canvas>();
        var cam = canvas == null || canvas.rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.rootCanvas.worldCamera;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(board, Input.mousePosition, cam, out var l)) return false;
        (x, y) = (l.x, -l.y);
        return true;
    }

    static bool Typing => input != null && input.isFocused;

    public static void Frame()
    {
        if (root == null || panel == null) return;
        try
        {
            if (fitOnResume || measureSlots || fittedSlots != PrinterMenu.KeepsSlots || UnityEngine.Time.frameCount % 15 == 0)
            {
                Fit();
                if (waiting) dirty = true;
            }
            if (over && Pointer(out var x, out var y)) dirty |= PrinterMenu.Move(x, y);
            Keys();
            if (revision != PrinterData.Revision || plate != PrintView.CurrentPlate || plate2 != PrintView.PlateFor(2) || Time.realtimeSinceStartup - drawnAt > (PrinterMenu.Moving ? 0.04f : 1f)) dirty = true;
            if (!dirty) return;
            (dirty, revision, plate, plate2, drawnAt) = (false, PrinterData.Revision, PrintView.CurrentPlate, PrintView.PlateFor(2), Time.realtimeSinceStartup);
            Draw();
        }
        catch (Exception e) { dirty = false; drawnAt = Time.realtimeSinceStartup; if (Time.realtimeSinceStartup > warnAt) { warnAt = Time.realtimeSinceStartup + 10f; Plugin.Log.LogWarning("printer menu: " + e); } }
    }
    static float warnAt;

    static void Keys()
    {
        if (input == null) return;
        var shows = PrinterMenu.ShowsSearch;
        if (input.gameObject.activeSelf != shows) input.gameObject.SetActive(shows);
        if (Typing) typedFrame = UnityEngine.Time.frameCount;
        if (!shows) { if (Input.GetKeyDown(KeyCode.R) && over) dirty |= PrinterMenu.Key("R"); return; }
        if (input.text != typed) { typed = input.text; PrinterMenu.Type(typed); dirty = true; }
        else if (PrinterMenu.SearchText != typed) { typed = PrinterMenu.SearchText; input.SetTextWithoutNotify(typed); dirty = true; }
        if (PrinterMenu.Typing) { PrinterMenu.Typing = false; input.ActivateInputField(); }
        if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) { if (PrinterMenu.Key("Enter")) { usedFrame = UnityEngine.Time.frameCount; dirty = true; } }
        else if (Input.GetKeyDown(KeyCode.UpArrow)) dirty |= PrinterMenu.Key("Up");
        else if (Input.GetKeyDown(KeyCode.DownArrow)) dirty |= PrinterMenu.Key("Down");
        else if (over && !Typing && !Ours())
        {
            var s = new string((Input.inputString ?? "").Where(c => char.IsLetterOrDigit(c) || c == '.').ToArray());
            if (s == "" || Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.LeftAlt)) return;
            typed = PrinterMenu.SearchText + s;
            input.SetTextWithoutNotify(typed);
            PrinterMenu.Type(typed);
            input.ActivateInputField();
            input.MoveTextEnd(false);
            (dirty, usedFrame) = (true, UnityEngine.Time.frameCount);
        }
    }

    static bool Ours()
    {
        var sel = UnityEngine.EventSystems.EventSystem.current?.currentSelectedGameObject;
        return sel != null && sel != input.gameObject && (sel.GetComponent<TMPro.TMP_InputField>() != null || sel.GetComponent<UnityEngine.UI.InputField>() != null);
    }

    public static bool Takes(EFT.InputSystem.ECommand command)
    {
        if (root == null || !root.gameObject.activeInHierarchy) return false;
        var now = UnityEngine.Time.frameCount;
        var typing = Typing || now - typedFrame <= 1;
        if (command == EFT.InputSystem.ECommand.Escape)
        {
            var used = PrinterMenu.Key("Escape");
            if (used) dirty = true;
            if (Typing) input.DeactivateInputField();
            return used || typing;
        }
        return typing || now - usedFrame <= 1 || over;
    }

    public static void Over(bool on) { over = on; if (!on) dirty |= PrinterMenu.Leave(); }
    public static void Down() { if (Pointer(out var x, out var y)) dirty |= PrinterMenu.Down(x, y); }
    public static void Up() { if (Pointer(out var x, out var y)) dirty |= PrinterMenu.Up(x, y); }
    public static void Scroll(int up) { if (Pointer(out var x, out var y)) { dirty |= PrinterMenu.Wheel(x, y, up); PrinterMenu.Move(x, y); } }
    public static void Right(Vector2 at)
    {
        if (!Pointer(out var x, out var y)) return;
        var tpl = PrinterMenu.RightClick(x, y);
        dirty = true;
        if (string.IsNullOrEmpty(tpl)) return;
        var it = PrinterTabs.Sample(tpl);
        var ui = EFT.UI.ItemUiContext.Instance;
        if (it != null && ui != null) ui.ShowContextMenu(new EFT.InventoryLogic.DefaultItemContext(it, EFT.InventoryLogic.EItemViewType.Hideout), at);
    }

    static Color Paint(uint c, float a) => new Color((c >> 16 & 255) / 255f, (c >> 8 & 255) / 255f, (c & 255) / 255f, a);
    static float Snap(float v) => Mathf.Round(v * unit) / unit;

    static void Draw()
    {
        waiting = false;
        PrinterMenu.Draw();
        for (var i = 0; i < 5; i++)
        {
            var l = PrinterMenu.Layers[i];
            var pool = pools[i];
            Put(windows[i], l.X, l.Y, l.W, l.H);
            contents[i].anchoredPosition = new Vector2(0f, Snap(PrinterMenu.ScrollOf(i)));
            for (var k = 0; k < l.Boxes.Count; k++)
            {
                if (k == pool.Count) pool.Add(Make(contents[i]));
                Set(pool[k], l.Boxes[k]);
            }
            for (var k = l.Boxes.Count; k < pool.Count; k++) if (pool[k].shown) { pool[k].shown = false; pool[k].go.SetActive(false); }
        }
    }

    static void Put(RectTransform r, float x, float y, float w, float h)
    {
        r.anchoredPosition = new Vector2(Snap(x), -Snap(y));
        r.sizeDelta = new Vector2(Snap(x + w) - Snap(x), Snap(y + h) - Snap(y));
    }

    static Slot Make(RectTransform parent)
    {
        var r = Node("box", parent);
        var s = new Slot { go = r.gameObject, rect = r, img = r.gameObject.AddComponent<UnityEngine.UI.Image>() };
        s.img.raycastTarget = false;
        return s;
    }

    static void Set(Slot s, PrinterMenu.Box b)
    {
        if (!s.shown) { s.shown = true; s.go.SetActive(true); }
        if (s.x != b.X || s.y != b.Y || s.w != b.W || s.h != b.H || s.angle != b.Angle)
        {
            (s.x, s.y, s.w, s.h, s.angle) = (b.X, b.Y, b.W, b.H, b.Angle);
            if (b.Angle == 0f) { s.rect.pivot = new Vector2(0f, 1f); s.rect.localEulerAngles = Vector3.zero; Put(s.rect, b.X, b.Y, b.W, b.H); }
            else
            {
                s.rect.pivot = new Vector2(0.5f, 0.5f);
                s.rect.anchoredPosition = new Vector2(b.X + b.W / 2f, -b.Y - b.H / 2f);
                s.rect.sizeDelta = new Vector2(b.W, b.H);
                s.rect.localEulerAngles = new Vector3(0f, 0f, -b.Angle);
            }
        }
        var text = b.Shape == PrinterMenu.Shape.Text;
        if (!s.slotReady || s.isText != text)
        {
            (s.slotReady, s.isText) = (true, text);
            s.img.enabled = !text;
            if (text && s.text == null)
            {
                var r = Node("text", s.rect);
                (r.anchorMin, r.anchorMax, r.offsetMin, r.offsetMax) = (Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                s.text = Words(r);
            }
            if (s.text != null) s.text.enabled = text;
            (s.color, s.alpha) = (0, -1f);
        }
        if (text)
        {
            if (s.size != b.Size) s.text.fontSize = s.size = b.Size;
            if (s.align != b.Align) { s.align = b.Align; s.text.alignment = b.Align == 0 ? TMPro.TextAlignmentOptions.MidlineLeft : b.Align == 1 ? TMPro.TextAlignmentOptions.Midline : TMPro.TextAlignmentOptions.MidlineRight; }
            if (s.said != b.Text) s.text.text = s.said = b.Text;
            if (s.color != b.Color || s.alpha != b.Alpha) { (s.color, s.alpha) = (b.Color, b.Alpha); s.text.color = Paint(b.Color, b.Alpha); }
            return;
        }
        Sprite sprite = null;
        var type = UnityEngine.UI.Image.Type.Simple;
        uint color = b.Color; var alpha = b.Alpha; var keep = false;
        switch (b.Shape)
        {
            case PrinterMenu.Shape.Frame: sprite = Border(Mathf.Max(1, Mathf.RoundToInt(b.Size * unit))); type = UnityEngine.UI.Image.Type.Sliced; break;
            case PrinterMenu.Shape.Dash: sprite = Dashes(b.W, b.H); break;
            case PrinterMenu.Shape.Icon: sprite = Icon(b.Text); break;
            case PrinterMenu.Shape.Item: sprite = Of(b); (color, keep) = (0xFFFFFF, true); if (sprite == null) alpha = 0f; break;
            case PrinterMenu.Shape.Trader: sprite = Face(b.Text); (color, keep) = (0xFFFFFF, true); if (sprite == null) alpha = 0f; break;
        }
        if (s.sprite != sprite || s.type != type) { s.sprite = sprite; s.type = type; s.img.sprite = sprite; s.img.type = type; }
        if (s.img.preserveAspect != keep) s.img.preserveAspect = keep;
        if (s.color != color || s.alpha != alpha) { (s.color, s.alpha) = (color, alpha); s.img.color = Paint(color, alpha); }
    }

    static readonly Dictionary<string, Sprite> drawn = new Dictionary<string, Sprite>();
    static readonly Dictionary<string, Picture> pictures = new Dictionary<string, Picture>();
    static readonly Dictionary<string, UnityEngine.UI.Image> faces = new Dictionary<string, UnityEngine.UI.Image>();
    static bool waiting;

    static Sprite Made(string key, int w, int h, float perUnit, Vector4 border, Func<int, int, float> alpha)
    {
        if (drawn.TryGetValue(key, out var s) && s != null) return s;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = border == Vector4.zero ? FilterMode.Bilinear : FilterMode.Point };
        var px = new Color32[w * h];
        for (var y = 0; y < h; y++) for (var x = 0; x < w; x++) px[(h - 1 - y) * w + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(255f * Mathf.Clamp01(alpha(x, y))));
        tex.SetPixels32(px);
        tex.Apply(false, false);
        s = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), perUnit, 0, SpriteMeshType.FullRect, border);
        s.hideFlags = HideFlags.HideAndDontSave;
        return drawn[key] = s;
    }

    static Sprite Border(int thick)
    {
        var n = thick * 2 + 2;
        return Made($"frame{thick}/{unit}", n, n, 100f * unit, new Vector4(thick, thick, thick, thick), (x, y) => x < thick || y < thick || x >= n - thick || y >= n - thick ? 1f : 0f);
    }

    static Sprite Dashes(float w, float h)
    {
        int pw = Mathf.Max(4, Mathf.RoundToInt(w * unit)), ph = Mathf.Max(4, Mathf.RoundToInt(h * unit)), t = Mathf.Max(1, Mathf.RoundToInt(unit));
        float dash = 4f * unit, step = 7f * unit;
        return Made($"dash{pw}x{ph}", pw, ph, 100f, Vector4.zero, (x, y) => (y < t || y >= ph - t) && x % step < dash || (x < t || x >= pw - t) && y % step < dash ? 1f : 0f);
    }

    static Sprite Icon(string name) => Made("icon " + name, 52, 52, 100f, Vector4.zero, (x, y) => PrinterMenu.IconAt(name, (x + 0.5f) / 4f, (y + 0.5f) / 4f, 0.25f));

    static Sprite Of(PrinterMenu.Box b)
    {
        var key = b.Nodes == null ? b.Text : string.Join(",", b.Nodes.Select(n => n.Template + n.Parent + (n.Spools == null ? "" : string.Join("+", n.Spools))));
        if (key == null) return null;
        if (!pictures.TryGetValue(key, out var p))
        {
            pictures[key] = p = new Picture();
            try
            {
                var it = PrinterData.PictureOf(b.Nodes ?? new List<PrinterData.Node> { new PrinterData.Node { Template = b.Text, Parent = -1 } }, b.Text);
                if (it != null)
                {
                    var icon = EFT.UI.DragAndDrop.ItemViewFactory.LoadItemIcon(it, 1, false);
                    p.sprite = () => icon.Sprite;
                    void Arrived() => dirty = true;
                    icon.Changed.Subscribe(Arrived);
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("printer menu picture: " + e.Message); }
        }
        return p.sprite?.Invoke();
    }

    static Sprite Face(string trader)
    {
        if (trader == null) return null;
        if (!faces.TryGetValue(trader, out var img) || img == null)
        {
            var r = Node("face", board);
            faces[trader] = img = r.gameObject.AddComponent<UnityEngine.UI.Image>();
            img.enabled = false;
            img.raycastTarget = false;
            try { Comfort.Common.Singleton<GlobalConfiguration>.Instance.TradersSettings[new EFT.MongoID(trader)].GetAndAssignAvatar(img, Il2CppSystem.Threading.CancellationToken.None); }
            catch (Exception e) { Plugin.Log.LogWarning("printer menu portrait: " + e.Message); }
        }
        if (img.sprite == null) waiting = true;
        return img.sprite;
    }
}

class PrinterMenuHost : MonoBehaviour
{
    public PrinterMenuHost(IntPtr ptr) : base(ptr) { }

    bool on, held;
    Il2CppSystem.Collections.Generic.List<UnityEngine.EventSystems.RaycastResult> hits;
    void Update()
    {
        try { Mouse(); } catch (Exception e) { if (Time.realtimeSinceStartup > warnAt) { warnAt = Time.realtimeSinceStartup + 10f; Plugin.Log.LogWarning("printer menu, mouse: " + e); } }
        PrinterMenuView.Frame();
    }
    static float warnAt;
    void Mouse()
    {
        var es = UnityEngine.EventSystems.EventSystem.current;
        var over = false; var at = (Vector2)Input.mousePosition;
        if (es != null)
        {
            hits ??= new Il2CppSystem.Collections.Generic.List<UnityEngine.EventSystems.RaycastResult>();
            hits.Clear();
            es.RaycastAll(new UnityEngine.EventSystems.PointerEventData(es) { position = at }, hits);
            over = hits.Count > 0 && hits[0].gameObject != null && hits[0].gameObject.transform.IsChildOf(transform);
        }
        if (over != on) { on = over; PrinterMenuView.Over(on); }
        if (on && Input.GetMouseButtonDown(0)) { held = true; PrinterMenuView.Down(); }
        if (held && Input.GetMouseButtonUp(0)) { held = false; PrinterMenuView.Up(); }
        if (on && Input.GetMouseButtonUp(1)) PrinterMenuView.Right(at);
        var wheel = Input.mouseScrollDelta.y;
        if (on && Mathf.Abs(wheel) > 0.01f) PrinterMenuView.Scroll(wheel > 0f ? 1 : -1);
    }
    void OnDisable() { on = held = false; PrinterMenuView.Suspend(transform); }
}

sealed class PrinterMenuKeys : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() => AccessTools.Method(typeof(HideoutScreenOverlay), nameof(HideoutScreenOverlay.TranslateCommand));

    [PatchPrefix]
    static bool Prefix(EFT.InputSystem.ECommand __0, ref EFT.InputSystem.InputNode.ETranslateResult __result)
    {
        if (!PrinterMenuView.Takes(__0)) return true;
        __result = EFT.InputSystem.InputNode.ETranslateResult.Block;
        return false;
    }
}

sealed class PrinterTabsPatch : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() => AccessTools.Method(typeof(ProductionPanel), nameof(ProductionPanel.ShowContents));

    [PatchPostfix]
    static void Postfix(ProductionPanel __instance, NativeTask __result)
    {
        PrinterTabs.Detach(__instance);
        if (!PrinterTabs.Is(__instance)) return;
        try { PrinterTabs.Attach(__instance); } catch (Exception e) { Plugin.Log.LogWarning("printer menu: " + e.Message); }
        if (__result != null) Plugin.Run(After(__result, __instance));
    }

    static IEnumerator After(NativeTask shown, ProductionPanel p)
    {
        while (p != null && !shown.IsCompleted) yield return null;
        if (p != null && !shown.IsFaulted && !shown.IsCanceled && PrinterTabs.Is(p)) PrinterTabs.Attach(p);
    }
}

sealed class PrinterRowPatch : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() => AccessTools.Method(typeof(ProduceView), nameof(ProduceView.Show), new Type[] { typeof(EFT.UI.ItemUiContext), typeof(InventoryController), typeof(ProductionScheme), typeof(ItemsProducerBase), typeof(Il2CppSystem.Action<string>), typeof(Il2CppSystem.Action<string>), typeof(bool) });

    [PatchPostfix]
    static void Postfix(ProduceView __instance, ProductionScheme scheme)
    {
        if (PrinterTabs.Hides(__instance, scheme)) __instance.gameObject.SetActive(false);
    }
}

sealed class PrinterSchemesPatch : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() => AccessTools.Method(typeof(ProductionPanel), "GetSortedSchemes");

    [PatchPostfix]
    static void Postfix(ProductionPanel __instance, ref Il2CppSystem.Collections.Generic.IEnumerable<ProductionScheme> __result)
    {
        if (__result == null || !PrinterTabs.Is(__instance)) return;
        var kept = new Il2CppSystem.Collections.Generic.List<ProductionScheme>();
        foreach (var sch in __result) if (PrinterTabs.Keeps(__instance, sch)) kept.Add(sch);
        __result = kept.Cast<Il2CppSystem.Collections.Generic.IEnumerable<ProductionScheme>>();
    }
}

sealed class PrinterSearchPatch : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() => AccessTools.Method(typeof(ProductionPanel), nameof(ProductionPanel.Search));

    [PatchPrefix]
    static bool Prefix(ProductionPanel __instance, string value)
    {
        if (!PrinterTabs.Is(__instance)) return true;
        PrinterTabs.Search(value);
        return false;
    }
}

public class TmagState : MonoBehaviour
{
    public TmagState(IntPtr ptr) : base(ptr) { }

    public int Count = -1;
    public IntPtr Mag;
    public int Mask;
    public float CheckAt, RetryAt;
    public SpringMagazineVisual Visual;
    public MagazineInHandsVisualController Owner;
    public void LateUpdate() { TmagFollower.Tick(this); }
    public void OnEnable() { Count = -1; Mag = IntPtr.Zero; CheckAt = RetryAt = 0f; SpringPending = false; }
    public void OnDestroy() { try { TmagFollower.Release(this); } catch (Exception) { } }
    public Transform Spring;
    public bool SpringPending;
}

static class TmagTune
{
    static readonly Dictionary<string, List<Material>> mats = new Dictionary<string, List<Material>>();
    static readonly HashSet<int> seenObjects = new HashSet<int>();
    public static string FilePath => System.IO.Path.Combine(Plugin.Dir, "tmag_tune.json");
    static DateTime stamp;
    static float next;
    static Newtonsoft.Json.Linq.JObject cfg;
    public static int Count => mats.Values.Sum(l => l.Count);

    public static void Seen(GameObject go, bool force = false)
    {
        if (go == null || (!seenObjects.Add(go.GetInstanceID()) && !force)) return;
        var added = new List<string>();
        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            foreach (var m in r.sharedMaterials)
            {
                if (m == null) continue;
                var key = m.name.Replace(" (Instance)", "");
                if (!mats.TryGetValue(key, out var l)) mats[key] = l = new List<Material>();
                if (!l.Contains(m)) { l.Add(m); added.Add(key); }
            }
        if (added.Count == 0) return;

        if (cfg == null && System.IO.File.Exists(FilePath)) Load();
        else if (cfg != null) Apply();
    }

    public static void Tick()
    {
        if (mats.Count == 0 || Time.realtimeSinceStartup < next) return;
        next = Time.realtimeSinceStartup + 1f;
        if (!System.IO.File.Exists(FilePath)) return;
        if (System.IO.File.GetLastWriteTimeUtc(FilePath) != stamp) Load();
    }

    static void Load()
    {
        try
        {
            stamp = System.IO.File.GetLastWriteTimeUtc(FilePath);
            cfg = Newtonsoft.Json.Linq.JObject.Parse(System.IO.File.ReadAllText(FilePath));
            Apply();
            Plugin.Log.LogInfo($"tmag tune: applied to {Count} material(s)");
        }
        catch (Exception e) { Plugin.Log.LogWarning("tmag tune: " + e.Message); }
    }

    static void Apply()
    {
        foreach (var sec in cfg.Properties())
        {
            if (!mats.TryGetValue(sec.Name, out var list) || !(sec.Value is Newtonsoft.Json.Linq.JObject vals)) continue;
            foreach (var m in list)
            {
                if (m == null) continue;
                foreach (var kv in vals.Properties())
                {
                    try
                    {
                        if (kv.Name == "shader") continue;
                        if (kv.Name == "renderQueue") { m.renderQueue = (int)kv.Value; continue; }
                        if (kv.Name == "keywords")
                        {
                            foreach (var k in m.shaderKeywords.ToArray()) m.DisableKeyword(k);
                            foreach (var k in kv.Value) m.EnableKeyword((string)k);
                            continue;
                        }
                        if (!m.HasProperty(kv.Name)) continue;
                        if (kv.Value is Newtonsoft.Json.Linq.JArray a && a.Count >= 3)
                        {
                            var i = m.shader.FindPropertyIndex(kv.Name);
                            var v = new Vector4((float)a[0], (float)a[1], (float)a[2], a.Count > 3 ? (float)a[3] : 1f);
                            if (i >= 0 && m.shader.GetPropertyType(i) == UnityEngine.Rendering.ShaderPropertyType.Vector) m.SetVector(kv.Name, v);
                            else m.SetColor(kv.Name, new Color(v.x, v.y, v.z, v.w));
                        }
                        else if (kv.Value.Type == Newtonsoft.Json.Linq.JTokenType.Float || kv.Value.Type == Newtonsoft.Json.Linq.JTokenType.Integer)
                            m.SetFloat(kv.Name, (float)kv.Value);
                    }
                    catch (Exception e) { Plugin.Log.LogWarning($"tmag tune: {sec.Name}.{kv.Name}: {e.Message}"); }
                }
            }
        }
    }

}

sealed class TmagGlance : ModulePatch
{
    internal const string Tpl = "236f37567a86f5e1c7e1a3ce";
    const int Hidden = 10;
    static int faults;

    protected override System.Reflection.MethodBase GetTargetMethod() =>
        AccessTools.Method(typeof(Player.FirearmController), nameof(Player.FirearmController.CheckAmmo));

    [PatchPrefix]
    static bool Prefix(Player.FirearmController __instance, ref bool __result)
    {
        try
        {
            var player = __instance?._player;
            var gun = player != null && player.IsYourPlayer ? __instance.Weapon : null;
            var mag = gun?.GetCurrentMagazine();
            if (mag == null || mag.Count <= Hidden || mag.TemplateId.ToString() != Tpl) return true;
            if (gun.MalfState.State != Weapon.EMalfunctionState.None) return true;
            if (__instance.CurrentOperation?.TryCast<Player.FirearmController.Idling>() == null) return true;
            var owner = player.GetComponent<GamePlayerOwner>();
            if (owner == null) return true;
            var round = mag.Cartridges?.Last;
            owner.PlayerOnOnShowAmmoDetails(mag.Count, mag.MaxCount, Mathf.Max(player.Profile.MagDrillsMastering, mag.CheckOverride),
                round == null ? null : round.Name.Localized(), false);
            player.InventoryController.StrictCheckMagazine(mag, true, 0, false, true);
            __result = false;
            return false;
        }
        catch (Exception ex)
        {
            if (faults++ < 3) Plugin.Log.LogWarning("TMAG check at a glance skipped: " + ex.GetType().Name + " " + ex.Message);
            return true;
        }
    }
}

sealed class TmagGlanceInventory : ModulePatch
{
    static int faults;

    protected override System.Reflection.MethodBase GetTargetMethod() =>
        AccessTools.Method(typeof(Player.PlayerInventoryController), nameof(Player.PlayerInventoryController.InventoryCheckMagazine));

    [PatchPrefix]
    static bool Prefix(Player.PlayerInventoryController __instance, Magazine magazine, bool notify)
    {
        try
        {
            if (__instance == null || magazine == null || magazine.TemplateId.ToString() != TmagGlance.Tpl) return true;
            __instance.StopProcesses();
            __instance.StrictCheckMagazine(magazine, true, __instance.Profile.MagDrillsMastering, notify, true);
            return false;
        }
        catch (Exception ex)
        {
            if (faults++ < 3) Plugin.Log.LogWarning("TMAG check in the inventory skipped: " + ex.GetType().Name + " " + ex.Message);
            return true;
        }
    }
}

sealed class TmagFollower : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() => AccessTools.Method(typeof(MagazineInHandsVisualController), nameof(MagazineInHandsVisualController.InitializeMagazine));

    const string Tpl = "236f37567a86f5e1c7e1a3ce";
    static float depth = float.NaN;
    static Mesh followerMesh, springMesh;

    static int reported, observed;
    static void Report(Exception ex)
    {
        if (reported++ < 3) Plugin.Log.LogWarning("TMAG display skipped: " + ex.GetType().Name + " " + ex.Message);
    }

    [PatchPostfix]
    static void Postfix(MagazineInHandsVisualController __instance)
    {
        try
        {
            if (__instance == null) return;
            var view = __instance._magazineInHandsVisual?.TryCast<SpringMagazineVisual>();
            var mag = view?._magazine;
            if (mag == null || mag.TemplateId.ToString() != Tpl) return;
            var go = __instance.gameObject;
            if (go == null || view._gameObject != go) return;
            var state = go.GetComponent<TmagState>() ?? go.AddComponent<TmagState>();
            state.Owner = __instance;
            state.Visual = view;
            state.Count = -1;
            state.CheckAt = 0f;
            state.RetryAt = 0f;
            Tick(state);
        }
        catch (Exception ex) { Report(ex); }
    }

    public static void Tick(TmagState state)
    {
        try
        {
            var owner = state.Owner;
            var view = state.Visual;
            if (owner == null || view == null || Time.realtimeSinceStartup < state.RetryAt) return;
            if (owner._magazineInHandsVisual?.Pointer != view.Pointer || view._magazine == null)
            { state.Owner = null; state.Visual = null; return; }
            RefreshModel(view, state);
        }
        catch (Exception ex) { state.RetryAt = Time.realtimeSinceStartup + 5f; Report(ex); }
    }

    static void RefreshModel(SpringMagazineVisual view, TmagState state)
    {
        var mag = view._magazine;
        var count = Mathf.Clamp(mag.Count, 0, Full);
        var changed = state.Count != count || state.Mag != mag.Pointer;
        if (!changed && state.SpringPending)
        {
            var renderer = Owned(state).SpringRenderer;
            changed = renderer == null || renderer.isVisible;
        }
        var stamp = Time.realtimeSinceStartup;
        if (!changed && stamp < state.CheckAt) return;
        state.CheckAt = stamp + 0.35f;
        var go = view._gameObject;
        if (go == null || go != state.gameObject || mag.TemplateId.ToString() != Tpl) return;
        int mask = 0, cursor = count;
        if (count > 0)
        {
            if (mag.Cartridges == null || mag.Cartridges.Items == null) return;
            foreach (var stack in mag.Cartridges.Items)
            {
                bool pale = stack.TemplateId.ToString() == Pale;
                for (int n = 0; n < stack.StackObjectsCount && cursor > 0; n++, cursor--)
                    if (pale) mask |= 1 << (cursor - 1);
            }
            if (cursor != 0) return;
        }
        if (!changed && state.Mask == mask) return;
        AmmoActivenessData[] slots = view._cartridgesTransforms;
        if (slots == null || slots.Length == 0) return;
        var root = go.transform;
        var own = root.Find("tmag_follower");
        var follower = own != null ? own : root.Find("xicarus_follower");
        if (follower == null)
        {
            if (slots.Length < 2) return;
            follower = Build(root, state);
        }
        if (state.Count < 0)
        {
            state.Spring = root.Find(own != null ? "tmag_spring" : "xicarus_spring");
            TmagTune.Seen(go, true);
        }
        if (own != null)
        {
            if (changed) { Pose(root, own, state, count); Soften(root, state, count); }
            Tint(root, state, count, mask);
            Strips(slots, state, count, mask);
        }
        else
        {
            if (slots.Length < 2 || state.Spring == null || slots.Any(a => a == null || a.Transform == null)) return;
            Place(root, follower, state, slots, count);
        }
        if (observed++ < 2) Plugin.Log.LogInfo("TMAG display bound. Slots " + slots.Length + ", count " + count + ", animated follower " + (own != null));
        state.Count = count;
        state.Mag = mag.Pointer;
        state.Mask = mask;
    }

    const int Full = 30;

    static float Curve(float y) { float d = MathF.Max(0f, -0.066f - y); return -0.0386f + 2.25f * d * d; }

    static float Tilt(float y, float e)
    {
        float u = Math.Clamp((y + 0.072f) / 0.060f, 0f, 1f);
        return Math.Clamp((-0.072f - y) * 200f, 0f, 15.5f) - 28.8f * u * (1 - u) * e;
    }

    sealed class SpringFrame
    {
        internal readonly Vector3 Position;
        internal readonly float Angle;
        internal readonly Il2CppStructArray<Vector3> Vertices, Normals;

        internal SpringFrame(Vector3 position, float angle, Vector3[] vertices, Vector3[] normals)
        {
            Position = position;
            Angle = angle;
            Vertices = vertices;
            Normals = normals;
        }

        internal bool Matches(Vector3 pos, float angle) =>
            Position.y == pos.y && Position.z == pos.z && Angle == angle;
    }

    readonly struct SpringCurve
    {
        public const float LowY = -0.1655f, LowZ = -0.0164f;
        public readonly float TopY, DTopZ, DLowZ, E, Factor;
        public SpringCurve(Vector3 pos, float fa)
        {
            const float emptyY = -0.0039500f;
            float cf = Mathf.Cos(fa), sf = Mathf.Sin(fa);
            float topY = pos.y - cf * 0.0041f - sf * 0.0378f, topZ = pos.z + sf * 0.0041f - cf * 0.0378f;
            float e = Mathf.Pow((topY - LowY) / (emptyY - LowY), 4f);
            TopY = topY;
            DTopZ = topZ - Curve(topY);
            DLowZ = LowZ - Curve(LowY);
            E = e;
            Factor = fa * Mathf.Rad2Deg - Tilt(topY, e);
        }
    }

    readonly struct SpringSample
    {
        public readonly float Y, Z, C, S;
        public SpringSample(in SpringCurve path, float h, float power)
        {
            float y = SpringCurve.LowY + (path.TopY - SpringCurve.LowY) * h, g = 1 - h;
            Y = y;
            Z = Curve(y) + path.DTopZ * h * h * h + path.DLowZ * g * g * g;
            float a = (Tilt(y, path.E) + path.Factor * power) * Mathf.Deg2Rad;
            C = Mathf.Cos(a);
            S = Mathf.Sin(a);
        }
    }

    sealed class SpringBank
    {
        readonly Vector3[] offsets, axes;
        readonly int[] index;
        readonly float[] heights, powers;
        readonly SpringSample[] line;
        readonly SpringFrame[] frames = new SpringFrame[Full + 1];
        readonly Vector3 origin;
        readonly float angle;
        public int Size => index.Length;
        public bool Matches(Vector3 pos, float tilt) => origin.y == pos.y && origin.z == pos.z && angle == tilt;
        void Sample(Vector3 pos, float tilt)
        {
            var path = new SpringCurve(pos, tilt);
            for (int k = 0; k < heights.Length; k++) line[k] = new SpringSample(path, heights[k], powers[k]);
        }

        internal SpringBank(Vector3 pos, float tilt, Vector3[] v, Vector3[] n, Vector2[] uv)
        {
            origin = pos;
            angle = tilt;
            var unique = new Dictionary<float, int>();
            index = new int[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                float h = uv[i].x;
                if (!unique.TryGetValue(h, out int k)) unique[h] = k = unique.Count;
                index[i] = k;
            }
            heights = new float[unique.Count];
            foreach (var pair in unique) heights[pair.Value] = pair.Key;
            powers = new float[heights.Length];
            for (int k = 0; k < heights.Length; k++) powers[k] = Mathf.Pow(heights[k], 6f);
            line = new SpringSample[heights.Length];
            Sample(pos, tilt);
            offsets = new Vector3[v.Length];
            axes = new Vector3[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                var t = line[index[i]];
                float y = v[i].y - t.Y, z = v[i].z - t.Z;
                offsets[i].x = v[i].x;
                offsets[i].y = y * t.C - z * t.S;
                offsets[i].z = y * t.S + z * t.C;
                axes[i].x = n[i].x;
                axes[i].y = n[i].y * t.C - n[i].z * t.S;
                axes[i].z = n[i].y * t.S + n[i].z * t.C;
            }
        }

        internal SpringFrame Get(int count, Vector3 position, float tilt)
        {
            var hit = frames[count];
            if (hit != null && hit.Matches(position, tilt)) return hit;
            Sample(position, tilt);
            var vertices = new Vector3[Size];
            var normals = new Vector3[Size];
            for (int i = 0; i < Size; i++)
            {
                var t = line[index[i]];
                var o = offsets[i];
                var q = axes[i];
                vertices[i].x = o.x;
                vertices[i].y = t.Y + o.y * t.C + o.z * t.S;
                vertices[i].z = t.Z - o.y * t.S + o.z * t.C;
                normals[i].x = q.x;
                normals[i].y = q.y * t.C + q.z * t.S;
                normals[i].z = -q.y * t.S + q.z * t.C;
            }
            return frames[count] = new SpringFrame(position, tilt, vertices, normals);
        }
    }

    static Mesh springSource;
    static SpringBank sharedBank;

    static float Lean(Transform t) { var f = t.localRotation * Vector3.forward; return Mathf.Atan2(f.y, f.z); }

    static void Soften(Transform root, TmagState state, int count)
    {
        var soft = root.Find("tmag_soft");
        var filter = soft != null ? soft.GetComponent<MeshFilter>() : null;
        if (filter == null) return;
        soft.gameObject.SetActive(count > 0);
        if (count <= 0) return;
        var cache = Owned(state);
        if (cache.softAt == null)
        {
            var src = filter.sharedMesh;
            if (src == null || !src.isReadable) return;
            Vector3[] v = src.vertices; Vector2[] u = src.uv2;
            if (v == null || u == null || v.Length == 0 || v.Length != u.Length) return;
            var r = new int[v.Length];
            for (int i = 0; i < r.Length; i++) r[i] = Mathf.RoundToInt(u[i].x);
            cache.softRound = r; cache.softAt = v;
        }
        var mesh = Writable(filter, ref Owned(state).Soft);
        if (mesh == null) return;
        if (mesh.vertexCount != cache.softAt.Length) return;
        var nv = new Vector3[cache.softAt.Length];
        for (int i = 0; i < nv.Length; i++) nv[i] = cache.softRound[i] >= 1 && cache.softRound[i] <= count ? cache.softAt[i] : cache.softAt[0];
        mesh.vertices = nv; mesh.RecalculateBounds();
    }

    const string Pale = "2b1a0e90cbab5a1196b74751";

    static void Tint(Transform root, TmagState state, int count, int mask)
    {
        var soft = root.Find("tmag_soft");
        var filter = soft != null ? soft.GetComponent<MeshFilter>() : null;
        var cache = Owned(state);
        if (filter == null || cache.softRound == null || count <= 0) return;
        var mesh = filter.sharedMesh;
        if (mesh == null || mesh != cache.Soft || !mesh.isReadable || mesh.vertexCount != cache.softRound.Length) return;
        if (cache.softUv == null)
        {
            Vector2[] u = mesh.uv, m = mesh.uv2;
            if (u == null || m == null || u.Length == 0 || u.Length != m.Length || u.Length != cache.softRound.Length) return;
            cache.softMove = m; cache.softUv = u;
        }
        if (mesh.vertexCount != cache.softUv.Length) return;
        var uv = new Vector2[cache.softUv.Length];
        for (int i = 0; i < uv.Length; i++)
        {
            int r = cache.softRound[i];
            uv[i] = cache.softUv[i] + (r >= 1 && r <= count && (mask & (1 << (r - 1))) == 0 ? new Vector2(cache.softMove[i].y, 0f) : Vector2.zero);
        }
        mesh.uv = uv;
    }

    sealed class Copies
    {
        public readonly Mesh[] Brass = new Mesh[Full + 1], PaleCases = new Mesh[Full + 1];
        public Mesh Spring, Soft;
        public Vector3[] softAt;
        public Renderer SpringRenderer;
        public SpringBank Bank;
        public Vector2[] softUv, softMove;
        public int[] softRound;
    }
    static readonly Dictionary<IntPtr, Copies> copies = new();
    static Copies Owned(TmagState state)
    {
        if (!copies.TryGetValue(state.Pointer, out var props)) copies[state.Pointer] = props = new Copies();
        return props;
    }
    static Mesh Writable(MeshFilter filter, ref Mesh copy)
    {
        if (copy == null)
        {
            if (filter == null || filter.sharedMesh == null || !filter.sharedMesh.isReadable) return null;
            copy = UnityEngine.Object.Instantiate(filter.sharedMesh);
        }
        if (filter.sharedMesh != copy) filter.sharedMesh = copy;
        return copy;
    }
    public static void Release(TmagState state)
    {
        if (!copies.Remove(state.Pointer, out var set)) return;
        if (set.Spring != null) UnityEngine.Object.Destroy(set.Spring);
        if (set.Soft != null) UnityEngine.Object.Destroy(set.Soft);
        foreach (var mesh in set.PaleCases)
            if (mesh != null) UnityEngine.Object.Destroy(mesh);
    }
    static void Strips(AmmoActivenessData[] slots, TmagState state, int count, int mask)
    {
        foreach (var slot in slots)
        {
            if (slot == null || slot.Transform == null || slot.Id < 1 || slot.Id > Full) continue;
            int i = slot.Id;
            var t = slot.Transform.Find("tmag_strip");
            if (t == null) continue;
            bool visible = i <= count;
            if (t.gameObject.activeSelf != visible) t.gameObject.SetActive(visible);
            if (!visible) continue;
            var filter = t.GetComponent<MeshFilter>();
            var mesh = filter != null ? filter.sharedMesh : null;
            if (mesh == null) continue;
            var set = Owned(state);
            if (set.Brass[i] == null) set.Brass[i] = mesh;
            bool pale = (mask & (1 << (i - 1))) != 0;
            if (pale && set.PaleCases[i] == null)
            {
                var now = set.Brass[i];
                if (!now.isReadable) continue;
                Vector2[] u = now.uv, d = now.uv2;
                if (u == null || d == null || u.Length == 0 || u.Length != d.Length || u.Length != now.vertexCount) continue;
                var v = new Vector2[u.Length];
                for (int j = 0; j < v.Length; j++) v[j] = u[j] + new Vector2(d[j].y, 0f);
                var m = set.PaleCases[i] = UnityEngine.Object.Instantiate(now);
                m.uv = v;
            }
            var target = pale ? set.PaleCases[i] : set.Brass[i];
            if (target != null && target != mesh) filter.sharedMesh = target;
        }
    }

    static void Pose(Transform root, Transform follower, TmagState state, int count)
    {
        var at = root.Find("tmag_pose_" + Mathf.Clamp(count, 0, Full).ToString("00"));
        var full = root.Find("tmag_pose_" + Full.ToString("00"));
        if (at == null || full == null) return;
        foreach (var f in new[] { follower, root.Find("tmag_follower_LOD1") })
        {
            if (f == null) continue;
            f.localPosition = at.localPosition; f.localRotation = at.localRotation; f.localScale = at.localScale;
        }
        var filter = state.Spring != null ? state.Spring.GetComponent<MeshFilter>() : null;
        if (filter == null) { state.SpringPending = false; return; }
        var cache = Owned(state);
        if (cache.SpringRenderer == null) cache.SpringRenderer = state.Spring.GetComponent<Renderer>();
        if (cache.SpringRenderer == null) { state.SpringPending = false; return; }
        state.SpringPending = !cache.SpringRenderer.isVisible;
        if (state.SpringPending) return;

        if (cache.Bank == null)
        {
            var src = filter.sharedMesh;
            if (src == null || !src.isReadable) return;
            var origin = full.localPosition;
            float angle = Lean(full);
            if (springSource != src || sharedBank == null || !sharedBank.Matches(origin, angle))
            {
                Vector3[] v = src.vertices, n = src.normals;
                Vector2[] u = src.uv2;
                if (v == null || n == null || u == null || v.Length == 0 || v.Length != n.Length || v.Length != u.Length) return;
                sharedBank = new SpringBank(origin, angle, v, n, u);
                springSource = src;
            }
            cache.Bank = sharedBank;
        }
        var mesh = Writable(filter, ref cache.Spring);
        if (mesh == null || mesh.vertexCount != cache.Bank.Size) return;
        var frame = cache.Bank.Get(count, at.localPosition, Lean(at));
        mesh.vertices = frame.Vertices;
        mesh.normals = frame.Normals;
        mesh.RecalculateBounds();
    }

    static Transform Build(Transform root, TmagState state)
    {
        if (followerMesh == null) { followerMesh = Box(0.0190f, 0.0050f, 0.0500f); springMesh = Coil(); }
        Material mat = null;
        foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            if (r.sharedMaterial != null && !r.sharedMaterial.shader.name.Contains("Transparent") && r.GetComponentInParent<EFT.AssetsManager.AmmoPoolObject>() == null)
            { mat = r.sharedMaterial; break; }
        var f = new GameObject("xicarus_follower");
        f.transform.SetParent(root, false);
        f.AddComponent<MeshFilter>().sharedMesh = followerMesh;
        f.AddComponent<MeshRenderer>().sharedMaterial = mat;
        var s = new GameObject("xicarus_spring");
        s.transform.SetParent(root, false);
        s.AddComponent<MeshFilter>().sharedMesh = springMesh;
        s.AddComponent<MeshRenderer>().sharedMaterial = mat;
        state.Spring = s.transform;
        return f.transform;
    }

    static void Place(Transform root, Transform follower, TmagState state, AmmoActivenessData[] slots, int count)
    {
        var sorted = slots.OrderBy(a => a.Id).ToArray();
        int n = sorted.Length;
        var p = sorted.Select(a => root.InverseTransformPoint(a.Transform.position)).ToArray();
        if (float.IsNaN(depth))
            foreach (var a in sorted)
            {
                var r = a.Transform.GetComponentInChildren<Renderer>();
                if (r == null) continue;
                depth = root.InverseTransformPoint(r.bounds.center).z - root.InverseTransformPoint(a.Transform.position).z;
                break;
            }
        float dz = float.IsNaN(depth) ? 0.026f : depth;
        int c = Mathf.Clamp(count, 0, n);
        Vector3 step = c >= 2 ? p[c - 1] - p[c - 2] : (n >= 2 ? p[1] - p[0] : new Vector3(0, -0.0048f, 0));
        Vector3 at = (c == 0 ? p[0] - step * 0.4f : p[c - 1] + step * 0.95f);
        at.x = 0f; at.z += dz;
        follower.localPosition = at;
        follower.localRotation = Quaternion.FromToRotation(Vector3.up, -step.normalized);
        Vector3 floor = p[n - 1] + (p[n - 1] - p[n - 2]) * 2.2f;
        floor.x = 0f; floor.z += dz;
        Vector3 top = at + step.normalized * 0.003f;
        var spring = state.Spring;
        spring.localPosition = floor;
        spring.localRotation = Quaternion.FromToRotation(Vector3.up, top - floor);
        spring.localScale = new Vector3(1f, Mathf.Max(0.004f, (top - floor).magnitude), 1f);
    }

    static Mesh Box(float x, float y, float z)
    {
        var v = new List<Vector3>(); var t = new List<int>();
        Vector3 h = new Vector3(x, y, z) * 0.5f;
        Vector3[] c = { new Vector3(-h.x, -h.y, -h.z), new Vector3(h.x, -h.y, -h.z), new Vector3(h.x, h.y, -h.z), new Vector3(-h.x, h.y, -h.z),
                        new Vector3(-h.x, -h.y, h.z), new Vector3(h.x, -h.y, h.z), new Vector3(h.x, h.y, h.z), new Vector3(-h.x, h.y, h.z) };
        int[][] faces = { new[] { 0, 3, 2, 1 }, new[] { 4, 5, 6, 7 }, new[] { 0, 1, 5, 4 }, new[] { 3, 7, 6, 2 }, new[] { 0, 4, 7, 3 }, new[] { 1, 2, 6, 5 } };
        foreach (var f in faces)
        {
            int b = v.Count;
            foreach (var i in f) v.Add(c[i]);
            t.AddRange(new[] { b, b + 1, b + 2, b, b + 2, b + 3 });
        }
        var m = new Mesh(); m.SetVertices(v.ToArray()); m.SetTriangles(t.ToArray(), 0); m.RecalculateNormals(); m.RecalculateBounds();
        return m;
    }

    static Mesh Coil()
    {
        const int coils = 9, perCoil = 28, sides = 4;
        const float hx = 0.0085f, hz = 0.021f, wire = 0.0007f;
        var path = new List<Vector3>();
        for (int i = 0; i <= coils * perCoil; i++)
        {
            float a = (i % perCoil) / (float)perCoil * Mathf.PI * 2f;
            float cx = Mathf.Cos(a), sz = Mathf.Sin(a);
            float px = Mathf.Sign(cx) * Mathf.Pow(Mathf.Abs(cx), 0.35f) * hx, pz = Mathf.Sign(sz) * Mathf.Pow(Mathf.Abs(sz), 0.35f) * hz;
            path.Add(new Vector3(px, i / (float)(coils * perCoil), pz));
        }
        var v = new List<Vector3>(); var t = new List<int>();
        for (int i = 0; i < path.Count; i++)
        {
            Vector3 d = (path[Mathf.Min(i + 1, path.Count - 1)] - path[Mathf.Max(i - 1, 0)]).normalized;
            Vector3 u = Vector3.Cross(d, Vector3.up).normalized, w = Vector3.Cross(u, d);
            for (int k = 0; k < sides; k++)
            {
                float a = k / (float)sides * Mathf.PI * 2f;
                v.Add(path[i] + (u * Mathf.Cos(a) + w * Mathf.Sin(a)) * wire);
            }
            if (i == 0) continue;
            for (int k = 0; k < sides; k++)
            {
                int a0 = (i - 1) * sides + k, a1 = (i - 1) * sides + (k + 1) % sides, b0 = i * sides + k, b1 = i * sides + (k + 1) % sides;
                t.AddRange(new[] { a0, b0, b1, a0, b1, a1 });
            }
        }
        var m = new Mesh(); m.SetVertices(v.ToArray()); m.SetTriangles(t.ToArray(), 0); m.RecalculateNormals(); m.RecalculateBounds();
        return m;
    }
}

static class HitchhikerFold
{
    public static bool IsHitchhiker(GameObject go) =>
        go != null && go.name.Contains("mosin") && go.GetComponent<EFT.Visual.FoldableStockView>() != null;

    public static Transform Find(Transform root, string name)
    {
        var q = new Queue<Transform>();
        q.Enqueue(root);
        while (q.Count > 0)
        {
            var t = q.Dequeue();
            if (t.name == name) return t;
            foreach (Transform c in t) q.Enqueue(c);
        }
        return null;
    }

    public static int OpenView(EFT.Visual.FoldableStockView view)
    {
        if (view == null || view._bonePositions == null) return 0;
        int changed = 0;
        foreach (var b in view._bonePositions)
        {
            if (b == null) continue;
            var t = b.Bone != null ? b.Bone : Find(view.transform, b.BoneName);
            if (t == null) continue;
            t.localRotation = b.UnfoldedRotation;
            changed++;
        }
        return changed;
    }

    static bool equipWarning;
    static readonly HashSet<string> equipped = new();

    public static void Equipped(Player.FirearmController hands)
    {
        try
        {
            var weapon = hands?.Weapon;
            if (!HitchhikerNoFoldEquipped.Receiver(weapon)) return;
            var root = hands.ControllerGameObject;
            var view = root == null ? null : root.GetComponent<EFT.Visual.FoldableStockView>();
            if (view == null && root != null) view = root.GetComponentInChildren<EFT.Visual.FoldableStockView>(true);
            if (view != null) view.GetComponent<FoldTween>()?.Stop();
            int count = OpenView(view);
            if (count != 6)
            {
                if (!equipWarning) Plugin.Log.LogWarning($"Hitchhiker hand pose found {count}/6 fold bones");
                equipWarning = true;
            }
            else if (equipped.Add(weapon.TemplateId.ToString()))
                Plugin.Log.LogInfo($"Hitchhiker hand pose set. Bones {count}/6, receiver {weapon.TemplateId}");
        }
        catch (Exception ex)
        {
            if (!equipWarning) Plugin.Log.LogWarning("Hitchhiker hand pose skipped: " + ex.Message);
            equipWarning = true;
        }
    }

    public static string PathOf(Transform t, Transform root)
    {
        var parts = new List<string>();
        for (var x = t; x != null && x != root; x = x.parent) parts.Add(x.name);
        parts.Reverse();
        return string.Join("/", parts);
    }
}

sealed class HitchhikerNoFoldEquipped : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() => AccessTools.Method(typeof(ItemManipulator), nameof(ItemManipulator.CanFold));

    public static readonly HashSet<string> Hitchhikers = new() { "4429e2399ac263ccc9a5b399" };

    [PatchPostfix]
    static void Postfix(Item item, ref bool __result)
    {
        if (!__result || !Receiver(item)) return;
        if (item.GetItemComponent<FoldableComponent>() is not { Folded: false }) return;
        if ((item.Parent?.Container is Slot slot && slot.ParentItem is InventoryEquipment) || OpticOn(item))
            __result = false;
    }

    public static bool Receiver(Item item) => item != null && Hitchhikers.Contains(item.TemplateId.ToString());

    public static bool OpticOn(Item item) =>
        item is CompoundItem c && c.Slots.Any(s => s.ID == "mod_mount" && s.ContainedItem != null);
}

sealed class HitchhikerSingleRound : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() =>
        AccessTools.Method(typeof(ItemManipulator), nameof(ItemManipulator.CanTransferTo));

    [PatchPostfix]
    static void Postfix(ItemAddress to, ref Diz.LanguageExtensions.Error error, ref bool __result)
    {
        if (!__result || to == null || !OtherSideLoaded(to)) return;
        error = new Diz.LanguageExtensions.StringError("The Hitchhiker already holds one round.");
        __result = false;
    }

    static bool OtherSideLoaded(ItemAddress to)
    {
        if (to.TryCast<SlotItemAddress>()?.Slot is { } slot)
        {
            if (slot.ID != "patron_in_weapon" || !HitchhikerNoFoldEquipped.Receiver(slot.ParentItem)) return false;
            var magazine = slot.ParentItem.TryCast<Weapon>()?.GetCurrentMagazine();
            return magazine?.Cartridges?.Last?.TryCast<Ammo>() is { IsUsed: false };
        }

        var stack = to.TryCast<StackSlotItemAddress>()?.StackSlot;
        if (stack == null || stack.ID != "cartridges") return false;
        var parent = stack.ParentItem;
        var mount = parent?.CurrentAddress?.TryCast<SlotItemAddress>()?.Slot;
        if (mount == null || mount.ID != "mod_magazine" || mount.ContainedItem?.Pointer != parent.Pointer) return false;
        var receiver = mount.ParentItem;
        return HitchhikerNoFoldEquipped.Receiver(receiver) && receiver.TryCast<Weapon>()?.ChamberAmmoCount > 0;
    }
}

sealed class HitchhikerNoOpticFolded : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() => AccessTools.Method(typeof(Slot), nameof(Slot.CheckCompatibility));

    [PatchPostfix]
    static void Postfix(Slot __instance, ref bool __result)
    {
        if (!__result || __instance.ID != "mod_mount") return;
        var w = __instance.ParentItem;
        if (w != null && HitchhikerNoFoldEquipped.Hitchhikers.Contains(w.TemplateId.ToString())
            && w.GetItemComponent<FoldableComponent>() is { Folded: true }) __result = false;
    }
}

sealed class HitchhikerPreviewUnfolded : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() => AccessTools.Method(typeof(EFT.UI.WeaponModding.WeaponPreview), nameof(EFT.UI.WeaponModding.WeaponPreview.PositionGameObject));

    [PatchPostfix]
    static void Postfix(GameObject itemGameObject)
    {
        if (!HitchhikerFold.IsHitchhiker(itemGameObject)) return;
        var view = itemGameObject.GetComponent<EFT.Visual.FoldableStockView>();
        foreach (var b in view._bonePositions)
        {
            var t = b.Bone != null ? b.Bone : HitchhikerFold.Find(itemGameObject.transform, b.BoneName);
            if (t != null) t.localRotation = b.UnfoldedRotation;
        }
    }
}

sealed class HitchhikerFoldMotion : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() => AccessTools.Method(typeof(EFT.Visual.FoldableStockView), nameof(EFT.Visual.FoldableStockView.Init));

    [PatchPostfix]
    static void Postfix(EFT.Visual.FoldableStockView __instance, Item item, bool isAnimated)
    {
        __instance.GetComponent<FoldTween>()?.Stop();
        if (!HitchhikerNoFoldEquipped.Receiver(item)) return;
        if (isAnimated)
        {
            HitchhikerFold.OpenView(__instance);
            return;
        }
        var f = item?.GetItemComponent<FoldableComponent>();
        if (f == null || FoldClip.Load() == null) return;
        (__instance.GetComponent<FoldTween>() ?? __instance.gameObject.AddComponent<FoldTween>()).Watch(__instance, f);
    }
}

static class FoldClip
{
    public sealed class Track { public float seconds; public Vector3[] pos; public Quaternion[] rot; }
    static Dictionary<string, Track> clip;
    static bool tried;

    public static Dictionary<string, Track> Load()
    {
        if (tried) return clip;
        tried = true;
        var path = System.IO.Path.Combine(Plugin.Dir, "hitchhiker_fold.tsv");
        if (!System.IO.File.Exists(path)) return null;
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        clip = new Dictionary<string, Track>();
        foreach (var line in System.IO.File.ReadAllLines(path))
        {
            var f = line.Split('\t');
            if (f.Length < 5) continue;
            int n = int.Parse(f[3], ci);
            var v = f[4].Split(' ').Select(x => float.Parse(x, ci)).ToArray();
            if (v.Length < n * 7) continue;
            var t = new Track { seconds = float.Parse(f[2], ci), pos = new Vector3[n], rot = new Quaternion[n] };
            for (var i = 0; i < n; i++)
            {
                t.pos[i] = new Vector3(v[i * 7], v[i * 7 + 1], v[i * 7 + 2]);
                t.rot[i] = new Quaternion(v[i * 7 + 3], v[i * 7 + 4], v[i * 7 + 5], v[i * 7 + 6]);
            }
            clip[f[0] + "|" + f[1]] = t;
        }
        return clip;
    }
}

class FoldTween : MonoBehaviour
{
    public FoldTween(IntPtr ptr) : base(ptr) { }

    EFT.Visual.FoldableStockView view;
    Il2CppSystem.Action unsubscribe;
    bool folded, primed;
    Coroutine running;
    System.Action restorePosition;

    void Interrupt()
    {
        if (running != null) StopCoroutine(running);
        running = null;
        restorePosition?.Invoke();
        restorePosition = null;
    }

    public void Watch(EFT.Visual.FoldableStockView v, FoldableComponent f)
    {
        Stop();
        view = v;
        primed = false;
        unsubscribe = f.OnChanged.Bind(() =>
        {
            if (!primed) { primed = true; folded = f.Folded; return; }
            if (f.Folded == folded) return;
            folded = f.Folded;
            Interrupt();
            if (isActiveAndEnabled) running = StartCoroutine(Play(folded));
        });
    }

    public void Stop()
    {
        unsubscribe?.Invoke();
        unsubscribe = null;
        Interrupt();
    }

    void OnDisable() => Stop();
    void OnDestroy() => Stop();

    System.Collections.IEnumerator Play(bool stow)
    {
        var clip = FoldClip.Load();
        var phase = stow ? "stow" : "unstow";
        var bones = new List<(Transform t, Vector3 pos, Quaternion rest, Quaternion end, FoldClip.Track k)>();
        foreach (var b in view._bonePositions)
        {
            var t = b.Bone != null ? b.Bone : HitchhikerFold.Find(transform, b.BoneName);
            if (t == null || !clip.TryGetValue(b.BoneName + "|" + phase, out var k)) continue;
            bones.Add((t, t.localPosition, b.UnfoldedRotation, t.localRotation, k));
        }
        if (bones.Count == 0) yield break;
        restorePosition = () =>
        {
            foreach (var b in bones)
                if (b.t != null) b.t.localPosition = b.pos;
        };
        var seconds = bones.Max(b => b.k.seconds);
        for (var time = 0f; time < seconds; time += Time.deltaTime)
        {
            foreach (var b in bones)
            {
                var x = Mathf.Clamp01(time / b.k.seconds) * (b.k.pos.Length - 1);
                int i = Mathf.Min((int)x, b.k.pos.Length - 2);
                var w = x - i;
                b.t.localPosition = b.pos + b.rest * Vector3.Lerp(b.k.pos[i], b.k.pos[i + 1], w);
                b.t.localRotation = b.rest * Quaternion.Slerp(b.k.rot[i], b.k.rot[i + 1], w);
            }
            yield return null;
        }
        foreach (var b in bones) { b.t.localPosition = b.pos; b.t.localRotation = b.end; }
        restorePosition = null;
        running = null;
    }
}

sealed class AutoSear : ModulePatch
{
    internal const string Safety = "cc8e149704f0d259f4915ae8", Kicker = "b8321d69d5b27e7dd8ed1ce9";
    static readonly HashSet<string> BaseGuns = new(StringComparer.Ordinal)
    {
        "5c07c60e0db834002330051f",
        "5d43021ca4b9362eab4b5e25",
        "5df8ce05b11454561e39243b",
        "6932abeb5403890d0c09c926",
        "60339954d62c9b14ed777c06",
        "59e6152586f77473dc057aa1",
        "59e6687d86f77411d949b251",
        "628b5638ad252a16da6dd245",
        "628b9c37a733087d0d7fe84b",
        "59f9cabd86f7743a10721f46",
        "5c501a4d2e221602b412b540"
    };
    static readonly HashSet<string> PrintedGuns = new(StringComparer.Ordinal)
    {
        "a83411c646e8a1a8652f603e",
        "f67afba70527c1e218aae045",
        "a75fe70c77696ba51d4419e9",
        "c603967716a93a32f05e2820"
    };
    protected override System.Reflection.MethodBase GetTargetMethod() =>
        AccessTools.Method(typeof(FireModeComponent), nameof(FireModeComponent.SetFireMode));

    static bool Part(string id) => id == Safety || id == Kicker;
    static Slot Trigger(Weapon w)
    {
        if (w == null) return null;
        string host = w.TemplateId.ToString();
        if (!BaseGuns.Contains(host) && !PrintedGuns.Contains(host)) return null;
        var slots = w.Slots;
        if (slots == null) return null;
        for (int i = 0; i < slots.Length; ++i)
        {
            var s = slots[i];
            if (s == null || s.ID != "mod_trigger") continue;
            var fs = s.Filters;
            if (fs == null || fs.Length != 1) continue;
            var ids = fs[0]?.Filter;
            if (ids == null || ids.Length != 2) continue;
            string a = ids[0].ToString(), b = ids[1].ToString();
            if ((a == Safety && b == Kicker) || (a == Kicker && b == Safety)) return s;
        }
        return null;
    }
    internal static bool Blocked(Item item)
    {
        if (item == null) return false;
        var w = item.TryCast<Weapon>();
        var slot = Trigger(w);
        if (slot == null) return false;
        var part = slot.ContainedItem;
        return part == null || !Part(part.TemplateId.ToString());
    }
    internal static bool Takes(Weapon w) => Trigger(w) != null;
    internal static void Restrict(Item item, ref Weapon.EFireMode mode)
    {
        if (mode == Weapon.EFireMode.fullauto && Blocked(item)) mode = Weapon.EFireMode.single;
    }
    internal static void Reset(Weapon w)
    {
        var fm = w?.FireMode;
        if (fm != null && fm.FireMode == Weapon.EFireMode.fullauto && Blocked(w))
            fm.FireMode = Weapon.EFireMode.single;
    }
    internal static void Limit(Item item, ref Il2CppStructArray<Weapon.EFireMode> modes)
    {
        if (modes == null || !Blocked(item)) return;
        int count = 0;
        for (int i = 0; i < modes.Length; ++i)
            if (modes[i] != Weapon.EFireMode.fullauto) ++count;
        if (count == modes.Length) return;
        var filtered = new Weapon.EFireMode[Math.Max(1, count)];
        if (count == 0) filtered[0] = Weapon.EFireMode.single;
        else for (int i = 0, j = 0; i < modes.Length; ++i)
            if (modes[i] != Weapon.EFireMode.fullauto) filtered[j++] = modes[i];
        modes = new Il2CppStructArray<Weapon.EFireMode>(filtered);
    }
    [PatchPrefix]
    static void Prefix(FireModeComponent __instance, ref Weapon.EFireMode fireMode) =>
        Restrict(__instance.Item, ref fireMode);
}

sealed class AutoSearNext : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() =>
        AccessTools.Method(typeof(ClientFirearmController), nameof(ClientFirearmController.ChangeFireMode));
    [PatchPrefix]
    static void Prefix(ClientFirearmController __instance, ref Weapon.EFireMode fireMode) =>
        AutoSear.Restrict(__instance.Item, ref fireMode);
}

sealed class TriggerController : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() =>
        AccessTools.Method(typeof(Player.FirearmController), nameof(Player.FirearmController.ChangeFireMode));
    [PatchPrefix]
    static void Prefix(Player.FirearmController __instance, ref Weapon.EFireMode fireMode) =>
        AutoSear.Restrict(__instance.Weapon, ref fireMode);
}

sealed class AutoSearForce : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() =>
        AccessTools.Method(typeof(FireModeComponent), nameof(FireModeComponent.GetForceAutoFireMode));
    [PatchPostfix]
    static void Postfix(FireModeComponent __instance, ref Weapon.EFireMode __result) =>
        AutoSear.Restrict(__instance.Item, ref __result);
}

sealed class TriggerBot : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() =>
        AccessTools.Method(typeof(BotWeaponManager), nameof(BotWeaponManager.CheckOnAutomaticFire));
    [PatchPrefix]
    static bool Prefix(BotWeaponManager __instance, Weapon weapon)
    {
        if (!AutoSear.Blocked(weapon)) return true;
        __instance._canBeAutomatic = false;
        AutoSear.Reset(weapon);
        return false;
    }
}

sealed class TriggerInspect : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() =>
        AccessTools.DeclaredMethod(typeof(Player.FirearmController.Idling), nameof(Player.FirearmController.Idling.CheckFireMode));

    [PatchPrefix]
    static bool Prefix(Player.FirearmController.Idling __instance, ref bool __result)
    {
        var weapon = __instance.Weapon;
        if (!AutoSear.Blocked(weapon)) return true;
        var available = weapon.FireMode?.AvailableEFireModes;
        if (available == null) return true;
        int remaining = 0;
        for (int i = 0; i < available.Length; ++i)
            if (available[i] != Weapon.EFireMode.fullauto && ++remaining > 1) return true;
        AutoSear.Reset(weapon);
        __instance.ShowFireMode();
        __result = false;
        return false;
    }
}

sealed class TriggerAvailable : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() =>
        AccessTools.PropertyGetter(typeof(FireModeComponent), nameof(FireModeComponent.AvailableEFireModes));
    [PatchPostfix]
    static void Postfix(FireModeComponent __instance, ref Il2CppStructArray<Weapon.EFireMode> __result) =>
        AutoSear.Limit(__instance.Item, ref __result);
}

sealed class TriggerChanged : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() =>
        AccessTools.Method(typeof(Weapon), "OnModSlotChanged");
    [PatchPostfix]
    static void Postfix(Weapon __instance) => AutoSear.Reset(__instance);
}

public class PrinterTriggerPoint : MonoBehaviour
{
    public PrinterTriggerPoint(IntPtr ptr) : base(ptr) { }
    internal List<Renderer> Muted;
    public void OnDestroy() => TriggerAnchor.Restore(this);
}

sealed class TriggerAnchor : ModulePatch
{
    const string Slot = "mod_trigger", Drawn = "Mod_Trigger", Hidden = "MOD_TRIGGER";

    static readonly (Vector3 at, Quaternion turn)
        Orca = (new Vector3(-0.00361f, 0f, 0f), new Quaternion(0.92388f, 0f, 0f, 0.38268f)),
        M4 = (new Vector3(0.02639f, 0f, 0f), new Quaternion(0f, 0.79335f, 0.60876f, 0f)),
        Sr25 = (new Vector3(0.02639f, 0f, 0f), new Quaternion(0f, 0.13053f, 0.99144f, 0f)),
        Stm9 = (new Vector3(0.01499f, 0f, 0f), new Quaternion(0f, 0.13053f, 0.99144f, 0f));
    static readonly Dictionary<string, (Vector3 at, Quaternion turn)> Seats = new(StringComparer.Ordinal)
    {
        ["f67afba70527c1e218aae045"] = Orca,
        ["a75fe70c77696ba51d4419e9"] = M4,
        ["5c07c60e0db834002330051f"] = M4,
        ["c603967716a93a32f05e2820"] = Sr25,
        ["5d43021ca4b9362eab4b5e25"] = Sr25,
        ["5df8ce05b11454561e39243b"] = Sr25,
        ["6932abeb5403890d0c09c926"] = Sr25,
        ["a83411c646e8a1a8652f603e"] = Stm9,
        ["60339954d62c9b14ed777c06"] = Stm9
    };

    protected override System.Reflection.MethodBase GetTargetMethod() =>
        AccessTools.Method(typeof(EFT.ObjectsFactory), nameof(EFT.ObjectsFactory.AttachMods));
    [PatchPrefix]
    static void Prefix(ContainerCollection containerCollection, ContainerCollectionView collectionView)
    {
        try
        {
            var gun = containerCollection?.TryCast<Weapon>();
            if (!AutoSear.Takes(gun)) return;
            var obj = collectionView?.GameObject;
            if (obj != null) Prepare(obj, gun.TemplateId.ToString());
        }
        catch (Exception e) { Plugin.Log.LogWarning("trigger part: " + e.Message); }
    }

    static void Prepare(GameObject obj, string host)
    {
        Transform own = null;
        var selectors = new List<Transform>();
        var ready = false;
        Transform fallback = null;
        foreach (var t in obj.GetComponentsInChildren<Transform>(true))
        {
            var name = t.name;
            if ((name == Drawn || name == Hidden) && t.GetComponent<PrinterTriggerPoint>() != null)
            {
                Show(t, false);
                ready = true;
                if (name == Hidden) fallback = t;
            }
            else if (name == "weapon_selector" || name == "mod_selector") selectors.Add(t);
            else if (own == null && name.Equals(Slot, StringComparison.OrdinalIgnoreCase)) own = t;
        }
        if (!ready)
        {
            if (Seats.TryGetValue(host, out var seat) && selectors.Count > 0)
            {
                foreach (var s in selectors)
                    if (s.name == "mod_selector") Point(Drawn, s.parent, s.localPosition + s.localRotation * seat.at, s.localRotation * seat.turn, true);
                    else Point(Drawn, s, seat.at, seat.turn, false);
            }
            else
            {
                Point(Hidden, own != null && own != obj.transform && own.parent != null ? own.parent : obj.transform, Vector3.zero, Quaternion.identity, true);
                return;
            }
        }
        var found = TransformTools.FindTransformRecursive(obj.transform, Slot, true);
        if (found != null && found.GetComponent<PrinterTriggerPoint>() != null) return;
        if (fallback == null) Point(Hidden, obj.transform, Vector3.zero, Quaternion.identity, true);
        else
        {
            if (fallback.parent != obj.transform) fallback.SetParent(obj.transform, false);
            fallback.SetAsFirstSibling();
        }
    }

    static void Point(string name, Transform parent, Vector3 at, Quaternion turn, bool first)
    {
        var go = new GameObject(name);
        go.layer = parent.gameObject.layer;
        go.SetActive(false);
        go.AddComponent<PrinterTriggerPoint>();
        go.transform.SetParent(parent, false);
        go.transform.localPosition = at;
        go.transform.localRotation = turn;
        if (first) go.transform.SetAsFirstSibling();
    }

    internal static Transform Seat(ContainerCollectionView.SlotView view)
    {
        var bone = view?.Bone;
        return bone != null && (bone.name == Drawn || bone.name == Hidden) &&
            bone.GetComponent<PrinterTriggerPoint>() != null ? bone : null;
    }

    internal static void Restore(PrinterTriggerPoint point)
    {
        var muted = point.Muted;
        if (muted == null) return;
        point.Muted = null;
        foreach (var r in muted)
            if (r != null) r.forceRenderingOff = false;
    }

    static bool SelectorMesh(Transform t, Transform selector)
    {
        for (; t != null && t != selector; t = t.parent)
            if (t.name.StartsWith("mod_", StringComparison.OrdinalIgnoreCase) || t.name == "weapon_selector") return false;
        return t == selector;
    }

    internal static void Show(Transform seat, bool on)
    {
        var point = seat.GetComponent<PrinterTriggerPoint>();
        if (point == null) return;
        on &= seat.name == Drawn;
        seat.gameObject.SetActive(on);
        if (!on) { Restore(point); return; }
        var selector = seat.parent;
        if (selector != null && selector.name != "weapon_selector") selector = selector.Find("mod_selector");
        if (selector == null) return;
        foreach (var r in selector.GetComponentsInChildren<Renderer>(true))
        {
            if (r == null || r.forceRenderingOff || !SelectorMesh(r.transform, selector)) continue;
            (point.Muted ??= new List<Renderer>()).Add(r);
            r.forceRenderingOff = true;
        }
    }
}

sealed class TriggerFitted : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() =>
        AccessTools.Method(typeof(ContainerCollectionView.SlotView), nameof(ContainerCollectionView.SlotView.InsertItem));
    [PatchPostfix]
    static void Postfix(ContainerCollectionView.SlotView __instance, Item item)
    {
        try
        {
            var seat = TriggerAnchor.Seat(__instance);
            if (seat != null) TriggerAnchor.Show(seat, item != null && item.TemplateId.ToString() == AutoSear.Safety);
        }
        catch (Exception e) { Plugin.Log.LogWarning("trigger part in: " + e.Message); }
    }
}

sealed class PaintPartMounted : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() =>
        AccessTools.Method(typeof(ContainerCollectionView.SlotView), nameof(ContainerCollectionView.SlotView.InsertItem));
    [PatchPostfix]
    static void Postfix(ContainerCollectionView.SlotView __instance, Item item)
    {
        try { Painter.Mounted(__instance.ItemView, item); }
        catch (Exception e) { Plugin.Log.LogWarning("paint part in: " + e.Message); }
    }
}

sealed class PaintPartRemoved : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() =>
        AccessTools.Method(typeof(ContainerCollectionView.SlotView), nameof(ContainerCollectionView.SlotView.RemoveItem));
    [PatchPrefix]
    static void Prefix(ContainerCollectionView.SlotView __instance)
    {
        try { Painter.Removed(__instance.ItemView); }
        catch (Exception e) { Plugin.Log.LogWarning("paint part off: " + e.Message); }
    }
}

sealed class TriggerTaken : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() =>
        AccessTools.Method(typeof(ContainerCollectionView.SlotView), nameof(ContainerCollectionView.SlotView.RemoveItem));
    [PatchPostfix]
    static void Postfix(ContainerCollectionView.SlotView __instance)
    {
        try
        {
            var seat = TriggerAnchor.Seat(__instance);
            if (seat != null) TriggerAnchor.Show(seat, false);
        }
        catch (Exception e) { Plugin.Log.LogWarning("trigger part off: " + e.Message); }
    }
}

sealed class AutoSearSelected : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() =>
        AccessTools.Method(typeof(Player.FirearmController), nameof(Player.FirearmController.SetAnimatorValues));
    [PatchPrefix]
    static void Prefix(Player.FirearmController __instance) => AutoSear.Reset(__instance.Weapon);
    [PatchPostfix]
    static void Postfix(Player.FirearmController __instance) => HitchhikerFold.Equipped(__instance);
}

internal static class DriveWindow
{
    const string Flash = "590c621186f774138d11ea29", Url = "/xicarus/printer/drives";
    static bool enabled;
    static HashSet<string> files;
    static long retry;
    [ThreadStatic] internal static string opening;
    static string quest;
    static IntPtr window, condition;
    static HashSet<string> offered;

    internal static void Install()
    {
        try
        {
            new DriveAccept().Enable();
            new DriveNoAuto().Enable();
            new DriveShow().Enable();
            new DriveOpen().Enable();
            new DriveButton().Enable();
            new DriveFind().Enable();
            enabled = true;
        }
        catch (Exception ex) { Plugin.Log.LogWarning("Design handover unavailable: " + ex.Message); }
    }

    sealed class Reply
    {
        internal readonly long Started = Environment.TickCount64;
        internal volatile bool Complete;
        internal Newtonsoft.Json.Linq.JObject Data;
        internal string Error;

        internal Reply(string body) { _ = Fetch(body); }

        async System.Threading.Tasks.Task Fetch(string body)
        {
            try
            {
                var text = await SPTushonka.Common.Http.RequestHandler.PostJsonAsync(Url, body)
                    .WaitAsync(TimeSpan.FromSeconds(8)).ConfigureAwait(false);
                Data = Newtonsoft.Json.Linq.JObject.Parse(text);
            }
            catch (Exception e) { Error = e.GetType().Name; }
            finally { Complete = true; }
        }
    }

    sealed class Confirmation
    {
        internal EFT.UI.HandoverQuestItemsWindow View;
        internal IntPtr Context;
        internal HashSet<string> Offered;
        internal string Body;
        internal Reply Response;
    }

    static Reply catalog;
    static Confirmation pending, dispatch;

    internal static void Prime()
    {
        if (!enabled || files != null || catalog != null || Environment.TickCount64 < retry) return;
        retry = Environment.TickCount64 + 30000;
        catalog = new Reply("{}");
    }

    static bool Ready()
    {
        if (!enabled) return false;
        if (files != null) return true;
        Prime();
        if (catalog == null || !catalog.Complete) return false;
        var response = catalog;
        catalog = null;
        var o = response.Data;
        if (o == null || (bool?)o["ok"] != true || (string)o["protocol"] != "sts-drive-1" ||
            (string)o["action"] != "QuestHandover" || o["drives"] is not Newtonsoft.Json.Linq.JArray a ||
            a.Count == 0 || a.Count > 256) return false;
        var ids = a.Select(x => (string)x).ToHashSet();
        if (ids.Count != a.Count || ids.Any(id => id == Flash || id?.Length != 24 || !id.All(Uri.IsHexDigit))) return false;
        files = ids;
        return true;
    }

    static bool Drive(EFT.Quests.ConditionItem c) => c != null && !c.isEncoded &&
        c.dogtagLevel <= 0 && c.target != null && c.target.Contains(Flash);

    internal sealed class Scope
    {
        readonly EFT.Quests.ConditionItem item, pair;
        readonly Il2CppStringArray original, paired;
        readonly string previous;
        internal Scope(EFT.Quests.ConditionItem item, EFT.Quests.ConditionItem pair, string id)
        {
            this.item = item;
            this.pair = pair;
            previous = opening;
            original = item.target;
            paired = pair?.target;
            try
            {
                item.target = Expanded(original);
                if (pair != null) pair.target = Expanded(paired);
                if (id != null) opening = id;
            }
            catch { Restore(); throw; }
        }
        static Il2CppStringArray Expanded(Il2CppStringArray a) =>
            new Il2CppStringArray(new[] { Flash }.Concat(a).Concat(files).Distinct().ToArray());
        internal void Restore()
        {
            opening = previous;
            item.target = original;
            if (pair != null) pair.target = paired;
        }
    }

    internal static Scope Begin(EFT.Quests.Condition c, string qid = null)
    {
        try
        {
            var hand = c?.TryCast<EFT.Quests.ConditionHandoverItem>();
            if (Drive(hand))
            {
                if (Ready()) return new Scope(hand, null, qid);
                if (qid != null && catalog != null)
                    NotificationManager.DisplayMessageNotification("Checking print files. Reopen the task to include them.");
            }
        }
        catch (Exception e) { Plugin.Log.LogWarning("Design handover: " + e.Message); }
        return null;
    }

    internal static Scope Find(EFT.Quests.Quest q, EFT.Quests.ConditionFindItem find)
    {
        try
        {
            if (!enabled || !Drive(find) || q?.Conditions == null ||
                !q.Conditions.ContainsKey(EFT.Quests.EQuestStatus.AvailableForFinish)) return null;
            var rows = q.Conditions[EFT.Quests.EQuestStatus.AvailableForFinish];
            for (int i = 0; i < rows.Count; i++)
            {
                var hand = rows[i]?.TryCast<EFT.Quests.ConditionHandoverItem>();
                if (!Drive(hand) || (find.ParentId.HasValue && find.ParentId.Value.ToString() != hand.id.ToString())) continue;
                if (Ready()) return new Scope(find, hand, null);
            }
        }
        catch (Exception e) { Plugin.Log.LogWarning("Design count: " + e.Message); }
        return null;
    }

    internal static void Show(EFT.UI.HandoverQuestItemsWindow view, EFT.Quests.Condition c, Il2CppReferenceArray<Item> items)
    {
        pending = null;
        offered = null;
        if (opening == null || files == null || !Drive(c?.TryCast<EFT.Quests.ConditionHandoverItem>()) ||
            !items.Any(x => files.Contains(x.TemplateId.ToString()))) return;
        var sorted = items.OrderBy(x => x.TemplateId.ToString() == Flash ? 0 : 1).ToArray();
        for (int i = 0; i < sorted.Length; i++) items[i] = sorted[i];
        window = view.Pointer;
        condition = c.Pointer;
        quest = opening;
        offered = sorted.Select(x => x.Id).ToHashSet();
    }

    internal static bool Active(EFT.UI.HandoverQuestItemsWindow view) =>
        offered != null && view.Pointer == window && view._condition?.Pointer == condition;

    static string Selection(EFT.UI.HandoverQuestItemsWindow view)
    {
        var selected = view.ItemsToHandover;
        if (selected == null || selected.Length == 0 || selected.Length > 256 ||
            !selected.Any(x => x != null && files.Contains(x.TemplateId.ToString()))) return null;
        var hand = view._condition?.TryCast<EFT.Quests.ConditionHandoverItem>();
        if (!Drive(hand) || !selected.All(x => x != null && offered.Contains(x.Id) && x.StackObjectsCount == 1 &&
            x.PinLockState == EItemPinLockState.Free && (!hand.onlyFoundInRaid || x.SpawnedInSession) &&
            (x.TemplateId.ToString() == Flash || files.Contains(x.TemplateId.ToString()))) ||
            selected.Select(x => x.Id).Distinct().Count() != selected.Length) return null;
        return System.Text.Json.JsonSerializer.Serialize(new {
            qid = quest, conditionId = hand.id.ToString(),
            items = selected.Select(x => new { id = x.Id, count = 1 }).ToArray()
        });
    }

    static bool Live(Confirmation request)
    {
        var view = request.View;
        return view != null && ReferenceEquals(offered, request.Offered) && Active(view) &&
            view.WindowContext != null && view.WindowContext.Pointer == request.Context &&
            view.gameObject != null && view.gameObject.activeInHierarchy;
    }

    internal static void Tick()
    {
        var p = pending;
        if (p == null) return;
        try
        {
            if (!Live(p)) { pending = null; return; }
            bool expired = Environment.TickCount64 - p.Response.Started >= 8000;
            if (!expired && !p.Response.Complete) return;
            pending = null;
            if (expired || p.Response.Data == null || (bool?)p.Response.Data["ok"] != true)
            {
                if (p.Response.Error != null) Plugin.Log.LogWarning("Drive confirmation failed. " + p.Response.Error);
                NotificationManager.DisplayWarningNotification("Could not confirm these drives. Check the selection and try again.");
                return;
            }
            if (Selection(p.View) != p.Body)
            {
                NotificationManager.DisplayWarningNotification("Drive selection changed. Review it and confirm again.");
                return;
            }
            dispatch = p;
            try { p.View.Accept(); }
            finally { dispatch = null; }
        }
        catch (Exception e)
        {
            pending = null;
            Plugin.Log.LogWarning("Drive confirmation failed. " + e.Message);
        }
    }

    internal static bool Accept(EFT.UI.HandoverQuestItemsWindow view)
    {
        try
        {
            if (dispatch != null)
            {
                var p = dispatch;
                dispatch = null;
                if (view == null || view.Pointer != window || !Live(p) || Selection(view) != p.Body) return false;
                offered = null;
                return true;
            }
            if (!Active(view)) return true;
            if (pending != null) return false;
            if (!view.ItemsToHandover.Any(x => x != null && files.Contains(x.TemplateId.ToString()))) return true;
            var payload = Selection(view);
            if (payload != null && view.WindowContext != null && view.gameObject != null && view.gameObject.activeInHierarchy)
            {
                pending = new Confirmation {
                    View = view, Context = view.WindowContext.Pointer, Offered = offered,
                    Body = payload, Response = new Reply(payload)
                };
                NotificationManager.DisplayMessageNotification("Confirming selected drives...");
                return false;
            }
        }
        catch (Exception e) { Plugin.Log.LogWarning("Drive selection failed. " + e.Message); }
        NotificationManager.DisplayWarningNotification("Could not confirm these drives. Check the selection and try again.");
        return false;
    }
}

sealed class DriveButton : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() => AccessTools.DeclaredMethod(typeof(EFT.UI.QuestObjectiveView), "OnConditionChanged");
    [PatchPrefix] static void Prefix(EFT.Quests.ConditionProgressChecker __0, out DriveWindow.Scope __state) =>
        __state = DriveWindow.Begin(__0?.Condition);
    [PatchFinalizer] static void Finalizer(DriveWindow.Scope __state) => __state?.Restore();
}

sealed class DriveOpen : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() => AccessTools.DeclaredMethod(typeof(EFT.UI.QuestObjectiveView), "QuestHandover", new[] { typeof(EFT.Quests.Quest) });
    [PatchPrefix] static void Prefix(EFT.UI.QuestObjectiveView __instance, EFT.Quests.Quest __0, out DriveWindow.Scope __state) =>
        __state = DriveWindow.Begin(__instance.Condition, __0?.Id);
    [PatchFinalizer] static void Finalizer(DriveWindow.Scope __state) => __state?.Restore();
}

sealed class DriveFind : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() => AccessTools.DeclaredMethod(typeof(EFT.Quests.ConditionsConnectorsManagerQuestClientBackend), "GetFindItemConditionCount");
    [PatchPrefix] static void Prefix(EFT.Quests.Quest __0, EFT.Quests.ConditionFindItem __1, out DriveWindow.Scope __state) =>
        __state = DriveWindow.Find(__0, __1);
    [PatchFinalizer] static void Finalizer(DriveWindow.Scope __state) => __state?.Restore();
}

sealed class DriveShow : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() => AccessTools.DeclaredMethod(typeof(EFT.UI.HandoverQuestItemsWindow), "Show");
    [PatchPrefix] static void Prefix(EFT.UI.HandoverQuestItemsWindow __instance, EFT.Quests.Condition __0, Il2CppReferenceArray<Item> __2) =>
        DriveWindow.Show(__instance, __0, __2);
    [PatchPostfix] static void Postfix(EFT.UI.HandoverQuestItemsWindow __instance)
    {
        if (DriveWindow.Active(__instance)) __instance.ClearSelectedList();
    }
}

sealed class DriveAccept : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() => AccessTools.DeclaredMethod(typeof(EFT.UI.HandoverQuestItemsWindow), "Accept");
    [PatchPrefix] static bool Prefix(EFT.UI.HandoverQuestItemsWindow __instance) => DriveWindow.Accept(__instance);
}

sealed class DriveNoAuto : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() => AccessTools.DeclaredMethod(typeof(EFT.UI.HandoverSelectItemsWindow), "AutoSelectButtonPressedHandler");
    [PatchPrefix] static bool Prefix(EFT.UI.HandoverSelectItemsWindow __instance)
    {
        var view = __instance.TryCast<EFT.UI.HandoverQuestItemsWindow>();
        if (view == null || !DriveWindow.Active(view)) return true;
        NotificationManager.DisplayMessageNotification("Select drives individually to protect your print files.");
        return false;
    }
}

static class SmokeIcon
{
    static bool done;
    internal static void Step()
    {
        if (done || !ShadersFinder._isInited || ShadersFinder.SHADERS == null) return;
        const string name = "Xicarus/Smoke_Icon";
        if (ShadersFinder.SHADERS.TryGetValue(name, out var own) && own != null) { done = true; return; }
        var icon = ShadersFinder.Find("Transparent/DepthZwrite_Icon");
        if (icon == null) return;
        ShadersFinder.SHADERS[name] = icon;
        done = true;
    }
}
