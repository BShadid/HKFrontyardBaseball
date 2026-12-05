using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace FrontyardBaseball
{
    /// <summary>
    /// The derby's 3D field and its on-screen text, built from code when the
    /// Knight picks up the bat and torn down when they leave.
    ///
    /// It's built far below and to the left of anything in Hollow Knight
    /// (Origin), with its own camera drawn over the game's. The layout and
    /// colours are the original game's; positions are the rules' coordinates
    /// plus Origin.
    /// </summary>
    internal sealed class DerbyScene
    {
        public static readonly Vector3 Origin = new Vector3(-4000f, -4000f, 0f);

        // From the original: the sky, the outfield walls, the bat and the text.
        // The sky: the original's plain blue, turned to a dusk gradient, which
        // deepens toward night while fireworks are going off. Colours by height
        // on the backdrop behind the outfield (y), bottom to top; the top of
        // the outfield wall lines up with about y 11 there, so the warm glow
        // starts just above it.
        // Below the horizon (seen past the grounds' far edge) it's a hazy
        // distant green. It's tall and wide enough for the home run camera.
        static readonly float[] SkyHeights = { -160f, -1f, 1f, 11f, 22f, 45f, 80f, 240f };
        static readonly Color[] DuskSky =
        {
            new Color(0.30f, 0.42f, 0.30f),
            new Color(0.30f, 0.42f, 0.30f),
            new Color(1.00f, 0.70f, 0.50f),
            new Color(1.00f, 0.70f, 0.50f),
            new Color(0.86f, 0.66f, 0.66f),
            new Color(0.40f, 0.55f, 0.82f),
            new Color(0.12f, 0.34f, 0.68f),
            new Color(0.06f, 0.20f, 0.50f),
        };
        static readonly Color[] NightSky =
        {
            new Color(0.10f, 0.12f, 0.14f),
            new Color(0.10f, 0.12f, 0.14f),
            new Color(0.34f, 0.20f, 0.30f),
            new Color(0.34f, 0.20f, 0.30f),
            new Color(0.16f, 0.12f, 0.26f),
            new Color(0.06f, 0.07f, 0.20f),
            new Color(0.02f, 0.03f, 0.10f),
            new Color(0.01f, 0.02f, 0.06f),
        };
        // The field and walls, a touch dimmer at dusk and a lot dimmer at night.
        static readonly Color DuskTint = new Color(0.95f, 0.92f, 0.90f);
        // The derby always sits this far toward night, so it's darker overall
        // and a firework show only takes it a little further.
        const float BaseDarkness = 0.25f;
        static readonly Color NightTint = new Color(0.50f, 0.50f, 0.66f);
        const float SkyZ = 150f;
        const float WallHeight = 7.5f;     // grass (-1.5) to the top (6)
        const float WallMiddle = 2.25f;
        const float SkyWidth = 900f;

        // How the camera follows a home run: quickly onto the ball, a pause
        // where it left, then back.
        const float FollowSharpness = 7f;
        const float ReturnSharpness = 3.5f;
        const float HoldSeconds = 0.8f;   // long enough to see the ball go off
        // The ball's spin: slow enough to see (a real pitch's 30 or so turns a
        // second would just flicker at 60 frames).
        const float BallSpinTurnsPerSecond = 3f;
        const float MaxBallStep = 10f;   // farther in one frame is a jump, not flight

        // The outfield fence: the chain link the original meant to use, in
        // place of its solid navy walls. One repeat of fence.png (8 diamonds
        // across, 4 rows) covers this much fence; the frame (top rail and
        // posts) is a dark charcoal.
        const float FenceRepeatWidth = 6f;
        static float FenceRepeatHeight => FenceRepeatWidth * 288f / 423f;
        const float PostSpacing = 8f, PostWidth = 0.2f, RailHeight = 0.2f;
        static readonly Color FenceFrame = new Color(0.16f, 0.16f, 0.18f);
        // The corner text: the menu blocks' navy against the dusk sky, and the
        // panel's cream once the sky is dark (a Path of Pain game), where navy
        // would vanish. (The original's #444488 blended into the sky.)
        static readonly Color ScoreInk = new Color32(0x1b, 0x14, 0x64, 0xff);
        static readonly Color ScoreInkAtNight = new Color32(0xff, 0xf5, 0xd7, 0xff);
        const float ScoreInkTurnsFrom = 0.3f, ScoreInkTurnsBy = 0.55f;   // night, before BaseDarkness
        static readonly Color PanelInk = new Color32(0xff, 0xf5, 0xd7, 0xff);   // help.png's "click to return"
        // Text sizes (the height of an em) on the 1920 by 1080 canvas. The
        // lettering is wide, so these are a little under the original's.
        const float HudSize = 38f;
        const float HowToTitleSize = 56f;
        const float HowToSize = 29f;
        const float HowToWidth = 1360f;

        const float BatLength = 1.6f;
        // The menu block that isn't selected is dimmed, so the selected one
        // stands out without changing shape (a bigger block poked through
        // the one stacked on it).
        static readonly Color UnselectedBlock = new Color(0.7f, 0.7f, 0.7f, 1f);

        // Draw order. The sprite shader can't depth-test, so everything near
        // the plate is drawn in a fixed order rather than sorted by distance,
        // where the bat's middle and the aiming square's swapped order as
        // the bat moved, and the bat flickered in and out of the square's
        // shade. The rest (walls, credits, menu blocks) share one queue and
        // Unity sorts them back to front.
        const int SkyQueue = 2980;            // the backdrop, behind everything
        const int FireworksQueue = 2985;      // after the sky, before the walls: rockets rise from behind them
        const int GroundsQueue = 2988;        // the grass beyond the field, out to the horizon
        const int FieldQueue = 2990;          // the field itself
        const int FenceFrameQueue = 2995;     // posts and rail, just before the chain link in front
        // Background pieces, sorted far to near among themselves: the fence,
        // Hornet, the menu blocks, the credits, and the ball while it's beyond
        // the aiming square (so it goes behind Hornet, or the menu blocks,
        // when it's further away than they are).
        const int SortedQueue = 3000;
        const int BallTrailQueue = 3001;      // the home run streak, after the pieces it streaks past
        const int AimingSquareQueue = 3002;
        const int BatQueue = 3003;
        const int BallAtPlateQueue = 3004;    // ball past the aiming square, coming at you
        const int AimMarkerQueue = 3005;
        const int HelpQueue = 3010;           // How To Play panel, over everything

        public Camera Camera { get; }

        readonly GameObject _root;
        readonly GameObject _ui;
        readonly Vector3 _lightPosition;
        readonly Shader _shader;
        readonly List<Object> _owned = new List<Object>();

        readonly Transform _ball, _target, _bat, _startBlock, _howBlock;
        readonly Material _ballMaterial;
        readonly ShadedMesh _startShade, _howShade;
        readonly Transform[] _levelBlocks = new Transform[3];
        readonly ShadedMesh[] _levelShades = new ShadedMesh[3];
        readonly Material[] _levelFaces = new Material[3];
        readonly GameObject _help;
        readonly ComicText _homeRuns, _status, _howToTitle, _howToText;
        readonly Image _fade;

        readonly List<Material> _worldMaterials = new List<Material>();
        Mesh _skyMesh;
        Color[] _skyColors;
        float _night = -1f;
        TrailRenderer _trail;
        int _trailPitch;
        float _trailFadeFrom = -1f;   // when the streak started drawing in (game time), or -1
        const float TrailSeconds = 0.45f;       // how long the streak's points last
        const float TrailFadeSeconds = 0.25f;   // drawing it in once the ball's gone
        int _spinPitch;
        Vector3 _lastBall;

        Quaternion _look = Quaternion.identity;
        bool _wasFollowing;
        float _holdUntil;

        public DerbyFireworks Fireworks { get; }

        // Hornet on the mound, if her art is loaded (see DerbyPitcher).
        readonly DerbyPitcher _pitcher;
        float _menace;
        /// <summary>Hornet is on the mound (her art was found, and she's switched on).</summary>
        public bool HasPitcher => _pitcher != null;
        int _releasedPitch;
        float _releaseTime;
        static readonly Vector3 MoundFeet = new Vector3(0f, -1.5f, 10.6f);

        public DerbyScene(PitcherArt pitcherArt)
        {
            _root = new GameObject("Frontyard Baseball");
            Object.DontDestroyOnLoad(_root);
            _root.transform.position = Origin;
            _lightPosition = Origin + new Vector3(0f, 100f, -225f);

            _shader = Shader.Find("Sprites/Default");
            if (_shader == null)
            {
                FrontyardMod.LogWarnStatic("The Sprites/Default shader wasn't found; trying UI/Default.");
                _shader = Shader.Find("UI/Default");
            }

            Camera = BuildCamera();

            Shader glow = GlowShader(_shader);
            BuildSky();
            Fireworks = DerbyFireworks.Build(_root.transform, Origin, glow, FireworksQueue);

            // The field and the outfield walls, and plain grass out to the
            // horizon around them (the original's field ended at the walls,
            // and the sky showed under the side walls).
            World(Piece("Field", DerbyMeshes.Ground(96f, 96f), new Vector3(0f, -1.5f, 24f),
                texture: "field.png", queue: FieldQueue, cull: false));
            World(Piece("Grounds", DerbyMeshes.Ground(900f, 900f), new Vector3(0f, -1.5f, 200f),
                color: AverageColor(LoadTexture("field.png")), queue: GroundsQueue, cull: false));
            // The original's walls were 12 tall, centered at the field's height
            // 0, so half of each was underground, hidden by the depth buffer.
            // There's no depth buffer here, so only the part above the grass
            // (-1.5 to 6) is built; otherwise it's drawn over the outfield.
            // Now a chain-link fence (see FenceSection). The original's side
            // walls (96 long, centred 48 out at z 64, turned 60 degrees) crossed
            // the centre one 4.6 short of its ends and ran on behind it, hidden
            // when the walls were solid. Seen through, that showed, so the
            // fence follows the same lines but stops where they meet.
            // (Shared with the rules, which bounce a finished pitch's ball off it.)
            float cornerX = DerbyRules.FenceCornerX;                     // where the side lines reach z 72
            var nearEnd = new Vector3(DerbyRules.FenceNearEndX, WallMiddle, DerbyRules.FenceNearEndZ);
            float fenceZ = DerbyRules.FenceZ;
            FenceSection("center", new Vector3(-cornerX, WallMiddle, fenceZ), new Vector3(cornerX, WallMiddle, fenceZ));
            FenceSection("left", new Vector3(-nearEnd.x, WallMiddle, nearEnd.z), new Vector3(-cornerX, WallMiddle, fenceZ));
            FenceSection("right", new Vector3(cornerX, WallMiddle, fenceZ), nearEnd);

            // The title and credits floating over the field, as in the original.
            // Like the aiming square and the aim marker, they stand in the
            // stadium: when the camera follows a home run, they stay where
            // they are and the view turns away from them.
            Piece("Credits", DerbyMeshes.Panel(2f, 0.5f), new Vector3(0f, 1.8f, -18.5f),
                texture: "dev-info.png", opacity: 0.9f);

            // The see-through aiming square, the aim marker and the bat.
            Piece("Aiming square", DerbyMeshes.Panel(1f, 1f), new Vector3(0f, 0f, DerbyRules.AimPlaneZ),
                texture: "hud.png", opacity: 0.5f, queue: AimingSquareQueue);
            _target = Piece("Aim marker", DerbyMeshes.Panel(0.1f, 0.1f), Vector3.zero,
                texture: "target.png", opacity: 0.6f, queue: AimMarkerQueue).transform;
            // The original's textures: wood grain wrapped around the bat (along
            // its length), and the seams wrapped around the ball the way the
            // original's sphere did (longitude across, latitude up).
            GameObject bat = Piece("Bat", DerbyMeshes.Bat(BatLength), Vector3.zero, texture: "bat_wood.jpg",
                mipmaps: true, moves: true, queue: BatQueue);
            // The bat isn't quite convex (the knob flares out), so its faces
            // are also drawn far to near.
            bat.GetComponent<ShadedMesh>().SortFaces = true;
            _bat = bat.transform;
            GameObject ball = Piece("Ball", DerbyMeshes.Ball(DerbyRules.BallRadius, around: 32, rings: 20), Vector3.zero,
                texture: "ball.png", mipmaps: true, moves: true, queue: SortedQueue);
            _ball = ball.transform;
            // As built, the ball shows the plate one of the seam's curves, and
            // the outfield (following a home run) the other.
            _trail = BuildTrail(_ball, glow);

            // The pitcher: on the grass just behind where the ball leaves from.
            _pitcher = DerbyPitcher.Build(_root.transform, MoundFeet, pitcherArt, glow);
            _ballMaterial = ball.GetComponent<MeshRenderer>().sharedMaterial;

            // The menu blocks and the How To Play panel.
            // Both menu textures are 460 x 225 with corners rounded about 8 pixels.
            Vector3 blockSize = ToUnity(DerbyRules.MenuBlockSize);
            var menuTexture = new Vector2(460f, 225f);
            GameObject startBlock = Piece("Start Game", DerbyMeshes.RoundedBlock(blockSize, 8f, menuTexture),
                Vector3.zero, texture: "menuitem_start_large_trimmed.png", moves: true);
            GameObject howBlock = Piece("How To Play", DerbyMeshes.RoundedBlock(blockSize, 8f, menuTexture),
                Vector3.zero, texture: "menuitem_howto_large.png", moves: true);
            _startBlock = startBlock.transform;
            _howBlock = howBlock.transform;
            _startShade = startBlock.GetComponent<ShadedMesh>();
            _howShade = howBlock.GetComponent<ShadedMesh>();

            // The level blocks, after Start Game: faces made to match the menu's
            // (level1_open.png and so on), swapped for cleared and locked.
            Vector3 levelSize = ToUnity(DerbyRules.LevelBlockSize);
            for (int i = 0; i < _levelBlocks.Length; i++)
            {
                GameObject block = Piece(DerbyRules.Levels[i].Name, DerbyMeshes.RoundedBlock(levelSize, 8f, menuTexture),
                    Vector3.zero, texture: $"level{i + 1}_open.png", moves: true);
                _levelBlocks[i] = block.transform;
                _levelShades[i] = block.GetComponent<ShadedMesh>();
                _levelFaces[i] = block.GetComponent<MeshRenderer>().sharedMaterial;
                block.SetActive(false);
            }
            _help = Piece("How To Play panel", DerbyMeshes.Panel(2.2f, 1.25f), new Vector3(0f, 0f, -22.05f),
                texture: "help.png", opacity: 0.5f, queue: HelpQueue);

            // On-screen text and the fade to black.
            _ui = new GameObject("Frontyard Baseball UI");
            Object.DontDestroyOnLoad(_ui);
            var canvas = _ui.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1000;
            var scaler = _ui.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            // All in the menu blocks' lettering (see ComicFont).
            _homeRuns = Label("Home Runs", HudSize, ScoreInk, TextAlignment.Left,
                new Vector2(0f, 1f), new Vector2(14f, -10f), new Vector2(900f, 80f));
            _status = Label("Level", HudSize, ScoreInk, TextAlignment.Right,
                new Vector2(1f, 1f), new Vector2(-14f, -10f), new Vector2(900f, 80f));
            // On the How To Play panel, which fills the middle of the view
            // (2.2 by 1.25 at 1.95 from the camera: about 1470 by 840 of the
            // canvas's 1920 by 1080), above its "click to return".
            _howToTitle = Label("How To Play title", HowToTitleSize, PanelInk, TextAlignment.Left,
                new Vector2(0.5f, 0.5f), new Vector2(-HowToWidth / 2f, 360f), new Vector2(HowToWidth, 80f));
            _howToTitle.Text = "How To Play:";
            _howToText = Label("How To Play text", HowToSize, PanelInk, TextAlignment.Left,
                new Vector2(0.5f, 0.5f), new Vector2(-HowToWidth / 2f, 360f - HowToTitleSize * 1.9f),
                new Vector2(HowToWidth, 560f));
            _howToText.Wrap = true;

            var fadeObject = new GameObject("Fade");
            fadeObject.transform.SetParent(_ui.transform, false);
            _fade = fadeObject.AddComponent<Image>();
            _fade.color = Color.clear;
            _fade.raycastTarget = false;
            var fadeRect = _fade.rectTransform;
            fadeRect.anchorMin = Vector2.zero;
            fadeRect.anchorMax = Vector2.one;
            fadeRect.offsetMin = fadeRect.offsetMax = Vector2.zero;

            SetNight(0f);
            ShowWorld(false);
        }

        // ---- Each frame ---------------------------------------------------------

        /// <summary>Moves everything to match the rules. Moving things (ball,
        /// bat swing, menu blocks) come from <paramref name="pose"/>, blended
        /// between physics steps; the aim marker and text from the rules.</summary>
        public void Sync(DerbyRules rules, DerbyPose pose, MenuItem selected, int selectedLevel, bool ballTrail)
        {
            bool menu = rules.Screen == DerbyScreen.Menu;
            bool howTo = rules.Screen == DerbyScreen.HowToPlay;
            bool levels = rules.Screen == DerbyScreen.LevelSelect;

            for (int i = 0; i < _levelBlocks.Length; i++)
            {
                int level = i + 1;
                _levelBlocks[i].gameObject.SetActive(levels);
                if (!levels) continue;
                _levelBlocks[i].position = Origin + ToUnity(pose.LevelBlock(level));
                _levelShades[i].Albedo = selectedLevel == level ? Color.white : UnselectedBlock;
                string face = rules.IsCleared(level) ? "cleared" : rules.IsUnlocked(level) ? "open" : "locked";
                Texture2D texture = LoadTexture($"level{level}_{face}.png");
                if (_levelFaces[i].mainTexture != texture) _levelFaces[i].mainTexture = texture;
            }

            _startBlock.gameObject.SetActive(menu);
            _howBlock.gameObject.SetActive(menu);
            if (menu)
            {
                _startBlock.position = Origin + ToUnity(pose.StartBlock);
                _howBlock.position = Origin + ToUnity(pose.HowBlock);
                _startShade.Albedo = selected == MenuItem.Start ? Color.white : UnselectedBlock;
                _howShade.Albedo = selected == MenuItem.HowToPlay ? Color.white : UnselectedBlock;
            }

            _help.SetActive(howTo);
            _howToText.enabled = _howToTitle.enabled = howTo && Camera.enabled;

            _ball.gameObject.SetActive(pose.BallInPlay);
            if (pose.BallInPlay)
            {
                SpinBall(pose);
                _ball.position = Origin + ToUnity(pose.Ball);
                _ballMaterial.renderQueue = pose.Ball.Z > DerbyRules.AimPlaneZ ? SortedQueue : BallAtPlateQueue;
            }

            // The streak behind a ball that's going out of the park. It
            // follows the ball rather than hanging off it, so it can stay
            // behind when the ball goes and draw itself in (FadeTrail).
            if (pose.PitchId != _trailPitch)
            {
                _trailPitch = pose.PitchId;
                _trail.Clear();
                _trail.time = TrailSeconds;
                _trailFadeFrom = -1f;
            }
            bool streaking = ballTrail && pose.BallInPlay && rules.BallHeadedOut;
            if (pose.BallInPlay) _trail.transform.position = _ball.position;
            if (_trail.emitting && !streaking) _trailFadeFrom = Time.time;
            _trail.emitting = streaking;
            FadeTrail();

            // The marker sits on the front of its thin box in the original.
            _target.position = Origin + ToUnity(rules.Aim) + new Vector3(0f, 0f, -0.011f);

            FollowHomeRun(rules, pose);
            PitcherPose(rules, pose);

            // The original's Euler angles (Y then Z), mirrored for the flipped z.
            _bat.position = Origin + ToUnity(rules.BatGrip);
            _bat.rotation = Quaternion.Euler(0f, -pose.BatRotY * Mathf.Rad2Deg, pose.BatRotZ * Mathf.Rad2Deg);

            _homeRuns.Text = "Home Runs: " + rules.HomeRuns;
            _status.Text = StatusLine(rules, selectedLevel);
            if (howTo) _howToText.Text = HowToPlayText(rules);
        }

        /// <summary>The How To Play text, with the levels' targets from the settings.</summary>
        static string HowToPlayText(DerbyRules rules)
        {
            var targets = new string[DerbyRules.LevelCount];
            for (int i = 0; i < targets.Length; i++)
                targets[i] = $"     {DerbyRules.Levels[i].Name}: {rules.HomeRunsToClear(i + 1)} of {DerbyRules.Levels[i].Pitches}";
            return "-  Move the mouse (or the movement keys) to aim your bat\n" +
                "-  Click (or Attack) to swing\n" +
                "-  Hit enough home runs in one game to clear the level:\n" +
                string.Join("\n", targets) + "\n" +
                "-  Sudden death: a home run on the last pitch earns another.\n" +
                "-  Clearing a level opens the next. Good luck!\n\n" +
                "Pause takes you back to Dirtmouth.";
        }

        /// <summary>The top right: the selected level's target on the level
        /// blocks, the target while playing, and how the last game went
        /// afterwards.</summary>
        static string StatusLine(DerbyRules rules, int selectedLevel)
        {
            DerbyLevel level = rules.CurrentLevel;
            int toClear = rules.HomeRunsToClear(rules.Level);
            switch (rules.Screen)
            {
                case DerbyScreen.LevelSelect:
                {
                    DerbyLevel shown = DerbyRules.Levels[selectedLevel - 1];
                    return $"{shown.Name}: {rules.HomeRunsToClear(selectedLevel)} home runs in {shown.Pitches}";
                }
                case DerbyScreen.Playing:
                    return rules.InSuddenDeath ? "Sudden Death!" : $"{level.Name}: need {toClear}";
                case DerbyScreen.Menu:
                    if (!rules.GamePlayed) return "";
                    if (!rules.LastGameCleared)
                        return $"{level.Name}: {rules.HomeRuns} of {toClear}";
                    if (rules.LastGameFirstClear && rules.Level < DerbyRules.LevelCount)
                        return $"Cleared! {DerbyRules.Levels[rules.Level].Name} is open";
                    if (rules.LastGameFirstClear)
                        return "The Path of Pain is cleared!";
                    return rules.IsCleared(rules.Level) ? $"{level.Name} cleared again" : $"{level.Name} cleared";
                default:
                    return "";
            }
        }

        /// <summary>Hornet's pose: winding up as the next pitch comes due, the
        /// throw as the ball leaves her hand, standing at the set otherwise.</summary>
        void PitcherPose(DerbyRules rules, DerbyPose pose)
        {
            if (_pitcher == null) return;

            // On the Path of Pain she's something else: darkened, glowing red
            // behind, coming on over a second and a half and going as it ends.
            float menace = rules.Screen == DerbyScreen.Playing && rules.Level == DerbyRules.LevelCount ? 1f : 0f;
            _menace = Mathf.MoveTowards(_menace, menace, Time.unscaledDeltaTime / 1.5f);
            _pitcher.SetMenace(_menace);

            float sinceRelease = float.PositiveInfinity;
            if (rules.Screen == DerbyScreen.Playing)
            {
                if (pose.PitchId != _releasedPitch && pose.BallInPlay)
                {
                    _releasedPitch = pose.PitchId;
                    _releaseTime = Time.unscaledTime;
                }
                if (!rules.BallInPlay && rules.StepsToPitch > 0)
                    sinceRelease = -rules.StepsToPitch * DerbyRules.StepSeconds;
                else if (_releasedPitch > 0)
                    sinceRelease = Time.unscaledTime - _releaseTime;
            }
            _pitcher.ShowAt(sinceRelease);
        }

        /// <summary>
        /// The camera on a home run: it turns to follow the ball out of the park,
        /// holds a moment where the ball left, then eases back behind the plate.
        /// It only turns, never moves.
        /// </summary>
        void FollowHomeRun(DerbyRules rules, DerbyPose pose)
        {
            float now = Time.unscaledTime;
            bool following = pose.BallInPlay && rules.BallHeadedOut;
            Quaternion target;
            if (following)
            {
                Vector3 toBall = Origin + ToUnity(pose.Ball) - Camera.transform.position;
                target = toBall.sqrMagnitude > 0.01f ? Quaternion.LookRotation(toBall, Vector3.up) : _look;
                _wasFollowing = true;
            }
            else
            {
                if (_wasFollowing)
                {
                    _wasFollowing = false;
                    _holdUntil = now + HoldSeconds;
                }
                target = now < _holdUntil ? _look : Quaternion.identity;
            }

            float sharpness = following ? FollowSharpness : ReturnSharpness;
            _look = Quaternion.Slerp(_look, target, 1f - Mathf.Exp(-sharpness * Time.unscaledDeltaTime));
            Camera.transform.localRotation = _look;
        }

        /// <summary>Where a mouse ray meets the aiming square's plane, in the
        /// rules' coordinates.</summary>
        public bool AimPoint(Ray ray, out float x, out float y)
        {
            x = y = 0f;
            float planeZ = Origin.z + DerbyRules.AimPlaneZ;
            if (Mathf.Abs(ray.direction.z) < 1e-6f) return false;
            float t = (planeZ - ray.origin.z) / ray.direction.z;
            if (t <= 0f) return false;
            Vector3 p = ray.origin + ray.direction * t - Origin;
            x = p.x;
            y = p.y;
            return true;
        }

        /// <summary>0 = the derby's usual dusk, 1 = night: the sky and the field
        /// darken together. The usual dusk is already BaseDarkness of the way
        /// to night.</summary>
        public void SetNight(float amount)
        {
            Color ink = Color.Lerp(ScoreInk, ScoreInkAtNight,
                Mathf.InverseLerp(ScoreInkTurnsFrom, ScoreInkTurnsBy, amount));
            _homeRuns.color = _status.color = ink;
            amount = BaseDarkness + (1f - BaseDarkness) * Mathf.Clamp01(amount);
            if (Mathf.Abs(amount - _night) < 0.001f) return;
            _night = amount;

            for (int i = 0; i < SkyHeights.Length; i++)
            {
                Color c = Color.Lerp(DuskSky[i], NightSky[i], amount);
                _skyColors[2 * i] = _skyColors[2 * i + 1] = c;
            }
            _skyMesh.colors = _skyColors;
            // The fill colour (only seen if anything ever falls outside the
            // backdrop): the top of the sky.
            Camera.backgroundColor = _skyColors[_skyColors.Length - 1];

            Color tint = Color.Lerp(DuskTint, NightTint, amount);
            foreach (Material m in _worldMaterials) m.color = tint;
            if (_pitcher != null) _pitcher.SetTint(tint);
        }

        public static V3 ToRules(Vector3 v) => new V3(v.x, v.y, v.z);
        public static Vector3 ToUnity(V3 v) => new Vector3(v.X, v.Y, v.Z);

        /// <summary>Shows or hides the field and its text (not the fade). Hidden
        /// while the game's pause menu is up, and before and after the derby.</summary>
        public void ShowWorld(bool show)
        {
            Camera.enabled = show;
            _homeRuns.enabled = show;
            _status.enabled = show;
            if (!show) _howToText.enabled = _howToTitle.enabled = false;
        }

        /// <summary>0 = clear, 1 = black.</summary>
        public void SetFade(float amount) => _fade.color = new Color(0f, 0f, 0f, Mathf.Clamp01(amount));

        public void Destroy()
        {
            if (_root != null) Object.Destroy(_root);
            if (_ui != null) Object.Destroy(_ui);
            foreach (Object o in _owned) if (o != null) Object.Destroy(o);
            _owned.Clear();
        }

        // ---- Building -----------------------------------------------------------

        /// <summary>Turns the ball with backspin while it moves: about the
        /// line square to its path and level with the ground, so its top
        /// rolls back against the way it's going. Each pitch starts with the
        /// seams' curve toward the plate. It holds still when the ball does
        /// (the derby waiting), and skips the jump to a new pitch.</summary>
        void SpinBall(DerbyPose pose)
        {
            Vector3 at = ToUnity(pose.Ball);
            if (pose.PitchId != _spinPitch)
            {
                _spinPitch = pose.PitchId;
                _ball.localRotation = Quaternion.identity;
                _lastBall = at;
                return;
            }
            Vector3 moved = at - _lastBall;
            _lastBall = at;
            if (moved.sqrMagnitude < 1e-8f || moved.sqrMagnitude > MaxBallStep * MaxBallStep) return;
            // On the grass it rolls (forward, as far as it goes); in the air,
            // backspin.
            bool rolling = at.y <= DerbyRules.GrassHeight + DerbyRules.BallRadius + 0.01f;
            Vector3 axis = rolling ? Vector3.Cross(Vector3.up, moved) : Vector3.Cross(moved, Vector3.up);
            if (axis.sqrMagnitude < 1e-8f) return;   // straight up or down
            float degrees = rolling
                ? new Vector2(moved.x, moved.z).magnitude / DerbyRules.BallRadius * Mathf.Rad2Deg
                : BallSpinTurnsPerSecond * 360f * Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            _ball.rotation = Quaternion.AngleAxis(degrees, axis.normalized) * _ball.rotation;
        }

        Camera BuildCamera()
        {
            var go = new GameObject("Camera");
            go.transform.SetParent(_root.transform, false);
            go.transform.localPosition = new Vector3(0f, 0f, -24f);  // behind the plate, facing the outfield
            var cam = go.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = DuskSky[1];
            cam.fieldOfView = 45f;
            cam.nearClipPlane = 0.1f;
            // The original's 100, stretched past every corner of the sky backdrop:
            // at 200, turning to follow a home run put the backdrop's far
            // corners beyond it, and the fill colour showed there.
            cam.farClipPlane = 1000f;
            cam.depth = 100f;   // over every camera the game has
            cam.allowHDR = false;
            // A 2D game may sort see-through things by z alone; the derby is
            // 3D and needs true back-to-front distance.
            cam.transparencySortMode = TransparencySortMode.Perspective;
            return cam;
        }

        /// <summary>The average colour of a texture: the field's, for the grass
        /// around it.</summary>
        static Color AverageColor(Texture2D tex)
        {
            Color32[] pixels;
            try { pixels = tex.GetPixels32(); }
            catch (UnityException) { return new Color(0.25f, 0.55f, 0.2f); }
            if (pixels.Length == 0) return new Color(0.25f, 0.55f, 0.2f);
            long r = 0, g = 0, b = 0;
            foreach (Color32 p in pixels) { r += p.r; g += p.g; b += p.b; }
            float n = pixels.Length * 255f;
            return new Color(r / n, g / n, b / n);
        }

        /// <summary>Marks a piece as part of the field, dimmed with the sky.</summary>
        void World(GameObject piece) => _worldMaterials.Add(piece.GetComponent<MeshRenderer>().sharedMaterial);

        /// <summary>The sky behind the outfield: a tall strip whose colours
        /// change with height (and with SetNight).</summary>
        void BuildSky()
        {
            var go = new GameObject("Sky");
            go.transform.SetParent(_root.transform, false);
            go.transform.localPosition = new Vector3(0f, 0f, SkyZ);

            var verts = new Vector3[SkyHeights.Length * 2];
            for (int i = 0; i < SkyHeights.Length; i++)
            {
                verts[2 * i] = new Vector3(-SkyWidth / 2f, SkyHeights[i], 0f);
                verts[2 * i + 1] = new Vector3(SkyWidth / 2f, SkyHeights[i], 0f);
            }
            var tris = new List<int>();
            for (int i = 0; i < SkyHeights.Length - 1; i++)
            {
                int a = 2 * i;
                tris.AddRange(new[] { a, a + 2, a + 3, a, a + 3, a + 1 });
            }
            _skyMesh = new Mesh { name = "Sky", vertices = verts };
            _skyMesh.SetTriangles(tris, 0);
            _skyMesh.RecalculateBounds();
            _skyColors = new Color[verts.Length];
            _owned.Add(_skyMesh);

            go.AddComponent<MeshFilter>().sharedMesh = _skyMesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            var material = new Material(_shader) { renderQueue = SkyQueue };
            renderer.sharedMaterial = material;
            _owned.Add(material);
        }

        /// <summary>
        /// Once the ball's gone, the streak draws in over TrailFadeSeconds,
        /// from its old end to the spot the ball left from. Each point of a
        /// trail goes when it's older than the trail's time, so the time is
        /// shortened as the fade goes on: from the full length to the age of
        /// the newest point by the end, which takes the points in age order,
        /// oldest first, evenly across the fade. (Trails age with game time,
        /// so the fade uses it too.)
        /// </summary>
        void FadeTrail()
        {
            if (_trailFadeFrom < 0f) return;
            float t = Time.time - _trailFadeFrom;
            if (t >= TrailFadeSeconds)
            {
                _trail.Clear();
                _trail.time = TrailSeconds;
                _trailFadeFrom = -1f;
                return;
            }
            _trail.time = Mathf.Max(0.001f, TrailSeconds + t * (1f - TrailSeconds / TrailFadeSeconds));
        }

        TrailRenderer BuildTrail(Transform ball, Shader glow)
        {
            var go = new GameObject("Trail");
            go.transform.SetParent(_root.transform, false);
            go.transform.position = ball.position;
            var trail = go.AddComponent<TrailRenderer>();
            trail.time = TrailSeconds;
            trail.minVertexDistance = 0.25f;
            trail.widthMultiplier = 0.13f;
            trail.widthCurve = AnimationCurve.Linear(0f, 1f, 1f, 0f);
            trail.numCapVertices = 2;
            var streak = new Gradient();
            streak.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(1f, 0.8f, 0.35f), 1f) },
                new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0f, 1f) });
            trail.colorGradient = streak;
            trail.shadowCastingMode = ShadowCastingMode.Off;
            trail.receiveShadows = false;
            var material = new Material(glow) { renderQueue = BallTrailQueue };
            trail.sharedMaterial = material;
            _owned.Add(material);
            trail.emitting = false;
            return trail;
        }

        /// <summary>A glowing (additive) particle shader for sparks and the
        /// streak, if the game has one; otherwise the sprite shader.</summary>
        static Shader GlowShader(Shader fallback)
        {
            foreach (string name in new[]
            {
                "Legacy Shaders/Particles/Additive", "Particles/Additive",
                "Mobile/Particles/Additive", "Legacy Shaders/Particles/Additive (Soft)"
            })
            {
                Shader s = Shader.Find(name);
                if (s != null)
                {
                    FrontyardMod.LogDetailStatic($"Glow shader: {name}.");
                    return s;
                }
            }
            FrontyardMod.LogDetailStatic("No additive particle shader found; sparks use the sprite shader.");
            return fallback;
        }

        /// <summary>One stretch of the outfield fence, where a wall stood: the
        /// chain link repeated across it (see-through, so the grass and sky
        /// beyond show), a rail along the top and posts along it. The frame
        /// is drawn first, so the wire crosses in front of it.</summary>
        /// <param name="from">The left end, as seen from the plate (mid-height).</param>
        /// <param name="to">The right end.</param>
        void FenceSection(string side, Vector3 from, Vector3 to)
        {
            Vector3 along = to - from;
            float width = along.magnitude;
            Vector3 middle = (from + to) / 2f;
            // Turned so the panel's right (+x) runs from one end to the other,
            // still facing the plate.
            Quaternion turn = Quaternion.FromToRotation(Vector3.right, along.normalized);
            World(Piece($"Fence ({side})",
                DerbyMeshes.Panel(width, WallHeight, new Vector2(width / FenceRepeatWidth, WallHeight / FenceRepeatHeight)),
                middle, texture: "fence.png", mipmaps: true, repeat: true, rotation: turn));
            World(Piece($"Fence rail ({side})", DerbyMeshes.Panel(width, RailHeight),
                middle + turn * new Vector3(0f, WallHeight / 2f - RailHeight / 2f, 0.05f),
                color: FenceFrame, rotation: turn, queue: FenceFrameQueue));
            // Posts at the ends and every PostSpacing between (the ends meet
            // the next stretch's, so each corner gets one post from each).
            int gaps = Mathf.RoundToInt(width / PostSpacing);
            for (int i = 0; i <= gaps; i++)
            {
                float x = -width / 2f + width * i / gaps;
                World(Piece($"Fence post ({side} {i})", DerbyMeshes.Panel(PostWidth, WallHeight),
                    middle + turn * new Vector3(x, 0f, 0.05f), color: FenceFrame, rotation: turn, queue: FenceFrameQueue));
            }
        }

        GameObject Piece(string name, Mesh mesh, Vector3 position, string texture = null,
            Color? color = null, float opacity = 1f, Quaternion? rotation = null,
            int queue = SortedQueue, bool cull = true, bool moves = false, bool mipmaps = false, bool repeat = false)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_root.transform, false);
            go.transform.localPosition = position;
            go.transform.localRotation = rotation ?? Quaternion.identity;

            go.AddComponent<MeshFilter>();
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;

            var material = new Material(_shader) { renderQueue = queue };
            if (texture != null)
            {
                Texture2D tex = LoadTexture(texture, mipmaps);
                if (repeat) tex.wrapMode = TextureWrapMode.Repeat;
                material.mainTexture = tex;
            }
            renderer.sharedMaterial = material;
            _owned.Add(material);

            var shaded = go.AddComponent<ShadedMesh>();
            shaded.Viewer = Camera;
            shaded.LightPosition = _lightPosition;
            shaded.Albedo = color ?? Color.white;
            shaded.Opacity = opacity;
            shaded.CullBackFaces = cull;
            shaded.Moves = moves;
            shaded.Init(mesh);
            return go;
        }

        /// <summary>A text box on the canvas, its top corner (top right for
        /// right-aligned text, top left otherwise) <paramref name="offset"/>
        /// from <paramref name="anchor"/>.</summary>
        ComicText Label(string name, float size, Color color, TextAlignment align,
            Vector2 anchor, Vector2 offset, Vector2 box)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_ui.transform, false);
            var text = go.AddComponent<ComicText>();
            text.Lettering = ComicFont.Shared;
            text.Size = size;
            text.color = color;
            text.Align = align;
            text.raycastTarget = false;
            RectTransform r = text.rectTransform;
            r.anchorMin = r.anchorMax = anchor;
            r.pivot = new Vector2(align == TextAlignment.Right ? 1f : 0f, 1f);
            r.anchoredPosition = offset;
            r.sizeDelta = box;
            return text;
        }

        readonly Dictionary<string, Texture2D> _textures = new Dictionary<string, Texture2D>();

        /// <summary>The original game's textures, built into the mod's DLL.</summary>
        /// <summary>A texture from the mod's resources (PNG or JPG). With
        /// mipmaps for ones drawn small and far off (the ball's stitches, the
        /// bat's grain), which would otherwise sparkle.</summary>
        Texture2D LoadTexture(string file, bool mipmaps = false)
        {
            if (_textures.TryGetValue(file, out Texture2D cached)) return cached;
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = file };
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("FrontyardBaseball." + file))
            {
                if (s == null)
                {
                    FrontyardMod.LogWarnStatic($"Texture {file} is missing from the mod.");
                }
                else
                {
                    var bytes = new byte[s.Length];
                    int read = 0;
                    while (read < bytes.Length)
                    {
                        int n = s.Read(bytes, read, bytes.Length - read);
                        if (n <= 0) break;
                        read += n;
                    }
                    tex.LoadImage(bytes);
                    if (mipmaps)
                    {
                        var withMips = new Texture2D(tex.width, tex.height, TextureFormat.RGBA32, true) { name = file };
                        withMips.SetPixels32(tex.GetPixels32());
                        withMips.Apply(true);
                        UnityEngine.Object.Destroy(tex);
                        tex = withMips;
                        tex.anisoLevel = 4;
                    }
                }
            }
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            _textures[file] = tex;
            _owned.Add(tex);
            return tex;
        }
    }
}
