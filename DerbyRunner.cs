using System;
using System.Collections;
using GlobalEnums;
using UnityEngine;

namespace FrontyardBaseball
{
    /// <summary>
    /// One visit to the derby, from picking up the bat to putting it down:
    /// fades in, reads the mouse, keyboard or controller, steps the rules at
    /// 60 a second and keeps the scene in step with them, then fades back out
    /// to Dirtmouth.
    /// </summary>
    internal sealed class DerbyRunner : MonoBehaviour
    {
        const float FadeSeconds = 0.35f;
        const float StickAimSpeed = 1.2f;   // aiming-square widths per second
        const float MaxCatchUpSeconds = 0.25f;

        DerbyRules _rules;
        DerbyScene _scene;
        DerbySounds _sounds;
        Func<FrontyardSettings> _settings;
        int _lastPitchHeard, _lastHitHeard;
        bool _hitSoundPending;

        // The home run show: fireworks, and the sky deepening toward night.
        const float ShowDarkness = 0.25f;   // how much further toward night a show takes the sky
        const float PathOfPainDarkness = 0.6f;   // the whole of a Path of Pain game, and its finale
        const float NightFallSeconds = 0.6f;
        const float NightLiftSeconds = 2f;
        float _night, _nightUntil;
        float _showDarkness = ShowDarkness;
        Action<int> _onCleared;
        Action<bool> _onLeft;

        MenuItem _selected = MenuItem.Start;
        int _selectedLevel = 1;
        DerbyPose _beforeLastStep;
        Vector3 _lastMouse;
        float _unstepped;
        bool _playable, _leaving;
        bool _unfocused;   // the game window is in the background: the derby waits

        bool _hadCursor;
        CursorLockMode _hadLock;

        /// <summary>Starts a visit with <paramref name="levelsCleared"/> levels
        /// already cleared. <paramref name="onCleared"/> runs with the level's
        /// number whenever a game clears it; <paramref name="onLeft"/> runs once on the
        /// way out, to hand the Knight back: with true once the screen is
        /// black after the player chose to leave, with false if the visit was
        /// cut short by a scene load.</summary>
        public static DerbyRunner Open(Font font, PitcherArt pitcherArt, int levelsCleared, DerbySounds sounds,
            Func<FrontyardSettings> settings, Action<int> onCleared, Action<bool> onLeft)
        {
            var go = new GameObject("Frontyard Baseball Runner");
            DontDestroyOnLoad(go);
            var runner = go.AddComponent<DerbyRunner>();
            FrontyardSettings saved = settings?.Invoke() ?? new FrontyardSettings();
            runner._rules = new DerbyRules(levelsCleared, saved.UnlockAllLevels, new[]
            {
                saved.Level1HomeRunsToClear, saved.Level2HomeRunsToClear, saved.Level3HomeRunsToClear
            });
            runner._beforeLastStep = DerbyPose.Of(runner._rules);
            runner._scene = new DerbyScene(font, pitcherArt);
            runner._onCleared = onCleared;
            runner._onLeft = onLeft;
            runner._sounds = sounds;
            runner._settings = settings;
            runner._scene.Fireworks.Launched += () => runner.PlaySound(s => s.FireworkLaunch);
            runner._scene.Fireworks.Burst += () => runner.PlaySound(s => s.FireworkBurst);
            runner._hadCursor = Cursor.visible;
            runner._hadLock = Cursor.lockState;
            runner._lastMouse = Input.mousePosition;
            runner.StartCoroutine(runner.Arrive());
            return runner;
        }

        /// <summary>Leaves with a fade, as the pause button does.</summary>
        public void Leave()
        {
            if (_leaving) return;
            _leaving = true;
            _playable = false;
            StartCoroutine(Depart());
        }

        /// <summary>Gone at once, no fade: the game is loading another area or
        /// going back to the title screen.</summary>
        public void Abandon()
        {
            _leaving = true;
            _playable = false;
            StopAllCoroutines();
            Destroy(gameObject);
        }

        // ---- Arriving and leaving ---------------------------------------------

        IEnumerator Arrive()
        {
            yield return Fade(0f, 1f);
            _scene.ShowWorld(true);
            _scene.Sync(_rules, DerbyPose.Of(_rules), _selected, _selectedLevel, BallTrailOn);
            // The soundtrack takes over from the area's music, rising with the
            // fade, and the area's other sounds go quiet.
            _sounds?.StartMusic(Settings.Sounds?.Music, Settings.MusicVolume);
            _sounds?.HushOtherSounds(true);
            yield return Fade(1f, 0f);
            _playable = true;
        }

        IEnumerator Depart()
        {
            yield return Fade(0f, 1f);
            _sounds?.StopMusic();
            _sounds?.HushOtherSounds(false);
            _scene.ShowWorld(false);
            RestoreCursor();
            _onLeft?.Invoke(true);
            _onLeft = null;
            yield return Fade(1f, 0f);
            Destroy(gameObject);
        }

        IEnumerator Fade(float from, float to)
        {
            for (float t = 0f; t < FadeSeconds; t += Time.unscaledDeltaTime)
            {
                SetFade(Mathf.Lerp(from, to, t / FadeSeconds));
                yield return null;
            }
            SetFade(to);
        }

        /// <summary>The screen's fade, with the soundtrack rising and falling
        /// opposite it.</summary>
        void SetFade(float fade)
        {
            _scene.SetFade(fade);
            _sounds?.SetMusicLevel(1f - fade);
        }

        void OnApplicationFocus(bool focused)
        {
            _unfocused = !focused;
            // Don't let the mouse's jump while away count as aiming.
            if (focused) _lastMouse = Input.mousePosition;
        }

        void OnDestroy()
        {
            RestoreCursor();
            _sounds?.StopMusic();
            _sounds?.HushOtherSounds(false);
            _scene?.Destroy();
            _scene = null;
            // Torn down without the fade (a scene load): still hand the Knight back.
            _onLeft?.Invoke(false);
            _onLeft = null;
        }

        // ---- Each frame -----------------------------------------------------------

        void Update()
        {
            if (_scene == null || !_playable) return;

            // The game's own pause menu (losing window focus, say) is drawn
            // under the derby's camera, so get out of its way until it closes.
            bool gamePaused = GameManager.instance != null && GameManager.instance.gameState == GameState.PAUSED;
            _scene.ShowWorld(!gamePaused);
            _sounds?.HoldMusic(gamePaused || _unfocused);
            _sounds?.UpdateMusic(Time.unscaledDeltaTime);
            _sounds?.UpdateHush();
            if (gamePaused) return;

            // In the background (alt-tabbed), the derby holds still, so pitches
            // don't go by unplayed. Hollow Knight itself keeps running.
            if (_unfocused)
            {
                _unstepped = 0f;
                return;
            }

            if (ReadInput()) return;

            _unstepped += Mathf.Min(Time.unscaledDeltaTime, MaxCatchUpSeconds);
            while (_unstepped >= DerbyRules.StepSeconds)
            {
                _beforeLastStep = DerbyPose.Of(_rules);
                _rules.Step();
                _unstepped -= DerbyRules.StepSeconds;
                SoundsForStep();
                ShowsForStep();
            }

            // Show the moving things part of the way between the last two
            // steps, by how far into the next step this frame is.
            DerbyPose pose = DerbyPose.Blend(_beforeLastStep, DerbyPose.Of(_rules),
                _unstepped / DerbyRules.StepSeconds);
            _scene.Sync(_rules, pose, _selected, _selectedLevel, BallTrailOn);
            UpdateNight();
        }

        void LateUpdate()
        {
            // The pointer stays hidden, as in the rest of the game: the aim
            // marker and the selected menu block show where the mouse is. Only
            // a locked pointer is freed, since a locked one doesn't move.
            // (Showing it every frame fought the game, which hides it every
            // frame, and it flickered.)
            if (_playable && _scene != null && _scene.Camera.enabled)
            {
                if (Cursor.visible) Cursor.visible = false;
                if (Cursor.lockState == CursorLockMode.Locked) Cursor.lockState = CursorLockMode.None;
            }
        }

        void RestoreCursor()
        {
            Cursor.visible = _hadCursor;
            Cursor.lockState = _hadLock;
        }

        // ---- Sounds ----------------------------------------------------------------

        FrontyardSettings Settings => _settings?.Invoke() ?? new FrontyardSettings();
        bool BallTrailOn => Settings.BallTrail;
        bool FireworksOn => Settings.Fireworks;

        // A bounce coming down this fast plays the landing sound at full volume;
        // slower ones are quieter in proportion.
        const float LoudBounceSpeed = 12f;

        void PlaySound(Func<DerbySoundSettings, string> which, bool vary = true, float volume = 1f)
        {
            if (_sounds == null) return;
            DerbySoundSettings sounds = Settings.Sounds;
            if (sounds != null) _sounds.Play(which(sounds), vary, volume);
        }

        /// <summary>An event's sound, or another's when it's left blank.</summary>
        static string OrElse(string sound, string fallback) =>
            string.IsNullOrEmpty(sound) || sound.Trim().Length == 0 ? fallback : sound;

        /// <summary>What the last step did: the bat meeting the ball (once per
        /// pitch, though the rules hit it every step they overlap), the end of a
        /// pitch, the end of a game, and a new pitch.</summary>
        void SoundsForStep()
        {
            // The bat's sound waits until the bat and ball part (a step, 1/60 s,
            // later): the rules hit the ball every step they overlap, and the
            // last of those decides where it goes, and so whether it's the big
            // crack of a home run.
            if (_rules.HitThisStep)
            {
                if (_lastHitHeard != _rules.PitchId) _hitSoundPending = true;
                _lastHitHeard = _rules.PitchId;
            }
            else if (_hitSoundPending)
            {
                _hitSoundPending = false;
                bool big = _rules.BallHeadedOut;
                PlaySound(s => big ? OrElse(s.BigHit, s.Hit) : s.Hit);
            }

            if (_rules.HomeRunThisStep) _sounds?.SetMusicProgress(_rules.HomeRuns);

            if (_rules.PitchOverThisStep)
            {
                switch (_rules.LastPitchEnd)
                {
                    case PitchEnd.HomeRun: PlaySound(s => s.HomeRun); break;
                    case PitchEnd.Fence: break;   // heard when the ball reaches the fence (below)
                    case PitchEnd.Caught: PlaySound(s => OrElse(s.Caught, s.Out)); break;
                    default: PlaySound(s => s.Out); break;   // the ball's first landing
                }
            }

            // The ball after its pitch: the fence as it reaches it, and the
            // grass on each bounce, quieter as the bounces die down.
            if (_rules.FenceHitThisStep)
            {
                DerbySoundSettings sounds = Settings.Sounds;
                bool own = sounds != null && !string.IsNullOrEmpty(sounds.Fence) && sounds.Fence.Trim().Length > 0;
                PlaySound(s => OrElse(s.Fence, s.Out), volume: own ? sounds.FenceVolume : 1f);
            }
            if (_rules.BounceThisStep > 0f)
                PlaySound(s => s.Out, volume: Mathf.Clamp01(_rules.BounceThisStep / LoudBounceSpeed));

            if (_rules.GameOverThisStep)
            {
                bool cleared = _rules.LastGameCleared;
                PlaySound(s => cleared ? OrElse(s.LevelCleared, s.GameOver) : s.GameOver, vary: false);
                if (cleared) _onCleared?.Invoke(_rules.Level);
                // Back on the menu: back to the menu's track.
                PlayLevelMusic(1);
            }

            HearNewPitch();
        }

        /// <summary>Fireworks for a home run and a bigger show for clearing a
        /// level. The Path of Pain is different: no fireworks while it's played,
        /// only the biggest show of all if it's cleared.</summary>
        void ShowsForStep()
        {
            if (!FireworksOn) return;
            bool pathOfPain = _rules.Level == DerbyRules.LevelCount;
            // A home run: the ball itself goes off where it leaves the park
            // (one burst, no rockets), with a short dimming for it.
            if (_rules.HomeRunExitThisStep && !pathOfPain)
            {
                V3 at = _rules.HomeRunExit;
                _scene.Fireworks.BurstAt(new Vector3(at.X, at.Y, at.Z));
                Dim(nightFor: 2.5f, darkness: ShowDarkness);
            }
            if (_rules.GameOverThisStep && _rules.LastGameCleared)
            {
                if (pathOfPain)
                    PathOfPainShow();
                else
                    StartShow(rockets: 14, seconds: 3.2f, nightFor: 7f, darkness: ShowDarkness);
            }
        }

        /// <summary>
        /// Clearing the Path of Pain: the World Series. Over half a minute and
        /// some 280 rockets: an opening volley, a long steady show in waves,
        /// a moment's lull, then a finale of 20 a second.
        /// </summary>
        void PathOfPainShow()
        {
            DerbyFireworks fireworks = _scene.Fireworks;
            fireworks.Show(24, 3.5f);                    // the opening volley
            fireworks.Show(40, 7f, after: 4f);           // the show, in waves
            fireworks.Show(30, 3f, after: 11.5f);
            fireworks.Show(40, 7f, after: 15f);
            fireworks.Show(36, 3.5f, after: 22.5f);      // building up
            fireworks.Show(110, 5.5f, after: 27.5f);     // the finale (after a breath)
            Dim(nightFor: 38f, darkness: PathOfPainDarkness);
        }

        void StartShow(int rockets, float seconds, float nightFor, float darkness)
        {
            _scene.Fireworks.Show(rockets, seconds);
            Dim(nightFor, darkness);
        }

        /// <summary>Turns the sky toward night for a while, for fireworks.</summary>
        void Dim(float nightFor, float darkness)
        {
            // A show already on keeps the darker of the two.
            bool showOn = Time.unscaledTime < _nightUntil;
            _showDarkness = showOn ? Mathf.Max(_showDarkness, darkness) : darkness;
            _nightUntil = Mathf.Max(_nightUntil, Time.unscaledTime + nightFor);
        }

        /// <summary>The sky falls toward night while a show is on, and lifts back
        /// to dusk after.</summary>
        /// <summary>The sky darkens for a show and lifts after; through a whole
        /// Path of Pain game it stays dim.</summary>
        void UpdateNight()
        {
            float target = FireworksOn && Time.unscaledTime < _nightUntil ? _showDarkness : 0f;
            if (_rules.Screen == DerbyScreen.Playing && _rules.Level == DerbyRules.LevelCount)
                target = Mathf.Max(target, PathOfPainDarkness);
            float seconds = target > _night ? NightFallSeconds : NightLiftSeconds;
            _night = Mathf.MoveTowards(_night, target, Time.unscaledDeltaTime / seconds);
            _scene.SetNight(_night);
        }

        void HearNewPitch()
        {
            if (!_rules.BallInPlay || _rules.PitchId == _lastPitchHeard) return;
            _lastPitchHeard = _rules.PitchId;
            PlaySound(s => s.Pitch);

            // Hornet says something with some throws (not the first, which
            // follows her opening line).
            if (_rules.PitchesThrown > 0 && UnityEngine.Random.value < Settings.PitcherVoiceChance)
                PlayVoice(s => s.PitcherVoice);
        }

        /// <summary>A line in the pitcher's voice, if she's on the mound.</summary>
        void PlayVoice(Func<DerbySoundSettings, string> which)
        {
            if (_sounds == null || !_scene.HasPitcher) return;
            DerbySoundSettings sounds = Settings.Sounds;
            if (sounds != null) _sounds.PlayVoice(which(sounds));
        }

        void Choose(MenuItem item)
        {
            _rules.Choose(item);
            PlaySound(s => s.MenuChoose, vary: false);
            // On to the level blocks, the highest open level picked.
            if (item == MenuItem.Start) _selectedLevel = Math.Min(DerbyRules.LevelCount, _rules.LevelsCleared + 1);
        }

        /// <summary>A level block chosen: the game starts with Hornet's greeting
        /// and the level's own track, or a locked level says no.</summary>
        void ChooseLevel(int level)
        {
            if (!_rules.ChooseLevel(level))
            {
                PlaySound(s => s.LevelLocked, vary: false);
                return;
            }
            PlaySound(s => s.MenuChoose, vary: false);
            PlayVoice(s => s.GameStart);
            PlayLevelMusic(level);
            HearNewPitch();
        }

        void SelectLevel(int level)
        {
            level = Math.Max(1, Math.Min(DerbyRules.LevelCount, level));
            if (level == _selectedLevel) return;
            _selectedLevel = level;
            PlaySound(s => s.MenuMove, vary: false);
        }

        /// <summary>A level's track (the menu's is level 1's). A level without
        /// one of its own keeps the one below's. Level 3's is layered, building
        /// up with the home runs (see SoundsForStep).</summary>
        void PlayLevelMusic(int level)
        {
            FrontyardSettings settings = Settings;
            DerbySoundSettings sounds = settings.Sounds;
            if (_sounds == null || sounds == null) return;
            _sounds.SetMusicProgress(0);
            if (level >= 3 && !IsBlank(sounds.Music3Layers))
            {
                _sounds.SwitchLayeredMusic(sounds.Music3Layers, sounds.Music3LayerHomeRuns, settings.Music3Volume);
                return;
            }
            string names = sounds.Music;
            float volume = settings.MusicVolume;
            if (level >= 2 && !IsBlank(sounds.Music2)) { names = sounds.Music2; volume = settings.Music2Volume; }
            _sounds.SwitchMusic(names, volume);
        }

        static bool IsBlank(string s) => string.IsNullOrEmpty(s) || s.Trim().Length == 0;

        // The game's menu Back button (B on most controllers), found by name:
        // HeroActions.menuCancel, an InControl action.
        static readonly System.Reflection.FieldInfo MenuCancelField =
            typeof(HeroActions).GetField("menuCancel", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public);

        static bool BackPressed(HeroActions actions)
        {
            if (Input.GetMouseButtonDown(1)) return true;   // right-click
            if (actions == null || MenuCancelField == null) return false;
            object action = MenuCancelField.GetValue(actions);
            System.Reflection.PropertyInfo pressed = action?.GetType().GetProperty("WasPressed");
            return pressed != null && pressed.GetValue(action, null) is bool b && b;
        }

        void Select(MenuItem item)
        {
            if (item == _selected) return;
            _selected = item;
            PlaySound(s => s.MenuMove, vary: false);
        }

        /// <summary>Applies this frame's input. Returns true if the player
        /// asked to leave.</summary>
        bool ReadInput()
        {
            HeroActions actions = InputHandler.Instance != null ? InputHandler.Instance.inputActions : null;
            if (actions != null && actions.pause.WasPressed)
            {
                Leave();
                return true;
            }

            Vector3 mouse = Input.mousePosition;
            bool mouseMoved = (mouse - _lastMouse).sqrMagnitude > 0.01f;
            _lastMouse = mouse;
            bool click = Input.GetMouseButtonDown(0);
            Ray ray = _scene.Camera.ScreenPointToRay(mouse);

            bool confirm = actions != null && (actions.jump.WasPressed || actions.attack.WasPressed);

            switch (_rules.Screen)
            {
                case DerbyScreen.Menu:
                {
                    MenuItem? under = _rules.MenuItemUnder(
                        DerbyScene.ToRules(ray.origin - DerbyScene.Origin), DerbyScene.ToRules(ray.direction));
                    if (mouseMoved && under.HasValue) Select(under.Value);
                    if (actions != null)
                    {
                        if (actions.up.WasPressed) Select(MenuItem.Start);
                        if (actions.down.WasPressed) Select(MenuItem.HowToPlay);
                    }

                    if (click && under.HasValue) Choose(under.Value);
                    else if (confirm) Choose(_selected);
                    break;
                }

                case DerbyScreen.HowToPlay:
                    if (click || confirm || BackPressed(actions))
                    {
                        _rules.LeaveHowToPlay();
                        PlaySound(s => s.MenuBack, vary: false);
                    }
                    break;

                case DerbyScreen.LevelSelect:
                {
                    if (BackPressed(actions))
                    {
                        _rules.LeaveLevelSelect();
                        PlaySound(s => s.MenuBack, vary: false);
                        break;
                    }
                    int? under = _rules.LevelUnder(
                        DerbyScene.ToRules(ray.origin - DerbyScene.Origin), DerbyScene.ToRules(ray.direction));
                    if (mouseMoved && under.HasValue) SelectLevel(under.Value);
                    if (actions != null)
                    {
                        // Stacked with level 1 at the bottom: up is harder.
                        if (actions.up.WasPressed) SelectLevel(_selectedLevel + 1);
                        if (actions.down.WasPressed) SelectLevel(_selectedLevel - 1);
                    }

                    if (click && under.HasValue) ChooseLevel(under.Value);
                    else if (confirm) ChooseLevel(_selectedLevel);
                    break;
                }

                case DerbyScreen.Playing:
                {
                    if (mouseMoved && _scene.AimPoint(ray, out float x, out float y)) _rules.AimAt(x, y);

                    if (actions != null)
                    {
                        float dx = actions.right.Value - actions.left.Value;
                        float dy = actions.up.Value - actions.down.Value;
                        float step = StickAimSpeed * 2f * DerbyRules.AimHalfSize * Time.unscaledDeltaTime;
                        if (dx != 0f || dy != 0f) _rules.NudgeAim(dx * step, dy * step);
                    }

                    if ((click || (actions != null && actions.attack.WasPressed)) && _rules.Swing())
                        PlaySound(s => s.Swing);
                    break;
                }
            }
            return false;
        }
    }
}
