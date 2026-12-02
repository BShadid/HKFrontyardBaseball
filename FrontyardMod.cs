using System.Collections.Generic;
using System.Reflection;
using GlobalEnums;
using Modding;
using UnityEngine;

namespace FrontyardBaseball
{
    /// <summary>
    /// Frontyard Baseball, the home run derby from CSE40166 (Fall 2017), ported
    /// from three.js and Cannon.js into Hollow Knight. A bat leans against a
    /// wall in Dirtmouth; press Up next to it to play.
    ///
    /// The mod is split across files by topic:
    ///   FrontyardMod.cs      start-up, the Dirtmouth bat's hooks, handing the
    ///                        Knight over to the derby and back
    ///   FrontyardSettings.cs the settings, and which levels are cleared
    ///   DirtmouthBat.cs      the bat sprite and its Swing prompt
    ///   DerbyRules.cs        the game itself: pitches, swings, scoring (no Unity)
    ///   DerbyRunner.cs       one visit: fades, input, stepping the rules
    ///   DerbyScene.cs        the 3D field, camera and on-screen text
    ///   DerbyMeshes.cs       the meshes, and lighting them without 3D shaders
    ///   DerbySounds.cs       the derby's sounds, borrowed from the game
    ///   DerbyPitcher.cs      Hornet on the mound, and finding her art
    /// </summary>
    public class FrontyardMod : Mod, ITogglableMod, IGlobalSettings<FrontyardSettings>,
        ILocalSettings<FrontyardSaveData>, IMenuMod
    {
        const string Dirtmouth = "Town";

        internal static FrontyardMod Instance;

        FrontyardSettings _settings = new FrontyardSettings();
        DirtmouthBat _bat;
        DerbyRunner _derby;
        DerbySounds _sounds;
        PitcherArt _pitcherArt;
        Font _font;

        // What the derby changed, so exactly that is put back.
        bool _wasInvincible;
        bool _pausePrevented;

        public FrontyardMod() : base("Frontyard Baseball") { }

        public override string GetVersion() => "0.5.11.0";

        // ---- Lifecycle ------------------------------------------------------------

        /// <summary>
        /// Objects always preloaded for the default sounds: the Squit whose
        /// wall hit is the ball landing in the catcher's glove, and the
        /// Fungoon whose final pop is a firework bursting. (Kept out of the settings' own list:
        /// the settings loader adds saved entries to a list's defaults, which
        /// would double them up.)
        /// </summary>
        // Preloaded for the default sounds. The first two use them visibly; the
        // other four bring them along unseen (found by guessing, and kept at
        // start-up; see DerbySounds.KeepWantedSoundsLoadedNow): Hornet's
        // greetings, the tonks, the Path of Pain's string layers, and the
        // fence's chain_cut (the Nightmare Lantern, found by narrowing down six
        // of its room's objects).
        static readonly string[] BuiltInSoundPreloads =
        {
            "Fungus1_02/Mosquito",
            "Fungus2_33/Fungus Flyer",
            "Ruins1_27/Hornet Fountain Encounter",
            "Room_Colosseum_Bronze/Colosseum Manager/Waves/Wave 29/Colosseum Cage Zote",
            "White_Palace_18/Music Region (1)",
            "Cliffs_06/Nightmare Lantern",
        };

        /// <summary>A sound already looked for: settled (SoundsWithoutPreload),
        /// or waiting on a guessed preload to be checked at the next start.</summary>
        /// With an area, also whether it was looked for in that area ("name (Area)").
        bool SoundHasNoPreload(string name, string area) =>
            WithoutPreload(name) || (area != null && WithoutPreload($"{name} ({area})")) ||
            (_settings.SoundPreloadGuesses != null && _settings.SoundPreloadGuesses.ContainsKey(name));

        bool WithoutPreload(string entry) =>
            _settings.SoundsWithoutPreload != null &&
            _settings.SoundsWithoutPreload.Exists(n => string.Equals(n, entry, System.StringComparison.OrdinalIgnoreCase));

        void RememberNoPreload(string name)
        {
            if (_settings.SoundsWithoutPreload == null) _settings.SoundsWithoutPreload = new List<string>();
            if (!_settings.SoundsWithoutPreload.Exists(n => string.Equals(n, name, System.StringComparison.OrdinalIgnoreCase)))
                _settings.SoundsWithoutPreload.Add(name);
        }

        void RememberGuess(string name, List<string> preloads)
        {
            if (_settings.SoundPreloadGuesses == null) _settings.SoundPreloadGuesses = new Dictionary<string, List<string>>();
            _settings.SoundPreloadGuesses[name] = preloads;
        }

        /// <summary>
        /// At start-up, after preloading: each guessed preload either brought
        /// its sound (kept as a SoundPreloads entry from now on) or didn't
        /// (dropped, and the sound isn't looked for again).
        /// </summary>
        void CheckGuessedPreloads(Dictionary<string, Dictionary<string, GameObject>> preloaded)
        {
            if (_settings.SoundPreloadGuesses == null || _settings.SoundPreloadGuesses.Count == 0) return;
            foreach (KeyValuePair<string, List<string>> guess in new List<KeyValuePair<string, List<string>>>(_settings.SoundPreloadGuesses))
            {
                var arrived = new List<string>();
                foreach (string entry in guess.Value ?? new List<string>())
                {
                    int slash = entry.IndexOf('/');
                    if (slash > 0 && preloaded != null && preloaded.TryGetValue(entry.Substring(0, slash), out var area) &&
                        area.TryGetValue(entry.Substring(slash + 1), out GameObject go) && go != null)
                        arrived.Add(entry);
                }
                foreach (string entry in arrived)
                {
                    int slash = entry.IndexOf('/');
                    GameObject go = preloaded[entry.Substring(0, slash)][entry.Substring(slash + 1)];
                    if (go.transform.childCount == 0) continue;
                    var children = new List<string>();
                    foreach (Transform child in go.transform) children.Add(child.name);
                    Log($"  {entry} holds: {string.Join("; ", children.ToArray())}");
                }
                if (arrived.Count > 0 && _sounds.KeepIfLoaded(guess.Key))
                {
                    foreach (string entry in arrived) RememberPreload(entry);
                    Log($"Guessed preload for \"{guess.Key}\" worked ({string.Join("; ", arrived.ToArray())}): kept in SoundPreloads.");
                }
                else
                {
                    // Not from those areas, then; it's still looked for elsewhere.
                    foreach (string entry in guess.Value ?? new List<string>())
                    {
                        int slash = entry.IndexOf('/');
                        if (slash > 0) RememberNoPreload($"{guess.Key} ({entry.Substring(0, slash)})");
                    }
                    Log($"Guessed preload for \"{guess.Key}\" didn't bring it " +
                        $"({(arrived.Count == 0 ? "the objects weren't there" : "the objects came, the sound didn't")}); " +
                        "it'll play once you've been where it loads in a session, and other areas will be tried.");
                }
                _settings.SoundPreloadGuesses.Remove(guess.Key);
            }
        }

        /// <summary>One-off changes to settings saved by earlier versions.</summary>
        void UpgradeSettings()
        {
            if (_settings.SettingsVersion < 1)
            {
                // Sounds marked "nothing to preload" before guessing existed get
                // another look; and Hornet_Fight_Stun_02 is out of her lines.
                _settings.SoundsWithoutPreload?.Clear();
                if (_settings.Sounds != null)
                    _settings.Sounds.PitcherVoice = Without(_settings.Sounds.PitcherVoice, "Hornet_Fight_Stun_02");
                _settings.SettingsVersion = 1;
            }
            if (_settings.SettingsVersion < 2)
            {
                // Her two greetings that never turned up are out of the list.
                if (_settings.Sounds != null)
                    _settings.Sounds.GameStart = Without(_settings.Sounds.GameStart, "Hornet_Dialogue_Generic_04", "Hornet_Greenpath_01");
                _settings.SettingsVersion = 2;
            }
            if (_settings.SettingsVersion < 3)
            {
                // Levels replaced the high score: the new-high-score sound moves to
                // clearing a level.
                DerbySoundSettings s = _settings.Sounds;
                if (s != null && !string.IsNullOrEmpty(s.NewHighScore) && s.NewHighScore.Trim().Length > 0 &&
                    (string.IsNullOrEmpty(s.LevelCleared) || s.LevelCleared.Trim().Length == 0))
                    s.LevelCleared = s.NewHighScore;
                if (s != null) s.NewHighScore = "";
                _settings.SettingsVersion = 3;
            }
            if (_settings.SettingsVersion < 4)
            {
                // Preloads learned in play that are now built in.
                _settings.SoundPreloads?.RemoveAll(p => System.Array.IndexOf(BuiltInSoundPreloads, p) >= 0);
                _settings.SettingsVersion = 4;
            }
            if (_settings.SettingsVersion < 5)
            {
                // The wall became a chain-link fence: its old thud becomes a
                // chain's rattle (left alone if it had been changed).
                if (_settings.Sounds != null && string.Equals(_settings.Sounds.Fence?.Trim(), "hero:hardLanding", System.StringComparison.OrdinalIgnoreCase))
                    _settings.Sounds.Fence = "chain_cut";
                _settings.SettingsVersion = 5;
            }
            if (_settings.SettingsVersion < 6)
            {
                // The look for what uses a sound now reads state machines that
                // haven't run yet: sounds it gave up on get another look.
                _settings.SoundsWithoutPreload?.Clear();
                _settings.SettingsVersion = 6;
            }
            if (_settings.SettingsVersion < 7)
            {
                // Giving up on a sound is now per area: ones given up on
                // everywhere after one area get another look.
                _settings.SoundsWithoutPreload?.Clear();
                _settings.SettingsVersion = 7;
            }
            if (_settings.SettingsVersion < 8)
            {
                // The look now reads animations' sound events too: another look.
                _settings.SoundsWithoutPreload?.Clear();
                _settings.SettingsVersion = 8;
            }
            if (_settings.SettingsVersion < 9)
            {
                // chain_cut (the fence) loads with the Nightmare Lantern's room,
                // Cliffs_06, but nothing there visibly uses it, and the
                // Colosseum's chains didn't bring it. Try the room's likeliest
                // objects at the next start, picked by hand from its object
                // list: the lantern, its breakable rag, Brumm's lantern, the
                // troupe's arrival sound, the dream sycophant, and the props.
                if (_settings.SoundPreloadGuesses == null) _settings.SoundPreloadGuesses = new Dictionary<string, List<string>>();
                _settings.SoundPreloadGuesses["chain_cut"] = new List<string>
                {
                    "Cliffs_06/Nightmare Lantern", "Cliffs_06/break_rag", "Cliffs_06/Brumm Lantern NPV",
                    "Cliffs_06/Grimm Arrival Audio", "Cliffs_06/Sycophant Dream", "Cliffs_06/_Props",
                };
                _settings.SettingsVersion = 9;
            }
            if (_settings.SettingsVersion < 10)
            {
                // All six together brought chain_cut. Narrowing it down: the
                // four that only brought their own sounds are dropped, and
                // Sycophant Dream is tried alone (then _Props, if it isn't it).
                string[] six =
                {
                    "Cliffs_06/Nightmare Lantern", "Cliffs_06/break_rag", "Cliffs_06/Brumm Lantern NPV",
                    "Cliffs_06/Grimm Arrival Audio", "Cliffs_06/Sycophant Dream", "Cliffs_06/_Props",
                };
                _settings.SoundPreloads?.RemoveAll(p => System.Array.IndexOf(six, p) >= 0);
                if (_settings.SoundPreloadGuesses == null) _settings.SoundPreloadGuesses = new Dictionary<string, List<string>>();
                _settings.SoundPreloadGuesses["chain_cut"] = new List<string> { "Cliffs_06/Sycophant Dream" };
                _settings.SettingsVersion = 10;
            }
            if (_settings.SettingsVersion < 11)
            {
                // Sycophant Dream alone didn't bring chain_cut: _Props alone next
                // (its parts are logged, to narrow it further).
                _settings.SoundsWithoutPreload?.RemoveAll(e => string.Equals(e, "chain_cut (Cliffs_06)", System.StringComparison.OrdinalIgnoreCase));
                if (_settings.SoundPreloadGuesses == null) _settings.SoundPreloadGuesses = new Dictionary<string, List<string>>();
                _settings.SoundPreloadGuesses["chain_cut"] = new List<string> { "Cliffs_06/_Props" };
                _settings.SettingsVersion = 11;
            }
            if (_settings.SettingsVersion < 12)
            {
                // _Props alone didn't either. Of the four left, the lantern is
                // where you strike to summon the troupe: it alone next.
                _settings.SoundsWithoutPreload?.RemoveAll(e => string.Equals(e, "chain_cut (Cliffs_06)", System.StringComparison.OrdinalIgnoreCase));
                if (_settings.SoundPreloadGuesses == null) _settings.SoundPreloadGuesses = new Dictionary<string, List<string>>();
                _settings.SoundPreloadGuesses["chain_cut"] = new List<string> { "Cliffs_06/Nightmare Lantern" };
                _settings.SettingsVersion = 12;
            }
            if (_settings.SettingsVersion < 13)
            {
                // The lantern is built in now: no need to keep it in the settings.
                _settings.SoundPreloads?.RemoveAll(p => System.Array.IndexOf(BuiltInSoundPreloads, p) >= 0);
                _settings.SoundPreloadGuesses?.Remove("chain_cut");
                _settings.SoundsWithoutPreload?.RemoveAll(e => e.StartsWith("chain_cut", System.StringComparison.OrdinalIgnoreCase));
                _settings.SettingsVersion = 13;
            }
            if (_settings.SettingsVersion < 14)
            {
                // Landing in the field has a sound now (left alone if one was set).
                if (_settings.Sounds != null && string.IsNullOrWhiteSpace(_settings.Sounds.Out))
                    _settings.Sounds.Out = "geo_hit_ground_2";
                _settings.SettingsVersion = 14;
            }
            if (_settings.SettingsVersion < 15)
            {
                // New defaults: all five Path of Pain stages (the viola back
                // in), one at a time; and Hornet's needle spinning as she
                // throws. Settings still on the old defaults move over; ones
                // that had been changed are left alone.
                DerbySoundSettings s = _settings.Sounds;
                if (s != null)
                {
                    if (Same(s.Music3Layers, "S59-55 Final Stage 1, S59-55 Final Stage 3, S59-55 Final Stage 4, S59-55 Final Stage 5")
                        && Same(s.Music3LayerHomeRuns, "0, 0, 13, 25"))
                    {
                        var fresh = new DerbySoundSettings();
                        s.Music3Layers = fresh.Music3Layers;
                        s.Music3LayerHomeRuns = fresh.Music3LayerHomeRuns;
                    }
                    if (string.IsNullOrWhiteSpace(s.Pitch)) s.Pitch = "hornet_needle_thow_spin";
                }
                _settings.SettingsVersion = 15;
            }
        }

        /// <summary>Two comma-separated lists the same, spacing aside.</summary>
        static bool Same(string a, string b) =>
            string.Equals((a ?? "").Replace(" ", ""), (b ?? "").Replace(" ", ""), System.StringComparison.OrdinalIgnoreCase);

        /// <summary>A comma-separated sound list with the named sounds taken out.</summary>
        static string Without(string names, params string[] drop)
        {
            if (names == null) return null;
            var kept = new List<string>();
            foreach (string n in names.Split(','))
            {
                string name = n.Trim();
                if (name.Length > 0 && !System.Array.Exists(drop, d => string.Equals(d, name, System.StringComparison.OrdinalIgnoreCase)))
                    kept.Add(name);
            }
            return string.Join(", ", kept.ToArray());
        }

        /// <summary>The built-in sound preloads plus the ones found in play.</summary>
        List<string> AllSoundPreloads()
        {
            var all = new List<string>(BuiltInSoundPreloads);
            if (_settings.SoundPreloads != null)
                foreach (string entry in _settings.SoundPreloads)
                    if (entry != null && !all.Contains(entry)) all.Add(entry);
            return all;
        }

        /// <summary>Hornet's built-in preloads plus any learned in play.</summary>
        List<string> AllPitcherPreloads()
        {
            var all = new List<string>(PitcherArt.BuiltInPreloads.Values);
            if (_settings.PitcherPreloads != null)
                foreach (string entry in _settings.PitcherPreloads.Values)
                    if (entry != null && !all.Contains(entry)) all.Add(entry);
            return all;
        }

        /// <summary>Objects preloaded for their sounds and for Hornet's art, as
        /// (area, object path).</summary>
        public override List<(string, string)> GetPreloadNames()
        {
            var preloads = new List<(string, string)>();
            UpgradeSettings();
            var entries = AllSoundPreloads();
            foreach (string entry in AllPitcherPreloads())
                if (!entries.Contains(entry)) entries.Add(entry);
            if (_settings.SoundPreloadGuesses != null)
                foreach (List<string> guesses in _settings.SoundPreloadGuesses.Values)
                    if (guesses != null)
                        foreach (string entry in guesses)
                            if (!entries.Contains(entry)) entries.Add(entry);
            foreach (string entry in entries)
            {
                int slash = entry != null ? entry.IndexOf('/') : -1;
                if (slash <= 0 || slash == entry.Length - 1)
                {
                    LogWarn($"SoundPreloads entry \"{entry}\" isn't Area/object/path; skipped.");
                    continue;
                }
                preloads.Add((entry.Substring(0, slash), entry.Substring(slash + 1)));
            }
            return preloads;
        }

        public override void Initialize(Dictionary<string, Dictionary<string, GameObject>> preloadedObjects)
        {
            var timer = System.Diagnostics.Stopwatch.StartNew();
            InitializeWithPreloads(preloadedObjects);
            if (timer.ElapsedMilliseconds > 250) Log($"Start-up took {timer.ElapsedMilliseconds} ms.");
        }

        void InitializeWithPreloads(Dictionary<string, Dictionary<string, GameObject>> preloadedObjects)
        {
            Initialize();
            Log($"Sound preloads: {string.Join("; ", AllSoundPreloads().ToArray())}.");
            Log($"Pitcher preloads: {string.Join("; ", AllPitcherPreloads().ToArray())}.");
            if (_settings.SoundPreloadGuesses != null && _settings.SoundPreloadGuesses.Count > 0)
            {
                var tries = new List<string>();
                foreach (KeyValuePair<string, List<string>> g in _settings.SoundPreloadGuesses)
                    tries.Add($"{g.Key} from {string.Join(" + ", (g.Value ?? new List<string>()).ToArray())}");
                Log($"Trying guessed preloads: {string.Join("; ", tries.ToArray())}.");
            }
            ForgetFailedPitcherPreloads(preloadedObjects);
            if (preloadedObjects != null)
                foreach (KeyValuePair<string, Dictionary<string, GameObject>> area in preloadedObjects)
                    foreach (KeyValuePair<string, GameObject> preloaded in area.Value)
                    {
                        if (preloaded.Value != null)
                        {
                            _sounds.KeepClipsFrom(preloaded.Value, area.Key + "/" + preloaded.Key);
                            _pitcherArt.KeepFrom(preloaded.Value);
                        }
                        else LogWarn($"Preload {area.Key}/{preloaded.Key} came back empty; its sounds will load when you visit.");
                    }
            CheckGuessedPreloads(preloadedObjects);
            _sounds.KeepWantedSoundsLoadedNow();
        }

        public override void Initialize()
        {
            Instance = this;
            if (_sounds == null) _sounds = new DerbySounds(() => _settings, LogWarn, Log, LogDetail, RememberPreload,
                SoundHasNoPreload, RememberNoPreload, RememberGuess);
            if (_pitcherArt == null) _pitcherArt = new PitcherArt(() => _settings, Log);
            ModHooks.HeroUpdateHook -= OnHeroUpdate;
            ModHooks.HeroUpdateHook += OnHeroUpdate;
            ModHooks.BeforeSceneLoadHook -= OnBeforeSceneLoad;
            ModHooks.BeforeSceneLoadHook += OnBeforeSceneLoad;
            UnityEngine.SceneManagement.SceneManager.activeSceneChanged -= OnActiveSceneChanged;
            UnityEngine.SceneManagement.SceneManager.activeSceneChanged += OnActiveSceneChanged;

            // The level rewards as Randomizer item checks, if it's installed.
            if (HasAssembly("RandomizerMod") && HasAssembly("ItemChanger"))
            {
                try
                {
                    HookRandomizer();
                }
                catch (System.Exception e)
                {
                    LogWarn("Couldn't add the level rewards to the Randomizer: " + e);
                }
            }

            // Switched on while standing in Dirtmouth: put the bat out now.
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == Dirtmouth) PlaceBat();
        }

        public void Unload()
        {
            ModHooks.HeroUpdateHook -= OnHeroUpdate;
            ModHooks.BeforeSceneLoadHook -= OnBeforeSceneLoad;
            UnityEngine.SceneManagement.SceneManager.activeSceneChanged -= OnActiveSceneChanged;
            if (_derby != null) _derby.Abandon();
            RemoveBat();
            _sounds?.Destroy();
        }

        public void OnLoadGlobal(FrontyardSettings s) => _settings = s ?? new FrontyardSettings();

        FrontyardSaveData _save = new FrontyardSaveData();
        public void OnLoadLocal(FrontyardSaveData s) => _save = s ?? new FrontyardSaveData();
        public FrontyardSaveData OnSaveLocal() => _save;

        public FrontyardSettings OnSaveGlobal() => _settings;

        // ---- Menu: Options > Mods > Frontyard Baseball -------------------------------

        public bool ToggleButtonInsideMenu => true;

        public List<IMenuMod.MenuEntry> GetMenuData(IMenuMod.MenuEntry? toggleButtonEntry)
        {
            var entries = new List<IMenuMod.MenuEntry>();
            if (toggleButtonEntry.HasValue) entries.Add(toggleButtonEntry.Value);
            entries.Add(new IMenuMod.MenuEntry
            {
                Name = "Bat Placement",
                Description = "While on, Up anywhere in Dirtmouth moves the bat to the Knight.",
                Values = new[] { "Off", "On" },
                Saver = i => _settings.BatPlacement = i == 1,
                Loader = () => _settings.BatPlacement ? 1 : 0
            });
            entries.Add(new IMenuMod.MenuEntry
            {
                Name = "Unlock All Levels",
                Description = "Every level open, for testing. Your cleared levels are kept.",
                Values = new[] { "Off", "On" },
                Saver = i => _settings.UnlockAllLevels = i == 1,
                Loader = () => _settings.UnlockAllLevels ? 1 : 0
            });
            entries.Add(new IMenuMod.MenuEntry
            {
                Name = "Randomizer Checks",
                Description = "With Randomizer 4: each level's clear is an item check in new seeds.",
                Values = new[] { "Off", "On" },
                Saver = i => _settings.RandomizeRewards = i == 1,
                Loader = () => _settings.RandomizeRewards ? 1 : 0
            });
            entries.Add(new IMenuMod.MenuEntry
            {
                Name = "Detailed Logging",
                Description = "Write extra detail to ModLog.txt, for reporting problems.",
                Values = new[] { "Off", "On" },
                Saver = i => _settings.DetailedLogging = i == 1,
                Loader = () => _settings.DetailedLogging ? 1 : 0
            });
            return entries;
        }

        // ---- The bat in Dirtmouth ---------------------------------------------------

        void OnActiveSceneChanged(UnityEngine.SceneManagement.Scene from, UnityEngine.SceneManagement.Scene to)
        {
            if (to.name == Dirtmouth) PlaceBat();
            else RemoveBat();

            // Keep any derby sounds this area has loaded, and list them.
            var timer = System.Diagnostics.Stopwatch.StartNew();
            _sounds?.OnAreaLoaded(to.name);
            if (timer.ElapsedMilliseconds > 250) Log($"Looking after sounds in {to.name} took {timer.ElapsedMilliseconds} ms.");


            // Hornet's art for the pitcher, if this area has it.
            _pitcherArt?.LookAround(to.name);
        }

        void PlaceBat()
        {
            RemoveBat();
            Vector2 foot = BatFoot();
            _bat = DirtmouthBat.Create(foot, _settings.BatLean, PromptFont());
            LogDetail($"Bat placed at ({foot.x:0.00}, {foot.y:0.00}).");
        }

        void RemoveBat()
        {
            if (_bat != null) Object.Destroy(_bat.gameObject);
            _bat = null;
        }

        /// <summary>Where the bat stands by default: against the right side of
        /// the well, as placed in play.</summary>
        static readonly Vector2 WellSpot = new Vector2(187.11f, 7.02f);

        /// <summary>Where the bat stands: the saved spot, or against the well,
        /// dropped onto the ground.</summary>
        Vector2 BatFoot()
        {
            if (_settings.BatX.HasValue && _settings.BatY.HasValue)
                return new Vector2(_settings.BatX.Value, _settings.BatY.Value);

            RaycastHit2D hit = Physics2D.Raycast(WellSpot + new Vector2(0f, 3f), Vector2.down, 20f, LayerMask.GetMask("Terrain"));
            return hit.collider != null ? hit.point : WellSpot;
        }

        static Transform FindBench()
        {
            foreach (GameObject root in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                    if (t.name.StartsWith("RestBench")) return t;
            return null;
        }

        void OnHeroUpdate()
        {
            if (_bat == null || _derby != null) return;
            HeroController hc = HeroController.instance;
            if (hc == null) return;

            bool free = CanPickUpBat(hc);
            bool inReach = free && _bat.InReach(hc);
            _bat.ShowPrompt(inReach && !_settings.BatPlacement);

            HeroActions actions = InputHandler.Instance != null ? InputHandler.Instance.inputActions : null;
            if (actions == null || !free || !actions.up.WasPressed) return;

            if (_settings.BatPlacement)
            {
                MoveBatToKnight(hc);
                return;
            }

            if (_settings.DetailedLogging) LogKnightSpot(hc);
            if (inReach) OpenDerby(hc);
        }

        static bool CanPickUpBat(HeroController hc)
        {
            HeroControllerStates s = hc.cState;
            return hc.acceptingInput
                && !hc.controlReqlinquished
                && s.onGround
                && !s.dashing
                && !s.focusing
                && !s.recoiling
                && !s.transitioning
                && !s.dead
                && !s.hazardDeath
                && !s.hazardRespawning
                && !s.isPaused
                && GameManager.instance != null
                && GameManager.instance.gameState == GameState.PLAYING;
        }

        void MoveBatToKnight(HeroController hc)
        {
            Collider2D body = hc.GetComponent<Collider2D>();
            var foot = new Vector2(hc.transform.position.x,
                body != null ? body.bounds.min.y : hc.transform.position.y);
            _settings.BatX = foot.x;
            _settings.BatY = foot.y;
            _bat.MoveTo(foot, _settings.BatLean);
            Log($"Bat moved to ({foot.x:0.00}, {foot.y:0.00}). Turn Bat Placement off to play.");
        }

        void LogKnightSpot(HeroController hc)
        {
            Transform bench = FindBench();
            string fromBench = bench != null ? $", {hc.transform.position.x - bench.position.x:0.00} from the bench" : "";
            LogDetail($"Up pressed in Dirtmouth at ({hc.transform.position.x:0.00}, {hc.transform.position.y:0.00}){fromBench}.");
        }

        // ---- Handing the Knight to the derby and back -------------------------------

        void OpenDerby(HeroController hc)
        {
            // The Knight stands still, can't be hurt and can't open the pause
            // menu (the pause button leaves the derby instead).
            hc.RelinquishControl();
            Rigidbody2D rb = hc.GetComponent<Rigidbody2D>();
            if (rb != null) rb.velocity = Vector2.zero;
            hc.StopAnimationControl();
            tk2dSpriteAnimator anim = hc.GetComponent<tk2dSpriteAnimator>();
            if (anim != null && anim.GetClipByName("Idle") != null) anim.Play("Idle");

            _wasInvincible = PlayerData.instance.isInvincible;
            PlayerData.instance.isInvincible = true;
            _pausePrevented = SetPauseAllowed(false);

            _bat.ShowPrompt(false);
            _sounds.OnAreaLoaded(Dirtmouth);
            _pitcherArt.LookAround(Dirtmouth);
            if (_settings.HornetPitches && !_pitcherArt.Ready)
                LogDetail("Pitcher: Hornet's art isn't loaded yet, so the mound is empty. Visit her in Greenpath once.");
            _derby = DerbyRunner.Open(DerbyFont(), _settings.HornetPitches ? _pitcherArt : null,
                _save.LevelsCleared, _sounds,
                () =>
                {
                    if (_settings.Sounds == null) _settings.Sounds = new DerbySoundSettings();
                    return _settings;
                },
                OnLevelCleared, OnDerbyLeft);
        }

        /// <summary>A learned pitcher preload that didn't load (the object isn't
        /// where it was found, e.g. made during play) is forgotten, so a better
        /// one can be learned.</summary>
        void ForgetFailedPitcherPreloads(Dictionary<string, Dictionary<string, GameObject>> preloaded)
        {
            if (_settings.PitcherPreloads == null) return;
            foreach (string library in new List<string>(_settings.PitcherPreloads.Keys))
            {
                string entry = _settings.PitcherPreloads[library];
                int slash = entry != null ? entry.IndexOf('/') : -1;
                bool loaded = slash > 0
                    && preloaded != null
                    && preloaded.TryGetValue(entry.Substring(0, slash), out Dictionary<string, GameObject> area)
                    && area.TryGetValue(entry.Substring(slash + 1), out GameObject go)
                    && go != null;
                if (loaded) continue;
                _settings.PitcherPreloads.Remove(library);
                LogWarn($"Pitcher preload {entry} didn't load; forgotten (a better one will be looked for).");
            }
        }

        void RememberPreload(string preload)
        {
            if (System.Array.IndexOf(BuiltInSoundPreloads, preload) >= 0) return;
            if (_settings.SoundPreloads == null) _settings.SoundPreloads = new List<string>();
            if (!_settings.SoundPreloads.Contains(preload)) _settings.SoundPreloads.Add(preload);
        }

        static bool HasAssembly(string name)
        {
            foreach (Assembly a in System.AppDomain.CurrentDomain.GetAssemblies())
                if (a.GetName().Name == name) return true;
            return false;
        }

        /// <summary>Kept out of Initialize, so the Randomizer's types are only
        /// looked at when it's there.</summary>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        void HookRandomizer()
        {
            RandoRewards.Hook(() => _settings.RandomizeRewards);
            Log("Randomizer found: the level rewards can be item checks (Randomizer Checks in the mod menu).");
        }

        /// <summary>Rewards earned in the derby, given when the bat goes down.</summary>
        readonly SortedSet<int> _pendingRewards = new SortedSet<int>();

        /// <summary>A game cleared its level: in this save, the next opens (in
        /// order), and the level's reward is earned if it hasn't been had.</summary>
        void OnLevelCleared(int level)
        {
            string name = DerbyRules.Levels[level - 1].Name;
            if (level == _save.LevelsCleared + 1)
            {
                _save.LevelsCleared = level;
                Log(level < DerbyRules.LevelCount
                    ? $"Cleared level {level} ({name}): level {level + 1} ({DerbyRules.Levels[level].Name}) is open."
                    : $"Cleared level {level} ({name}): every level cleared.");
            }
            if (!RewardHad(level))
            {
                _pendingRewards.Add(level);
                LogDetail($"Level {level} ({name}) reward earned; given when the bat goes down.");
            }
        }

        bool RewardHad(int level)
        {
            bool? randomized = Rewards.RandomizedState?.Invoke(level);
            return randomized ?? VanillaRewardGiven(level);
        }

        bool VanillaRewardGiven(int level) =>
            level == 1 ? _save.GreenpathRewardGiven : level == 2 ? _save.GodhomeRewardGiven : _save.PathOfPainRewardGiven;

        void MarkVanillaRewardGiven(int level)
        {
            if (level == 1) _save.GreenpathRewardGiven = true;
            else if (level == 2) _save.GodhomeRewardGiven = true;
            else _save.PathOfPainRewardGiven = true;
        }

        /// <summary>
        /// Gives what the derby earned: a Randomizer save's item checks through
        /// ItemChanger (which shows its own pop-up), otherwise the relics
        /// themselves, with a note over the bat.
        /// </summary>
        void GivePendingRewards()
        {
            if (_pendingRewards.Count == 0) return;
            var got = new List<string>();
            foreach (int level in _pendingRewards)
            {
                try
                {
                    if (Rewards.GiveRandomized != null && Rewards.GiveRandomized(level))
                    {
                        Log($"Gave level {level}'s item check.");
                        continue;
                    }
                    if (VanillaRewardGiven(level) || PlayerData.instance == null) continue;
                    Rewards.Reward reward = Rewards.ForLevel[level - 1];
                    PlayerData.instance.IncrementInt(reward.PlayerDataCount);
                    PlayerData.instance.SetBool(reward.PlayerDataFound, true);
                    MarkVanillaRewardGiven(level);
                    got.Add(reward.Item);
                    Log($"Gave level {level}'s reward: {reward.Item}.");
                }
                catch (System.Exception e)
                {
                    LogWarn($"Couldn't give level {level}'s reward: {e}");
                }
            }
            _pendingRewards.Clear();
            if (got.Count > 0 && _bat != null) _bat.ShowNote("Got " + string.Join(" and ", got.ToArray()) + "!", 5f);
        }

        /// <summary>The derby is over. <paramref name="graceful"/> is false when
        /// a scene load cut it short: the game is moving the Knight itself, so
        /// only the derby's own hold is let go.</summary>
        void OnDerbyLeft(bool graceful)
        {
            _derby = null;
            if (PlayerData.instance != null) PlayerData.instance.isInvincible = _wasInvincible;
            if (_pausePrevented) SetPauseAllowed(true);
            _pausePrevented = false;

            HeroController hc = HeroController.instance;
            if (hc != null)
            {
                hc.StartAnimationControl();
                if (graceful) hc.RegainControl();
                else hc.controlReqlinquished = false;
            }
            GivePendingRewards();
        }

        string OnBeforeSceneLoad(string sceneName)
        {
            if (_derby != null)
            {
                Log($"Derby closed by a scene load ({sceneName}).");
                _derby.Abandon();
            }
            return sceneName;
        }

        /// <summary>
        /// Lets or stops the pause button opening the pause menu, through the
        /// game's own switch (InputHandler.PreventPause / AllowPause, or its
        /// pauseAllowed field). Looked up by name; returns false if neither
        /// is there, in which case the pause menu can still open over the
        /// derby, and the derby steps aside until it closes.
        /// </summary>
        bool SetPauseAllowed(bool allowed)
        {
            InputHandler ih = InputHandler.Instance;
            if (ih == null) return false;
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

            MethodInfo method = typeof(InputHandler).GetMethod(allowed ? "AllowPause" : "PreventPause", flags, null, System.Type.EmptyTypes, null);
            if (method != null)
            {
                method.Invoke(ih, null);
                return true;
            }

            FieldInfo field = typeof(InputHandler).GetField("pauseAllowed", flags);
            if (field != null && field.FieldType == typeof(bool))
            {
                field.SetValue(ih, allowed);
                return true;
            }

            LogWarn("Couldn't find the game's pause switch; the pause menu may open during the derby.");
            return false;
        }

        // ---- Fonts --------------------------------------------------------------------

        /// <summary>The game's own font if it has one loaded as a plain Unity
        /// font, otherwise Unity's built-in Arial.</summary>
        Font DerbyFont()
        {
            if (_font != null) return _font;
            foreach (string wanted in new[] { "TrajanPro-Bold", "TrajanPro", "Perpetua" })
                foreach (Font f in Resources.FindObjectsOfTypeAll<Font>())
                    if (f.name.StartsWith(wanted)) return _font = f;
            _font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            LogDetail($"Using font: {(_font != null ? _font.name : "none")}.");
            return _font;
        }

        /// <summary>The Swing prompt only shows in the game's own font; Arial
        /// would look out of place in Dirtmouth, so it's left off then.</summary>
        Font PromptFont()
        {
            Font f = DerbyFont();
            return f != null && f.name.StartsWith("Arial") ? null : f;
        }

        // ---- Logging --------------------------------------------------------------------

        void LogDetail(string message)
        {
            if (_settings.DetailedLogging) Log(message);
        }

        internal static void LogWarnStatic(string message) => Instance?.LogWarn(message);

        internal static void LogDetailStatic(string message) => Instance?.LogDetail(message);
    }
}
