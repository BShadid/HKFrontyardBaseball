using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.Audio;
using Random = UnityEngine.Random;

namespace FrontyardBaseball
{
    /// <summary>
    /// The derby's sounds, all borrowed from Hollow Knight. Each event (swing,
    /// hit, home run...) has a setting naming one or more sounds, comma
    /// separated; each time, one of those that can be found is picked at
    /// random. A name can be:
    ///
    /// - a sound clip's name, as listed in FrontyardBaseball.Sounds.txt
    ///   (e.g. sword_1). Clips only exist while the game has them loaded,
    ///   so every configured name is looked for whenever an area loads, and
    ///   once found it's kept for good;
    /// - hero:field, the sound on one of the Knight's audio sources
    ///   (HeroAudioController's fields, e.g. hero:jump);
    /// - menu:field, one of the menu sounds (MenuAudioController's fields,
    ///   e.g. menu:select).
    ///
    /// The last two are looked up by name, so they're listed in the sounds
    /// file under the names this game version actually has.
    ///
    /// Preloads: a clip that only loads with some object elsewhere (an
    /// enemy's sound, say) can be loaded at start-up by preloading that
    /// object (SoundPreloads in the settings). The mod finds the object
    /// itself: the first time a configured sound turns up in an area, it
    /// looks through the area for what uses the clip, logs it, and adds it
    /// to SoundPreloads, so from the next start the sound is there from the
    /// beginning.
    /// </summary>
    internal sealed class DerbySounds
    {
        /// <summary>Dirtmouth, where the derby is played: anything loaded there
        /// is loaded whenever the derby is, so it never needs a preload.</summary>
        const string DerbyArea = "Town";

        readonly Func<FrontyardSettings> _settings;
        readonly Action<string> _warn;
        readonly Action<string> _info;
        readonly Action<string> _log;
        readonly Action<string> _rememberPreload;
        readonly Func<string, string, bool> _hasNoPreload;
        readonly Action<string> _rememberNoPreload;
        readonly Action<string, List<string>> _rememberGuess;
        HashSet<AudioClip> _heroClips;   // the Knight's own, worked out once

        // Sounds with nothing more to look for this session: loaded from the
        // start (a preload brings them), a preload just learned, or known to
        // need none (the Knight's own, Dirtmouth's).
        readonly HashSet<string> _settled = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        readonly Dictionary<string, AudioClip> _kept = new Dictionary<string, AudioClip>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> _warned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly SortedDictionary<string, string> _catalogue = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        bool _catalogueWritten;

        AudioSource _source;
        AudioSource _voiceSource;   // voices on their own, so other sounds' pitch nudges don't bend them
        readonly Dictionary<string, AudioClip> _lastPlayed = new Dictionary<string, AudioClip>(StringComparer.OrdinalIgnoreCase);

        /// <param name="warn">Always logged, as a warning.</param>
        /// <param name="info">Always logged.</param>
        /// <param name="log">Logged with DetailedLogging on.</param>
        /// <param name="rememberPreload">Adds an "Area/object/path" to SoundPreloads.</param>
        /// <param name="hasNoPreload">Whether a sound was already looked for with
        /// nothing preloadable found: for good, or (given an area) in that area.</param>
        /// <param name="rememberNoPreload">Records that: a sound's name for good,
        /// or "name (Area)" for one area, so it's looked for again elsewhere.</param>
        /// <param name="rememberGuess">Records objects to try preloading for a
        /// sound nothing visibly uses, checked at the next start.</param>
        public DerbySounds(Func<FrontyardSettings> settings, Action<string> warn, Action<string> info,
            Action<string> log, Action<string> rememberPreload,
            Func<string, string, bool> hasNoPreload, Action<string> rememberNoPreload,
            Action<string, List<string>> rememberGuess)
        {
            _hasNoPreload = hasNoPreload;
            _rememberNoPreload = rememberNoPreload;
            _rememberGuess = rememberGuess;
            _settings = settings;
            _warn = warn;
            _info = info;
            _log = log;
            _rememberPreload = rememberPreload;
        }

        // ---- Playing ---------------------------------------------------------------

        /// <summary>Plays one of the sounds named in <paramref name="names"/>.
        /// <paramref name="vary"/> nudges the pitch a little so repeats don't
        /// sound identical. <paramref name="volume"/> is a share of SoundVolume.</summary>
        public void Play(string names, bool vary = true, float volume = 1f)
        {
            AudioClip clip = Pick(names);
            if (clip == null) return;
            AudioSource source = Source(ref _source, "Frontyard Baseball Sounds");
            if (source == null) return;
            source.pitch = vary ? Random.Range(0.95f, 1.05f) : 1f;
            source.PlayOneShot(clip, Mathf.Max(0f, _settings().SoundVolume) * Mathf.Max(0f, volume));
        }

        /// <summary>Plays one of the lines named in <paramref name="names"/> in
        /// the pitcher's voice, at its own pitch.</summary>
        public void PlayVoice(string names)
        {
            AudioClip clip = Pick(names);
            if (clip == null) return;
            AudioSource source = Source(ref _voiceSource, "Frontyard Baseball Voice");
            if (source == null) return;
            source.pitch = 1f;
            source.PlayOneShot(clip, Mathf.Max(0f, _settings().SoundVolume));
        }

        /// <summary>One of the named sounds that can be found, at random, but not
        /// the same one as last time from the same list (when there's a choice).</summary>
        AudioClip Pick(string names)
        {
            if (string.IsNullOrEmpty(names) || names.Trim().Length == 0) return null;

            var found = new List<AudioClip>();
            foreach (string name in Split(names))
            {
                AudioClip clip = Find(name);
                if (clip != null) { if (!found.Contains(clip)) found.Add(clip); }
                else if (_warned.Add(name))
                    _warn($"Sound \"{name}\" isn't loaded (yet). See FrontyardBaseball.Sounds.txt for what is.");
            }
            if (found.Count == 0) return null;

            if (found.Count > 1 && _lastPlayed.TryGetValue(names, out AudioClip last)) found.Remove(last);
            AudioClip picked = found[Random.Range(0, found.Count)];
            _lastPlayed[names] = picked;
            return picked;
        }

        /// <summary>
        /// One of the derby's own 2D audio sources, sent through the same mixer
        /// group as the Knight's sounds so the game's sound volume applies.
        /// </summary>
        AudioSource Source(ref AudioSource field, string name)
        {
            if (field != null) return field;
            var go = new GameObject(name);
            UnityEngine.Object.DontDestroyOnLoad(go);
            AudioSource source = field = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.ignoreListenerPause = true;

            HeroController hc = HeroController.instance;
            if (hc != null)
            {
                foreach (AudioSource s in hc.GetComponentsInChildren<AudioSource>(true))
                {
                    if (s == null || s.outputAudioMixerGroup == null) continue;
                    source.outputAudioMixerGroup = s.outputAudioMixerGroup;
                    break;
                }
            }
            if (source.outputAudioMixerGroup == null)
                _log("No mixer group found for the derby's sounds; the game's sound volume won't apply to them.");
            return source;
        }

        // ---- Finding sounds ------------------------------------------------------------

        AudioClip Find(string name)
        {
            if (_kept.TryGetValue(name, out AudioClip kept) && kept != null) return kept;

            AudioClip clip;
            if (name.StartsWith("hero:", StringComparison.OrdinalIgnoreCase))
                clip = HeroClip(name.Substring(5));
            else if (name.StartsWith("menu:", StringComparison.OrdinalIgnoreCase))
                clip = MenuClip(name.Substring(5));
            else
                clip = LoadedClip(name);

            if (clip != null) _kept[name] = clip;
            return clip;
        }

        static AudioClip LoadedClip(string name)
        {
            foreach (AudioClip clip in Resources.FindObjectsOfTypeAll<AudioClip>())
                if (clip != null && string.Equals(clip.name, name, StringComparison.OrdinalIgnoreCase)) return clip;
            return null;
        }

        static AudioClip HeroClip(string field)
        {
            HeroController hc = HeroController.instance;
            HeroAudioController audio = hc != null ? hc.GetComponent<HeroAudioController>() : null;
            return audio != null ? ClipField(audio, field) : null;
        }

        static AudioClip MenuClip(string field)
        {
            Component menu = MenuAudio();
            return menu != null ? ClipField(menu, field) : null;
        }

        /// <summary>The game's menu sound player (MenuAudioController), found by
        /// type name, under the UI manager if it's there.</summary>
        static Component MenuAudio()
        {
            UIManager ui = UIManager.instance;
            if (ui != null)
                foreach (Component c in ui.GetComponentsInChildren<Component>(true))
                    if (c != null && c.GetType().Name == "MenuAudioController") return c;
            // Not under the UI manager in this version: any active one.
            foreach (MonoBehaviour c in UnityEngine.Object.FindObjectsOfType<MonoBehaviour>())
                if (c != null && c.GetType().Name == "MenuAudioController") return c;
            return null;
        }

        /// <summary>A field holding a clip, or an audio source whose clip it is.</summary>
        static AudioClip ClipField(Component owner, string field)
        {
            foreach (FieldInfo f in SoundFields(owner))
            {
                if (!string.Equals(f.Name, field, StringComparison.OrdinalIgnoreCase)) continue;
                object value = f.GetValue(owner);
                if (value is AudioClip clip) return clip;
                if (value is AudioSource source) return source != null ? source.clip : null;
            }
            return null;
        }

        static IEnumerable<FieldInfo> SoundFields(Component owner)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            foreach (FieldInfo f in owner.GetType().GetFields(flags))
                if (f.FieldType == typeof(AudioClip) || f.FieldType == typeof(AudioSource)) yield return f;
        }

        static IEnumerable<string> Split(string names)
        {
            foreach (string part in names.Split(','))
            {
                string name = part.Trim();
                if (name.Length > 0) yield return name;
            }
        }

        // ---- When an area loads ----------------------------------------------------------

        /// <summary>Looks for every configured sound not found yet (keeping any
        /// that turn up, so they work in the derby later), and with
        /// DetailedLogging on, updates the sounds file.</summary>
        public void OnAreaLoaded(string area)
        {
            // Plain clips seen for the first time, not from a preload, and not
            // already looked for: find what in this area uses them (one look
            // for all of them), to preload from next time.
            //
            // A sound already kept from an earlier area, still with no preload
            // (nothing there visibly used it), gets a cheaper look in each new
            // area: just the objects named for its owner, if any. Kept, it
            // always looks loaded, so a full look in every area would cost a
            // second or two each time.
            var newlyFound = new List<KeyValuePair<string, AudioClip>>();
            var stillLooking = new List<KeyValuePair<string, AudioClip>>();
            foreach (string names in (_settings().Sounds ?? new DerbySoundSettings()).All())
                foreach (string name in Split(names))
                {
                    if (name.IndexOf(':') >= 0 || _settled.Contains(name)) continue;
                    bool hadIt = _kept.TryGetValue(name, out AudioClip before) && before != null;
                    AudioClip clip = Find(name);
                    if (clip == null) continue;
                    if (_hasNoPreload(name, null))
                    {
                        _settled.Add(name);
                        _log($"Sound \"{name}\" is loaded in {area}; kept (already known to need no preload, or one is being tried).");
                        continue;
                    }
                    if (_hasNoPreload(name, area)) continue;   // looked for here before
                    List<KeyValuePair<string, AudioClip>> into = hadIt ? stillLooking : newlyFound;
                    if (!into.Exists(f => f.Key == name)) into.Add(new KeyValuePair<string, AudioClip>(name, clip));
                }

            try
            {
                if (newlyFound.Count > 0) FindPreloadsFor(newlyFound, area);
                foreach (KeyValuePair<string, AudioClip> s in stillLooking) LookAgainByOwner(s.Key, s.Value, area);
            }
            catch (Exception e)
            {
                _warn($"Looking for what uses sounds in {area} failed: {e}");
            }

            if (_settings().DetailedLogging) UpdateCatalogue(area);
        }

        /// <summary>
        /// At start-up, after preloading: keeps hold of every wanted sound
        /// that's loaded right now. Sounds a preload brings along unseen (the
        /// fountain Hornet's greetings, the Colosseum Zote's tonks) are only
        /// held in memory for a moment; once kept here they stay for the session.
        /// </summary>
        public void KeepWantedSoundsLoadedNow()
        {
            var kept = new List<string>();
            foreach (string names in (_settings().Sounds ?? new DerbySoundSettings()).All())
                foreach (string name in Split(names))
                {
                    if (name.IndexOf(':') >= 0) continue;
                    if (_kept.TryGetValue(name, out AudioClip have) && have != null) continue;
                    if (KeepIfLoaded(name)) kept.Add(name);
                }
            // Everything held now came with the start-up preloads: settled.
            foreach (KeyValuePair<string, AudioClip> k in _kept)
                if (k.Value != null) _settled.Add(k.Key);
            if (kept.Count > 0) _info($"Kept sounds the preloads brought along: {string.Join(", ", kept.ToArray())}.");
        }

        /// <summary>A sound by name, if it's loaded at all; kept if so. For
        /// checking guessed preloads at start-up.</summary>
        public bool KeepIfLoaded(string name)
        {
            AudioClip clip = LoadedClip(name);
            if (clip == null) return false;
            _kept[name] = clip;
            return true;
        }

        // ---- Preloads ---------------------------------------------------------------

        /// <summary>Keeps every clip a preloaded object uses, by clip name.</summary>
        public void KeepClipsFrom(GameObject preloaded, string label)
        {
            var found = new List<KeyValuePair<Component, AudioClip>>();
            ClipsUsedBy(preloaded, found);
            var names = new List<string>();
            foreach (KeyValuePair<Component, AudioClip> use in found)
            {
                AudioClip clip = use.Value;
                if (_kept.ContainsKey(clip.name)) continue;
                _kept[clip.name] = clip;
                names.Add(clip.name);
            }
            if (names.Count > 0) _log($"Preloaded {label}: kept {string.Join(", ", names.ToArray())}.");
            // Normal for a guessed preload: its sounds come along out of sight.
            else _log($"Preloaded {label}: no sounds visibly on it (any it brings come along unseen).");
        }

        /// <summary>
        /// Looks through the current area for objects using <paramref name="clip"/>
        /// and remembers the first as a preload, so the sound is there from
        /// start-up next time.
        /// </summary>
        void FindPreloadsFor(List<KeyValuePair<string, AudioClip>> sounds, string area)
        {
            foreach (KeyValuePair<string, AudioClip> s in sounds)
                _log($"Sound \"{s.Key}\" is loaded in {area}; looking for what uses it.");

            // The Knight's own sounds travel with the Knight: always loaded.
            // Worked out once a session (the Knight is a big look).
            if (_heroClips == null && HeroController.instance != null)
            {
                var heroUses = new List<KeyValuePair<Component, AudioClip>>();
                ClipsUsedBy(HeroController.instance.gameObject, heroUses);
                _heroClips = new HashSet<AudioClip>();
                foreach (KeyValuePair<Component, AudioClip> use in heroUses) _heroClips.Add(use.Value);
            }

            var wanted = new List<KeyValuePair<string, AudioClip>>();
            foreach (KeyValuePair<string, AudioClip> s in sounds)
            {
                if (_heroClips != null && _heroClips.Contains(s.Value))
                {
                    _log($"Sound \"{s.Key}\" is one of the Knight's own: always loaded, no preload needed.");
                    _rememberNoPreload(s.Key);
                    _settled.Add(s.Key);
                }
                else wanted.Add(s);
            }
            if (wanted.Count == 0) return;

            // One look through every loaded scene (not just the active one: some
            // areas come with extra scenes loaded alongside) for all the sounds
            // at once. Each user is "Scene/object/path".
            var usersOf = new Dictionary<AudioClip, List<string>>();
            foreach (KeyValuePair<string, AudioClip> s in wanted)
                if (!usersOf.ContainsKey(s.Value)) usersOf[s.Value] = new List<string>();
            var found = new List<KeyValuePair<Component, AudioClip>>();
            for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
            {
                UnityEngine.SceneManagement.Scene scene = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
                if (!scene.isLoaded) continue;
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    found.Clear();
                    ClipsUsedBy(root, found);
                    foreach (KeyValuePair<Component, AudioClip> use in found)
                    {
                        if (!usersOf.TryGetValue(use.Value, out List<string> users)) continue;
                        string path = scene.name + "/" + PathOf(use.Key.transform);
                        if (!users.Contains(path)) users.Add(path);
                    }
                }
            }

            foreach (KeyValuePair<string, AudioClip> s in wanted)
                Decide(s.Key, usersOf[s.Value], area);
        }

        void Decide(string name, List<string> users, string area)
        {
            if (users.Count == 0)
            {
                // Nothing visibly uses it; it may still come along with an
                // object named for its owner (Hornet's lines with something
                // called Hornet), by a reference this look can't see. Try those
                // at the next start, and see whether the sound comes with them.
                List<string> guesses = GuessOwners(name);
                if (guesses.Count > 0)
                {
                    _info($"Sound \"{name}\" turned up in {area}, but nothing there visibly uses it. Will try preloading " +
                          $"{string.Join("; ", guesses.ToArray())} from the next start, and keep that if the sound comes with it.");
                    _rememberGuess(name, guesses);
                }
                else
                {
                    _info($"Sound \"{name}\" turned up in {area}, but nothing there visibly uses it, so it can't be " +
                          "preloaded from here. It's kept until the game closes, and looked for again in other areas " +
                          "(anything there named for its owner).");
                    _info($"  The objects in {area}, to guess from by hand (SoundPreloads takes \"{area}/name\"): {RootNames(area)}");
                    _rememberNoPreload($"{name} ({area})");
                }
                return;
            }

            // Used by Dirtmouth itself: it's there whenever the derby is.
            if (area == DerbyArea && users.Exists(u => u.StartsWith(DerbyArea + "/", StringComparison.Ordinal)))
            {
                _log($"Sound \"{name}\" is used in Dirtmouth itself, where the derby is: no preload needed.");
                _rememberNoPreload(name);
                _settled.Add(name);
                return;
            }

            // Objects the game spawned during play ("(Clone)") aren't in the area
            // when it loads, so they can't be preloaded by path.
            string placed = users.Find(u => u.IndexOf("(Clone)", StringComparison.Ordinal) < 0);
            if (placed == null)
            {
                _info($"Sound \"{name}\" turned up in {area}, used only by objects spawned during play " +
                      $"({string.Join("; ", users.ToArray())}), which can't be preloaded by path. " +
                      "It's kept until the game closes, and looked for again in other areas.");
                _rememberNoPreload($"{name} ({area})");
                return;
            }

            _info($"Sound \"{name}\" turned up in {area}, used by: {string.Join("; ", users.ToArray())}. " +
                  $"Added \"{placed}\" to SoundPreloads, so from the next start it's loaded from the beginning.");
            _rememberPreload(placed);
            _settled.Add(name);
        }

        /// <summary>
        /// The cheaper look for a sound already kept: objects in this area named
        /// for its owner ("chain" for chain_cut). If one visibly uses the
        /// sound, it's learned as a preload; if they're there but don't
        /// visibly use it, they're tried as a guess at the next start. With
        /// none here, there's nothing to learn from this area.
        /// </summary>
        void LookAgainByOwner(string name, AudioClip clip, string area)
        {
            List<KeyValuePair<string, GameObject>> owners = OwnerObjects(name);
            if (owners.Count == 0) return;

            var users = new List<string>();
            var found = new List<KeyValuePair<Component, AudioClip>>();
            foreach (KeyValuePair<string, GameObject> owner in owners)
            {
                found.Clear();
                ClipsUsedBy(owner.Value, found);
                string sceneName = owner.Value.scene.name;
                foreach (KeyValuePair<Component, AudioClip> use in found)
                {
                    if (use.Value != clip && !string.Equals(use.Value.name, name, StringComparison.OrdinalIgnoreCase)) continue;
                    string path = sceneName + "/" + PathOf(use.Key.transform);
                    if (!users.Contains(path)) users.Add(path);
                }
            }
            if (users.Count > 0)
            {
                Decide(name, users, area);
                return;
            }

            var guesses = owners.ConvertAll(o => o.Key);
            _info($"Sound \"{name}\" (kept from earlier): {area} has {string.Join("; ", guesses.ToArray())}, named for its " +
                  "owner. Nothing there visibly uses it, so they'll be tried as preloads from the next start, and kept if " +
                  "the sound comes with them.");
            _rememberGuess(name, guesses);
        }

        /// <summary>
        /// Objects in the loaded scenes named for a sound's owner: the sound's
        /// first word ("Hornet" for Hornet_Dialogue_Generic_02), if it's a word
        /// of four letters or more. The outermost matches only (a match's
        /// children come along with it), not spawned ones, at most three.
        /// </summary>
        static List<string> GuessOwners(string name) => OwnerObjects(name).ConvertAll(o => o.Key);

        /// <summary>GuessOwners' objects, with their "Area/path".</summary>
        static List<KeyValuePair<string, GameObject>> OwnerObjects(string name)
        {
            var guesses = new List<KeyValuePair<string, GameObject>>();
            int end = 0;
            while (end < name.Length && char.IsLetter(name[end])) end++;
            if (end < 4) return guesses;
            string owner = name.Substring(0, end);

            for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount && guesses.Count < 3; i++)
            {
                UnityEngine.SceneManagement.Scene scene = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
                if (!scene.isLoaded) continue;
                var stack = new Stack<Transform>();
                foreach (GameObject root in scene.GetRootGameObjects()) stack.Push(root.transform);
                while (stack.Count > 0 && guesses.Count < 3)
                {
                    Transform t = stack.Pop();
                    if (t.name.IndexOf("(Clone)", StringComparison.Ordinal) >= 0) continue;
                    if (t.name.IndexOf(owner, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        string path = scene.name + "/" + PathOf(t);
                        if (!guesses.Exists(g => g.Key == path)) guesses.Add(new KeyValuePair<string, GameObject>(path, t.gameObject));
                        continue;
                    }
                    for (int c = t.childCount - 1; c >= 0; c--) stack.Push(t.GetChild(c));
                }
            }
            return guesses;
        }

        /// <summary>The top-level objects of an area's scene, for the log.</summary>
        static string RootNames(string area)
        {
            for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
            {
                UnityEngine.SceneManagement.Scene scene = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
                if (!scene.isLoaded || scene.name != area) continue;
                var names = new List<string>();
                foreach (GameObject root in scene.GetRootGameObjects())
                    if (root.name.IndexOf("(Clone)", StringComparison.Ordinal) < 0) names.Add(root.name);
                names.Sort(StringComparer.OrdinalIgnoreCase);
                return names.Count == 0 ? "(none)" : string.Join("; ", names.ToArray());
            }
            return "(scene not found)";
        }

        static string PathOf(Transform t)
        {
            string path = t.name;
            for (Transform p = t.parent; p != null; p = p.parent) path = p.name + "/" + path;
            return path;
        }

        /// <summary>
        /// Every clip an object and its children use: on audio sources, in any
        /// script's fields (including lists and the game's clip tables), and in
        /// PlayMaker state machine actions, where most enemy sounds live. All
        /// found by reflection, so nothing here depends on PlayMaker's types.
        /// </summary>
        static void ClipsUsedBy(GameObject go, List<KeyValuePair<Component, AudioClip>> into)
        {
            var prefabsSeen = new HashSet<int>();
            ClipsUsedBy(go, into, null, 0, prefabsSeen);
        }

        /// <summary>
        /// The scan itself. Objects can also hold sounds on things they spawn:
        /// a death effect, a burst, a projectile, kept as a prefab (an object
        /// that isn't in any area). Those are followed (three levels deep), and
        /// their sounds credited to the object in the area that refers to them,
        /// since preloading that object brings the prefab along.
        /// </summary>
        static void ClipsUsedBy(GameObject go, List<KeyValuePair<Component, AudioClip>> into,
            Component creditTo, int prefabLevel, HashSet<int> prefabsSeen)
        {
            foreach (Component c in go.GetComponentsInChildren<Component>(true))
            {
                if (c == null) continue;
                Component credit = creditTo != null ? creditTo : c;
                var prefabs = new List<GameObject>();
                try
                {
                    if (c is AudioSource source)
                    {
                        if (source.clip != null) into.Add(new KeyValuePair<Component, AudioClip>(credit, source.clip));
                        continue;
                    }
                    var clips = new List<AudioClip>();
                    if (c is Animator animator)
                    {
                        // Animations can carry their own sounds: an animation
                        // event handing a clip to a script as it plays.
                        RuntimeAnimatorController controller = animator.runtimeAnimatorController;
                        if (controller != null) EventClips(controller.animationClips, clips, prefabs);
                    }
                    else if (c is Animation legacy)
                    {
                        var animations = new List<AnimationClip>();
                        foreach (AnimationState state in legacy)
                            if (state != null && state.clip != null) animations.Add(state.clip);
                        EventClips(animations, clips, prefabs);
                    }
                    else if (!(c is MonoBehaviour)) continue;
                    else if (c.GetType().Name == "PlayMakerFSM")
                    {
                        FsmClips(c, clips, prefabs);
                        FsmVariableClips(c, clips, prefabs);
                    }
                    else ClipsInFields(c, clips, prefabs, 0);
                    foreach (AudioClip clip in clips) into.Add(new KeyValuePair<Component, AudioClip>(credit, clip));
                }
                catch (Exception)
                {
                    // Something unreadable on one component: skip it.
                }

                if (prefabLevel >= 3) continue;
                foreach (GameObject prefab in prefabs)
                    if (prefab != null && prefabsSeen.Add(prefab.GetInstanceID()))
                        ClipsUsedBy(prefab, into, credit, prefabLevel + 1, prefabsSeen);
            }
        }

        /// <summary>
        /// A state machine's actions. Each state's actions are also read from
        /// their saved form (the state's ActionData, whose object list holds
        /// every clip and prefab its actions refer to): a machine that has
        /// never run, on an object not yet switched on, hasn't unpacked its
        /// actions, so they can look empty. (Added for chain_cut, loaded in the
        /// Nightmare Lantern's room with nothing visibly using it.) A machine built from a shared
        /// template is read from the template too.
        /// </summary>
        /// <summary>Clips (and prefabs) handed out by animation events.</summary>
        static void EventClips(IEnumerable<AnimationClip> animations, List<AudioClip> into, List<GameObject> prefabs)
        {
            if (animations == null) return;
            foreach (AnimationClip animation in animations)
            {
                if (animation == null) continue;
                foreach (AnimationEvent e in animation.events)
                    if (e != null) ClipsInValue(e.objectReferenceParameter, into, prefabs, 0);
            }
        }

        static void FsmClips(Component fsm, List<AudioClip> into, List<GameObject> prefabs)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var machines = new List<object>();
            object own = fsm.GetType().GetProperty("Fsm", flags)?.GetValue(fsm, null);
            if (own != null) machines.Add(own);
            object template = fsm.GetType().GetProperty("FsmTemplate", flags)?.GetValue(fsm, null);
            if (template is UnityEngine.Object t && t != null)
            {
                object shared = template.GetType().GetField("fsm", flags)?.GetValue(template);
                if (shared != null) machines.Add(shared);
            }

            foreach (object machine in machines)
            {
                if (!(machine.GetType().GetProperty("States", flags)?.GetValue(machine, null) is Array states)) continue;
                foreach (object state in states)
                {
                    if (state == null) continue;
                    try
                    {
                        if (state.GetType().GetProperty("Actions", flags)?.GetValue(state, null) is Array actions)
                            foreach (object action in actions)
                                if (action != null) ClipsInFields(action, into, prefabs, 0);
                    }
                    catch (Exception)
                    {
                        // Unpacking failed: the saved form below still has them.
                    }
                    object saved = state.GetType().GetProperty("ActionData", flags)?.GetValue(state, null)
                                   ?? state.GetType().GetField("actionData", flags)?.GetValue(state);
                    if (saved != null) ClipsInFields(saved, into, prefabs, 0);
                }
            }
        }

        /// <summary>
        /// A state machine's variables: the game often keeps a sound (or the
        /// effect it spawns) in a variable that its actions refer to by name,
        /// rather than in the action itself.
        /// </summary>
        static void FsmVariableClips(Component fsm, List<AudioClip> into, List<GameObject> prefabs)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            object variables = fsm.GetType().GetProperty("FsmVariables", flags)?.GetValue(fsm, null);
            if (variables != null) ClipsInFields(variables, into, prefabs, 0);
        }

        /// <summary>Clips in an object's fields: a clip, a list of them, a
        /// PlayMaker FsmObject holding one, or (a couple of levels down) a
        /// clip table or plain data holding any of those. Prefabs it refers to
        /// are collected into <paramref name="prefabs"/> to be looked through
        /// next.</summary>
        static void ClipsInFields(object owner, List<AudioClip> into, List<GameObject> prefabs, int depth)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            for (Type t = owner.GetType();
                 t != null && t != typeof(MonoBehaviour) && t != typeof(ScriptableObject) && t != typeof(object);
                 t = t.BaseType)
                foreach (FieldInfo f in t.GetFields(flags | BindingFlags.DeclaredOnly))
                    ClipsInValue(f.GetValue(owner), into, prefabs, depth);
        }

        /// <summary>A prefab: an object kept as an asset, in no area.</summary>
        static bool IsPrefab(GameObject g) => g != null && !g.scene.IsValid();

        static void ClipsInValue(object value, List<AudioClip> into, List<GameObject> prefabs, int depth)
        {
            switch (value)
            {
                case null:
                    return;
                case AudioClip clip:
                    if (clip != null) into.Add(clip);
                    return;
                case string _:
                    return;
                case ScriptableObject table when depth < 3:
                    if (table != null) ClipsInFields(table, into, prefabs, depth + 1);
                    return;
                case GameObject g:
                    if (IsPrefab(g)) prefabs.Add(g);
                    return;
                case Component part:
                    if (part != null && IsPrefab(part.gameObject)) prefabs.Add(part.gameObject);
                    return;
                case UnityEngine.Object _:
                    return;   // other objects (a Transform lists its children: not followed)
                case System.Collections.IEnumerable list when depth < 4:
                    // Long lists (mesh data and the like) never hold sounds past
                    // their first few hundred entries; stop early to stay quick.
                    int seen = 0;
                    foreach (object item in list)
                    {
                        if (++seen > 256) break;
                        ClipsInValue(item, into, prefabs, depth + 1);
                    }
                    return;
            }

            Type type = value.GetType();
            // (Deep enough for a random sound table's entries: table, list, entry, clip.)
            if (type.IsPrimitive || type.IsEnum || depth >= 3) return;

            // PlayMaker's FsmObject and FsmGameObject (and similar wrappers): a
            // Value holding the clip, or a prefab to look through.
            PropertyInfo held = type.GetProperty("Value", BindingFlags.Instance | BindingFlags.Public);
            if (held != null && typeof(UnityEngine.Object).IsAssignableFrom(held.PropertyType) && held.GetIndexParameters().Length == 0)
            {
                object inside = held.GetValue(value, null);
                if (inside is AudioClip c && c != null) into.Add(c);
                else if (inside is GameObject g && IsPrefab(g)) prefabs.Add(g);
                // A random sound table held by a state machine action or variable.
                else if (inside is ScriptableObject table && table != null && depth < 3)
                    ClipsInFields(table, into, prefabs, depth + 1);
                return;
            }

            // Plain data (the game's audio event structs and the like).
            if (type.Namespace == null || !type.Namespace.StartsWith("System"))
                ClipsInFields(value, into, prefabs, depth + 1);
        }

        /// <summary>
        /// Writes FrontyardBaseball.Sounds.txt next to ModLog.txt: the Knight's
        /// and the menus' sound fields, and every sound clip seen loaded so
        /// far with the area it was first seen in. Rewritten when new sounds
        /// turn up.
        /// </summary>
        void UpdateCatalogue(string area)
        {
            int before = _catalogue.Count;
            foreach (AudioClip clip in Resources.FindObjectsOfTypeAll<AudioClip>())
                if (clip != null && !string.IsNullOrEmpty(clip.name) && !_catalogue.ContainsKey(clip.name))
                    _catalogue[clip.name] = area;
            if (_catalogueWritten && _catalogue.Count == before) return;

            var lines = new List<string>
            {
                "Sounds for Frontyard Baseball. Put any names below, comma separated, into",
                "the Sounds settings in FrontyardBaseball.GlobalSettings.json (game closed).",
                "With several names, one is picked at random each time.",
                ""
            };

            HeroController hc = HeroController.instance;
            HeroAudioController heroAudio = hc != null ? hc.GetComponent<HeroAudioController>() : null;
            if (heroAudio != null)
            {
                lines.Add("The Knight's sounds (always loaded):");
                foreach (FieldInfo f in SoundFields(heroAudio))
                    lines.Add($"  hero:{f.Name}   ({ClipName(ClipField(heroAudio, f.Name))})");
                lines.Add("");
            }

            Component menu = MenuAudio();
            if (menu != null)
            {
                lines.Add("Menu sounds (always loaded):");
                foreach (FieldInfo f in SoundFields(menu))
                    lines.Add($"  menu:{f.Name}   ({ClipName(ClipField(menu, f.Name))})");
                lines.Add("");
            }

            lines.Add("Other sounds, with the area each was first seen in. One that wasn't");
            lines.Add("loaded in Dirtmouth works once you've been where it's loaded (the mod");
            lines.Add("keeps it from then on, until the game is closed):");
            foreach (KeyValuePair<string, string> entry in _catalogue)
                lines.Add($"  {entry.Key}   ({entry.Value})");

            string path = Path.Combine(Application.persistentDataPath, "FrontyardBaseball.Sounds.txt");
            try
            {
                File.WriteAllLines(path, lines.ToArray());
                _catalogueWritten = true;
                _log($"Sound list updated: {_catalogue.Count} sounds in FrontyardBaseball.Sounds.txt.");
            }
            catch (Exception e)
            {
                _warn("Couldn't write FrontyardBaseball.Sounds.txt: " + e.Message);
            }
        }

        static string ClipName(AudioClip clip) => clip != null ? clip.name : "no clip";

        // ---- The soundtrack -----------------------------------------------------------

        /// <summary>
        /// A piece of music: one clip, or several layers of the same length that
        /// loop together, each coming in (fading up) once the player has hit
        /// its number of home runs, as the Path of Pain's strings build up.
        /// </summary>
        sealed class Track
        {
            public AudioClip[] Layers;
            public int[] ComeInAt;
            public float Volume;
            public string Name => Layers.Length == 1 ? Layers[0].name : string.Join(" + ", Array.ConvertAll(Layers, c => c.name));

            public bool SameMusic(Track other)
            {
                if (other == null || other.Layers.Length != Layers.Length) return false;
                for (int i = 0; i < Layers.Length; i++) if (other.Layers[i] != Layers[i]) return false;
                return true;
            }
        }

        readonly List<AudioSource> _layers = new List<AudioSource>();
        readonly List<float> _layerLevel = new List<float>();   // 0 to 1, each layer's own fade
        Track _track, _nextTrack;
        int _musicProgress;       // home runs so far, for layered tracks
        float _musicLevel;        // 0 to 1, follows the derby's fade
        float _trackFade = 1f;    // 0 to 1: a switch between tracks dips through 0
        bool _trackFadingIn;
        bool _musicHeld;
        AudioMixerGroup _musicGroup;
        readonly List<AudioSource> _pausedGameMusic = new List<AudioSource>();
        const float TrackFadeSeconds = 0.6f;
        const float LayerFadeSeconds = 2f;

        /// <summary>One of the named clips, picked at random, as a track.</summary>
        Track OneClip(string names, float volume)
        {
            AudioClip clip = Pick(names);
            return clip == null ? null : new Track { Layers = new[] { clip }, ComeInAt = new[] { 0 }, Volume = volume };
        }

        /// <summary>
        /// Layers that play together: every named clip, each coming in at the
        /// matching number in <paramref name="comeInAt"/> (comma separated home
        /// runs; missing numbers mean from the start). Layers that can't be
        /// found are left out; null if none can.
        /// </summary>
        Track Layered(string names, string comeInAt, float volume)
        {
            string[] counts = (comeInAt ?? "").Split(',');
            var clips = new List<AudioClip>();
            var at = new List<int>();
            int i = 0;
            foreach (string name in Split(names))
            {
                int n = 0;
                if (i < counts.Length) int.TryParse(counts[i].Trim(), out n);
                i++;
                AudioClip clip = Find(name);
                if (clip == null)
                {
                    if (_warned.Add(name)) _warn($"Music layer \"{name}\" isn't loaded (yet). See FrontyardBaseball.Sounds.txt for what is.");
                    continue;
                }
                clips.Add(clip);
                at.Add(Math.Max(0, n));
            }
            return clips.Count == 0 ? null : new Track { Layers = clips.ToArray(), ComeInAt = at.ToArray(), Volume = volume };
        }

        /// <summary>Starts one of the named tracks looping (see StartTrack).</summary>
        public void StartMusic(string names, float volume) => StartTrack(OneClip(names, volume));

        /// <summary>Changes to one of the named tracks (see SwitchTrack).</summary>
        public void SwitchMusic(string names, float volume) => SwitchTrack(OneClip(names, volume));

        /// <summary>Changes to layers that build up with home runs (see Layered
        /// and SwitchTrack).</summary>
        public void SwitchLayeredMusic(string names, string comeInAt, float volume) =>
            SwitchTrack(Layered(names, comeInAt, volume));

        /// <summary>
        /// Starts a track looping, in place of the area's music: the game's own
        /// music is paused until StopMusic. Plays through the game's music
        /// mixer, so its music volume applies. Starts silent; SetMusicLevel
        /// brings it up.
        /// </summary>
        void StartTrack(Track track)
        {
            StopMusic();
            if (track == null) return;
            _musicGroup = PauseGameMusic();
            _musicLevel = 0f;
            _trackFade = 1f;
            _trackFadingIn = false;
            _musicHeld = false;
            Play(track);
            _log($"Music: \"{track.Name}\" through " +
                  $"{(_musicGroup != null ? "the music mixer (" + _musicGroup.name + ")" : "the sound effects mixer")}; " +
                  $"paused {_pausedGameMusic.Count} of the game's music sources.");
        }

        /// <summary>
        /// Changes to another track: the playing one fades out, then the new one
        /// fades in from its start. The same music just changes loudness. A
        /// track that can't be found leaves the playing one on.
        /// </summary>
        void SwitchTrack(Track track)
        {
            if (track == null) return;
            if (_track == null)
            {
                // Nothing playing yet (the first track wasn't found): start fresh,
                // at the level the derby's fade is at.
                float level = _musicLevel;
                StartTrack(track);
                SetMusicLevel(level);
                return;
            }
            if (track.SameMusic(_track) && _nextTrack == null)
            {
                _track.Volume = track.Volume;
                ApplyMusicVolume();
                return;
            }
            _nextTrack = track;
            _trackFadingIn = false;
        }

        /// <summary>Starts every layer of a track at the same moment, so they
        /// stay together as they loop; layers not yet earned start silent.</summary>
        void Play(Track track)
        {
            _track = track;
            while (_layers.Count < track.Layers.Length)
            {
                var go = new GameObject("Frontyard Baseball Music " + (_layers.Count + 1));
                UnityEngine.Object.DontDestroyOnLoad(go);
                AudioSource source = go.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.loop = true;
                source.spatialBlend = 0f;
                source.ignoreListenerPause = true;
                _layers.Add(source);
                _layerLevel.Add(0f);
            }
            AudioMixerGroup group = _musicGroup != null ? _musicGroup : Source(ref _source, "Frontyard Baseball Sounds").outputAudioMixerGroup;
            double startAt = AudioSettings.dspTime + 0.1;
            for (int i = 0; i < _layers.Count; i++)
            {
                AudioSource source = _layers[i];
                source.Stop();
                if (i >= track.Layers.Length)
                {
                    source.clip = null;
                    continue;
                }
                AudioClip clip = track.Layers[i];
                if (clip.loadState == AudioDataLoadState.Unloaded) clip.LoadAudioData();
                source.outputAudioMixerGroup = group;
                source.clip = clip;
                _layerLevel[i] = _musicProgress >= track.ComeInAt[i] ? 1f : 0f;
                source.PlayScheduled(startAt);
            }
            ApplyMusicVolume();
        }

        /// <summary>Home runs so far this game: layered music brings in each
        /// layer as its number comes up (fading over two seconds).</summary>
        public void SetMusicProgress(int homeRuns)
        {
            _musicProgress = Math.Max(0, homeRuns);
        }

        /// <summary>Moves fades along (between tracks, and layers coming in);
        /// called every frame.</summary>
        public void UpdateMusic(float deltaTime)
        {
            if (_track == null || _musicHeld) return;
            float step = deltaTime / TrackFadeSeconds;
            if (_nextTrack != null)
            {
                _trackFade -= step;
                if (_trackFade <= 0f)
                {
                    _trackFade = 0f;
                    Track next = _nextTrack;
                    _nextTrack = null;
                    _trackFadingIn = true;
                    Play(next);
                    _log($"Music: now \"{next.Name}\".");
                }
            }
            else if (_trackFadingIn)
            {
                _trackFade += step;
                if (_trackFade >= 1f) { _trackFade = 1f; _trackFadingIn = false; }
            }

            float layerStep = deltaTime / LayerFadeSeconds;
            for (int i = 0; i < _track.Layers.Length && i < _layerLevel.Count; i++)
            {
                float target = _musicProgress >= _track.ComeInAt[i] ? 1f : 0f;
                _layerLevel[i] = Mathf.MoveTowards(_layerLevel[i], target, layerStep);
            }
            ApplyMusicVolume();
        }

        /// <summary>How far up the soundtrack is, 0 to 1 (with the fade).</summary>
        public void SetMusicLevel(float level)
        {
            _musicLevel = Mathf.Clamp01(level);
            ApplyMusicVolume();
        }

        /// <summary>Silences the soundtrack while the derby waits (the game
        /// paused, or in the background), and brings it back after. The layers
        /// keep playing silently rather than pausing: they were started on the
        /// same sample and are never touched again, so they can't drift apart.
        /// (Pausing them and seeking the others back onto the first, which
        /// this did before, left them out of step: the game streams its
        /// music, and a stream can't seek to an exact sample.)</summary>
        public void HoldMusic(bool hold)
        {
            if (_track == null || hold == _musicHeld) return;
            _musicHeld = hold;
            ApplyMusicVolume();
        }

        /// <summary>Stops the soundtrack and lets the game's music carry on.</summary>
        public void StopMusic()
        {
            foreach (AudioSource source in _layers)
            {
                if (source == null) continue;
                source.Stop();
                source.clip = null;
            }
            _track = _nextTrack = null;
            _musicProgress = 0;
            _trackFadingIn = false;
            _trackFade = 1f;
            _musicHeld = false;
            foreach (AudioSource s in _pausedGameMusic)
                if (s != null) s.UnPause();
            _pausedGameMusic.Clear();
        }

        void ApplyMusicVolume()
        {
            if (_track == null) return;
            float overall = _musicHeld ? 0f : Mathf.Max(0f, _track.Volume) * _musicLevel * _trackFade;
            for (int i = 0; i < _layers.Count; i++)
                if (_layers[i] != null) _layers[i].volume = i < _layerLevel.Count ? overall * _layerLevel[i] : 0f;
        }

        /// <summary>
        /// Pauses whatever of the game's music is playing, and returns the top
        /// group of the game's music mixer for the soundtrack to play through.
        /// The music mixer's channels (Main, Action and so on) are turned up
        /// and down by the area: by Dirtmouth's well, the one its music uses
        /// can be silent. The top group sits above all that and still follows
        /// the player's music volume. The game's music sources are its
        /// AudioManager's (found by field name); failing that, any source
        /// playing through a mixer named like Music.
        /// </summary>
        AudioMixerGroup PauseGameMusic()
        {
            var sources = new List<AudioSource>();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            try
            {
                GameManager gm = GameManager.instance;
                object manager = gm == null ? null
                    : gm.GetType().GetProperty("AudioManager", flags)?.GetValue(gm, null)
                      ?? gm.GetType().GetField("audioManager", flags)?.GetValue(gm);
                if (manager != null)
                    foreach (FieldInfo f in manager.GetType().GetFields(flags))
                    {
                        if (f.Name.IndexOf("music", StringComparison.OrdinalIgnoreCase) < 0) continue;
                        if (f.GetValue(manager) is AudioSource one && one != null) sources.Add(one);
                        else if (f.GetValue(manager) is AudioSource[] many)
                            foreach (AudioSource s in many) if (s != null) sources.Add(s);
                    }
            }
            catch (Exception e)
            {
                _log("Couldn't read the game's music sources: " + e.Message);
            }

            if (sources.Count == 0)
                foreach (AudioSource s in UnityEngine.Object.FindObjectsOfType<AudioSource>())
                {
                    AudioMixer itsMixer = s != null && s.outputAudioMixerGroup != null ? s.outputAudioMixerGroup.audioMixer : null;
                    if (itsMixer != null && itsMixer.name.IndexOf("Music", StringComparison.OrdinalIgnoreCase) >= 0) sources.Add(s);
                }

            AudioMixer mixer = null;
            foreach (AudioSource s in sources)
            {
                if (_layers.Contains(s)) continue;
                if (mixer == null && s.outputAudioMixerGroup != null) mixer = s.outputAudioMixerGroup.audioMixer;
                if (!s.isPlaying) continue;
                s.Pause();
                _pausedGameMusic.Add(s);
            }
            if (mixer == null) return null;   // the sound effects mixer will do

            // The mixer's top group comes first in a search for every group.
            AudioMixerGroup[] groups = mixer.FindMatchingGroups(string.Empty);
            return groups != null && groups.Length > 0 ? groups[0] : null;
        }

        // ---- Hushing the area -----------------------------------------------------

        readonly List<AudioSource> _hushed = new List<AudioSource>();
        bool _hushing;

        /// <summary>
        /// While on, every sound that isn't the derby's own is muted (Zote
        /// chattering just off-screen, the wind, the Knight), checked every
        /// frame so ones that start later are caught too. Off unmutes exactly
        /// the ones this muted.
        /// </summary>
        public void HushOtherSounds(bool hush)
        {
            _hushing = hush;
            if (hush)
            {
                HushNow();
                return;
            }
            foreach (AudioSource s in _hushed)
                if (s != null) s.mute = false;
            _hushed.Clear();
        }

        /// <summary>Catches sounds that started since the last frame.</summary>
        public void UpdateHush()
        {
            if (_hushing) HushNow();
        }

        void HushNow()
        {
            foreach (AudioSource s in UnityEngine.Object.FindObjectsOfType<AudioSource>())
            {
                if (s == null || s.mute || IsOwn(s)) continue;
                s.mute = true;
                _hushed.Add(s);
            }
        }

        bool IsOwn(AudioSource s) => s == _source || s == _voiceSource || _layers.Contains(s);

        public void Destroy()
        {
            HushOtherSounds(false);
            StopMusic();
            if (_source != null) UnityEngine.Object.Destroy(_source.gameObject);
            if (_voiceSource != null) UnityEngine.Object.Destroy(_voiceSource.gameObject);
            foreach (AudioSource layer in _layers) if (layer != null) UnityEngine.Object.Destroy(layer.gameObject);
            _layers.Clear();
            _layerLevel.Clear();
            _source = _voiceSource = null;
        }
    }
}
