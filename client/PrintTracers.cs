using System;
using Comfort.Common;
using EFT;
using EFT.Ballistics;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace XicarusPrinter;

// In SPT 5 yellow goes through the grenade renderer and green through the shot
// renderer. The game has already rejected unlit rounds before either call.
// We never change an ammo template or walk the list of active projectiles.
sealed class PrintingGreenTrace : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod()
        => AccessTools.Method(
            typeof(TracersLight),
            nameof(TracersLight.CreateShotTracer),
            new[] { typeof(Shot), typeof(Vector3), typeof(Vector3) });

    [PatchPrefix]
    static bool Prefix(TracersLight __instance, Shot __0) => !PrintTracers.TryDraw(__instance, __0);
}

sealed class PrintingYellowTrace : ModulePatch
{
    protected override System.Reflection.MethodBase GetTargetMethod()
        => AccessTools.Method(
            typeof(TracersLight),
            nameof(TracersLight.CreateGrenadeTracer),
            new[] { typeof(Shot), typeof(Vector3), typeof(Vector3) });

    [PatchPrefix]
    static bool Prefix(TracersLight __instance, Shot __0) => !PrintTracers.TryDraw(__instance, __0);
}

// This driver exists only on a mesh created for a matching tracer.
// When the last effect fades, its frame callback switches off until the next matched round.
public sealed class TraceFrames : MonoBehaviour
{
    public TraceFrames(IntPtr ptr) : base(ptr)
    {
    }

    void LateUpdate() => PrintTracers.EachFrame(this);
    void OnDestroy() => PrintTracers.Detach(this);
}

internal static class PrintTracers
{
    static bool installed, failed;
    static TraceFrames driver;
    static MongoID uraniumId, icarusId;
    static IntPtr world, renderer;
    static int frame, last;
    static Vector3 view;
    static BepInEx.Configuration.ConfigEntry<bool> enabled;

    internal static void Install(BepInEx.Configuration.ConfigFile config)
    {
        try
        {
            enabled = config.Bind(
                "Tracers",
                "Enabled",
                true,
                "Custom Uranium Glass and Icarus streaks. Off keeps the standard game tracers.");
            // A separate personal build can already be providing the effect.
            if (System.IO.File.Exists(System.IO.Path.Combine(
                BepInEx.Paths.PluginPath,
                "xicarus-rounds556",
                "xicarus-rounds556.dll"))
                || BepInEx.Unity.IL2CPP.IL2CPPChainloader.Instance.Plugins.ContainsKey("dev.xicarus.rounds556"))
            {
                Plugin.Log.LogWarning("Using the separate 5.56 tracer plugin. Integrated effects disabled.");
                return;
            }

            Il2CppInterop.Runtime.Injection.ClassInjector.RegisterTypeInIl2Cpp<TraceFrames>();
            uraniumId = new MongoID(UraniumTpl);
            icarusId = new MongoID(IcarusTpl);
            new PrintingGreenTrace().Enable();
            new PrintingYellowTrace().Enable();
            installed = true;
        }
        catch (Exception error)
        {
            Fail(error);
        }
    }

    internal static bool TryDraw(TracersLight source, Shot shot)
    {
        if (!installed || !enabled.Value || shot == null)
            return false;
        try
        {
            var ammo = shot.Ammo;
            if (ammo == null)
                return false;
            var tpl = ammo.TemplateId;
            bool green = tpl.Equals(uraniumId);
            if (!green && !tpl.Equals(icarusId))
                return false;
            var game = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance : null;
            if (game == null || source == null || !source.isActiveAndEnabled)
                return false;
            if (game.Pointer != world
                || renderer != source.Pointer
                || body == null
                || drawn == null
                || mesh == null
                || material == null)
            {
                Leave();
                var meshFilter = source._tracersMF;
                if (meshFilter == null)
                    return false;
                var from = meshFilter.GetComponent<MeshRenderer>();
                if (from == null || from.sharedMaterial == null || from.sharedMaterial.shader == null)
                    return false;
                Build(from.sharedMaterial);
                material.mainTexture = picture;
                body.layer = meshFilter.gameObject.layer;
                driver = body.AddComponent<TraceFrames>();
                if (driver == null)
                {
                    Leave();
                    return false;
                }

                world = game.Pointer;
                renderer = source.Pointer;
            }

            if (eye == null || !eye.isActiveAndEnabled)
                eye = Camera.main;
            if (eye == null)
                return false;
            if (frame != Time.frameCount)
            {
                frame = Time.frameCount;
                quads = 0;
                view = eye.transform.position;
            }

            int k = Find(shot.Pointer, shot.RandomSeed);
            if (k < 0 || quads + 2 > Quads)
                return false;
            if (!driver.enabled)
                driver.enabled = true;
            Look(shot, view, green, k);
            return true;
        }
        catch (Exception error)
        {
            Fail(error);
            return false;
        }
    }

    internal static void Detach(TraceFrames sender)
    {
        if (ReferenceEquals(driver, null) || sender.Pointer != driver.Pointer)
            return;
        body = null;
        Leave();
    }

    internal static void EachFrame(TraceFrames sender)
    {
        if (world == IntPtr.Zero || ReferenceEquals(driver, null) || sender.Pointer != driver.Pointer)
            return;
        try
        {
            if (!installed
                || !enabled.Value
                || !Singleton<GameWorld>.Instantiated
                || Singleton<GameWorld>.Instance == null
                || Singleton<GameWorld>.Instance.Pointer != world
                || drawn == null
                || mesh == null
                || eye == null
                || !eye.isActiveAndEnabled)
            {
                Leave();
                return;
            }

            if (frame != Time.frameCount)
                quads = 0;
            if (bitCount != 0)
                Bits(eye.transform.position, Time.deltaTime);
            if (quads == 0)
            {
                if (drawn.enabled)
                    drawn.enabled = false;
                if (bitCount == 0)
                    driver.enabled = false;
                return;
            }

            for (int i = quads * 4; i < last; i++)
                points[i] = Vector3.zero;
            last = quads * 4;
            mesh.vertices = points;
            mesh.colors = colors;
            mesh.uv = uvs;
            if (!drawn.enabled)
                drawn.enabled = true;
        }
        catch (Exception error)
        {
            Fail(error);
        }
    }

    static void Fail(Exception e)
    {
        installed = false;
        Leave();
        if (failed)
            return;
        failed = true;
        Plugin.Log.LogWarning("5.56 effects unavailable. Keeping native tracers. " + e);
    }

    static void Release(UnityEngine.Object resource)
    {
        try
        {
            if (resource != null)
                UnityEngine.Object.Destroy(resource);
        }
        catch
        {
        }
    }

    static void Leave()
    {
        driver = null;
        world = renderer = IntPtr.Zero;
        Release(body);
        Release(mesh);
        Release(material);
        Release(picture);
        mesh = null;
        material = null;
        picture = null;
        body = null;
        drawn = null;
        eye = null;
        uvs = null;
        points = null;
        colors = null;
        quads = last = bitCount = 0;
        frame = -1;
        Array.Clear(flights, 0, MaxShots);
    }

    static readonly Color Uranium = new(.95f, 1.9f, .28f),
        SparkHot = new(2.0f, 1.55f, .85f),
        Gold = new(2.0f, 1.45f, .72f),
        Ember = new(1.7f, .62f, .16f);
    const float UraniumFrom = .15f, UraniumFull = 60f, UraniumTime = .0085f; // how bright at the muzzle, meters to full, seconds of flight one streak covers
    const float IcarusTime = .0095f, Breaks = .66f, Dead = .44f; // speed left, as a part of the first speed
    const float Thin = .0021f, Least = .030f, EyeGap = 4f; // half width per meter of distance, least half width, no streak nearer than this

    const string UraniumTpl = "66b7a6ec1459d20d1be09d79", IcarusTpl = "d47f7afb9ce669ffa2f3fdb0";
    const int MaxShots = 48, MaxBits = 160, Quads = MaxShots + MaxBits;

    struct Flight
    {
        public IntPtr Shot;
        public int Seed, Frame, Embers;
        public float Phase;
        public bool Hit;
    }

    struct Bit
    {
        public Vector3 P, V;
        public float Age, Life, Size, Drop;
        public Color A, B;
    }

    static readonly Flight[] flights = new Flight[MaxShots];
    static readonly Bit[] bits = new Bit[MaxBits];
    static readonly System.Random rnd = new();
    static int bitCount, quads;
    static Il2CppStructArray<Vector3> points;
    static Il2CppStructArray<Vector2> uvs;
    static Il2CppStructArray<Color> colors;
    static Mesh mesh;
    static GameObject body;
    static MeshRenderer drawn;
    static Material material;
    static Camera eye;

    static void Look(Shot shot, Vector3 at, bool green, int k)
    {
        ref var flight = ref flights[k];
        flight.Frame = Time.frameCount;
        if (shot.IsShotFinished)
        {
            if (flight.Hit)
                return;
            flight.Hit = true;
            if (green && shot.HasAchievedTarget && Hard(shot.HittedBallisticCollider))
                Sparks(shot.HitPoint, shot.HitNormal, shot.CurrentDirection);
            return;
        }

        float first = shot.InitialSpeed, speed = shot.VelocityMagnitude;
        if (first < 1f || speed < 1f)
            return;
        Vector3 head = shot.CurrentPosition, dir = shot.CurrentVelocity / speed;
        float gone = (head - shot.StartPosition).magnitude, away = (head - at).magnitude;
        bool part = shot.Parent != null; // a ricochet, a piece, or the round on its way out of something
        float t = Time.time * 60f + flight.Phase, light, wide = 1f, length;
        Color c;
        if (green)
        {
            light = part ? .8f : Mathf.Lerp(UraniumFrom, 1f, Mathf.SmoothStep(0f, 1f, gone / UraniumFull));
            c = Uranium;
            length = speed * UraniumTime;
        }
        else
        {
            float left = part ? Mathf.Min(speed / 1250f, 1f) : speed / first;
            float hold = Mathf.Clamp01((left - Dead) / (Breaks - Dead));
            if (hold <= 0f)
                return;
            float worn = 1f - Mathf.Clamp01((left - Dead) / (1f - Dead)),
                shake = Mathf.Sin(t * 1.9f) * .5f + Mathf.Sin(t * 3.7f + 1f) * .3f + Mathf.Sin(t * 7.1f + 2f) * .2f;
            light = hold * (1.55f - .75f * worn) * (1f + shake * (.10f + .35f * worn));
            if (hold < 1f && Mathf.Sin(t * 5.3f) > .35f + hold)
                light *= .3f; // it goes out for a moment, more often toward the end
            c = Color.Lerp(Gold, Ember, worn * worn);
            wide = 1.35f - .55f * worn;
            length = speed * IcarusTime * (1f - .45f * worn);
            var side = Vector3.Cross(dir, Vector3.up);
            head += (side * shake + Vector3.up * Mathf.Sin(t * 4.3f)) * Mathf.Min(away * .0009f, .10f) * (.25f + worn);
            if (hold < 1f && flight.Embers < 6 && rnd.NextDouble() < Time.deltaTime * 70f)
            {
                flight.Embers++;
                Add(
                    head - dir * R(0f, length * .5f),
                    dir * (speed * R(.015f, .05f)) + Rough(1.6f),
                    R(.45f, .95f),
                    R(.8f, 1.3f),
                    1f,
                    Gold * .9f,
                    Ember);
            }
        }

        length = Mathf.Min(length, gone);
        if (part)
        {
            light *= .6f;
            length *= .5f;
        }

        float room = Vector3.Dot(head - at, dir);
        if (away < EyeGap)
            return;
        if (room > 0f)
            length = Mathf.Min(length, Mathf.Max(room - EyeGap, .2f)); // seen from behind: never up to the eye
        if (light <= .01f)
            return;
        Quad(head, head - dir * length, at, wide, c * light, c * light);
        float behind = Mathf.Abs(room) / away;
        if (behind > .97f)
            Dot(head, at, Mathf.Max(Least, away * Thin) * wide * 1.7f, c * (light * .8f * Mathf.InverseLerp(.97f, .995f, behind))); // along the line of flight the streak is short, so its end glows
    }

    static int Find(IntPtr p, int seed)
    {
        int free = -1, now = Time.frameCount;
        for (int i = 0; i < MaxShots; i++)
        {
            if (flights[i].Shot == p && flights[i].Seed == seed && now - flights[i].Frame < 4)
                return i;
            if (free < 0 && (flights[i].Shot == IntPtr.Zero || now - flights[i].Frame > 3))
                free = i;
        }

        if (free >= 0)
            flights[free] = new Flight
            {
                Shot = p,
                Seed = seed,
                Frame = now,
                Phase = R(0f, 60f)
            };
        return free;
    }

    static bool Hard(BallisticCollider c)
    {
        if (c == null)
            return false;
        switch (c.TypeOfMaterial)
        {
            case MaterialType.Asphalt:
            case MaterialType.Concrete:
            case MaterialType.GarbageMetal:
            case MaterialType.Grate:
            case MaterialType.MetalThin:
            case MaterialType.MetalThick:
            case MaterialType.MetalNoDecal:
            case MaterialType.Stone:
            case MaterialType.Tile:
            case MaterialType.GenericHard:
            case MaterialType.BodyArmor:
            case MaterialType.Helmet:
            case MaterialType.HelmetRicochet:
                return true;
            default:
                return false;
        }
    }

    static void Sparks(Vector3 p, Vector3 n, Vector3 d)
    {
        var back = Vector3.Reflect(d, n).normalized;
        int many = rnd.Next(11, 17);
        for (int i = 0; i < many; i++)
            Add(
                p + n * .02f,
                (n * R(.3f, 1f) + back * R(.1f, .8f)) * R(2.5f, 8f) + Rough(2.2f),
                R(.12f, .38f),
                R(.6f, 1.1f),
                .9f,
                SparkHot,
                Ember);
        Add(p + n * .03f, Vector3.zero, .07f, 4f, 0f, SparkHot * .8f, Gold * .2f); // the flash itself
    }

    static void Add(Vector3 p, Vector3 v, float life, float size, float drop, Color a, Color b)
    {
        if (bitCount >= MaxBits)
            return;
        bits[bitCount++] = new Bit
        {
            P = p,
            V = v,
            Life = life,
            Size = size,
            Drop = drop,
            A = a,
            B = b
        };
    }

    static void Bits(Vector3 at, float dt)
    {
        for (int i = bitCount - 1; i >= 0; i--)
        {
            ref var bit = ref bits[i];
            bit.Age += dt;
            if (bit.Age >= bit.Life)
            {
                bits[i] = bits[--bitCount];
                continue;
            }

            bit.V.y -= 9.81f * bit.Drop * dt;
            bit.V *= Mathf.Max(0f, 1f - 1.8f * dt);
            bit.P += bit.V * dt;
            float k = bit.Age / bit.Life;
            var c = Color.Lerp(bit.A, bit.B, k) * (1f - k * k);
            float half = Mathf.Max(.010f, (bit.P - at).magnitude * Thin * .8f) * bit.Size;
            float trail = bit.V.magnitude * .018f;
            if (trail > half)
                Quad(bit.P, bit.P - bit.V.normalized * trail, at, bit.Size * .6f, c, c, .010f);
            else
                Dot(bit.P, at, half, c);
        }
    }

    // a streak that always turns its face to the eye and never gets thinner than a few pixels
    static void Quad(Vector3 head, Vector3 tail, Vector3 at, float wide, Color front, Color end, float least = Least)
    {
        if (quads >= Quads)
            return;
        Vector3 along = head - tail, h = head - at, t = tail - at, side = Vector3.Cross(along, h);
        float dh = h.magnitude, dt = t.magnitude;
        if (side.sqrMagnitude < 1e-8f * along.sqrMagnitude * dh * dh)
            side = Vector3.Cross(h, Vector3.up);
        side = side.normalized;
        float a = Mathf.Max(least, dh * Thin) * wide, b = Mathf.Max(least, dt * Thin) * wide;
        var push = along.normalized * a;
        int v = quads++ * 4;
        points[v] = head + push - side * a;
        points[v + 1] = head + push + side * a;
        points[v + 2] = tail + side * b;
        points[v + 3] = tail - side * b;
        colors[v] = colors[v + 1] = Solid(front);
        colors[v + 2] = colors[v + 3] = Solid(end);
        Cut(v, 0f);
    }

    static void Dot(Vector3 p, Vector3 at, float half, Color c)
    {
        if (quads >= Quads)
            return;
        var h = (p - at).normalized;
        var side = Vector3.Cross(h, Vector3.up).normalized;
        var up = Vector3.Cross(side, h);
        int v = quads++ * 4;
        points[v] = p + (up - side) * half;
        points[v + 1] = p + (up + side) * half;
        points[v + 2] = p + (side - up) * half;
        points[v + 3] = p - (up + side) * half;
        colors[v] = colors[v + 1] = colors[v + 2] = colors[v + 3] = Solid(c);
        Cut(v, .5f);
    }

    static void Cut(int v, float low)
    {
        uvs[v] = new(0f, low + .004f);
        uvs[v + 1] = new(0f, low + .496f);
        uvs[v + 2] = new(1f, low + .496f);
        uvs[v + 3] = new(1f, low + .004f);
    }

    static Color Solid(Color c)
    {
        c.a = 1f;
        return c;
    }

    static float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
    static Vector3 Rough(float k) => new(R(-k, k), R(-k, k), R(-k, k));

    static Texture2D picture;
    static void Build(Material source)
    {
        points = new Il2CppStructArray<Vector3>(Quads * 4);
        colors = new Il2CppStructArray<Color>(Quads * 4);
        uvs = new Il2CppStructArray<Vector2>(Quads * 4);
        var tri = new Il2CppStructArray<int>(Quads * 6);
        for (int q = 0; q < Quads; q++) // triangles never change; uv says streak or dot
        {
            int v = q * 4, i = q * 6;
            Cut(v, 0f);
            tri[i] = v;
            tri[i + 1] = v + 1;
            tri[i + 2] = v + 2;
            tri[i + 3] = v;
            tri[i + 4] = v + 2;
            tri[i + 5] = v + 3;
        }

        mesh = new Mesh
        {
            name = "xicarus 5.56 tracers",
            hideFlags = HideFlags.HideAndDontSave
        };
        mesh.MarkDynamic();
        mesh.vertices = points;
        mesh.uv = uvs;
        mesh.colors = colors;
        mesh.triangles = tri;
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 20000f);
        // white; how much light is in the alpha: a bright core in a soft edge, round at the head, running out toward the tail
        // the upper row is the streak, the lower one a round soft dot
        const int N = 64;
        picture = new Texture2D(N, N * 2, TextureFormat.RGBA32, true)
        {
            name = "xicarus 5.56 tracer",
            wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.HideAndDontSave
        };
        var px = new Il2CppStructArray<Color32>(N * N * 2);
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float u = (x + .5f) / N, v = (y + .5f) / N * 2f - 1f, d = Mathf.Sqrt((u * 2f - 1f) * (u * 2f - 1f) + v * v);
                px[y * N + x] = new Color32(255, 255, 255, (byte)(255f * Shape(u, v)));
                px[(y + N) * N + x] = new Color32(255, 255, 255, (byte)(255f * Round(d)));
            }

        picture.SetPixels32(px);
        picture.Apply(true, true);
        body = new GameObject("xicarus 5.56 tracers")
        {
            hideFlags = HideFlags.HideAndDontSave
        };
        body.AddComponent<MeshFilter>().sharedMesh = mesh;
        drawn = body.AddComponent<MeshRenderer>();
        drawn.enabled = false;
        material = new Material(source)
        {
            name = "xicarus 5.56 tracers",
            hideFlags = HideFlags.HideAndDontSave
        };
        drawn.sharedMaterial = material;
        drawn.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        drawn.receiveShadows = false;
    }

    static float Round(float d) => d >= 1f ? 0f : (.6f * Mathf.Exp(-d * d * 14f) + .4f * Mathf.Exp(-d * d * 4f)) * (1f - d * d);
    static float Shape(float u, float v)
    {
        float edge = Mathf.Clamp01(1f - v * v),
            across = .72f * Mathf.Exp(-v * v * 22f) + .28f * Mathf.Exp(-v * v * 4.5f) * edge,
            front = Mathf.Clamp01(u / .05f),
            tail = Mathf.Pow(Mathf.Clamp01(1f - u), .9f);
        return Mathf.Clamp01(across * front * (2f - front) * tail);
    }
}
