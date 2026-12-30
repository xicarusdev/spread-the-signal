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

static class DryBox
{
    public const string Key = "drybox";

    sealed class Roll { public string Id, Template, Job; public float Grams; }
    static Roll held;
    static List<Roll> draws = new List<Roll>();
    static List<Roll> loose = new List<Roll>();
    static bool known, feeding;

    internal static void Read(JsonElement o)
    {
        if (!o.TryGetProperty("box", out var b) || b.ValueKind != JsonValueKind.Object) return;
        static string S(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        static float N(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? (float)v.GetDouble() : 0f;
        static List<Roll> L(JsonElement e, string k) => !e.TryGetProperty(k, out var v) || v.ValueKind != JsonValueKind.Array ? null
            : v.EnumerateArray().Select(x => new Roll { Id = S(x, "id"), Template = S(x, "tpl"), Job = S(x, "job"), Grams = N(x, "grams") }).Where(x => x.Template != null).ToList();
        held = S(b, "id") == null || S(b, "tpl") == null ? null : new Roll { Id = S(b, "id"), Template = S(b, "tpl"), Grams = N(b, "grams") };
        draws = L(b, "draw") ?? new List<Roll>();
        loose = L(b, "loose") ?? loose;
        feeding = b.TryGetProperty("feeding", out var f) && f.ValueKind == JsonValueKind.True;
        known = true;
    }

    internal static bool Draws(string tpl) { foreach (var d in draws) if (d.Template == tpl) return true; return false; }

    static bool LidOpen => Figurine.Open.TryGetValue(Key, out var o) && o;
    internal static string Offer => box == null ? "" : $"|{LidOpen}{feeding}{held?.Id}{string.Join(",", loose.Select(l => l.Id))}";

    internal static void Prompts(HideoutPlayerOwner owner, Il2CppSystem.Collections.Generic.List<EFT.UI.InteractionAction> list)
    {
        if (box == null || !box.activeInHierarchy) return;
        asked = owner;
        list.Add(new EFT.UI.InteractionAction { Name = (LidOpen ? "Close" : "Open") + " dry box", Action = (System.Action)(() => { Figurine.Open[Key] = !LidOpen; if (LidOpen) PrinterData.Refresh(); owner.InteractionsChangedHandler(); }) });
        if (!LidOpen || !known || PrinterData.Busy || feeding) return;
        if (held != null) list.Add(new EFT.UI.InteractionAction { Name = "Take " + Label(held), Action = (System.Action)(() => Send(null)) });
        foreach (var r in loose.Take(4))
        {
            var id = r.Id;
            list.Add(new EFT.UI.InteractionAction { Name = "Load " + Label(r), Action = (System.Action)(() => Send(id)) });
        }
    }
    static string Label(Roll r) => $"{PrinterData.Filaments.FirstOrDefault(f => f.Template == r.Template)?.Name ?? "spool"} · {Mathf.Max(1f, Mathf.Floor(r.Grams)):0} g";
    static void Send(string spool)
    {
        if (PrinterData.Busy) return;
        PrinterData.Box(spool, ok => { if (!ok && PrinterData.Error != null) NotificationManager.DisplayWarningNotification(PrinterData.Error); });
    }

    static HideoutPlayerOwner asked;
    static bool busy;
    static void Answered()
    {
        var was = busy;
        busy = PrinterData.Busy;
        if (busy || !was || asked == null || !LidOpen) return;
        try { asked.InteractionsChangedHandler(); }
        catch (Exception e) { asked = null; Plugin.Log.LogWarning("dry box prompt: " + e.Message); }
    }

    static GameObject box, reel, coming;
    static Transform mount, lid, outlet;
    static Quaternion shut;
    static float k, v, angle;
    static bool auto;
    static Roll shown;
    static string wanted;
    static int ticket, failures;
    static float retry;
    static bool loading;
    enum Step { Rest, Open, Out, Wait, In }
    static Step step;
    static bool still;
    static float at, takes;
    static Vector3[] way;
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
    }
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
        if (lid != null) lid.localRotation = Swung(k);
    }

    internal static void Detach()
    {
        ticket++;
        Drop(ref reel, winds);
        Drop(ref coming, comingWinds);
        box = null; mount = lid = outlet = null; strand = null; shown = null; wanted = null; way = null;
        step = Step.Rest; auto = loading = still = false; k = v = angle = retry = grown = 0f; failures = 0;
    }

    static void Drop(ref GameObject go, List<Wind> own)
    {
        if (go != null) { go.SetActive(false); UnityEngine.Object.Destroy(go); }
        go = null;
        foreach (var w in own) if (w.Made != null) UnityEngine.Object.Destroy(w.Made);
        own.Clear();
    }

    internal static void Tick(string tpl, PrinterData.Job job)
    {
        if (box == null) return;
        Answered();
        Swing(Mathf.Min(Time.deltaTime, 0.1f));
        if (known || tpl != null) Handle(Want(tpl, job));
        Strand(tpl != null && step == Step.Rest && reel != null && shown?.Template == tpl);
    }

    static Roll Want(string tpl, PrinterData.Job job)
    {
        if (tpl == null) return held;
        var own = held != null && held.Template == tpl;
        var draw = 0f;
        foreach (var d in draws) if (d.Template == tpl && (job == null || d.Job == job.Id)) draw += d.Grams;
        var grams = (own ? held.Grams : 0f) + draw * (1f - (job?.Progress ?? 0f));
        return new Roll { Id = own ? held.Id : null, Template = tpl, Grams = known ? grams : 700f };
    }

    static bool Other(Roll a, Roll b) => a == null || b == null ? a != b : a.Template != b.Template || a.Id != null && b.Id != null && a.Id != b.Id;

    static void Handle(Roll want)
    {
        if (want?.Template != wanted)
        {
            ticket++; loading = false; failures = 0; retry = 0f; wanted = want?.Template;
            Drop(ref coming, comingWinds);
        }
        switch (step)
        {
            case Step.Rest:
                if (!Other(shown, want))
                {
                    if (shown == null) return;
                    shown.Id = want.Id ?? shown.Id;
                    if (Mathf.Abs(shown.Grams - want.Grams) >= 3f) { shown.Grams = want.Grams; Fill(reel, winds, shown.Grams); }
                    return;
                }
                if (want != null && !Fetch(want)) return;
                if (PrinterMenuView.On) return;
                still = Hand() == null;
                if (still) { Drop(ref reel, winds); shown = null; if (want != null) Seat(want); return; }
                auto = true; step = Step.Open;
                return;
            case Step.Open:
                if (!Other(shown, want)) { auto = false; step = Step.Rest; return; }
                if (k < 0.97f) return;
                if (reel != null) Go(Step.Out); else step = Step.Wait;
                return;
            case Step.Out:
                if (!Along(reel, true)) return;
                Drop(ref reel, winds); shown = null; step = Step.Wait;
                return;
            case Step.Wait:
                if (want != null && !Fetch(want)) { if (failures >= 3) { auto = false; step = Step.Rest; } return; }
                if (want == null) { auto = false; step = Step.Rest; return; }
                Fill(coming, comingWinds, want.Grams);
                Go(Step.In);
                Along(coming, false);
                coming.SetActive(true);
                return;
            case Step.In:
                if (coming == null) { step = Step.Wait; return; }
                if (!Along(coming, false)) return;
                Seat(want ?? new Roll { Template = wanted });
                auto = false; step = Step.Rest;
                return;
        }
    }

    static void Seat(Roll want)
    {
        reel = coming; coming = null;
        winds.AddRange(comingWinds); comingWinds.Clear();
        reel.transform.SetParent(mount, false);
        mount.localRotation = Quaternion.Euler(angle, 0f, 0f);
        reel.transform.localPosition = Vector3.zero;
        reel.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);
        shown = new Roll { Id = want.Id, Template = want.Template, Grams = want.Grams };
        Fill(reel, winds, shown.Grams);
        reel.SetActive(true);
    }

    static Quaternion Swung(float how) => shut * Quaternion.Euler(119f * how, 0f, 0f);
    static void Swing(float dt)
    {
        if (lid == null) { k = 1f; return; }
        var open = LidOpen || auto;
        var target = open ? 1f : 0f;
        if (k == target && v == 0f) return;
        var z = open ? Figurine.HingeZOpen : Figurine.HingeZClose;
        for (var left = dt; left > 0f; left -= 1f / 120f)
        {
            var s = Mathf.Min(left, 1f / 120f);
            v += (Figurine.HingeW * Figurine.HingeW * (target - k) - 2f * z * Figurine.HingeW * v) * s;
            k += v * s;
            if (!open && k < 0f) { k = 0f; v = -v * Figurine.HingeBounce; }
            if (open && k > 1f) { k = 1f; v = -v * Figurine.HingeBounce; }
        }
        if (Mathf.Abs(k - target) < 0.0005f && Mathf.Abs(v) < 0.005f) { k = target; v = 0f; }
        lid.localRotation = Swung(k);
    }

    static readonly Vector3 Rollers = new Vector3(0f, 0.1461f, 0.0295f);
    static readonly Vector3[] Over =
    {
        new Vector3(0f, 0.440f, -0.420f), new Vector3(0f, 0.462f, -0.200f), new Vector3(0f, 0.462f, -0.020f), new Vector3(0f, 0.400f, 0.092f),
        new Vector3(0f, 0.300f, 0.128f), new Vector3(0f, 0.215f, 0.100f), new Vector3(0f, 0.170f, 0.047f), Rollers
    };

    static Vector3? Hand()
    {
        var cam = Camera.main;
        if (cam == null || box == null) return null;
        var c = cam.transform;
        var p = box.transform.InverseTransformPoint(c.position + c.forward * 0.18f - c.up * 0.5f);
        if (p.z > -0.15f || p.magnitude > 2.2f) return null;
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
        for (var i = 1; i < fine.Count; i++) length += (fine[i] - fine[i - 1]).magnitude;
        var made = new Vector3[count + 1];
        float gone = 0f; var n = 1;
        made[0] = fine[0];
        for (var i = 1; i < fine.Count; i++)
        {
            var part = (fine[i] - fine[i - 1]).magnitude;
            while (n < count && gone + part >= length * n / count) { made[n] = Vector3.Lerp(fine[i - 1], fine[i], part > 0f ? (length * n / count - gone) / part : 0f); n++; }
            gone += part;
        }
        for (; n <= count; n++) made[n] = fine[fine.Count - 1];
        return made;
    }

    static bool Along(GameObject go, bool back)
    {
        if (go == null || way == null) return true;
        at += Mathf.Min(Time.deltaTime, 0.05f);
        var t = Mathf.Clamp01(at / takes);
        var s = t * t * t * (t * (6f * t - 15f) + 10f);
        var f = (back ? 1f - s : s) * (way.Length - 1);
        var i = Mathf.Min((int)f, way.Length - 2);
        if (go.transform.parent != box.transform) go.transform.SetParent(box.transform, false);
        go.transform.localPosition = Vector3.Lerp(way[i], way[i + 1], f - i);
        go.transform.localRotation = Quaternion.Euler(angle, 0f, 0f) * Quaternion.Euler(0f, -90f, 0f);
        return t >= 1f;
    }

    static bool Fetch(Roll want)
    {
        if (coming != null) return true;
        if (!loading && failures < 3 && Time.unscaledTime >= retry) Load(want.Template, ticket);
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
            await objects.LoadBundlesAndCreatePools(ObjectsFactory.PoolsCategory.Raid, ObjectsFactory.AssemblyType.Local,
                keys.Cast<Il2CppSystem.Collections.Generic.ICollection<ResourceKey>>(), Diz.Jobs.JobYieldPriority.General, null, default);
            if (mine != ticket || mount == null) return;
            go = await objects.CreateItemAsync(item, EFT.CameraControl.ECameraType.Default, null, false, Diz.Jobs.JobYieldPriority.General);
            if (mine != ticket || mount == null) return;
            if (go == null) throw new InvalidOperationException("no model");
            go.SetActive(false);
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) c.enabled = false;
            foreach (var rb in go.GetComponentsInChildren<Rigidbody>(true)) rb.isKinematic = true;
            go.name = "xicarus_dry_spool";
            coming = go;
            go = null;
            failures = 0;
        }
        catch (Exception e)
        {
            if (mine != ticket) return;
            retry = Time.unscaledTime + 5f * ++failures;
            Plugin.Log.LogWarning("dry box spool: " + e.Message);
        }
        finally
        {
            if (go != null) UnityEngine.Object.Destroy(go);
            if (mine == ticket) loading = false;
        }
    }

    const float Rim = 0.090f, FullGrams = 1000f;
    static float Wound(float grams, float core) => Mathf.Sqrt(core * core + Mathf.Clamp(grams / FullGrams, 0.004f, 1f) * (Rim * Rim - core * core));

    static float radius = Rim;
    static void Fill(GameObject go, List<Wind> own, float grams)
    {
        if (go == null) return;
        if (own.Count == 0)
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
            {
                var r = mf.GetComponent<MeshRenderer>();
                var full = mf.sharedMesh;
                if (r == null || full == null || !full.isReadable) continue;
                var mats = r.sharedMaterials;
                for (var i = 0; i < mats.Length && i < full.subMeshCount; i++)
                    if (mats[i] != null && mats[i].name.StartsWith("spool_") && !mats[i].name.StartsWith("spool_body") && !mats[i].name.StartsWith("spool_clear")) { own.Add(new Wind { Filter = mf, Source = full, Part = i }); break; }
            }
        foreach (var w in own)
        {
            if (w.Mine == null)
            {
                w.Original = w.Source.vertices;
                w.Normal = w.Source.normals;
                w.OriginalUv = w.Source.uv;
                w.Pos = (Vector3[])w.Original.Clone();
                w.Uv = (Vector2[])w.OriginalUv.Clone();
                var mine = new HashSet<int>((int[])w.Source.GetTriangles(w.Part));
                var r0 = float.MaxValue;
                foreach (var i in mine)
                {
                    var p = w.Original[i];
                    r0 = MathF.Min(r0, MathF.Sqrt(p.x * p.x + p.y * p.y));
                }
                w.Core = r0 is > 0.03f and < 0.06f ? r0 : 0.048f;
                w.Mine = mine.ToArray();
            }
            radius = Wound(grams, w.Core);
            if (w.Made != null && w.LastRadius == radius) continue;
            foreach (var i in w.Mine)
            {
                w.Pos[i] = w.Original[i]; w.Uv[i] = w.OriginalUv[i];
                Draw(ref w.Pos[i], w.Normal[i], ref w.Uv[i], w.Core, radius);
            }
            if (w.Made == null)
            {
                w.Made = UnityEngine.Object.Instantiate(w.Source);
                w.Made.name = "xicarus_wound";
            }
            w.Made.vertices = w.Pos;
            w.Made.uv = w.Uv;
            w.Filter.sharedMesh = w.Made;
            w.LastRadius = radius;
        }
        if (own.Count == 0) radius = Rim;
    }

    internal static void Draw(ref Vector3 p, Vector3 n, ref Vector2 t, float core, float to)
    {
        var r = MathF.Sqrt(p.x * p.x + p.y * p.y);
        if (r < 0.03f) return;
        float next;
        if (MathF.Abs(p.z) > 0.0297f || t.y > 0.965f && p.z > 0.027f) { next = MathF.Min(r, to - 0.003f); p.z = MathF.Min(p.z, 0.026f); }
        else next = r <= core ? r : core + (r - core) * (to - core) / (Rim - core);
        if (MathF.Abs(n.z) > 0.7f && t.y < 0.31f) t.y -= 6.15f * (r - next);
        p.x *= next / r; p.y *= next / r;
    }

    internal static void Turn(float travel)
    {
        if (reel == null || step != Step.Rest) return;
        angle = Mathf.Repeat(angle + travel / Mathf.Max(0.04f, radius) * Mathf.Rad2Deg, 360f);
        mount.localRotation = Quaternion.Euler(angle, 0f, 0f);
    }

    static void Strand(bool on)
    {
        grown = on ? Mathf.Min(1f, grown + Time.deltaTime * 1.6f) : 0f;
        if (!on) { if (strand != null) strand.enabled = false; return; }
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

    internal static Vector3 Leaves(Vector3 top, float r)
    {
        float y = top.y - Rollers.y, z = top.z - Rollers.z, d = Mathf.Sqrt(y * y + z * z);
        var a = Mathf.Atan2(z, y) - Mathf.Acos(Mathf.Clamp(r / d, 0f, 1f));
        return new Vector3(0f, Rollers.y + r * Mathf.Cos(a), Rollers.z + r * Mathf.Sin(a));
    }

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
            tube.SetPosition(i, box.transform.TransformPoint(Bezier(o, o + new Vector3(0f, 0.036f, 0f), turn + new Vector3(0f, 0.010f, -0.045f), turn, t)));
            tube.SetPosition(n + i, box.transform.TransformPoint(Bezier(turn, turn + new Vector3(0f, -0.018f, 0.081f), corner - new Vector3(0f, 0.004f, 0.12f), corner, t)));
            tube.SetPosition(2 * n + i, box.transform.TransformPoint(Bezier(corner, corner + new Vector3(0f, 0.0015f, 0.045f), end + back * 0.09f, end, t)));
        }
    }
    static Vector3 Bezier(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t) { var u = 1f - t; return a * (u * u * u) + b * (3f * u * u * t) + c * (3f * u * t * t) + d * (t * t * t); }
}
