using System.Collections.Generic;
using UnityEngine;

namespace FrontyardBaseball
{
    /// <summary>
    /// Fireworks over the outfield wall, built on Unity's particle system: each
    /// rocket climbs from behind the wall trailing a streak, and bursts into a
    /// shower of sparks in its own colour when it burns out (a "death"
    /// sub-emitter). Rockets are launched in a little volley: Show(count, seconds).
    ///
    /// Positions are in the derby's own coordinates (see DerbyScene.Origin);
    /// the show plays in unscaled time, so the game's hit-freezes don't stall it.
    /// </summary>
    internal sealed class DerbyFireworks : MonoBehaviour
    {
        // Launched from the ground behind the wall (z 64-72), across the outfield.
        const float LaunchY = -1.5f;
        const float LaunchMinZ = 78f, LaunchMaxZ = 92f;
        const float LaunchHalfWidth = 32f;

        static readonly Color[] Palette =
        {
            new Color(1f, 0.32f, 0.30f),   // red
            new Color(1f, 0.80f, 0.28f),   // gold
            new Color(0.40f, 1f, 0.45f),   // green
            new Color(0.35f, 0.70f, 1f),   // blue
            new Color(0.85f, 0.45f, 1f),   // violet
            new Color(1f, 1f, 1f),         // white
        };

        ParticleSystem _rockets;
        Vector3 _origin;
        readonly List<float> _launchAt = new List<float>();
        readonly List<float> _burstAt = new List<float>();

        /// <summary>A rocket leaves the ground.</summary>
        public event System.Action Launched;

        /// <summary>A rocket bursts (it burns out after its set lifetime, so the
        /// moment is known at launch).</summary>
        public event System.Action Burst;
        Material _material;
        Texture2D _dot;

        /// <summary>Builds the fireworks under <paramref name="parent"/>.</summary>
        /// <param name="shader">Shader for the sparks (ideally additive).</param>
        /// <param name="queue">Draw order: after the sky, before the walls, so
        /// rockets rise from behind the wall.</param>
        public static DerbyFireworks Build(Transform parent, Vector3 origin, Shader shader, int queue)
        {
            var go = new GameObject("Fireworks");
            go.transform.SetParent(parent, false);
            var fireworks = go.AddComponent<DerbyFireworks>();
            fireworks._origin = origin;
            fireworks._dot = SoftDot(32);
            fireworks._material = new Material(shader) { mainTexture = fireworks._dot, renderQueue = queue };
            fireworks._rockets = fireworks.BuildRockets(go);
            return fireworks;
        }

        /// <summary>Launches <paramref name="rockets"/> rockets spread over
        /// <paramref name="seconds"/>, starting <paramref name="after"/>
        /// seconds from now (so a show can be built from a few volleys).</summary>
        public void Show(int rockets, float seconds, float after = 0f)
        {
            float start = Time.unscaledTime + after;
            for (int i = 0; i < rockets; i++)
                _launchAt.Add(start + seconds * i / Mathf.Max(1, rockets - 1) + Random.Range(0f, 0.12f));
        }

        /// <summary>
        /// One firework burst right at <paramref name="at"/> (derby
        /// coordinates), with no rocket: a home run ball going off as it
        /// leaves the park. (A spark that burns out at once, so the burst
        /// comes from the rockets' own burst, in a colour from the palette.)
        /// </summary>
        public void BurstAt(Vector3 at)
        {
            const float lifetime = 0.02f;
            var emit = new ParticleSystem.EmitParams
            {
                position = _origin + at,
                velocity = Vector3.zero,
                startColor = Palette[Random.Range(0, Palette.Length)],
                startLifetime = lifetime,
                startSize = 0.01f,
                applyShapeToPosition = false
            };
            _rockets.Emit(emit, 1);
            _burstAt.Add(Time.unscaledTime + lifetime);
        }

        /// <summary>Whether anything is still in the air (or waiting to launch).</summary>
        public bool Busy => _launchAt.Count > 0 || _burstAt.Count > 0 || (_rockets != null && _rockets.particleCount > 0);

        void Update()
        {
            float now = Time.unscaledTime;
            for (int i = _launchAt.Count - 1; i >= 0; i--)
            {
                if (_launchAt[i] > now) continue;
                _launchAt.RemoveAt(i);
                Launch(now);
            }
            for (int i = _burstAt.Count - 1; i >= 0; i--)
            {
                if (_burstAt[i] > now) continue;
                _burstAt.RemoveAt(i);
                Burst?.Invoke();
            }
        }

        void Launch(float now)
        {
            // Each rocket's lifetime is chosen here (not by the particle system),
            // so its burst can be heard exactly when it's seen.
            float lifetime = Random.Range(1.1f, 1.5f);
            var launch = new Vector3(
                Random.Range(-LaunchHalfWidth, LaunchHalfWidth),
                LaunchY,
                Random.Range(LaunchMinZ, LaunchMaxZ));
            var emit = new ParticleSystem.EmitParams
            {
                position = _origin + launch,
                velocity = new Vector3(Random.Range(-3f, 3f), Random.Range(24f, 30f), Random.Range(-2f, 2f)),
                startColor = Palette[Random.Range(0, Palette.Length)],
                startLifetime = lifetime,
                applyShapeToPosition = false
            };
            _rockets.Emit(emit, 1);
            _burstAt.Add(now + lifetime);
            Launched?.Invoke();
        }

        // ---- Building ---------------------------------------------------------------

        ParticleSystem BuildRockets(GameObject go)
        {
            var rockets = go.AddComponent<ParticleSystem>();
            rockets.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = rockets.main;
            main.playOnAwake = false;
            main.loop = true;              // stays "playing" so launched rockets fly
            main.duration = 1f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.1f, 1.5f);
            main.startSpeed = 0f;          // each rocket's velocity is set at launch
            main.startSize = 0.45f;
            main.gravityModifier = 1f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.useUnscaledTime = true;
            main.maxParticles = 128;   // the Path of Pain finale has 40 or so up at once

            ParticleSystem.EmissionModule emission = rockets.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;    // only launched by hand

            ParticleSystem.ShapeModule shape = rockets.shape;
            shape.enabled = false;

            // The rocket's streak as it climbs.
            ParticleSystem.TrailModule trails = rockets.trails;
            trails.enabled = true;
            trails.lifetime = new ParticleSystem.MinMaxCurve(0.22f);
            trails.widthOverTrail = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));
            trails.inheritParticleColor = true;
            trails.dieWithParticles = false;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sharedMaterial = _material;
            renderer.trailMaterial = _material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            ParticleSystem burst = BuildBurst(go.transform);
            ParticleSystem.SubEmittersModule subs = rockets.subEmitters;
            subs.enabled = true;
            subs.AddSubEmitter(burst, ParticleSystemSubEmitterType.Death, ParticleSystemSubEmitterProperties.InheritColor);

            rockets.Play(true);   // the burst is a sub-emitter: it only fires when a rocket burns out
            return rockets;
        }

        /// <summary>The shower of sparks each rocket bursts into.</summary>
        ParticleSystem BuildBurst(Transform parent)
        {
            var go = new GameObject("Burst");
            go.transform.SetParent(parent, false);
            var burst = go.AddComponent<ParticleSystem>();
            burst.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = burst.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 0.1f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 1.9f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(13f, 18f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.5f, 0.8f);
            main.gravityModifier = 0.25f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.useUnscaledTime = true;
            main.maxParticles = 12000;   // the finale: 20 bursts a second, each 1.2-1.9 s of 140-180 sparks

            ParticleSystem.EmissionModule emission = burst.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)140, (short)180) });

            ParticleSystem.ShapeModule shape = burst.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.2f;

            // Sparks slow as they spread, like real ones in air.
            ParticleSystem.LimitVelocityOverLifetimeModule drag = burst.limitVelocityOverLifetime;
            drag.enabled = true;
            drag.drag = 0.9f;
            drag.multiplyDragByParticleSize = false;

            // A white-hot flash at the start, then the rocket's colour, fading out.
            ParticleSystem.ColorOverLifetimeModule colour = burst.colorOverLifetime;
            colour.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.55f), new GradientAlphaKey(0f, 1f) });
            colour.color = new ParticleSystem.MinMaxGradient(fade);

            ParticleSystem.SizeOverLifetimeModule size = burst.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.35f));

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sharedMaterial = _material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return burst;
        }

        /// <summary>A soft white dot: the shape of every spark.</summary>
        static Texture2D SoftDot(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Firework spark",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var pixels = new Color[size * size];
            float c = (size - 1) / 2f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) / c;
                    float a = Mathf.Clamp01(1f - d);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a * a);
                }
            tex.SetPixels(pixels);
            tex.Apply();
            return tex;
        }

        void OnDestroy()
        {
            if (_material != null) Destroy(_material);
            if (_dot != null) Destroy(_dot);
        }
    }
}
