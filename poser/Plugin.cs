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
            // each on its own: one the game has changed under us leaves the others running
            foreach (var patch in new ModulePatch[]
            {
                new ShiftPatch(),
                new ElbowPatch(),
                new IkPatch(),
                new LatePatch()
            }

            )
                try
                {
                    patch.Enable();
                }
                catch (Exception error)
                {
                    Log.LogError($"patch {patch.GetType().Name} is off: {error.Message}");
                }

            AddComponent<PoserBehaviour>();
            Log.LogInfo($"poses: {Poses.All.Count} guns");
        }
    }

    public class PoserBehaviour : MonoBehaviour
    {
        public PoserBehaviour(IntPtr pointer) : base(pointer)
        {
        }

        static InputPatch editorInput;
        static bool editorEnabled, guiRegistered;
        PoserEditorGui gui;

        static void EditorInput(bool enable)
        {
            if (enable == editorEnabled)
                return;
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
            catch (Exception error)
            {
                Once.Log("editor input", error);
            }
        }

        void Update()
        {
            bool editor = Plugin.EditorOn.Value;
            EditorInput(editor);
            if (editor && editorInput != null && Plugin.EditorKey.Value.IsDown())
                PoseEditor.Toggle();
            if (!editor && PoseEditor.Open)
                PoseEditor.Toggle();
            if (PoseEditor.Open)
                PoseEditor.Tick();
            if (PoseEditor.Open && gui == null)
            {
                try
                {
                    gui = gameObject.AddComponent<PoserEditorGui>();
                }
                catch (Exception error)
                {
                    PoseEditor.Toggle();
                    Once.Log("editor UI", error);
                }
            }
            else if (!PoseEditor.Open && gui != null)
            {
                gui.enabled = false;
                UnityEngine.Object.Destroy(gui);
                gui = null;
            }

            Fitter.Tick();
            if (Time.frameCount % 1800 == 0)
                Runtime.Prune();
        }

        void OnDestroy() => EditorInput(false);
    }

    public sealed class PoserEditorGui : MonoBehaviour
    {
        public PoserEditorGui(IntPtr pointer) : base(pointer)
        {
        }

        void OnGUI() => PoseEditor.Draw();
    }

    // game objects as dictionary keys: the same il2cpp object, whichever wrapper it comes in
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
            IncludeFields = true,
            WriteIndented = indent,
            AllowTrailingCommas = true,
            ReadCommentHandling = System.Text.Json.JsonCommentHandling.Skip,
            NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };
        public static T Read<T>(string s) => System.Text.Json.JsonSerializer.Deserialize<T>(s, flat);
        public static string Write(object o, bool indent = false)
            => System.Text.Json.JsonSerializer.Serialize(o, o.GetType(), indent ? pretty : flat);
    }

    // ------------------------------------------------------------------------------------------------ data
    public class Xf
    {
        public float[] p = new float[3]; // mm, the weapon's frame
        public float[] r = new float[3]; // degrees, the weapon's frame
        public Xf Clone() => new Xf
        {
            p = (float[])p.Clone(),
            r = (float[])r.Clone()
        };
        [JsonIgnore]
        public bool IsZero => p.All(v => v == 0f) && r.All(v => v == 0f);

        public static Xf Lerp(Xf a, Xf b, float t)
        {
            var x = new Xf();
            for (var i = 0; i < 3; i++)
            {
                x.p[i] = Mathf.Lerp(a.p[i], b.p[i], t);
                x.r[i] = Mathf.Lerp(a.r[i], b.r[i], t);
            }

            return x;
        }

        public void Add(Xf o, float w)
        {
            for (var i = 0; i < 3; i++)
            {
                p[i] += o.p[i] * w;
                r[i] += o.r[i] * w;
            }
        }

        [JsonIgnore]
        public Vector3 P => new Vector3(p[0], p[1], p[2]) * 0.001f;

        [JsonIgnore]
        public Quaternion R => Quaternion.Euler(r[0], r[1], r[2]);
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
        // states that hold both hands where they were in the last frame outside them, in the gun's frame (null: FIRE). The
        // game snaps to a fixed fire pose for ~10 frames on each shot and back to idle for one frame between shots; locked,
        // the hands stay on the gun through a burst while the fingers still animate.
        [JsonPropertyName("lock")]
        public List<string> lockStates;
        public static readonly List<string> DefaultLocks = new List<string>
        {
            "1:FIRE"
        };
        // parts whose whole-gun offset fades out when the animation takes that hand away from its idle hold (a re-grip such
        // as the FGC-9's left hand on the mag well must not twist the hand on its way to a magazine pouch); null: none
        [JsonPropertyName("fade")]
        public List<string> fadeParts;
        // an entry with no offsets that stays in the file: the gun gets the jump smoothing (Inert) and nothing else
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool keep;
        // the entry's id is a part, not a weapon: it holds for any weapon with that part in one of its own slots (the
        // Nylaug is a receiver on the game's AUG; the AUG without it keeps the game's hands)
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool part;
        // an entry with the id "<weapon>:<part>" holds for that weapon while it carries that part (a drum the trigger arm must
        // go round), before the weapon's own entry; it eases in and out. view: a node of the part's prefab that no other part
        // for that slot has, to see it on the gun before the inventory says so. rest: a hand's own idle target (mm, as p),
        // for the fade before IDLE has been seen
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string view;
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public Dictionary<string, float[]> rest;
        // elbows whose whole-gun offset stays on while their hand's fades (a large one that fades swings the arm in a few frames)
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<string> stay;
        // a state's keys for one variant of it: "1:RELOAD CHARGE END#2" (the animator's WeaponLevel), before the plain name
        int leveled;
        public List<Key> KeysOf(int layer, string state, int level)
        {
            if (leveled == 0)
                leveled = states.Keys.Any(k => k.Contains('#')) ? 1 : 2;
            if (leveled == 1 && states.TryGetValue(layer + ":" + state + "#" + level, out var keysV))
                return keysV;
            return states.TryGetValue(layer + ":" + state, out var keys) ? keys : null;
        }
    }

    public static class Poses
    {
        public static readonly string[] FingerParts = (
            from sd in new[]
            {
                "L",
                "R"
            }

            from f in new[]
            {
                1,
                2,
                3,
                4,
                5
            }

            from j in new[]
            {
                1,
                2,
                3
            }

            select $"{sd}_d{f}{j}").ToArray();
        public static readonly string[] Parts = new[]
        {
            "L_hand",
            "R_hand",
            "L_grip",
            "R_grip",
            "L_elbow",
            "R_elbow",
            "gun_3p",
            "gun_1p",
            "L_weight",
            "R_weight",
            "L_away",
            "R_away",
            "L_open",
            "R_open"
        }.Concat(FingerParts).ToArray();
        public static Dictionary<string, GunPose> All = new Dictionary<string, GunPose>();
        static string FilePath => System.IO.Path.Combine(Plugin.Dir, "poses.json");

        // colour variants -> the weapon they are made from (generated at build from the mod's *_ids.json)
        public static readonly Dictionary<string, string> BaseOf = new Dictionary<string, string>
        {
        };

        // the id of the entry a weapon uses: its own, else its base weapon's, else that of a part it carries; its own id when
        // it has none (the editor then starts a new entry there)
        public static string KeyFor(Weapon w)
        {
            var tpl = w.TemplateId.ToString();
            if (All.ContainsKey(tpl))
                return tpl;
            if (BaseOf.TryGetValue(tpl, out var text))
                return text;
            if (!All.Values.Any(g => g.part))
                return tpl;
            var slots = w.Slots;
            if (slots == null)
                return tpl;
            for (var i = 0; i < slots.Length; i++)
            {
                var item = slots[i]?.ContainedItem;
                if (item == null)
                    continue;
                var id = item.TemplateId.ToString();
                if (All.TryGetValue(id, out var gunPose) && gunPose.part)
                    return id;
            }

            return tpl;
        }

        // the entry "<weapon>:<part>" of a part this weapon carries (any: whether it has such entries at all)
        public static string PairFor(Weapon w, out string any)
        {
            any = null;
            var tpl = w.TemplateId.ToString();
            BaseOf.TryGetValue(tpl, out var text);
            foreach (var k in All.Keys)
            {
                var c = k.IndexOf(':');
                if (c < 0
                    || (string.CompareOrdinal(k, 0, tpl, 0, c) != 0
                        && (text == null || string.CompareOrdinal(k, 0, text, 0, c) != 0)))
                    continue;
                any = k;
                var slots = w.Slots;
                if (slots == null)
                    continue;
                for (var i = 0; i < slots.Length; i++)
                {
                    var item = slots[i]?.ContainedItem;
                    if (item != null && string.CompareOrdinal(k, c + 1, item.TemplateId.ToString(), 0, 24) == 0)
                        return k;
                }
            }

            return null;
        }

        public static void Load()
        {
            try
            {
                All = System.IO.File.Exists(FilePath)
                    ? J.Read<Dictionary<string, GunPose>>(System.IO.File.ReadAllText(FilePath))
                        ?? new Dictionary<string, GunPose>()
                    : new Dictionary<string, GunPose>();
            }
            catch (Exception error)
            {
                Plugin.Log.LogError("poses.json unreadable, no fixes applied: " + error.Message);
                All = new Dictionary<string, GunPose>();
            }
        }

        public static void Save()
        {
            // drop empty parts, keys and states so the file stays a list of real fixes
            foreach (var gunPose in All.Values)
            {
                foreach (var keys in gunPose.states.Values)
                {
                    // a zero in a keyed state is a real key (where a ramp starts or ends); alone it is nothing
                    if (keys.Count == 1)
                        foreach (var k in keys)
                            foreach (var name in k.parts
                                .Where(kv => kv.Value.IsZero && !kv.Key.EndsWith("weight"))
                                .Select(kv => kv.Key)
                                .ToList())
                                k.parts.Remove(name);
                    keys.RemoveAll(k => k.parts.Count == 0);
                }

                foreach (var text in gunPose.states.Where(kv => kv.Value.Count == 0).Select(kv => kv.Key).ToList())
                    gunPose.states.Remove(text);
            }

            foreach (var textT in All.Where(kv => kv.Value.states.Count == 0 && !kv.Value.keep).Select(kv => kv.Key).ToList())
                All.Remove(textT);
            var tmp = FilePath + ".tmp";
            System.IO.File.WriteAllText(tmp, J.Write(All, true));
            if (System.IO.File.Exists(FilePath))
                System.IO.File.Delete(FilePath);
            System.IO.File.Move(tmp, FilePath);
        }

        // one state's offset for a part at normalized time t (keys sorted by t; held before the first and after the last)
        public static Xf Eval(List<Key> keys, string part, float t)
        {
            Key key = null, keyB = null;
            foreach (var k in keys)
            {
                if (!k.parts.ContainsKey(part))
                    continue;
                if (k.t <= t)
                    key = k;
                else
                {
                    keyB = k;
                    break;
                }
            }

            if (key == null && keyB == null)
                return null;
            if (key == null)
                return keyB.parts[part];
            if (keyB == null)
                return key.parts[part];
            return Xf.Lerp(key.parts[part], keyB.parts[part], Mathf.InverseLerp(key.t, keyB.t, t));
        }
    }

    // ------------------------------------------------------------------------------------------------ runtime
    // Jump smoothing. A jump in a pose track (a state change with no blend, a clip whose first frame is not the pose before
    // it) is not shown: on the frame it happens the shown pose carries on from the frames before, and its difference from
    // the new raw pose decays to nothing (critically damped, half gone in Half seconds, never growing past the jump).
    // Motion that is merely fast passes untouched: on a state change a step counts as a jump when it leaves the step the
    // frames before predict by PLo / RLo and SpeedK of that step; inside a state only by PHi / RHi and BigK times the last
    // four steps. Tuned offline on recordings (sim.py beside the recording tools); keep the two in step.
    public class Inert
    {
        public const float Half = 0.05f,
            PLo = 0.005f,
            RLo = 4f,
            SpeedK = 0.35f,
            PHi = 0.030f,
            RHi = 25f,
            BigK = 2.5f,
            VMax = 2.5f,
            WMax = 720f;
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
        public bool Active => x.sqrMagnitude > 1e-10f || r.sqrMagnitude > 1e-4f; // more than 0.01 mm or 0.01 degrees left

        // a turn as a vector: its axis times its angle in degrees (-180..180)
        public static Vector3 Log(Quaternion q)
        {
            if (q.w < 0f)
                q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
            var sn = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z);
            if (sn < 1e-7f)
                return Vector3.zero;
            return new Vector3(q.x, q.y, q.z) * (2f * Mathf.Atan2(sn, q.w) * Mathf.Rad2Deg / sn);
        }

        public static Quaternion Exp(Vector3 v)
        {
            var a = v.magnitude;
            return a < 1e-5f ? Quaternion.identity : Quaternion.AngleAxis(a, v / a);
        }

        // v without its share along x that would grow the offset x
        static Vector3 NoAway(Vector3 v, Vector3 x)
        {
            var n = x.magnitude;
            if (n < 1e-9f)
                return Vector3.zero;
            var u = x / n;
            var k = Vector3.Dot(v, u);
            return k > 0f ? v - u * k : v;
        }

        static float Max4(float[] a) => Mathf.Max(Mathf.Max(a[0], a[1]), Mathf.Max(a[2], a[3]));

        // true when this frame's raw pose is a jump. sc: the hands state changed on this frame or the one before
        public bool Detect(Vector3 p, Quaternion R, float dt, bool sc, float scale = 1f)
        {
            if (!has)
                return false;
            d = p - rp;
            dr = Log(R * Quaternion.Inverse(rR));
            nd = d.magnitude;
            ndr = dr.magnitude;
            // the frame after a jump: nothing to predict from. Only a return to where the raw pose was before it counts
            if (after)
                return ((p - bp).magnitude < 0.3f * jd && jd > 0.004f)
                    || (Log(R * Quaternion.Inverse(bR)).magnitude < 0.3f * ja && ja > 4f);
            Vector3 pp = rv * dt, pr = rw * dt;
            float e = (d - pp).magnitude, er = (dr - pr).magnitude;
            if (sc)
                return e > Mathf.Max(PLo * scale, SpeedK * pp.magnitude) || er > Mathf.Max(RLo * scale, SpeedK * pr.magnitude);
            return e > Mathf.Max(PHi, BigK * Max4(hs)) || er > Mathf.Max(RHi, BigK * Max4(hr));
        }

        // the pose to show (outP, outR), after Detect on the same frame. jump: Detect's answer, or a neighbour's (the
        // fingers of a hand go together)
        public void Apply(Vector3 p, Quaternion R, float dt, bool jump)
        {
            if (!has)
            {
                has = true;
                rp = op = p;
                rR = oR = R;
                rv = rw = ov = ow = x = xv = r = rvv = d = dr = Vector3.zero;
                nd = ndr = 0f;
                pend = after = false;
                for (var i = 0; i < 4; i++)
                    hs[i] = hr[i] = 0f;
                outP = p;
                outR = R;
                return;
            }

            Vector3 np;
            Quaternion nR;
            if (jump)
            {
                bp = rp;
                bR = rR;
                jd = nd;
                ja = ndr;
                np = op + ov * dt;
                nR = Exp(ow * dt) * oR; // the shown pose carries on as it was going
                x = np - p;
                r = Log(nR * Quaternion.Inverse(R));
                xv = rvv = Vector3.zero;
                pend = after = true;
            }
            else
            {
                if (pend)
                {
                    xv = NoAway(ov - d / dt, x);
                    rvv = NoAway(ow - dr / dt, r);
                    pend = false;
                }

                after = false;
                hs[hi] = nd;
                hr[hi] = ndr;
                hi = (hi + 1) & 3;
                var e = Mathf.Exp(-Y * dt);
                var j = xv + x * Y;
                var x2 = e * (x + j * dt);
                xv = e * (xv - j * (Y * dt));
                x = x2;
                j = rvv + r * Y;
                var r2 = e * (r + j * dt);
                rvv = e * (rvv - j * (Y * dt));
                r = r2;
                np = p + x;
                nR = Exp(r) * R;
                ov = Vector3.ClampMagnitude((np - op) / dt, VMax);
                ow = Vector3.ClampMagnitude(Log(nR * Quaternion.Inverse(oR)) / dt, WMax);
            }

            rv = d / dt;
            rw = dr / dt;
            rp = p;
            rR = R;
            op = np;
            oR = nR;
            outP = np;
            outR = nR;
        }

        // a frame with no time in it (paused): the offset as it stands
        public void Hold(Vector3 p, Quaternion R)
        {
            outP = p + x;
            outR = Exp(r) * R;
        }
    }

    public class Live
    {
        public readonly Inert[] inert =
        {
            new Inert(),
            new Inert()
        }; // each hand's final target (gun frame)
        public List<(Transform b, Inert n)>[] inertF; // per side: the finger joints (local turn)
        public string hState;
        public float hT; // the Hands layer's state and time on the last frame
        public bool chNow, chPrev; // it changed (or restarted) on this frame / the one before
        public int inertFrame = -1, inertFFrame = -1;
        public readonly Vector3[] rawPos = new Vector3[2]; // this frame's raw target (gun frame, metres), before any offset
        public readonly Dictionary<string, Xf> star = new Dictionary<string, Xf>(); // this frame's whole-gun ("*") part of each offset
        public readonly Vector3[] rawRef = new Vector3[2]; // each hand's raw target in IDLE (gun frame): where the hold is
        public readonly bool[] hasRawRef = new bool[2];
        public readonly float[] fadeF =
        {
            1f,
            1f
        }; // the fingers' copy of fade, rate limited (full swing in 0.12 s)
        public int fadeFFrame = -1;
        public string openAxTpl;
        public bool idleNow; // the hands layer sits in IDLE with no transition
        public readonly Dictionary<Transform, Vector3> openAx = new Dictionary<Transform, Vector3>(ById<Transform>.Cmp); // per joint 2: bend axis in its own frame, learned at the hold
        public readonly float[] fade =
        {
            1f,
            1f
        }; // whole-gun offset share: 1 at the hold, 0 once the animation takes the hand 120 mm away
        public readonly Vector3[] lockPos = new Vector3[2];
        public readonly Quaternion[] lockRot =
        {
            Quaternion.identity,
            Quaternion.identity
        };
        public readonly bool[] hasLock = new bool[2];
        public float lockW; // this frame: 0 free, 1 locked, between while the animator blends into or out of a locked state
        public readonly List<(int layer, string state, float t, float tau)> next = new List<(int, string, float, float)>(); // layers in a transition: the state blended toward and how far
        public string tpl;
        public readonly Dictionary<string, Xf> now = new Dictionary<string, Xf>();
        public readonly Dictionary<string, Xf> eased = new Dictionary<string, Xf>();
        public readonly List<(int layer, string state, float t, float w)> layers = new List<(int, string, float, float)>();
        public Vector3[] elbowRaw = new Vector3[2], elbowSet = new Vector3[2]; // local places: the game's, and ours until LateUpdate
        public readonly bool[] elbowOurs = new bool[2];
        public Vector3[] elbowRawG = new Vector3[2]; // the game's bend goals in the gun frame (metres), before any offset
        public Vector3[] target = new Vector3[2];
        public Quaternion[] rawRot =
        {
            Quaternion.identity,
            Quaternion.identity
        }; // the game's own target turn, before any offset
        public float[] err = new float[2], weight = new float[2], reach = new float[2], dist = new float[2];
    }

    public static class Runtime
    {
        public static readonly Dictionary<Player, Live> live = new Dictionary<Player, Live>(ById<Player>.Cmp);
        public static bool Off; // dev: every fix off (before/after comparisons)
        public static bool NoEase; // the fitter: each frame's values at once
        public static bool NoFade; // dev: the whole-gun offset at full strength in every state
        public static bool NoLock; // dev: locked states (FIRE) play their own pose (placing and fitting them)
        public static bool Smooth; // dev: the old 50 ms easing (off: offsets follow the animator's blend exactly)
        public static bool NoInert; // dev: no jump smoothing (before/after recordings)
        // not while the editor poses this player (frozen and scrubbed frames are jumps by design) or the fitter runs
        static bool InertOn(Player p) => !NoInert && !NoEase && !(PoseEditor.Open && PoseEditor.player == p);
        static Il2CppReferenceArray<LimbIK> Limbs(Player p) => p._limbs;
        static Il2CppReferenceArray<Transform> Elbows(Player p) => p._elbowBends;
        public static Il2CppReferenceArray<LimbIK> LimbsOf(Player p) => p._limbs;
        public static string GunName(Player p)
        {
            var weapon = Firearm(p)?.Item;
            return weapon == null ? null : LocalizationExtensions.LocalizedShortName(weapon.TryCast<Item>());
        }

        public static Player.FirearmController Firearm(Player p)
            => p == null ? null : p.HandsController?.TryCast<Player.FirearmController>();

        // the pose entry's id for the gun in hand (null: no gun). Asked several times a frame for every player, so the answer is
        // kept while the hands controller stays, and looked up again every 30 frames (parts can change)
        class Held
        {
            public IntPtr hands;
            public string key;
            public int frame;
            public string pair, any;
            public bool want;
            public float amount;
            public int step;
        }

        static readonly Dictionary<Player, Held> held = new Dictionary<Player, Held>(ById<Player>.Cmp);
        public static string Tpl(Player p)
        {
            if (p == null)
                return null;
            var abstractHandsController = p.HandsController;
            if (abstractHandsController == null)
                return null;
            if (!held.TryGetValue(p, out var heldH))
                held[p] = heldH = new Held();
            if (heldH.hands == abstractHandsController.Pointer && Time.frameCount - heldH.frame < (heldH.any != null ? 3 : 30))
                return heldH.pair ?? heldH.key;
            var weapon = abstractHandsController.TryCast<Player.FirearmController>()?.Item;
            var fresh = heldH.hands != abstractHandsController.Pointer;
            heldH.hands = abstractHandsController.Pointer;
            heldH.frame = Time.frameCount;
            heldH.key = weapon == null ? null : Poses.KeyFor(weapon);
            heldH.any = null;
            var pair = weapon == null ? null : Poses.PairFor(weapon, out heldH.any);
            if (pair == null && heldH.any != null && Poses.All[heldH.any].view is string node && Shows(p, node))
                pair = heldH.any;
            heldH.want = pair != null;
            if (fresh || heldH.any == null)
            {
                heldH.pair = pair;
                heldH.amount = pair != null ? 1f : 0f;
            } // drawn with it: there from the start
            else if (pair != null)
            {
                if (heldH.pair == null)
                    heldH.amount = 0f;
                heldH.pair = pair;
            }

            return heldH.pair ?? heldH.key;
        }

        // whether a magazine with this node hangs on the gun
        static bool Shows(Player p, string node)
        {
            var transform = Frame(p)?.Find("mod_magazine");
            if (transform == null)
                return false;
            for (var i = 0; i < transform.childCount; i++)
            {
                var transformC = transform.GetChild(i);
                if (transformC.gameObject.activeInHierarchy && transformC.Find(node) != null)
                    return true;
            }

            return false;
        }

        // how much of a "<weapon>:<part>" entry is on, 0..1: over 0.25 s, and it stays through a reload once it is there (the
        // next magazine may be the same)
        static float Amount(Player p, string state)
        {
            if (!held.TryGetValue(p, out var heldH) || heldH.pair == null)
                return 1f;
            if (heldH.step != Time.frameCount)
            {
                heldH.step = Time.frameCount;
                var on = heldH.want || (state != null && state.Contains("RELOAD"));
                heldH.amount = Mathf.MoveTowards(heldH.amount, on ? 1f : 0f, Time.deltaTime / 0.25f);
                if (heldH.amount <= 0f && !on)
                    heldH.pair = null;
            }

            return Mathf.SmoothStep(0f, 1f, heldH.amount);
        }

        // forget players and guns that are gone (a raid's end)
        public static void Prune()
        {
            foreach (var player in live.Keys.Where(x => x == null).ToList())
            {
                frames.Remove(live[player]);
                live.Remove(player);
            }

            foreach (var player in held.Keys.Where(x => x == null).ToList())
                held.Remove(player);
            foreach (var player in fingers.Keys.Where(x => x == null).ToList())
                fingers.Remove(player);
            foreach (var transform in weaponBone.Keys.Where(x => x == null).ToList())
                weaponBone.Remove(transform);
        }

        // Skip invalid transforms left by earlier updates.
        static bool Ok(Vector3 v) => float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z);
        static bool Ok(Quaternion q)
            => float.IsFinite(q.x)
                && float.IsFinite(q.y)
                && float.IsFinite(q.z)
                && float.IsFinite(q.w)
                && q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w > 0.5f;

        // the game's animators carry no state names; poser_statenames.json (from the guns' controllers, at build) maps hashes
        // back
        static Dictionary<int, string> names;
        public static string StateName(IAnimator a, int layer) => StateNameOf(a, a.GetCurrentAnimatorStateInfo(layer));
        public static string StateNameOf(IAnimator a, AnimatorStateInfoWrapper info)
        {
            string name = null;
            try
            {
                name = a.GetStateName(ref info);
            }
            catch
            {
            }

            if (!string.IsNullOrEmpty(name) && !int.TryParse(name, out _))
                return name;
            if (names == null)
            {
                names = new Dictionary<int, string>();
                try
                {
                    var text = System.IO.Path.Combine(Plugin.Dir, "poser_statenames.json");
                    if (System.IO.File.Exists(text))
                        foreach (var pair in J.Read<Dictionary<string, string>>(System.IO.File.ReadAllText(text)))
                            names[int.Parse(pair.Key)] = pair.Value;
                }
                catch (Exception error)
                {
                    Once.Log("names", error);
                }
            }

            if (info.shortNameHash == 0 && info.fullPathHash == 0)
                return "-";
            return names.TryGetValue(info.shortNameHash, out name)
                || names.TryGetValue(info.fullPathHash, out name)
                || names.TryGetValue(info.nameHash, out name)
                ? name
                : info.shortNameHash.ToString();
        }

        // the player's offsets this frame (null: nothing for this gun)
        public static Live Update(Player p)
        {
            var tpl = Tpl(p);
            var editing = PoseEditor.Open && PoseEditor.player == p;
            if (Off)
            {
                live.Remove(p);
                return null;
            }

            if (tpl == null || (!Poses.All.TryGetValue(tpl, out var gun) && !editing))
            {
                live.Remove(p);
                return null;
            }

            if (!live.TryGetValue(p, out var liveL) || liveL.tpl != tpl)
                live[p] = liveL = new Live
                {
                    tpl = tpl
                };
            if (Time.frameCount == lastFrame(liveL))
                return liveL;
            frames[liveL] = Time.frameCount;
            liveL.layers.Clear();
            liveL.next.Clear();
            var animator = p.HandsAnimator?.Animator;
            if (animator != null)
                for (var i = 0; i < animator.layerCount; i++)
                {
                    var w = i == 0 ? 1f : animator.GetLayerWeight(i);
                    if (w < 0.001f)
                        continue;
                    var info = animator.GetCurrentAnimatorStateInfo(i);
                    var t = info.loop
                        ? info.normalizedTime - Mathf.Floor(info.normalizedTime)
                        : Mathf.Clamp01(info.normalizedTime);
                    liveL.layers.Add((i, StateName(animator, i), t, w));
                    bool tr = false;
                    try
                    {
                        tr = animator.IsInTransition(i);
                    }
                    catch
                    {
                    }

                    if (tr)
                    {
                        var infoWrapper = animator.GetNextAnimatorStateInfo(i);
                        var nt = infoWrapper.loop
                            ? infoWrapper.normalizedTime - Mathf.Floor(infoWrapper.normalizedTime)
                            : Mathf.Clamp01(infoWrapper.normalizedTime);
                        var tau = 0f;
                        try
                        {
                            tau = Mathf.Clamp01(animator.GetTransitionNormalizedTime(i));
                        }
                        catch
                        {
                        }

                        liveL.next.Add((i, StateNameOf(animator, infoWrapper), nt, tau));
                    }
                }

            {
                // the Hands layer's state changed on this frame (or restarted): where a jump in the pose is expected
                string text = null;
                var ht = 0f;
                foreach (var x in liveL.layers)
                    if (x.layer == 1)
                    {
                        text = x.state;
                        ht = x.t;
                    }

                liveL.chPrev = liveL.chNow;
                liveL.chNow = text != liveL.hState || ht < liveL.hT - 0.01f;
                liveL.hState = text;
                liveL.hT = ht;
            }

            liveL.now.Clear();
            liveL.star.Clear();
            var amount = editing ? 1f : Amount(p, liveL.hState);
            var level = 0;
            try
            {
                if (gun != null && animator != null)
                    level = Mathf.RoundToInt(animator.GetFloat(LevelId));
            }
            catch
            {
            }

            if (gun != null)
                foreach (var part in Poses.Parts)
                {
                    Xf sum = null;
                    if (gun.states.TryGetValue("*", out var all))
                    {
                        var x = Poses.Eval(all, part, 0f);
                        if (x != null)
                        {
                            sum = new Xf();
                            sum.Add(x, 1f);
                            liveL.star[part] = x;
                        }
                    }

                    foreach (var(layer, state, t, w)in liveL.layers)
                    {
                        // in a transition the pose is (1 - tau) current + tau next: the offsets blend the same way
                        var entry = liveL.next.FirstOrDefault(n => n.layer == layer);
                        var tau = entry.state != null ? entry.tau : 0f;
                        if (gun.KeysOf(layer, state, level)is List<Key> keys)
                        {
                            var x = Poses.Eval(keys, part, t);
                            if (x != null)
                            {
                                sum ??= new Xf();
                                sum.Add(x, w * (1f - tau));
                            }
                        }

                        if (entry.state != null && gun.KeysOf(layer, entry.state, level)is List<Key> nkeys)
                        {
                            var x = Poses.Eval(nkeys, part, entry.t);
                            if (x != null)
                            {
                                sum ??= new Xf();
                                sum.Add(x, w * tau);
                            }
                        }
                    }

                    if (sum != null && amount < 1f && !part.EndsWith("weight"))
                    {
                        sum = Xf.Lerp(new Xf(), sum, amount);
                        if (liveL.star.TryGetValue(part, out var item))
                            liveL.star[part] = Xf.Lerp(new Xf(), item, amount);
                    }

                    if (sum != null)
                        liveL.now[part] = sum;
                }

            // No easing of our own: offsets follow the animator's blend above, so they change exactly as the pose does. (A 50 ms
            // easing here made the hands bounce: FIRE snaps in for ~10 frames and IDLE for 1 frame on every shot,
            // and the eased offset lagged each snap by up to 40 mm.) Smooth exists for a softer look where wanted.
            var k = NoEase || !Smooth ? 1f : 1f - Mathf.Exp(-Time.deltaTime * 20f);
            foreach (var part in Poses.Parts)
            {
                var has = liveL.now.TryGetValue(part, out var want);
                var had = liveL.eased.TryGetValue(part, out var was);
                if (!has && !had)
                    continue;
                if (part.EndsWith("weight"))
                {
                    if (has)
                        liveL.eased[part] = want;
                    else
                        liveL.eased.Remove(part);
                    continue;
                }

                want ??= new Xf();
                was ??= new Xf();
                var itemE = Xf.Lerp(was, want, k);
                if (!has && itemE.p.All(v => Mathf.Abs(v) < 0.05f) && itemE.r.All(v => Mathf.Abs(v) < 0.05f))
                    liveL.eased.Remove(part);
                else
                    liveL.eased[part] = itemE;
            }

            liveL.now.Clear();
            foreach (var pair in liveL.eased)
                liveL.now[pair.Key] = pair.Value;
            return liveL;
        }

        static readonly int LevelId = Animator.StringToHash("WeaponLevel");
        static readonly Dictionary<Live, int> frames = new Dictionary<Live, int>();
        static int lastFrame(Live l) => frames.TryGetValue(l, out var f) ? f : -1;

        // offsets are in the gun's own frame: Tarkov's "weapon" bone (right x, up z, forward -y); the editor's x/y/z are
        // right/up/forward along the gun, pitch/yaw/roll about those
        static readonly Dictionary<Transform, Transform> weaponBone = new Dictionary<Transform, Transform>(ById<Transform>.Cmp);
        public static Transform Frame(Player p)
        {
            var root = p.PlayerBones?.Weapon_Root_Anim;
            if (root == null)
                return null;
            if (!weaponBone.TryGetValue(root, out var transform) || transform == null || !transform.IsChildOf(root))
            {
                transform = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "weapon") ?? root;
                weaponBone[root] = transform;
            }

            return transform;
        }

        public static Vector3 Local(Xf x) => new Vector3(x.p[0], -x.p[2], x.p[1]) * 0.001f;
        public static Quaternion LocalRot(Xf x)
            => Quaternion.AngleAxis(x.r[1], Vector3.forward)
                * Quaternion.AngleAxis(x.r[0], Vector3.right)
                * Quaternion.AngleAxis(x.r[2], Vector3.down);

        public static void ShiftRoot(PlayerBones bones, EPointOfView pv)
        {
            // Only update the current player's own skeleton.
            var player = bones.Player;
            if (player == null || player.PlayerBones == null || player.PlayerBones.Pointer != bones.Pointer)
                return;
            var live = Update(player);
            if (live == null)
                return;
            if (live.now.TryGetValue(pv == EPointOfView.FirstPerson ? "gun_1p" : "gun_3p", out var x))
            {
                var root = bones.Weapon_Root_Anim;
                var transform = Frame(player);
                if (root == null || transform == null || !Ok(transform.rotation) || !Ok(transform.position) || !Ok(root.position))
                    return;
                var wr = transform.rotation;
                var turn = wr * LocalRot(x) * Quaternion.Inverse(wr); // about the gun's own axes, through the gun
                var pivot = transform.position;
                root.rotation = turn * root.rotation;
                root.position = pivot + turn * (root.position - pivot) + wr * Local(x);
            }
        }

        // an arm's IK weight forced. The game leaves the target of an arm with no weight where it was, so it gets its marker's
        static void ForceWeights(Player p, Live l, Il2CppReferenceArray<LimbIK> limbs)
        {
            for (var i = 0; i < 2 && i < limbs.Length; i++)
            {
                var ikSolverLimb = limbs[i]?.solver;
                if (ikSolverLimb == null || !l.now.TryGetValue(i == 0 ? "L_weight" : "R_weight", out var item))
                    continue;
                if (Mathf.Abs(ikSolverLimb.IKPositionWeight) < 1e-6f
                    && p._markers != null
                    && i < p._markers.Length
                    && p._markers[i] != null)
                {
                    ikSolverLimb.SetIKPosition(p._markers[i].position);
                    ikSolverLimb.SetIKRotation(p._markers[i].rotation);
                }

                ikSolverLimb.IKPositionWeight = ikSolverLimb.IKRotationWeight = Mathf.Clamp01(item.p[0]);
            }
        }

        // how locked this frame is: the Hands-layer state's lock, blended by the animator's transition into the next state
        static float LockWeight(Live l)
        {
            Poses.All.TryGetValue(l.tpl, out var gunPose);
            var locks = gunPose?.lockStates ?? GunPose.DefaultLocks;
            if (locks.Count == 0)
                return 0f;
            var w = 0f;
            foreach (var(layer, state, t, lw)in l.layers)
            {
                var entry = l.next.FirstOrDefault(n => n.layer == layer);
                var tau = entry.state != null ? entry.tau : 0f;
                var cur = locks.Contains(layer + ":" + state) ? 1f : 0f;
                var nxt = entry.state != null && locks.Contains(layer + ":" + entry.state) ? 1f : 0f;
                w = Mathf.Max(w, (cur * (1f - tau) + nxt * tau) * (layer == 0 ? 1f : lw));
            }

            return w;
        }

        public static void Hands(Player p)
        {
            var live = Update(p); // The weapon root can stay still this frame.
            if (live == null)
                return;
            var limbs = Limbs(p);
            var frame = Frame(p);
            if (limbs == null || frame == null)
                return;
            var fr = frame.rotation;
            if (!Ok(fr) || !Ok(frame.position))
                return;
            ForceWeights(p, live, limbs);
            live.lockW = Off || NoLock ? 0f : LockWeight(live);
            // in IDLE (not blending) the raw targets are the holds
            var idle = live.layers.Any(x => x.layer == 1 && x.state == "IDLE") && !live.next.Any(n => n.layer == 1);
            live.idleNow = idle;
            var dt = Time.deltaTime;
            var inertOn = InertOn(p) && dt <= 0.1f;
            var inertStep = live.inertFrame != Time.frameCount;
            live.inertFrame = Time.frameCount;
            for (var i = 0; i < 2 && i < limbs.Length; i++)
            {
                var ikSolverLimb = limbs[i]?.solver;
                if (ikSolverLimb == null || !Ok(ikSolverLimb.IKPosition) || !Ok(ikSolverLimb.IKRotation))
                {
                    live.inert[i].has = false;
                    live.hasLock[i] = false;
                    continue;
                }

                // an arm with no weight: the game leaves its last target, ours, so offsets on it would pile up
                if (Mathf.Abs(ikSolverLimb.IKPositionWeight) < 1e-6f)
                {
                    live.inert[i].has = false;
                    live.weight[i] = 0f;
                    continue;
                }

                live.rawRot[i] = ikSolverLimb.IKRotation;
                var raw = Quaternion.Inverse(fr) * (ikSolverLimb.IKPosition - frame.position);
                live.rawPos[i] = raw;
                if (idle)
                {
                    live.rawRef[i] = raw;
                    live.hasRawRef[i] = true;
                }

                if (!live.hasRawRef[i]
                    && Poses.All.TryGetValue(live.tpl, out var grest)
                    && grest.rest != null
                    && grest.rest.TryGetValue(i == 0 ? "L_hand" : "R_hand", out var at)
                    && at.Length == 3)
                {
                    live.rawRef[i] = new Vector3(at[0], -at[2], at[1]) * 0.001f;
                    live.hasRawRef[i] = true;
                }

                var fadeOn = Poses.All.TryGetValue(live.tpl, out var gpf)
                    && gpf.fadeParts != null
                    && gpf.fadeParts.Contains(i == 0 ? "L_hand" : "R_hand");
                live.fade[i] = fadeOn && live.hasRawRef[i] && !NoFade
                    ? 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.04f, 0.12f, Vector3.Distance(raw, live.rawRef[i])))
                    : 1f;
                if (!NoFade && live.now.TryGetValue(i == 0 ? "L_away" : "R_away", out var item))
                    live.fade[i] *= 1f - Mathf.Clamp01(item.p[0]);
                if (live.now.TryGetValue(i == 0 ? "L_grip" : "R_grip", out var itemG))
                {
                    var r0 = ikSolverLimb.IKRotation;
                    ikSolverLimb.SetIKPosition(ikSolverLimb.IKPosition
                        + r0 * (new Vector3(itemG.p[0], itemG.p[1], itemG.p[2]) * 0.001f));
                    ikSolverLimb.SetIKRotation(r0 * Quaternion.Euler(itemG.r[0], itemG.r[1], itemG.r[2]));
                }

                if (live.now.TryGetValue(i == 0 ? "L_hand" : "R_hand", out var x))
                {
                    // the whole-gun part fades as the animation takes the hand away from its hold (a magazine change)
                    if (live.fade[i] < 0.999f && live.star.TryGetValue(i == 0 ? "L_hand" : "R_hand", out var itemSt))
                    {
                        x = x.Clone();
                        for (var k = 0; k < 3; k++)
                        {
                            x.p[k] -= (1f - live.fade[i]) * itemSt.p[k];
                            x.r[k] -= (1f - live.fade[i]) * itemSt.r[k];
                        }
                    }

                    ikSolverLimb.SetIKPosition(ikSolverLimb.IKPosition + fr * Local(x));
                    ikSolverLimb.SetIKRotation(fr * LocalRot(x) * Quaternion.Inverse(fr) * ikSolverLimb.IKRotation);
                }

                // lock: outside a locked state remember the hold (gun frame); inside it, hold there
                var gp = Quaternion.Inverse(fr) * (ikSolverLimb.IKPosition - frame.position);
                var gr = Quaternion.Inverse(fr) * ikSolverLimb.IKRotation;
                if (live.lockW <= 0.001f)
                {
                    live.lockPos[i] = gp;
                    live.lockRot[i] = gr;
                    live.hasLock[i] = true;
                }
                else if (live.hasLock[i])
                {
                    ikSolverLimb.SetIKPosition(frame.position + fr * Vector3.Lerp(gp, live.lockPos[i], live.lockW));
                    ikSolverLimb.SetIKRotation(fr * Quaternion.Slerp(gr, live.lockRot[i], live.lockW));
                }

                // jump smoothing, on the final target in the gun frame
                var ine = live.inert[i];
                if (!inertOn)
                    ine.has = false;
                else
                {
                    var tp = Quaternion.Inverse(fr) * (ikSolverLimb.IKPosition - frame.position);
                    var tR = Quaternion.Inverse(fr) * ikSolverLimb.IKRotation;
                    if (dt <= 1e-5f || !inertStep)
                    {
                        if (ine.has)
                            ine.Hold(tp, tR);
                    }
                    else
                        ine.Apply(tp, tR, dt, ine.Detect(tp, tR, dt, live.chNow || live.chPrev));
                    if (ine.has && ine.Active)
                    {
                        ikSolverLimb.SetIKPosition(frame.position + fr * ine.outP);
                        ikSolverLimb.SetIKRotation(fr * ine.outR);
                    }
                }

                live.target[i] = ikSolverLimb.IKPosition;
                live.weight[i] = ikSolverLimb.IKPositionWeight;
            }
        }

        // the bend goals, before AdjustElbows reads them. The fade is the hands' of the frame before (they come after this):
        // so nothing here depends on whether the game has set the hands' targets yet
        public static void ElbowGoals(Player p)
        {
            var live = Update(p); // The weapon root can stay still this frame.
            if (live == null)
                return;
            var frame = Frame(p);
            var elbows = Elbows(p);
            if (frame == null || elbows == null)
                return;
            var fr = frame.rotation;
            if (!Ok(fr) || !Ok(frame.position))
                return;
            for (var i = 0; i < 2 && i < elbows.Length; i++)
            {
                if (elbows[i] == null || !Ok(elbows[i].position))
                    continue;
                PutBackElbow(live, elbows, i); // a second pass in one frame starts from the game's place again
                live.elbowRawG[i] = Quaternion.Inverse(fr) * (elbows[i].position - frame.position);
                var part = i == 0 ? "L_elbow" : "R_elbow";
                if (!live.now.TryGetValue(part, out var x))
                    continue;
                if (live.fade[i] < 0.999f
                    && live.star.TryGetValue(part, out var item)
                    && !(Poses.All.TryGetValue(live.tpl, out var gunPose) && gunPose.stay != null && gunPose.stay.Contains(part)))
                {
                    x = x.Clone();
                    for (var k = 0; k < 3; k++)
                        x.p[k] -= (1f - live.fade[i]) * item.p[k];
                }

                live.elbowRaw[i] = elbows[i].localPosition;
                elbows[i].position += fr * Local(x);
                live.elbowSet[i] = elbows[i].localPosition;
                live.elbowOurs[i] = true;
            }
        }

        // L_open / R_open: each finger's curl relaxed by p[0] degrees (thumb half; not the right index, the trigger finger),
        // shared 40/35/25 between its three
        // joints, about the normal of the plane the finger bends in (rotations about that normal keep the plane, so one
        // axis serves all three joints). After the IK, before the frame renders; the animation sets the fingers afresh
        // each frame, so nothing accumulates.
        static readonly Dictionary<Player, List<Transform>[,, ]> fingers = new Dictionary<Player, List<Transform>[,, ]>(ById<Player>.Cmp);
        static List<Transform>[,, ] FingerBones(Player p)
        {
            if (fingers.TryGetValue(p, out var transformsAll))
                return transformsAll;
            // every skeleton under the player (the body's and the first-person hands' rigs each have the bones)
            transformsAll = new List<Transform>[2, 6, 4];
            var n = 0;
            foreach (var transform in p.GetComponentsInChildren<Transform>(true))
            {
                var match = System.Text.RegularExpressions.Regex.Match(transform.name, @"^Base Human([LR])Digit(\d)(\d)$");
                if (!match.Success)
                    continue;
                int sd = match.Groups[1].Value == "L" ? 0 : 1,
                    f = match.Groups[2].Value[0] - '0',
                    j = match.Groups[3].Value[0] - '0';
                if (f < 1 || f > 5 || j < 1 || j > 3)
                    continue;
                (transformsAll[sd, f, j] ?? (transformsAll[sd, f, j] = new List<Transform>())).Add(transform);
                n++;
            }

            fingers[p] = transformsAll;
            Plugin.Log.LogInfo($"fingers: {n} digit bones under {p.name}");
            return transformsAll;
        }

        // L_dFJ / R_dFJ: finger F joint J turned in its own frame (localRotation * Euler(r)) on top of the animation and
        // L_open, fading with the hand's whole-gun offset like the rest of the hold
        static void PoseFingers(Player p, Live l)
        {
            List<Transform>[,, ] transformsAll = null;
            for (var side = 0; side < 2; side++)
                for (var f = 1; f <= 5; f++)
                    for (var j = 1; j <= 3; j++)
                    {
                        var part = (side == 0 ? "L_d" : "R_d") + f + j;
                        if (!l.now.TryGetValue(part, out var x))
                            continue;
                        if (l.fadeF[side] < 0.999f && l.star.TryGetValue(part, out var item))
                        {
                            x = x.Clone();
                            for (var k = 0; k < 3; k++)
                                x.r[k] -= (1f - l.fadeF[side]) * item.r[k];
                        }

                        if (Mathf.Abs(x.r[0]) < 0.01f && Mathf.Abs(x.r[1]) < 0.01f && Mathf.Abs(x.r[2]) < 0.01f)
                            continue;
                        transformsAll ??= FingerBones(p);
                        var transforms = transformsAll[side, f, j];
                        if (transforms == null)
                            continue;
                        var q = Quaternion.Euler(x.r[0], x.r[1], x.r[2]);
                        foreach (var transform in transforms)
                            if (transform != null)
                                transform.localRotation = transform.localRotation * q;
                    }
        }

        static void OpenFingers(Player p, Live l)
        {
            List<Transform>[,, ] transformsAll = null;
            if (l.fadeFFrame != Time.frameCount)
            {
                var first = l.fadeFFrame < 0 || Time.frameCount - l.fadeFFrame > 30;
                l.fadeFFrame = Time.frameCount;
                for (var i = 0; i < 2; i++)
                    l.fadeF[i] = first ? l.fade[i] : Mathf.MoveTowards(l.fadeF[i], l.fade[i], Time.deltaTime / 0.12f);
            }

            if (l.openAxTpl != l.tpl)
            {
                l.openAx.Clear();
                l.openAxTpl = l.tpl;
            } // another gun: another hold

            for (var side = 0; side < 2; side++)
            {
                if (!l.now.TryGetValue(side == 0 ? "L_open" : "R_open", out var x))
                    continue;
                if (l.fadeF[side] < 0.999f && l.star.TryGetValue(side == 0 ? "L_open" : "R_open", out var item))
                {
                    x = x.Clone();
                    x.p[0] -= (1f - l.fadeF[side]) * item.p[0];
                    x.p[1] -= (1f - l.fadeF[side]) * item.p[1];
                }

                if (Mathf.Abs(x.p[0]) < 0.05f && Mathf.Abs(x.p[1]) < 0.05f)
                    continue;
                if (transformsAll == null)
                    transformsAll = FingerBones(p);
                for (var f = 1; f <= 5; f++)
                {
                    if (side == 1 && f == 2)
                        continue; // the right index finger is the trigger finger: left as animated
                    var transforms = transformsAll[side, f, 1];
                    var transformsL2 = transformsAll[side, f, 2];
                    var transformsL3 = transformsAll[side, f, 3];
                    if (transforms == null || transformsL2 == null || transformsL3 == null)
                        continue;
                    for (var k = 0; k < transforms.Count && k < transformsL2.Count && k < transformsL3.Count; k++)
                    {
                        Transform transform = transforms[k], transformB2 = transformsL2[k], transformB3 = transformsL3[k];
                        if (transform == null || transformB2 == null || transformB3 == null)
                            continue;
                        // the bend axis lives in joint 2's own frame. It is learned from the finger's plane at the hold (IDLE,
                        // hold fully
                        // in) and reused in every state: the plane of a nearly straight finger flips from frame to frame
                        var cr = Vector3.Cross(
                            transformB2.position - transform.position,
                            transformB3.position - transformB2.position);
                        var s1 = (transformB2.position - transform.position).magnitude
                            * (transformB3.position - transformB2.position).magnitude;
                        var have = l.openAx.TryGetValue(transformB2, out var la);
                        if (l.idleNow && l.fade[side] > 0.999f && s1 > 1e-8f && cr.magnitude > 0.05f * s1) // bent 3 degrees or more
                        {
                            var cl = Quaternion.Inverse(transformB2.rotation) * cr.normalized;
                            if (!have || Vector3.Dot(la, cl) > 0f) // a flipped plane is never learned over a good one
                            {
                                la = have ? Vector3.Slerp(la, cl, 0.2f).normalized : cl;
                                l.openAx[transformB2] = la;
                                have = true;
                            }
                        }

                        var axis = transformB2.rotation * (have ? la : Vector3.forward); // before any hold: the joint's hinge
                        var a = f == 1 ? x.p[0] * 0.5f + x.p[1] : x.p[0];
                        transform.rotation = Quaternion.AngleAxis(-a * 0.40f, axis) * transform.rotation;
                        transformB2.rotation = Quaternion.AngleAxis(-a * 0.35f, axis) * transformB2.rotation;
                        transformB3.rotation = Quaternion.AngleAxis(-a * 0.25f, axis) * transformB3.rotation;
                    }
                }
            }
        }

        // jump smoothing on the finger joints' local turns (the player's own hands only), after every other finger edit.
        // Any joint's jump starts all fifteen of that hand.
        static void InertFingers(Player p, Live l)
        {
            var dt = Time.deltaTime;
            if (!p.IsYourPlayer)
                return;
            if (!InertOn(p) || dt > 0.1f)
            {
                l.inertF = null;
                return;
            }

            if (dt <= 1e-5f || l.inertFFrame == Time.frameCount)
                return;
            l.inertFFrame = Time.frameCount;
            if (l.inertF == null)
            {
                var transformsAll = FingerBones(p);
                l.inertF = new[]
                {
                    new List<(Transform, Inert)>(),
                    new List<(Transform, Inert)>()
                };
                for (var side = 0; side < 2; side++)
                    for (var f = 1; f <= 5; f++)
                        for (var j = 1; j <= 3; j++)
                            if (transformsAll[side, f, j] != null)
                                foreach (var b in transformsAll[side, f, j])
                                    l.inertF[side].Add((b, new Inert()));
            }

            var sc = l.chNow || l.chPrev;
            for (var side = 0; side < 2; side++)
            {
                var jump = false;
                foreach (var(transform, inert)in l.inertF[side])
                {
                    if (transform == null)
                        continue;
                    var q = transform.localRotation;
                    // exactly what was written last frame: the animator did not set this joint, the raw turn is the last one
                    if (inert.has
                        && inert.wrote
                        && q.x == inert.outR.x
                        && q.y == inert.outR.y
                        && q.z == inert.outR.z
                        && q.w == inert.outR.w)
                        q = inert.RawR;
                    inert.tmp = q;
                    jump |= inert.Detect(Vector3.zero, q, dt, sc);
                }

                foreach (var(transform, inert)in l.inertF[side])
                {
                    if (transform == null)
                        continue;
                    inert.Apply(Vector3.zero, inert.tmp, dt, jump);
                    inert.wrote = inert.Active;
                    if (inert.wrote)
                    {
                        transform.localRotation = inert.outR;
                        inert.outR = transform.localRotation;
                    }
                }
            }
        }

        public static void AfterLate(Player p)
        {
            if (!live.TryGetValue(p, out var liveL))
                return;
            try
            {
                OpenFingers(p, liveL);
            }
            catch (Exception error)
            {
                Once.Log("fingers", error);
            }

            try
            {
                PoseFingers(p, liveL);
            }
            catch (Exception error)
            {
                Once.Log("finger turns", error);
            }

            try
            {
                InertFingers(p, liveL);
            }
            catch (Exception error)
            {
                Once.Log("finger smoothing", error);
            }

            if (Clip.PendingDump != null && p == PoseEditor.player)
            {
                try
                {
                    Clip.DumpResult = Clip.Dump(p, Clip.PendingDump);
                }
                catch (Exception error)
                {
                    Clip.DumpResult = "failed: " + error.Message;
                }

                Clip.PendingDump = null;
            }

            var limbs = Limbs(p);
            if (limbs != null)
                for (var i = 0; i < 2 && i < limbs.Length; i++)
                {
                    if (limbs[i]?.solver == null)
                        continue;
                    var hand = limbs[i].solver.bone3?.transform;
                    liveL.err[i] = hand != null ? Vector3.Distance(hand.position, liveL.target[i]) * 1000f : -1f;
                    var ikSolverLimb = limbs[i].solver;
                    var transformB1 = ikSolverLimb.bone1?.transform;
                    var transformB2 = ikSolverLimb.bone2?.transform;
                    if (transformB1 != null && transformB2 != null && hand != null)
                    {
                        liveL.reach[i] = (Vector3.Distance(transformB1.position, transformB2.position)
                            + Vector3.Distance(transformB2.position, hand.position))
                            * 1000f;
                        liveL.dist[i] = Vector3.Distance(transformB1.position, liveL.target[i]) * 1000f;
                    }
                }

            var elbows = Elbows(p);
            if (elbows != null)
                for (var i = 0; i < 2 && i < elbows.Length; i++)
                    PutBackElbow(liveL, elbows, i);
        }

        // the bend goal back to the game's place, unless something else has placed it since
        static void PutBackElbow(Live l, Il2CppReferenceArray<Transform> elbows, int i)
        {
            if (!l.elbowOurs[i])
                return;
            l.elbowOurs[i] = false;
            if (elbows[i] != null && (elbows[i].localPosition - l.elbowSet[i]).sqrMagnitude < 1e-8f)
                elbows[i].localPosition = l.elbowRaw[i];
        }
    }

    // The original runs normally. Apply offsets to the current bones and targets.
    class ShiftPatch : ModulePatch
    {
        protected override System.Reflection.MethodBase GetTargetMethod()
            => AccessTools.Method(typeof(PlayerBones), nameof(PlayerBones.ShiftWeaponRoot));

        [PatchPostfix]
        public static void Postfix(PlayerBones __instance, EPointOfView pv)
        {
            try
            {
                Runtime.ShiftRoot(__instance, pv);
            }
            catch (Exception error)
            {
                Once.Log("shift", error);
            }
        }
    }

    // Player.IkProcess sets the arms' targets, but the 5.0 client has it inlined in VisualPass. IkApply solves the arms onto
    // them, so its start is the last moment they can be moved; AdjustElbows reads the gun's bend goals.
    class IkPatch : ModulePatch
    {
        protected override System.Reflection.MethodBase GetTargetMethod()
            => AccessTools.Method(typeof(Player), nameof(Player.IkApply));

        [PatchPrefix]
        public static void Prefix(Player __instance)
        {
            try
            {
                Runtime.Hands(__instance);
            }
            catch (Exception error)
            {
                Once.Log("ik", error);
            }
        }
    }

    class ElbowPatch : ModulePatch
    {
        protected override System.Reflection.MethodBase GetTargetMethod()
            => AccessTools.Method(typeof(Player), nameof(Player.AdjustElbows));

        [PatchPrefix]
        public static void Prefix(Player __instance)
        {
            try
            {
                Runtime.ElbowGoals(__instance);
            }
            catch (Exception error)
            {
                Once.Log("elbows", error);
            }
        }
    }

    class LatePatch : ModulePatch
    {
        protected override System.Reflection.MethodBase GetTargetMethod()
            => AccessTools.Method(typeof(Player), nameof(Player.LateUpdate));

        [PatchPostfix]
        public static void Postfix(Player __instance)
        {
            try
            {
                Runtime.AfterLate(__instance);
            }
            catch (Exception error)
            {
                Once.Log("late", error);
            }

            Clip.RecFrame(__instance);
        }
    }

    // the editor holds the mouse: no commands or axes to the game. InputManager.DispatchInput is inlined in the 5.0 client, so
    // the hook sits on the root of the input tree, which hands the frame's input to every screen and to the player
    class InputPatch : ModulePatch
    {
        protected override System.Reflection.MethodBase GetTargetMethod()
            => AccessTools.Method(
                typeof(EFT.InputSystem.InputNodeAbstract),
                nameof(EFT.InputSystem.InputNodeAbstract.TranslateInput));

        [PatchPrefix]
        public static void Prefix(
            EFT.InputSystem.InputNodeAbstract __instance,
            Il2CppSystem.Collections.Generic.List<EFT.InputSystem.ECommand> commands,
            ref Il2CppStructArray<float> axes)
        {
            if (!PoseEditor.Open || !PoseEditor.Mouse)
                return;
            if (__instance.TryCast<EFT.InputSystem.InputTree>() == null)
                return;
            commands?.Clear();
            if (axes != null)
                for (var i = 0; i < axes.Length; i++)
                    axes[i] = 0f;
        }
    }

    static class Once
    {
        static readonly HashSet<string> seen = new HashSet<string>();
        public static void Log(string where, Exception e)
        {
            if (seen.Add(where))
                Plugin.Log.LogError($"poser {where}: {e}");
        }
    }

    // ------------------------------------------------------------------------------------------------ editor
    public static class PoseEditor
    {
        public static bool Open, Mouse = true;
        public static Player player;
        static string part = "L_hand";
        static int scope = 1; // 0: whole gun ("*"), 1: this state
        static bool keyed; // a key at the current time (else the state's single constant key)
        static int editLayer = -1; // -1: the topmost playing layer
        static bool freeze, pov3, green, lit = true, hud;
        static Light key;
        static readonly List<Canvas> hidden = new List<Canvas>();
        static float scrub;
        static int view = 1; // 0: game camera, 1..: orbit presets
        static float yaw = 90f, pitch = 5f, dist = 1.3f, height = 1.4f, fov = 35f;
        public static int Focus; // 0 body, 1 left hand, 2 right hand, 3 FocusPt
        public static Vector3 FocusPt; // gun frame mm (x right, y up, z forward)
        static readonly string[] focusLabels =
        {
            "Body",
            "L hand",
            "R hand",
            "Point"
        };
        static int step = 1;
        static readonly float[] Steps =
        {
            0.5f,
            1f,
            5f
        };
        static readonly Stack<string> undo = new Stack<string>();
        static bool dirty;
        static Rect win = new Rect(20, 60, 470, 780);
        static readonly string[] partLabels =
        {
            "L hand",
            "R hand",
            "L grip",
            "R grip",
            "L elbow",
            "R elbow",
            "Gun 3P",
            "Gun 1P",
            "L weight",
            "R weight",
            "L open",
            "R open"
        };
        static readonly string[] views =
        {
            "Game",
            "Right",
            "Left",
            "Front",
            "Top",
            "Rear"
        };
        static Material lineMat;
        static (CameraClearFlags, Color, int)? savedCam;
        static EPointOfView savedPov;
        static string status = "";
        // one il2cpp delegate each, kept: removing needs the same one that was added
        static readonly Camera.CameraCallback preCull = (Action<Camera>)PreCull, postRender = (Action<Camera>)PostRender;
        static readonly GUI.WindowFunction panel = (Action<int>)Panel;

        public static void Toggle()
        {
            if (Open)
                Close();
            else
            {
                var playerP = Comfort.Common.Singleton<GameWorld>.Instantiated
                    ? Comfort.Common.Singleton<GameWorld>.Instance.MainPlayer
                    : null;
                if (Runtime.Tpl(playerP) == null)
                {
                    Plugin.Log.LogWarning("pose editor: no gun in hand");
                    return;
                }

                player = playerP;
                Open = true;
                Mouse = true;
                savedPov = playerP.PointOfView;
                Camera.onPreCull += preCull;
                Camera.onPostRender += postRender;
                Plugin.Log.LogInfo("pose editor open: " + Runtime.Tpl(playerP));
            }
        }

        static void Close()
        {
            SetFreeze(false);
            if (player != null && player.PointOfView != savedPov)
                player.PointOfView = savedPov;
            pov3 = false;
            Camera.onPreCull -= preCull;
            Camera.onPostRender -= postRender;
            RestoreCam();
            Clip.Stop();
            ShowHud();
            if (key != null)
                UnityEngine.Object.Destroy(key.gameObject);
            Open = false;
            if (dirty)
                status = "unsaved changes kept in memory (Save writes poses.json)";
            Plugin.Log.LogInfo("pose editor closed");
        }

        public static void Tick()
        {
            if (!Open)
                return;
            if (!hud && Time.frameCount % 10 == 0)
                foreach (var canvas in UnityEngine.Object.FindObjectsOfType<Canvas>())
                    if (canvas.enabled && canvas.isRootCanvas)
                    {
                        canvas.enabled = false;
                        hidden.Add(canvas);
                    }

            if (hud && hidden.Count > 0)
                ShowHud();
            if (lit && view != 0 && Camera.main != null)
            {
                if (key == null)
                {
                    key = new GameObject("xicarus_poser_key").AddComponent<Light>();
                    key.type = LightType.Spot;
                    key.spotAngle = 60f;
                    key.range = 10f;
                    key.intensity = 1.8f;
                    key.color = new Color(1f, 0.95f, 0.9f);
                }

                key.enabled = true;
            }
            else if (key != null)
                key.enabled = false;
            if (player == null || Runtime.Tpl(player) == null)
            {
                Close();
                return;
            }

            if (Input.GetKeyDown(KeyCode.F8))
                Mouse = !Mouse; // F8: the mouse to the game and back (to aim, fire, reload by hand)
            if (Mouse)
            {
                Cursor.visible = true;
                Cursor.lockState = CursorLockMode.None;
            }

            if (freeze)
                Scrub(scrub);
            if (reloadOff > 0f && Time.time > reloadOff)
            {
                reloadOff = 0f;
                try
                {
                    player.HandsAnimator?.TryCast<FirearmsAnimator>()?.Reload(false);
                }
                catch
                {
                }
            }
        }

        // ------------------------------------------------------------------ animator
        static IAnimator Anim => player?.HandsAnimator?.Animator;

        static (int layer, string state, float t, float w) EditLayer(Live l)
        {
            if (l == null || l.layers.Count == 0)
                return (0, "?", 0f, 1f);
            if (editLayer >= 0)
            {
                var entry = l.layers.FirstOrDefault(x => x.layer == editLayer);
                if (entry.state != null)
                    return entry;
            }

            // the Hands layer by default: idle, reload, inspect and the rest play there (the selector layer always plays)
            var animator = Anim;
            if (animator != null)
                foreach (var x in l.layers)
                {
                    string name = null;
                    try
                    {
                        name = animator.GetLayerName(x.layer);
                    }
                    catch
                    {
                    }

                    if (name == "Hands")
                        return x;
                }

            return l.layers[l.layers.Count - 1];
        }

        static void SetFreeze(bool on)
        {
            var animator = Anim;
            if (animator == null)
                return;
            if (on && !freeze)
            {
                var liveL = Runtime.live.TryGetValue(player, out var x) ? x : null;
                scrub = EditLayer(liveL).t;
            }

            freeze = on;
            animator.speed = on ? 0f : 1f;
        }

        static void Scrub(float t)
        {
            var animator = Anim;
            if (animator == null)
                return;
            var liveL = Runtime.live.TryGetValue(player, out var x) ? x : null;
            var entry = EditLayer(liveL);
            var info = animator.GetCurrentAnimatorStateInfo(entry.layer);
            animator.Play(info.fullPathHash, entry.layer, t);
            animator.Update(0f);
        }

        // ------------------------------------------------------------------ editing
        static string StateKey(Live l) => scope == 0 ? "*" : EditLayer(l).layer + ":" + EditLayer(l).state;

        static Xf Current(Live l, bool create)
        {
            var tpl = l.tpl;
            if (!Poses.All.TryGetValue(tpl, out var gun))
            {
                if (!create)
                    return null;
                Poses.All[tpl] = gun = new GunPose
                {
                    name = Runtime.GunName(player) ?? tpl
                };
            }

            var text = StateKey(l);
            if (!gun.states.TryGetValue(text, out var keys))
            {
                if (!create)
                    return null;
                gun.states[text] = keys = new List<Key>();
            }

            var t = scope == 0 || !keyed ? 0f : (float)Math.Round(EditLayer(l).t, 3);
            var key = keyed && scope == 1 ? keys.FirstOrDefault(k => Mathf.Abs(k.t - t) < 0.005f) : keys.FirstOrDefault();
            if (key == null)
            {
                if (!create)
                    return null;
                key = new Key
                {
                    t = t
                };
                // a new key starts from what the state shows there now, so adding one never jumps the pose
                foreach (var textPn in Poses.Parts)
                {
                    var item = Poses.Eval(keys, textPn, t);
                    if (item != null)
                        key.parts[textPn] = item.Clone();
                }

                keys.Add(key);
                keys.Sort((a, b) => a.t.CompareTo(b.t));
            }

            if (!key.parts.TryGetValue(part, out var itemXf))
            {
                if (!create)
                    return null;
                key.parts[part] = itemXf = part.EndsWith("weight") ? new Xf
                {
                    p = new[]
                    {
                        1f,
                        0f,
                        0f
                    }
                }

                : new Xf();
            }

            return itemXf;
        }

        static void Checkpoint()
        {
            undo.Push(J.Write(Poses.All));
            if (undo.Count > 200)
            {
                var keep = undo.Take(100).Reverse().ToList();
                undo.Clear();
                foreach (var text in keep)
                    undo.Push(text);
            }

            dirty = true;
        }

        static void Undo()
        {
            if (undo.Count == 0)
                return;
            Poses.All = J.Read<Dictionary<string, GunPose>>(undo.Pop());
            dirty = true;
        }

        // ------------------------------------------------------------------ camera
        static void PreCull(Camera c)
        {
            if (!Open || c != Camera.main || player == null || view == 0)
            {
                if (c == Camera.main)
                    RestoreCam();
                return;
            }

            var basis = Quaternion.Euler(0f, player.Rotation.x, 0f);
            var center = player.Transform.position + basis * new Vector3(0f, height, 0.3f);
            if (Focus == 1 || Focus == 2)
            {
                var text = Focus == 1 ? "L" : "R";
                var transformW = Bone($"Base Human{text}Palm");
                var k = Bone($"Base Human{text}Digit31");
                if (transformW != null && k != null)
                    center = (transformW.position + k.position) * 0.5f;
            }
            else if (Focus == 3 && Runtime.Frame(player)is Transform transformFf)
                center = GunToWorld(transformFf, FocusPt);
            var dir = basis * Quaternion.Euler(-pitch, yaw, 0f) * Vector3.forward;
            c.transform.position = center + dir * dist;
            c.transform.rotation = Quaternion.LookRotation(center - c.transform.position, Vector3.up);
            c.fieldOfView = fov;
            if (key != null && key.enabled)
            {
                var transformCt = c.transform;
                key.transform.position = transformCt.position + transformCt.up * 0.6f + transformCt.right * 0.4f;
                key.transform.rotation = Quaternion.LookRotation(center - key.transform.position, Vector3.up);
            }

            if (green)
            {
                savedCam ??= (c.clearFlags, c.backgroundColor, c.cullingMask);
                var mask = 0;
                foreach (var renderer in player.GetComponentsInChildren<Renderer>(true))
                    mask |= 1 << renderer.gameObject.layer;
                c.clearFlags = CameraClearFlags.SolidColor;
                c.backgroundColor = new Color(0f, 0.85f, 0.1f);
                c.cullingMask = mask;
            }
            else
                RestoreCam();
        }

        static string matchMsg = "";

        static void ShowHud()
        {
            foreach (var canvas in hidden)
                if (canvas != null)
                    canvas.enabled = true;
            hidden.Clear();
        }

        static void RestoreCam()
        {
            if (savedCam is var (f, col, m) && Camera.main != null)
            {
                var camera = Camera.main;
                camera.clearFlags = f;
                camera.backgroundColor = col;
                camera.cullingMask = m;
            }

            savedCam = null;
        }

        static void ViewPreset(int v)
        {
            view = v;
            switch (v)
            {
                case 1:
                    yaw = 90f;
                    pitch = 5f;
                    break;
                case 2:
                    yaw = -90f;
                    pitch = 5f;
                    break;
                case 3:
                    yaw = 0f;
                    pitch = 5f;
                    break;
                case 4:
                    yaw = 90f;
                    pitch = 80f;
                    break;
                case 5:
                    yaw = 180f;
                    pitch = 10f;
                    break;
            }

            if (v != 0 && !pov3 && player.PointOfView == EPointOfView.FirstPerson)
                player.PlayerBody.UpdatePlayerRenders(EPointOfView.ThirdPerson, player.Side); // the whole body, seen from outside
        }

        // ------------------------------------------------------------------ gizmos: IK targets (cross), hands (dot), the gap
        // between
        static void PostRender(Camera c)
        {
            if (!Open || c != Camera.main || player == null)
                return;
            try
            {
                Clip.Run(c, player);
            }
            catch (Exception error)
            {
                Once.Log("clip", error);
            }

            if (!Runtime.live.TryGetValue(player, out var liveL))
                return;
            if (lineMat == null)
            {
                var shader = Shader.Find("Hidden/Internal-Colored");
                if (shader == null)
                    return;
                lineMat = new Material(shader)
                {
                    hideFlags = HideFlags.HideAndDontSave
                };
                lineMat.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.Always);
                lineMat.SetInt("_ZWrite", 0);
            }

            var limbs = Runtime.LimbsOf(player);
            if (limbs == null)
                return;
            lineMat.SetPass(0);
            GL.PushMatrix();
            GL.Begin(GL.LINES);
            for (var i = 0; i < 2 && i < limbs.Length; i++)
            {
                var hand = limbs[i].solver.bone3?.transform;
                var tgt = liveL.target[i];
                var col = i == 0 ? new Color(0.2f, 0.8f, 1f) : new Color(1f, 0.6f, 0.1f);
                Cross(tgt, 0.03f, col);
                if (hand != null)
                {
                    Cross(hand.position, 0.012f, Color.white);
                    GL.Color(new Color(1f, 1f, 1f, 0.5f));
                    GL.Vertex(hand.position);
                    GL.Vertex(tgt);
                }
            }

            var frame = Runtime.Frame(player);
            if (frame != null)
            {
                // x right (red), y up (green), z forward along the gun (blue)
                GL.Color(Color.red);
                GL.Vertex(frame.position);
                GL.Vertex(frame.position + frame.right * 0.08f);
                GL.Color(Color.green);
                GL.Vertex(frame.position);
                GL.Vertex(frame.position + frame.forward * 0.08f);
                GL.Color(Color.blue);
                GL.Vertex(frame.position);
                GL.Vertex(frame.position - frame.up * 0.15f);
            }

            if (MarkOn && frame != null)
                try
                {
                    Marks(frame);
                }
                catch (Exception error)
                {
                    Once.Log("marks", error);
                }

            GL.End();
            GL.PopMatrix();
        }

        // markers: trigger parts (orange boxes), slots (crosses: magazine blue, pistol grip green, foregrip purple, others
        // grey), the right index fingertip (red), the left palm (yellow), and points in the gun frame (magenta)
        public static bool MarkOn;
        public static readonly List<Vector3> MarkPts = new List<Vector3>(); // gun frame mm: x right, y up, z forward
        public static Vector3 GunToWorld(Transform frame, Vector3 mm)
            => frame.TransformPoint(new Vector3(mm.x, -mm.z, mm.y) * 0.001f);
        public static Vector3 WorldToGun(Transform frame, Vector3 w)
        {
            var q = frame.InverseTransformPoint(w) * 1000f;
            return new Vector3(q.x, q.z, -q.y);
        }

        public static Transform Bone(string name)
        {
            if (!boneCache.TryGetValue(name, out var transform) || transform == null)
                boneCache[name] = transform = player.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == name
                    && x.GetComponentInParent<Animator>() != null)
                    ?? player.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == name);
            return transform;
        }

        static readonly Dictionary<string, Transform> boneCache = new Dictionary<string, Transform>();
        public static Vector3 IndexTip(int side = 1)
        {
            var text = side == 0 ? "L" : "R";
            var transform = Bone($"Base Human{text}Digit22");
            var transformB3 = Bone($"Base Human{text}Digit23");
            return transform != null && transformB3 != null
                ? transformB3.position + (transformB3.position - transform.position) * 0.9f
                : Vector3.zero;
        }

        static void Box(Renderer r, Color c)
        {
            var b = r.localBounds;
            var transformT = r.transform;
            var k = new Vector3[8];
            for (var i = 0; i < 8; i++)
                k[i] = transformT.TransformPoint(b.center
                    + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
            GL.Color(c);
            int[, ] e =
            {
                {
                    0,
                    1
                },
                {
                    2,
                    3
                },
                {
                    4,
                    5
                },
                {
                    6,
                    7
                },
                {
                    0,
                    2
                },
                {
                    1,
                    3
                },
                {
                    4,
                    6
                },
                {
                    5,
                    7
                },
                {
                    0,
                    4
                },
                {
                    1,
                    5
                },
                {
                    2,
                    6
                },
                {
                    3,
                    7
                }
            };
            for (var i = 0; i < 12; i++)
            {
                GL.Vertex(k[e[i, 0]]);
                GL.Vertex(k[e[i, 1]]);
            }
        }

        static void Marks(Transform frame)
        {
            foreach (var renderer in Clip.Gun(player))
                if (renderer.name.ToLowerInvariant().Contains("trigger"))
                    Box(renderer, new Color(1f, 0.5f, 0f));
            foreach (var transform in frame.GetComponentsInChildren<Transform>(true))
            {
                if (!transform.name.StartsWith("mod_"))
                    continue;
                var c = transform.name.StartsWith("mod_magazine")
                    ? Color.blue
                    : transform.name.StartsWith("mod_pistol")
                        ? Color.green
                        : transform.name.StartsWith("mod_foregrip") ? new Color(0.6f, 0f, 1f) : new Color(0.6f, 0.6f, 0.6f);
                Cross(
                    transform.position,
                    transform.name.StartsWith("mod_magazine")
                        || transform.name.StartsWith("mod_pistol")
                        || transform.name.StartsWith("mod_foregrip")
                        ? 0.025f
                        : 0.01f,
                    c);
            }

            var tip = IndexTip();
            if (tip != Vector3.zero)
                Cross(tip, 0.015f, Color.red);
            var palm = Bone("Base HumanLPalm");
            if (palm != null)
                Cross(palm.position, 0.015f, Color.yellow);
            foreach (var m in MarkPts)
                Cross(GunToWorld(frame, m), 0.02f, Color.magenta);
        }

        static void Cross(Vector3 p, float s, Color c)
        {
            GL.Color(c);
            GL.Vertex(p - Vector3.right * s);
            GL.Vertex(p + Vector3.right * s);
            GL.Vertex(p - Vector3.up * s);
            GL.Vertex(p + Vector3.up * s);
            GL.Vertex(p - Vector3.forward * s);
            GL.Vertex(p + Vector3.forward * s);
        }

        // ------------------------------------------------------------------ panel
        static float Scale => Mathf.Max(1f, Screen.height / 1080f);

        public static void Draw()
        {
            if (!Open || player == null)
                return;
            var m = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(Scale, Scale, 1f));
            win = GUILayout.Window(
                0x9051,
                win,
                panel,
                "Weapon pose editor   (F7 close, F8 mouse to game)",
                new GUILayoutOption[0]);
            GUI.matrix = m;
        }

        static void Panel(int id)
        {
            var l = Runtime.live.TryGetValue(player, out var x) ? x : Runtime.Update(player);
            if (l == null)
            {
                GUILayout.Label("no gun");
                GUI.DragWindow();
                return;
            }

            var gunName = Runtime.GunName(player) ?? l.tpl;
            GUILayout.Label($"<b>{gunName}</b>   {l.tpl}");

            // animator layers: click one to edit it
            GUILayout.Label("Playing (click a layer to edit its state):");
            foreach (var(layer, state, t, w)in l.layers)
            {
                var mine = EditLayer(l).layer == layer;
                string text = null;
                try
                {
                    text = Anim?.GetLayerName(layer);
                }
                catch
                {
                }

                if (GUILayout.Toggle(mine, $"  {text ?? "L" + layer}: {state}   t {t:0.00}   w {w:0.00}", "button") && !mine)
                    editLayer = layer;
            }

            if (editLayer >= 0 && GUILayout.Button("Back to the Hands layer"))
                editLayer = -1;

            GUILayout.BeginHorizontal();
            var fz = GUILayout.Toggle(freeze, "Freeze", "button");
            if (fz != freeze)
                SetFreeze(fz);
            var p3 = GUILayout.Toggle(pov3, "3P pose", "button");
            if (p3 != pov3)
            {
                pov3 = p3;
                player.PointOfView = p3 ? EPointOfView.ThirdPerson : savedPov;
            }

            green = GUILayout.Toggle(green, "Green", "button");
            lit = GUILayout.Toggle(lit, "Light", "button");
            hud = GUILayout.Toggle(hud, "HUD", "button");
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            Clip.On = GUILayout.Toggle(Clip.On, "Clipping", "button");
            if (Clip.On)
                Clip.Body = GUILayout.Toggle(Clip.Body, Clip.Body ? "Hands + arms + torso" : "Hands only", "button");
            if (Clip.On)
                Clip.Debug = GUILayout.Toggle(Clip.Debug, "Show tested points", "button");
            GUILayout.EndHorizontal();
            if (Clip.On)
            {
                GUILayout.Label($"<color=#ff00ff>hand inside gun</color> {Clip.handIn} of {Clip.handVerts} points, deepest {Clip.handMax:0.0} mm"
                    + (Clip.Body ? $"   <color=#ffe600>arm/torso</color> {Clip.bodyIn}, deepest {Clip.bodyMax:0.0} mm" : ""));
                GUILayout.BeginHorizontal();
                Clip.Enclosed = GUILayout.Toggle(Clip.Enclosed, "Gun inside hand (cyan)", "button");
                if (Clip.Enclosed)
                    GUILayout.Label($"<color=#00ffff>{Clip.gunIn} faces, deepest {Clip.gunMax:0.0} mm</color>");
                GUILayout.EndHorizontal();
                foreach (var(what, mm, part)in Clip.worstList.Take(5))
                    GUILayout.Label($"   {what}: {mm:0.0} mm into {part}");
                if (Clip.Trig >= 0f)
                    GUILayout.Label($"   R index to trigger: {Clip.Trig:0.0} mm");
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

            // camera
            GUILayout.BeginHorizontal();
            for (var i = 0; i < views.Length; i++)
                if (GUILayout.Toggle(view == i, views[i], "button") && view != i)
                    ViewPreset(i);
            GUILayout.EndHorizontal();
            if (view != 0)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label("look at", GUILayout.Width(50));
                for (var i = 0; i < 3; i++)
                    if (GUILayout.Toggle(Focus == i, focusLabels[i], "button") && Focus != i)
                    {
                        Focus = i;
                        if (i > 0 && dist > 0.6f)
                            dist = 0.45f;
                    }

                GUILayout.EndHorizontal();
                Row("orbit", ref yaw, -180f, 180f);
                Row("pitch", ref pitch, -89f, 89f);
                Row("dist", ref dist, 0.3f, 4f);
                Row("height", ref height, 0.2f, 2f);
                Row("fov", ref fov, 10f, 80f);
            }

            // actions on the gun (the game's own controller calls)
            var fc = Runtime.Firearm(player);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Aim"))
                Try(() => fc.SetAim(!fc.IsAiming));
            if (GUILayout.Button("Inspect"))
                Try(() => fc.ExamineWeapon());
            if (GUILayout.Button("Mag"))
                Try(() => fc.CheckAmmo());
            if (GUILayout.Button("Chamber"))
                Try(() => fc.CheckChamber());
            if (GUILayout.Button("Mode"))
                Try(() => fc.CheckFireMode());
            if (GUILayout.Button("Reload"))
                PlayAnim("reload");
            GUILayout.EndHorizontal();

            // what is edited
            GUILayout.Space(4);
            GUILayout.BeginHorizontal();
            if (GUILayout.Toggle(scope == 0, "Whole gun", "button"))
                scope = 0;
            if (GUILayout.Toggle(scope == 1, "This state", "button"))
                scope = 1;
            GUI.enabled = scope == 1;
            keyed = GUILayout.Toggle(keyed, keyed ? "Key at t" : "Constant", "button");
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            GUILayout.Label("Editing: " + StateKey(l) + (scope == 1 && keyed ? $" @ {EditLayer(l).t:0.000}" : ""));
            GUILayout.BeginHorizontal();
            for (var i = 0; i < 6; i++)
                if (GUILayout.Toggle(part == Poses.Parts[i], partLabels[i], "button"))
                    part = Poses.Parts[i];
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            for (var i = 6; i < partLabels.Length; i++)
                if (GUILayout.Toggle(part == Poses.Parts[i], partLabels[i], "button"))
                    part = Poses.Parts[i];
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label("step", GUILayout.Width(40));
            for (var i = 0; i < Steps.Length; i++)
                if (GUILayout.Toggle(step == i, Steps[i] + (part.EndsWith("weight") ? "" : " mm/°"), "button"))
                    step = i;
            GUILayout.EndHorizontal();

            var cur = Current(l, false) ?? (part.EndsWith("weight") ? new Xf
            {
                p = new[]
                {
                    1f,
                    0f,
                    0f
                }
            }

            : new Xf());
            var vals = cur.Clone();
            var changed = false;
            if (part.EndsWith("weight"))
                changed |= Axis("weight", ref vals.p[0], 0f, 1f, 0.05f * Steps[step]);
            else if (part.EndsWith("open"))
            {
                changed |= Axis("fingers (deg)", ref vals.p[0], -10f, 30f, Steps[step]);
                changed |= Axis("thumb + (deg)", ref vals.p[1], -20f, 40f, Steps[step]);
            }
            else
            {
                var rng = part.StartsWith("gun") ? 60f : 120f;
                var grip = part.EndsWith("grip"); // the hand's own axes, not the gun's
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
                dst.p = vals.p;
                dst.r = vals.r;
            }

            // automatic fit of a hand's offset in the edited scope (freeze first)
            GUILayout.BeginHorizontal();
            foreach (var(textHp, side, lab)in new[]
            {
                ("L_hand", 0, "Fit L hand to gun"),
                ("R_hand", 1, "Fit R hand to gun")
            }

            )
                if (GUILayout.Button(Fitter.Busy ? "fitting..." : lab) && !Fitter.Busy)
                {
                    Checkpoint();
                    var keep = part;
                    part = textHp;
                    var item = Current(l, true);
                    part = side == 0 ? "L_open" : "R_open";
                    Fitter.Open = Current(l, true);
                    part = keep;
                    Fitter.Start(item, side);
                }

            GUILayout.EndHorizontal();
            if (Fitter.last.Length > 0)
                GUILayout.Label(Fitter.last);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Hold this as reference"))
            {
                matchMsg = Matcher.Capture(player) ? "reference held (both hands)" : "no hands";
            }

            GUI.enabled = Matcher.Has && scope == 1;
            if (GUILayout.Button("Match state to reference"))
            {
                Checkpoint();
                var keep = part;
                var msgs = new List<string>();
                var gp0 = Poses.All.TryGetValue(l.tpl, out var gpp) ? gpp : null;
                foreach (var(textHp, side)in new[]
                {
                    ("L_hand", 0),
                    ("R_hand", 1)
                }

                )
                {
                    part = textHp;
                    var itemMx = Current(l, true);
                    var star = gp0 != null && gp0.states.TryGetValue("*", out var all) ? Poses.Eval(all, textHp, 0f) : null;
                    msgs.Add(Matcher.Apply(player, side, itemMx, star));
                }

                part = keep;
                matchMsg = string.Join("   ", msgs);
            }

            GUI.enabled = true;
            GUILayout.EndHorizontal();
            if (matchMsg.Length > 0)
                GUILayout.Label(matchMsg);

            // readouts
            GUILayout.Label($"Wrist to target:  L {l.err[0]:0} mm   R {l.err[1]:0} mm   IK weight L {l.weight[0]:0.00} R {l.weight[1]:0.00}");
            var keys = Poses.All.TryGetValue(l.tpl, out var gunPose) && gunPose.states.TryGetValue(StateKey(l), out var keysKs)
                ? keysKs
                : null;
            if (keys != null && keys.Count > 0)
            {
                GUILayout.Label("Keys: " + string.Join("  ", keys.Select(k => k.t.ToString("0.000"))));
                if (freeze)
                {
                    GUILayout.BeginHorizontal();
                    foreach (var k in keys)
                        if (GUILayout.Button(k.t.ToString("0.00")))
                        {
                            scrub = k.t;
                        }

                    GUILayout.EndHorizontal();
                }
            }

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Reset part"))
            {
                Checkpoint();
                var itemD = Current(l, false);
                if (itemD != null)
                {
                    itemD.p = part.EndsWith("weight") ? new[]
                    {
                        1f,
                        0f,
                        0f
                    }

                    : new float[3];
                    itemD.r = new float[3];
                    if (part.EndsWith("weight"))
                        RemovePart(l);
                }
            }

            if (GUILayout.Button("Delete key") && keys != null)
            {
                Checkpoint();
                var key = KeyAt(l, keys);
                if (key != null)
                    keys.Remove(key);
            }

            if (GUILayout.Button("Undo (" + undo.Count + ")"))
                Undo();
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Copy state"))
                GUIUtility.systemCopyBuffer = keys != null ? J.Write(keys) : "[]";
            if (GUILayout.Button("Paste state"))
                Try(() =>
                {
                    var pasted = J.Read<List<Key>>(GUIUtility.systemCopyBuffer);
                    if (pasted == null)
                        return;
                    Checkpoint();
                    Current(l, true);
                    Poses.All[l.tpl].states[StateKey(l)] = pasted;
                });
            if (GUILayout.Button("Revert"))
            {
                Poses.Load();
                undo.Clear();
                dirty = false;
                status = "reloaded poses.json";
            }

            if (GUILayout.Button(dirty ? "<b>Save</b>" : "Save"))
                Try(() =>
                {
                    Poses.Save();
                    dirty = false;
                    status = "saved " + DateTime.Now.ToString("HH:mm:ss");
                });
            GUILayout.EndHorizontal();
            if (status.Length > 0)
                GUILayout.Label(status);
            GUI.DragWindow();
        }

        static Key KeyAt(Live l, List<Key> keys)
        {
            if (!keyed || scope == 0)
                return keys.FirstOrDefault();
            var t = EditLayer(l).t;
            return keys.FirstOrDefault(k => Mathf.Abs(k.t - t) < 0.005f);
        }

        static void RemovePart(Live l)
        {
            if (!Poses.All.TryGetValue(l.tpl, out var gunPose) || !gunPose.states.TryGetValue(StateKey(l), out var keys))
                return;
            KeyAt(l, keys)?.parts.Remove(part);
        }

        static void Try(Action a)
        {
            try
            {
                a();
                status = "";
            }
            catch (Exception error)
            {
                status = error.GetType().Name + ": " + error.Message;
            }
        }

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
            if (GUILayout.Button("-", GUILayout.Width(26)))
                v -= st;
            v = GUILayout.HorizontalSlider(v, lo, hi, GUILayout.Width(190));
            if (GUILayout.Button("+", GUILayout.Width(26)))
                v += st;
            var key = part + label;
            var shown = v.ToString("0.##");
            if (!fields.TryGetValue(key, out var txt)
                || (float.TryParse(
                    txt,
                    System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out var tv)
                    && tv != v
                    && GUI.GetNameOfFocusedControl() != key))
                txt = shown;
            GUI.SetNextControlName(key);
            txt = GUILayout.TextField(txt, GUILayout.Width(60));
            fields[key] = txt;
            if (GUI.GetNameOfFocusedControl() == key
                && float.TryParse(
                    txt,
                    System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out var typed))
                v = typed;
            GUILayout.EndHorizontal();
            v = (float)Math.Round(v, 2);
            return v != old;
        }

        // ------------------------------------------------------------------ dev hooks (selftest)
        public static void DevSet(string p, int sc, bool k)
        {
            part = p;
            scope = sc;
            keyed = k;
        }

        // hand animations played on the animator alone (no items move): the reload has no other way in without a spare mag
        static float reloadOff;
        public static void PlayAnim(string what)
        {
            var firearmsAnimator = player?.HandsAnimator?.TryCast<FirearmsAnimator>();
            if (firearmsAnimator == null)
            {
                status = "no firearm animator";
                return;
            }

            switch (what)
            {
                case "reload":
                    firearmsAnimator.SetCanReload(true);
                    firearmsAnimator.SetMagInWeapon(true);
                    firearmsAnimator.Reload(0, 0, false);
                    reloadOff = Time.time + 0.3f;
                    break;
                case "look":
                    firearmsAnimator.LookTrigger();
                    break;
                case "ammo":
                    firearmsAnimator.CheckAmmo();
                    break;
                case "chamber":
                    firearmsAnimator.CheckChamber();
                    break;
                case "mode":
                    firearmsAnimator.TriggerFiremodeCheck();
                    break;
                case "idle":
                    firearmsAnimator.Idle();
                    break;
            }
        }

        public static void DevCam(float[] v)
        {
            yaw = v[0];
            pitch = v[1];
            dist = v[2];
            height = v[3];
            fov = v[4];
        }

        public static void DevFreeze(bool on, float t)
        {
            SetFreeze(on);
            scrub = t;
        }

        public static void DevView(int v, bool g, bool third)
        {
            ViewPreset(v);
            green = g;
            if (third != pov3)
            {
                pov3 = third;
                player.PointOfView = third ? EPointOfView.ThirdPerson : savedPov;
            }
        }
    }

    // ------------------------------------------------------------------------------------------------ hold matching
    // Capture: the hand targets on screen (both hands, in the gun's frame) as the reference hold. Apply: the edited
    // state's hand offset changed so that state's targets land on the reference (FIRE matched to idle: no jump after a
    // shot). Position is exact; the turn is solved for the offset's euler order (gun-frame pre-turn of the game's own
    // target turn, summed with the whole-gun offset).
    public static class Matcher
    {
        public static bool Has;
        static readonly Vector3[] refPos = new Vector3[2];
        static readonly Quaternion[] refRot = new Quaternion[2];

        public static bool Capture(Player p)
        {
            var limbs = Runtime.LimbsOf(p);
            var transform = Runtime.Frame(p);
            if (limbs == null || transform == null || limbs.Length < 2)
                return false;
            var inv = Quaternion.Inverse(transform.rotation);
            for (var i = 0; i < 2; i++)
            {
                refPos[i] = inv * (limbs[i].solver.IKPosition - transform.position);
                refRot[i] = inv * limbs[i].solver.IKRotation;
            }

            Has = true;
            return true;
        }

        // x: the state's offset for this hand (changed in place); star: the whole-gun offset for it (or null)
        public static string Apply(Player p, int side, Xf x, Xf star)
        {
            if (!Has)
                return "no reference held";
            var limbs = Runtime.LimbsOf(p);
            var transform = Runtime.Frame(p);
            if (!Runtime.live.TryGetValue(p, out var liveL) || limbs == null || transform == null)
                return "no gun";
            var inv = Quaternion.Inverse(transform.rotation);
            var cur = inv * (limbs[side].solver.IKPosition - transform.position);
            var d = (refPos[side] - cur) * 1000f; // bone frame (x right, -y forward, z up) to the editor's x right, y up, z forward
            var before = d.magnitude;
            x.p[0] += d.x;
            x.p[1] += d.z;
            x.p[2] += -d.y;
            var raw = inv * liveL.rawRot[side];
            var q = refRot[side] * Quaternion.Inverse(raw);
            var sr = star != null ? star.r : new float[3];
            var e = Solve(q, new Vector3(sr[0] + x.r[0], sr[1] + x.r[1], sr[2] + x.r[2]));
            x.r[0] = e.x - sr[0];
            x.r[1] = e.y - sr[1];
            x.r[2] = e.z - sr[2];
            for (var i = 0; i < 3; i++)
            {
                x.p[i] = (float)Math.Round(x.p[i], 1);
                x.r[i] = (float)Math.Round(x.r[i], 2);
            }

            return $"{(side == 0 ? "L" : "R")} matched: was {before:0.0} mm off; offset p ({x.p[0]:0.0}, {x.p[1]:0.0}, {x.p[2]:0.0}) r ({x.r[0]:0.00}, {x.r[1]:0.00}, {x.r[2]:0.00})";
        }

        static Vector3 Err(Vector3 e, Quaternion q)
        {
            var d = Runtime.LocalRot(new Xf { r = new[] { e.x, e.y, e.z } }) * Quaternion.Inverse(q);
            d.ToAngleAxis(out var a, out var ax);
            if (a > 180f)
                a -= 360f;
            return float.IsNaN(ax.x) ? Vector3.zero : ax * a;
        }

        // Gauss-Newton on the turn error (degrees), numeric Jacobian
        public static Vector3 Solve(Quaternion q, Vector3 e)
        {
            for (var it = 0; it < 30; it++)
            {
                var r = Err(e, q);
                if (r.magnitude < 0.01f)
                    break;
                const float h = 0.01f;
                var c0 = (Err(e + new Vector3(h, 0, 0), q) - r) / h;
                var c1 = (Err(e + new Vector3(0, h, 0), q) - r) / h;
                var c2 = (Err(e + new Vector3(0, 0, h), q) - r) / h;
                var det = Vector3.Dot(c0, Vector3.Cross(c1, c2));
                if (Mathf.Abs(det) < 1e-8f)
                    break;
                // solve [c0 c1 c2] s = -r (Cramer)
                var nr = -r;
                var s0 = Vector3.Dot(nr, Vector3.Cross(c1, c2)) / det;
                var s1 = Vector3.Dot(c0, Vector3.Cross(nr, c2)) / det;
                var s2 = Vector3.Dot(c0, Vector3.Cross(c1, nr)) / det;
                var step = new Vector3(s0, s1, s2);
                if (step.magnitude > 20f)
                    step = step.normalized * 20f;
                e += step;
            }

            return e;
        }
    }

    // ------------------------------------------------------------------------------------------------ hand fit
    // Moves and turns one hand's offset (coordinate descent over x, y, z, pitch, yaw, roll, steps 6 to 0.75 mm or degrees,
    // within a range of the start) to the least clipping that keeps the hand on the gun, measured by the clipping check
    // each step: cost = (hand points' penetration energy) / 20 + 3 (deepest gun face in the hand - Tol)^2
    // + 30 (gap - 1 mm)^2. A hand more than 12 mm off the gun (reaching for a magazine) is left alone. Freeze the
    // animation first: a moving pose makes the measurements noise.
    public static class Fitter
    {
        public static System.Collections.IEnumerator job;
        public static string last = "";
        public static bool Busy => job != null;

        public static void Tick()
        {
            if (job == null)
                return;
            var ok = false;
            try
            {
                ok = job.MoveNext();
            }
            catch (Exception error)
            {
                Once.Log("fit", error);
            }

            if (!ok)
            {
                job = null;
                Runtime.NoEase = false;
                Clip.Every = false;
                Clip.FitSide = -1;
                Open = null;
            }
        }

        static float Sq(float x) => x * x;
        public static float Cost(int side)
            => Clip.penE[side] / 20f + 0.3f * Clip.gunE[side] + 30f * Sq(Mathf.Max(0f, Clip.gapS[side] - 1f));
        // the smallest change wins among equal fits: 0.05 per mm^2 and 0.1 per degree^2 away from the start
        static float Pull(Xf x, Xf s0)
        {
            float a = 0f, b = 0f;
            for (var i = 0; i < 3; i++)
            {
                a += Sq(x.p[i] - s0.p[i]);
                b += Sq(x.r[i] - s0.r[i]);
            }

            if (Open != null)
                b += Sq(Open.p[0] - open0) + Sq(Open.p[1] - thumb0);
            return 0.05f * a + 0.1f * b;
        }

        public static bool Trigger; // the fit also keeps the right index finger on the trigger: 5 (reach - 2 mm)^2
        public static Xf Open; // when set, the fit also searches this hand's finger opening (0 to 25 degrees)
        public static void Start(Xf x, int side, float mm = 30f, float deg = 20f, Action<string> report = null)
            => job = Run(x, side, mm, deg, report);
        static float TrigCost(int side) => Trigger && side == 1 && Clip.Trig >= 0f ? 5f * Sq(Mathf.Max(0f, Clip.Trig - 2f)) : 0f;

        static float open0, thumb0;
        static System.Collections.IEnumerator Run(Xf x, int side, float mm, float deg, Action<string> report)
        {
            open0 = Open != null ? Open.p[0] : 0f;
            thumb0 = Open != null ? Open.p[1] : 0f;
            var wasOn = Clip.On;
            Runtime.NoEase = true;
            Clip.Every = true;
            Clip.On = true;
            Clip.FitSide = side;
            for (var i = 0; i < 4; i++)
                yield return null;
            var hn = side == 0 ? "L" : "R";
            var start = x.Clone();
            yield return null;
            yield return null;
            float c0 = Cost(side) + TrigCost(side),
                h0 = Clip.handMaxS[side],
                k0 = Clip.gunMaxS[side],
                g0 = Clip.gapS[side],
                tr0 = Clip.Trig;
            if (g0 > 12f)
            {
                last = $"{hn} hand is {g0:0} mm or more off the gun: not fitted";
                report?.Invoke(last);
                Clip.On = wasOn;
                yield break;
            }

            if (c0 < 10f && !(Trigger && side == 1))
            {
                last = $"{hn} hand clean (cost {c0:0.0}, in gun {h0:0.0} mm, gun in hand {k0:0.0} mm): not fitted";
                report?.Invoke(last);
                Clip.On = wasOn;
                yield break;
            }

            var best = c0;
            foreach (var st in new[]
            {
                6f,
                2.5f,
                1f
            }

            )
                for (var it = 0; it < 5; it++)
                {
                    var improved = false;
                    for (var dim = 0; dim < (Open != null ? 8 : 6); dim++)
                        foreach (var dir in new[]
                        {
                            1f,
                            -1f
                        }

                        )
                        {
                            var arr = dim < 3 ? x.p : dim < 6 ? x.r : Open.p;
                            var j = dim < 6 ? dim % 3 : dim - 6;
                            var old = arr[j];
                            var nv = dim < 6
                                ? Mathf.Clamp(
                                    old + dir * st,
                                    (dim < 3 ? start.p : start.r)[j] - (dim < 3 ? mm : deg),
                                    (dim < 3 ? start.p : start.r)[j] + (dim < 3 ? mm : deg))
                                : Mathf.Clamp(old + dir * st, 0f, dim == 6 ? 25f : 30f);
                            if (Mathf.Abs(nv - old) < 1e-4f)
                                continue;
                            arr[j] = nv;
                            yield return null;
                            yield return null;
                            yield return null;
                            var c = Cost(side) + Pull(x, start) + TrigCost(side);
                            if (c < best - 0.01f)
                            {
                                best = c;
                                improved = true;
                                break;
                            }

                            arr[j] = old;
                        }

                    if (!improved)
                        break;
                }

            var kept = c0 - best < Mathf.Max(5f, 0.15f * c0) && !(Trigger && side == 1 && tr0 > 4f);
            if (kept)
            {
                for (var i = 0; i < 3; i++)
                {
                    x.p[i] = start.p[i];
                    x.r[i] = start.r[i];
                }

                if (Open != null)
                {
                    Open.p[0] = open0;
                    Open.p[1] = thumb0;
                }
            }

            for (var i = 0; i < 3; i++)
            {
                x.p[i] = (float)Math.Round(x.p[i], 1);
                x.r[i] = (float)Math.Round(x.r[i], 1);
            }

            for (var i = 0; i < 5; i++)
                yield return null;
            var worse = false;
            if (!kept && Cost(side) + TrigCost(side) > c0 - 1f)
            {
                worse = true;
                for (var i = 0; i < 3; i++)
                {
                    x.p[i] = start.p[i];
                    x.r[i] = start.r[i];
                }

                if (Open != null)
                {
                    Open.p[0] = open0;
                    Open.p[1] = thumb0;
                }

                for (var i = 0; i < 5; i++)
                    yield return null;
            }

            last = (kept ? "(gain under 15%: kept) " : worse ? "(no better once settled: reverted) " : "")
                + $"{hn} hand fit: cost {c0:0.0} -> {Cost(side):0.0}; hand in gun {h0:0.0} -> {Clip.handMaxS[side]:0.0} mm, gun in hand {k0:0.0} -> {Clip.gunMaxS[side]:0.0} mm, gap {g0:0.0} -> {Clip.gapS[side]:0.0} mm{(Trigger && side == 1 ? $", trigger {tr0:0.0} -> {Clip.Trig:0.0} mm" : "")}; offset p ({x.p[0]:0.0}, {x.p[1]:0.0}, {x.p[2]:0.0}) r ({x.r[0]:0.0}, {x.r[1]:0.0}, {x.r[2]:0.0})"
                + (Open != null ? $" open {Open.p[0]:0.0} thumb +{Open.p[1]:0.0}" : "");
            if (Open != null)
            {
                Open.p[0] = (float)Math.Round(Open.p[0], 1);
                Open.p[1] = (float)Math.Round(Open.p[1], 1);
            }

            report?.Invoke(last);
            Clip.On = wasOn;
        }
    }

    // ------------------------------------------------------------------------------------------------ clipping check
    // Where the body is inside the gun, seen from any side. Each gun part is voxelized once, in its own space: a cell is
    // inside when at least two of three axis-parallel parity rays agree (an open mesh such as a lens quad then fills
    // nothing), and each inside cell keeps its distance to the surface. Each frame the visible body mesh is skinned on the
    // CPU (bone weights and bind poses: the sum the GPU does) and every vertex is looked up in the parts' grids. Triangles
    // with a vertex inside are drawn over everything: magenta on the hands, yellow on the arms and torso, stronger the
    // deeper. Contact shallower than Min (skin resting on a surface) is not marked.
    public static class Clip
    {
        public static bool On, Body = true; // Body: arms and torso too (yellow); off: hands only
        public static bool Debug; // draw every tested vertex (checks that the CPU skinning sits on the mesh)
        public static bool Flip; // unused (older dev scripts)
        public static float Min = 1.5f; // mm
        public static int handIn, bodyIn, handVerts, bodyVerts, gunIn;
        public static float gunMax;
        public static bool Enclosed = true; // also gun surface inside a hand (cyan): a guard or rail passing through a finger
        public static bool Every; // gun-inside-hand every frame (the fitter), not every third
        public static int FitSide = -1; // the fitter's hand: only its grid is built, at 1.8 mm, and arm/torso points are skipped
        public static float Tol = 2f; // mm of penetration a fit accepts (the vanilla M4A1's grip hand sits 5-8 mm in)
        // per hand (0 left, 1 right): penetration energy (sum over points of (depth - Tol)^2), deepest point, deepest gun
        // face inside the hand, and the smallest gap between the hand and the gun (0 when touching or inside)
        public static readonly float[] penE = new float[2], handMaxS = new float[2], gunMaxS = new float[2], gapS = new float[2];
        public static readonly float[] gunE = new float[2]; // sum over gun faces inside the hand: area (cm2) x (depth - Tol)^2
        public static float handMax, bodyMax;
        public static string Worst = "";
        // mm from the right index finger to the gun's trigger (its parts named *trigger*, as boxes); -1: no trigger part
        public static float Trig = -1f;
        public static Vector3 TrigTip, TrigAt; // the index point nearest the trigger and the trigger box point nearest it (world)
        public static readonly List<(string what, float mm, string part)> worstList = new List<(string, float, string)>();
        public static void Relog()
        {
            logged = false;
        }

        static bool logged;
        public static void Stop()
        {
        }

        // ---------------------------------------------------------------- gun parts: voxel grids with depth
        class Vox
        {
            public Vector3 min;
            public float cell;
            public int nx, ny, nz;
            public ushort[] d; // d: depth in thirds of a cell, 0 outside
            public Vector3[] v;
            public int[] t; // the mesh's own positions and triangles
            public ushort[] o; // outside cells: distance to the nearest inside cell, thirds of a cell (null: not kept)
            public float Gap(Vector3 p) => o == null ? Margin : Mathf.Clamp(-Signed(p), 0f, Margin);
            // signed distance at a cell centre, in thirds of a cell: + inside, - outside, the surface half a cell from the
            // last inside centre; beyond the grid far outside
            float S(int x, int y, int z)
            {
                if (x < 0 || y < 0 || z < 0 || x >= nx || y >= ny || z >= nz)
                    return -1000f;
                var i = (z * ny + y) * nx + x;
                if (d[i] > 0)
                    return d[i] - 1.5f;
                return o != null ? 1.5f - o[i] : -1.5f;
            }

            // trilinear between the eight cell centres around p (metres)
            public float Signed(Vector3 p)
            {
                var fx = (p.x - min.x) / cell - 0.5f;
                var fy = (p.y - min.y) / cell - 0.5f;
                var fz = (p.z - min.z) / cell - 0.5f;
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
        const float Margin = 0.008f; // gun grids reach this far past the mesh: gaps up to 8 mm are measured

        static Vox Voxelize(Mesh m)
        {
            var t0 = Time.realtimeSinceStartup;
            if (!Geometry(m, out var v, out var t) || v.Length == 0 || t.Length == 0)
                return null;
            var b = m.bounds;
            var big = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
            b.Expand(2f * Margin);
            var vox = Build(v, t, b, Mathf.Max(big / 320f, 0.0005f), true);
            vox.v = v;
            vox.t = t;
            var inside = 0;
            foreach (var x in vox.d)
                if (x > 0)
                    inside++;
            Plugin.Log.LogInfo($"clip: voxelized {m.name} ({t.Length / 3} tris) {vox.nx}x{vox.ny}x{vox.nz} cells of {vox.cell * 1000f:0.00} mm, {inside} inside, {(Time.realtimeSinceStartup - t0) * 1000f:0} ms");
            return vox;
        }

        // inside: at least two of three axis-parallel parity rays agree; d: chamfer distance to the nearest outside cell
        static byte[] votesBuf = new byte[0];
        static List<float>[] colsBuf = new List<float>[0];
        // reuse: a grid rebuilt every frame (a hand) keeps its arrays
        static Vox Build(Vector3[] v, int[] t, Bounds b, float cell, bool outside = false, Vox reuse = null)
        {
            var ext = b.size;
            int nx, ny, nz;
            while (true)
            {
                nx = (int)(ext.x / cell) + 3;
                ny = (int)(ext.y / cell) + 3;
                nz = (int)(ext.z / cell) + 3;
                if ((long)nx * ny * nz <= 3000000)
                    break;
                cell *= 1.25f;
            }

            var vox = reuse ?? new Vox();
            vox.min = b.min - Vector3.one * cell;
            vox.cell = cell;
            vox.nx = nx;
            vox.ny = ny;
            vox.nz = nz;
            var N = nx * ny * nz;
            if (votesBuf.Length < N)
                votesBuf = new byte[N];
            else
                Array.Clear(votesBuf, 0, N);
            var votes = votesBuf;
            int[] n =
            {
                nx,
                ny,
                nz
            };
            const float J = 0.0137f, J2 = 0.0291f; // rays off the cell centres: never exactly through a vertex or an edge
            var c = new int[3];
            for (var ax = 0; ax < 3; ax++)
            {
                int ua = (ax + 1) % 3, va = (ax + 2) % 3;
                int nu = n[ua], nv = n[va], na = n[ax];
                if (colsBuf.Length < nu * nv)
                    Array.Resize(ref colsBuf, nu * nv);
                for (var k = 0; k < nu * nv; k++)
                    colsBuf[k]?.Clear();
                var cols = colsBuf;
                for (var i = 0; i + 2 < t.Length; i += 3)
                {
                    var p0 = (v[t[i]] - vox.min) / cell;
                    var p1 = (v[t[i + 1]] - vox.min) / cell;
                    var p2 = (v[t[i + 2]] - vox.min) / cell;
                    float u0 = p0[ua], u1 = p1[ua], u2 = p2[ua], v0 = p0[va], v1 = p1[va], v2 = p2[va];
                    var den = (v1 - v2) * (u0 - u2) + (u2 - u1) * (v0 - v2);
                    if (Mathf.Abs(den) < 1e-9f)
                        continue; // edge-on to this axis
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
                            if (l0 < 0f || l1 < 0f || l2 < 0f)
                                continue;
                            var a = l0 * p0[ax] + l1 * p1[ax] + l2 * p2[ax];
                            var k = iu * nv + iv;
                            (cols[k] ?? (cols[k] = new List<float>())).Add(a);
                        }
                }

                for (var iu = 0; iu < nu; iu++)
                    for (var iv = 0; iv < nv; iv++)
                    {
                        var hits = cols[iu * nv + iv];
                        if (hits == null || hits.Count < 2)
                            continue;
                        hits.Sort();
                        var h = 0;
                        c[ua] = iu;
                        c[va] = iv;
                        for (var ia = 0; ia < na; ia++)
                        {
                            var centre = ia + 0.5f;
                            while (h < hits.Count && hits[h] < centre)
                                h++;
                            if ((h & 1) == 1)
                            {
                                c[ax] = ia;
                                votes[(c[2] * ny + c[1]) * nx + c[0]]++;
                            }
                        }
                    }
            }

            // depth: chamfer 3-4-5 distance to the nearest outside cell, two passes
            var d = reuse != null && reuse.d != null && reuse.d.Length >= N ? reuse.d : new ushort[N];
            if (d == reuse?.d)
                Array.Clear(d, 0, N);
            var inside = 0;
            for (var i = 0; i < N; i++)
                if (votes[i] >= 2)
                {
                    d[i] = 60000;
                    inside++;
                }

            if (outside)
                inside += Enclose(d, nx, ny, nz);
            Chamfer(d, nx, ny, nz, 0);
            if (outside)
            {
                var od = new ushort[N];
                for (var i = 0; i < N; i++)
                    od[i] = d[i] > 0 ? (ushort)0 : (ushort)60000;
                Chamfer(od, nx, ny, nz, 60000);
                vox.o = od;
            }

            vox.d = d;
            return vox;
        }

        // cells outside by parity but walled in along at least 5 of the 6 axis directions become inside
        static int Enclose(ushort[] d, int nx, int ny, int nz)
        {
            var N = nx * ny * nz;
            var hits = new byte[N];
            int[] n =
            {
                nx,
                ny,
                nz
            };
            int[] st =
            {
                1,
                nx,
                nx * ny
            };
            for (var ax = 0; ax < 3; ax++)
            {
                int ua = (ax + 1) % 3, va = (ax + 2) % 3;
                for (var iu = 0; iu < n[ua]; iu++)
                    for (var iv = 0; iv < n[va]; iv++)
                    {
                        var b0 = iu * st[ua] + iv * st[va];
                        var seen = false;
                        for (var k = 0; k < n[ax]; k++)
                        {
                            var i = b0 + k * st[ax];
                            if (d[i] > 0)
                                seen = true;
                            else if (seen)
                                hits[i]++;
                        }

                        seen = false;
                        for (var k = n[ax] - 1; k >= 0; k--)
                        {
                            var i = b0 + k * st[ax];
                            if (d[i] > 0)
                                seen = true;
                            else if (seen)
                                hits[i]++;
                        }
                    }
            }

            var added = 0;
            for (var i = 0; i < N; i++)
                if (d[i] == 0 && hits[i] >= 5)
                {
                    d[i] = 60000;
                    added++;
                }

            return added;
        }

        // positions and triangles: from the mesh when it is readable, else read back from its GPU buffers (the game's and
        // the mods' gun meshes are not readable)
        static bool Geometry(Mesh m, out Vector3[] v, out int[] t)
        {
            v = null;
            t = null;
            if (m.isReadable)
            {
                v = m.vertices.ToArray();
                t = m.triangles.ToArray();
                return true;
            }

            try
            {
                var vertexAttributeDescriptor = m.GetVertexAttributes().FirstOrDefault(a => a.attribute
                    == UnityEngine.Rendering.VertexAttribute.Position);
                if (vertexAttributeDescriptor.format != UnityEngine.Rendering.VertexAttributeFormat.Float32
                    || vertexAttributeDescriptor.dimension < 3)
                {
                    Plugin.Log.LogInfo($"clip: mesh {m.name}: positions are {vertexAttributeDescriptor.format} x{vertexAttributeDescriptor.dimension}: left out");
                    return false;
                }

                var off = m.GetVertexAttributeOffset(UnityEngine.Rendering.VertexAttribute.Position);
                var stride = m.GetVertexBufferStride(vertexAttributeDescriptor.stream);
                var n = m.vertexCount;
                var rawIl = new Il2CppStructArray<byte>(stride * n); // the game's own array: a managed one would be copied in, not filled
                using (var graphicsBuffer = m.GetVertexBuffer(vertexAttributeDescriptor.stream))
                {
                    if (graphicsBuffer == null)
                    {
                        Plugin.Log.LogInfo($"clip: mesh {m.name}: no vertex buffer");
                        return false;
                    }

                    graphicsBuffer.GetData(rawIl.Cast<Il2CppSystem.Array>(), 0, 0, rawIl.Length);
                }

                var raw = rawIl.ToArray();
                v = new Vector3[n];
                for (var i = 0; i < n; i++)
                {
                    var o = i * stride + off;
                    v[i] = new Vector3(
                        BitConverter.ToSingle(raw, o),
                        BitConverter.ToSingle(raw, o + 4),
                        BitConverter.ToSingle(raw, o + 8));
                }

                var wide = m.indexFormat == UnityEngine.Rendering.IndexFormat.UInt32;
                var tl = new List<int>();
                using (var graphicsBufferIb = m.GetIndexBuffer())
                {
                    if (graphicsBufferIb == null)
                    {
                        Plugin.Log.LogInfo($"clip: mesh {m.name}: no index buffer");
                        return false;
                    }

                    var irIl = new Il2CppStructArray<byte>(graphicsBufferIb.count * graphicsBufferIb.stride);
                    graphicsBufferIb.GetData(irIl.Cast<Il2CppSystem.Array>(), 0, 0, irIl.Length);
                    var ir = irIl.ToArray();
                    for (var sm = 0; sm < m.subMeshCount; sm++)
                    {
                        var subMeshDescriptor = m.GetSubMesh(sm);
                        if (subMeshDescriptor.topology != MeshTopology.Triangles)
                            continue;
                        for (var i = 0; i < subMeshDescriptor.indexCount; i++)
                        {
                            var at = subMeshDescriptor.indexStart + i;
                            var ix = wide ? BitConverter.ToInt32(ir, at * 4) : BitConverter.ToUInt16(ir, at * 2);
                            tl.Add(ix + subMeshDescriptor.baseVertex);
                        }
                    }
                }

                t = tl.ToArray();
                var bad = t.Count(x => x < 0 || x >= n);
                if (bad > 0)
                {
                    Plugin.Log.LogInfo($"clip: mesh {m.name}: {bad} indices out of range: left out");
                    return false;
                }

                return true;
            }
            catch (Exception error)
            {
                Plugin.Log.LogInfo($"clip: mesh {m.name}: GPU read failed: {error.Message}");
                return false;
            }
        }

        // chamfer 3-4-5 distance, two passes: each nonzero cell becomes its distance to the nearest zero cell (beyond the
        // grid counts as edge)
        static List<(int dx, int dy, int dz, int w)> fw;
        static void Chamfer(ushort[] d, int nx, int ny, int nz, int edge)
        {
            if (fw == null)
            {
                fw = new List<(int, int, int, int)>();
                for (var dz = -1; dz <= 1; dz++)
                    for (var dy = -1; dy <= 1; dy++)
                        for (var dx = -1; dx <= 1; dx++)
                        {
                            var before = dz < 0 || (dz == 0 && (dy < 0 || (dy == 0 && dx < 0)));
                            if (!before)
                                continue;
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
                            if (d[i] == 0)
                                continue;
                            int best = d[i];
                            foreach (var(dx, dy, dz, w)in fw)
                            {
                                int X = x + dx * sg, Y = y + dy * sg, Z = z + dz * sg;
                                var q = (X < 0 || Y < 0 || Z < 0 || X >= nx || Y >= ny || Z >= nz)
                                    ? edge
                                    : d[(Z * ny + Y) * nx + X];
                                if (q + w < best)
                                    best = q + w;
                            }

                            d[i] = (ushort)Mathf.Min(best, 60000);
                        }
                    }
                }
            }
        }

        static Vox VoxOf(Mesh m)
        {
            if (m == null)
                return null;
            if (!vox.TryGetValue(m, out var voxG))
                vox[m] = voxG = Voxelize(m);
            return voxG;
        }

        static bool Usable(Renderer r, HashSet<Renderer> lodHidden)
        {
            if (r == null || !r.enabled || !r.gameObject.activeInHierarchy || lodHidden.Contains(r))
                return false;
            if (Skinned(r, out var skinnedMeshRenderer))
                return skinnedMeshRenderer.sharedMesh != null && skinnedMeshRenderer.sharedMesh.vertexCount >= 12;
            var meshFilter = r.GetComponent<MeshFilter>();
            return r.TryCast<MeshRenderer>() != null
                && meshFilter != null
                && meshFilter.sharedMesh != null
                && meshFilter.sharedMesh.vertexCount >= 12;
        }

        static bool Skinned(Renderer r, out SkinnedMeshRenderer sk) => (sk = r.TryCast<SkinnedMeshRenderer>()) != null;
        static Mesh MeshOf(Renderer r)
            => Skinned(r, out var skinnedMeshRenderer) ? skinnedMeshRenderer.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh;

        static HashSet<Renderer> LodHidden(Transform root)
        {
            var hide = new HashSet<Renderer>(ById<Renderer>.Cmp);
            foreach (var lodGroup in root.GetComponentsInChildren<LODGroup>(true))
            {
                var lods = lodGroup.GetLODs();
                for (var i = 1; i < lods.Length; i++)
                    foreach (var renderer in lods[i].renderers)
                        if (renderer != null)
                            hide.Add(renderer);
            }

            return hide;
        }

        // the gun's parts on screen: effects (muzzle jet and flash, shells, smoke) and LOD copies left out, one mesh at
        // one place once
        public static List<Renderer> Gun(Player p)
        {
            var transformW = Runtime.Frame(p);
            if (transformW == null)
                return new List<Renderer>();
            var hide = LodHidden(transformW);
            var res = new List<Renderer>();
            var seen = new List<(Mesh m, Matrix4x4 at)>();
            foreach (var renderer in transformW.GetComponentsInChildren<Renderer>(true))
            {
                if (!Usable(renderer, hide))
                    continue;
                var nameN = renderer.name.ToLowerInvariant();
                if (nameN.Contains("jet") || nameN.Contains("flash") || nameN.Contains("shell") || nameN.Contains("smoke"))
                    continue;
                var lod = System.Text.RegularExpressions.Regex.Match(nameN, @"lod(\d)");
                if (lod.Success && lod.Groups[1].Value != "0")
                    continue;
                var m = MeshOf(renderer);
                var at = renderer.transform.localToWorldMatrix;
                if (seen.Any(x => x.m == m && (x.at.GetColumn(3) - at.GetColumn(3)).sqrMagnitude < 1e-6f))
                    continue;
                seen.Add((m, at));
                res.Add(renderer);
            }

            return res;
        }

        static List<Renderer> Drawn(EFT.Visual.LoddedSkin skin)
        {
            var res = new List<Renderer>();
            var enumerator = skin.GetRenderers()?.GetEnumerator();
            if (enumerator == null)
                return res;
            var step = enumerator.Cast<Il2CppSystem.Collections.IEnumerator>();
            while (step.MoveNext())
                if (enumerator.Current != null)
                    res.Add(enumerator.Current);
            return res;
        }

        // the body meshes on screen: the hands skin (first person) and the top (third person: the game switches the hands
        // skin off there and the top's own hands show), the LOD drawn of each
        public static List<SkinnedMeshRenderer> Subjects(Player p)
        {
            var res = new List<SkinnedMeshRenderer>();
            var skins = p.PlayerBody?.BodySkins;
            if (skins == null)
                return res;
            foreach (var bp in new[]
            {
                EBodyModelPart.Body,
                EBodyModelPart.Hands
            }

            )
            {
                if (!skins.ContainsKey(bp) || skins[bp] == null)
                    continue;
                var renderers = Drawn(skins[bp]);
                var renderer = renderers.FirstOrDefault(x => x.enabled && x.gameObject.activeInHierarchy && x.isVisible)
                    ?? renderers.FirstOrDefault(x => x.enabled && x.gameObject.activeInHierarchy);
                if (renderer != null && Skinned(renderer, out var skinnedMeshRenderer) && skinnedMeshRenderer.sharedMesh != null)
                    res.Add(skinnedMeshRenderer);
            }

            return res;
        }

        // ---------------------------------------------------------------- body: CPU skinning
        class Skin
        {
            public Mesh mesh;
            public Vector3[] rest;
            public BoneWeight[] bw;
            public Matrix4x4[] bind;
            public int[] tris;
            public bool[] hand;
            public int[] side;
            public int[][] handTris;
            public string[] label;
            public Vector3[] world;
            public float[] depth;
            public int[] part;
            public bool[] tested;
            public Matrix4x4[] M;
        }

        static readonly Dictionary<SkinnedMeshRenderer, Skin> skins = new Dictionary<SkinnedMeshRenderer, Skin>(ById<SkinnedMeshRenderer>.Cmp);

        static Skin SkinOf(SkinnedMeshRenderer sk)
        {
            if (skins.TryGetValue(sk, out var skin) && skin != null && skin.mesh == sk.sharedMesh)
                return skin;
            var meshM = sk.sharedMesh;
            if (!meshM.isReadable)
            {
                Plugin.Log.LogInfo($"clip: body mesh {meshM.name} is not readable");
                skins[sk] = null;
                return null;
            }

            var bones = sk.bones;
            skin = new Skin
            {
                mesh = meshM,
                rest = meshM.vertices.ToArray(),
                bw = meshM.boneWeights.ToArray(),
                bind = meshM.bindposes.ToArray(),
                tris = meshM.triangles.ToArray()
            };
            var nv = skin.rest.Length;
            if (skin.bw.Length != nv || skin.bind.Length != bones.Length)
            {
                Plugin.Log.LogInfo($"clip: body mesh {meshM.name}: {skin.bw.Length} weights, {skin.bind.Length} bind poses, {bones.Length} bones: left out");
                skins[sk] = null;
                return null;
            }

            skin.hand = new bool[nv];
            skin.side = new int[nv];
            skin.label = new string[nv];
            skin.world = new Vector3[nv];
            skin.depth = new float[nv];
            skin.part = new int[nv];
            skin.tested = new bool[nv];
            skin.M = new Matrix4x4[bones.Length];
            var names = new Dictionary<string, int>();
            for (var i = 0; i < nv; i++)
            {
                var bi = skin.bw[i].boneIndex0;
                var text = bi >= 0 && bi < bones.Length && bones[bi] != null ? bones[bi].name : "?";
                skin.hand[i] = IsHand(text);
                skin.side[i] = !skin.hand[i] ? -1 : text.Contains("HumanL") ? 0 : text.Contains("HumanR") ? 1 : -1;
                skin.label[i] = Label(text);
                names[text] = names.TryGetValue(text, out var k) ? k + 1 : 1;
            }

            skin.handTris = new int[2][];
            for (var sd = 0; sd < 2; sd++)
            {
                var l = new List<int>();
                for (var i = 0; i + 2 < skin.tris.Length; i += 3)
                    if (skin.side[skin.tris[i]] == sd && skin.side[skin.tris[i + 1]] == sd && skin.side[skin.tris[i + 2]] == sd)
                    {
                        l.Add(skin.tris[i]);
                        l.Add(skin.tris[i + 1]);
                        l.Add(skin.tris[i + 2]);
                    }

                skin.handTris[sd] = l.ToArray();
            }

            Plugin.Log.LogInfo($"clip: body mesh {meshM.name}: hand triangles L {skin.handTris[0].Length / 3}, R {skin.handTris[1].Length / 3}");
            Plugin.Log.LogInfo($"clip: body mesh {meshM.name} {nv} verts; main bones: "
                + string.Join(
                    ", ",
                    names.OrderByDescending(x => x.Value).Select(x => $"{x.Key} ({x.Value}{(IsHand(x.Key) ? " hand" : "")})")));
            skins[sk] = skin;
            return skin;
        }

        static bool IsHand(string bone)
        {
            var text = bone.ToLowerInvariant();
            return text.Contains("digit")
                || text.Contains("palm")
                || text.Contains("finger")
                || (text.Contains("hand") && !text.Contains("forearm"));
        }

        static string Label(string bone)
        {
            var side = bone.Contains("HumanL") ? "L " : bone.Contains("HumanR") ? "R " : "";
            var text = bone.ToLowerInvariant();
            var match = System.Text.RegularExpressions.Regex.Match(text, @"digit(\d)");
            if (match.Success)
                return side + new[]
                {
                    "digit",
                    "thumb",
                    "index",
                    "middle",
                    "ring",
                    "little",
                    "digit",
                    "digit",
                    "digit",
                    "digit"
                }[match.Groups[1].Value[0] - '0'];
            if (text.Contains("palm"))
                return side + "palm";
            if (text.Contains("forearm"))
                return side + "forearm";
            if (text.Contains("upperarm"))
                return side + "upper arm";
            return bone.Replace("Base Human", "");
        }

        // ---------------------------------------------------------------- per frame
        static Material mat;
        static readonly List<SkinnedMeshRenderer> lastSubjects = new List<SkinnedMeshRenderer>();

        public static void Run(Camera c, Player p)
        {
            if (!On || p == null)
                return;
            var gun = Gun(p);
            var parts = new List<(Renderer r, Vox g, Matrix4x4 inv, float scale, Bounds b)>();
            var all = new Bounds();
            var any = false;
            foreach (var r in gun)
            {
                if (Skinned(r, out _))
                    continue;
                var g = VoxOf(MeshOf(r));
                if (g == null)
                    continue;
                var b = r.bounds;
                b.Expand(2f * Margin);
                var sc = r.transform.lossyScale;
                parts.Add((
                    r,
                    g,
                    r.transform.worldToLocalMatrix,
                    Mathf.Max(Mathf.Abs(sc.x), Mathf.Max(Mathf.Abs(sc.y), Mathf.Abs(sc.z))),
                    b));
                if (any)
                    all.Encapsulate(b);
                else
                {
                    all = b;
                    any = true;
                }
            }

            var subjects = Subjects(p);
            if (!logged)
            {
                logged = true;
                Plugin.Log.LogInfo($"clip: gun parts {parts.Count} of {gun.Count}: "
                    + string.Join(", ", parts.Select(x => x.r.name))
                    + "; body: "
                    + string.Join(", ", subjects.Select(x => x.name)));
            }

            handIn = bodyIn = handVerts = bodyVerts = 0;
            handMax = bodyMax = 0f;
            for (var sd = 0; sd < 2; sd++)
            {
                penE[sd] = 0f;
                handMaxS[sd] = 0f;
                gapS[sd] = 999f;
            }

            var rawB = parts.Select(x => x.r.bounds).ToArray();
            float BoxGap(Vector3 w)
            {
                var m = float.MaxValue;
                foreach (var rb in rawB)
                    m = Mathf.Min(m, Mathf.Sqrt(rb.SqrDistance(w)) * 1000f);
                return m;
            }

            var worst = new Dictionary<string, (float mm, string part)>();
            lastSubjects.Clear();
            foreach (var skinnedMeshRenderer in subjects)
            {
                var skin = SkinOf(skinnedMeshRenderer);
                if (skin == null)
                    continue;
                lastSubjects.Add(skinnedMeshRenderer);
                var bones = skinnedMeshRenderer.bones;
                for (var i = 0; i < bones.Length; i++)
                    skin.M[i] = bones[i] != null ? bones[i].localToWorldMatrix * skin.bind[i] : Matrix4x4.identity;
                for (var i = 0; i < skin.rest.Length; i++)
                {
                    skin.depth[i] = 0f;
                    skin.part[i] = -1;
                    skin.tested[i] = skin.hand[i] || (Body && FitSide < 0);
                    var boneWeight = skin.bw[i];
                    var r0 = skin.rest[i];
                    var wp = skin.M[boneWeight.boneIndex0].MultiplyPoint3x4(r0) * boneWeight.weight0;
                    if (boneWeight.weight1 > 0f)
                        wp += skin.M[boneWeight.boneIndex1].MultiplyPoint3x4(r0) * boneWeight.weight1;
                    if (boneWeight.weight2 > 0f)
                        wp += skin.M[boneWeight.boneIndex2].MultiplyPoint3x4(r0) * boneWeight.weight2;
                    if (boneWeight.weight3 > 0f)
                        wp += skin.M[boneWeight.boneIndex3].MultiplyPoint3x4(r0) * boneWeight.weight3;
                    skin.world[i] = wp;
                    if (!skin.tested[i])
                        continue;
                    if (skin.hand[i])
                        handVerts++;
                    else
                        bodyVerts++;
                    if (!any || !all.Contains(wp))
                    {
                        if (any && skin.side[i] >= 0)
                        {
                            var far = BoxGap(wp);
                            if (far < gapS[skin.side[i]])
                                gapS[skin.side[i]] = far;
                        }

                        continue;
                    }

                    var sdv = skin.side[i];
                    var gap = Margin * 1000f;
                    for (var k = 0; k < parts.Count; k++)
                    {
                        if (!parts[k].b.Contains(wp))
                            continue;
                        var lp = parts[k].inv.MultiplyPoint3x4(wp);
                        var dd = parts[k].g.Depth(lp) * parts[k].scale * 1000f;
                        if (dd > skin.depth[i])
                        {
                            skin.depth[i] = dd;
                            skin.part[i] = k;
                        }

                        if (sdv >= 0)
                            gap = Mathf.Min(gap, dd > 0f ? 0f : parts[k].g.Gap(lp) * parts[k].scale * 1000f);
                    }

                    var dep = skin.depth[i];
                    if (sdv >= 0)
                    {
                        if (gap >= Margin * 1000f - 0.01f)
                            gap = Mathf.Max(gap, BoxGap(wp));
                        if (gap < gapS[sdv])
                            gapS[sdv] = gap;
                        if (dep > Tol)
                            penE[sdv] += (dep - Tol) * (dep - Tol);
                        if (dep > handMaxS[sdv])
                            handMaxS[sdv] = dep;
                    }

                    if (dep < Min)
                        continue;
                    if (skin.hand[i])
                    {
                        handIn++;
                        if (dep > handMax)
                            handMax = dep;
                    }
                    else
                    {
                        bodyIn++;
                        if (dep > bodyMax)
                            bodyMax = dep;
                    }

                    var pn = parts[skin.part[i]].r.name;
                    if (!worst.TryGetValue(skin.label[i], out var entry) || entry.mm < dep)
                        worst[skin.label[i]] = (dep, pn);
                }
            }

            if (Enclosed && (Every || tick++ % 3 == 0 || Time.frameCount - lastGunIn > 10))
            {
                lastGunIn = Time.frameCount;
                GunInHands(parts, gunWorst);
            }

            if (!Enclosed)
            {
                cyan.Clear();
                gunIn = 0;
                gunMax = 0f;
                gunWorst.Clear();
            }

            foreach (var pair in gunWorst)
                worst[pair.Key] = pair.Value;
            // trigger reach (any gun part named *trigger*, its bounds; 0 inside)
            Trig = -1f;
            var trigs = parts.Where(x => x.r.name.ToLowerInvariant().Contains("trigger")
                && !x.r.name.ToLowerInvariant().Contains("group")).ToList();
            if (trigs.Count > 0)
            {
                var best = float.MaxValue;
                foreach (var skinnedMeshRenderer in lastSubjects)
                {
                    var skin = skins[skinnedMeshRenderer];
                    for (var i = 0; i < skin.rest.Length; i++)
                    {
                        if (skin.label[i] != "R index")
                            continue;
                        foreach (var entryTp in trigs)
                        {
                            var tb = entryTp.r.bounds;
                            var box = Mathf.Sqrt(tb.SqrDistance(skin.world[i])) * 1000f;
                            var dd = box;
                            if (box < Margin * 1000f)
                                dd = Mathf.Max(0f, -entryTp.g.Signed(entryTp.inv.MultiplyPoint3x4(skin.world[i])))
                                    * entryTp.scale
                                    * 1000f;
                            if (dd < best)
                            {
                                best = dd;
                                TrigTip = skin.world[i];
                                TrigAt = tb.ClosestPoint(skin.world[i]);
                            }
                        }
                    }
                }

                if (best < float.MaxValue)
                    Trig = best;
            }

            worstList.Clear();
            foreach (var pair in worst.OrderByDescending(x => x.Value.mm))
                worstList.Add((pair.Key, pair.Value.mm, pair.Value.part));
            Worst = string.Join("; ", worstList.Take(8).Select(x => $"{x.what} {x.mm:0.0} mm in {x.part}"));
            DrawMarks();
        }

        // meshdump: every gun part and the skinned body meshes of the last checked frame, in the gun's frame (mm, the
        // weapon bone's own axes: x right, y back, z up), plus the IK targets, for offline views, slices and fits
        public static string PendingDump, DumpResult;
        static string PathOf(Transform t)
        {
            var text = t.name;
            for (var transform = t.parent; transform != null && text.Length < 400; transform = transform.parent)
                text = transform.name + "/" + text;
            return text;
        }

        public static string Dump(Player p, string path)
        {
            var transformW = Runtime.Frame(p);
            if (transformW == null)
                return "no gun";
            var fr = transformW.rotation;
            var fp = transformW.position;
            var ifr = Quaternion.Inverse(fr);
            float[] P(Vector3 world)
            {
                var q = ifr * (world - fp) * 1000f;
                return new[]
                {
                    q.x,
                    q.y,
                    q.z
                };
            }

            float[] PL(Vector3 local)
            {
                var q = local * 1000f;
                return new[]
                {
                    q.x,
                    q.y,
                    q.z
                };
            }

            float[] Q(Quaternion world)
            {
                var q = ifr * world;
                return new[]
                {
                    q.x,
                    q.y,
                    q.z,
                    q.w
                };
            }

            float[] X(Xf x) => x == null ? null : new[]
            {
                x.p[0],
                x.p[1],
                x.p[2],
                x.r[0],
                x.r[1],
                x.r[2]
            };
            Runtime.live.TryGetValue(p, out var liveL);
            var limbs = Runtime.LimbsOf(p);
            var hands = new List<object>();
            for (var i = 0; i < 2 && limbs != null && i < limbs.Length; i++)
            {
                var ikSolverLimb = limbs[i].solver;
                var text = i == 0 ? "L_hand" : "R_hand";
                Xf now = null, star = null;
                liveL?.now.TryGetValue(text, out now);
                liveL?.star.TryGetValue(text, out star);
                var bones = new Dictionary<string, float[]>();
                foreach (var textBn in new[]
                {
                    "Palm",
                    "Digit11",
                    "Digit12",
                    "Digit13",
                    "Digit21",
                    "Digit22",
                    "Digit23",
                    "Digit31",
                    "Digit32",
                    "Digit33",
                    "Digit41",
                    "Digit51"
                }

                )
                {
                    var transformB = PoseEditor.Bone("Base Human" + (i == 0 ? "L" : "R") + textBn);
                    if (transformB != null)
                        bones[textBn] = P(transformB.position);
                }

                hands.Add(new
                {
                    side = i == 0 ? "L" : "R",
                    raw_pos = liveL != null ? PL(liveL.rawPos[i]) : null,
                    raw_rot = liveL != null ? Q(liveL.rawRot[i]) : null,
                    target_pos = P(ikSolverLimb.IKPosition),
                    target_rot = Q(ikSolverLimb.IKRotation),
                    hand_pos = P(ikSolverLimb.bone3.transform.position),
                    hand_rot = Q(ikSolverLimb.bone3.transform.rotation),
                    elbow = P(ikSolverLimb.bone2.transform.position),
                    shoulder = P(ikSolverLimb.bone1.transform.position),
                    offset = X(now),
                    star = X(star),
                    fade = liveL?.fade[i] ?? 1f,
                    bones,
                    bend_goal = liveL != null ? PL(liveL.elbowRawG[i]) : null,
                    elbow_offset = liveL != null && liveL.now.TryGetValue(i == 0 ? "L_elbow" : "R_elbow", out var item)
                        ? X(item)
                        : null
                });
            }

            var slots = new List<object>();
            foreach (var transformT in transformW.GetComponentsInChildren<Transform>(true))
                if (transformT.name.StartsWith("mod_") || transformT.name.ToLowerInvariant().Contains("trigger"))
                    slots.Add(new
                    {
                        name = transformT.name,
                        pos = P(transformT.position),
                        active = transformT.gameObject.activeInHierarchy
                    });
            var meshes = new List<(string name, int kind, Vector3[] v, int[] t, int[] lab)>();
            var labels = new List<string>();
            foreach (var renderer in Gun(p))
            {
                if (Skinned(renderer, out _))
                    continue;
                var vox = VoxOf(MeshOf(renderer));
                if (vox?.v == null)
                    continue;
                var M = renderer.transform.localToWorldMatrix;
                var slot = renderer.transform;
                while (slot != null && slot != transformW && !slot.name.StartsWith("mod_"))
                    slot = slot.parent;
                meshes.Add((
                    (slot != null && slot != transformW ? slot.name + "/" : "") + renderer.name,
                    0,
                    vox.v.Select(x => M.MultiplyPoint3x4(x)).ToArray(),
                    vox.t,
                    null));
            }

            foreach (var skinnedMeshRenderer in lastSubjects)
            {
                var skin = skins[skinnedMeshRenderer];
                var bns = skinnedMeshRenderer.bones;
                var Mx = new Matrix4x4[bns.Length];
                for (var i = 0; i < bns.Length; i++)
                    Mx[i] = bns[i] != null ? bns[i].localToWorldMatrix * skin.bind[i] : Matrix4x4.identity;
                var now = new Vector3[skin.rest.Length];
                for (var i = 0; i < now.Length; i++)
                {
                    var bw0 = skin.bw[i];
                    var r0 = skin.rest[i];
                    var wp = Mx[bw0.boneIndex0].MultiplyPoint3x4(r0) * bw0.weight0;
                    if (bw0.weight1 > 0f)
                        wp += Mx[bw0.boneIndex1].MultiplyPoint3x4(r0) * bw0.weight1;
                    if (bw0.weight2 > 0f)
                        wp += Mx[bw0.boneIndex2].MultiplyPoint3x4(r0) * bw0.weight2;
                    if (bw0.weight3 > 0f)
                        wp += Mx[bw0.boneIndex3].MultiplyPoint3x4(r0) * bw0.weight3;
                    now[i] = wp;
                }

                var lab = new int[skin.rest.Length];
                for (var i = 0; i < lab.Length; i++)
                {
                    var k = labels.IndexOf(skin.label[i]);
                    if (k < 0)
                    {
                        labels.Add(skin.label[i]);
                        k = labels.Count - 1;
                    }

                    lab[i] = k;
                }

                meshes.Add((skinnedMeshRenderer.name, 1, now, skin.tris, lab));
            }

            var skinBones = new List<object>();
            foreach (var skinnedMeshRenderer in lastSubjects)
                foreach (var transformB in skinnedMeshRenderer.bones)
                    if (transformB != null
                        && (transformB.name == "Base HumanLPalm"
                            || transformB.name == "Base HumanRPalm"
                            || transformB.name == "Base HumanLForearm1"
                            || transformB.name == "Base HumanRForearm1"))
                        skinBones.Add(new
                        {
                            mesh = skinnedMeshRenderer.name,
                            name = transformB.name,
                            pos = P(transformB.position),
                            id = transformB.GetInstanceID(),
                            path = PathOf(transformB)
                        });
            var ikBones = new List<object>();
            for (var i = 0; i < 2 && limbs != null && i < limbs.Length; i++)
                foreach (var transformB in new[]
                {
                    limbs[i].solver.bone1.transform,
                    limbs[i].solver.bone2.transform,
                    limbs[i].solver.bone3.transform
                }

                )
                    ikBones.Add(new
                    {
                        name = transformB.name,
                        pos = P(transformB.position),
                        id = transformB.GetInstanceID(),
                        path = PathOf(transformB)
                    });
            var allPalms = p.GetComponentsInChildren<Transform>(true)
                .Where(b => b.name == "Base HumanLPalm" || b.name == "Base HumanRPalm")
                .Select(b => new { name = b.name, pos = P(b.position), id = b.GetInstanceID(), path = PathOf(b) })
                .ToList();
            var h1 = Runtime.Update(p)?.layers.FirstOrDefault(x => x.layer == 1);
            var head = J.Write(new
            {
                tpl = Runtime.Tpl(p),
                state = h1?.state,
                t = h1?.t ?? 0f,
                pov = p.PointOfView.ToString(),
                skinBones,
                ikBones,
                allPalms,
                scale = new[] { transformW.lossyScale.x, transformW.lossyScale.y, transformW.lossyScale.z },
                hands,
                slots,
                labels,
                axes = "weapon bone frame, mm: x right, y back (forward is -y), z up"
            });
            using (var binaryWriter = new System.IO.BinaryWriter(System.IO.File.Create(path)))
            {
                binaryWriter.Write(System.Text.Encoding.ASCII.GetBytes("XPD1"));
                var hb = System.Text.Encoding.UTF8.GetBytes(head);
                binaryWriter.Write(hb.Length);
                binaryWriter.Write(hb);
                binaryWriter.Write(meshes.Count);
                foreach (var(name, kind, v, t, lab)in meshes)
                {
                    var nb = System.Text.Encoding.UTF8.GetBytes(name);
                    binaryWriter.Write(nb.Length);
                    binaryWriter.Write(nb);
                    binaryWriter.Write(kind);
                    binaryWriter.Write(v.Length);
                    foreach (var x in v)
                    {
                        var q = P(x);
                        binaryWriter.Write(q[0]);
                        binaryWriter.Write(q[1]);
                        binaryWriter.Write(q[2]);
                    }

                    binaryWriter.Write(t.Length);
                    foreach (var x in t)
                        binaryWriter.Write(x);
                    binaryWriter.Write(lab?.Length ?? 0);
                    if (lab != null)
                        foreach (var x in lab)
                            binaryWriter.Write(x);
                }

                // SKN1: per body mesh (in mesh order): bones (path, 4x4 in the gun frame: rotation and position relative to
                // the weapon bone, metres, the game's scale kept), then each vertex's four bone indices and weights
                binaryWriter.Write(System.Text.Encoding.ASCII.GetBytes("SKN1"));
                var Fm = Matrix4x4.TRS(fp, fr, Vector3.one).inverse;
                var mi = meshes.Count(x => x.kind == 0);
                binaryWriter.Write(lastSubjects.Count);
                foreach (var skinnedMeshRenderer in lastSubjects)
                {
                    var skin = skins[skinnedMeshRenderer];
                    binaryWriter.Write(mi++);
                    var bns = skinnedMeshRenderer.bones;
                    binaryWriter.Write(bns.Length);
                    foreach (var transformB in bns)
                    {
                        var nb = System.Text.Encoding.UTF8.GetBytes(transformB != null ? PathOf(transformB) : "");
                        binaryWriter.Write(nb.Length);
                        binaryWriter.Write(nb);
                        var m = transformB != null ? Fm * transformB.localToWorldMatrix : Matrix4x4.identity;
                        for (var r = 0; r < 4; r++)
                            for (var c = 0; c < 4; c++)
                                binaryWriter.Write(m[r, c]);
                    }

                    binaryWriter.Write(skin.bw.Length);
                    foreach (var x in skin.bw)
                    {
                        binaryWriter.Write(x.boneIndex0);
                        binaryWriter.Write(x.boneIndex1);
                        binaryWriter.Write(x.boneIndex2);
                        binaryWriter.Write(x.boneIndex3);
                        binaryWriter.Write(x.weight0);
                        binaryWriter.Write(x.weight1);
                        binaryWriter.Write(x.weight2);
                        binaryWriter.Write(x.weight3);
                    }
                }
            }

            return $"{meshes.Count} meshes ({meshes.Count(x => x.kind == 0)} gun parts)";
        }

        // ---------------------------------------------------------------- rec: every frame of an action, for offline review
        // rec <name> <s> writes selftest/poser_rec_<name>.bin: "XPR1", then chunks (4 ASCII tag, int32 payload bytes, payload):
        //   HEAD json | CHAN the ancestor chains' names | SKIN a body mesh, once | PART a gun part's mesh, when first drawn
        //   | MARK marker names | FRAM one frame (end of the player's LateUpdate: after IK and the finger fixes).
        // Matrices are 3 rows of 4 floats, world space in metres with the origin moved to the player's place at the start
        // (float precision). Strings are int32 length + UTF-8. Time is game time (rate <fps> makes every frame 1/fps of it).
        static System.IO.BinaryWriter recOut, recW;
        static System.IO.MemoryStream recMs;
        static float recEnd;
        static Vector3 recO;
        static Player recP;
        public static int RecFrames;
        public static string RecNote;
        public static bool Recording => recOut != null;

        static readonly HashSet<int> recParts = new HashSet<int>(),
            recBad = new HashSet<int>(),
            recSkins = new HashSet<int>(),
            recMarkIds = new HashSet<int>();
        static readonly Dictionary<Mesh, (Vector3[] v, int[] t)> recGeo = new Dictionary<Mesh, (Vector3[], int[])>(ById<Mesh>.Cmp);
        static readonly List<Transform> recMarks = new List<Transform>();
        static Transform[][] recChains = new Transform[0][];

        static (Vector3[] v, int[] t) GeoOf(Mesh m)
        {
            if (m == null)
                return (null, null);
            if (recGeo.TryGetValue(m, out var g))
                return g;
            if (vox.TryGetValue(m, out var voxVx) && voxVx?.v != null)
                g = (voxVx.v, voxVx.t);
            else if (!Geometry(m, out g.v, out g.t) || g.v == null || g.v.Length == 0)
                g = (null, null);
            recGeo[m] = g;
            return g;
        }

        static void WS(string s)
        {
            var x = System.Text.Encoding.UTF8.GetBytes(s ?? "");
            recW.Write(x.Length);
            recW.Write(x);
        }

        static void WM(Matrix4x4 m)
        {
            recW.Write(m.m00);
            recW.Write(m.m01);
            recW.Write(m.m02);
            recW.Write(m.m03 - recO.x);
            recW.Write(m.m10);
            recW.Write(m.m11);
            recW.Write(m.m12);
            recW.Write(m.m13 - recO.y);
            recW.Write(m.m20);
            recW.Write(m.m21);
            recW.Write(m.m22);
            recW.Write(m.m23 - recO.z);
        }

        static void WM(Transform t)
        {
            if (t != null)
                WM(t.localToWorldMatrix);
            else
                for (var i = 0; i < 12; i++)
                    recW.Write(0f);
        }

        static void WV(Vector3 v)
        {
            recW.Write(v.x);
            recW.Write(v.y);
            recW.Write(v.z);
        }

        static void WQ(Quaternion q)
        {
            recW.Write(q.x);
            recW.Write(q.y);
            recW.Write(q.z);
            recW.Write(q.w);
        }

        static void Chunk(string tag)
        {
            recW.Flush();
            recOut.Write(System.Text.Encoding.ASCII.GetBytes(tag));
            recOut.Write((int)recMs.Length);
            recOut.Write(recMs.GetBuffer(), 0, (int)recMs.Length);
            recMs.SetLength(0);
        }

        static Transform[] ChainOf(Transform t)
        {
            var transforms = new List<Transform>();
            for (var transform = t; transform != null && transforms.Count < 64; transform = transform.parent)
                transforms.Add(transform);
            return transforms.ToArray();
        }

        public static string RecStart(Player p, string path, float seconds)
        {
            RecStop();
            var transformW = Runtime.Frame(p);
            if (transformW == null)
                return "no gun";
            recP = p;
            recO = p.Transform.position;
            recEnd = Time.time + seconds;
            RecFrames = 0;
            RecNote = null;
            recParts.Clear();
            recBad.Clear();
            recSkins.Clear();
            recMarks.Clear();
            recMarkIds.Clear();
            recMs = new System.IO.MemoryStream(1 << 20);
            recW = new System.IO.BinaryWriter(recMs);
            recOut = new System.IO.BinaryWriter(new System.IO.FileStream(
                path,
                System.IO.FileMode.Create,
                System.IO.FileAccess.Write,
                System.IO.FileShare.Read,
                1 << 20));
            recOut.Write(System.Text.Encoding.ASCII.GetBytes("XPR1"));
            var firearmController = Runtime.Firearm(p);
            WS(J.Write(new
            {
                tpl = Runtime.Tpl(p),
                gun = Runtime.GunName(p),
                pov = p.PointOfView.ToString(),
                fixes = !Runtime.Off,
                inert = !Runtime.NoInert,
                rate = Time.captureFramerate,
                timeScale = Time.timeScale,
                weapon = PathOf(transformW),
                origin = new[] { recO.x, recO.y, recO.z },
                yaw = p.Rotation.x,
                pitch = p.Rotation.y,
                axes = "world metres minus origin; the weapon bone's own axes are x right, y back, z up"
            }));
            Chunk("HEAD");
            // chains: the weapon bone, each hand's IK bone and each palm of the body meshes, up to the scene root (the
            // first-person squash is a scale somewhere up there)
            var chains = new List<Transform[]>
            {
                ChainOf(transformW)
            };
            var limbs = Runtime.LimbsOf(p);
            for (var i = 0; i < 2; i++)
                chains.Add(limbs != null && i < limbs.Length && limbs[i]?.solver.bone3 != null
                    ? ChainOf(limbs[i].solver.bone3.transform)
                    : new Transform[0]);
            var subs = Subjects(p);
            foreach (var skinnedMeshRenderer in subs)
            {
                var palm = skinnedMeshRenderer.bones.FirstOrDefault(b => b != null && b.name == "Base HumanRPalm");
                chains.Add(palm != null ? ChainOf(palm) : new Transform[0]);
            }

            recChains = chains.ToArray();
            recW.Write(recChains.Length);
            foreach (var transforms in recChains)
            {
                recW.Write(transforms.Length);
                foreach (var transformT in transforms)
                {
                    recW.Write(transformT.GetInstanceID());
                    WS(transformT.name);
                }
            }

            Chunk("CHAN");
            // geometry read before the first frame: no hitch while recording
            foreach (var renderer in Gun(p))
                if (!Skinned(renderer, out _))
                    GeoOf(MeshOf(renderer));
            foreach (var skinnedMeshRenderer in subs)
                SkinOf(skinnedMeshRenderer);
            return null;
        }

        public static void RecStop()
        {
            try
            {
                recOut?.Flush();
                recOut?.Close();
            }
            catch (Exception error)
            {
                RecNote = "close: " + error.Message;
            }

            recOut = null;
            recW = null;
            recMs = null;
            recP = null;
        }

        public static void RecFrame(Player p)
        {
            if (recOut == null || p != recP)
                return;
            try
            {
                if (Time.time >= recEnd)
                {
                    RecStop();
                    return;
                }

                var transformW = Runtime.Frame(p);
                var root = p.PlayerBones?.Weapon_Root_Anim;
                if (transformW == null || root == null)
                {
                    RecNote = "the gun went away";
                    RecStop();
                    return;
                }

                var gun = Gun(p);
                var fresh = RecFrames == 0;
                var parts = new List<Renderer>();
                foreach (var renderer in gun)
                {
                    if (Skinned(renderer, out _))
                        continue;
                    var id = renderer.GetInstanceID();
                    if (recBad.Contains(id))
                        continue;
                    if (recParts.Contains(id))
                    {
                        parts.Add(renderer);
                        continue;
                    }

                    var meshM = MeshOf(renderer);
                    var geo = GeoOf(meshM);
                    if (geo.v == null)
                    {
                        recBad.Add(id);
                        continue;
                    }

                    recParts.Add(id);
                    parts.Add(renderer);
                    fresh = true;
                    var slot = renderer.transform;
                    while (slot != null && slot != transformW && !slot.name.StartsWith("mod_"))
                        slot = slot.parent;
                    recW.Write(id);
                    WS((slot != null && slot != transformW ? slot.name + "/" : "") + renderer.name);
                    WS(PathOf(renderer.transform));
                    WS(meshM.name);
                    recW.Write(geo.v.Length);
                    foreach (var x in geo.v)
                        WV(x);
                    recW.Write(geo.t.Length);
                    foreach (var x in geo.t)
                        recW.Write(x);
                    Chunk("PART");
                }

                var subs = new List<(SkinnedMeshRenderer sk, Skin s)>();
                foreach (var sk in Subjects(p))
                {
                    var s = SkinOf(sk);
                    if (s == null)
                        continue;
                    subs.Add((sk, s));
                    if (!recSkins.Add(sk.GetInstanceID()))
                        continue;
                    var bns = sk.bones;
                    recW.Write(sk.GetInstanceID());
                    WS(sk.name);
                    WS(s.mesh.name);
                    recW.Write(bns.Length);
                    for (var i = 0; i < bns.Length; i++)
                    {
                        WS(bns[i] != null ? PathOf(bns[i]) : "");
                        var bm = s.bind[i];
                        for (var r = 0; r < 4; r++)
                            for (var c = 0; c < 4; c++)
                                recW.Write(bm[r, c]);
                    }

                    recW.Write(s.rest.Length);
                    foreach (var x in s.rest)
                        WV(x);
                    foreach (var x in s.bw)
                    {
                        recW.Write(x.boneIndex0);
                        recW.Write(x.boneIndex1);
                        recW.Write(x.boneIndex2);
                        recW.Write(x.boneIndex3);
                        recW.Write(x.weight0);
                        recW.Write(x.weight1);
                        recW.Write(x.weight2);
                        recW.Write(x.weight3);
                    }

                    recW.Write(s.tris.Length);
                    foreach (var x in s.tris)
                        recW.Write(x);
                    var labels = new List<string>();
                    var lab = new int[s.rest.Length];
                    for (var i = 0; i < lab.Length; i++)
                    {
                        var k = labels.IndexOf(s.label[i]);
                        if (k < 0)
                        {
                            labels.Add(s.label[i]);
                            k = labels.Count - 1;
                        }

                        lab[i] = k;
                    }

                    recW.Write(labels.Count);
                    foreach (var x in labels)
                        WS(x);
                    foreach (var x in lab)
                        recW.Write(x);
                    Chunk("SKIN");
                }

                if (fresh)
                {
                    // markers (IK and hand marks, bend goals) and slot bones under the weapon root; listed again when a part
                    // appears
                    var add = new List<Transform>();
                    foreach (var transformT in root.GetComponentsInChildren<Transform>(true))
                    {
                        var nameN = transformT.name;
                        if (!(nameN.Contains("marker")
                            || nameN.StartsWith("Bend_Goal")
                            || nameN.StartsWith("mod_")
                            || nameN == "weapon"))
                            continue;
                        if (recMarkIds.Add(transformT.GetInstanceID()))
                            add.Add(transformT);
                    }

                    if (add.Count > 0)
                    {
                        recW.Write(add.Count);
                        foreach (var transformT in add)
                        {
                            recW.Write(transformT.GetInstanceID());
                            WS(transformT.name);
                            WS(PathOf(transformT));
                        }

                        Chunk("MARK");
                        recMarks.AddRange(add);
                    }
                }

                // ---- the frame
                recW.Write(Time.time);
                recW.Write(Time.unscaledTime);
                recW.Write(Time.deltaTime);
                recW.Write(Time.frameCount);
                WM(transformW);
                WM(root);
                var cam = Camera.main;
                recW.Write(cam != null);
                if (cam != null)
                {
                    WM(cam.transform);
                    recW.Write(cam.fieldOfView);
                    recW.Write(cam.aspect);
                }

                var animator = p.HandsAnimator?.Animator;
                var lays = new List<(int i, string st, float nt, float wt, bool loop, string nx, float nxt, float tau)>();
                if (animator != null)
                    for (var i = 0; i < animator.layerCount; i++)
                    {
                        var wt = i == 0 ? 1f : animator.GetLayerWeight(i);
                        if (wt < 0.001f)
                            continue;
                        var info = animator.GetCurrentAnimatorStateInfo(i);
                        string nx = null;
                        float nxt = 0f, tau = 0f;
                        bool tr = false;
                        try
                        {
                            tr = animator.IsInTransition(i);
                        }
                        catch
                        {
                        }

                        if (tr)
                        {
                            var infoWrapper = animator.GetNextAnimatorStateInfo(i);
                            nx = Runtime.StateNameOf(animator, infoWrapper);
                            nxt = infoWrapper.normalizedTime;
                            try
                            {
                                tau = Mathf.Clamp01(animator.GetTransitionNormalizedTime(i));
                            }
                            catch
                            {
                            }
                        }

                        lays.Add((i, Runtime.StateName(animator, i), info.normalizedTime, wt, info.loop, nx, nxt, tau));
                    }

                recW.Write(lays.Count);
                foreach (var x in lays)
                {
                    recW.Write(x.i);
                    WS(x.st);
                    recW.Write(x.nt);
                    recW.Write(x.wt);
                    recW.Write(x.loop);
                    WS(x.nx);
                    recW.Write(x.nxt);
                    recW.Write(x.tau);
                }

                var limbs = Runtime.LimbsOf(p);
                Runtime.live.TryGetValue(p, out var liveL);
                for (var i = 0; i < 2; i++)
                {
                    var has = limbs != null && i < limbs.Length && limbs[i] != null && limbs[i].solver.bone3 != null;
                    recW.Write(has);
                    if (!has)
                        continue;
                    var ikSolverLimb = limbs[i].solver;
                    WV(ikSolverLimb.IKPosition - recO);
                    WQ(ikSolverLimb.IKRotation);
                    recW.Write(ikSolverLimb.IKPositionWeight);
                    recW.Write(ikSolverLimb.IKRotationWeight);
                    WM(ikSolverLimb.bone1.transform);
                    WM(ikSolverLimb.bone2.transform);
                    WM(ikSolverLimb.bone3.transform);
                    recW.Write(liveL != null);
                    if (liveL != null)
                    {
                        WV(liveL.rawPos[i]);
                        WQ(liveL.rawRot[i]);
                        recW.Write(liveL.fade[i]);
                        WV(liveL.target[i] - recO);
                    }
                }

                recW.Write(recChains.Length);
                foreach (var transforms in recChains)
                {
                    recW.Write(transforms.Length);
                    foreach (var transformT in transforms)
                    {
                        WV(transformT != null ? transformT.localScale : Vector3.zero);
                        WM(transformT);
                    }
                }

                recW.Write(recMarks.Count);
                foreach (var transformT in recMarks)
                {
                    recW.Write(transformT != null ? transformT.GetInstanceID() : 0);
                    recW.Write(transformT != null && transformT.gameObject.activeInHierarchy);
                    WM(transformT);
                }

                recW.Write(parts.Count);
                foreach (var renderer in parts)
                {
                    recW.Write(renderer.GetInstanceID());
                    WM(renderer.transform);
                }

                recW.Write(subs.Count);
                foreach (var(skinnedMeshRenderer, skin)in subs)
                {
                    var bns = skinnedMeshRenderer.bones;
                    recW.Write(skinnedMeshRenderer.GetInstanceID());
                    recW.Write(bns.Length);
                    foreach (var transformB in bns)
                        WM(transformB);
                }

                Chunk("FRAM");
                RecFrames++;
            }
            catch (Exception error)
            {
                RecNote = error.ToString();
                Plugin.Log.LogError("poser rec: " + error);
                RecStop();
            }
        }

        static readonly List<Vector3> cyan = new List<Vector3>();
        static readonly List<float> cyanA = new List<float>();
        static readonly Dictionary<string, (float mm, string part)> gunWorst = new Dictionary<string, (float, string)>();
        static int tick, lastGunIn;
        static readonly Vox[] handVox = new Vox[2];
        static readonly Dictionary<Vox, (Vector3[] wv, float[] dv)> ptBuf = new Dictionary<Vox, (Vector3[], float[])>();

        // Each hand's closed surface (the triangles whose three corners are that hand's points) voxelized this frame at
        // 1.5 mm, and every gun triangle with a corner or its centre inside it deeper than Min marked: a trigger guard
        // through a finger is a thin wall with almost no finger point inside it, but the wall is inside the finger.
        static void GunInHands(
            List<(Renderer r, Vox g, Matrix4x4 inv, float scale, Bounds b)> parts,
            Dictionary<string, (float mm, string part)> worst)
        {
            cyan.Clear();
            cyanA.Clear();
            worst.Clear();
            gunIn = 0;
            gunMax = 0f;
            gunMaxS[0] = gunMaxS[1] = 0f;
            if (FitSide < 0)
                gunE[0] = gunE[1] = 0f;
            else
                gunE[FitSide] = 0f;
            foreach (var skinnedMeshRenderer in lastSubjects)
            {
                var skin = skins[skinnedMeshRenderer];
                for (var side = 0; side < 2; side++)
                {
                    var ht = skin.handTris[side];
                    if (ht == null || ht.Length < 90 || (FitSide >= 0 && side != FitSide))
                        continue;
                    var hb = new Bounds(skin.world[ht[0]], Vector3.zero);
                    foreach (var i in ht)
                        hb.Encapsulate(skin.world[i]);
                    hb.Expand(0.006f);
                    var vox = Build(
                        skin.world,
                        ht,
                        hb,
                        FitSide >= 0 ? 0.0018f : 0.0015f,
                        false,
                        handVox[side] ?? (handVox[side] = new Vox()));
                    foreach (var entry in parts)
                    {
                        if (!entry.b.Intersects(hb) || entry.g.v == null)
                            continue;
                        var voxG = entry.g;
                        var M = entry.r.transform.localToWorldMatrix;
                        var n = voxG.v.Length;
                        if (!ptBuf.TryGetValue(voxG, out var pb) || pb.wv.Length < n)
                            ptBuf[voxG] = pb = (new Vector3[n], new float[n]);
                        var wv = pb.wv;
                        var dv = pb.dv;
                        for (var i = 0; i < n; i++)
                        {
                            var w = M.MultiplyPoint3x4(voxG.v[i]);
                            wv[i] = w;
                            dv[i] = hb.Contains(w) ? vox.Depth(w) * 1000f : 0f;
                        }

                        for (var i = 0; i + 2 < voxG.t.Length; i += 3)
                        {
                            int a = voxG.t[i], b = voxG.t[i + 1], c = voxG.t[i + 2];
                            var cen = (wv[a] + wv[b] + wv[c]) / 3f;
                            var dc = hb.Contains(cen) ? vox.Depth(cen) * 1000f : 0f;
                            var dm = Mathf.Max(dc, Mathf.Max(dv[a], Mathf.Max(dv[b], dv[c])));
                            if (dm > Tol)
                                gunE[side] += Vector3.Cross(wv[b] - wv[a], wv[c] - wv[a]).magnitude
                                    * 5000f
                                    * (dm - Tol)
                                    * (dm - Tol);
                            if (dm < Min)
                                continue;
                            gunIn++;
                            if (dm > gunMax)
                                gunMax = dm;
                            if (dm > gunMaxS[side])
                                gunMaxS[side] = dm;
                            var key = (side == 0 ? "L" : "R") + " hand around";
                            if (!worst.TryGetValue(key, out var wv0) || wv0.mm < dm)
                                worst[key] = (dm, entry.r.name);
                            cyan.Add(wv[a]);
                            cyan.Add(wv[b]);
                            cyan.Add(wv[c]);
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
                var shader = Shader.Find("Hidden/Internal-Colored");
                if (shader == null)
                    return;
                mat = new Material(shader)
                {
                    hideFlags = HideFlags.HideAndDontSave
                };
                mat.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.Always);
                mat.SetInt("_ZWrite", 0);
                mat.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            }

            mat.SetPass(0);
            GL.PushMatrix();
            GL.Begin(GL.TRIANGLES);
            foreach (var skinnedMeshRenderer in lastSubjects)
            {
                var skin = skins[skinnedMeshRenderer];
                var t = skin.tris;
                for (var i = 0; i + 2 < t.Length; i += 3)
                {
                    int a = t[i], b = t[i + 1], cc = t[i + 2];
                    if (skin.depth[a] < Min && skin.depth[b] < Min && skin.depth[cc] < Min)
                        continue;
                    Mark(skin, a);
                    Mark(skin, b);
                    Mark(skin, cc);
                }
            }

            for (var i = 0; i + 2 < cyan.Count; i += 3)
            {
                GL.Color(new Color(0f, 1f, 1f, cyanA[i / 3]));
                GL.Vertex(cyan[i]);
                GL.Vertex(cyan[i + 1]);
                GL.Vertex(cyan[i + 2]);
            }

            GL.End();
            if (Debug)
            {
                GL.Begin(GL.LINES);
                foreach (var skinnedMeshRenderer in lastSubjects)
                {
                    var skin = skins[skinnedMeshRenderer];
                    for (var i = 0; i < skin.rest.Length; i += 2)
                    {
                        if (!skin.tested[i])
                            continue;
                        GL.Color(skin.depth[i] >= Min
                            ? Color.magenta
                            : skin.hand[i] ? new Color(0f, 1f, 1f, 0.8f) : new Color(1f, 1f, 1f, 0.35f));
                        var q = skin.world[i];
                        GL.Vertex(q - Vector3.up * 0.0015f);
                        GL.Vertex(q + Vector3.up * 0.0015f);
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
