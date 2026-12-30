using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using BepInEx.Unity.IL2CPP.Configuration;
using EFT;
using EFT.InventoryLogic;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using RootMotion.FinalIK;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace XicarusPoser
{

[BepInPlugin("com.xicarus.poser", "xicarus-Poser", "1.0.0")]
[BepInDependency("com.sptushonka.core")]
public class Plugin : BasePlugin
{
    public static string Dir;
    public new static BepInEx.Logging.ManualLogSource Log;
    public static ConfigEntry<bool> EditorOn;
    public static ConfigEntry<KeyboardShortcut> EditorKey;

    public override void Load()
    {
        Dir = System.IO.Path.Combine(BepInEx.Paths.PluginPath, "xicarus-poser");
        Log = base.Log;
        Poses.Load();

        EditorOn = Config.Bind("Editor", "Enabled", false, "The pose editor (its key opens it while a gun is in hand)");

        EditorKey = Config.Bind("Editor", "Key", new KeyboardShortcut(KeyCode.F7), "Opens and closes the pose editor");
        foreach (var patch in new ModulePatch[] { new ShiftPatch(), new ElbowPatch(), new IkPatch(), new LatePatch() })
            try { patch.Enable(); } catch (Exception e) { Log.LogError($"patch {patch.GetType().Name} is off: {e.Message}"); }
        AddComponent<PoserBehaviour>();
        Log.LogInfo($"poses: {Poses.All.Count} guns");
    }
}

public class PoserBehaviour : MonoBehaviour
{
    public PoserBehaviour(IntPtr pointer) : base(pointer) { }

    static InputPatch editorInput;
    static bool editorEnabled, guiRegistered;
    PoserEditorGui gui;

    static void EditorInput(bool enable)
    {
        if (enable == editorEnabled) return;
        editorEnabled = enable;
        try
        {
            if (enable)
            {
                if (!guiRegistered)
                {
                    Il2CppInterop.Runtime.Injection.ClassInjector.RegisterTypeInIl2Cpp<PoserEditorGui>();
                    guiRegistered = true;
                }
                var patch = new InputPatch();
                patch.Enable();
                editorInput = patch;
            }
            else
            {
                editorInput?.Disable();
                editorInput = null;
            }
        }
        catch (Exception ex) { Once.Log("editor input", ex); }
    }

    void Update()
    {
        bool editor = Plugin.EditorOn.Value;
        EditorInput(editor);
        if (editor && editorInput != null && Plugin.EditorKey.Value.IsDown()) PoseEditor.Toggle();
        if (!editor && PoseEditor.Open) PoseEditor.Toggle();
        if (PoseEditor.Open) PoseEditor.Tick();
        if (PoseEditor.Open && gui == null)
        {
            try { gui = gameObject.AddComponent<PoserEditorGui>(); }
            catch (Exception ex) { PoseEditor.Toggle(); Once.Log("editor UI", ex); }
        }
        else if (!PoseEditor.Open && gui != null)
        {
            gui.enabled = false;
            UnityEngine.Object.Destroy(gui);
            gui = null;
        }
        Fitter.Tick();
        if (Time.frameCount % 1800 == 0) Runtime.Prune();
    }

    void OnDestroy() => EditorInput(false);
}

public sealed class PoserEditorGui : MonoBehaviour
{
    public PoserEditorGui(IntPtr pointer) : base(pointer) { }
    void OnGUI() => PoseEditor.Draw();
}

public class ById<T> : IEqualityComparer<T> where T : Il2CppObjectBase
{
    public static readonly ById<T> Cmp = new ById<T>();
    public bool Equals(T a, T b) => ReferenceEquals(a, b) || (a is not null && b is not null && a.Pointer == b.Pointer);
    public int GetHashCode(T a) => a.Pointer.GetHashCode();
}

public static class J
{
    static readonly System.Text.Json.JsonSerializerOptions flat = Opt(false), pretty = Opt(true);
    static System.Text.Json.JsonSerializerOptions Opt(bool indent) => new System.Text.Json.JsonSerializerOptions
    {
        IncludeFields = true, WriteIndented = indent, AllowTrailingCommas = true,
        ReadCommentHandling = System.Text.Json.JsonCommentHandling.Skip,
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };
    public static T Read<T>(string s) => System.Text.Json.JsonSerializer.Deserialize<T>(s, flat);
    public static string Write(object o, bool indent = false) => System.Text.Json.JsonSerializer.Serialize(o, o.GetType(), indent ? pretty : flat);
}

public class Xf
{
    public float[] p = new float[3];
    public float[] r = new float[3];
    public Xf Clone() => new Xf { p = (float[])p.Clone(), r = (float[])r.Clone() };
    [JsonIgnore] public bool IsZero => p.All(v => v == 0f) && r.All(v => v == 0f);
    public static Xf Lerp(Xf a, Xf b, float t)
    {
        var x = new Xf();
        for (var i = 0; i < 3; i++) { x.p[i] = Mathf.Lerp(a.p[i], b.p[i], t); x.r[i] = Mathf.Lerp(a.r[i], b.r[i], t); }
        return x;
    }
    public void Add(Xf o, float w) { for (var i = 0; i < 3; i++) { p[i] += o.p[i] * w; r[i] += o.r[i] * w; } }
    [JsonIgnore] public Vector3 P => new Vector3(p[0], p[1], p[2]) * 0.001f;
    [JsonIgnore] public Quaternion R => Quaternion.Euler(r[0], r[1], r[2]);
}

public class Key
{
    public float t;
    public Dictionary<string, Xf> parts = new Dictionary<string, Xf>();
}

public class GunPose
{
    public string name;
    public Dictionary<string, List<Key>> states = new Dictionary<string, List<Key>>();
    [JsonPropertyName("lock")] public List<string> lockStates;
    public static readonly List<string> DefaultLocks = new List<string> { "1:FIRE" };
    [JsonPropertyName("fade")] public List<string> fadeParts;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool keep;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool part;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string view;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Dictionary<string, float[]> rest;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<string> stay;
    int leveled;
    public List<Key> KeysOf(int layer, string state, int level)
    {
        if (leveled == 0) leveled = states.Keys.Any(k => k.Contains('#')) ? 1 : 2;
        if (leveled == 1 && states.TryGetValue(layer + ":" + state + "#" + level, out var v)) return v;
        return states.TryGetValue(layer + ":" + state, out var keys) ? keys : null;
    }
}

public static class Poses
{
    public static readonly string[] FingerParts = (from sd in new[] { "L", "R" } from f in new[] { 1, 2, 3, 4, 5 } from j in new[] { 1, 2, 3 } select $"{sd}_d{f}{j}").ToArray();
    public static readonly string[] Parts = new[] { "L_hand", "R_hand", "L_grip", "R_grip", "L_elbow", "R_elbow", "gun_3p", "gun_1p", "L_weight", "R_weight", "L_away", "R_away", "L_open", "R_open" }.Concat(FingerParts).ToArray();
    public static Dictionary<string, GunPose> All = new Dictionary<string, GunPose>();
    static string FilePath => System.IO.Path.Combine(Plugin.Dir, "poses.json");

    public static readonly Dictionary<string, string> BaseOf = new Dictionary<string, string>
    {

    };

    public static string KeyFor(Weapon w)
    {
        var tpl = w.TemplateId.ToString();
        if (All.ContainsKey(tpl)) return tpl;
        if (BaseOf.TryGetValue(tpl, out var b)) return b;
        if (!All.Values.Any(g => g.part)) return tpl;
        var slots = w.Slots;
        if (slots == null) return tpl;
        for (var i = 0; i < slots.Length; i++)
        {
            var it = slots[i]?.ContainedItem;
            if (it == null) continue;
            var id = it.TemplateId.ToString();
            if (All.TryGetValue(id, out var g) && g.part) return id;
        }
        return tpl;
    }

    public static string PairFor(Weapon w, out string any)
    {
        any = null;
        var tpl = w.TemplateId.ToString();
        BaseOf.TryGetValue(tpl, out var b);
        foreach (var k in All.Keys)
        {
            var c = k.IndexOf(':');
            if (c < 0 || (string.CompareOrdinal(k, 0, tpl, 0, c) != 0 && (b == null || string.CompareOrdinal(k, 0, b, 0, c) != 0))) continue;
            any = k;
            var slots = w.Slots;
            if (slots == null) continue;
            for (var i = 0; i < slots.Length; i++)
            {
                var it = slots[i]?.ContainedItem;
                if (it != null && string.CompareOrdinal(k, c + 1, it.TemplateId.ToString(), 0, 24) == 0) return k;
            }
        }
        return null;
    }

    public static void Load()
    {
        try
        {
            All = System.IO.File.Exists(FilePath)
                ? J.Read<Dictionary<string, GunPose>>(System.IO.File.ReadAllText(FilePath)) ?? new Dictionary<string, GunPose>()
                : new Dictionary<string, GunPose>();
        }
        catch (Exception e) { Plugin.Log.LogError("poses.json unreadable, no fixes applied: " + e.Message); All = new Dictionary<string, GunPose>(); }
    }

    public static void Save()
    {
        foreach (var g in All.Values)
        {
            foreach (var keys in g.states.Values)
            {
                if (keys.Count == 1)
                    foreach (var k in keys) foreach (var n in k.parts.Where(kv => kv.Value.IsZero && !kv.Key.EndsWith("weight")).Select(kv => kv.Key).ToList()) k.parts.Remove(n);
                keys.RemoveAll(k => k.parts.Count == 0);
            }
            foreach (var s in g.states.Where(kv => kv.Value.Count == 0).Select(kv => kv.Key).ToList()) g.states.Remove(s);
        }
        foreach (var t in All.Where(kv => kv.Value.states.Count == 0 && !kv.Value.keep).Select(kv => kv.Key).ToList()) All.Remove(t);
        var tmp = FilePath + ".tmp";
        System.IO.File.WriteAllText(tmp, J.Write(All, true));
        if (System.IO.File.Exists(FilePath)) System.IO.File.Delete(FilePath);
        System.IO.File.Move(tmp, FilePath);
    }

    public static Xf Eval(List<Key> keys, string part, float t)
    {
        Key a = null, b = null;
        foreach (var k in keys)
        {
            if (!k.parts.ContainsKey(part)) continue;
            if (k.t <= t) a = k;
            else { b = k; break; }
        }
        if (a == null && b == null) return null;
        if (a == null) return b.parts[part];
        if (b == null) return a.parts[part];
        return Xf.Lerp(a.parts[part], b.parts[part], Mathf.InverseLerp(a.t, b.t, t));
    }
}

public class Inert
{
    public const float Half = 0.05f, PLo = 0.005f, RLo = 4f, SpeedK = 0.35f, PHi = 0.030f, RHi = 25f, BigK = 2.5f, VMax = 2.5f, WMax = 720f;
    static readonly float Y = 2f * Mathf.Log(2f) / Half;
    public bool has, wrote;
    Vector3 rp, rv, rw, op, ov, ow, x, xv, r, rvv, bp, d, dr;
    Quaternion rR = Quaternion.identity, oR = Quaternion.identity, bR = Quaternion.identity;
    bool pend, after;
    float jd, ja, nd, ndr;
    readonly float[] hs = new float[4], hr = new float[4];
    int hi;
    public Vector3 outP;
    public Quaternion outR = Quaternion.identity, tmp = Quaternion.identity;
    public Quaternion RawR => rR;
    public bool Active => x.sqrMagnitude > 1e-10f || r.sqrMagnitude > 1e-4f;

    public static Vector3 Log(Quaternion q)
    {
        if (q.w < 0f) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
        var sn = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z);
        if (sn < 1e-7f) return Vector3.zero;
        return new Vector3(q.x, q.y, q.z) * (2f * Mathf.Atan2(sn, q.w) * Mathf.Rad2Deg / sn);
    }
    public static Quaternion Exp(Vector3 v) { var a = v.magnitude; return a < 1e-5f ? Quaternion.identity : Quaternion.AngleAxis(a, v / a); }
    static Vector3 NoAway(Vector3 v, Vector3 x)
    {
        var n = x.magnitude;
        if (n < 1e-9f) return Vector3.zero;
        var u = x / n; var k = Vector3.Dot(v, u);
        return k > 0f ? v - u * k : v;
    }
    static float Max4(float[] a) => Mathf.Max(Mathf.Max(a[0], a[1]), Mathf.Max(a[2], a[3]));

    public bool Detect(Vector3 p, Quaternion R, float dt, bool sc, float scale = 1f)
    {
        if (!has) return false;
        d = p - rp; dr = Log(R * Quaternion.Inverse(rR));
        nd = d.magnitude; ndr = dr.magnitude;
        if (after) return ((p - bp).magnitude < 0.3f * jd && jd > 0.004f) || (Log(R * Quaternion.Inverse(bR)).magnitude < 0.3f * ja && ja > 4f);
        Vector3 pp = rv * dt, pr = rw * dt;
        float e = (d - pp).magnitude, er = (dr - pr).magnitude;
        if (sc) return e > Mathf.Max(PLo * scale, SpeedK * pp.magnitude) || er > Mathf.Max(RLo * scale, SpeedK * pr.magnitude);
        return e > Mathf.Max(PHi, BigK * Max4(hs)) || er > Mathf.Max(RHi, BigK * Max4(hr));
    }

    public void Apply(Vector3 p, Quaternion R, float dt, bool jump)
    {
        if (!has)
        {
            has = true; rp = op = p; rR = oR = R;
            rv = rw = ov = ow = x = xv = r = rvv = d = dr = Vector3.zero; nd = ndr = 0f;
            pend = after = false;
            for (var i = 0; i < 4; i++) hs[i] = hr[i] = 0f;
            outP = p; outR = R;
            return;
        }
        Vector3 np; Quaternion nR;
        if (jump)
        {
            bp = rp; bR = rR; jd = nd; ja = ndr;
            np = op + ov * dt; nR = Exp(ow * dt) * oR;
            x = np - p; r = Log(nR * Quaternion.Inverse(R));
            xv = rvv = Vector3.zero; pend = after = true;
        }
        else
        {
            if (pend) { xv = NoAway(ov - d / dt, x); rvv = NoAway(ow - dr / dt, r); pend = false; }
            after = false;
            hs[hi] = nd; hr[hi] = ndr; hi = (hi + 1) & 3;
            var e = Mathf.Exp(-Y * dt);
            var j = xv + x * Y; var x2 = e * (x + j * dt); xv = e * (xv - j * (Y * dt)); x = x2;
            j = rvv + r * Y; var r2 = e * (r + j * dt); rvv = e * (rvv - j * (Y * dt)); r = r2;
            np = p + x; nR = Exp(r) * R;
            ov = Vector3.ClampMagnitude((np - op) / dt, VMax);
            ow = Vector3.ClampMagnitude(Log(nR * Quaternion.Inverse(oR)) / dt, WMax);
        }
        rv = d / dt; rw = dr / dt; rp = p; rR = R; op = np; oR = nR; outP = np; outR = nR;
    }

    public void Hold(Vector3 p, Quaternion R) { outP = p + x; outR = Exp(r) * R; }
}

public class Live
{
    public readonly Inert[] inert = { new Inert(), new Inert() };
    public List<(Transform b, Inert n)>[] inertF;
    public string hState; public float hT;
    public bool chNow, chPrev;
    public int inertFrame = -1, inertFFrame = -1;
    public readonly Vector3[] rawPos = new Vector3[2];
    public readonly Dictionary<string, Xf> star = new Dictionary<string, Xf>();
    public readonly Vector3[] rawRef = new Vector3[2];
    public readonly bool[] hasRawRef = new bool[2];
    public readonly float[] fadeF = { 1f, 1f };
    public int fadeFFrame = -1;
    public string openAxTpl;
    public bool idleNow;
    public readonly Dictionary<Transform, Vector3> openAx = new Dictionary<Transform, Vector3>(ById<Transform>.Cmp);
    public readonly float[] fade = { 1f, 1f };
    public readonly Vector3[] lockPos = new Vector3[2];
    public readonly Quaternion[] lockRot = { Quaternion.identity, Quaternion.identity };
    public readonly bool[] hasLock = new bool[2];
    public float lockW;
    public readonly List<(int layer, string state, float t, float tau)> next = new List<(int, string, float, float)>();
    public string tpl;
    public readonly Dictionary<string, Xf> now = new Dictionary<string, Xf>();
    public readonly Dictionary<string, Xf> eased = new Dictionary<string, Xf>();
    public readonly List<(int layer, string state, float t, float w)> layers = new List<(int, string, float, float)>();
    public Vector3[] elbowRaw = new Vector3[2], elbowSet = new Vector3[2];
    public readonly bool[] elbowOurs = new bool[2];
    public Vector3[] elbowRawG = new Vector3[2];
    public Vector3[] target = new Vector3[2];
    public Quaternion[] rawRot = { Quaternion.identity, Quaternion.identity };
    public float[] err = new float[2], weight = new float[2], reach = new float[2], dist = new float[2];
}

public static class Runtime
{
    public static readonly Dictionary<Player, Live> live = new Dictionary<Player, Live>(ById<Player>.Cmp);
    public static bool Off;
    public static bool NoEase;
    public static bool NoFade;
    public static bool NoLock;
    public static bool Smooth;
    public static bool NoInert;
    static bool InertOn(Player p) => !NoInert && !NoEase && !(PoseEditor.Open && PoseEditor.player == p);
    static Il2CppReferenceArray<LimbIK> Limbs(Player p) => p._limbs;
    static Il2CppReferenceArray<Transform> Elbows(Player p) => p._elbowBends;
    public static Il2CppReferenceArray<LimbIK> LimbsOf(Player p) => p._limbs;
    public static string GunName(Player p) { var w = Firearm(p)?.Item; return w == null ? null : LocalizationExtensions.LocalizedShortName(w.TryCast<Item>()); }
    public static Player.FirearmController Firearm(Player p) => p == null ? null : p.HandsController?.TryCast<Player.FirearmController>();

    class Held { public IntPtr hands; public string key; public int frame; public string pair, any; public bool want; public float amount; public int step; }
    static readonly Dictionary<Player, Held> held = new Dictionary<Player, Held>(ById<Player>.Cmp);
    public static string Tpl(Player p)
    {
        if (p == null) return null;
        var hc = p.HandsController;
        if (hc == null) return null;
        if (!held.TryGetValue(p, out var h)) held[p] = h = new Held();
        if (h.hands == hc.Pointer && Time.frameCount - h.frame < (h.any != null ? 3 : 30)) return h.pair ?? h.key;
        var w = hc.TryCast<Player.FirearmController>()?.Item;
        var fresh = h.hands != hc.Pointer;
        h.hands = hc.Pointer; h.frame = Time.frameCount;
        h.key = w == null ? null : Poses.KeyFor(w);
        h.any = null;
        var pair = w == null ? null : Poses.PairFor(w, out h.any);
        if (pair == null && h.any != null && Poses.All[h.any].view is string node && Shows(p, node)) pair = h.any;
        h.want = pair != null;
        if (fresh || h.any == null) { h.pair = pair; h.amount = pair != null ? 1f : 0f; }
        else if (pair != null) { if (h.pair == null) h.amount = 0f; h.pair = pair; }
        return h.pair ?? h.key;
    }

    static bool Shows(Player p, string node)
    {
        var m = Frame(p)?.Find("mod_magazine");
        if (m == null) return false;
        for (var i = 0; i < m.childCount; i++)
        {
            var c = m.GetChild(i);
            if (c.gameObject.activeInHierarchy && c.Find(node) != null) return true;
        }
        return false;
    }

    static float Amount(Player p, string state)
    {
        if (!held.TryGetValue(p, out var h) || h.pair == null) return 1f;
        if (h.step != Time.frameCount)
        {
            h.step = Time.frameCount;
            var on = h.want || (state != null && state.Contains("RELOAD"));
            h.amount = Mathf.MoveTowards(h.amount, on ? 1f : 0f, Time.deltaTime / 0.25f);
            if (h.amount <= 0f && !on) h.pair = null;
        }
        return Mathf.SmoothStep(0f, 1f, h.amount);
    }

    public static void Prune()
    {
        foreach (var p in live.Keys.Where(x => x == null).ToList()) { frames.Remove(live[p]); live.Remove(p); }
        foreach (var p in held.Keys.Where(x => x == null).ToList()) held.Remove(p);
        foreach (var p in fingers.Keys.Where(x => x == null).ToList()) fingers.Remove(p);
        foreach (var t in weaponBone.Keys.Where(x => x == null).ToList()) weaponBone.Remove(t);
    }

    static bool Ok(Vector3 v) => float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z);
    static bool Ok(Quaternion q) => float.IsFinite(q.x) && float.IsFinite(q.y) && float.IsFinite(q.z) && float.IsFinite(q.w)
                                    && q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w > 0.5f;

    static Dictionary<int, string> names;
    public static string StateName(IAnimator a, int layer) => StateNameOf(a, a.GetCurrentAnimatorStateInfo(layer));
    public static string StateNameOf(IAnimator a, AnimatorStateInfoWrapper info)
    {
        string n = null;
        try { n = a.GetStateName(ref info); } catch { }
        if (!string.IsNullOrEmpty(n) && !int.TryParse(n, out _)) return n;
        if (names == null)
        {
            names = new Dictionary<int, string>();
            try
            {
                var f = System.IO.Path.Combine(Plugin.Dir, "poser_statenames.json");
                if (System.IO.File.Exists(f))
                    foreach (var kv in J.Read<Dictionary<string, string>>(System.IO.File.ReadAllText(f))) names[int.Parse(kv.Key)] = kv.Value;
            }
            catch (Exception e) { Once.Log("names", e); }
        }
        if (info.shortNameHash == 0 && info.fullPathHash == 0) return "-";
        return names.TryGetValue(info.shortNameHash, out n) || names.TryGetValue(info.fullPathHash, out n) || names.TryGetValue(info.nameHash, out n) ? n : info.shortNameHash.ToString();
    }

    public static Live Update(Player p)
    {
        var tpl = Tpl(p);
        var editing = PoseEditor.Open && PoseEditor.player == p;
        if (Off) { live.Remove(p); return null; }
        if (tpl == null || (!Poses.All.TryGetValue(tpl, out var gun) && !editing)) { live.Remove(p); return null; }
        if (!live.TryGetValue(p, out var l) || l.tpl != tpl) live[p] = l = new Live { tpl = tpl };
        if (Time.frameCount == lastFrame(l)) return l;
        frames[l] = Time.frameCount;
        l.layers.Clear();
        l.next.Clear();
        var a = p.HandsAnimator?.Animator;
        if (a != null)
            for (var i = 0; i < a.layerCount; i++)
            {
                var w = i == 0 ? 1f : a.GetLayerWeight(i);
                if (w < 0.001f) continue;
                var info = a.GetCurrentAnimatorStateInfo(i);
                var t = info.loop ? info.normalizedTime - Mathf.Floor(info.normalizedTime) : Mathf.Clamp01(info.normalizedTime);
                l.layers.Add((i, StateName(a, i), t, w));
                bool tr = false; try { tr = a.IsInTransition(i); } catch { }
                if (tr)
                {
                    var ni = a.GetNextAnimatorStateInfo(i);
                    var nt = ni.loop ? ni.normalizedTime - Mathf.Floor(ni.normalizedTime) : Mathf.Clamp01(ni.normalizedTime);
                    var tau = 0f; try { tau = Mathf.Clamp01(a.GetTransitionNormalizedTime(i)); } catch { }
                    l.next.Add((i, StateNameOf(a, ni), nt, tau));
                }
            }
        {
            string hs = null; var ht = 0f;
            foreach (var x in l.layers) if (x.layer == 1) { hs = x.state; ht = x.t; }
            l.chPrev = l.chNow;
            l.chNow = hs != l.hState || ht < l.hT - 0.01f;
            l.hState = hs; l.hT = ht;
        }
        l.now.Clear();
        l.star.Clear();
        var amount = editing ? 1f : Amount(p, l.hState);
        var level = 0;
        try { if (gun != null && a != null) level = Mathf.RoundToInt(a.GetFloat(LevelId)); } catch { }
        if (gun != null)
            foreach (var part in Poses.Parts)
            {
                Xf sum = null;
                if (gun.states.TryGetValue("*", out var all)) { var x = Poses.Eval(all, part, 0f); if (x != null) { sum = new Xf(); sum.Add(x, 1f); l.star[part] = x; } }
                foreach (var (layer, state, t, w) in l.layers)
                {
                    var nx = l.next.FirstOrDefault(n => n.layer == layer);
                    var tau = nx.state != null ? nx.tau : 0f;
                    if (gun.KeysOf(layer, state, level) is List<Key> keys)
                    {
                        var x = Poses.Eval(keys, part, t);
                        if (x != null) { sum ??= new Xf(); sum.Add(x, w * (1f - tau)); }
                    }
                    if (nx.state != null && gun.KeysOf(layer, nx.state, level) is List<Key> nkeys)
                    {
                        var x = Poses.Eval(nkeys, part, nx.t);
                        if (x != null) { sum ??= new Xf(); sum.Add(x, w * tau); }
                    }
                }
                if (sum != null && amount < 1f && !part.EndsWith("weight"))
                {
                    sum = Xf.Lerp(new Xf(), sum, amount);
                    if (l.star.TryGetValue(part, out var s0)) l.star[part] = Xf.Lerp(new Xf(), s0, amount);
                }
                if (sum != null) l.now[part] = sum;
            }
        var k = NoEase || !Smooth ? 1f : 1f - Mathf.Exp(-Time.deltaTime * 20f);
        foreach (var part in Poses.Parts)
        {
            var has = l.now.TryGetValue(part, out var want);
            var had = l.eased.TryGetValue(part, out var was);
            if (!has && !had) continue;
            if (part.EndsWith("weight")) { if (has) l.eased[part] = want; else l.eased.Remove(part); continue; }
            want ??= new Xf();
            was ??= new Xf();
            var e = Xf.Lerp(was, want, k);
            if (!has && e.p.All(v => Mathf.Abs(v) < 0.05f) && e.r.All(v => Mathf.Abs(v) < 0.05f)) l.eased.Remove(part);
            else l.eased[part] = e;
        }
        l.now.Clear();
        foreach (var kv in l.eased) l.now[kv.Key] = kv.Value;
        return l;
    }
    static readonly int LevelId = Animator.StringToHash("WeaponLevel");
    static readonly Dictionary<Live, int> frames = new Dictionary<Live, int>();
    static int lastFrame(Live l) => frames.TryGetValue(l, out var f) ? f : -1;

    static readonly Dictionary<Transform, Transform> weaponBone = new Dictionary<Transform, Transform>(ById<Transform>.Cmp);
    public static Transform Frame(Player p)
    {
        var root = p.PlayerBones?.Weapon_Root_Anim;
        if (root == null) return null;
        if (!weaponBone.TryGetValue(root, out var w) || w == null || !w.IsChildOf(root))
        {
            w = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "weapon") ?? root;
            weaponBone[root] = w;
        }
        return w;
    }
    public static Vector3 Local(Xf x) => new Vector3(x.p[0], -x.p[2], x.p[1]) * 0.001f;
    public static Quaternion LocalRot(Xf x) =>
        Quaternion.AngleAxis(x.r[1], Vector3.forward) * Quaternion.AngleAxis(x.r[0], Vector3.right) * Quaternion.AngleAxis(x.r[2], Vector3.down);

    public static void ShiftRoot(PlayerBones bones, EPointOfView pv)
    {
        var p = bones.Player;
        if (p == null || p.PlayerBones == null || p.PlayerBones.Pointer != bones.Pointer) return;
        var l = Update(p);
        if (l == null) return;
        if (l.now.TryGetValue(pv == EPointOfView.FirstPerson ? "gun_1p" : "gun_3p", out var x))
        {
            var root = bones.Weapon_Root_Anim;
            var w = Frame(p);
            if (root == null || w == null || !Ok(w.rotation) || !Ok(w.position) || !Ok(root.position)) return;
            var wr = w.rotation;
            var turn = wr * LocalRot(x) * Quaternion.Inverse(wr);
            var pivot = w.position;
            root.rotation = turn * root.rotation;
            root.position = pivot + turn * (root.position - pivot) + wr * Local(x);
        }
    }

    static void ForceWeights(Player p, Live l, Il2CppReferenceArray<LimbIK> limbs)
    {
        for (var i = 0; i < 2 && i < limbs.Length; i++)
        {
            var s = limbs[i]?.solver;
            if (s == null || !l.now.TryGetValue(i == 0 ? "L_weight" : "R_weight", out var w)) continue;
            if (Mathf.Abs(s.IKPositionWeight) < 1e-6f && p._markers != null && i < p._markers.Length && p._markers[i] != null)
            {
                s.SetIKPosition(p._markers[i].position); s.SetIKRotation(p._markers[i].rotation);
            }
            s.IKPositionWeight = s.IKRotationWeight = Mathf.Clamp01(w.p[0]);
        }
    }

    static float LockWeight(Live l)
    {
        Poses.All.TryGetValue(l.tpl, out var g);
        var locks = g?.lockStates ?? GunPose.DefaultLocks;
        if (locks.Count == 0) return 0f;
        var w = 0f;
        foreach (var (layer, state, t, lw) in l.layers)
        {
            var nx = l.next.FirstOrDefault(n => n.layer == layer);
            var tau = nx.state != null ? nx.tau : 0f;
            var cur = locks.Contains(layer + ":" + state) ? 1f : 0f;
            var nxt = nx.state != null && locks.Contains(layer + ":" + nx.state) ? 1f : 0f;
            w = Mathf.Max(w, (cur * (1f - tau) + nxt * tau) * (layer == 0 ? 1f : lw));
        }
        return w;
    }

    public static void Hands(Player p)
    {
        var l = Update(p);
        if (l == null) return;
        var limbs = Limbs(p);
        var frame = Frame(p);
        if (limbs == null || frame == null) return;
        var fr = frame.rotation;
        if (!Ok(fr) || !Ok(frame.position)) return;
        ForceWeights(p, l, limbs);
        l.lockW = Off || NoLock ? 0f : LockWeight(l);
        var idle = l.layers.Any(x => x.layer == 1 && x.state == "IDLE") && !l.next.Any(n => n.layer == 1);
        l.idleNow = idle;
        var dt = Time.deltaTime;
        var inertOn = InertOn(p) && dt <= 0.1f;
        var inertStep = l.inertFrame != Time.frameCount;
        l.inertFrame = Time.frameCount;
        for (var i = 0; i < 2 && i < limbs.Length; i++)
        {
            var s = limbs[i]?.solver;
            if (s == null || !Ok(s.IKPosition) || !Ok(s.IKRotation)) { l.inert[i].has = false; l.hasLock[i] = false; continue; }
            if (Mathf.Abs(s.IKPositionWeight) < 1e-6f) { l.inert[i].has = false; l.weight[i] = 0f; continue; }
            l.rawRot[i] = s.IKRotation;
            var raw = Quaternion.Inverse(fr) * (s.IKPosition - frame.position);
            l.rawPos[i] = raw;
            if (idle) { l.rawRef[i] = raw; l.hasRawRef[i] = true; }
            if (!l.hasRawRef[i] && Poses.All.TryGetValue(l.tpl, out var grest) && grest.rest != null && grest.rest.TryGetValue(i == 0 ? "L_hand" : "R_hand", out var at) && at.Length == 3)
            {
                l.rawRef[i] = new Vector3(at[0], -at[2], at[1]) * 0.001f; l.hasRawRef[i] = true;
            }
            var fadeOn = Poses.All.TryGetValue(l.tpl, out var gpf) && gpf.fadeParts != null && gpf.fadeParts.Contains(i == 0 ? "L_hand" : "R_hand");
            l.fade[i] = fadeOn && l.hasRawRef[i] && !NoFade ? 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.04f, 0.12f, Vector3.Distance(raw, l.rawRef[i]))) : 1f;
            if (!NoFade && l.now.TryGetValue(i == 0 ? "L_away" : "R_away", out var aw)) l.fade[i] *= 1f - Mathf.Clamp01(aw.p[0]);
            if (l.now.TryGetValue(i == 0 ? "L_grip" : "R_grip", out var g))
            {
                var r0 = s.IKRotation;
                s.SetIKPosition(s.IKPosition + r0 * (new Vector3(g.p[0], g.p[1], g.p[2]) * 0.001f));
                s.SetIKRotation(r0 * Quaternion.Euler(g.r[0], g.r[1], g.r[2]));
            }
            if (l.now.TryGetValue(i == 0 ? "L_hand" : "R_hand", out var x))
            {
                if (l.fade[i] < 0.999f && l.star.TryGetValue(i == 0 ? "L_hand" : "R_hand", out var st))
                {
                    x = x.Clone();
                    for (var k = 0; k < 3; k++) { x.p[k] -= (1f - l.fade[i]) * st.p[k]; x.r[k] -= (1f - l.fade[i]) * st.r[k]; }
                }
                s.SetIKPosition(s.IKPosition + fr * Local(x));
                s.SetIKRotation(fr * LocalRot(x) * Quaternion.Inverse(fr) * s.IKRotation);
            }
            var gp = Quaternion.Inverse(fr) * (s.IKPosition - frame.position);
            var gr = Quaternion.Inverse(fr) * s.IKRotation;
            if (l.lockW <= 0.001f) { l.lockPos[i] = gp; l.lockRot[i] = gr; l.hasLock[i] = true; }
            else if (l.hasLock[i])
            {
                s.SetIKPosition(frame.position + fr * Vector3.Lerp(gp, l.lockPos[i], l.lockW));
                s.SetIKRotation(fr * Quaternion.Slerp(gr, l.lockRot[i], l.lockW));
            }
            var ine = l.inert[i];
            if (!inertOn) ine.has = false;
            else
            {
                var tp = Quaternion.Inverse(fr) * (s.IKPosition - frame.position);
                var tR = Quaternion.Inverse(fr) * s.IKRotation;
                if (dt <= 1e-5f || !inertStep) { if (ine.has) ine.Hold(tp, tR); }
                else ine.Apply(tp, tR, dt, ine.Detect(tp, tR, dt, l.chNow || l.chPrev));
                if (ine.has && ine.Active) { s.SetIKPosition(frame.position + fr * ine.outP); s.SetIKRotation(fr * ine.outR); }
            }
            l.target[i] = s.IKPosition;
            l.weight[i] = s.IKPositionWeight;
        }
    }

    public static void ElbowGoals(Player p)
    {
        var l = Update(p);
        if (l == null) return;
        var frame = Frame(p);
        var elbows = Elbows(p);
        if (frame == null || elbows == null) return;
        var fr = frame.rotation;
        if (!Ok(fr) || !Ok(frame.position)) return;
        for (var i = 0; i < 2 && i < elbows.Length; i++)
        {
            if (elbows[i] == null || !Ok(elbows[i].position)) continue;
            PutBackElbow(l, elbows, i);
            l.elbowRawG[i] = Quaternion.Inverse(fr) * (elbows[i].position - frame.position);
            var part = i == 0 ? "L_elbow" : "R_elbow";
            if (!l.now.TryGetValue(part, out var x)) continue;
            if (l.fade[i] < 0.999f && l.star.TryGetValue(part, out var se) && !(Poses.All.TryGetValue(l.tpl, out var gs) && gs.stay != null && gs.stay.Contains(part)))
            {
                x = x.Clone();
                for (var k = 0; k < 3; k++) x.p[k] -= (1f - l.fade[i]) * se.p[k];
            }
            l.elbowRaw[i] = elbows[i].localPosition;
            elbows[i].position += fr * Local(x);
            l.elbowSet[i] = elbows[i].localPosition;
            l.elbowOurs[i] = true;
        }
    }

    static readonly Dictionary<Player, List<Transform>[,,]> fingers = new Dictionary<Player, List<Transform>[,,]>(ById<Player>.Cmp);
    static List<Transform>[,,] FingerBones(Player p)
    {
        if (fingers.TryGetValue(p, out var fb)) return fb;
        fb = new List<Transform>[2, 6, 4];
        var n = 0;
        foreach (var t in p.GetComponentsInChildren<Transform>(true))
        {
            var m = System.Text.RegularExpressions.Regex.Match(t.name, @"^Base Human([LR])Digit(\d)(\d)$");
            if (!m.Success) continue;
            int sd = m.Groups[1].Value == "L" ? 0 : 1, f = m.Groups[2].Value[0] - '0', j = m.Groups[3].Value[0] - '0';
            if (f < 1 || f > 5 || j < 1 || j > 3) continue;
            (fb[sd, f, j] ?? (fb[sd, f, j] = new List<Transform>())).Add(t);
            n++;
        }
        fingers[p] = fb;
        Plugin.Log.LogInfo($"fingers: {n} digit bones under {p.name}");
        return fb;
    }

    static void PoseFingers(Player p, Live l)
    {
        List<Transform>[,,] fb = null;
        for (var side = 0; side < 2; side++)
            for (var f = 1; f <= 5; f++)
                for (var j = 1; j <= 3; j++)
                {
                    var part = (side == 0 ? "L_d" : "R_d") + f + j;
                    if (!l.now.TryGetValue(part, out var x)) continue;
                    if (l.fadeF[side] < 0.999f && l.star.TryGetValue(part, out var st)) { x = x.Clone(); for (var k = 0; k < 3; k++) x.r[k] -= (1f - l.fadeF[side]) * st.r[k]; }
                    if (Mathf.Abs(x.r[0]) < 0.01f && Mathf.Abs(x.r[1]) < 0.01f && Mathf.Abs(x.r[2]) < 0.01f) continue;
                    fb ??= FingerBones(p);
                    var bl = fb[side, f, j];
                    if (bl == null) continue;
                    var q = Quaternion.Euler(x.r[0], x.r[1], x.r[2]);
                    foreach (var b in bl) if (b != null) b.localRotation = b.localRotation * q;
                }
    }

    static void OpenFingers(Player p, Live l)
    {
        List<Transform>[,,] fb = null;
        if (l.fadeFFrame != Time.frameCount)
        {
            var first = l.fadeFFrame < 0 || Time.frameCount - l.fadeFFrame > 30;
            l.fadeFFrame = Time.frameCount;
            for (var i = 0; i < 2; i++) l.fadeF[i] = first ? l.fade[i] : Mathf.MoveTowards(l.fadeF[i], l.fade[i], Time.deltaTime / 0.12f);
        }
        if (l.openAxTpl != l.tpl) { l.openAx.Clear(); l.openAxTpl = l.tpl; }
        for (var side = 0; side < 2; side++)
        {
            if (!l.now.TryGetValue(side == 0 ? "L_open" : "R_open", out var x)) continue;
            if (l.fadeF[side] < 0.999f && l.star.TryGetValue(side == 0 ? "L_open" : "R_open", out var so)) { x = x.Clone(); x.p[0] -= (1f - l.fadeF[side]) * so.p[0]; x.p[1] -= (1f - l.fadeF[side]) * so.p[1]; }
            if (Mathf.Abs(x.p[0]) < 0.05f && Mathf.Abs(x.p[1]) < 0.05f) continue;
            if (fb == null) fb = FingerBones(p);
            for (var f = 1; f <= 5; f++)
            {
                if (side == 1 && f == 2) continue;
                var l1 = fb[side, f, 1]; var l2 = fb[side, f, 2]; var l3 = fb[side, f, 3];
                if (l1 == null || l2 == null || l3 == null) continue;
                for (var k = 0; k < l1.Count && k < l2.Count && k < l3.Count; k++)
                {
                    Transform b1 = l1[k], b2 = l2[k], b3 = l3[k];
                    if (b1 == null || b2 == null || b3 == null) continue;
                    var cr = Vector3.Cross(b2.position - b1.position, b3.position - b2.position);
                    var s1 = (b2.position - b1.position).magnitude * (b3.position - b2.position).magnitude;
                    var have = l.openAx.TryGetValue(b2, out var la);
                    if (l.idleNow && l.fade[side] > 0.999f && s1 > 1e-8f && cr.magnitude > 0.05f * s1)
                    {
                        var cl = Quaternion.Inverse(b2.rotation) * cr.normalized;
                        if (!have || Vector3.Dot(la, cl) > 0f)
                        {
                            la = have ? Vector3.Slerp(la, cl, 0.2f).normalized : cl;
                            l.openAx[b2] = la; have = true;
                        }
                    }
                    var axis = b2.rotation * (have ? la : Vector3.forward);
                    var a = f == 1 ? x.p[0] * 0.5f + x.p[1] : x.p[0];
                    b1.rotation = Quaternion.AngleAxis(-a * 0.40f, axis) * b1.rotation;
                    b2.rotation = Quaternion.AngleAxis(-a * 0.35f, axis) * b2.rotation;
                    b3.rotation = Quaternion.AngleAxis(-a * 0.25f, axis) * b3.rotation;
                }
            }
        }
    }

    static void InertFingers(Player p, Live l)
    {
        var dt = Time.deltaTime;
        if (!p.IsYourPlayer) return;
        if (!InertOn(p) || dt > 0.1f) { l.inertF = null; return; }
        if (dt <= 1e-5f || l.inertFFrame == Time.frameCount) return;
        l.inertFFrame = Time.frameCount;
        if (l.inertF == null)
        {
            var fb = FingerBones(p);
            l.inertF = new[] { new List<(Transform, Inert)>(), new List<(Transform, Inert)>() };
            for (var side = 0; side < 2; side++)
                for (var f = 1; f <= 5; f++)
                    for (var j = 1; j <= 3; j++)
                        if (fb[side, f, j] != null) foreach (var b in fb[side, f, j]) l.inertF[side].Add((b, new Inert()));
        }
        var sc = l.chNow || l.chPrev;
        for (var side = 0; side < 2; side++)
        {
            var jump = false;
            foreach (var (b, n) in l.inertF[side])
            {
                if (b == null) continue;
                var q = b.localRotation;
                if (n.has && n.wrote && q.x == n.outR.x && q.y == n.outR.y && q.z == n.outR.z && q.w == n.outR.w) q = n.RawR;
                n.tmp = q;
                jump |= n.Detect(Vector3.zero, q, dt, sc);
            }
            foreach (var (b, n) in l.inertF[side])
            {
                if (b == null) continue;
                n.Apply(Vector3.zero, n.tmp, dt, jump);
                n.wrote = n.Active;
                if (n.wrote) { b.localRotation = n.outR; n.outR = b.localRotation; }
            }
        }
    }

    public static void AfterLate(Player p)
    {
        if (!live.TryGetValue(p, out var l)) return;
        try { OpenFingers(p, l); } catch (Exception e) { Once.Log("fingers", e); }
        try { PoseFingers(p, l); } catch (Exception e) { Once.Log("finger turns", e); }
        try { InertFingers(p, l); } catch (Exception e) { Once.Log("finger smoothing", e); }
        if (Clip.PendingDump != null && p == PoseEditor.player)
        {
            try { Clip.DumpResult = Clip.Dump(p, Clip.PendingDump); } catch (Exception e) { Clip.DumpResult = "failed: " + e.Message; }
            Clip.PendingDump = null;
        }
        var limbs = Limbs(p);
        if (limbs != null)
            for (var i = 0; i < 2 && i < limbs.Length; i++)
            {
                if (limbs[i]?.solver == null) continue;
                var hand = limbs[i].solver.bone3?.transform;
                l.err[i] = hand != null ? Vector3.Distance(hand.position, l.target[i]) * 1000f : -1f;
                var s = limbs[i].solver;
                var b1 = s.bone1?.transform; var b2 = s.bone2?.transform;
                if (b1 != null && b2 != null && hand != null)
                {
                    l.reach[i] = (Vector3.Distance(b1.position, b2.position) + Vector3.Distance(b2.position, hand.position)) * 1000f;
                    l.dist[i] = Vector3.Distance(b1.position, l.target[i]) * 1000f;
                }
            }
        var elbows = Elbows(p);
        if (elbows != null) for (var i = 0; i < 2 && i < elbows.Length; i++) PutBackElbow(l, elbows, i);
    }

    static void PutBackElbow(Live l, Il2CppReferenceArray<Transform> elbows, int i)
    {
        if (!l.elbowOurs[i]) return;
        l.elbowOurs[i] = false;
        if (elbows[i] != null && (elbows[i].localPosition - l.elbowSet[i]).sqrMagnitude < 1e-8f) elbows[i].localPosition = l.elbowRaw[i];
    }
}

class ShiftPatch : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() => AccessTools.Method(typeof(PlayerBones), nameof(PlayerBones.ShiftWeaponRoot));

    [PatchPostfix]
    public static void Postfix(PlayerBones __instance, EPointOfView pv)
    {
        try { Runtime.ShiftRoot(__instance, pv); } catch (Exception e) { Once.Log("shift", e); }
    }
}

class IkPatch : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() => AccessTools.Method(typeof(Player), nameof(Player.IkApply));

    [PatchPrefix]
    public static void Prefix(Player __instance) { try { Runtime.Hands(__instance); } catch (Exception e) { Once.Log("ik", e); } }
}

class ElbowPatch : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() => AccessTools.Method(typeof(Player), nameof(Player.AdjustElbows));

    [PatchPrefix]
    public static void Prefix(Player __instance) { try { Runtime.ElbowGoals(__instance); } catch (Exception e) { Once.Log("elbows", e); } }
}

class LatePatch : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() => AccessTools.Method(typeof(Player), nameof(Player.LateUpdate));

    [PatchPostfix]
    public static void Postfix(Player __instance) { try { Runtime.AfterLate(__instance); } catch (Exception e) { Once.Log("late", e); } Clip.RecFrame(__instance); }
}

class InputPatch : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod() =>
        AccessTools.Method(typeof(EFT.InputSystem.InputNodeAbstract), nameof(EFT.InputSystem.InputNodeAbstract.TranslateInput));

    [PatchPrefix]
    public static void Prefix(EFT.InputSystem.InputNodeAbstract __instance, Il2CppSystem.Collections.Generic.List<EFT.InputSystem.ECommand> commands,
        ref Il2CppStructArray<float> axes)
    {
        if (!PoseEditor.Open || !PoseEditor.Mouse) return;
        if (__instance.TryCast<EFT.InputSystem.InputTree>() == null) return;
        commands?.Clear();
        if (axes != null) for (var i = 0; i < axes.Length; i++) axes[i] = 0f;
    }
}

static class Once
{
    static readonly HashSet<string> seen = new HashSet<string>();
    public static void Log(string where, Exception e) { if (seen.Add(where)) Plugin.Log.LogError($"poser {where}: {e}"); }
}

public static class PoseEditor
{
    public static bool Open, Mouse = true;
    public static Player player;
    static string part = "L_hand";
    static int scope = 1;
    static bool keyed;
    static int editLayer = -1;
    static bool freeze, pov3, green, lit = true, hud;
    static Light key;
    static readonly List<Canvas> hidden = new List<Canvas>();
    static float scrub;
    static int view = 1;
    static float yaw = 90f, pitch = 5f, dist = 1.3f, height = 1.4f, fov = 35f;
    public static int Focus;
    public static Vector3 FocusPt;
    static readonly string[] focusLabels = { "Body", "L hand", "R hand", "Point" };
    static int step = 1;
    static readonly float[] Steps = { 0.5f, 1f, 5f };
    static readonly Stack<string> undo = new Stack<string>();
    static bool dirty;
    static Rect win = new Rect(20, 60, 470, 780);
    static readonly string[] partLabels = { "L hand", "R hand", "L grip", "R grip", "L elbow", "R elbow", "Gun 3P", "Gun 1P", "L weight", "R weight", "L open", "R open" };
    static readonly string[] views = { "Game", "Right", "Left", "Front", "Top", "Rear" };
    static Material lineMat;
    static (CameraClearFlags, Color, int)? savedCam;
    static EPointOfView savedPov;
    static string status = "";
    static readonly Camera.CameraCallback preCull = (Action<Camera>)PreCull, postRender = (Action<Camera>)PostRender;
    static readonly GUI.WindowFunction panel = (Action<int>)Panel;

    public static void Toggle()
    {
        if (Open) Close();
        else
        {
            var p = Comfort.Common.Singleton<GameWorld>.Instantiated ? Comfort.Common.Singleton<GameWorld>.Instance.MainPlayer : null;
            if (Runtime.Tpl(p) == null) { Plugin.Log.LogWarning("pose editor: no gun in hand"); return; }
            player = p; Open = true; Mouse = true;
            savedPov = p.PointOfView;
            Camera.onPreCull += preCull;
            Camera.onPostRender += postRender;
            Plugin.Log.LogInfo("pose editor open: " + Runtime.Tpl(p));
        }
    }

    static void Close()
    {
        SetFreeze(false);
        if (player != null && player.PointOfView != savedPov) player.PointOfView = savedPov;
        pov3 = false;
        Camera.onPreCull -= preCull;
        Camera.onPostRender -= postRender;
        RestoreCam();
        Clip.Stop();
        ShowHud();
        if (key != null) UnityEngine.Object.Destroy(key.gameObject);
        Open = false;
        if (dirty) status = "unsaved changes kept in memory (Save writes poses.json)";
        Plugin.Log.LogInfo("pose editor closed");
    }

    public static void Tick()
    {
        if (!Open) return;
        if (!hud && Time.frameCount % 10 == 0)
            foreach (var c in UnityEngine.Object.FindObjectsOfType<Canvas>()) if (c.enabled && c.isRootCanvas) { c.enabled = false; hidden.Add(c); }
        if (hud && hidden.Count > 0) ShowHud();
        if (lit && view != 0 && Camera.main != null)
        {
            if (key == null)
            {
                key = new GameObject("xicarus_poser_key").AddComponent<Light>();
                key.type = LightType.Spot; key.spotAngle = 60f; key.range = 10f; key.intensity = 1.8f; key.color = new Color(1f, 0.95f, 0.9f);
            }
            key.enabled = true;
        }
        else if (key != null) key.enabled = false;
        if (player == null || Runtime.Tpl(player) == null) { Close(); return; }
        if (Input.GetKeyDown(KeyCode.F8)) Mouse = !Mouse;
        if (Mouse) { Cursor.visible = true; Cursor.lockState = CursorLockMode.None; }
        if (freeze) Scrub(scrub);
        if (reloadOff > 0f && Time.time > reloadOff) { reloadOff = 0f; try { player.HandsAnimator?.TryCast<FirearmsAnimator>()?.Reload(false); } catch { } }
    }

    static IAnimator Anim => player?.HandsAnimator?.Animator;

    static (int layer, string state, float t, float w) EditLayer(Live l)
    {
        if (l == null || l.layers.Count == 0) return (0, "?", 0f, 1f);
        if (editLayer >= 0) { var m = l.layers.FirstOrDefault(x => x.layer == editLayer); if (m.state != null) return m; }
        var a = Anim;
        if (a != null) foreach (var x in l.layers) { string n = null; try { n = a.GetLayerName(x.layer); } catch { } if (n == "Hands") return x; }
        return l.layers[l.layers.Count - 1];
    }

    static void SetFreeze(bool on)
    {
        var a = Anim;
        if (a == null) return;
        if (on && !freeze)
        {
            var l = Runtime.live.TryGetValue(player, out var x) ? x : null;
            scrub = EditLayer(l).t;
        }
        freeze = on;
        a.speed = on ? 0f : 1f;
    }

    static void Scrub(float t)
    {
        var a = Anim;
        if (a == null) return;
        var l = Runtime.live.TryGetValue(player, out var x) ? x : null;
        var e = EditLayer(l);
        var info = a.GetCurrentAnimatorStateInfo(e.layer);
        a.Play(info.fullPathHash, e.layer, t);
        a.Update(0f);
    }

    static string StateKey(Live l) => scope == 0 ? "*" : EditLayer(l).layer + ":" + EditLayer(l).state;

    static Xf Current(Live l, bool create)
    {
        var tpl = l.tpl;
        if (!Poses.All.TryGetValue(tpl, out var gun))
        {
            if (!create) return null;
            Poses.All[tpl] = gun = new GunPose { name = Runtime.GunName(player) ?? tpl };
        }
        var sk = StateKey(l);
        if (!gun.states.TryGetValue(sk, out var keys)) { if (!create) return null; gun.states[sk] = keys = new List<Key>(); }
        var t = scope == 0 || !keyed ? 0f : (float)Math.Round(EditLayer(l).t, 3);
        var key = keyed && scope == 1 ? keys.FirstOrDefault(k => Mathf.Abs(k.t - t) < 0.005f) : keys.FirstOrDefault();
        if (key == null)
        {
            if (!create) return null;
            key = new Key { t = t };
            foreach (var pn in Poses.Parts) { var v = Poses.Eval(keys, pn, t); if (v != null) key.parts[pn] = v.Clone(); }
            keys.Add(key);
            keys.Sort((a, b) => a.t.CompareTo(b.t));
        }
        if (!key.parts.TryGetValue(part, out var xf))
        {
            if (!create) return null;
            key.parts[part] = xf = part.EndsWith("weight") ? new Xf { p = new[] { 1f, 0f, 0f } } : new Xf();
        }
        return xf;
    }

    static void Checkpoint()
    {
        undo.Push(J.Write(Poses.All));
        if (undo.Count > 200) { var keep = undo.Take(100).Reverse().ToList(); undo.Clear(); foreach (var s in keep) undo.Push(s); }
        dirty = true;
    }

    static void Undo()
    {
        if (undo.Count == 0) return;
        Poses.All = J.Read<Dictionary<string, GunPose>>(undo.Pop());
        dirty = true;
    }

    static void PreCull(Camera c)
    {
        if (!Open || c != Camera.main || player == null || view == 0) { if (c == Camera.main) RestoreCam(); return; }
        var basis = Quaternion.Euler(0f, player.Rotation.x, 0f);
        var center = player.Transform.position + basis * new Vector3(0f, height, 0.3f);
        if (Focus == 1 || Focus == 2)
        {
            var sd = Focus == 1 ? "L" : "R";
            var w = Bone($"Base Human{sd}Palm"); var k = Bone($"Base Human{sd}Digit31");
            if (w != null && k != null) center = (w.position + k.position) * 0.5f;
        }
        else if (Focus == 3 && Runtime.Frame(player) is Transform ff) center = GunToWorld(ff, FocusPt);
        var dir = basis * Quaternion.Euler(-pitch, yaw, 0f) * Vector3.forward;
        c.transform.position = center + dir * dist;
        c.transform.rotation = Quaternion.LookRotation(center - c.transform.position, Vector3.up);
        c.fieldOfView = fov;
        if (key != null && key.enabled)
        {
            var ct = c.transform;
            key.transform.position = ct.position + ct.up * 0.6f + ct.right * 0.4f;
            key.transform.rotation = Quaternion.LookRotation(center - key.transform.position, Vector3.up);
        }
        if (green)
        {
            savedCam ??= (c.clearFlags, c.backgroundColor, c.cullingMask);
            var mask = 0;
            foreach (var r in player.GetComponentsInChildren<Renderer>(true)) mask |= 1 << r.gameObject.layer;
            c.clearFlags = CameraClearFlags.SolidColor; c.backgroundColor = new Color(0f, 0.85f, 0.1f); c.cullingMask = mask;
        }
        else RestoreCam();
    }

    static string matchMsg = "";

    static void ShowHud() { foreach (var c in hidden) if (c != null) c.enabled = true; hidden.Clear(); }

    static void RestoreCam()
    {
        if (savedCam is var (f, col, m) && Camera.main != null) { var c = Camera.main; c.clearFlags = f; c.backgroundColor = col; c.cullingMask = m; }
        savedCam = null;
    }

    static void ViewPreset(int v)
    {
        view = v;
        switch (v)
        {
            case 1: yaw = 90f; pitch = 5f; break;
            case 2: yaw = -90f; pitch = 5f; break;
            case 3: yaw = 0f; pitch = 5f; break;
            case 4: yaw = 90f; pitch = 80f; break;
            case 5: yaw = 180f; pitch = 10f; break;
        }
        if (v != 0 && !pov3 && player.PointOfView == EPointOfView.FirstPerson)
            player.PlayerBody.UpdatePlayerRenders(EPointOfView.ThirdPerson, player.Side);
    }

    static void PostRender(Camera c)
    {
        if (!Open || c != Camera.main || player == null) return;
        try { Clip.Run(c, player); } catch (Exception e) { Once.Log("clip", e); }
        if (!Runtime.live.TryGetValue(player, out var l)) return;
        if (lineMat == null)
        {
            var sh = Shader.Find("Hidden/Internal-Colored");
            if (sh == null) return;
            lineMat = new Material(sh) { hideFlags = HideFlags.HideAndDontSave };
            lineMat.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.Always);
            lineMat.SetInt("_ZWrite", 0);
        }
        var limbs = Runtime.LimbsOf(player);
        if (limbs == null) return;
        lineMat.SetPass(0);
        GL.PushMatrix();
        GL.Begin(GL.LINES);
        for (var i = 0; i < 2 && i < limbs.Length; i++)
        {
            var hand = limbs[i].solver.bone3?.transform;
            var tgt = l.target[i];
            var col = i == 0 ? new Color(0.2f, 0.8f, 1f) : new Color(1f, 0.6f, 0.1f);
            Cross(tgt, 0.03f, col);
            if (hand != null)
            {
                Cross(hand.position, 0.012f, Color.white);
                GL.Color(new Color(1f, 1f, 1f, 0.5f));
                GL.Vertex(hand.position); GL.Vertex(tgt);
            }
        }
        var frame = Runtime.Frame(player);
        if (frame != null)
        {
            GL.Color(Color.red); GL.Vertex(frame.position); GL.Vertex(frame.position + frame.right * 0.08f);
            GL.Color(Color.green); GL.Vertex(frame.position); GL.Vertex(frame.position + frame.forward * 0.08f);
            GL.Color(Color.blue); GL.Vertex(frame.position); GL.Vertex(frame.position - frame.up * 0.15f);
        }
        if (MarkOn && frame != null) try { Marks(frame); } catch (Exception e) { Once.Log("marks", e); }
        GL.End();
        GL.PopMatrix();
    }

    public static bool MarkOn;
    public static readonly List<Vector3> MarkPts = new List<Vector3>();
    public static Vector3 GunToWorld(Transform frame, Vector3 mm) => frame.TransformPoint(new Vector3(mm.x, -mm.z, mm.y) * 0.001f);
    public static Vector3 WorldToGun(Transform frame, Vector3 w) { var q = frame.InverseTransformPoint(w) * 1000f; return new Vector3(q.x, q.z, -q.y); }
    public static Transform Bone(string name)
    {
        if (!boneCache.TryGetValue(name, out var t) || t == null)
            boneCache[name] = t = player.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == name && x.GetComponentInParent<Animator>() != null) ?? player.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == name);
        return t;
    }
    static readonly Dictionary<string, Transform> boneCache = new Dictionary<string, Transform>();
    public static Vector3 IndexTip(int side = 1)
    {
        var sd = side == 0 ? "L" : "R";
        var b2 = Bone($"Base Human{sd}Digit22"); var b3 = Bone($"Base Human{sd}Digit23");
        return b2 != null && b3 != null ? b3.position + (b3.position - b2.position) * 0.9f : Vector3.zero;
    }
    static void Box(Renderer r, Color c)
    {
        var b = r.localBounds; var t = r.transform;
        var k = new Vector3[8];
        for (var i = 0; i < 8; i++) k[i] = t.TransformPoint(b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
        GL.Color(c);
        int[,] e = { { 0, 1 }, { 2, 3 }, { 4, 5 }, { 6, 7 }, { 0, 2 }, { 1, 3 }, { 4, 6 }, { 5, 7 }, { 0, 4 }, { 1, 5 }, { 2, 6 }, { 3, 7 } };
        for (var i = 0; i < 12; i++) { GL.Vertex(k[e[i, 0]]); GL.Vertex(k[e[i, 1]]); }
    }
    static void Marks(Transform frame)
    {
        foreach (var r in Clip.Gun(player)) if (r.name.ToLowerInvariant().Contains("trigger")) Box(r, new Color(1f, 0.5f, 0f));
        foreach (var t in frame.GetComponentsInChildren<Transform>(true))
        {
            if (!t.name.StartsWith("mod_")) continue;
            var c = t.name.StartsWith("mod_magazine") ? Color.blue : t.name.StartsWith("mod_pistol") ? Color.green : t.name.StartsWith("mod_foregrip") ? new Color(0.6f, 0f, 1f) : new Color(0.6f, 0.6f, 0.6f);
            Cross(t.position, t.name.StartsWith("mod_magazine") || t.name.StartsWith("mod_pistol") || t.name.StartsWith("mod_foregrip") ? 0.025f : 0.01f, c);
        }
        var tip = IndexTip(); if (tip != Vector3.zero) Cross(tip, 0.015f, Color.red);
        var palm = Bone("Base HumanLPalm"); if (palm != null) Cross(palm.position, 0.015f, Color.yellow);
        foreach (var m in MarkPts) Cross(GunToWorld(frame, m), 0.02f, Color.magenta);
    }

    static void Cross(Vector3 p, float s, Color c)
    {
        GL.Color(c);
        GL.Vertex(p - Vector3.right * s); GL.Vertex(p + Vector3.right * s);
        GL.Vertex(p - Vector3.up * s); GL.Vertex(p + Vector3.up * s);
        GL.Vertex(p - Vector3.forward * s); GL.Vertex(p + Vector3.forward * s);
    }

    static float Scale => Mathf.Max(1f, Screen.height / 1080f);

    public static void Draw()
    {
        if (!Open || player == null) return;
        var m = GUI.matrix;
        GUI.matrix = Matrix4x4.Scale(new Vector3(Scale, Scale, 1f));
        win = GUILayout.Window(0x9051, win, panel, "Weapon pose editor   (F7 close, F8 mouse to game)", new GUILayoutOption[0]);
        GUI.matrix = m;
    }

    static void Panel(int id)
    {
        var l = Runtime.live.TryGetValue(player, out var x) ? x : Runtime.Update(player);
        if (l == null) { GUILayout.Label("no gun"); GUI.DragWindow(); return; }
        var gunName = Runtime.GunName(player) ?? l.tpl;
        GUILayout.Label($"<b>{gunName}</b>   {l.tpl}");

        GUILayout.Label("Playing (click a layer to edit its state):");
        foreach (var (layer, state, t, w) in l.layers)
        {
            var mine = EditLayer(l).layer == layer;
            string ln = null; try { ln = Anim?.GetLayerName(layer); } catch { }
            if (GUILayout.Toggle(mine, $"  {ln ?? "L" + layer}: {state}   t {t:0.00}   w {w:0.00}", "button") && !mine) editLayer = layer;
        }
        if (editLayer >= 0 && GUILayout.Button("Back to the Hands layer")) editLayer = -1;

        GUILayout.BeginHorizontal();
        var fz = GUILayout.Toggle(freeze, "Freeze", "button");
        if (fz != freeze) SetFreeze(fz);
        var p3 = GUILayout.Toggle(pov3, "3P pose", "button");
        if (p3 != pov3) { pov3 = p3; player.PointOfView = p3 ? EPointOfView.ThirdPerson : savedPov; }
        green = GUILayout.Toggle(green, "Green", "button");
        lit = GUILayout.Toggle(lit, "Light", "button");
        hud = GUILayout.Toggle(hud, "HUD", "button");
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        Clip.On = GUILayout.Toggle(Clip.On, "Clipping", "button");
        if (Clip.On) Clip.Body = GUILayout.Toggle(Clip.Body, Clip.Body ? "Hands + arms + torso" : "Hands only", "button");
        if (Clip.On) Clip.Debug = GUILayout.Toggle(Clip.Debug, "Show tested points", "button");
        GUILayout.EndHorizontal();
        if (Clip.On)
        {
            GUILayout.Label($"<color=#ff00ff>hand inside gun</color> {Clip.handIn} of {Clip.handVerts} points, deepest {Clip.handMax:0.0} mm" + (Clip.Body ? $"   <color=#ffe600>arm/torso</color> {Clip.bodyIn}, deepest {Clip.bodyMax:0.0} mm" : ""));
            GUILayout.BeginHorizontal();
            Clip.Enclosed = GUILayout.Toggle(Clip.Enclosed, "Gun inside hand (cyan)", "button");
            if (Clip.Enclosed) GUILayout.Label($"<color=#00ffff>{Clip.gunIn} faces, deepest {Clip.gunMax:0.0} mm</color>");
            GUILayout.EndHorizontal();
            foreach (var (what, mm, part) in Clip.worstList.Take(5)) GUILayout.Label($"   {what}: {mm:0.0} mm into {part}");
            if (Clip.Trig >= 0f) GUILayout.Label($"   R index to trigger: {Clip.Trig:0.0} mm");
            GUILayout.BeginHorizontal();
            GUILayout.Label($"ignore contact under {Clip.Min:0.0} mm", GUILayout.Width(190));
            Clip.Min = GUILayout.HorizontalSlider(Clip.Min, 0.5f, 5f);
            GUILayout.EndHorizontal();
        }
        if (freeze)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label("time", GUILayout.Width(40));
            scrub = GUILayout.HorizontalSlider(scrub, 0f, 0.999f);
            GUILayout.Label(scrub.ToString("0.000"), GUILayout.Width(44));
            GUILayout.EndHorizontal();
        }

        GUILayout.BeginHorizontal();
        for (var i = 0; i < views.Length; i++) if (GUILayout.Toggle(view == i, views[i], "button") && view != i) ViewPreset(i);
        GUILayout.EndHorizontal();
        if (view != 0)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label("look at", GUILayout.Width(50));
            for (var i = 0; i < 3; i++) if (GUILayout.Toggle(Focus == i, focusLabels[i], "button") && Focus != i) { Focus = i; if (i > 0 && dist > 0.6f) dist = 0.45f; }
            GUILayout.EndHorizontal();
            Row("orbit", ref yaw, -180f, 180f); Row("pitch", ref pitch, -89f, 89f);
            Row("dist", ref dist, 0.3f, 4f); Row("height", ref height, 0.2f, 2f); Row("fov", ref fov, 10f, 80f);
        }

        var fc = Runtime.Firearm(player);
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Aim")) Try(() => fc.SetAim(!fc.IsAiming));
        if (GUILayout.Button("Inspect")) Try(() => fc.ExamineWeapon());
        if (GUILayout.Button("Mag")) Try(() => fc.CheckAmmo());
        if (GUILayout.Button("Chamber")) Try(() => fc.CheckChamber());
        if (GUILayout.Button("Mode")) Try(() => fc.CheckFireMode());
        if (GUILayout.Button("Reload")) PlayAnim("reload");
        GUILayout.EndHorizontal();

        GUILayout.Space(4);
        GUILayout.BeginHorizontal();
        if (GUILayout.Toggle(scope == 0, "Whole gun", "button")) scope = 0;
        if (GUILayout.Toggle(scope == 1, "This state", "button")) scope = 1;
        GUI.enabled = scope == 1;
        keyed = GUILayout.Toggle(keyed, keyed ? "Key at t" : "Constant", "button");
        GUI.enabled = true;
        GUILayout.EndHorizontal();
        GUILayout.Label("Editing: " + StateKey(l) + (scope == 1 && keyed ? $" @ {EditLayer(l).t:0.000}" : ""));
        GUILayout.BeginHorizontal();
        for (var i = 0; i < 6; i++) if (GUILayout.Toggle(part == Poses.Parts[i], partLabels[i], "button")) part = Poses.Parts[i];
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        for (var i = 6; i < partLabels.Length; i++) if (GUILayout.Toggle(part == Poses.Parts[i], partLabels[i], "button")) part = Poses.Parts[i];
        GUILayout.EndHorizontal();

        GUILayout.BeginHorizontal();
        GUILayout.Label("step", GUILayout.Width(40));
        for (var i = 0; i < Steps.Length; i++) if (GUILayout.Toggle(step == i, Steps[i] + (part.EndsWith("weight") ? "" : " mm/°"), "button")) step = i;
        GUILayout.EndHorizontal();

        var cur = Current(l, false) ?? (part.EndsWith("weight") ? new Xf { p = new[] { 1f, 0f, 0f } } : new Xf());
        var vals = cur.Clone();
        var changed = false;
        if (part.EndsWith("weight")) changed |= Axis("weight", ref vals.p[0], 0f, 1f, 0.05f * Steps[step]);
        else if (part.EndsWith("open")) { changed |= Axis("fingers (deg)", ref vals.p[0], -10f, 30f, Steps[step]); changed |= Axis("thumb + (deg)", ref vals.p[1], -20f, 40f, Steps[step]); }
        else
        {
            var rng = part.StartsWith("gun") ? 60f : 120f;
            var grip = part.EndsWith("grip");
            changed |= Axis(grip ? "hand x" : "x  right", ref vals.p[0], -rng, rng, Steps[step]);
            changed |= Axis(grip ? "hand y" : "y  up", ref vals.p[1], -rng, rng, Steps[step]);
            changed |= Axis(grip ? "hand z" : "z  fwd", ref vals.p[2], -rng, rng, Steps[step]);
            if (!part.Contains("elbow"))
            {
                changed |= Axis("pitch", ref vals.r[0], -45f, 45f, Steps[step]);
                changed |= Axis("yaw", ref vals.r[1], -45f, 45f, Steps[step]);
                changed |= Axis("roll", ref vals.r[2], -45f, 45f, Steps[step]);
            }
        }
        if (changed)
        {
            Checkpoint();
            var dst = Current(l, true);
            dst.p = vals.p; dst.r = vals.r;
        }

        GUILayout.BeginHorizontal();
        foreach (var (hp, side, lab) in new[] { ("L_hand", 0, "Fit L hand to gun"), ("R_hand", 1, "Fit R hand to gun") })
            if (GUILayout.Button(Fitter.Busy ? "fitting..." : lab) && !Fitter.Busy)
            {
                Checkpoint();
                var keep = part; part = hp;
                var fx = Current(l, true);
                part = side == 0 ? "L_open" : "R_open";
                Fitter.Open = Current(l, true);
                part = keep;
                Fitter.Start(fx, side);
            }
        GUILayout.EndHorizontal();
        if (Fitter.last.Length > 0) GUILayout.Label(Fitter.last);
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Hold this as reference")) { matchMsg = Matcher.Capture(player) ? "reference held (both hands)" : "no hands"; }
        GUI.enabled = Matcher.Has && scope == 1;
        if (GUILayout.Button("Match state to reference"))
        {
            Checkpoint();
            var keep = part; var msgs = new List<string>();
            var gp0 = Poses.All.TryGetValue(l.tpl, out var gpp) ? gpp : null;
            foreach (var (hp, side) in new[] { ("L_hand", 0), ("R_hand", 1) })
            {
                part = hp;
                var mx = Current(l, true);
                var star = gp0 != null && gp0.states.TryGetValue("*", out var all) ? Poses.Eval(all, hp, 0f) : null;
                msgs.Add(Matcher.Apply(player, side, mx, star));
            }
            part = keep;
            matchMsg = string.Join("   ", msgs);
        }
        GUI.enabled = true;
        GUILayout.EndHorizontal();
        if (matchMsg.Length > 0) GUILayout.Label(matchMsg);

        GUILayout.Label($"Wrist to target:  L {l.err[0]:0} mm   R {l.err[1]:0} mm   IK weight L {l.weight[0]:0.00} R {l.weight[1]:0.00}");
        var keys = Poses.All.TryGetValue(l.tpl, out var gp) && gp.states.TryGetValue(StateKey(l), out var ks) ? ks : null;
        if (keys != null && keys.Count > 0)
        {
            GUILayout.Label("Keys: " + string.Join("  ", keys.Select(k => k.t.ToString("0.000"))));
            if (freeze)
            {
                GUILayout.BeginHorizontal();
                foreach (var k in keys) if (GUILayout.Button(k.t.ToString("0.00"))) { scrub = k.t; }
                GUILayout.EndHorizontal();
            }
        }

        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Reset part")) { Checkpoint(); var d = Current(l, false); if (d != null) { d.p = part.EndsWith("weight") ? new[] { 1f, 0f, 0f } : new float[3]; d.r = new float[3]; if (part.EndsWith("weight")) RemovePart(l); } }
        if (GUILayout.Button("Delete key") && keys != null) { Checkpoint(); var d = KeyAt(l, keys); if (d != null) keys.Remove(d); }
        if (GUILayout.Button("Undo (" + undo.Count + ")")) Undo();
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Copy state")) GUIUtility.systemCopyBuffer = keys != null ? J.Write(keys) : "[]";
        if (GUILayout.Button("Paste state")) Try(() =>
        {
            var pasted = J.Read<List<Key>>(GUIUtility.systemCopyBuffer);
            if (pasted == null) return;
            Checkpoint();
            Current(l, true);
            Poses.All[l.tpl].states[StateKey(l)] = pasted;
        });
        if (GUILayout.Button("Revert")) { Poses.Load(); undo.Clear(); dirty = false; status = "reloaded poses.json"; }
        if (GUILayout.Button(dirty ? "<b>Save</b>" : "Save")) Try(() => { Poses.Save(); dirty = false; status = "saved " + DateTime.Now.ToString("HH:mm:ss"); });
        GUILayout.EndHorizontal();
        if (status.Length > 0) GUILayout.Label(status);
        GUI.DragWindow();
    }

    static Key KeyAt(Live l, List<Key> keys)
    {
        if (!keyed || scope == 0) return keys.FirstOrDefault();
        var t = EditLayer(l).t;
        return keys.FirstOrDefault(k => Mathf.Abs(k.t - t) < 0.005f);
    }

    static void RemovePart(Live l)
    {
        if (!Poses.All.TryGetValue(l.tpl, out var g) || !g.states.TryGetValue(StateKey(l), out var keys)) return;
        KeyAt(l, keys)?.parts.Remove(part);
    }

    static void Try(Action a) { try { a(); status = ""; } catch (Exception e) { status = e.GetType().Name + ": " + e.Message; } }

    static void Row(string label, ref float v, float lo, float hi)
    {
        GUILayout.BeginHorizontal();
        GUILayout.Label(label, GUILayout.Width(50));
        v = GUILayout.HorizontalSlider(v, lo, hi);
        GUILayout.Label(v.ToString("0.0"), GUILayout.Width(44));
        GUILayout.EndHorizontal();
    }

    static readonly Dictionary<string, string> fields = new Dictionary<string, string>();

    static bool Axis(string label, ref float v, float lo, float hi, float st)
    {
        var old = v;
        GUILayout.BeginHorizontal();
        GUILayout.Label(label, GUILayout.Width(62));
        if (GUILayout.Button("-", GUILayout.Width(26))) v -= st;
        v = GUILayout.HorizontalSlider(v, lo, hi, GUILayout.Width(190));
        if (GUILayout.Button("+", GUILayout.Width(26))) v += st;
        var key = part + label;
        var shown = v.ToString("0.##");
        if (!fields.TryGetValue(key, out var txt) || (float.TryParse(txt, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var tv) && tv != v && GUI.GetNameOfFocusedControl() != key)) txt = shown;
        GUI.SetNextControlName(key);
        txt = GUILayout.TextField(txt, GUILayout.Width(60));
        fields[key] = txt;
        if (GUI.GetNameOfFocusedControl() == key && float.TryParse(txt, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var typed)) v = typed;
        GUILayout.EndHorizontal();
        v = (float)Math.Round(v, 2);
        return v != old;
    }

    public static void DevSet(string p, int sc, bool k) { part = p; scope = sc; keyed = k; }
    static float reloadOff;
    public static void PlayAnim(string what)
    {
        var fa = player?.HandsAnimator?.TryCast<FirearmsAnimator>();
        if (fa == null) { status = "no firearm animator"; return; }
        switch (what)
        {
            case "reload": fa.SetCanReload(true); fa.SetMagInWeapon(true); fa.Reload(0, 0, false); reloadOff = Time.time + 0.3f; break;
            case "look": fa.LookTrigger(); break;
            case "ammo": fa.CheckAmmo(); break;
            case "chamber": fa.CheckChamber(); break;
            case "mode": fa.TriggerFiremodeCheck(); break;
            case "idle": fa.Idle(); break;
        }
    }
    public static void DevCam(float[] v) { yaw = v[0]; pitch = v[1]; dist = v[2]; height = v[3]; fov = v[4]; }
    public static void DevFreeze(bool on, float t) { SetFreeze(on); scrub = t; }
    public static void DevView(int v, bool g, bool third) { ViewPreset(v); green = g; if (third != pov3) { pov3 = third; player.PointOfView = third ? EPointOfView.ThirdPerson : savedPov; } }
}

public static class Matcher
{
    public static bool Has;
    static readonly Vector3[] refPos = new Vector3[2];
    static readonly Quaternion[] refRot = new Quaternion[2];

    public static bool Capture(Player p)
    {
        var limbs = Runtime.LimbsOf(p); var fr = Runtime.Frame(p);
        if (limbs == null || fr == null || limbs.Length < 2) return false;
        var inv = Quaternion.Inverse(fr.rotation);
        for (var i = 0; i < 2; i++) { refPos[i] = inv * (limbs[i].solver.IKPosition - fr.position); refRot[i] = inv * limbs[i].solver.IKRotation; }
        Has = true;
        return true;
    }

    public static string Apply(Player p, int side, Xf x, Xf star)
    {
        if (!Has) return "no reference held";
        var limbs = Runtime.LimbsOf(p); var fr = Runtime.Frame(p);
        if (!Runtime.live.TryGetValue(p, out var l) || limbs == null || fr == null) return "no gun";
        var inv = Quaternion.Inverse(fr.rotation);
        var cur = inv * (limbs[side].solver.IKPosition - fr.position);
        var d = (refPos[side] - cur) * 1000f;
        var before = d.magnitude;
        x.p[0] += d.x; x.p[1] += d.z; x.p[2] += -d.y;
        var raw = inv * l.rawRot[side];
        var q = refRot[side] * Quaternion.Inverse(raw);
        var sr = star != null ? star.r : new float[3];
        var e = Solve(q, new Vector3(sr[0] + x.r[0], sr[1] + x.r[1], sr[2] + x.r[2]));
        x.r[0] = e.x - sr[0]; x.r[1] = e.y - sr[1]; x.r[2] = e.z - sr[2];
        for (var i = 0; i < 3; i++) { x.p[i] = (float)Math.Round(x.p[i], 1); x.r[i] = (float)Math.Round(x.r[i], 2); }
        return $"{(side == 0 ? "L" : "R")} matched: was {before:0.0} mm off; offset p ({x.p[0]:0.0}, {x.p[1]:0.0}, {x.p[2]:0.0}) r ({x.r[0]:0.00}, {x.r[1]:0.00}, {x.r[2]:0.00})";
    }

    static Vector3 Err(Vector3 e, Quaternion q)
    {
        var d = Runtime.LocalRot(new Xf { r = new[] { e.x, e.y, e.z } }) * Quaternion.Inverse(q);
        d.ToAngleAxis(out var a, out var ax);
        if (a > 180f) a -= 360f;
        return float.IsNaN(ax.x) ? Vector3.zero : ax * a;
    }

    public static Vector3 Solve(Quaternion q, Vector3 e)
    {
        for (var it = 0; it < 30; it++)
        {
            var r = Err(e, q);
            if (r.magnitude < 0.01f) break;
            const float h = 0.01f;
            var c0 = (Err(e + new Vector3(h, 0, 0), q) - r) / h;
            var c1 = (Err(e + new Vector3(0, h, 0), q) - r) / h;
            var c2 = (Err(e + new Vector3(0, 0, h), q) - r) / h;
            var det = Vector3.Dot(c0, Vector3.Cross(c1, c2));
            if (Mathf.Abs(det) < 1e-8f) break;
            var nr = -r;
            var s0 = Vector3.Dot(nr, Vector3.Cross(c1, c2)) / det;
            var s1 = Vector3.Dot(c0, Vector3.Cross(nr, c2)) / det;
            var s2 = Vector3.Dot(c0, Vector3.Cross(c1, nr)) / det;
            var step = new Vector3(s0, s1, s2);
            if (step.magnitude > 20f) step = step.normalized * 20f;
            e += step;
        }
        return e;
    }
}

public static class Fitter
{
    public static System.Collections.IEnumerator job;
    public static string last = "";
    public static bool Busy => job != null;

    public static void Tick()
    {
        if (job == null) return;
        var ok = false;
        try { ok = job.MoveNext(); }
        catch (Exception e) { Once.Log("fit", e); }
        if (!ok) { job = null; Runtime.NoEase = false; Clip.Every = false; Clip.FitSide = -1; Open = null; }
    }

    static float Sq(float x) => x * x;
    public static float Cost(int side) => Clip.penE[side] / 20f + 0.3f * Clip.gunE[side] + 30f * Sq(Mathf.Max(0f, Clip.gapS[side] - 1f));
    static float Pull(Xf x, Xf s0)
    {
        float a = 0f, b = 0f;
        for (var i = 0; i < 3; i++) { a += Sq(x.p[i] - s0.p[i]); b += Sq(x.r[i] - s0.r[i]); }
        if (Open != null) b += Sq(Open.p[0] - open0) + Sq(Open.p[1] - thumb0);
        return 0.05f * a + 0.1f * b;
    }

    public static bool Trigger;
    public static Xf Open;
    public static void Start(Xf x, int side, float mm = 30f, float deg = 20f, Action<string> report = null) => job = Run(x, side, mm, deg, report);
    static float TrigCost(int side) => Trigger && side == 1 && Clip.Trig >= 0f ? 5f * Sq(Mathf.Max(0f, Clip.Trig - 2f)) : 0f;

    static float open0, thumb0;
    static System.Collections.IEnumerator Run(Xf x, int side, float mm, float deg, Action<string> report)
    {
        open0 = Open != null ? Open.p[0] : 0f;
        thumb0 = Open != null ? Open.p[1] : 0f;
        var wasOn = Clip.On;
        Runtime.NoEase = true; Clip.Every = true; Clip.On = true; Clip.FitSide = side;
        for (var i = 0; i < 4; i++) yield return null;
        var hn = side == 0 ? "L" : "R";
        var start = x.Clone();
        yield return null; yield return null;
        float c0 = Cost(side) + TrigCost(side), h0 = Clip.handMaxS[side], k0 = Clip.gunMaxS[side], g0 = Clip.gapS[side], tr0 = Clip.Trig;
        if (g0 > 12f)
        {
            last = $"{hn} hand is {g0:0} mm or more off the gun: not fitted";
            report?.Invoke(last); Clip.On = wasOn; yield break;
        }
        if (c0 < 10f && !(Trigger && side == 1))
        {
            last = $"{hn} hand clean (cost {c0:0.0}, in gun {h0:0.0} mm, gun in hand {k0:0.0} mm): not fitted";
            report?.Invoke(last); Clip.On = wasOn; yield break;
        }
        var best = c0;
        foreach (var st in new[] { 6f, 2.5f, 1f })
            for (var it = 0; it < 5; it++)
            {
                var improved = false;
                for (var dim = 0; dim < (Open != null ? 8 : 6); dim++)
                    foreach (var dir in new[] { 1f, -1f })
                    {
                        var arr = dim < 3 ? x.p : dim < 6 ? x.r : Open.p; var j = dim < 6 ? dim % 3 : dim - 6;
                        var old = arr[j];
                        var nv = dim < 6 ? Mathf.Clamp(old + dir * st, (dim < 3 ? start.p : start.r)[j] - (dim < 3 ? mm : deg), (dim < 3 ? start.p : start.r)[j] + (dim < 3 ? mm : deg))
                                         : Mathf.Clamp(old + dir * st, 0f, dim == 6 ? 25f : 30f);
                        if (Mathf.Abs(nv - old) < 1e-4f) continue;
                        arr[j] = nv;
                        yield return null; yield return null; yield return null;
                        var c = Cost(side) + Pull(x, start) + TrigCost(side);
                        if (c < best - 0.01f) { best = c; improved = true; break; }
                        arr[j] = old;
                    }
                if (!improved) break;
            }
        var kept = c0 - best < Mathf.Max(5f, 0.15f * c0) && !(Trigger && side == 1 && tr0 > 4f);
        if (kept) { for (var i = 0; i < 3; i++) { x.p[i] = start.p[i]; x.r[i] = start.r[i]; } if (Open != null) { Open.p[0] = open0; Open.p[1] = thumb0; } }
        for (var i = 0; i < 3; i++) { x.p[i] = (float)Math.Round(x.p[i], 1); x.r[i] = (float)Math.Round(x.r[i], 1); }
        for (var i = 0; i < 5; i++) yield return null;
        var worse = false;
        if (!kept && Cost(side) + TrigCost(side) > c0 - 1f)
        {
            worse = true;
            for (var i = 0; i < 3; i++) { x.p[i] = start.p[i]; x.r[i] = start.r[i]; }
            if (Open != null) { Open.p[0] = open0; Open.p[1] = thumb0; }
            for (var i = 0; i < 5; i++) yield return null;
        }
        last = (kept ? "(gain under 15%: kept) " : worse ? "(no better once settled: reverted) " : "") + $"{hn} hand fit: cost {c0:0.0} -> {Cost(side):0.0}; hand in gun {h0:0.0} -> {Clip.handMaxS[side]:0.0} mm, gun in hand {k0:0.0} -> {Clip.gunMaxS[side]:0.0} mm, gap {g0:0.0} -> {Clip.gapS[side]:0.0} mm{(Trigger && side == 1 ? $", trigger {tr0:0.0} -> {Clip.Trig:0.0} mm" : "")}; offset p ({x.p[0]:0.0}, {x.p[1]:0.0}, {x.p[2]:0.0}) r ({x.r[0]:0.0}, {x.r[1]:0.0}, {x.r[2]:0.0})" + (Open != null ? $" open {Open.p[0]:0.0} thumb +{Open.p[1]:0.0}" : "");
        if (Open != null) { Open.p[0] = (float)Math.Round(Open.p[0], 1); Open.p[1] = (float)Math.Round(Open.p[1], 1); }
        report?.Invoke(last);
        Clip.On = wasOn;
    }
}

public static class Clip
{
    public static bool On, Body = true;
    public static bool Debug;
    public static bool Flip;
    public static float Min = 1.5f;
    public static int handIn, bodyIn, handVerts, bodyVerts, gunIn;
    public static float gunMax;
    public static bool Enclosed = true;
    public static bool Every;
    public static int FitSide = -1;
    public static float Tol = 2f;
    public static readonly float[] penE = new float[2], handMaxS = new float[2], gunMaxS = new float[2], gapS = new float[2];
    public static readonly float[] gunE = new float[2];
    public static float handMax, bodyMax;
    public static string Worst = "";
    public static float Trig = -1f;
    public static Vector3 TrigTip, TrigAt;
    public static readonly List<(string what, float mm, string part)> worstList = new List<(string, float, string)>();
    public static void Relog() { logged = false; }
    static bool logged;
    public static void Stop() { }

    class Vox
    {
        public Vector3 min; public float cell; public int nx, ny, nz; public ushort[] d;
        public Vector3[] v; public int[] t;
        public ushort[] o;
        public float Gap(Vector3 p) => o == null ? Margin : Mathf.Clamp(-Signed(p), 0f, Margin);
        float S(int x, int y, int z)
        {
            if (x < 0 || y < 0 || z < 0 || x >= nx || y >= ny || z >= nz) return -1000f;
            var i = (z * ny + y) * nx + x;
            if (d[i] > 0) return d[i] - 1.5f;
            return o != null ? 1.5f - o[i] : -1.5f;
        }
        public float Signed(Vector3 p)
        {
            var fx = (p.x - min.x) / cell - 0.5f; var fy = (p.y - min.y) / cell - 0.5f; var fz = (p.z - min.z) / cell - 0.5f;
            int x0 = Mathf.FloorToInt(fx), y0 = Mathf.FloorToInt(fy), z0 = Mathf.FloorToInt(fz);
            float tx = fx - x0, ty = fy - y0, tz = fz - z0;
            var c00 = Mathf.Lerp(S(x0, y0, z0), S(x0 + 1, y0, z0), tx);
            var c10 = Mathf.Lerp(S(x0, y0 + 1, z0), S(x0 + 1, y0 + 1, z0), tx);
            var c01 = Mathf.Lerp(S(x0, y0, z0 + 1), S(x0 + 1, y0, z0 + 1), tx);
            var c11 = Mathf.Lerp(S(x0, y0 + 1, z0 + 1), S(x0 + 1, y0 + 1, z0 + 1), tx);
            return Mathf.Lerp(Mathf.Lerp(c00, c10, ty), Mathf.Lerp(c01, c11, ty), tz) * cell / 3f;
        }
        public float Depth(Vector3 p) => Mathf.Max(0f, Signed(p));
    }
    static readonly Dictionary<Mesh, Vox> vox = new Dictionary<Mesh, Vox>(ById<Mesh>.Cmp);
    const float Margin = 0.008f;

    static Vox Voxelize(Mesh m)
    {
        var t0 = Time.realtimeSinceStartup;
        if (!Geometry(m, out var v, out var t) || v.Length == 0 || t.Length == 0) return null;
        var b = m.bounds;
        var big = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
        b.Expand(2f * Margin);
        var o = Build(v, t, b, Mathf.Max(big / 320f, 0.0005f), true);
        o.v = v; o.t = t;
        var inside = 0; foreach (var x in o.d) if (x > 0) inside++;
        Plugin.Log.LogInfo($"clip: voxelized {m.name} ({t.Length / 3} tris) {o.nx}x{o.ny}x{o.nz} cells of {o.cell * 1000f:0.00} mm, {inside} inside, {(Time.realtimeSinceStartup - t0) * 1000f:0} ms");
        return o;
    }

    static byte[] votesBuf = new byte[0];
    static List<float>[] colsBuf = new List<float>[0];
    static Vox Build(Vector3[] v, int[] t, Bounds b, float cell, bool outside = false, Vox reuse = null)
    {
        var ext = b.size;
        int nx, ny, nz;
        while (true)
        {
            nx = (int)(ext.x / cell) + 3; ny = (int)(ext.y / cell) + 3; nz = (int)(ext.z / cell) + 3;
            if ((long)nx * ny * nz <= 3000000) break;
            cell *= 1.25f;
        }
        var o = reuse ?? new Vox();
        o.min = b.min - Vector3.one * cell; o.cell = cell; o.nx = nx; o.ny = ny; o.nz = nz;
        var N = nx * ny * nz;
        if (votesBuf.Length < N) votesBuf = new byte[N]; else Array.Clear(votesBuf, 0, N);
        var votes = votesBuf;
        int[] n = { nx, ny, nz };
        const float J = 0.0137f, J2 = 0.0291f;
        var c = new int[3];
        for (var ax = 0; ax < 3; ax++)
        {
            int ua = (ax + 1) % 3, va = (ax + 2) % 3;
            int nu = n[ua], nv = n[va], na = n[ax];
            if (colsBuf.Length < nu * nv) Array.Resize(ref colsBuf, nu * nv);
            for (var k = 0; k < nu * nv; k++) colsBuf[k]?.Clear();
            var cols = colsBuf;
            for (var i = 0; i + 2 < t.Length; i += 3)
            {
                var p0 = (v[t[i]] - o.min) / cell; var p1 = (v[t[i + 1]] - o.min) / cell; var p2 = (v[t[i + 2]] - o.min) / cell;
                float u0 = p0[ua], u1 = p1[ua], u2 = p2[ua], v0 = p0[va], v1 = p1[va], v2 = p2[va];
                var den = (v1 - v2) * (u0 - u2) + (u2 - u1) * (v0 - v2);
                if (Mathf.Abs(den) < 1e-9f) continue;
                var iu0 = Mathf.Max(0, Mathf.CeilToInt(Mathf.Min(u0, Mathf.Min(u1, u2)) - 0.5f - J));
                var iu1 = Mathf.Min(nu - 1, Mathf.FloorToInt(Mathf.Max(u0, Mathf.Max(u1, u2)) - 0.5f - J));
                var iv0 = Mathf.Max(0, Mathf.CeilToInt(Mathf.Min(v0, Mathf.Min(v1, v2)) - 0.5f - J2));
                var iv1 = Mathf.Min(nv - 1, Mathf.FloorToInt(Mathf.Max(v0, Mathf.Max(v1, v2)) - 0.5f - J2));
                for (var iu = iu0; iu <= iu1; iu++)
                    for (var iv = iv0; iv <= iv1; iv++)
                    {
                        float cu = iu + 0.5f + J, cv = iv + 0.5f + J2;
                        var l0 = ((v1 - v2) * (cu - u2) + (u2 - u1) * (cv - v2)) / den;
                        var l1 = ((v2 - v0) * (cu - u2) + (u0 - u2) * (cv - v2)) / den;
                        var l2 = 1f - l0 - l1;
                        if (l0 < 0f || l1 < 0f || l2 < 0f) continue;
                        var a = l0 * p0[ax] + l1 * p1[ax] + l2 * p2[ax];
                        var k = iu * nv + iv;
                        (cols[k] ?? (cols[k] = new List<float>())).Add(a);
                    }
            }
            for (var iu = 0; iu < nu; iu++)
                for (var iv = 0; iv < nv; iv++)
                {
                    var hits = cols[iu * nv + iv];
                    if (hits == null || hits.Count < 2) continue;
                    hits.Sort();
                    var h = 0;
                    c[ua] = iu; c[va] = iv;
                    for (var ia = 0; ia < na; ia++)
                    {
                        var centre = ia + 0.5f;
                        while (h < hits.Count && hits[h] < centre) h++;
                        if ((h & 1) == 1) { c[ax] = ia; votes[(c[2] * ny + c[1]) * nx + c[0]]++; }
                    }
                }
        }
        var d = reuse != null && reuse.d != null && reuse.d.Length >= N ? reuse.d : new ushort[N];
        if (d == reuse?.d) Array.Clear(d, 0, N);
        var inside = 0;
        for (var i = 0; i < N; i++) if (votes[i] >= 2) { d[i] = 60000; inside++; }
        if (outside) inside += Enclose(d, nx, ny, nz);
        Chamfer(d, nx, ny, nz, 0);
        if (outside)
        {
            var od = new ushort[N];
            for (var i = 0; i < N; i++) od[i] = d[i] > 0 ? (ushort)0 : (ushort)60000;
            Chamfer(od, nx, ny, nz, 60000);
            o.o = od;
        }
        o.d = d;
        return o;
    }

    static int Enclose(ushort[] d, int nx, int ny, int nz)
    {
        var N = nx * ny * nz;
        var hits = new byte[N];
        int[] n = { nx, ny, nz };
        int[] st = { 1, nx, nx * ny };
        for (var ax = 0; ax < 3; ax++)
        {
            int ua = (ax + 1) % 3, va = (ax + 2) % 3;
            for (var iu = 0; iu < n[ua]; iu++)
                for (var iv = 0; iv < n[va]; iv++)
                {
                    var b0 = iu * st[ua] + iv * st[va];
                    var seen = false;
                    for (var k = 0; k < n[ax]; k++) { var i = b0 + k * st[ax]; if (d[i] > 0) seen = true; else if (seen) hits[i]++; }
                    seen = false;
                    for (var k = n[ax] - 1; k >= 0; k--) { var i = b0 + k * st[ax]; if (d[i] > 0) seen = true; else if (seen) hits[i]++; }
                }
        }
        var added = 0;
        for (var i = 0; i < N; i++) if (d[i] == 0 && hits[i] >= 5) { d[i] = 60000; added++; }
        return added;
    }

    static bool Geometry(Mesh m, out Vector3[] v, out int[] t)
    {
        v = null; t = null;
        if (m.isReadable) { v = m.vertices.ToArray(); t = m.triangles.ToArray(); return true; }
        try
        {
            var pa = m.GetVertexAttributes().FirstOrDefault(a => a.attribute == UnityEngine.Rendering.VertexAttribute.Position);
            if (pa.format != UnityEngine.Rendering.VertexAttributeFormat.Float32 || pa.dimension < 3)
            { Plugin.Log.LogInfo($"clip: mesh {m.name}: positions are {pa.format} x{pa.dimension}: left out"); return false; }
            var off = m.GetVertexAttributeOffset(UnityEngine.Rendering.VertexAttribute.Position);
            var stride = m.GetVertexBufferStride(pa.stream);
            var n = m.vertexCount;
            var rawIl = new Il2CppStructArray<byte>(stride * n);
            using (var vb = m.GetVertexBuffer(pa.stream))
            {
                if (vb == null) { Plugin.Log.LogInfo($"clip: mesh {m.name}: no vertex buffer"); return false; }
                vb.GetData(rawIl.Cast<Il2CppSystem.Array>(), 0, 0, rawIl.Length);
            }
            var raw = rawIl.ToArray();
            v = new Vector3[n];
            for (var i = 0; i < n; i++)
            {
                var o = i * stride + off;
                v[i] = new Vector3(BitConverter.ToSingle(raw, o), BitConverter.ToSingle(raw, o + 4), BitConverter.ToSingle(raw, o + 8));
            }
            var wide = m.indexFormat == UnityEngine.Rendering.IndexFormat.UInt32;
            var tl = new List<int>();
            using (var ib = m.GetIndexBuffer())
            {
                if (ib == null) { Plugin.Log.LogInfo($"clip: mesh {m.name}: no index buffer"); return false; }
                var irIl = new Il2CppStructArray<byte>(ib.count * ib.stride);
                ib.GetData(irIl.Cast<Il2CppSystem.Array>(), 0, 0, irIl.Length);
                var ir = irIl.ToArray();
                for (var sm = 0; sm < m.subMeshCount; sm++)
                {
                    var d = m.GetSubMesh(sm);
                    if (d.topology != MeshTopology.Triangles) continue;
                    for (var i = 0; i < d.indexCount; i++)
                    {
                        var at = d.indexStart + i;
                        var ix = wide ? BitConverter.ToInt32(ir, at * 4) : BitConverter.ToUInt16(ir, at * 2);
                        tl.Add(ix + d.baseVertex);
                    }
                }
            }
            t = tl.ToArray();
            var bad = t.Count(x => x < 0 || x >= n);
            if (bad > 0) { Plugin.Log.LogInfo($"clip: mesh {m.name}: {bad} indices out of range: left out"); return false; }
            return true;
        }
        catch (Exception e) { Plugin.Log.LogInfo($"clip: mesh {m.name}: GPU read failed: {e.Message}"); return false; }
    }

    static List<(int dx, int dy, int dz, int w)> fw;
    static void Chamfer(ushort[] d, int nx, int ny, int nz, int edge)
    {
        if (fw == null)
        {
            fw = new List<(int, int, int, int)>();
            for (var dz = -1; dz <= 1; dz++) for (var dy = -1; dy <= 1; dy++) for (var dx = -1; dx <= 1; dx++)
            {
                var before = dz < 0 || (dz == 0 && (dy < 0 || (dy == 0 && dx < 0)));
                if (!before) continue;
                var sm = Mathf.Abs(dx) + Mathf.Abs(dy) + Mathf.Abs(dz);
                fw.Add((dx, dy, dz, sm == 1 ? 3 : sm == 2 ? 4 : 5));
            }
        }
        for (var pass = 0; pass < 2; pass++)
        {
            var sg = pass == 0 ? 1 : -1;
            for (var zi = 0; zi < nz; zi++)
            {
                var z = pass == 0 ? zi : nz - 1 - zi;
                for (var yi = 0; yi < ny; yi++)
                {
                    var y = pass == 0 ? yi : ny - 1 - yi;
                    for (var xi = 0; xi < nx; xi++)
                    {
                        var x = pass == 0 ? xi : nx - 1 - xi;
                        var i = (z * ny + y) * nx + x;
                        if (d[i] == 0) continue;
                        int best = d[i];
                        foreach (var (dx, dy, dz, w) in fw)
                        {
                            int X = x + dx * sg, Y = y + dy * sg, Z = z + dz * sg;
                            var q = (X < 0 || Y < 0 || Z < 0 || X >= nx || Y >= ny || Z >= nz) ? edge : d[(Z * ny + Y) * nx + X];
                            if (q + w < best) best = q + w;
                        }
                        d[i] = (ushort)Mathf.Min(best, 60000);
                    }
                }
            }
        }
    }

    static Vox VoxOf(Mesh m)
    {
        if (m == null) return null;
        if (!vox.TryGetValue(m, out var g)) vox[m] = g = Voxelize(m);
        return g;
    }

    static bool Usable(Renderer r, HashSet<Renderer> lodHidden)
    {
        if (r == null || !r.enabled || !r.gameObject.activeInHierarchy || lodHidden.Contains(r)) return false;
        if (Skinned(r, out var sk)) return sk.sharedMesh != null && sk.sharedMesh.vertexCount >= 12;
        var mf = r.GetComponent<MeshFilter>();
        return r.TryCast<MeshRenderer>() != null && mf != null && mf.sharedMesh != null && mf.sharedMesh.vertexCount >= 12;
    }

    static bool Skinned(Renderer r, out SkinnedMeshRenderer sk) => (sk = r.TryCast<SkinnedMeshRenderer>()) != null;
    static Mesh MeshOf(Renderer r) => Skinned(r, out var sk) ? sk.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh;

    static HashSet<Renderer> LodHidden(Transform root)
    {
        var hide = new HashSet<Renderer>(ById<Renderer>.Cmp);
        foreach (var g in root.GetComponentsInChildren<LODGroup>(true))
        {
            var lods = g.GetLODs();
            for (var i = 1; i < lods.Length; i++) foreach (var r in lods[i].renderers) if (r != null) hide.Add(r);
        }
        return hide;
    }

    public static List<Renderer> Gun(Player p)
    {
        var w = Runtime.Frame(p);
        if (w == null) return new List<Renderer>();
        var hide = LodHidden(w);
        var res = new List<Renderer>();
        var seen = new List<(Mesh m, Matrix4x4 at)>();
        foreach (var r in w.GetComponentsInChildren<Renderer>(true))
        {
            if (!Usable(r, hide)) continue;
            var n = r.name.ToLowerInvariant();
            if (n.Contains("jet") || n.Contains("flash") || n.Contains("shell") || n.Contains("smoke")) continue;
            var lod = System.Text.RegularExpressions.Regex.Match(n, @"lod(\d)");
            if (lod.Success && lod.Groups[1].Value != "0") continue;
            var m = MeshOf(r);
            var at = r.transform.localToWorldMatrix;
            if (seen.Any(x => x.m == m && (x.at.GetColumn(3) - at.GetColumn(3)).sqrMagnitude < 1e-6f)) continue;
            seen.Add((m, at));
            res.Add(r);
        }
        return res;
    }

    static List<Renderer> Drawn(EFT.Visual.LoddedSkin skin)
    {
        var res = new List<Renderer>();
        var it = skin.GetRenderers()?.GetEnumerator();
        if (it == null) return res;
        var step = it.Cast<Il2CppSystem.Collections.IEnumerator>();
        while (step.MoveNext()) if (it.Current != null) res.Add(it.Current);
        return res;
    }

    public static List<SkinnedMeshRenderer> Subjects(Player p)
    {
        var res = new List<SkinnedMeshRenderer>();
        var skins = p.PlayerBody?.BodySkins;
        if (skins == null) return res;
        foreach (var bp in new[] { EBodyModelPart.Body, EBodyModelPart.Hands })
        {
            if (!skins.ContainsKey(bp) || skins[bp] == null) continue;
            var rs = Drawn(skins[bp]);
            var r = rs.FirstOrDefault(x => x.enabled && x.gameObject.activeInHierarchy && x.isVisible) ?? rs.FirstOrDefault(x => x.enabled && x.gameObject.activeInHierarchy);
            if (r != null && Skinned(r, out var sk) && sk.sharedMesh != null) res.Add(sk);
        }
        return res;
    }

    class Skin
    {
        public Mesh mesh; public Vector3[] rest; public BoneWeight[] bw; public Matrix4x4[] bind; public int[] tris;
        public bool[] hand; public int[] side; public int[][] handTris; public string[] label; public Vector3[] world; public float[] depth; public int[] part; public bool[] tested;
        public Matrix4x4[] M;
    }
    static readonly Dictionary<SkinnedMeshRenderer, Skin> skins = new Dictionary<SkinnedMeshRenderer, Skin>(ById<SkinnedMeshRenderer>.Cmp);

    static Skin SkinOf(SkinnedMeshRenderer sk)
    {
        if (skins.TryGetValue(sk, out var s) && s != null && s.mesh == sk.sharedMesh) return s;
        var m = sk.sharedMesh;
        if (!m.isReadable) { Plugin.Log.LogInfo($"clip: body mesh {m.name} is not readable"); skins[sk] = null; return null; }
        var bones = sk.bones;
        s = new Skin { mesh = m, rest = m.vertices.ToArray(), bw = m.boneWeights.ToArray(), bind = m.bindposes.ToArray(), tris = m.triangles.ToArray() };
        var nv = s.rest.Length;
        if (s.bw.Length != nv || s.bind.Length != bones.Length) { Plugin.Log.LogInfo($"clip: body mesh {m.name}: {s.bw.Length} weights, {s.bind.Length} bind poses, {bones.Length} bones: left out"); skins[sk] = null; return null; }
        s.hand = new bool[nv]; s.side = new int[nv]; s.label = new string[nv]; s.world = new Vector3[nv]; s.depth = new float[nv]; s.part = new int[nv]; s.tested = new bool[nv];
        s.M = new Matrix4x4[bones.Length];
        var names = new Dictionary<string, int>();
        for (var i = 0; i < nv; i++)
        {
            var bi = s.bw[i].boneIndex0;
            var bn = bi >= 0 && bi < bones.Length && bones[bi] != null ? bones[bi].name : "?";
            s.hand[i] = IsHand(bn);
            s.side[i] = !s.hand[i] ? -1 : bn.Contains("HumanL") ? 0 : bn.Contains("HumanR") ? 1 : -1;
            s.label[i] = Label(bn);
            names[bn] = names.TryGetValue(bn, out var k) ? k + 1 : 1;
        }
        s.handTris = new int[2][];
        for (var sd = 0; sd < 2; sd++)
        {
            var l = new List<int>();
            for (var i = 0; i + 2 < s.tris.Length; i += 3)
                if (s.side[s.tris[i]] == sd && s.side[s.tris[i + 1]] == sd && s.side[s.tris[i + 2]] == sd) { l.Add(s.tris[i]); l.Add(s.tris[i + 1]); l.Add(s.tris[i + 2]); }
            s.handTris[sd] = l.ToArray();
        }
        Plugin.Log.LogInfo($"clip: body mesh {m.name}: hand triangles L {s.handTris[0].Length / 3}, R {s.handTris[1].Length / 3}");
        Plugin.Log.LogInfo($"clip: body mesh {m.name} {nv} verts; main bones: " + string.Join(", ", names.OrderByDescending(x => x.Value).Select(x => $"{x.Key} ({x.Value}{(IsHand(x.Key) ? " hand" : "")})")));
        skins[sk] = s;
        return s;
    }

    static bool IsHand(string bone)
    {
        var b = bone.ToLowerInvariant();
        return b.Contains("digit") || b.Contains("palm") || b.Contains("finger") || (b.Contains("hand") && !b.Contains("forearm"));
    }

    static string Label(string bone)
    {
        var side = bone.Contains("HumanL") ? "L " : bone.Contains("HumanR") ? "R " : "";
        var b = bone.ToLowerInvariant();
        var m = System.Text.RegularExpressions.Regex.Match(b, @"digit(\d)");
        if (m.Success) return side + new[] { "digit", "thumb", "index", "middle", "ring", "little", "digit", "digit", "digit", "digit" }[m.Groups[1].Value[0] - '0'];
        if (b.Contains("palm")) return side + "palm";
        if (b.Contains("forearm")) return side + "forearm";
        if (b.Contains("upperarm")) return side + "upper arm";
        return bone.Replace("Base Human", "");
    }

    static Material mat;
    static readonly List<SkinnedMeshRenderer> lastSubjects = new List<SkinnedMeshRenderer>();

    public static void Run(Camera c, Player p)
    {
        if (!On || p == null) return;
        var gun = Gun(p);
        var parts = new List<(Renderer r, Vox g, Matrix4x4 inv, float scale, Bounds b)>();
        var all = new Bounds(); var any = false;
        foreach (var r in gun)
        {
            if (Skinned(r, out _)) continue;
            var g = VoxOf(MeshOf(r));
            if (g == null) continue;
            var b = r.bounds; b.Expand(2f * Margin);
            var sc = r.transform.lossyScale;
            parts.Add((r, g, r.transform.worldToLocalMatrix, Mathf.Max(Mathf.Abs(sc.x), Mathf.Max(Mathf.Abs(sc.y), Mathf.Abs(sc.z))), b));
            if (any) all.Encapsulate(b); else { all = b; any = true; }
        }
        var subjects = Subjects(p);
        if (!logged)
        {
            logged = true;
            Plugin.Log.LogInfo($"clip: gun parts {parts.Count} of {gun.Count}: " + string.Join(", ", parts.Select(x => x.r.name)) + "; body: " + string.Join(", ", subjects.Select(x => x.name)));
        }
        handIn = bodyIn = handVerts = bodyVerts = 0; handMax = bodyMax = 0f;
        for (var sd = 0; sd < 2; sd++) { penE[sd] = 0f; handMaxS[sd] = 0f; gapS[sd] = 999f; }
        var rawB = parts.Select(x => x.r.bounds).ToArray();
        float BoxGap(Vector3 w) { var m = float.MaxValue; foreach (var rb in rawB) m = Mathf.Min(m, Mathf.Sqrt(rb.SqrDistance(w)) * 1000f); return m; }
        var worst = new Dictionary<string, (float mm, string part)>();
        lastSubjects.Clear();
        foreach (var sk in subjects)
        {
            var s = SkinOf(sk);
            if (s == null) continue;
            lastSubjects.Add(sk);
            var bones = sk.bones;
            for (var i = 0; i < bones.Length; i++) s.M[i] = bones[i] != null ? bones[i].localToWorldMatrix * s.bind[i] : Matrix4x4.identity;
            for (var i = 0; i < s.rest.Length; i++)
            {
                s.depth[i] = 0f; s.part[i] = -1;
                s.tested[i] = s.hand[i] || (Body && FitSide < 0);
                var w = s.bw[i]; var r0 = s.rest[i];
                var wp = s.M[w.boneIndex0].MultiplyPoint3x4(r0) * w.weight0;
                if (w.weight1 > 0f) wp += s.M[w.boneIndex1].MultiplyPoint3x4(r0) * w.weight1;
                if (w.weight2 > 0f) wp += s.M[w.boneIndex2].MultiplyPoint3x4(r0) * w.weight2;
                if (w.weight3 > 0f) wp += s.M[w.boneIndex3].MultiplyPoint3x4(r0) * w.weight3;
                s.world[i] = wp;
                if (!s.tested[i]) continue;
                if (s.hand[i]) handVerts++; else bodyVerts++;
                if (!any || !all.Contains(wp))
                {
                    if (any && s.side[i] >= 0) { var far = BoxGap(wp); if (far < gapS[s.side[i]]) gapS[s.side[i]] = far; }
                    continue;
                }
                var sdv = s.side[i];
                var gap = Margin * 1000f;
                for (var k = 0; k < parts.Count; k++)
                {
                    if (!parts[k].b.Contains(wp)) continue;
                    var lp = parts[k].inv.MultiplyPoint3x4(wp);
                    var dd = parts[k].g.Depth(lp) * parts[k].scale * 1000f;
                    if (dd > s.depth[i]) { s.depth[i] = dd; s.part[i] = k; }
                    if (sdv >= 0) gap = Mathf.Min(gap, dd > 0f ? 0f : parts[k].g.Gap(lp) * parts[k].scale * 1000f);
                }
                var dep = s.depth[i];
                if (sdv >= 0)
                {
                    if (gap >= Margin * 1000f - 0.01f) gap = Mathf.Max(gap, BoxGap(wp));
                    if (gap < gapS[sdv]) gapS[sdv] = gap;
                    if (dep > Tol) penE[sdv] += (dep - Tol) * (dep - Tol);
                    if (dep > handMaxS[sdv]) handMaxS[sdv] = dep;
                }
                if (dep < Min) continue;
                if (s.hand[i]) { handIn++; if (dep > handMax) handMax = dep; } else { bodyIn++; if (dep > bodyMax) bodyMax = dep; }
                var pn = parts[s.part[i]].r.name;
                if (!worst.TryGetValue(s.label[i], out var wv) || wv.mm < dep) worst[s.label[i]] = (dep, pn);
            }
        }
        if (Enclosed && (Every || tick++ % 3 == 0 || Time.frameCount - lastGunIn > 10)) { lastGunIn = Time.frameCount; GunInHands(parts, gunWorst); }
        if (!Enclosed) { cyan.Clear(); gunIn = 0; gunMax = 0f; gunWorst.Clear(); }
        foreach (var kv in gunWorst) worst[kv.Key] = kv.Value;
        Trig = -1f;
        var trigs = parts.Where(x => x.r.name.ToLowerInvariant().Contains("trigger") && !x.r.name.ToLowerInvariant().Contains("group")).ToList();
        if (trigs.Count > 0)
        {
            var best = float.MaxValue;
            foreach (var sk in lastSubjects)
            {
                var s = skins[sk];
                for (var i = 0; i < s.rest.Length; i++)
                {
                    if (s.label[i] != "R index") continue;
                    foreach (var tp in trigs)
                    {
                        var tb = tp.r.bounds;
                        var box = Mathf.Sqrt(tb.SqrDistance(s.world[i])) * 1000f;
                        var dd = box;
                        if (box < Margin * 1000f) dd = Mathf.Max(0f, -tp.g.Signed(tp.inv.MultiplyPoint3x4(s.world[i]))) * tp.scale * 1000f;
                        if (dd < best) { best = dd; TrigTip = s.world[i]; TrigAt = tb.ClosestPoint(s.world[i]); }
                    }
                }
            }
            if (best < float.MaxValue) Trig = best;
        }
        worstList.Clear();
        foreach (var kv in worst.OrderByDescending(x => x.Value.mm)) worstList.Add((kv.Key, kv.Value.mm, kv.Value.part));
        Worst = string.Join("; ", worstList.Take(8).Select(x => $"{x.what} {x.mm:0.0} mm in {x.part}"));
        DrawMarks();
    }

    public static string PendingDump, DumpResult;
    static string PathOf(Transform t) { var s = t.name; for (var q = t.parent; q != null && s.Length < 400; q = q.parent) s = q.name + "/" + s; return s; }
    public static string Dump(Player p, string path)
    {
        var w = Runtime.Frame(p);
        if (w == null) return "no gun";
        var fr = w.rotation; var fp = w.position; var ifr = Quaternion.Inverse(fr);
        float[] P(Vector3 world) { var q = ifr * (world - fp) * 1000f; return new[] { q.x, q.y, q.z }; }
        float[] PL(Vector3 local) { var q = local * 1000f; return new[] { q.x, q.y, q.z }; }
        float[] Q(Quaternion world) { var q = ifr * world; return new[] { q.x, q.y, q.z, q.w }; }
        float[] X(Xf x) => x == null ? null : new[] { x.p[0], x.p[1], x.p[2], x.r[0], x.r[1], x.r[2] };
        Runtime.live.TryGetValue(p, out var l);
        var limbs = Runtime.LimbsOf(p);
        var hands = new List<object>();
        for (var i = 0; i < 2 && limbs != null && i < limbs.Length; i++)
        {
            var sv = limbs[i].solver;
            var hp = i == 0 ? "L_hand" : "R_hand";
            Xf now = null, star = null;
            l?.now.TryGetValue(hp, out now); l?.star.TryGetValue(hp, out star);
            var bones = new Dictionary<string, float[]>();
            foreach (var bn in new[] { "Palm", "Digit11", "Digit12", "Digit13", "Digit21", "Digit22", "Digit23", "Digit31", "Digit32", "Digit33", "Digit41", "Digit51" })
            {
                var b = PoseEditor.Bone("Base Human" + (i == 0 ? "L" : "R") + bn);
                if (b != null) bones[bn] = P(b.position);
            }
            hands.Add(new
            {
                side = i == 0 ? "L" : "R",
                raw_pos = l != null ? PL(l.rawPos[i]) : null, raw_rot = l != null ? Q(l.rawRot[i]) : null,
                target_pos = P(sv.IKPosition), target_rot = Q(sv.IKRotation),
                hand_pos = P(sv.bone3.transform.position), hand_rot = Q(sv.bone3.transform.rotation),
                elbow = P(sv.bone2.transform.position), shoulder = P(sv.bone1.transform.position),
                offset = X(now), star = X(star), fade = l?.fade[i] ?? 1f, bones,
                bend_goal = l != null ? PL(l.elbowRawG[i]) : null,
                elbow_offset = l != null && l.now.TryGetValue(i == 0 ? "L_elbow" : "R_elbow", out var eo) ? X(eo) : null
            });
        }
        var slots = new List<object>();
        foreach (var t in w.GetComponentsInChildren<Transform>(true))
            if (t.name.StartsWith("mod_") || t.name.ToLowerInvariant().Contains("trigger"))
                slots.Add(new { name = t.name, pos = P(t.position), active = t.gameObject.activeInHierarchy });
        var meshes = new List<(string name, int kind, Vector3[] v, int[] t, int[] lab)>();
        var labels = new List<string>();
        foreach (var r in Gun(p))
        {
            if (Skinned(r, out _)) continue;
            var g = VoxOf(MeshOf(r));
            if (g?.v == null) continue;
            var M = r.transform.localToWorldMatrix;
            var slot = r.transform; while (slot != null && slot != w && !slot.name.StartsWith("mod_")) slot = slot.parent;
            meshes.Add(((slot != null && slot != w ? slot.name + "/" : "") + r.name, 0, g.v.Select(x => M.MultiplyPoint3x4(x)).ToArray(), g.t, null));
        }
        foreach (var sk in lastSubjects)
        {
            var sn = skins[sk];
            var bns = sk.bones;
            var Mx = new Matrix4x4[bns.Length];
            for (var i = 0; i < bns.Length; i++) Mx[i] = bns[i] != null ? bns[i].localToWorldMatrix * sn.bind[i] : Matrix4x4.identity;
            var now = new Vector3[sn.rest.Length];
            for (var i = 0; i < now.Length; i++)
            {
                var bw0 = sn.bw[i]; var r0 = sn.rest[i];
                var wp = Mx[bw0.boneIndex0].MultiplyPoint3x4(r0) * bw0.weight0;
                if (bw0.weight1 > 0f) wp += Mx[bw0.boneIndex1].MultiplyPoint3x4(r0) * bw0.weight1;
                if (bw0.weight2 > 0f) wp += Mx[bw0.boneIndex2].MultiplyPoint3x4(r0) * bw0.weight2;
                if (bw0.weight3 > 0f) wp += Mx[bw0.boneIndex3].MultiplyPoint3x4(r0) * bw0.weight3;
                now[i] = wp;
            }
            var lab = new int[sn.rest.Length];
            for (var i = 0; i < lab.Length; i++)
            {
                var k = labels.IndexOf(sn.label[i]);
                if (k < 0) { labels.Add(sn.label[i]); k = labels.Count - 1; }
                lab[i] = k;
            }
            meshes.Add((sk.name, 1, now, sn.tris, lab));
        }
        var skinBones = new List<object>();
        foreach (var sk in lastSubjects)
            foreach (var b in sk.bones)
                if (b != null && (b.name == "Base HumanLPalm" || b.name == "Base HumanRPalm" || b.name == "Base HumanLForearm1" || b.name == "Base HumanRForearm1"))
                    skinBones.Add(new { mesh = sk.name, name = b.name, pos = P(b.position), id = b.GetInstanceID(), path = PathOf(b) });
        var ikBones = new List<object>();
        for (var i = 0; i < 2 && limbs != null && i < limbs.Length; i++)
            foreach (var b in new[] { limbs[i].solver.bone1.transform, limbs[i].solver.bone2.transform, limbs[i].solver.bone3.transform })
                ikBones.Add(new { name = b.name, pos = P(b.position), id = b.GetInstanceID(), path = PathOf(b) });
        var allPalms = p.GetComponentsInChildren<Transform>(true).Where(b => b.name == "Base HumanLPalm" || b.name == "Base HumanRPalm")
            .Select(b => new { name = b.name, pos = P(b.position), id = b.GetInstanceID(), path = PathOf(b) }).ToList();
        var h1 = Runtime.Update(p)?.layers.FirstOrDefault(x => x.layer == 1);
        var head = J.Write(new
        {
            tpl = Runtime.Tpl(p), state = h1?.state, t = h1?.t ?? 0f, pov = p.PointOfView.ToString(), skinBones, ikBones, allPalms,
            scale = new[] { w.lossyScale.x, w.lossyScale.y, w.lossyScale.z }, hands, slots, labels,
            axes = "weapon bone frame, mm: x right, y back (forward is -y), z up"
        });
        using (var bw = new System.IO.BinaryWriter(System.IO.File.Create(path)))
        {
            bw.Write(System.Text.Encoding.ASCII.GetBytes("XPD1"));
            var hb = System.Text.Encoding.UTF8.GetBytes(head);
            bw.Write(hb.Length); bw.Write(hb);
            bw.Write(meshes.Count);
            foreach (var (name, kind, v, t, lab) in meshes)
            {
                var nb = System.Text.Encoding.UTF8.GetBytes(name);
                bw.Write(nb.Length); bw.Write(nb); bw.Write(kind);
                bw.Write(v.Length);
                foreach (var x in v) { var q = P(x); bw.Write(q[0]); bw.Write(q[1]); bw.Write(q[2]); }
                bw.Write(t.Length); foreach (var x in t) bw.Write(x);
                bw.Write(lab?.Length ?? 0); if (lab != null) foreach (var x in lab) bw.Write(x);
            }
            bw.Write(System.Text.Encoding.ASCII.GetBytes("SKN1"));
            var Fm = Matrix4x4.TRS(fp, fr, Vector3.one).inverse;
            var mi = meshes.Count(x => x.kind == 0);
            bw.Write(lastSubjects.Count);
            foreach (var sk in lastSubjects)
            {
                var sn = skins[sk];
                bw.Write(mi++);
                var bns = sk.bones;
                bw.Write(bns.Length);
                foreach (var b in bns)
                {
                    var nb = System.Text.Encoding.UTF8.GetBytes(b != null ? PathOf(b) : "");
                    bw.Write(nb.Length); bw.Write(nb);
                    var m = b != null ? Fm * b.localToWorldMatrix : Matrix4x4.identity;
                    for (var r = 0; r < 4; r++) for (var c = 0; c < 4; c++) bw.Write(m[r, c]);
                }
                bw.Write(sn.bw.Length);
                foreach (var x in sn.bw)
                {
                    bw.Write(x.boneIndex0); bw.Write(x.boneIndex1); bw.Write(x.boneIndex2); bw.Write(x.boneIndex3);
                    bw.Write(x.weight0); bw.Write(x.weight1); bw.Write(x.weight2); bw.Write(x.weight3);
                }
            }
        }
        return $"{meshes.Count} meshes ({meshes.Count(x => x.kind == 0)} gun parts)";
    }

    static System.IO.BinaryWriter recOut, recW; static System.IO.MemoryStream recMs;
    static float recEnd; static Vector3 recO; static Player recP;
    public static int RecFrames; public static string RecNote;
    public static bool Recording => recOut != null;
    static readonly HashSet<int> recParts = new HashSet<int>(), recBad = new HashSet<int>(), recSkins = new HashSet<int>(), recMarkIds = new HashSet<int>();
    static readonly Dictionary<Mesh, (Vector3[] v, int[] t)> recGeo = new Dictionary<Mesh, (Vector3[], int[])>(ById<Mesh>.Cmp);
    static readonly List<Transform> recMarks = new List<Transform>();
    static Transform[][] recChains = new Transform[0][];

    static (Vector3[] v, int[] t) GeoOf(Mesh m)
    {
        if (m == null) return (null, null);
        if (recGeo.TryGetValue(m, out var g)) return g;
        if (vox.TryGetValue(m, out var vx) && vx?.v != null) g = (vx.v, vx.t);
        else if (!Geometry(m, out g.v, out g.t) || g.v == null || g.v.Length == 0) g = (null, null);
        recGeo[m] = g;
        return g;
    }
    static void WS(string s) { var x = System.Text.Encoding.UTF8.GetBytes(s ?? ""); recW.Write(x.Length); recW.Write(x); }
    static void WM(Matrix4x4 m)
    {
        recW.Write(m.m00); recW.Write(m.m01); recW.Write(m.m02); recW.Write(m.m03 - recO.x);
        recW.Write(m.m10); recW.Write(m.m11); recW.Write(m.m12); recW.Write(m.m13 - recO.y);
        recW.Write(m.m20); recW.Write(m.m21); recW.Write(m.m22); recW.Write(m.m23 - recO.z);
    }
    static void WM(Transform t) { if (t != null) WM(t.localToWorldMatrix); else for (var i = 0; i < 12; i++) recW.Write(0f); }
    static void WV(Vector3 v) { recW.Write(v.x); recW.Write(v.y); recW.Write(v.z); }
    static void WQ(Quaternion q) { recW.Write(q.x); recW.Write(q.y); recW.Write(q.z); recW.Write(q.w); }
    static void Chunk(string tag)
    {
        recW.Flush();
        recOut.Write(System.Text.Encoding.ASCII.GetBytes(tag));
        recOut.Write((int)recMs.Length);
        recOut.Write(recMs.GetBuffer(), 0, (int)recMs.Length);
        recMs.SetLength(0);
    }
    static Transform[] ChainOf(Transform t) { var l = new List<Transform>(); for (var q = t; q != null && l.Count < 64; q = q.parent) l.Add(q); return l.ToArray(); }

    public static string RecStart(Player p, string path, float seconds)
    {
        RecStop();
        var w = Runtime.Frame(p);
        if (w == null) return "no gun";
        recP = p; recO = p.Transform.position; recEnd = Time.time + seconds; RecFrames = 0; RecNote = null;
        recParts.Clear(); recBad.Clear(); recSkins.Clear(); recMarks.Clear(); recMarkIds.Clear();
        recMs = new System.IO.MemoryStream(1 << 20); recW = new System.IO.BinaryWriter(recMs);
        recOut = new System.IO.BinaryWriter(new System.IO.FileStream(path, System.IO.FileMode.Create, System.IO.FileAccess.Write, System.IO.FileShare.Read, 1 << 20));
        recOut.Write(System.Text.Encoding.ASCII.GetBytes("XPR1"));
        var fc = Runtime.Firearm(p);
        WS(J.Write(new
        {
            tpl = Runtime.Tpl(p), gun = Runtime.GunName(p), pov = p.PointOfView.ToString(),
            fixes = !Runtime.Off, inert = !Runtime.NoInert, rate = Time.captureFramerate, timeScale = Time.timeScale, weapon = PathOf(w),
            origin = new[] { recO.x, recO.y, recO.z }, yaw = p.Rotation.x, pitch = p.Rotation.y,
            axes = "world metres minus origin; the weapon bone's own axes are x right, y back, z up"
        }));
        Chunk("HEAD");
        var chains = new List<Transform[]> { ChainOf(w) };
        var limbs = Runtime.LimbsOf(p);
        for (var i = 0; i < 2; i++) chains.Add(limbs != null && i < limbs.Length && limbs[i]?.solver.bone3 != null ? ChainOf(limbs[i].solver.bone3.transform) : new Transform[0]);
        var subs = Subjects(p);
        foreach (var sk in subs) { var palm = sk.bones.FirstOrDefault(b => b != null && b.name == "Base HumanRPalm"); chains.Add(palm != null ? ChainOf(palm) : new Transform[0]); }
        recChains = chains.ToArray();
        recW.Write(recChains.Length);
        foreach (var c in recChains) { recW.Write(c.Length); foreach (var t in c) { recW.Write(t.GetInstanceID()); WS(t.name); } }
        Chunk("CHAN");
        foreach (var r in Gun(p)) if (!Skinned(r, out _)) GeoOf(MeshOf(r));
        foreach (var sk in subs) SkinOf(sk);
        return null;
    }

    public static void RecStop()
    {
        try { recOut?.Flush(); recOut?.Close(); } catch (Exception e) { RecNote = "close: " + e.Message; }
        recOut = null; recW = null; recMs = null; recP = null;
    }

    public static void RecFrame(Player p)
    {
        if (recOut == null || p != recP) return;
        try
        {
            if (Time.time >= recEnd) { RecStop(); return; }
            var w = Runtime.Frame(p);
            var root = p.PlayerBones?.Weapon_Root_Anim;
            if (w == null || root == null) { RecNote = "the gun went away"; RecStop(); return; }
            var gun = Gun(p);
            var fresh = RecFrames == 0;
            var parts = new List<Renderer>();
            foreach (var r in gun)
            {
                if (Skinned(r, out _)) continue;
                var id = r.GetInstanceID();
                if (recBad.Contains(id)) continue;
                if (recParts.Contains(id)) { parts.Add(r); continue; }
                var m = MeshOf(r);
                var geo = GeoOf(m);
                if (geo.v == null) { recBad.Add(id); continue; }
                recParts.Add(id); parts.Add(r); fresh = true;
                var slot = r.transform; while (slot != null && slot != w && !slot.name.StartsWith("mod_")) slot = slot.parent;
                recW.Write(id); WS((slot != null && slot != w ? slot.name + "/" : "") + r.name); WS(PathOf(r.transform)); WS(m.name);
                recW.Write(geo.v.Length); foreach (var x in geo.v) WV(x);
                recW.Write(geo.t.Length); foreach (var x in geo.t) recW.Write(x);
                Chunk("PART");
            }
            var subs = new List<(SkinnedMeshRenderer sk, Skin s)>();
            foreach (var sk in Subjects(p))
            {
                var s = SkinOf(sk);
                if (s == null) continue;
                subs.Add((sk, s));
                if (!recSkins.Add(sk.GetInstanceID())) continue;
                var bns = sk.bones;
                recW.Write(sk.GetInstanceID()); WS(sk.name); WS(s.mesh.name);
                recW.Write(bns.Length);
                for (var i = 0; i < bns.Length; i++)
                {
                    WS(bns[i] != null ? PathOf(bns[i]) : "");
                    var bm = s.bind[i];
                    for (var r = 0; r < 4; r++) for (var c = 0; c < 4; c++) recW.Write(bm[r, c]);
                }
                recW.Write(s.rest.Length); foreach (var x in s.rest) WV(x);
                foreach (var x in s.bw)
                {
                    recW.Write(x.boneIndex0); recW.Write(x.boneIndex1); recW.Write(x.boneIndex2); recW.Write(x.boneIndex3);
                    recW.Write(x.weight0); recW.Write(x.weight1); recW.Write(x.weight2); recW.Write(x.weight3);
                }
                recW.Write(s.tris.Length); foreach (var x in s.tris) recW.Write(x);
                var labels = new List<string>();
                var lab = new int[s.rest.Length];
                for (var i = 0; i < lab.Length; i++)
                {
                    var k = labels.IndexOf(s.label[i]);
                    if (k < 0) { labels.Add(s.label[i]); k = labels.Count - 1; }
                    lab[i] = k;
                }
                recW.Write(labels.Count); foreach (var x in labels) WS(x);
                foreach (var x in lab) recW.Write(x);
                Chunk("SKIN");
            }
            if (fresh)
            {
                var add = new List<Transform>();
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                {
                    var n = t.name;
                    if (!(n.Contains("marker") || n.StartsWith("Bend_Goal") || n.StartsWith("mod_") || n == "weapon")) continue;
                    if (recMarkIds.Add(t.GetInstanceID())) add.Add(t);
                }
                if (add.Count > 0)
                {
                    recW.Write(add.Count);
                    foreach (var t in add) { recW.Write(t.GetInstanceID()); WS(t.name); WS(PathOf(t)); }
                    Chunk("MARK");
                    recMarks.AddRange(add);
                }
            }
            recW.Write(Time.time); recW.Write(Time.unscaledTime); recW.Write(Time.deltaTime); recW.Write(Time.frameCount);
            WM(w); WM(root);
            var cam = Camera.main;
            recW.Write(cam != null);
            if (cam != null) { WM(cam.transform); recW.Write(cam.fieldOfView); recW.Write(cam.aspect); }
            var a = p.HandsAnimator?.Animator;
            var lays = new List<(int i, string st, float nt, float wt, bool loop, string nx, float nxt, float tau)>();
            if (a != null)
                for (var i = 0; i < a.layerCount; i++)
                {
                    var wt = i == 0 ? 1f : a.GetLayerWeight(i);
                    if (wt < 0.001f) continue;
                    var info = a.GetCurrentAnimatorStateInfo(i);
                    string nx = null; float nxt = 0f, tau = 0f;
                    bool tr = false; try { tr = a.IsInTransition(i); } catch { }
                    if (tr)
                    {
                        var ni = a.GetNextAnimatorStateInfo(i);
                        nx = Runtime.StateNameOf(a, ni); nxt = ni.normalizedTime;
                        try { tau = Mathf.Clamp01(a.GetTransitionNormalizedTime(i)); } catch { }
                    }
                    lays.Add((i, Runtime.StateName(a, i), info.normalizedTime, wt, info.loop, nx, nxt, tau));
                }
            recW.Write(lays.Count);
            foreach (var x in lays) { recW.Write(x.i); WS(x.st); recW.Write(x.nt); recW.Write(x.wt); recW.Write(x.loop); WS(x.nx); recW.Write(x.nxt); recW.Write(x.tau); }
            var limbs = Runtime.LimbsOf(p);
            Runtime.live.TryGetValue(p, out var l);
            for (var i = 0; i < 2; i++)
            {
                var has = limbs != null && i < limbs.Length && limbs[i] != null && limbs[i].solver.bone3 != null;
                recW.Write(has);
                if (!has) continue;
                var sv = limbs[i].solver;
                WV(sv.IKPosition - recO); WQ(sv.IKRotation); recW.Write(sv.IKPositionWeight); recW.Write(sv.IKRotationWeight);
                WM(sv.bone1.transform); WM(sv.bone2.transform); WM(sv.bone3.transform);
                recW.Write(l != null);
                if (l != null) { WV(l.rawPos[i]); WQ(l.rawRot[i]); recW.Write(l.fade[i]); WV(l.target[i] - recO); }
            }
            recW.Write(recChains.Length);
            foreach (var c in recChains)
            {
                recW.Write(c.Length);
                foreach (var t in c) { WV(t != null ? t.localScale : Vector3.zero); WM(t); }
            }
            recW.Write(recMarks.Count);
            foreach (var t in recMarks) { recW.Write(t != null ? t.GetInstanceID() : 0); recW.Write(t != null && t.gameObject.activeInHierarchy); WM(t); }
            recW.Write(parts.Count);
            foreach (var r in parts) { recW.Write(r.GetInstanceID()); WM(r.transform); }
            recW.Write(subs.Count);
            foreach (var (sk, s) in subs)
            {
                var bns = sk.bones;
                recW.Write(sk.GetInstanceID()); recW.Write(bns.Length);
                foreach (var b in bns) WM(b);
            }
            Chunk("FRAM");
            RecFrames++;
        }
        catch (Exception e) { RecNote = e.ToString(); Plugin.Log.LogError("poser rec: " + e); RecStop(); }
    }

    static readonly List<Vector3> cyan = new List<Vector3>();
    static readonly List<float> cyanA = new List<float>();
    static readonly Dictionary<string, (float mm, string part)> gunWorst = new Dictionary<string, (float, string)>();
    static int tick, lastGunIn;
    static readonly Vox[] handVox = new Vox[2];
    static readonly Dictionary<Vox, (Vector3[] wv, float[] dv)> ptBuf = new Dictionary<Vox, (Vector3[], float[])>();

    static void GunInHands(List<(Renderer r, Vox g, Matrix4x4 inv, float scale, Bounds b)> parts, Dictionary<string, (float mm, string part)> worst)
    {
        cyan.Clear(); cyanA.Clear(); worst.Clear(); gunIn = 0; gunMax = 0f; gunMaxS[0] = gunMaxS[1] = 0f;
        if (FitSide < 0) gunE[0] = gunE[1] = 0f; else gunE[FitSide] = 0f;
        foreach (var sk in lastSubjects)
        {
            var s = skins[sk];
            for (var side = 0; side < 2; side++)
            {
                var ht = s.handTris[side];
                if (ht == null || ht.Length < 90 || (FitSide >= 0 && side != FitSide)) continue;
                var hb = new Bounds(s.world[ht[0]], Vector3.zero);
                foreach (var i in ht) hb.Encapsulate(s.world[i]);
                hb.Expand(0.006f);
                var hv = Build(s.world, ht, hb, FitSide >= 0 ? 0.0018f : 0.0015f, false, handVox[side] ?? (handVox[side] = new Vox()));
                foreach (var pt in parts)
                {
                    if (!pt.b.Intersects(hb) || pt.g.v == null) continue;
                    var g = pt.g; var M = pt.r.transform.localToWorldMatrix;
                    var n = g.v.Length;
                    if (!ptBuf.TryGetValue(g, out var pb) || pb.wv.Length < n) ptBuf[g] = pb = (new Vector3[n], new float[n]);
                    var wv = pb.wv; var dv = pb.dv;
                    for (var i = 0; i < n; i++) { var w = M.MultiplyPoint3x4(g.v[i]); wv[i] = w; dv[i] = hb.Contains(w) ? hv.Depth(w) * 1000f : 0f; }
                    for (var i = 0; i + 2 < g.t.Length; i += 3)
                    {
                        int a = g.t[i], b = g.t[i + 1], c = g.t[i + 2];
                        var cen = (wv[a] + wv[b] + wv[c]) / 3f;
                        var dc = hb.Contains(cen) ? hv.Depth(cen) * 1000f : 0f;
                        var dm = Mathf.Max(dc, Mathf.Max(dv[a], Mathf.Max(dv[b], dv[c])));
                        if (dm > Tol) gunE[side] += Vector3.Cross(wv[b] - wv[a], wv[c] - wv[a]).magnitude * 5000f * (dm - Tol) * (dm - Tol);
                        if (dm < Min) continue;
                        gunIn++; if (dm > gunMax) gunMax = dm; if (dm > gunMaxS[side]) gunMaxS[side] = dm;
                        var key = (side == 0 ? "L" : "R") + " hand around";
                        if (!worst.TryGetValue(key, out var wv0) || wv0.mm < dm) worst[key] = (dm, pt.r.name);
                        cyan.Add(wv[a]); cyan.Add(wv[b]); cyan.Add(wv[c]);
                        cyanA.Add(Mathf.Lerp(0.55f, 1f, Mathf.Clamp01((dm - Min) / 6f)));
                    }
                }
            }
        }
    }

    static void DrawMarks()
    {
        if (mat == null)
        {
            var sh = Shader.Find("Hidden/Internal-Colored");
            if (sh == null) return;
            mat = new Material(sh) { hideFlags = HideFlags.HideAndDontSave };
            mat.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.Always);
            mat.SetInt("_ZWrite", 0);
            mat.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
            mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        }
        mat.SetPass(0);
        GL.PushMatrix();
        GL.Begin(GL.TRIANGLES);
        foreach (var sk in lastSubjects)
        {
            var s = skins[sk];
            var t = s.tris;
            for (var i = 0; i + 2 < t.Length; i += 3)
            {
                int a = t[i], b = t[i + 1], cc = t[i + 2];
                if (s.depth[a] < Min && s.depth[b] < Min && s.depth[cc] < Min) continue;
                Mark(s, a); Mark(s, b); Mark(s, cc);
            }
        }
        for (var i = 0; i + 2 < cyan.Count; i += 3)
        {
            GL.Color(new Color(0f, 1f, 1f, cyanA[i / 3]));
            GL.Vertex(cyan[i]); GL.Vertex(cyan[i + 1]); GL.Vertex(cyan[i + 2]);
        }
        GL.End();
        if (Debug)
        {
            GL.Begin(GL.LINES);
            foreach (var sk in lastSubjects)
            {
                var s = skins[sk];
                for (var i = 0; i < s.rest.Length; i += 2)
                {
                    if (!s.tested[i]) continue;
                    GL.Color(s.depth[i] >= Min ? Color.magenta : s.hand[i] ? new Color(0f, 1f, 1f, 0.8f) : new Color(1f, 1f, 1f, 0.35f));
                    var q = s.world[i];
                    GL.Vertex(q - Vector3.up * 0.0015f); GL.Vertex(q + Vector3.up * 0.0015f);
                }
            }
            GL.End();
        }
        GL.PopMatrix();
    }

    static void Mark(Skin s, int i)
    {
        var dep = s.depth[i];
        var col = s.hand[i] ? new Color(1f, 0f, 1f) : new Color(1f, 0.9f, 0f);
        col.a = dep < Min ? 0.25f : Mathf.Lerp(0.6f, 1f, Mathf.Clamp01((dep - Min) / 6f));
        GL.Color(col);
        GL.Vertex(s.world[i]);
    }
}

}
