using System.Collections.Generic;

namespace FrontyardBaseball
{
    /// <summary>
    /// Settings saved by the Modding API to FrontyardBaseball.GlobalSettings.json
    /// in the game's save folder. Delete the file to go back to the defaults
    /// (the levels cleared are kept with each save file instead).
    /// </summary>
    public class FrontyardSettings
    {
        /// <summary>Every level open, whatever this save has cleared: for
        /// testing. Clears made this way only count in order (clearing the Path
        /// of Pain with nothing else cleared doesn't mark it).</summary>
        public bool UnlockAllLevels;

        /// <summary>With Randomizer 4 installed: each level's clear is an item
        /// check in seeds made from now on, and the three relic rewards join the
        /// item pool. Also in the mod's menu.</summary>
        public bool RandomizeRewards = true;

        /// <summary>Home runs needed in one game to clear each level: Greenpath
        /// (of 20 pitches), Godhome (of 20) and the Path of Pain (of 40). Kept
        /// between 1 and the level's pitches; 0 uses the default.</summary>
        public int Level1HomeRunsToClear = 8;
        public int Level2HomeRunsToClear = 12;
        public int Level3HomeRunsToClear = 32;

        /// <summary>
        /// Where the bat leans in Dirtmouth, in the area's own coordinates. Set
        /// by Bat Placement in the mod's menu. Left empty, the bat leans
        /// against the right side of the well.
        /// </summary>
        public float? BatX;
        public float? BatY;

        /// <summary>Which way the bat leans: degrees, positive leans its top to
        /// the left. Set it toward the nearest wall.</summary>
        public float BatLean = 12f;

        /// <summary>While on, pressing Up anywhere in Dirtmouth moves the bat to
        /// the Knight's feet (and doesn't start a game). For setting up.</summary>
        public bool BatPlacement;

        /// <summary>Write extra detail to ModLog.txt (and, with it, the list of
        /// sounds in FrontyardBaseball.Sounds.txt).</summary>
        public bool DetailedLogging;

        /// <summary>Fireworks over the outfield for home runs (with the sky
        /// darkening toward night while they're on).</summary>
        public bool Fireworks = true;

        /// <summary>A streak behind the ball on hits headed out of the park.</summary>
        public bool BallTrail = true;

        /// <summary>Hornet pitches from the mound (once her art has been found;
        /// see PitcherPreloads).</summary>
        public bool HornetPitches = true;

        /// <summary>
        /// Where Hornet's two animation sets are found, to preload them at
        /// start-up: animation set name to "Area/object/path". Filled in by the
        /// mod the first time each set turns up on an object in an area (her
        /// Greenpath encounter, her fight); takes effect at the next start.
        /// </summary>
        public Dictionary<string, string> PitcherPreloads = new Dictionary<string, string>();

        /// <summary>The derby's sounds, all borrowed from the game.</summary>
        public DerbySoundSettings Sounds = new DerbySoundSettings();

        /// <summary>Loudness of the derby's sounds, on top of the game's sound
        /// volume: 1 is as the game plays them.</summary>
        public float SoundVolume = 1f;

        /// <summary>How often Hornet says something as she throws, from 0
        /// (never) to 1 (every pitch). Her line when a game starts always
        /// plays.</summary>
        public float PitcherVoiceChance = 0.6f;

        /// <summary>Loudness of the soundtrack (Sounds.Music: the menus and level
        /// 1), on top of the game's music volume: 1 is as the game plays it.</summary>
        public float MusicVolume = 0.4f;

        /// <summary>Loudness of level 2's soundtrack (Sounds.Music2).</summary>
        public float Music2Volume = 0.55f;

        /// <summary>Loudness of level 3's soundtrack (each of Sounds.Music3Layers).</summary>
        public float Music3Volume = 0.8f;

        /// <summary>
        /// Extra objects to preload at start-up for their sounds, as
        /// "Area/object/path" (e.g. an enemy whose sound a derby event uses).
        /// Filled in by the mod: the first time a configured sound turns up in
        /// an area other than Dirtmouth, what uses it is added here. Takes
        /// effect at the next start. The default sounds' preloads are built in
        /// and not listed.
        /// </summary>
        public List<string> SoundPreloads = new List<string>();

        /// <summary>
        /// Sounds already looked for in play with nothing found that can be
        /// preloaded for them, so the (slow) look isn't repeated every session:
        /// "name (Area)" for an area looked through (other areas still get a
        /// look), or "name" for a sound that needs no preload. Filled in by the
        /// mod. Take an entry out to have it looked for again.
        /// </summary>
        public List<string> SoundsWithoutPreload = new List<string>();

        /// <summary>
        /// Sounds nothing visibly uses where they turned up, with objects named
        /// for their owner to try preloading at the next start. If the sound
        /// comes with them, they move to SoundPreloads; if not, the sound moves
        /// to SoundsWithoutPreload. Filled in by the mod.
        /// </summary>
        public Dictionary<string, List<string>> SoundPreloadGuesses = new Dictionary<string, List<string>>();

        /// <summary>Which changes to the saved settings have been made
        /// (the mod's own bookkeeping).</summary>
        public int SettingsVersion = 0;
    }

    /// <summary>
    /// Which of the game's sounds play for each derby event. Each is one or
    /// more names, comma separated (one is picked at random each time): a
    /// clip name from FrontyardBaseball.Sounds.txt, hero:field for one of the
    /// Knight's sounds, or menu:field for a menu sound. Blank plays nothing.
    /// </summary>
    public class DerbySoundSettings
    {
        /// <summary>The bat swings (whether or not it connects): the nail's swings.</summary>
        public string Swing = "sword_2, sword_3, sword_4";

        /// <summary>The bat meets the ball: a wooden tonk. The Colosseum's caged
        /// Zote (Trial of the Warrior, last wave) is always preloaded for it.</summary>
        public string Hit = "Zote_Tonk";

        /// <summary>The bat meets the ball for a home run (known at contact).
        /// Blank plays Hit.</summary>
        public string BigHit = "Zote_Tonk_big";

        /// <summary>The pitch gets past the batter into the catcher's glove: a
        /// Squit hitting a wall. Not loaded in Dirtmouth, so the Squit in
        /// Greenpath (Fungus1_02) is always preloaded for it. Blank plays Out.</summary>
        public string Caught = "mosquito_wall_hit";

        /// <summary>The ball reaches the outfield fence too low to clear it: a
        /// chain being cut, for the chain link's rattle (played quietly, by
        /// FenceVolume, so its thud doesn't land too hard). The Nightmare
        /// Lantern (Cliffs_06) is always preloaded for it. Blank plays Out.</summary>
        public string Fence = "chain_cut";

        /// <summary>How loud Fence plays, as a share of SoundVolume.</summary>
        public float FenceVolume = 0.35f;

        /// <summary>The ball clears the wall.</summary>
        public string HomeRun = "";

        /// <summary>A pitch ends in the field (landed, or a weak hit), or any way
        /// without its own sound set: Geo hitting the ground. Comes with the
        /// Greenpath Squit, which is always preloaded.</summary>
        public string Out = "geo_hit_ground_2";

        /// <summary>A firework rocket bursts: a Fungoon's final pop. Not loaded
        /// in Dirtmouth, so the Fungoon in the Fungal Wastes (Fungus2_33) is
        /// always preloaded for it.</summary>
        public string FireworkBurst = "fungus_balloon_death_final_pop";

        /// <summary>A firework rocket leaves the ground.</summary>
        public string FireworkLaunch = "";

        /// <summary>The pitcher throws: Hornet's needle spinning. Comes with her
        /// preloads.</summary>
        public string Pitch = "hornet_needle_thow_spin";

        /// <summary>Hornet, as she throws (some pitches, by PitcherVoiceChance;
        /// not the first of a game, which follows her opening line). Only
        /// while she's on the mound.</summary>
        public string PitcherVoice =
            "Hornet_Fight_Yell_03, Hornet_Fight_Yell_04, Hornet_Fight_Yell_05, Hornet_Fight_Yell_06, " +
            "Hornet_Fight_Yell_07, Hornet_Fight_Yell_08, Hornet_Fight_Yell_09, Hornet_Fight_Laugh_01, " +
            "Hornet_Fight_Laugh_02, Hornet_Fight_Flourish_02, Hornet_Fight_Stun_01, Hornet_Fight_Stun_03";

        /// <summary>Hornet, when a game starts. Only while she's on the mound.</summary>
        public string GameStart =
            "Hornet_Dialogue_Generic_02, Hornet_Dialogue_Generic_03";

        /// <summary>The soundtrack: on the menus and in level 1 (Greenpath), in
        /// place of the area's music (MusicVolume sets how loud).</summary>
        public string Music = "S45 HORNET-110";

        /// <summary>The soundtrack in level 2, Godhome (Music2Volume). Blank
        /// keeps Music playing.</summary>
        public string Music2 = "GG8 Hornet-155";

        /// <summary>
        /// The soundtrack in level 3, the Path of Pain (Music3Volume): layers
        /// of the Path of Pain's strings that loop together, all named ones at
        /// once (not one at random). Each fades in when the game's home runs
        /// reach its number in Music3LayerHomeRuns, as the music builds up
        /// along the real path. Blank keeps level 2's playing.
        /// </summary>
        public string Music3Layers =
            "S59-55 Final Stage 1, S59-55 Final Stage 2, S59-55 Final Stage 3, S59-55 Final Stage 4, S59-55 Final Stage 5";

        /// <summary>Home runs at which each of Music3Layers comes in, in the same
        /// order (0 = from the start): all five stages, one at a time.</summary>
        public string Music3LayerHomeRuns = "0, 6, 12, 20, 30";

        /// <summary>The 20th pitch is done without clearing the level.</summary>
        public string GameOver = "";

        /// <summary>The game just finished cleared its level (plays instead of GameOver).</summary>
        public string LevelCleared = "";

        /// <summary>The old name of LevelCleared, from when there was a high
        /// score; moved across once and left blank.</summary>
        public string NewHighScore = "";

        /// <summary>A locked level block is chosen.</summary>
        public string LevelLocked = "menu:cancel";

        /// <summary>The selected menu block changes.</summary>
        public string MenuMove = "menu:select";

        /// <summary>A menu block is chosen.</summary>
        public string MenuChoose = "menu:submit";

        /// <summary>Back out of How To Play.</summary>
        public string MenuBack = "menu:cancel";

        /// <summary>Every setting above, for looking them all up.</summary>
        public IEnumerable<string> All()
        {
            yield return Swing; yield return Hit; yield return BigHit; yield return Caught; yield return Fence;
            yield return HomeRun; yield return Out; yield return FireworkBurst; yield return FireworkLaunch;
            yield return Pitch; yield return PitcherVoice; yield return GameStart;
            yield return Music; yield return Music2; yield return Music3Layers;
            yield return GameOver; yield return LevelCleared; yield return LevelLocked;
            yield return MenuMove; yield return MenuChoose; yield return MenuBack;
        }
    }
}
