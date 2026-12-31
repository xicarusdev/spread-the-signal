using System;
using System.Collections.Generic;
using System.Linq;
using EFT;
using EFT.InventoryLogic;
using UnityEngine;

namespace XicarusPrinter;

// the printer desk's own parts of printer_place.txt:
//   hide = <hideout scene path> [| level 2+]      a hideout object out of the way, at some printer levels only
//   printer2_at = dx, dy, dz                      a second printer, bench frame, its body's middle (as printer_at)
//   printer2_rot = 180                            its turn (printer_rot when left out)
//   printer2_level = 4+                           from which printer level it stands there (4+ when left out)
//   drybox_at / drybox3_at                      one or two machines, bench frame
//   drybox_rot                                   yaw of the dryer, degrees
//   drybox_socket / drybox3_socket               its wall socket, bench frame (in front of the wall under the table when left
// out)
static class Desk
{
    internal static GameObject second;
    static bool wantSecond, secondLoading;
    static int secondFailures;
    static float retrySecond;
    static Vector3 secondSpot;
    static Quaternion secondTurn;
    static int round; // counts the bench's builds: a model that loads after a newer one began is thrown away

    // Plugin.Build, before anything else: the last build's second printer goes
    internal static void Clear()
    {
        round++;
        wantSecond = secondLoading = false;
        secondFailures = 0;
        retrySecond = 0f;
        Figurine.Second = null;
        loading = dryUnlocked = false;
        ClearDry();
        feedA = feedB = null;
        figureA = figureB = pipedTo = null;
        wasRemote = hadAms = false;
        retryBox = 0f;
        boxFailures = 0;
        front = rear = on = off = null;
        tube = null;
        warmth = null;
        source = null;
        material = null;
        previousFed = roll = 0f;
        if (second != null)
            UnityEngine.Object.Destroy(second);
        second = null;
    }

    // a "hide" line's scene path, and whether the line counts at this level
    internal static bool Hides(string value, int level, out string path)
    {
        var texts = value.Split('|').Select(x => x.Trim()).ToArray();
        path = texts[0];
        return texts.Length < 2 || !texts[1].StartsWith("level") || Plugin.AtLevel(texts[1], level);
    }

    // Plugin.Build, after the first printer
    internal static void Build(Dictionary<string, string> d, Vector3 top, Quaternion frame, int level)
    {
        dryUnlocked = level >= 3;
        bench = top;
        benchRot = frame;
        socketAt = d.TryGetValue(level >= 4 ? "drybox3_socket" : "drybox_socket", out var plugged)
            ? Plugin.V(plugged)
            : new Vector3(level >= 4 ? -0.42f : 0.04f, -0.225f, 0.415f);
        var key = level >= 4 ? "drybox3_at" : "drybox_at";
        var fallback = level >= 4 ? new Vector3(-0.328f, -0.002f, -0.045f) : new Vector3(0.115f, -0.002f, -0.045f);
        dryAt = top + frame * (d.TryGetValue(key, out var offset) ? Plugin.V(offset) : fallback);
        dryTurn = frame * (d.TryGetValue("drybox_rot", out var yaw) ? Plugin.Turn(yaw) : Quaternion.identity);
        if (level < 4 || !d.TryGetValue("printer2_at", out var at))
            return;
        if (!Plugin.AtLevel("level " + (d.TryGetValue("printer2_level", out var text) ? text : "4+"), level))
            return;

        var turn = d.TryGetValue("printer2_rot", out var textR2)
            ? textR2
            : d.TryGetValue("printer_rot", out var textR1) ? textR1 : "0";
        secondSpot = top + frame * Plugin.V(at);
        secondTurn = frame * Plugin.Turn(turn);
        wantSecond = true;
        CheckSecond();
    }

    static void CheckSecond()
    {
        if (!wantSecond || second != null || secondLoading || secondFailures >= 3 || Time.unscaledTime < retrySecond)
            return;
        secondLoading = true;
        Spawn(secondSpot, secondTurn, round);
    }

    static async void Spawn(Vector3 spot, Quaternion turn, int mine)
    {
        GameObject go = null;
        try
        {
            var item = Comfort.Common.Singleton<ItemFactory>.Instance.CreateItem(
                MongoID.Generate().ToString(),
                Plugin.PrinterTpl,
                null);
            var objects = Comfort.Common.Singleton<ObjectsFactory>.Instance;
            var keys = new Il2CppSystem.Collections.Generic.List<ResourceKey>();
            keys.Add(item.Prefab);
            await objects.LoadBundlesAndCreatePools(
                ObjectsFactory.PoolsCategory.Raid,
                ObjectsFactory.AssemblyType.Local,
                keys.Cast<Il2CppSystem.Collections.Generic.ICollection<ResourceKey>>(),
                Diz.Jobs.JobYieldPriority.General,
                null,
                default);
            if (mine != round || !wantSecond)
                return;
            go = await objects.CreateItemAsync(
                item,
                EFT.CameraControl.ECameraType.Default,
                null,
                false,
                Diz.Jobs.JobYieldPriority.General);
            if (mine != round || !wantSecond || second != null)
                return;
            if (go == null)
                throw new InvalidOperationException("Missing second P1S model");
            go.name = "xicarus_printer2_area_model";
            go.transform.SetParent(null, false);
            go.transform.rotation = turn;
            go.SetActive(true);
            foreach (var c in go.GetComponentsInChildren<Collider>(true))
                c.enabled = false;
            foreach (var rb in go.GetComponentsInChildren<Rigidbody>(true))
                rb.isKinematic = true;
            var mf = go.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault();
            go.transform.position += spot - (mf != null ? mf.transform.position : go.transform.position);
            second = go;
            go = null;
            secondFailures = 0;
            Plugin.Log.LogInfo($"second printer placed on {spot}");
        }
        catch (Exception e)
        {
            if (mine != round || !wantSecond)
                return;
            secondFailures++;
            retrySecond = Time.unscaledTime + 3f * secondFailures;
            Plugin.Log.LogWarning($"Second printer load {secondFailures}/3: {e.Message}");
        }
        finally
        {
            if (mine == round)
                secondLoading = false;
            if (go != null)
                UnityEngine.Object.Destroy(go);
        }
    }

    // The one dryer supplies one physical roll. A simultaneous job keeps
    // its own preloaded spool, even if both lanes use the same material.
    internal static string[] Slots(bool ams, PrintView.Lane view, string[] loaded)
    {
        var n = ams ? 4 : 1;
        var result = new string[n];
        var remote = FromBox(view) ? material : null;
        var need = view.Feed.Where(x => !string.IsNullOrEmpty(x) && x != remote).Take(n).ToArray();
        if (ams)
        {
            for (int i = 0; i < Math.Min(n, loaded.Length); ++i)
                if (remote == null || loaded[i] != remote)
                    result[i] = loaded[i];
        }
        else if (remote == null)
            result[0] = loaded.FirstOrDefault(x => !string.IsNullOrEmpty(x));
        foreach (var tpl in need)
        {
            if (Array.IndexOf(result, tpl) >= 0)
                continue;
            var at = Array.IndexOf(result, null);
            if (at < 0)
                at = Array.FindIndex(result, x => Array.IndexOf(need, x) < 0);
            if (at >= 0)
                result[at] = tpl;
        }

        return result;
    }

    internal static bool FromBox(PrintView.Lane lane)
        => PrinterData.HasDryBox
            && DryBox.Shows(material)
            && lane == source
            && material != null
            && Array.IndexOf(lane.Feed, material) >= 0;
    static PrintView.Lane SelectDryLane(PrintView.Lane previous, string key, bool first, bool secondPresent)
    {
        var lane = PrintView.First;
        var laneB = PrintView.Second;
        if (key != null
            && ((previous == lane && first) || (previous == laneB && secondPresent))
            && Array.IndexOf(previous.Feed, key) >= 0)
            return previous;
        if (secondPresent && Fiber(laneB.Feed) != null)
            return laneB;
        if (first && Fiber(lane.Feed) != null)
            return lane;
        return null;
    }

    internal static void Look(bool ams)
    {
        CheckSecond();
        if (dryUnlocked && dry == null && !loading && boxFailures < 3 && Time.unscaledTime >= retryBox)
            SpawnDry(round);
        if (dry != null && dry.activeSelf != dryUnlocked)
            dry.SetActive(dryUnlocked);
        if (second == null)
            return;
        var slots = Slots(ams, PrintView.Second, Array.Empty<string>());
        foreach (var meshFilter in second.GetComponentsInChildren<MeshFilter>(true))
        {
            if (meshFilter.gameObject != second && meshFilter.name.StartsWith("xicarus_"))
                continue;
            var fig = Figurine.For(meshFilter, true);
            if (fig == null)
                continue;
            fig.Apply(ams);
            fig.ShowSpools(ams, slots);
            fig.PickRoll(ams, slots);
        }
    }

    static Vector3 dryAt;
    static Quaternion dryTurn;
    static bool dryUnlocked, loading;
    static GameObject dry;
    static Transform on, off, front, rear;
    static Light warmth;
    static LineRenderer tube;
    static PrintView.Lane source;
    static string material;
    static float previousFed, roll;

    static bool IsFiber(string tpl)
    {
        if (tpl == null)
            return false;
        foreach (var filament in PrinterData.Filaments)
            if (filament.Template == tpl)
                return filament.Fibre;
        return false;
    }

    static string Fiber(string[] feed)
    {
        foreach (string tpl in feed)
            if (DryBox.Draws(tpl) || IsFiber(tpl))
                return tpl;
        return null;
    }

    static Action unloadBox;
    static int boxFailures;
    static float retryBox;
    static void ClearDry()
    {
        DryBox.Detach();
        if (dry != null)
        {
            dry.SetActive(false);
            UnityEngine.Object.Destroy(dry);
        }

        dry = null;
        if (mains != null)
            UnityEngine.Object.Destroy(mains);
        mains = null;
        var release = unloadBox;
        unloadBox = null;
        try
        {
            release?.Invoke();
        }
        catch (Exception error)
        {
            Plugin.Log.LogWarning("dry box release: " + error.Message);
        }
    }

    static async void SpawnDry(int mine)
    {
        const string key = "xicarus_bench/drybox.bundle";
        loading = true;
        Action release = null;
        try
        {
            var assets = Comfort.Common.Singleton<Diz.Resources.IEasyAssets>.Instance;
            var token = EFT.EasyAssetsExtensions.Retain(assets, key, null, null);
            release = () => token.Release();
            await EFT.EasyAssetsExtensions.LoadBundles(new[] { token });
            if (mine != round || !dryUnlocked)
                return;
            var prefab = EFT.EasyAssetsExtensions.GetAsset<GameObject>(assets, key);
            if (prefab == null)
                throw new InvalidOperationException("No drybox prefab");
            dry = UnityEngine.Object.Instantiate(prefab);
            dry.name = "xicarus_drybox";
            dry.transform.position = dryAt;
            dry.transform.rotation = dryTurn;
            foreach (var c in dry.GetComponentsInChildren<Collider>(true))
                c.enabled = false;
            foreach (var rb in dry.GetComponentsInChildren<Rigidbody>(true))
                rb.isKinematic = true;
            var nodes = dry.GetComponentsInChildren<Transform>(true);
            Transform Find(string id) => nodes.First(t => t.name == id);
            front = Find("roller_front");
            rear = Find("roller_rear");
            on = Find("state_on");
            off = Find("state_off");
            warmth = Find("inner_light").gameObject.AddComponent<Light>();
            warmth.type = LightType.Point;
            warmth.range = 0.25f;
            warmth.intensity = 0.32f;
            warmth.color = new Color(1f, 0.8f, 0.56f);
            warmth.shadows = LightShadows.None;
            on.gameObject.SetActive(false);
            off.gameObject.SetActive(true);
            dry.SetActive(true);
            DryBox.Attach(dry, nodes);
            unloadBox = release;
            release = null;
            boxFailures = 0;
            try
            {
                ConnectPower(nodes.FirstOrDefault(t => t.name == "cord_LOD0"));
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("dry box lead: " + e.Message);
            }
        }
        catch (Exception ex)
        {
            if (mine != round)
                return;
            ClearDry();
            retryBox = Time.unscaledTime + 5f * ++boxFailures;
            Plugin.Log.LogWarning("dry box: " + ex.Message);
        }
        finally
        {
            if (mine == round)
                loading = false;
            try
            {
                release?.Invoke();
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("dry box release: " + e.Message);
            }
        }
    }

    // Bench coordinates. The fitted lead runs from the C8 inlet, across the back
    // edge and down in a relaxed loop to its own wall outlet. Radii are in metres.
    static List<(Vector3 at, float rx, float ry)> LeadPath(Vector3 inlet, Vector3 direction, Vector3 plug, float edge)
    {
        var path = new List<(Vector3 at, float rx, float ry)>();
        void Ring(Vector3 at, float rx = 0.0026f, float ry = 0.0026f) => path.Add((at, rx, ry));
        void Arc(Vector3 b, Vector3 c, Vector3 d, int count)
        {
            var a = path[path.Count - 1].at;
            for (int i = 1; i <= count; i++)
            {
                var t = (float)i / count;
                var u = 1f - t;
                Ring(a * (u * u * u) + b * (3f * u * u * t) + c * (3f * u * t * t) + d * (t * t * t));
            }
        }

        // Overmould and ridged flex guard on the dry box.
        Ring(inlet - direction * 0.002f, 0.0075f, 0.0047f);
        Ring(inlet + direction * 0.002f, 0.0087f, 0.0051f);
        Ring(inlet + direction * 0.019f, 0.0087f, 0.0051f);
        Ring(inlet + direction * 0.023f, 0.0054f, 0.0041f);
        for (int i = 0; i < 5; i++)
        {
            var d = inlet + direction * (0.024f + i * 0.0025f);
            var rr = 0.0042f - i * 0.00022f;
            Ring(d, rr, rr);
            Ring(d + direction * 0.0015f, rr - 0.0006f, rr - 0.0006f);
        }

        var across = new Vector3(inlet.x + (plug.x - inlet.x) * 0.17f, 0.0036f, edge - 0.025f);
        // down on the table at once: the open lid comes to 9 mm above it back there
        var low = inlet + direction * 0.115f;
        low.y = across.y;
        Arc(inlet + direction * 0.055f, low - direction * 0.045f, low, 11);
        Arc(low + direction * 0.02f, across - Vector3.forward * 0.02f, across, 5);
        var bend = new Vector3(across.x, -0.033f, edge + 0.023f);
        Arc(across + Vector3.forward * 0.036f, bend + Vector3.up * 0.035f, bend, 12);
        var dip = new Vector3((bend.x + plug.x) * 0.5f, plug.y - 0.202f, edge - 0.024f);
        var span = new Vector3((plug.x - bend.x) * 0.43f, 0f, -0.012f);
        Arc(bend - Vector3.up * 0.227f, dip - span, dip, 21);
        var rise = new Vector3(plug.x, plug.y - 0.092f, plug.z - 0.058f);
        Arc(dip + span, rise - Vector3.up * 0.089f, rise, 14);
        Arc(rise + Vector3.up * 0.073f, plug - Vector3.forward * 0.081f, plug - Vector3.forward * 0.044f, 12);
        for (int i = 0; i < 5; i++)
        {
            var at = plug - Vector3.forward * (0.043f - i * 0.0027f);
            var rr = 0.0034f + i * 0.00031f;
            Ring(at, rr, rr);
            Ring(at + Vector3.forward * 0.0015f, rr + 0.0008f, rr + 0.0008f);
        }

        Ring(plug - Vector3.forward * 0.030f, 0.008f, 0.007f);
        Ring(plug - Vector3.forward * 0.025f, 0.0125f, 0.011f);
        Ring(plug - Vector3.forward * 0.005f, 0.013f, 0.011f);
        Ring(plug + Vector3.forward * 0.002f, 0.011f, 0.010f);
        return path;
    }

    static void SweepLead(List<(Vector3 at, float rx, float ry)> rings, out Vector3[] vertices, out int[] faces)
    {
        const int sides = 12;
        vertices = new Vector3[sides * rings.Count];
        faces = new int[sides * (rings.Count - 1) * 6];
        var axis = Vector3.right;
        int w = 0;
        for (int i = 0; i < rings.Count; ++i)
        {
            var r = rings[i];
            var along = (rings[Math.Min(i + 1, rings.Count - 1)].at - rings[Math.Max(i - 1, 0)].at).normalized;
            var up = Vector3.Cross(along, axis).normalized;
            axis = Vector3.Cross(up, along).normalized;
            for (int j = 0; j < sides; ++j)
            {
                int a = sides * i + j, b = sides * i + (j + 1) % sides;
                float theta = (2f * Mathf.PI * j) / sides;
                vertices[a] = r.at + axis * (r.rx * Mathf.Cos(theta)) + up * (r.ry * Mathf.Sin(theta));
                if (i == rings.Count - 1)
                    continue;
                faces[w++] = a;
                faces[w++] = b;
                faces[w++] = a + sides;
                faces[w++] = b;
                faces[w++] = b + sides;
                faces[w++] = a + sides;
            }
        }
    }

    static Vector3 bench;
    static Quaternion benchRot;
    static Mesh mains;
    static Vector3 socketAt;
    static void ConnectPower(Transform loose)
    {
        if (loose != null)
            loose.gameObject.SetActive(false);
        var socket = Plugin.Clone("04_generator/level2/highlight_transform/socket2", benchRot);
        if (socket == null)
            return;
        socket.name = "xicarus_dryer_outlet";
        socket.transform.SetParent(dry.transform, true);
        Plugin.Sit(socket, bench + benchRot * socketAt);
        foreach (var collider in socket.GetComponentsInChildren<Collider>(true))
            collider.enabled = false;
        foreach (var rigidbody in socket.GetComponentsInChildren<Rigidbody>(true))
            rigidbody.isKinematic = true;
        var back = Quaternion.Inverse(benchRot);
        var inlet = back * (dry.transform.TransformPoint(new Vector3(-0.0099f, 0.0165f, 0.134f)) - bench);
        var forward = back * dry.transform.forward;
        var plug = socketAt + new Vector3(0f, 0.0475f, -0.026f);
        if (Plugin.Box(socket)is { } bounds)
        {
            plug = back * (bounds.center - bench);
            var ext = bounds.extents;
            var z = benchRot * Vector3.forward;
            plug.z -= Mathf.Min(0.055f, Mathf.Abs(z.x) * ext.x + Mathf.Abs(z.z) * ext.z);
        }

        var edge = 0.349f;
        if (Plugin.table != null && Plugin.Box(Plugin.table)is { } table)
        {
            var axis = benchRot * Vector3.forward;
            if (Mathf.Abs(axis.x) < 0.01f || Mathf.Abs(axis.z) < 0.01f)
                edge = Mathf.Clamp(Mathf.Abs(axis.x) * table.extents.x + Mathf.Abs(axis.z) * table.extents.z, 0.289f, 0.376f);
        }

        SweepLead(LeadPath(inlet, forward, plug, edge), out var verts, out var faces);
        var lead = new GameObject("xicarus_dryer_lead");
        lead.transform.SetParent(dry.transform, false);
        lead.transform.position = bench;
        lead.transform.rotation = benchRot;
        var source = socket.GetComponentInChildren<MeshRenderer>();
        lead.layer = source == null ? dry.layer : source.gameObject.layer;
        mains = new Mesh
        {
            name = "xicarus_dryer_lead"
        };
        mains.vertices = verts;
        mains.triangles = faces;
        mains.RecalculateNormals();
        mains.RecalculateBounds();
        lead.AddComponent<MeshFilter>().sharedMesh = mains;
        lead.AddComponent<MeshRenderer>().sharedMaterial = PrintView.Flat("201f1e", source);
    }

    static void Pipe(Figurine fig)
    {
        if (tube == null)
        {
            var go = new GameObject("xicarus_feed_tube");
            go.transform.SetParent(dry.transform, false);
            go.layer = fig.gameObject.layer;
            tube = go.AddComponent<LineRenderer>();
            tube.useWorldSpace = true;
            tube.startWidth = tube.endWidth = 0.004f;
            tube.generateLightingData = true;
            tube.sharedMaterial = PrintView.Flat("7a7b76", fig.GetComponent<Renderer>());
        }

        tube.enabled = true;
        var space = dry.transform;
        DryBox.Tube(
            tube,
            space.InverseTransformPoint(fig.transform.TransformPoint(new Vector3(0f, 0.36f, -0.21f))),
            space.InverseTransformDirection(-fig.transform.forward));
    }

    // Feed arrays are stable for the duration of a plate. Refresh the
    // cached figures immediately at plate changes, without rescanning the room.
    static string[] feedA, feedB;
    static Figurine figureA, figureB, pipedTo;
    static bool wasRemote, hadAms;
    static int filamentCount;
    static void UpdateFeeds()
    {
        var figurine = Figurine.Main;
        var figurineB = Figurine.Second;
        bool hasRoll = source != null && FromBox(source);
        bool ams = Plugin.ShownLevel() >= 2;
        if (ReferenceEquals(feedA, PrintView.First.Feed)
            && ReferenceEquals(feedB, PrintView.Second.Feed)
            && figureA == figurine
            && figureB == figurineB
            && wasRemote == hasRoll
            && hadAms == ams
            && filamentCount == PrinterData.Filaments.Count)
            return;
        if (figurine != null)
        {
            var slots = Slots(ams, PrintView.First, PrinterTabs.SlotSpools());
            figurine.ShowSpools(ams, slots);
            figurine.PickRoll(ams, slots);
        }

        if (figurineB != null)
        {
            var slots = Slots(ams, PrintView.Second, Array.Empty<string>());
            figurineB.ShowSpools(ams, slots);
            figurineB.PickRoll(ams, slots);
        }

        feedA = PrintView.First.Feed;
        feedB = PrintView.Second.Feed;
        figureA = figurine;
        figureB = figurineB;
        wasRemote = hasRoll;
        hadAms = ams;
        filamentCount = PrinterData.Filaments.Count;
    }

    internal static void TickDry()
    {
        if (dry == null || !dry.activeInHierarchy)
        {
            UpdateFeeds();
            return;
        }

        var lane = !PrinterData.HasDryBox ? null : SelectDryLane(source, material, Figurine.Main != null, Figurine.Second != null);
        var tpl = lane == null ? null : material != null && Array.IndexOf(lane.Feed, material) >= 0 ? material : Fiber(lane.Feed);
        if (material != tpl || source != lane)
        {
            source = lane;
            previousFed = lane?.motion.Fed ?? 0f;
            material = tpl;
        }

        DryBox.Tick(tpl, lane == null ? null : PrinterData.CurrentFor(lane == PrintView.First ? 1 : 2));
        var lit = PrinterData.Powered && !PrinterData.Paused;
        if (on.gameObject.activeSelf != lit)
            on.gameObject.SetActive(lit);
        if (off.gameObject.activeSelf == lit)
            off.gameObject.SetActive(!lit);
        // the tube stays where it is between prints: at the printer that was fed last
        var target = lane == PrintView.Second
            ? Figurine.Second
            : lane == PrintView.First ? Figurine.Main : pipedTo != null ? pipedTo : Figurine.Main;
        if (target != null && (target != pipedTo || tube == null))
            Pipe(target);
        pipedTo = target;
        UpdateFeeds();
        if (lane == null)
            return;
        float fed = lane.motion.Fed;
        float travel = Mathf.Max(0f, fed - previousFed);
        previousFed = fed;
        if (!lit || travel <= 0f)
            return;
        DryBox.Turn(travel);
        roll = Mathf.Repeat(roll - travel / 0.088f * Mathf.Rad2Deg * 50f, 360f);
        front.localRotation = rear.localRotation = Quaternion.Euler(roll, 0f, 0f);
    }

    // the area view's outline and the hideout editor's save (dev)
    internal static IEnumerable<GameObject> Objects() => new[]
    {
        second,
        dry
    }.Where(g => g != null);
    internal static bool Owns(Transform t)
        => (second != null && t.IsChildOf(second.transform)) || (dry != null && t.IsChildOf(dry.transform));

    // the "hide" and "move" lines a save has to keep: all but those written again (same object) in `lines`
    internal static IEnumerable<string> Kept(IEnumerable<string> file, List<string> lines)
    {
        string Key(string l) => l.Split('|', '#')[0].Replace(" ", "");
        var again = new HashSet<string>(lines.Select(Key));
        return file.Select(l => l.Trim()).Where(l => (l.StartsWith("hide") || l.StartsWith("move"))
            && l.Contains("=")
            && !again.Contains(Key(l))).ToList();
    }
}
