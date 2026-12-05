using System;

namespace FrontyardBaseball
{
    /// <summary>
    /// A tiny vector, so the rules don't depend on Unity and read the same as
    /// the original JavaScript. The scene code converts to Unity's Vector3.
    /// </summary>
    public struct V3
    {
        public float X, Y, Z;
        public V3(float x, float y, float z) { X = x; Y = y; Z = z; }
        public static V3 operator +(V3 a, V3 b) => new V3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static V3 operator -(V3 a, V3 b) => new V3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static V3 operator *(V3 a, float s) => new V3(a.X * s, a.Y * s, a.Z * s);
    }

    public enum DerbyScreen { Menu, HowToPlay, LevelSelect, Playing }

    /// <summary>
    /// One of the derby's three levels. Each is cleared by hitting enough home
    /// runs in one game, which opens the next. Faster pitches cross
    /// the plate at the same heights as level 1's (the same pitches, thrown
    /// harder), so the only difference is less time to read them.
    /// </summary>
    public sealed class DerbyLevel
    {
        public readonly string Name;
        public readonly int Pitches;
        /// <summary>The default target; the settings can change it (see
        /// DerbyRules.HomeRunsToClear).</summary>
        public readonly int HomeRunsToClear;
        /// <summary>How much faster than level 1 the ball comes in.</summary>
        public readonly float PitchSpeed;
        /// <summary>Extra wait before each pitch after the first, picked at random
        /// in this range (seconds), so the pitches can't be timed by rhythm.</summary>
        public readonly float ExtraDelayMin, ExtraDelayMax;

        public DerbyLevel(string name, int pitches, int homeRunsToClear, float pitchSpeed, float extraDelayMin, float extraDelayMax)
        {
            Name = name;
            Pitches = pitches;
            HomeRunsToClear = homeRunsToClear;
            PitchSpeed = pitchSpeed;
            ExtraDelayMin = extraDelayMin;
            ExtraDelayMax = extraDelayMax;
        }
    }

    public enum MenuItem { Start, HowToPlay }

    /// <summary>How a pitch ended.</summary>
    public enum PitchEnd
    {
        /// <summary>Over the wall, high enough.</summary>
        HomeRun,
        /// <summary>Reached the wall too low to clear it.</summary>
        Fence,
        /// <summary>Got past the batter: into the catcher's glove.</summary>
        Caught,
        /// <summary>Landed in the field, or a hit too weak to get anywhere.</summary>
        InField
    }

    /// <summary>
    /// The rules of Frontyard Baseball (CSE40166, Fall 2017), ported from
    /// frontyard-baseball.js. Everything the original did per animation frame
    /// happens here per Step(), which runs at a fixed 60 steps a second like
    /// the original's world.step(1/60), so the swing feels the same at any
    /// frame rate.
    ///
    /// Coordinates are Unity's: the same as the original's except z is
    /// flipped, so +z points from home plate toward the outfield wall. The
    /// camera sits behind the plate at z = -24 looking down +z.
    ///
    /// Cannon.js is replaced by the few lines of physics the game actually
    /// used: gravity, the ground, the bat's hit and the two menu blocks
    /// dropping into place. The original's outfield walls never had physics
    /// (the wall shape was added to the field by mistake), so they don't here
    /// either: a home run is still judged by the ball's height as it passes
    /// the 64 mark.
    /// </summary>
    public class DerbyRules
    {
        // ---- Numbers from the original --------------------------------------

        public const float StepSeconds = 1f / 60f;

        const float Gravity = -10f;
        const float GroundY = -1.5f;
        public const float BallRadius = 0.075f;
        const float GroundFriction = 0.3f;     // Cannon's default contact material
        const float LinearDamping = 0.01f;     // Cannon's default body damping

        // The original threw from 3 up (4.5 above the grass): head height for
        // Hornet standing, but her hand is far lower in her lunge. So the ball
        // leaves from her hand, with a little more lift to make up the
        // difference: it crosses the plate at the same height and time as the
        // original's pitch (it's the same pitch, seen from a lower start).
        const float OriginalPitchY = 3f;
        static readonly V3 PitchFrom = new V3(0f, 0.3f, 10f);

        // The see-through aiming square in front of the plate (hud.png), and
        // where the aim marker starts. The aim can only be set inside it.
        public const float AimPlaneZ = -21.45f;
        public const float AimHalfSize = 0.5f;
        static readonly V3 AimStart = new V3(0f, 0f, -21.5f);

        // The bat's hit zone: a cylinder pointing at the pitcher, centered just
        // under the aim marker. It never turns with the swing; the swing only
        // decides *when* it can hit.
        const float BatZoneRadius = 0.1f;
        const float BatZoneHalfLength = 0.375f;
        const float BatZoneBelowAim = 0.1f;

        // Where the bat model's knob sits relative to the aim marker. Only for
        // drawing: hits come from the hit zone above. The original had the knob
        // 0.05 below the marker, which swung the barrel about 0.2 under the hit
        // zone; 0.13 above puts the middle of the swing through the zone's
        // centre, on the fat of the barrel (0.71 of its length).
        static readonly V3 BatGripFromAim = new V3(-1.1125f, 0.13f, 0f);

        // Swing angles, in the original's Euler angles (radians): rotY turns
        // the bat around, rotZ tips it.
        const float RestRotY = (float)(Math.PI * -2.0 / 3.0);
        const float RestRotZ = (float)(Math.PI * -1.0 / 6.0);
        const float SwingEndRotY = (float)(Math.PI * 3.0 / 6.0);
        // The bat tips down 6 degrees a step until past this, then back up. The
        // original's -105 let it tip one more step after the middle of the
        // swing (to -108), so the barrel dipped low just after contact; -99
        // makes contact (-102) the lowest point, rising from there. Drawing only.
        const float LowestRotZ = (float)(Math.PI * -0.55);
        const float HitWindowRotY = (float)(Math.PI * 5.0 / 12.0);
        const float SwingStepY = (float)(Math.PI / 18.0);
        const float TipStepZ = (float)(Math.PI / 30.0);
        const float ReturnStepY = (float)(Math.PI / 30.0);

        // Menu blocks: drawn 2.04 x 1 x 0.5, but their physics boxes (which
        // decide where they settle) used these half-heights.
        public static readonly V3 MenuBlockSize = new V3(2.04f, 1f, 0.5f);
        static readonly V3 StartBlockFrom = new V3(0f, 2f, -20f);
        static readonly V3 HowBlockFrom = new V3(0f, 0.5f, -20f);
        const float StartBlockHalfHeight = 0.51f;
        const float HowBlockHalfHeight = 0.5f;

        // A pause before each pitch, longer after a home run (time to enjoy it).
        const float PitchDelaySeconds = 1.0f;
        const float AfterHomeRunDelaySeconds = 2.0f;
        // The first pitch of a game waits for the pitcher's opening line.
        const float FirstPitchDelaySeconds = 2.5f;

        // Pitch is over past the wall, or landed fair, or got past the batter.
        const float WallZ = 64f;
        const float HomeRunHeight = 5.5f;
        const float SlowBallSpeed = 20f;
        const float LandedHeight = -0.3f;     // the catch: this low behind the plate

        // The drawn outfield fence, for the ball to bounce off once a pitch is
        // over (during play it still passes through, as in the original, and
        // a fence hit is called at WallZ). The centre stretch runs along z 72;
        // the sides follow the original side walls' lines, out to the near ends.
        public const float FenceZ = 72f;
        public static readonly float FenceCornerX = 48f - 8f * (float)Math.Tan(Math.PI / 6.0);
        public static readonly float FenceNearEndX = 72f;
        public static readonly float FenceNearEndZ = 64f - 48f * (float)Math.Cos(Math.PI / 6.0);
        public const float FenceTop = 6f;
        public static float GrassHeight => GroundY;

        // After a pitch ends on the grass or at the fence, the ball stays a
        // while, bouncing: it's taken away by the next pitch, or this long.
        const float SettleSeconds = 2.0f;
        const float GrassBounce = 0.45f;     // how much of the fall it bounces back
        const float GrassSkid = 0.8f;        // how much speed along the grass a bounce keeps
        const float FenceBounce = 0.3f;      // chain link gives: a dull rebound
        const float FenceDrag = 0.6f;        // and it drags on the ball along it
        const float BounceSpeedToHear = 1.5f;
        const float BehindPlateZ = -25f;

        // ---- The levels ------------------------------------------------------

        /// <summary>The three levels, easiest first (level 1 is Levels[0]).</summary>
        public static readonly DerbyLevel[] Levels =
        {
            new DerbyLevel("Greenpath", 20, 8, 1.0f, 0f, 0f),
            new DerbyLevel("Godhome", 20, 12, 1.2f, 0f, 0f),
            new DerbyLevel("Path of Pain", 40, 32, 1.45f, 1f, 2f),
        };
        public static int LevelCount => Levels.Length;

        // The level blocks: a little smaller than the menu blocks, so three
        // stack in view. Level 1 at the bottom, the Path of Pain on top.
        public static readonly V3 LevelBlockSize = new V3(MenuBlockSize.X * 0.85f, MenuBlockSize.Y * 0.85f, MenuBlockSize.Z * 0.85f);
        const float LevelBlockDropGap = 1.4f;   // how far apart they start falling
        const float LevelBlockDropFrom = 0f;    // level 1's start height

        // ---- State the scene draws ------------------------------------------

        public DerbyScreen Screen { get; private set; } = DerbyScreen.Menu;
        public int HomeRuns { get; private set; }
        public int PitchesThrown { get; private set; }
        /// <summary>Past the level's last pitch: a home run on the last pitch
        /// earns another, and so on until one isn't (not in the original).</summary>
        public bool InSuddenDeath => Screen == DerbyScreen.Playing && PitchesThrown >= CurrentLevel.Pitches;

        /// <summary>The level being played, or last played (1 to 3).</summary>
        public int Level { get; private set; } = 1;
        public DerbyLevel CurrentLevel => Levels[Level - 1];
        /// <summary>How many levels have been cleared (0 to 3); the next one up
        /// is open.</summary>
        public int LevelsCleared { get; private set; }
        public bool IsUnlocked(int level) => level >= 1 && level <= LevelCount && (_unlockAll || level <= LevelsCleared + 1);
        readonly bool _unlockAll;   // every level open (the Unlock All Levels setting)
        readonly int[] _toClear;    // home runs each level needs, from the settings

        /// <summary>Home runs needed to clear a level (1 to 3) in one game.</summary>
        public int HomeRunsToClear(int level) => _toClear[level - 1];
        public bool IsCleared(int level) => level >= 1 && level <= LevelsCleared;

        /// <summary>A game has finished this visit; the next three say how.</summary>
        public bool GamePlayed { get; private set; }
        public bool LastGameCleared { get; private set; }
        /// <summary>The last game cleared its level for the first time (and
        /// opened the next, if there is one).</summary>
        public bool LastGameFirstClear { get; private set; }

        /// <summary>Where each level block is (index 0 is level 1).</summary>
        public V3 LevelBlock(int level) => _levelBlocks[level - 1];
        readonly V3[] _levelBlocks = new V3[3];
        readonly float[] _levelBlockFall = new float[3];

        public bool BallInPlay { get; private set; }
        /// <summary>Counts up with every pitch, so a new ball isn't blended
        /// with the last one.</summary>
        public int PitchId { get; private set; }

        /// <summary>Steps (1/60 s) until the next pitch leaves the pitcher's hand;
        /// 0 when none is waiting.</summary>
        public int StepsToPitch => _stepsToPitch;
        public V3 BallPosition { get; private set; }
        V3 _ballVelocity;

        public V3 Aim { get; private set; } = AimStart;

        public float BatRotY { get; private set; } = RestRotY;
        public float BatRotZ { get; private set; } = RestRotZ;
        public V3 BatGrip => Aim + BatGripFromAim;

        public V3 StartBlock { get; private set; } = StartBlockFrom;
        public V3 HowBlock { get; private set; } = HowBlockFrom;
        float _startBlockFall, _howBlockFall;

        bool _swinging, _doneSwinging, _downSwing, _canHit;
        int _stepsToPitch;   // counting down to the next pitch; 0 = none waiting
        readonly Random _random = new Random();

        // ---- What happened this step (for sounds and effects) ----------------

        public bool HitThisStep { get; private set; }
        public bool HomeRunThisStep { get; private set; }
        public bool PitchOverThisStep { get; private set; }
        public bool GameOverThisStep { get; private set; }
        /// <summary>The ball, after its pitch, hit the drawn fence this step.</summary>
        public bool FenceHitThisStep { get; private set; }
        /// <summary>The ball, after its pitch, bounced on the grass this step:
        /// how fast it came down (0 if it didn't).</summary>
        public float BounceThisStep { get; private set; }
        /// <summary>A home run ball crossed the drawn fence this step, at
        /// HomeRunExit (where it leaves the park, for the firework).</summary>
        public bool HomeRunExitThisStep { get; private set; }
        public V3 HomeRunExit { get; private set; }
        bool _flyingOut;   // a home run ball, flown on to the drawn fence

        /// <summary>The ball is on show: in play, or bouncing to a stop after
        /// its pitch ended on the grass or at the fence.</summary>
        public bool BallShown => BallInPlay || _settleSteps > 0;
        int _settleSteps;
        bool _fenceHeard;

        /// <summary>How the last finished pitch ended.</summary>
        public PitchEnd LastPitchEnd { get; private set; }

        /// <summary>The ball in play was hit and is going to be a home run. Known
        /// at contact: after it, only gravity and the grass act on the ball, so
        /// its flight can be played forward straight away.</summary>
        public bool BallHeadedOut { get; private set; }

        /// <param name="homeRunsToClear">Each level's target, easiest first; a
        /// missing or zero one uses the level's default. Kept between 1 and the
        /// level's pitches.</param>
        public DerbyRules(int levelsCleared, bool unlockAll = false, int[] homeRunsToClear = null)
        {
            LevelsCleared = Math.Max(0, Math.Min(LevelCount, levelsCleared));
            _unlockAll = unlockAll;
            _toClear = new int[LevelCount];
            for (int i = 0; i < LevelCount; i++)
            {
                int wanted = homeRunsToClear != null && i < homeRunsToClear.Length && homeRunsToClear[i] > 0
                    ? homeRunsToClear[i] : Levels[i].HomeRunsToClear;
                _toClear[i] = Math.Max(1, Math.Min(Levels[i].Pitches, wanted));
            }
            ResetLevelBlocks();
        }

        // ---- Player input ------------------------------------------------------

        /// <summary>Whether the aim marker can be moved right now.</summary>
        public bool CanAim => Screen == DerbyScreen.Playing && !_swinging;

        /// <summary>Puts the aim marker at a point on the aiming square, as the
        /// mouse did. Points outside the square are ignored, as in the original
        /// (the marker stays where the mouse left the square).</summary>
        public void AimAt(float x, float y)
        {
            if (!CanAim) return;
            if (Math.Abs(x) > AimHalfSize || Math.Abs(y) > AimHalfSize) return;
            Aim = new V3(x, y, AimPlaneZ);
        }

        /// <summary>Nudges the aim marker (keyboard or controller), kept inside
        /// the aiming square.</summary>
        public void NudgeAim(float dx, float dy)
        {
            if (!CanAim) return;
            float x = Clamp(Aim.X + dx, -AimHalfSize, AimHalfSize);
            float y = Clamp(Aim.Y + dy, -AimHalfSize, AimHalfSize);
            Aim = new V3(x, y, AimPlaneZ);
        }

        /// <summary>A click or Attack press while playing: start a swing, unless
        /// one is already going or the bat is still coming back. Returns
        /// whether a swing started.</summary>
        public bool Swing()
        {
            if (Screen != DerbyScreen.Playing || _swinging || _doneSwinging) return false;
            _swinging = true;
            _downSwing = true;
            return true;
        }

        /// <summary>Picking a menu block (clicked, or chosen with the
        /// keyboard/controller). Start Game goes on to the level blocks.</summary>
        public void Choose(MenuItem item)
        {
            if (Screen != DerbyScreen.Menu) return;
            if (item == MenuItem.Start)
            {
                Screen = DerbyScreen.LevelSelect;
                ResetLevelBlocks();
            }
            else
            {
                Screen = DerbyScreen.HowToPlay;
            }
        }

        /// <summary>Picking a level block: starts a game at that level, if it's
        /// open. Returns whether it started.</summary>
        public bool ChooseLevel(int level)
        {
            if (Screen != DerbyScreen.LevelSelect || !IsUnlocked(level)) return false;
            Level = level;
            Screen = DerbyScreen.Playing;
            HomeRuns = 0;
            PitchesThrown = 0;
            _canHit = false;
            PitchAfter(FirstPitchDelaySeconds);
            return true;
        }

        /// <summary>Back from the level blocks to the menu.</summary>
        public void LeaveLevelSelect()
        {
            if (Screen == DerbyScreen.LevelSelect) Screen = DerbyScreen.Menu;
        }

        /// <summary>Which level block a ray from the camera hits, if any.</summary>
        public int? LevelUnder(V3 rayFrom, V3 rayDir)
        {
            if (Screen != DerbyScreen.LevelSelect) return null;
            for (int level = 1; level <= LevelCount; level++)
                if (RayHitsBox(rayFrom, rayDir, LevelBlock(level), LevelBlockSize)) return level;
            return null;
        }

        /// <summary>Any click on the How To Play screen goes back to the menu.</summary>
        public void LeaveHowToPlay()
        {
            if (Screen == DerbyScreen.HowToPlay) Screen = DerbyScreen.Menu;
        }

        /// <summary>Which menu block a ray from the camera hits, if any.</summary>
        public MenuItem? MenuItemUnder(V3 rayFrom, V3 rayDir)
        {
            if (Screen != DerbyScreen.Menu) return null;
            if (RayHitsBox(rayFrom, rayDir, StartBlock, MenuBlockSize)) return MenuItem.Start;
            if (RayHitsBox(rayFrom, rayDir, HowBlock, MenuBlockSize)) return MenuItem.HowToPlay;
            return null;
        }

        // ---- One step (1/60 s) ---------------------------------------------------

        public void Step()
        {
            HitThisStep = HomeRunThisStep = PitchOverThisStep = GameOverThisStep = FenceHitThisStep = false;
            HomeRunExitThisStep = false;
            BounceThisStep = 0f;
            const float dt = StepSeconds;

            // The blocks keep settling behind the How To Play panel too, as
            // Cannon.js kept simulating them.
            if (Screen != DerbyScreen.Playing) DropMenuBlocks(dt);
            if (Screen == DerbyScreen.LevelSelect) DropLevelBlocks(dt);

            if (BallInPlay)
            {
                if (_canHit && BallTouchesBat()) HitBall();
                MoveBall(dt);
            }
            else
            {
                if (_settleSteps > 0)
                {
                    _settleSteps--;
                    if (_flyingOut) FlyOut(dt);
                    else SettleBall(dt);
                }
                if (Screen == DerbyScreen.Playing && _stepsToPitch > 0 && --_stepsToPitch == 0) Pitch();
            }

            AnimateSwing();

            if (Screen == DerbyScreen.Playing && BallInPlay && PitchIsOver()) EndPitch();
        }

        // ---- Pitching and hitting ---------------------------------------------

        void Pitch()
        {
            float r1 = (float)_random.NextDouble();
            float r2 = (float)_random.NextDouble();
            float r3 = (float)_random.NextDouble();
            PitchId++;
            BallHeadedOut = false;
            _settleSteps = 0;   // the last ball, if it's still bouncing, goes
            _flyingOut = false;
            BallPosition = PitchFrom;
            var v = new V3(r1 / 4f - 0.125f, 5f + r2 / 3f, -((r3 - 0.5f) + 22f));
            float timeToPlate = (PitchFrom.Z - AimPlaneZ) / -v.Z;
            v.Y += (OriginalPitchY - PitchFrom.Y) / timeToPlate;
            _ballVelocity = ThrownHarder(v, CurrentLevel.PitchSpeed);
            BallInPlay = true;
        }

        /// <summary>
        /// The same pitch, thrown <paramref name="speed"/> times as fast: it
        /// crosses the aiming square at the same spot, sooner. Across and toward
        /// the plate scale straight up; the lift is worked out so the ball
        /// still crosses at the same height, with less time to fall. (The
        /// flight is linear in the lift as long as the ball stays off the
        /// grass, so two trial throws give it exactly.)
        /// </summary>
        static V3 ThrownHarder(V3 v, float speed)
        {
            if (Math.Abs(speed - 1f) < 1e-4f) return v;
            float wanted = PlateHeight(v);
            var faster = new V3(v.X * speed, v.Y, v.Z * speed);
            float atLift = PlateHeight(faster);
            float atMoreLift = PlateHeight(new V3(faster.X, faster.Y + 1f, faster.Z));
            float perLift = atMoreLift - atLift;
            if (Math.Abs(perLift) > 1e-5f) faster.Y += (wanted - atLift) / perLift;
            return faster;
        }

        /// <summary>The height a pitch crosses the aiming square at, played
        /// forward step by step as Step() will.</summary>
        static float PlateHeight(V3 v)
        {
            V3 p = PitchFrom;
            for (int i = 0; i < 60 * 10; i++)
            {
                V3 before = p;
                Advance(ref p, ref v, StepSeconds);
                if (p.Z <= AimPlaneZ)
                {
                    float t = (before.Z - AimPlaneZ) / (before.Z - p.Z);
                    return before.Y + (p.Y - before.Y) * t;
                }
            }
            return p.Y;
        }

        V3 BatZoneCenter => new V3(Aim.X, Aim.Y - BatZoneBelowAim, Aim.Z);

        bool BallTouchesBat()
        {
            V3 d = BallPosition - BatZoneCenter;
            float side = (float)Math.Sqrt(d.X * d.X + d.Y * d.Y);
            return side < BatZoneRadius + BallRadius
                && Math.Abs(d.Z) < BatZoneHalfLength + BallRadius;
        }

        /// <summary>
        /// The original's hit: meet the ball early (still in front of the bat)
        /// and it's pulled left, late and it goes right; hit it above the bat's
        /// middle and it lifts; off-center sideways and it loses distance.
        /// </summary>
        void HitBall()
        {
            V3 bat = BatZoneCenter;
            V3 ball = BallPosition;
            _ballVelocity = new V3(
                -(ball.Z - bat.Z) * 50f,
                (ball.Y - bat.Y) * 100f,
                (float)Math.Cos(Math.PI * (ball.X - bat.X)) * 75f);
            HitThisStep = true;
            BallHeadedOut = Predict(BallPosition, _ballVelocity) == PitchEnd.HomeRun;
        }

        /// <summary>Plays a ball's flight forward to the end of the pitch, step by
        /// step exactly as Step() will, and says how it ends.</summary>
        static PitchEnd Predict(V3 p, V3 v)
        {
            for (int i = 0; i < 60 * 30; i++)
            {
                Advance(ref p, ref v, StepSeconds);
                if (IsOver(p, v)) return Classify(p, v);
            }
            return PitchEnd.InField;
        }

        void MoveBall(float dt)
        {
            V3 p = BallPosition, v = _ballVelocity;
            float falling = -(v.Y + Gravity * dt);   // how fast it's coming down this step
            Advance(ref p, ref v, dt);
            // The grass stops the fall dead (no bounce in play, as in the
            // original); kept so the ball can bounce once the pitch is over.
            _landingFall = p.Y <= GroundY + BallRadius + 0.001f && falling > 0f ? falling : 0f;
            BallPosition = p;
            _ballVelocity = v;
        }
        float _landingFall;

        /// <summary>One step of the ball's flight: gravity, Cannon's damping, and
        /// the grass.</summary>
        static void Advance(ref V3 position, ref V3 velocity, float dt)
        {
            V3 v = velocity;
            v.Y += Gravity * dt;
            v = v * (float)Math.Pow(1.0 - LinearDamping, dt);
            V3 p = position + v * dt;

            // On the grass: no bounce (Cannon's default), and friction slows it.
            float floor = GroundY + BallRadius;
            if (p.Y <= floor)
            {
                p.Y = floor;
                if (v.Y < 0f) v.Y = 0f;
                float speed = (float)Math.Sqrt(v.X * v.X + v.Z * v.Z);
                if (speed > 0f)
                {
                    float slowed = Math.Max(0f, speed - GroundFriction * -Gravity * dt);
                    v.X *= slowed / speed;
                    v.Z *= slowed / speed;
                }
            }

            position = p;
            velocity = v;
        }

        bool PitchIsOver() => IsOver(BallPosition, _ballVelocity);

        /// <summary>
        /// Whether a pitch is over: past the wall, slowed right down, low
        /// behind the plate (the catch), or a hit ball down on the grass.
        /// (The original also ended a hit ball once it dropped below -0.3,
        /// 1.1 above the grass, so every hit that stayed in the park vanished
        /// in mid-air, most of them a frame or two after the tonk. A hit now
        /// flies until it lands.)
        /// </summary>
        static bool IsOver(V3 p, V3 v)
        {
            return p.Z > WallZ
                || Math.Abs(v.Z) < SlowBallSpeed
                || (p.Y < LandedHeight && p.Z < BehindPlateZ)
                || (p.Y <= GroundY + BallRadius + 0.001f && v.Z > 0f);
        }

        /// <summary>How a pitch that's over ended (see IsOver).</summary>
        static PitchEnd Classify(V3 p, V3 v)
        {
            if (p.Z > WallZ) return p.Y > HomeRunHeight ? PitchEnd.HomeRun : PitchEnd.Fence;
            if (p.Z < BehindPlateZ) return PitchEnd.Caught;
            return PitchEnd.InField;
        }

        void EndPitch()
        {
            BallInPlay = false;
            PitchOverThisStep = true;
            PitchesThrown++;
            LastPitchEnd = Classify(BallPosition, _ballVelocity);

            // Down on the grass or at the fence: the ball stays a while and
            // bounces (see SettleBall). The fence sound waits for it to reach
            // the drawn fence, a little past where the fence hit is called.
            // A home run is called at z 64; the ball flies on until it crosses
            // the drawn fence (a few units further), where it bursts.
            _flyingOut = LastPitchEnd == PitchEnd.HomeRun;
            if (_flyingOut) _settleSteps = (int)Math.Round(1f / StepSeconds);

            if (LastPitchEnd == PitchEnd.InField || LastPitchEnd == PitchEnd.Fence)
            {
                _settleSteps = (int)Math.Round(SettleSeconds / StepSeconds);
                _fenceHeard = false;
                // Just landed (the landing sound plays for the pitch's end):
                // its first bounce.
                if (_landingFall > BounceSpeedToHear)
                {
                    V3 v = _ballVelocity;
                    v.Y = _landingFall * GrassBounce;
                    v.X *= GrassSkid;
                    v.Z *= GrassSkid;
                    _ballVelocity = v;
                }
            }

            if (LastPitchEnd == PitchEnd.HomeRun)
            {
                HomeRuns++;
                HomeRunThisStep = true;
            }

            // Sudden death: the game ends with the level's last pitch, or after
            // it with the first that isn't a home run. So while there's a pitch
            // left, any target can still be reached.
            if (PitchesThrown >= CurrentLevel.Pitches && LastPitchEnd != PitchEnd.HomeRun)
            {
                _stepsToPitch = 0;
                GameOverThisStep = true;
                GamePlayed = true;
                LastGameCleared = HomeRuns >= HomeRunsToClear(Level);
                // Clears only count in order: with every level unlocked for
                // testing, a clear further up doesn't mark the ones below.
                LastGameFirstClear = LastGameCleared && Level == LevelsCleared + 1;
                if (LastGameFirstClear) LevelsCleared = Level;
                Screen = DerbyScreen.Menu;
                ResetMenuBlocks();
                return;
            }

            // The original pitched again straight away; here there's a pause,
            // and on the hardest level a random extra wait on top.
            float wait = LastPitchEnd == PitchEnd.HomeRun ? AfterHomeRunDelaySeconds : PitchDelaySeconds;
            DerbyLevel level = CurrentLevel;
            if (level.ExtraDelayMax > 0f)
                wait += level.ExtraDelayMin + (float)_random.NextDouble() * (level.ExtraDelayMax - level.ExtraDelayMin);
            PitchAfter(wait);
        }

        /// <summary>
        /// One step of a finished pitch's ball: it falls, bounces on the grass
        /// (losing most of its fall each time, and skidding), rolls to a stop,
        /// and rebounds off the drawn fence below its top. For show only: the
        /// pitch was already called.
        /// </summary>
        void SettleBall(float dt)
        {
            V3 p = BallPosition, v = _ballVelocity;
            v.Y += Gravity * dt;
            v = v * (float)Math.Pow(1.0 - LinearDamping, dt);
            V3 next = p + v * dt;

            float floor = GroundY + BallRadius;
            if (next.Y <= floor)
            {
                next.Y = floor;
                if (v.Y < -BounceSpeedToHear)
                {
                    BounceThisStep = -v.Y;
                    v.Y = -v.Y * GrassBounce;
                    v.X *= GrassSkid;
                    v.Z *= GrassSkid;
                }
                else
                {
                    // Rolling: friction, as in play.
                    v.Y = 0f;
                    float speed = (float)Math.Sqrt(v.X * v.X + v.Z * v.Z);
                    if (speed > 0f)
                    {
                        float slowed = Math.Max(0f, speed - GroundFriction * -Gravity * dt);
                        v.X *= slowed / speed;
                        v.Z *= slowed / speed;
                    }
                }
            }

            if (next.Y < FenceTop)
            {
                BounceOffFence(p, ref next, ref v, -FenceNearEndX, FenceNearEndZ, -FenceCornerX, FenceZ);
                BounceOffFence(p, ref next, ref v, -FenceCornerX, FenceZ, FenceCornerX, FenceZ);
                BounceOffFence(p, ref next, ref v, FenceCornerX, FenceZ, FenceNearEndX, FenceNearEndZ);
            }

            BallPosition = next;
            _ballVelocity = v;
        }

        /// <summary>A home run ball's last moments: on through the air until it
        /// crosses the drawn fence (over it, or through it if it's dropped
        /// that low), where it's gone, and HomeRunExit says where.</summary>
        void FlyOut(float dt)
        {
            V3 before = BallPosition, p = before, v = _ballVelocity;
            Advance(ref p, ref v, dt);
            BallPosition = p;
            _ballVelocity = v;
            if (Crosses(before, p, -FenceNearEndX, FenceNearEndZ, -FenceCornerX, FenceZ)
                || Crosses(before, p, -FenceCornerX, FenceZ, FenceCornerX, FenceZ)
                || Crosses(before, p, FenceCornerX, FenceZ, FenceNearEndX, FenceNearEndZ))
            {
                HomeRunExitThisStep = true;
                HomeRunExit = p;
                _settleSteps = 0;
                _flyingOut = false;
            }
        }

        /// <summary>Whether a step from <paramref name="before"/> to
        /// <paramref name="after"/> crosses one stretch of fence (seen from
        /// above) from the field side.</summary>
        static bool Crosses(V3 before, V3 after, float ax, float az, float bx, float bz)
        {
            float dx = bx - ax, dz = bz - az;
            float length = (float)Math.Sqrt(dx * dx + dz * dz);
            if (length <= 0f) return false;
            float tx = dx / length, tz = dz / length;
            float nx = -tz, nz = tx;
            if (nx * (0f - ax) + nz * (0f - az) < 0f) { nx = -nx; nz = -nz; }
            float along = (after.X - ax) * tx + (after.Z - az) * tz;
            if (along < 0f || along > length) return false;
            float offBefore = (before.X - ax) * nx + (before.Z - az) * nz;
            float offAfter = (after.X - ax) * nx + (after.Z - az) * nz;
            return offBefore >= 0f && offAfter < 0f;
        }

        /// <summary>A rebound off one stretch of fence (a line on the ground
        /// from a to b, seen from above), if the ball has reached it from the
        /// field side this step (one that went over the top stays beyond).</summary>
        void BounceOffFence(V3 before, ref V3 p, ref V3 v, float ax, float az, float bx, float bz)
        {
            float dx = bx - ax, dz = bz - az;
            float length = (float)Math.Sqrt(dx * dx + dz * dz);
            if (length <= 0f) return;
            float tx = dx / length, tz = dz / length;
            // The side facing home plate (the origin is on the field side).
            float nx = -tz, nz = tx;
            if (nx * (0f - ax) + nz * (0f - az) < 0f) { nx = -nx; nz = -nz; }

            float along = (p.X - ax) * tx + (p.Z - az) * tz;
            if (along < 0f || along > length) return;
            float off = (p.X - ax) * nx + (p.Z - az) * nz;   // + on the field side
            float offBefore = (before.X - ax) * nx + (before.Z - az) * nz;
            if (off > BallRadius || offBefore < BallRadius - 0.01f) return;   // not there yet, or already beyond

            float into = v.X * nx + v.Z * nz;
            if (into < 0f)
            {
                if (!_fenceHeard) { FenceHitThisStep = true; _fenceHeard = true; }
                float sideways = v.X * tx + v.Z * tz;
                float back = -into * FenceBounce;
                sideways *= FenceDrag;
                v.X = nx * back + tx * sideways;
                v.Z = nz * back + tz * sideways;
            }
            p.X += nx * (BallRadius - off);
            p.Z += nz * (BallRadius - off);
        }

        void PitchAfter(float seconds)
        {
            _stepsToPitch = Math.Max(1, (int)Math.Round(seconds / StepSeconds));
        }

        // ---- The swing --------------------------------------------------------

        void AnimateSwing()
        {
            if (_swinging)
            {
                if (BatRotY < SwingEndRotY)
                {
                    if (_downSwing && BatRotZ > LowestRotZ)
                    {
                        BatRotZ -= TipStepZ;
                    }
                    else
                    {
                        _downSwing = false;
                        BatRotZ += TipStepZ;
                    }
                    BatRotY += SwingStepY;
                    _canHit = BatRotY < HitWindowRotY && BatRotY > -HitWindowRotY;
                }
                else
                {
                    _swinging = false;
                    _doneSwinging = true;
                }
            }

            if (_doneSwinging)
            {
                if (BatRotY > RestRotY)
                {
                    BatRotY -= ReturnStepY;
                }
                else
                {
                    _doneSwinging = false;
                    BatRotZ = RestRotZ;
                }
            }
        }

        // ---- Menu blocks --------------------------------------------------------

        void ResetMenuBlocks()
        {
            StartBlock = StartBlockFrom;
            HowBlock = HowBlockFrom;
            _startBlockFall = _howBlockFall = 0f;
        }

        /// <summary>The two menu blocks drop and stack on the grass, How To Play
        /// underneath, the way Cannon.js settled them.</summary>
        void DropMenuBlocks(float dt)
        {
            V3 how = HowBlock;
            _howBlockFall += Gravity * dt;
            how.Y += _howBlockFall * dt;
            float howRest = GroundY + HowBlockHalfHeight;
            if (how.Y <= howRest) { how.Y = howRest; _howBlockFall = 0f; }
            HowBlock = how;

            V3 start = StartBlock;
            _startBlockFall += Gravity * dt;
            start.Y += _startBlockFall * dt;
            float startRest = how.Y + HowBlockHalfHeight + StartBlockHalfHeight;
            if (start.Y <= startRest) { start.Y = startRest; _startBlockFall = 0f; }
            StartBlock = start;
        }

        void ResetLevelBlocks()
        {
            for (int i = 0; i < _levelBlocks.Length; i++)
            {
                _levelBlocks[i] = new V3(StartBlockFrom.X, LevelBlockDropFrom + i * LevelBlockDropGap, StartBlockFrom.Z);
                _levelBlockFall[i] = 0f;
            }
        }

        /// <summary>The level blocks drop and stack on the grass, level 1 at the
        /// bottom. They start further apart than they stack, and all fall the
        /// same way, so each lands before the one above reaches it.</summary>
        void DropLevelBlocks(float dt)
        {
            float h = LevelBlockSize.Y;
            for (int i = 0; i < _levelBlocks.Length; i++)
            {
                V3 b = _levelBlocks[i];
                _levelBlockFall[i] += Gravity * dt;
                b.Y += _levelBlockFall[i] * dt;
                float rest = GroundY + h / 2f + i * h;
                if (b.Y <= rest) { b.Y = rest; _levelBlockFall[i] = 0f; }
                _levelBlocks[i] = b;
            }
        }

        // ---- Helpers ------------------------------------------------------------

        static float Clamp(float v, float lo, float hi) => v < lo ? lo : (v > hi ? hi : v);

        /// <summary>Ray against an unrotated box (slab test).</summary>
        static bool RayHitsBox(V3 from, V3 dir, V3 center, V3 size)
        {
            float tMin = 0f, tMax = float.MaxValue;
            float[] o = { from.X, from.Y, from.Z };
            float[] d = { dir.X, dir.Y, dir.Z };
            float[] lo = { center.X - size.X / 2f, center.Y - size.Y / 2f, center.Z - size.Z / 2f };
            float[] hi = { center.X + size.X / 2f, center.Y + size.Y / 2f, center.Z + size.Z / 2f };
            for (int i = 0; i < 3; i++)
            {
                if (Math.Abs(d[i]) < 1e-8f)
                {
                    if (o[i] < lo[i] || o[i] > hi[i]) return false;
                    continue;
                }
                float t1 = (lo[i] - o[i]) / d[i];
                float t2 = (hi[i] - o[i]) / d[i];
                if (t1 > t2) { float t = t1; t1 = t2; t2 = t; }
                tMin = Math.Max(tMin, t1);
                tMax = Math.Min(tMax, t2);
                if (tMin > tMax) return false;
            }
            return true;
        }
    }

    /// <summary>
    /// Where the moving things are: the ball, the bat's swing angles and the
    /// menu blocks. The rules move them 60 times a second; the screen usually
    /// refreshes at a different rate, so each frame shows a blend of the last
    /// two steps instead of whichever step happened to come last, which made
    /// the bat judder.
    /// </summary>
    public struct DerbyPose
    {
        public bool BallInPlay;
        public int PitchId;
        public V3 Ball;
        public float BatRotY, BatRotZ;
        public V3 StartBlock, HowBlock;
        public V3 Level1Block, Level2Block, Level3Block;

        public V3 LevelBlock(int level) => level == 1 ? Level1Block : level == 2 ? Level2Block : Level3Block;

        public static DerbyPose Of(DerbyRules r) => new DerbyPose
        {
            BallInPlay = r.BallShown,   // on show (in play, or bouncing after)
            PitchId = r.PitchId,
            Ball = r.BallPosition,
            BatRotY = r.BatRotY,
            BatRotZ = r.BatRotZ,
            StartBlock = r.StartBlock,
            HowBlock = r.HowBlock,
            Level1Block = r.LevelBlock(1),
            Level2Block = r.LevelBlock(2),
            Level3Block = r.LevelBlock(3)
        };

        /// <summary><paramref name="t"/> of the way from <paramref name="from"/>
        /// to <paramref name="to"/>. A ball that wasn't in play before, or is a
        /// new pitch, starts where it is.</summary>
        public static DerbyPose Blend(DerbyPose from, DerbyPose to, float t)
        {
            if (t <= 0f) t = 0f;
            if (t >= 1f) return to;
            DerbyPose p = to;
            if (from.BallInPlay && to.BallInPlay && from.PitchId == to.PitchId)
                p.Ball = Lerp(from.Ball, to.Ball, t);
            p.BatRotY = from.BatRotY + (to.BatRotY - from.BatRotY) * t;
            p.BatRotZ = from.BatRotZ + (to.BatRotZ - from.BatRotZ) * t;
            p.StartBlock = Lerp(from.StartBlock, to.StartBlock, t);
            p.HowBlock = Lerp(from.HowBlock, to.HowBlock, t);
            p.Level1Block = Lerp(from.Level1Block, to.Level1Block, t);
            p.Level2Block = Lerp(from.Level2Block, to.Level2Block, t);
            p.Level3Block = Lerp(from.Level3Block, to.Level3Block, t);
            return p;
        }

        static V3 Lerp(V3 a, V3 b, float t) => a + (b - a) * t;
    }
}
