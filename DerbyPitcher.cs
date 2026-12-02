using System;
using System.Collections.Generic;
using UnityEngine;

namespace FrontyardBaseball
{
    /// <summary>
    /// Hornet's art for the pitcher: her two animation libraries, found
    /// wherever the game has them loaded and kept for the session.
    ///
    /// "Hornet Anim" is her NPC set (her standing pose from Beast's Den);
    /// "Hornet Boss Anim" is her fight set (the overhead windup, the lunge).
    /// The first time either turns up on an object placed in an area, that
    /// object's path is remembered (PitcherPreloads) and preloaded from the
    /// next start, so she's on the mound from the beginning.
    /// </summary>
    internal sealed class PitcherArt
    {
        public const string NpcLibrary = "Hornet Anim";
        public const string BossLibrary = "Hornet Boss Anim";
        static readonly string[] Wanted = { NpcLibrary, BossLibrary };

        readonly Func<FrontyardSettings> _settings;
        readonly Action<string> _info;
        readonly Dictionary<string, tk2dSpriteAnimation> _libraries = new Dictionary<string, tk2dSpriteAnimation>();
        readonly HashSet<string> _preloaded = new HashSet<string>();

        /// <summary>
        /// Where her two sets are always preloaded from. Her Greenpath encounter
        /// (found in play); and her Hall of Gods fight, whose arena is the same
        /// in every save (preloads load an area as built, not as the save has
        /// it, but a placed boss is the safest kind of object to preload).
        /// </summary>
        public static readonly Dictionary<string, string> BuiltInPreloads = new Dictionary<string, string>
        {
            { NpcLibrary, "Fungus1_02/Hornet Encounter GP1" },
            { BossLibrary, "GG_Hornet_1/Boss Holder/Hornet Boss 1" },
        };

        public PitcherArt(Func<FrontyardSettings> settings, Action<string> info)
        {
            _settings = settings;
            _info = info;
        }

        public bool Ready => Has(NpcLibrary) && Has(BossLibrary);

        bool Has(string library) => _libraries.TryGetValue(library, out tk2dSpriteAnimation l) && l != null;

        /// <summary>Keeps her libraries from a preloaded object; they then need
        /// no learning.</summary>
        public void KeepFrom(GameObject preloaded)
        {
            foreach (tk2dSpriteAnimator animator in preloaded.GetComponentsInChildren<tk2dSpriteAnimator>(true))
            {
                Keep(animator.Library);
                if (animator.Library != null) _preloaded.Add(animator.Library.name);
            }
        }

        /// <summary>When an area loads (or the derby opens): keeps her libraries
        /// if the game has them loaded anywhere, and remembers where in the
        /// area they're used, for preloading next time.</summary>
        public void LookAround(string area)
        {
            if (Ready && _preloaded.Contains(NpcLibrary) && _preloaded.Contains(BossLibrary)) return;
            foreach (tk2dSpriteAnimator animator in Resources.FindObjectsOfTypeAll<tk2dSpriteAnimator>())
            {
                if (animator == null) continue;
                tk2dSpriteAnimation library = animator.Library;
                if (library == null || Array.IndexOf(Wanted, library.name) < 0) continue;
                Keep(library);
                Learn(library.name, animator.gameObject);
            }
        }

        void Keep(tk2dSpriteAnimation library)
        {
            if (library == null || Array.IndexOf(Wanted, library.name) < 0 || Has(library.name)) return;
            _libraries[library.name] = library;
            _info($"Pitcher: found Hornet's \"{library.name}\".");
        }

        /// <summary>Remembers an object using a library as its preload, if it's
        /// Hornet herself (not her needle, which her fight makes as it goes, or
        /// her corpse), placed in an area (not spawned in play, not someone
        /// else's preload), and the set didn't already come from a preload.</summary>
        void Learn(string library, GameObject user)
        {
            if (_preloaded.Contains(library)) return;
            string name = user.name ?? "";
            if (name.IndexOf("Hornet", StringComparison.OrdinalIgnoreCase) < 0
                || name.IndexOf("Corpse", StringComparison.OrdinalIgnoreCase) >= 0) return;

            FrontyardSettings s = _settings();
            if (s.PitcherPreloads == null) s.PitcherPreloads = new Dictionary<string, string>();
            if (s.PitcherPreloads.ContainsKey(library)) return;

            UnityEngine.SceneManagement.Scene scene = user.scene;
            if (!scene.IsValid() || !scene.isLoaded || scene.name == "DontDestroyOnLoad") return;
            string path = PathOf(user.transform);
            if (path.IndexOf("(Clone)", StringComparison.Ordinal) >= 0) return;

            string preload = scene.name + "/" + path;
            s.PitcherPreloads[library] = preload;
            _info($"Pitcher: Hornet's \"{library}\" is used by {preload}; preloading it from the next start.");
        }

        static string PathOf(Transform t)
        {
            string path = t.name;
            for (Transform p = t.parent; p != null; p = p.parent) path = p.name + "/" + path;
            return path;
        }

        /// <summary>One frame of one of her animations.</summary>
        public tk2dSpriteDefinition Frame(string library, string clip, int frame)
        {
            if (!_libraries.TryGetValue(library, out tk2dSpriteAnimation lib) || lib == null) return null;
            tk2dSpriteAnimationClip c = lib.GetClipByName(clip);
            if (c == null || c.frames == null || frame < 0 || frame >= c.frames.Length) return null;
            tk2dSpriteAnimationFrame f = c.frames[frame];
            if (f == null || f.spriteCollection == null) return null;
            tk2dSpriteDefinition[] defs = f.spriteCollection.spriteDefinitions;
            return defs != null && f.spriteId >= 0 && f.spriteId < defs.Length ? defs[f.spriteId] : null;
        }
    }

    /// <summary>
    /// Hornet on the mound. Hollow Knight draws her side-on almost everywhere,
    /// but a few of her frames face the camera, and strung together they make
    /// a head-on pitch:
    ///
    ///   set           Den Idle (her NPC set): standing square to the plate
    ///   windup        Barb Throw Antic 2-4: the needle comes up overhead
    ///   release       Throw Recover 2 and 4: a low lunge toward the plate
    ///   recover       Barb Throw Recover 3-4: back up, three-quarters on
    ///
    /// Each frame is drawn straight from its sprite definition onto a mesh
    /// (rather than through the game's animator), so frames from her two sets
    /// can be mixed; they're lined up by her feet. Timing is relative to the
    /// moment the ball leaves her hand.
    /// </summary>
    internal sealed class DerbyPitcher : MonoBehaviour
    {
        struct Pose
        {
            public string Library, Clip;
            public int Frame;
            public float At;   // seconds from the release
            public Pose(string library, string clip, int frame, float at)
            {
                Library = library; Clip = clip; Frame = frame; At = at;
            }
        }

        static readonly Pose Set = new Pose(PitcherArt.NpcLibrary, "Den Idle", 0, 0f);

        // Frame numbers here count from 0.
        static readonly Pose[] Throw =
        {
            new Pose(PitcherArt.BossLibrary, "Barb Throw Antic", 1, -0.42f),
            new Pose(PitcherArt.BossLibrary, "Barb Throw Antic", 2, -0.33f),
            new Pose(PitcherArt.BossLibrary, "Barb Throw Antic", 3, -0.25f),
            new Pose(PitcherArt.BossLibrary, "Throw Recover", 1, 0f),
            new Pose(PitcherArt.BossLibrary, "Throw Recover", 3, 0.17f),
            new Pose(PitcherArt.BossLibrary, "Barb Throw Recover", 2, 0.33f),
            new Pose(PitcherArt.BossLibrary, "Barb Throw Recover", 3, 0.5f),
            new Pose(PitcherArt.NpcLibrary, "Den Idle", 0, 0.67f),
        };

        /// <summary>How long before the release the windup starts.</summary>
        public static float WindupSeconds => -Throw[0].At;

        // Her standing height on the mound, in derby units (the ball leaves
        // from 4.5 above the grass).
        const float StandingHeight = 5f;

        PitcherArt _art;
        Mesh _mesh;
        MeshRenderer _renderer;
        float _scale = 1f;
        readonly Dictionary<string, float> _feet = new Dictionary<string, float>();
        Color _tint = Color.white;
        tk2dSpriteDefinition _shown;

        // The Path of Pain: she darkens to a blood-dark silhouette, backlit by a
        // slow red glow, pulsing like a heartbeat.
        static readonly Color MenaceTint = new Color(0.42f, 0.24f, 0.30f, 1f);
        static readonly Color GlowColor = new Color(0.95f, 0.08f, 0.06f, 1f);
        const float GlowWidth = 6.5f, GlowHeight = 7.5f, GlowMiddle = 2.4f;
        float _menace;
        Shader _glowShader;
        GameObject _glow;
        Mesh _glowMesh;
        Material _glowMaterial;
        Texture2D _glowTexture;

        /// <summary>Puts Hornet on the mound, or returns null (and the mound stays
        /// empty) if her art isn't loaded.</summary>
        public static DerbyPitcher Build(Transform parent, Vector3 feetAt, PitcherArt art, Shader glowShader)
        {
            if (art == null || !art.Ready) return null;
            tk2dSpriteDefinition standing = art.Frame(Set.Library, Set.Clip, Set.Frame);
            tk2dSpriteDefinition bossIdle = art.Frame(PitcherArt.BossLibrary, "Idle", 0);
            if (standing == null || bossIdle == null) return null;

            var go = new GameObject("Pitcher (Hornet)");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = feetAt;
            var pitcher = go.AddComponent<DerbyPitcher>();
            pitcher._art = art;
            pitcher._glowShader = glowShader;

            // Each set has its own origin; her feet are the bottom of her
            // standing frame in each, so frames from both stand on the same spot.
            Bounds(standing, out Vector2 sMin, out Vector2 sMax);
            Bounds(bossIdle, out Vector2 bMin, out Vector2 _);
            pitcher._feet[PitcherArt.NpcLibrary] = sMin.y;
            pitcher._feet[PitcherArt.BossLibrary] = bMin.y;
            pitcher._scale = StandingHeight / Mathf.Max(0.01f, sMax.y - sMin.y);

            pitcher._mesh = new Mesh { name = "Hornet" };
            pitcher._mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = pitcher._mesh;
            pitcher._renderer = go.AddComponent<MeshRenderer>();
            pitcher._renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            pitcher._renderer.receiveShadows = false;
            pitcher.ShowAt(float.PositiveInfinity);
            return pitcher;
        }

        /// <summary>Shows her pose <paramref name="sinceRelease"/> seconds from
        /// the moment the ball leaves her hand (negative before it). Anything
        /// before the windup or long after is her set pose.</summary>
        public void ShowAt(float sinceRelease)
        {
            Pose pose = Set;
            if (!float.IsInfinity(sinceRelease) && !float.IsNaN(sinceRelease) && sinceRelease >= Throw[0].At)
                foreach (Pose p in Throw)
                    if (sinceRelease >= p.At) pose = p;

            tk2dSpriteDefinition def = _art.Frame(pose.Library, pose.Clip, pose.Frame)
                                       ?? _art.Frame(Set.Library, Set.Clip, Set.Frame);
            if (def == null || def == _shown) return;
            _shown = def;
            Draw(def, _feet.TryGetValue(pose.Library, out float feet) ? feet : 0f);
        }

        /// <summary>Tints her with the light (dusk, or darker during fireworks).</summary>
        public void SetTint(Color tint)
        {
            _tint = tint;
            if (_mesh == null || _mesh.vertexCount == 0) return;
            Color menace = Color.Lerp(Color.white, MenaceTint, _menace);
            Color c = new Color(_tint.r * menace.r, _tint.g * menace.g, _tint.b * menace.b, _tint.a);
            var colors = new Color[_mesh.vertexCount];
            for (int i = 0; i < colors.Length; i++) colors[i] = c;
            _mesh.colors = colors;
        }

        /// <summary>How menacing she looks, 0 (herself) to 1 (the Path of Pain):
        /// darkened, with the red glow behind her.</summary>
        public void SetMenace(float amount)
        {
            amount = Mathf.Clamp01(amount);
            if (Mathf.Abs(amount - _menace) < 0.001f && (amount > 0f) == (_glow != null && _glow.activeSelf)) return;
            _menace = amount;
            SetTint(_tint);
            if (amount > 0f && _glow == null) BuildGlow();
            if (_glow != null) _glow.SetActive(amount > 0f);
        }

        void Update()
        {
            if (_glow == null || !_glow.activeSelf) return;
            // A slow heartbeat: brighter and a little larger, then back.
            float t = Time.unscaledTime;
            float beat = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(t * 2.2f)), 3f);
            float alpha = _menace * (0.45f + 0.35f * beat);
            Color c = new Color(GlowColor.r, GlowColor.g, GlowColor.b, alpha);
            _glowMesh.colors = new[] { c, c, c, c };
            _glow.transform.localScale = Vector3.one * (1f + 0.05f * beat);
        }

        /// <summary>A soft red glow, just behind her. It shares her queue (and
        /// the outfield walls'), so the camera's far-to-near sort draws the
        /// walls, then the glow, then her. (One queue earlier, the walls were
        /// drawn over it and it only showed above and below them.)</summary>
        void BuildGlow()
        {
            _glow = new GameObject("Pitcher glow");
            _glow.transform.SetParent(transform, false);
            _glow.transform.localPosition = new Vector3(0f, GlowMiddle, 0.6f);

            float w = GlowWidth / 2f, h = GlowHeight / 2f;
            _glowMesh = new Mesh { name = "Pitcher glow" };
            _glowMesh.vertices = new[] { new Vector3(-w, -h, 0f), new Vector3(w, -h, 0f), new Vector3(w, h, 0f), new Vector3(-w, h, 0f) };
            _glowMesh.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
            _glowMesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            _glowMesh.colors = new[] { Color.clear, Color.clear, Color.clear, Color.clear };
            _glowMesh.RecalculateBounds();
            _glow.AddComponent<MeshFilter>().sharedMesh = _glowMesh;

            const int size = 64;
            _glowTexture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Pitcher glow",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var pixels = new Color[size * size];
            float mid = (size - 1) / 2f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = Mathf.Sqrt((x - mid) * (x - mid) + (y - mid) * (y - mid)) / mid;
                    float a = Mathf.Clamp01(1f - d);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a * a);
                }
            _glowTexture.SetPixels(pixels);
            _glowTexture.Apply();

            Shader shader = _glowShader != null ? _glowShader : Shader.Find("Sprites/Default");
            _glowMaterial = new Material(shader) { mainTexture = _glowTexture };
            if (_glowMaterial.HasProperty("_TintColor")) _glowMaterial.SetColor("_TintColor", new Color(0.5f, 0.5f, 0.5f, 0.5f));
            int herQueue = _renderer != null && _renderer.sharedMaterial != null ? _renderer.sharedMaterial.renderQueue : 3000;
            _glowMaterial.renderQueue = herQueue;

            var renderer = _glow.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _glowMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        void Draw(tk2dSpriteDefinition def, float feet)
        {
            Vector3[] positions = def.positions;
            var verts = new Vector3[positions.Length];
            for (int i = 0; i < positions.Length; i++)
                verts[i] = new Vector3(positions[i].x, positions[i].y - feet, 0f) * _scale;

            _mesh.Clear();
            _mesh.vertices = verts;
            _mesh.uv = def.uvs;
            _mesh.triangles = def.indices;
            _mesh.RecalculateBounds();
            SetTint(_tint);

            Material material = def.materialInst != null ? def.materialInst : def.material;
            if (material != null && _renderer.sharedMaterial != material) _renderer.sharedMaterial = material;
        }

        static void Bounds(tk2dSpriteDefinition def, out Vector2 min, out Vector2 max)
        {
            min = new Vector2(float.MaxValue, float.MaxValue);
            max = new Vector2(float.MinValue, float.MinValue);
            foreach (Vector3 p in def.positions)
            {
                min = Vector2.Min(min, p);
                max = Vector2.Max(max, p);
            }
        }

        void OnDestroy()
        {
            if (_mesh != null) Destroy(_mesh);
            if (_glowMesh != null) Destroy(_glowMesh);
            if (_glowMaterial != null) Destroy(_glowMaterial);
            if (_glowTexture != null) Destroy(_glowTexture);
        }
    }
}
