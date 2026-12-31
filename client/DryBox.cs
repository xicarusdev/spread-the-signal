using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Comfort.Common;
using EFT;
using EFT.Communications;
using EFT.InventoryLogic;
using UnityEngine;

namespace XicarusPrinter;

// The dry box's one spool, its lid and what is seen of both. The server alone says what lies in it (server/DryBox.cs); here it
// is shown.
// The lid swings like the printer's door and the AMS lid: Figurine.Open["drybox"], the same spring, "Open / Close dry box" in
// the prompt.
// Desk places the box and picks the printer it feeds. All numbers below are in the box's own space, meters.
static class DryBox
{
    public const string Key = "drybox";

    // ---------------------------------------------------------------- what the server says
    sealed class Roll
    {
        public string Id, Template, Job;
        public float Grams;
    }

    static Roll held; // in the box
    static List<Roll> draws = new List<Roll>(); // what the running prints take through it, by print
    static List<Roll> loose = new List<Roll>(); // what could go in, one of each filament
    static bool known, feeding;

    internal static void Read(JsonElement o)
    {
        if (!o.TryGetProperty("box", out var jsonElement) || jsonElement.ValueKind != JsonValueKind.Object)
            return;
        static string S(JsonElement e, string k)
            => e.TryGetProperty(k, out var jsonElementV) && jsonElementV.ValueKind == JsonValueKind.String
                ? jsonElementV.GetString()
                : null;
        static float N(JsonElement e, string k)
            => e.TryGetProperty(k, out var jsonElementV) && jsonElementV.ValueKind == JsonValueKind.Number
                ? (float)jsonElementV.GetDouble()
                : 0f;
        static List<Roll> L(JsonElement e, string k)
            => !e.TryGetProperty(k, out var jsonElementV) || jsonElementV.ValueKind != JsonValueKind.Array
                ? null
                : jsonElementV.EnumerateArray()
                    .Select(x => new Roll { Id = S(x, "id"), Template = S(x, "tpl"), Job = S(x, "job"), Grams = N(x, "grams") })
                    .Where(x => x.Template != null)
                    .ToList();
        held = S(jsonElement, "id") == null || S(jsonElement, "tpl") == null ? null : new Roll
        {
            Id = S(jsonElement, "id"),
            Template = S(jsonElement, "tpl"),
            Grams = N(jsonElement, "grams")
        };
        draws = L(jsonElement, "draw") ?? new List<Roll>();
        loose = L(jsonElement, "loose") ?? loose; // only with a full answer
        feeding = jsonElement.TryGetProperty("feeding", out var jsonElementF) && jsonElementF.ValueKind == JsonValueKind.True;
        known = true;
    }

    // a running print takes this filament through the box, whatever kind it is
    internal static bool Draws(string tpl)
    {
        foreach (var roll in draws)
            if (roll.Template == tpl)
                return true;
        return false;
    }

    // ---------------------------------------------------------------- the prompt
    static bool LidOpen => Figurine.Open.TryGetValue(Key, out var o) && o;
    // what the prompt depends on: it is asked for again when this changes
    internal static string Offer => box == null ? "" : $"|{LidOpen}{feeding}{held?.Id}{string.Join(",", loose.Select(l => l.Id))}";

    internal static void Prompts(HideoutPlayerOwner owner, Il2CppSystem.Collections.Generic.List<EFT.UI.InteractionAction> list)
    {
        if (box == null || !box.activeInHierarchy)
            return;
        asked = owner;
        list.Add(new EFT.UI.InteractionAction { Name = (LidOpen ? "Close" : "Open") + " dry box", Action = (System.Action)(() =>
        {
            Figurine.Open[Key] = !LidOpen;
            if (LidOpen)
                PrinterData.Refresh();
            owner.InteractionsChangedHandler();
        }) }); // open: what lies in the stash by now
        if (!LidOpen || !known || PrinterData.Busy || feeding)
            return;
        if (held != null)
            list.Add(new EFT.UI.InteractionAction { Name = "Take " + Label(held), Action = (System.Action)(() => Send(null)) });
        foreach (var roll in loose.Take(4))
        {
            var id = roll.Id;
            list.Add(new EFT.UI.InteractionAction { Name = "Load " + Label(roll), Action = (System.Action)(() => Send(id)) });
        }
    }

    static string Label(Roll r)
        => $"{PrinterData.Filaments.FirstOrDefault(f => f.Template == r.Template)?.Name ?? "spool"} · {Mathf.Max(1f, Mathf.Floor(r.Grams)):0} g";
    static void Send(string spool)
    {
        if (PrinterData.Busy)
            return;
        PrinterData.Box(spool, ok =>
        {
            if (!ok && PrinterData.Error != null)
                NotificationManager.DisplayWarningNotification(PrinterData.Error);
        });
    }

    // the lines above wait while the server is asked: they are back with its answer, not with Watch's next round
    static HideoutPlayerOwner asked;
    static bool busy;
    static void Answered()
    {
        var was = busy;
        busy = PrinterData.Busy;
        if (busy || !was || asked == null || !LidOpen)
            return;
        try
        {
            asked.InteractionsChangedHandler();
        }
        catch (Exception error)
        {
            asked = null;
            Plugin.Log.LogWarning("dry box prompt: " + error.Message);
        }
    }

    // ---------------------------------------------------------------- the model
    static GameObject box, reel, coming;
    static Transform mount, lid, outlet;
    static Quaternion shut;
    static float k, v, angle; // the lid: how far open and its rate; the spool's turn
    static bool auto; // held open for a spool that goes in or out by itself
    static Roll shown; // what the reel in the box is
    static string wanted; // the filament of the reel that is being loaded
    static int ticket, failures;
    static float retry;
    static bool loading;
    enum Step
    {
        Rest,
        Open,
        Out,
        Wait,
        In
    }

    static Step step;
    static bool still; // no one near: the spool is simply there
    static float at, takes; // seconds into the way, and what it takes
    static Vector3[] way; // evenly spaced points from the hand to the rollers
    static LineRenderer strand;
    static float grown;
    sealed class Wind
    {
        public MeshFilter Filter;
        public Mesh Source, Made;
        public int Part;
        public int[] Mine;
        public Vector3[] Original, Normal, Pos;
        public Vector2[] OriginalUv, Uv;
        public float Core, LastRadius;
    } // a winding, its full mesh and the one drawn in

    static readonly List<Wind> winds = new List<Wind>(), comingWinds = new List<Wind>();

    internal static bool Shows(string tpl) => box != null && failures < 3 && tpl != null;

    internal static void Attach(GameObject model, IEnumerable<Transform> nodes)
    {
        Detach();
        box = model;
        mount = nodes.First(t => t.name == "spool_mount");
        outlet = nodes.First(t => t.name == "filament_out");
        lid = nodes.FirstOrDefault(t => t.name == "lid");
        shut = lid != null ? lid.localRotation : Quaternion.identity;
        k = LidOpen ? 1f : 0f;
        if (lid != null)
            lid.localRotation = Swung(k);
    }

    internal static void Detach()
    {
        ticket++;
        Drop(ref reel, winds);
        Drop(ref coming, comingWinds);
        box = null;
        mount = lid = outlet = null;
        strand = null;
        shown = null;
        wanted = null;
        way = null;
        step = Step.Rest;
        auto = loading = still = false;
        k = v = angle = retry = grown = 0f;
        failures = 0;
    }

    static void Drop(ref GameObject go, List<Wind> own)
    {
        if (go != null)
        {
            go.SetActive(false);
            UnityEngine.Object.Destroy(go);
        }

        go = null;
        foreach (var wind in own)
            if (wind.Made != null)
                UnityEngine.Object.Destroy(wind.Made);
        own.Clear();
    }

    // every frame while the box stands there. tpl: the filament a print draws through it now, null for none; job: that print
    internal static void Tick(string tpl, PrinterData.Job job)
    {
        if (box == null)
            return;
        Answered();
        Swing(Mathf.Min(Time.deltaTime, 0.1f));
        if (known || tpl != null)
            Handle(Want(tpl, job));
        Strand(tpl != null && step == Step.Rest && reel != null && shown?.Template == tpl);
    }

    // what is to be seen in the box: while it feeds the filament being printed, with what the print still needs of it, else the
    // spool in it
    static Roll Want(string tpl, PrinterData.Job job)
    {
        if (tpl == null)
            return held;
        var own = held != null && held.Template == tpl;
        var draw = 0f;
        foreach (var roll in draws)
            if (roll.Template == tpl && (job == null || roll.Job == job.Id))
                draw += roll.Grams;
        var grams = (own ? held.Grams : 0f) + draw * (1f - (job?.Progress ?? 0f));
        return new Roll
        {
            Id = own ? held.Id : null,
            Template = tpl,
            Grams = known ? grams : 700f
        };
    }

    // another spool than the one that is seen. A spool the print has used up keeps its reel until the print is done
    static bool Other(Roll a, Roll b)
        => a == null || b == null ? a != b : a.Template != b.Template || a.Id != null && b.Id != null && a.Id != b.Id;

    static void Handle(Roll want)
    {
        if (want?.Template != wanted)
        {
            ticket++;
            loading = false;
            failures = 0;
            retry = 0f;
            wanted = want?.Template;
            Drop(ref coming, comingWinds);
        }

        switch (step)
        {
            case Step.Rest:
                if (!Other(shown, want))
                {
                    if (shown == null)
                        return;
                    shown.Id = want.Id ?? shown.Id;
                    if (Mathf.Abs(shown.Grams - want.Grams) >= 3f)
                    {
                        shown.Grams = want.Grams;
                        Fill(reel, winds, shown.Grams);
                    }

                    return;
                }

                if (want != null && !Fetch(want))
                    return; // its model first: the lid does not wait open for it
                if (PrinterMenuView.On)
                    return; // shown when the menu is closed
                still = Hand() == null;
                if (still)
                {
                    Drop(ref reel, winds);
                    shown = null;
                    if (want != null)
                        Seat(want);
                    return;
                }

                auto = true;
                step = Step.Open;
                return;
            case Step.Open:
                if (!Other(shown, want))
                {
                    auto = false;
                    step = Step.Rest;
                    return;
                } // called off meanwhile

                if (k < 0.97f)
                    return;
                if (reel != null)
                    Go(Step.Out);
                else
                    step = Step.Wait;
                return;
            case Step.Out:
                if (!Along(reel, true))
                    return;
                Drop(ref reel, winds);
                shown = null;
                step = Step.Wait;
                return;
            case Step.Wait:
                if (want != null && !Fetch(want))
                {
                    if (failures >= 3)
                    {
                        auto = false;
                        step = Step.Rest;
                    }

                    return;
                }

                if (want == null)
                {
                    auto = false;
                    step = Step.Rest;
                    return;
                }

                Fill(coming, comingWinds, want.Grams);
                Go(Step.In);
                Along(coming, false);
                coming.SetActive(true);
                return;
            case Step.In:
                if (coming == null)
                {
                    step = Step.Wait;
                    return;
                } // another one is wanted by now

                if (!Along(coming, false))
                    return;
                Seat(want ?? new Roll { Template = wanted });
                auto = false;
                step = Step.Rest;
                return;
        }
    }

    static void Seat(Roll want)
    {
        reel = coming;
        coming = null;
        winds.AddRange(comingWinds);
        comingWinds.Clear();
        reel.transform.SetParent(mount, false);
        mount.localRotation = Quaternion.Euler(angle, 0f, 0f);
        reel.transform.localPosition = Vector3.zero;
        reel.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);
        shown = new Roll
        {
            Id = want.Id,
            Template = want.Template,
            Grams = want.Grams
        };
        Fill(reel, winds, shown.Grams);
        reel.SetActive(true);
    }

    // ---------------------------------------------------------------- the lid: 0 shut, 1 lying open behind the box (119 degrees)
    static Quaternion Swung(float how) => shut * Quaternion.Euler(119f * how, 0f, 0f);
    static void Swing(float dt)
    {
        if (lid == null)
        {
            k = 1f;
            return;
        }

        var open = LidOpen || auto;
        var target = open ? 1f : 0f;
        if (k == target && v == 0f)
            return;
        var z = open ? Figurine.HingeZOpen : Figurine.HingeZClose;
        for (var left = dt; left > 0f; left -= 1f / 120f)
        {
            var s = Mathf.Min(left, 1f / 120f);
            v += (Figurine.HingeW * Figurine.HingeW * (target - k) - 2f * z * Figurine.HingeW * v) * s;
            k += v * s;
            if (!open && k < 0f)
            {
                k = 0f;
                v = -v * Figurine.HingeBounce;
            } // the latch

            if (open && k > 1f)
            {
                k = 1f;
                v = -v * Figurine.HingeBounce;
            } // its stop: a little further and it would be in the table
        }

        if (Mathf.Abs(k - target) < 0.0005f && Mathf.Abs(v) < 0.005f)
        {
            k = target;
            v = 0f;
        }

        lid.localRotation = Swung(k);
    }

    // ---------------------------------------------------------------- a spool's way in, and the same way back out
    // from the rollers up behind the front, over the box and down to the player. Checked against the box and the open lid: 3 mm
    // at the least
    static readonly Vector3 Rollers = new Vector3(0f, 0.1461f, 0.0295f);
    static readonly Vector3[] Over =
    {
        new Vector3(0f, 0.440f, -0.420f),
        new Vector3(0f, 0.462f, -0.200f),
        new Vector3(0f, 0.462f, -0.020f),
        new Vector3(0f, 0.400f, 0.092f),
        new Vector3(0f, 0.300f, 0.128f),
        new Vector3(0f, 0.215f, 0.100f),
        new Vector3(0f, 0.170f, 0.047f),
        Rollers
    };

    // under the picture, where the player's hands are. Null: no one near enough to see a spool carried
    static Vector3? Hand()
    {
        var cam = Camera.main;
        if (cam == null || box == null)
            return null;
        var transformC = cam.transform;
        var p = box.transform.InverseTransformPoint(transformC.position + transformC.forward * 0.18f - transformC.up * 0.5f);
        if (p.z > -0.15f || p.magnitude > 2.2f)
            return null; // beside or behind it, or far off
        p.z = Mathf.Min(p.z, -0.5f);
        return p;
    }

    static void Go(Step next)
    {
        var points = new List<Vector3>();
        points.Add(Hand() ?? new Vector3(0f, 0.25f, -0.95f));
        points.AddRange(Over);
        way = Even(points, 96, out var length);
        takes = Mathf.Clamp(length / 0.95f, 1.0f, 1.9f);
        at = 0f;
        step = next;
    }

    // a smooth curve through the points, cut into even steps
    internal static Vector3[] Even(List<Vector3> p, int count, out float length)
    {
        var fine = new List<Vector3>();
        for (var i = 0; i + 1 < p.Count; i++)
        {
            Vector3 b = p[i], c = p[i + 1], a = i > 0 ? p[i - 1] : b * 2f - c, d = i + 2 < p.Count ? p[i + 2] : c * 2f - b;
            float ab = Mathf.Sqrt((b - a).magnitude), bc = Mathf.Sqrt((c - b).magnitude), cd = Mathf.Sqrt((d - c).magnitude);
            var m1 = ((b - a) / ab - (c - a) / (ab + bc) + (c - b) / bc) * bc;
            var m2 = ((c - b) / bc - (d - b) / (bc + cd) + (d - c) / cd) * bc;
            for (var j = 0; j < 32; j++)
            {
                float t = j / 32f, t2 = t * t, t3 = t2 * t;
                fine.Add(b * (2f * t3 - 3f * t2 + 1f) + m1 * (t3 - 2f * t2 + t) + c * (3f * t2 - 2f * t3) + m2 * (t3 - t2));
            }
        }

        fine.Add(p[p.Count - 1]);
        length = 0f;
        for (var i = 1; i < fine.Count; i++)
            length += (fine[i] - fine[i - 1]).magnitude;
        var made = new Vector3[count + 1];
        float gone = 0f;
        var n = 1;
        made[0] = fine[0];
        for (var i = 1; i < fine.Count; i++)
        {
            var part = (fine[i] - fine[i - 1]).magnitude;
            while (n < count && gone + part >= length * n / count)
            {
                made[n] = Vector3.Lerp(fine[i - 1], fine[i], part > 0f ? (length * n / count - gone) / part : 0f);
                n++;
            }

            gone += part;
        }

        for (; n <= count; n++)
            made[n] = fine[fine.Count - 1];
        return made;
    }

    // moves the reel on; true when it is there. Slow at both ends
    static bool Along(GameObject go, bool back)
    {
        if (go == null || way == null)
            return true;
        at += Mathf.Min(Time.deltaTime, 0.05f);
        var t = Mathf.Clamp01(at / takes);
        var s = t * t * t * (t * (6f * t - 15f) + 10f);
        var f = (back ? 1f - s : s) * (way.Length - 1);
        var i = Mathf.Min((int)f, way.Length - 2);
        if (go.transform.parent != box.transform)
            go.transform.SetParent(box.transform, false);
        go.transform.localPosition = Vector3.Lerp(way[i], way[i + 1], f - i);
        go.transform.localRotation = Quaternion.Euler(angle, 0f, 0f) * Quaternion.Euler(0f, -90f, 0f);
        return t >= 1f;
    }

    // ---------------------------------------------------------------- the reel: the filament's own item model, wound as full as
    // it is
    static bool Fetch(Roll want)
    {
        if (coming != null)
            return true;
        if (!loading && failures < 3 && Time.unscaledTime >= retry)
            Load(want.Template, ticket);
        return false;
    }

    static async void Load(string tpl, int mine)
    {
        loading = true;
        GameObject go = null;
        try
        {
            var item = Singleton<ItemFactory>.Instance.CreateItem(MongoID.Generate().ToString(), tpl, null);
            var objects = Singleton<ObjectsFactory>.Instance;
            var keys = new Il2CppSystem.Collections.Generic.List<ResourceKey>();
            keys.Add(item.Prefab);
            await objects.LoadBundlesAndCreatePools(
                ObjectsFactory.PoolsCategory.Raid,
                ObjectsFactory.AssemblyType.Local,
                keys.Cast<Il2CppSystem.Collections.Generic.ICollection<ResourceKey>>(),
                Diz.Jobs.JobYieldPriority.General,
                null,
                default);
            if (mine != ticket || mount == null)
                return;
            go = await objects.CreateItemAsync(
                item,
                EFT.CameraControl.ECameraType.Default,
                null,
                false,
                Diz.Jobs.JobYieldPriority.General);
            if (mine != ticket || mount == null)
                return;
            if (go == null)
                throw new InvalidOperationException("no model");
            go.SetActive(false);
            foreach (var c in go.GetComponentsInChildren<Collider>(true))
                c.enabled = false;
            foreach (var rb in go.GetComponentsInChildren<Rigidbody>(true))
                rb.isKinematic = true;
            go.name = "xicarus_dry_spool";
            coming = go;
            go = null;
            failures = 0;
        }
        catch (Exception e)
        {
            if (mine != ticket)
                return;
            retry = Time.unscaledTime + 5f * ++failures;
            Plugin.Log.LogWarning("dry box spool: " + e.Message);
        }
        finally
        {
            if (go != null)
                UnityEngine.Object.Destroy(go);
            if (mine == ticket)
                loading = false;
        }
    }

    const float Rim = 0.090f, FullGrams = 1000f;
    static float Wound(float grams, float core)
        => Mathf.Sqrt(core * core + Mathf.Clamp(grams / FullGrams, 0.004f, 1f) * (Rim * Rim - core * core));

    // The winding is its own part of the model (material spool_<filament>; the reel's are spool_body and spool_clear): drawn in
    // toward the core
    // for a spool that is not full. The face's picture keeps its scale; the loose end clipped to the rim goes in, it is the end
    // being fed.
    static float radius = Rim;
    static void Fill(GameObject go, List<Wind> own, float grams)
    {
        if (go == null)
            return;
        if (own.Count == 0)
            foreach (var meshFilter in go.GetComponentsInChildren<MeshFilter>(true))
            {
                var meshRenderer = meshFilter.GetComponent<MeshRenderer>();
                var full = meshFilter.sharedMesh;
                if (meshRenderer == null || full == null || !full.isReadable)
                    continue;
                var mats = meshRenderer.sharedMaterials;
                for (var i = 0; i < mats.Length && i < full.subMeshCount; i++)
                    if (mats[i] != null
                        && mats[i].name.StartsWith("spool_")
                        && !mats[i].name.StartsWith("spool_body")
                        && !mats[i].name.StartsWith("spool_clear"))
                    {
                        own.Add(new Wind { Filter = meshFilter, Source = full, Part = i });
                        break;
                    }
            }

        foreach (var wind in own)
        {
            if (wind.Mine == null)
            {
                wind.Original = wind.Source.vertices;
                wind.Normal = wind.Source.normals;
                wind.OriginalUv = wind.Source.uv;
                wind.Pos = (Vector3[])wind.Original.Clone();
                wind.Uv = (Vector2[])wind.OriginalUv.Clone();
                var mine = new HashSet<int>((int[])wind.Source.GetTriangles(wind.Part));
                var r0 = float.MaxValue;
                foreach (var i in mine)
                {
                    var p = wind.Original[i];
                    r0 = MathF.Min(r0, MathF.Sqrt(p.x * p.x + p.y * p.y));
                }

                wind.Core = r0 is> 0.03f and < 0.06f ? r0 : 0.048f;
                wind.Mine = mine.ToArray();
            }

            radius = Wound(grams, wind.Core);
            if (wind.Made != null && wind.LastRadius == radius)
                continue;
            // Always deform from the immutable full roll, never from a previous fill.
            foreach (var i in wind.Mine)
            {
                wind.Pos[i] = wind.Original[i];
                wind.Uv[i] = wind.OriginalUv[i];
                Draw(ref wind.Pos[i], wind.Normal[i], ref wind.Uv[i], wind.Core, radius);
            }

            if (wind.Made == null)
            {
                wind.Made = UnityEngine.Object.Instantiate(wind.Source);
                wind.Made.name = "xicarus_wound";
            }

            wind.Made.vertices = wind.Pos;
            wind.Made.uv = wind.Uv;
            wind.Filter.sharedMesh = wind.Made;
            wind.LastRadius = radius;
        }

        if (own.Count == 0)
            radius = Rim;
    }

    internal static void Draw(ref Vector3 p, Vector3 n, ref Vector2 t, float core, float to)
    {
        var r = MathF.Sqrt(p.x * p.x + p.y * p.y);
        if (r < 0.03f)
            return;
        float next;
        if (MathF.Abs(p.z) > 0.0297f || t.y > 0.965f && p.z > 0.027f)
        {
            next = MathF.Min(r, to - 0.003f);
            p.z = MathF.Min(p.z, 0.026f);
        }
        else
            next = r <= core ? r : core + (r - core) * (to - core) / (Rim - core);
        if (MathF.Abs(n.z) > 0.7f && t.y < 0.31f)
            t.y -= 6.15f * (r - next);
        p.x *= next / r;
        p.y *= next / r;
    }

    // ---------------------------------------------------------------- feeding
    // travel: meters of filament drawn since the last frame
    internal static void Turn(float travel)
    {
        if (reel == null || step != Step.Rest)
            return;
        angle = Mathf.Repeat(angle + travel / Mathf.Max(0.04f, radius) * Mathf.Rad2Deg, 360f);
        mount.localRotation = Quaternion.Euler(angle, 0f, 0f);
    }

    // the filament from the front of the winding straight up into the outlet. It grows in when a print begins
    static void Strand(bool on)
    {
        grown = on ? Mathf.Min(1f, grown + Time.deltaTime * 1.6f) : 0f;
        if (!on)
        {
            if (strand != null)
                strand.enabled = false;
            return;
        }

        var hex = PrinterTabs.SpoolInfo(shown.Template).hex;
        if (strand == null)
        {
            var go = new GameObject("xicarus_dry_strand");
            go.layer = box.layer;
            go.transform.SetParent(box.transform, false);
            strand = go.AddComponent<LineRenderer>();
            strand.useWorldSpace = false;
            strand.startWidth = strand.endWidth = 0.00175f;
            strand.generateLightingData = true;
            strand.positionCount = 2;
        }

        strand.enabled = true;
        strand.sharedMaterial = PrintView.Flat(hex, reel.GetComponentInChildren<MeshRenderer>());
        var top = new Vector3(0f, 0.2560f, -0.0580f);
        var from = Leaves(top, radius);
        strand.SetPosition(0, from);
        strand.SetPosition(1, Vector3.Lerp(from, top, grown));
    }

    // where a line up to the outlet touches the winding, on its front
    internal static Vector3 Leaves(Vector3 top, float r)
    {
        float y = top.y - Rollers.y, z = top.z - Rollers.z, d = Mathf.Sqrt(y * y + z * z);
        var a = Mathf.Atan2(z, y) - Mathf.Acos(Mathf.Clamp(r / d, 0f, 1f));
        return new Vector3(0f, Rollers.y + r * Mathf.Cos(a), Rollers.z + r * Mathf.Sin(a));
    }

    // the tube from the box's outlet to the printer: up, over to the gap beside the box (the lid and the spools need the
    // middle), back through it
    // and round behind the printer. end and back: the printer's inlet and the way out of it, in the box's space
    internal static void Tube(LineRenderer tube, Vector3 end, Vector3 back)
    {
        var o = new Vector3(0f, 0.2844f, -0.0580f);
        var turn = new Vector3(0.054f, 0.309f, -0.046f);
        var corner = new Vector3(0.054f, 0.372f, 0.330f);
        const int n = 16;
        tube.positionCount = 3 * n + 1;
        for (var i = 0; i <= n; i++)
        {
            var t = i / (float)n;
            tube.SetPosition(
                i,
                box.transform.TransformPoint(Bezier(
                    o,
                    o + new Vector3(0f, 0.036f, 0f),
                    turn + new Vector3(0f, 0.010f, -0.045f),
                    turn,
                    t)));
            tube.SetPosition(
                n + i,
                box.transform.TransformPoint(Bezier(
                    turn,
                    turn + new Vector3(0f, -0.018f, 0.081f),
                    corner - new Vector3(0f, 0.004f, 0.12f),
                    corner,
                    t)));
            tube.SetPosition(
                2 * n + i,
                box.transform.TransformPoint(Bezier(corner, corner + new Vector3(0f, 0.0015f, 0.045f), end + back * 0.09f, end, t)));
        }
    }

    static Vector3 Bezier(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t)
    {
        var u = 1f - t;
        return a * (u * u * u) + b * (3f * u * u * t) + c * (3f * u * t * t) + d * (t * t * t);
    }
}
