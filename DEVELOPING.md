# Developing Frontyard Baseball

## Building

You need Hollow Knight 1.5 with the Modding API installed through Lumafly
(**before** building: the project compiles against the Modding API's
`Assembly-CSharp.dll`) and the .NET SDK.

1. Open `FrontyardBaseball.csproj` and set `GameDir` to your Hollow Knight
   install folder.
2. Run `dotnet build -c Release` in this folder.

The build copies `FrontyardBaseball.dll` into
`hollow_knight_Data/Managed/Mods/FrontyardBaseball/`. The textures in
`Resources/` (PNG or JPG) are built into the DLL, so it's the only file to ship.
`ball.png` and `bat_wood.jpg` are the original's textures: the ball's seams
wrap around it like the original's sphere, but with blank margins added (12%
of the width each side, and top and bottom so the seams reach 62 degrees
north and south) so they don't bunch up at the poles or meet themselves at
the edges. As built, one curve faces the plate and the other the outfield.
The wood (mirrored side by side so it meets itself around the bat) runs along
the bat's length. Both get mipmaps, since they're seen small.

## Source files

| File | What's in it |
|---|---|
| `FrontyardMod.cs` | Start-up, the menu, placing the bat in Dirtmouth, and handing the Knight to the derby and back (control, invincibility, the pause button). |
| `FrontyardSettings.cs` | The settings, and which levels are cleared. |
| `DirtmouthBat.cs` | The bat sprite (drawn in code from the 3D bat's outline), its Play Ball prompt and its reach. |
| `DerbyRules.cs` | The game itself, ported line by line from `frontyard-baseball.js`: menu, pitches, swing, hit, scoring. No Unity types, so it reads like the original. |
| `DerbyRunner.cs` | One visit: fades, mouse/keyboard/controller input, stepping the rules 60 times a second, stepping aside for the game's pause menu. |
| `DerbyScene.cs` | The 3D field, fence, bat, ball, menu blocks, camera, and the on-screen text. |
| `DerbyMeshes.cs` | Building the meshes, and `ShadedMesh`, which lights and hides faces on the CPU. |
| `DerbyFireworks.cs` | The home run fireworks: rockets and bursts on Unity's particle system. |
| `DerbyPitcher.cs` | Hornet on the mound: finding and keeping her art, and her head-on pitch. |
| `ComicFont.cs`, `ComicText.cs` | The on-screen lettering (see Lettering): the character sheet, laying out lines, and the canvas text that draws them. |
| `DerbySounds.cs` | The derby's sounds, all borrowed from the game: finding them by name, keeping them once found, and the sounds file. |

## How the port maps to the original

- **Coordinates:** the original's, with z flipped (Unity's z points the other
  way). The plate is near z = -21.5, the pitcher at z = 10, the outfield wall
  at z = 64-72, the camera at z = -24 facing the outfield. The bat's Euler
  angles carry over as `Quaternion.Euler(0, -rotY, rotZ)`.
- **Timing:** the original advanced the swing per animation frame and the
  physics by 1/60 s per frame. Both now advance per fixed 1/60 s step, so the
  swing plays at the original's 60 fps speed at any frame rate. The hit window
  is 15 steps (a quarter second) in the middle of the swing.
- **Levels:** the original had one game and a high score; the port has three
  levels instead (`DerbyRules.Levels`), each a game cleared by enough home
  runs, which opens the next: Greenpath (8 of 20 pitches), Godhome (12 of 20,
  pitches 1.2 times as fast), the Path of Pain (32 of 40, 1.45 times as fast,
  and 1-2 s more wait before each pitch after the first, at random: Hornet
  savouring it). On every level, a home run on the last pitch earns another
  pitch, and so on until one isn't (sudden death, `InSuddenDeath`; the top
  right says "Sudden Death!" meanwhile), so while a pitch is left the target
  can still be reached. A faster pitch is the
  same pitch thrown harder: across and toward the plate scale up, and the lift
  is solved (two trial flights, as the flight is linear in it) so it crosses
  the aiming square at the same spot. Simulated over 2000 pitches each, the
  crossing points match exactly; time to the plate is about 1.44 s, 1.20 s and
  0.99 s. After Start Game, three smaller blocks drop and stack, level 1 at
  the bottom; their faces (`levelN_open/cleared/locked.png`, drawn to match
  the menu blocks) show which are open and how many pitches each has; the
  targets come from the settings (`LevelNHomeRunsToClear`), so they're shown as
  text instead: top right while a level block is selected, and in How To Play. `Tools/level_blocks.py Resources` redraws them
  (Python with Pillow; it measures the border from the Start Game texture),
  lettered in WBXKomiX Medium by WolfBainX, the font of the original blocks.
  The font isn't in the project: put `wbxkomix-medium.ttf` in `Tools` or pass
  its path. It's a 1999 "symbol" font, with its letters moved up to U+F020
  onward; the script shifts the text to match.
- **Path of Pain mood:** the sky stays dim (0.6 toward night) for the whole
  game; home runs launch no fireworks there, and a clear launches the
  World Series show (280 rockets over 33 s; see Home run show), as dark.
- **The drawn bat lines up with the hits:** hits come from a fixed zone just
  under the aim marker (as in the original), open for most of the swing. The
  original drew the bat's knob 0.05 below the marker, so its barrel passed
  about 0.2 under that zone; the knob is now 0.13 above, so mid-swing the
  barrel goes through the zone's centre (checked frame by frame). The bat's
  lowest tip is now at that moment too, instead of one step after it, so it
  no longer dips low just after contact. Gameplay is unchanged.
  `Tools/swing_check.py` and `Tools/swing_screen.py` check both.
- **Path of Pain Hornet:** over 1.5 s from the first pitch she darkens to a
  blood-dark silhouette (her colour times 0.42, 0.24, 0.30) with a soft red
  glow behind her (additive, 6.5 by 7.5, drawn just before her) beating like
  a slow heart, and goes back to herself as the game ends. Not scaled up: the
  ball has to leave from her hand.
- **Rewards (`Rewards.cs`):** each level's clear earns a relic once per save
  (Wanderer's Journal, King's Idol, Arcane Egg), tracked in the save
  (`FrontyardSaveData`) and given when the bat goes down, with a note over it.
  With Randomizer 4 and ItemChanger installed (`RandoRewards.cs`, only touched
  when both are loaded), and `RandomizeRewards` on, new seeds get three item
  checks, `Frontyard_Baseball-Greenpath`, `-Godhome`, `-Path_of_Pain`, in Town
  with logic `Town[left1] | Town[bot1]`, and the three relics are added to the
  item pool. A save with the checks gives whatever the Randomizer put there
  (through ItemChanger, with its own pop-up) instead of the relic. Unlocks are
  per save too, so every save (and every seed) starts at Greenpath.
- **The pitch:** leaves from Hornet's hand (0.3 up, where the original
  threw from 3), with extra lift so it crosses the plate at the same height
  and time as the original's: (3 - 0.3) / time-to-plate added to its upward
  speed. Simulated over 6000 swings, home runs came out as often (261 against
  253).
- **Physics:** Cannon.js is replaced by what the game used of it: gravity
  (-10), Cannon's default contact (no bounce, friction 0.3) and body damping,
  the bat's hit zone (a cylinder pointing at the pitcher under the aim marker,
  which doesn't turn with the swing), and the menu blocks dropping into a stack.
  The hit sets the ball's velocity from where it met the zone, exactly as the
  original's collide handler did, every step they overlap.
- **Home run:** a pitch ends when the ball passes z = 64, slows below 20 along
  the field, drops below -0.3 behind the plate, or (hit) reaches the grass.
  The original ended a hit ball once it dropped below -0.3, 1.1 above the
  grass: every hit that stayed in the park vanished in mid-air, most within a
  frame or two of the tonk (a low contact is already below it). Now it flies
  until it lands, so the landing sound goes with a landing; about 1 hit in 20
  that used to vanish now carries on to the fence instead.
- **After the pitch:** a ball that ends on the grass or at the fence stays on
  show (`BallShown`) until the next pitch (2 s at most), bouncing: it keeps
  0.45 of its fall each bounce and 0.8 of its speed along the grass, rolls to
  a stop with the grass's friction, and rebounds off the drawn fence (0.3 of
  its speed into it, 0.6 along it) below its top, 6. During play it still
  passes through the fence, and the fence hit is still called at z 64; the
  fence's sound now waits for the ball to reach the drawn fence, and each
  bounce on the grass plays the landing sound, quieter as they die down
  (full at 12 coming down). For show only: the pitch was already called.
  `Tools/settle_check.py` plays a few through. Past 64
  and above 5.5 is a home run; past 64 lower is a fence hit; behind the plate
  is a catch. The original walls never had physics, so neither do these.
- **Calling it at contact:** once the bat lets go, only gravity and the grass
  act on the ball, so the rules play its flight forward right then (with the
  same step function) and know whether it's a home run (`BallHeadedOut`). The
  big crack and the ball trail go by this. Simulated over about 900 hits, the
  call matched the outcome every time.
- **Walls:** the original's were 12 tall around the field's height, half
  underground and hidden by the depth buffer. Without one, only the part above
  the grass is built, or it would be drawn over the outfield. They're now the
  chain-link fence the original meant to have (its `fence.png`, cut to a
  repeating tile of 8 by 4 diamonds, about 6 units across per repeat), with a
  charcoal top rail and posts every 8 units. It follows the original walls'
  lines but stops at the corners: the side walls crossed the centre one 4.6
  short of its ends and ran on behind it, hidden while they were solid. The frame is drawn just before
  the wire, so the wire crosses in front of it, and the grass and sky beyond
  show through.
- **Ball spin:** the ball turns with backspin while it moves (about the line
  square to its path, level with the ground), 3 turns a second: slow enough
  to see. Each pitch starts with the seam's curve toward the plate.
- **Menu blocks:** the original's plain boxes with the texture on every face
  are now slabs cut to the texture's rounded corners (8 pixels), with the
  sides in the border's navy. Plain boxes showed into themselves through the
  see-through corners, and the top of How To Play (visible in the 0.01 gap
  under Start, which the original also had) carried a squashed copy of the
  picture.
- **Differences:** keyboard/controller aiming and menu selection, the high
  score shown (the original placed it off-screen) and saved between sessions,
  Pause to leave, sudden death after the last pitch, and the How To Play text
  mentions those. A pause before
  each pitch (1 s, or 2 s after a home run; the original pitched again at
  once). And the additions: a dusk sky, sounds, fireworks, the ball trail and
  the home run camera.

## Dusk, fireworks and the trail

- **Sky:** the original's plain blue is now a dusk gradient on a backdrop
  behind the outfield (`DerbyScene` SkyHeights/DuskSky), warm just above the
  wall and blue overhead, a hazy distant green below the horizon; the field
  and walls are a touch dimmer to match. Plain grass (the field texture's
  average colour) runs from the field out to the horizon, where the original
  showed sky under the side walls. The camera's far plane is 200 (the
  original's 100) to reach the sky.
- **Home run camera:** on a hit headed out, the camera turns (never moves) to
  follow the ball, holds 0.8 s where it left the park (to see it go off),
  then eases back. The
  aiming square, the aim marker, the credits and the bat all stay where they
  stand in the stadium, so the view turns away from them; only the score text
  is fixed to the screen.
- **Home run show:** each home run ball flies on past where the home run is
  called (z 64) to the drawn fence and bursts as it crosses it, one firework
  burst right there with no rocket (`DerbyFireworks.BurstAt`), the sky dimming
  for 2.5 s. Clearing a level launches 14 rockets over 3.2 s. Clearing the
  Path of Pain is the World Series (`PathOfPainShow`): 280 rockets over 33 s,
  an opening volley, waves, a build, a breath, then a finale of 110 in 5.5 s,
  under a night sky for 38 s. Home runs there have no burst. While a show is on, the sky and field darken part of the way
  toward night (from the derby's usual dusk, already 25% of the way, to 44%),
  and lift back after. Rockets climb trailing a streak and burst into
  140-180 sparks in their colour, which slow, fall a little and fade.
- **Ball trail:** a white-to-gold streak behind a ball headed out of the park,
  from the moment of contact. When the ball goes (bursting at the fence), the
  streak draws in over 0.25 s, its old end first, toward where the ball went.
- **Glow:** sparks and the trail use an additive particle shader if the game
  has one (looked up by name: "Legacy Shaders/Particles/Additive" and
  similar), else the sprite shader. With DetailedLogging, the log says which.
- **Draw order:** sky, fireworks, the grass around the field, the field, then
  the walls, so rockets rise from behind the wall.

## Rendering without 3D shaders

Hollow Knight is a 2D game, so the only shader the mod can count on being in
the build is the sprite shader, `Sprites/Default`, which neither lights
nor depth-tests. `ShadedMesh` makes up for both:

- Each vertex is lit on the CPU by the original's lights (ambient 0.4, a warm
  point light of strength 2 behind and above the camera) into the vertex
  colours. Moving pieces (bat, ball, menu blocks) are relit every frame.
- Triangles facing away from the camera are dropped every frame. Most shapes
  are convex, so the remaining faces never overlap; the bat's knob flares
  out, so the bat's faces are also sorted far to near each frame.
- Between objects, the pieces around the plate are drawn in a fixed order
  (`DerbyScene`'s queues): field; the fence's rail and posts; the chain link,
  credits, Hornet, menu blocks and the ball beyond the aiming square (sorted
  by distance, so the ball goes behind Hornet or the menu blocks when it's
  further away; it used to have a queue of its own and showed over them);
  the home run trail; the aiming square; the bat; the ball once it's past the square; the aim marker; the How To Play
  panel. Sorting these by distance made the bat flicker in and out of the
  aiming square's shade as it moved.

Moving things are shown blended between the last two physics steps (by how
far the frame is into the next step), so the swing and the ball move smoothly
at any refresh rate instead of jumping in 1/60 s steps.

The derby is built at (-4000, -4000) with its own camera (depth 100) drawn over
the game's, and an overlay canvas for the text and the fade.

## Settings file

`FrontyardMod.GlobalSettings.json` in the game's save folder. Edit with
the game closed; delete to reset. How far each save has got (`LevelsCleared`)
and its rewards are kept with the save file instead (`FrontyardSaveData`).

| Setting | Default | What it does |
|---|---|---|
| Level1HomeRunsToClear | 8 | Home runs to clear Greenpath (of 20 pitches). Kept between 1 and the pitches; 0 uses the default. |
| Level2HomeRunsToClear | 12 | Home runs to clear Godhome (of 20). |
| Level3HomeRunsToClear | 32 | Home runs to clear the Path of Pain (of 40). |
| RandomizeRewards | true | With Randomizer 4: the level clears are item checks in new seeds. Also in the mod's menu. |
| UnlockAllLevels | false | Every level open, for testing. Also in the mod's menu. Clears only count toward a save's progress in order. |
| BatX, BatY | empty | The bat's spot in Dirtmouth (where its barrel touches the ground). Set by Bat Placement. Empty: against the right side of the well, at (187.11, 7.02), dropped onto the ground below. |
| BatLean | 12 | Degrees the bat leans; positive leans its top left. Point it at the wall it's leaning on. |
| BatPlacement | false | Up anywhere in Dirtmouth moves the bat to the Knight's feet. |
| DetailedLogging | false | Extra log lines (below), and the sounds file (see Sounds). |
| Fireworks | true | Fireworks (and the darker sky) for home runs. |
| BallTrail | true | The streak behind a ball headed out of the park. |
| SoundVolume | 1 | Loudness of the derby's sounds on top of the game's sound volume. |
| MusicVolume | 0.4 | Loudness of the menus' and level 1's soundtrack on top of the game's music volume. |
| Music2Volume | 0.55 | Loudness of level 2's soundtrack. |
| Music3Volume | 0.8 | Loudness of level 3's soundtrack. |
| PitcherVoiceChance | 0.6 | How often Hornet says something as she throws, 0 (never) to 1 (every pitch). |
| Sounds | (below) | Which of the game's sounds play for each derby event. |
| HornetPitches | true | Hornet on the mound, once her art has been found. |
| PitcherPreloads | empty | Where Hornet's two animation sets were found (set name to `Area/object/path`), preloaded at start-up. Filled in by the mod. |
| SoundsWithoutPreload | empty | Sounds already looked for in play with nothing preloadable found: `name (Area)` for one area (it's looked for elsewhere), or `name` for one that needs no preload. Filled in by the mod. |
| SoundPreloadGuesses | empty | Sounds nothing visibly used, with objects named for their owner to try preloading at the next start (see Preloading sounds). Filled in, and emptied, by the mod. |
| SettingsVersion | 0 | The mod's bookkeeping for one-off changes to older saved settings. |
| SoundPreloads | empty | Extra objects preloaded at start-up for their sounds, `Area/object/path`. Filled in by the mod (see Preloading sounds). The default sounds' preload is built in. |

## Sounds

The original game was silent (no version in its history had sound), so every
sound is borrowed from Hollow Knight. Each event in `Sounds` takes one or
more names, comma separated; one that can be found is picked at random each
time, with a slight pitch wobble (menu and end-of-game sounds play as they are).
Blank plays nothing. A list never plays the same sound twice in a row when it
has others to choose from.

| Event | Default | When |
|---|---|---|
| Swing | `sword_2`, `sword_3`, `sword_4` | A swing starts. (`sword_1` and `sword_5` aren't loaded in Dirtmouth.) |
| Hit | `Zote_Tonk` | The bat meets the ball (once per pitch). Played as the bat and ball part (a step later). Always preloaded (the Colosseum's caged Zote, below). |
| BigHit | `Zote_Tonk_big` | Instead of Hit when the ball is headed out (a home run, known at contact). Blank plays Hit. |
| Caught | `mosquito_wall_hit` | The pitch gets past the batter, into the catcher's glove: a Squit hitting a wall. Always preloaded (below). Blank plays Out. |
| Fence | `chain_cut` | The ball reaches the fence too low to clear it: a chain being cut, for the chain link's rattle. Played at FenceVolume (0.35 of SoundVolume), since the clip ends in a heavy thud. Blank plays Out (at full volume). Saved settings still on the old `hero:hardLanding` move over once. |
| HomeRun | blank | The ball clears the wall. |
| FireworkBurst | `fungus_balloon_death_final_pop` | A firework bursts, timed to the moment it's seen. A Fungoon's final pop. Always preloaded (below). |
| FireworkLaunch | blank | A firework rocket leaves the ground. |
| Out | `geo_hit_ground_2` | The ball lands in the field (or a weak hit), or another ending with no sound of its own: Geo hitting the ground. Comes with the Greenpath Squit preload. Saved settings with it blank get it once. |
| Pitch | `hornet_needle_thow_spin` | The pitcher throws: Hornet's needle spinning. Comes with her preloads. |
| PitcherVoice | Hornet's 12 fight yells, laughs and stuns (`Hornet_Fight_Yell_03` to `_09`, `Hornet_Fight_Laugh_01`, `_02`, `Hornet_Fight_Flourish_02`, `Hornet_Fight_Stun_01`, `_03`), all in her preloads | Hornet, with some throws (`PitcherVoiceChance`), not the first of a game. Only while she's on the mound; played on its own channel, without the pitch wobble. |
| GameStart | `Hornet_Dialogue_Generic_02`, `_03` (from the City of Tears fountain preload) | Hornet, when a game starts. The first pitch waits 2.5 s for it. Only while she's on the mound. |
| Music | `S45 HORNET-110` | The soundtrack on the menus and in level 1, Greenpath (see below). |
| Music2 | `GG8 Hornet-155` | Level 2's soundtrack, Godhome. Blank keeps Music. |
| Music3Layers | `S59-55 Final Stage 1` to `5` | Level 3's soundtrack, the Path of Pain's strings: layers that loop together (all of them, not one at random). Blank keeps level 2's. |
| Music3LayerHomeRuns | `0, 6, 12, 20, 30` | The home runs at which each layer comes in, in the same order. |
| GameOver | blank | The 20th pitch is done. |
| LevelCleared | blank | The game just finished cleared its level (instead of GameOver). Settings from before levels move their NewHighScore here. |
| LevelLocked | `menu:cancel` | A locked level block is chosen. |
| MenuMove | `menu:select` | The selected menu block changes. |
| MenuChoose | `menu:submit` | A menu block is chosen. |
| MenuBack | `menu:cancel` | Leaving How To Play, or going back from the levels. |

The soundtrack replaces the area's music while the derby is open: the game's
own music sources (its AudioManager's) are paused, and the track plays through
the top group of the game's music mixer (above the Main/Action channels the
area turns up and down: by the well, Main can be silent), so the game's music volume
applies, times `MusicVolume` (or the level's own). A level's track starts
when its game does, and the menus' comes back when the game ends; switching
fades one out over 0.6 s and the next in.

The Path of Pain's music in the game is the same strings in five layers of
equal length that loop together, each faded up as the player gets further
along. Level 3 does the same with all five, one at a time: Stage 1 from the
start, then Stage 2 (the viola) at 6 home runs, Stage 3 at 12, Stage 4 at 20
and Stage 5 at 30 (two short of clearing it). (It first left the viola out,
as hard to layer in gently; in play it fits.) All the layers start at the same moment (scheduled on the audio
clock) and keep playing; ones not yet earned are silent, and each comes in
over 2 s. It rises and falls with the derby's fades, and goes silent while
the derby waits (game paused, or in the background). It keeps playing while
silent rather than pausing: the game's music is streamed, and a stream can't
seek to an exact sample, so pausing and lining the layers up again left them
out of step. Never touched after they start, they stay together. The game's
music carries on where it was when you leave.

While the derby is open, every other sound in the area (Zote chattering
nearby, the wind, the Knight) is muted: every frame, any audio source that
isn't the derby's own is muted and remembered, and exactly those are unmuted
when the bat goes down (or the derby is cut short).

A name can be a clip name, `hero:field` (the clip on one of the Knight's
`HeroAudioController` sources) or `menu:field` (a `MenuAudioController` clip).
The `hero:` and `menu:` names are looked up by field name, so check the sounds
file for the names this version has.

### Auditioning sounds

With DetailedLogging on, the mod writes `FrontyardBaseball.Sounds.txt` next to
`ModLog.txt`: the `hero:` and `menu:` names (with the clip behind each), and
every clip the game has had loaded this session, with the area it was first
seen in. It's updated whenever an area with new sounds loads. Put names from it
into `Sounds` (game closed), then play.

Clips only exist while the game has them loaded, and the derby is played from
Dirtmouth. So whenever any area loads, the mod looks for every configured name
it hasn't found yet and keeps what it finds for the rest of the session: a
sound from, say, the Forgotten Crossroads works in the derby once you've been
there since starting the game. A configured name that isn't loaded is warned
about once in `ModLog.txt`.

### Preloading sounds

To have a sound from elsewhere from the start, the object that uses it is
preloaded at start-up (`SoundPreloads`, entries like `Area/object/path`). The
mod fills this in itself: the first time a configured clip turns up in an
area (`hero:` and `menu:` names don't count; nor do the Knight's own sounds,
or ones Dirtmouth itself uses, which are always there for the derby), it looks through the area for
what uses it (audio sources, script fields, PlayMaker actions and PlayMaker
variables, all by reflection, following prefabs they spawn, such as death
effects, three levels deep and crediting the object in the area that refers to
them, and into random sound tables), logs every user, and adds the first one placed in the area (not
a "(Clone)" spawned during play) to `SoundPreloads`. The settings are saved
when the game closes, and from the next start the clip is loaded from the
beginning. At start-up, every clip a preloaded object uses is kept by name.

Built in (always preloaded, not listed in the settings): `Fungus1_02/Mosquito`,
the Greenpath Squit, for `mosquito_wall_hit`; `Fungus2_33/Fungus Flyer`, a
Fungal Wastes Fungoon, for `fungus_balloon_death_final_pop`;
`Ruins1_27/Hornet Fountain Encounter` for Hornet's greetings;
`Room_Colosseum_Bronze/Colosseum Manager/Waves/Wave 29/Colosseum Cage Zote` for
the tonks; `White_Palace_18/Music Region (1)` for the Path of Pain's layers;
`Cliffs_06/Nightmare Lantern` for the fence's `chain_cut`. The last four were
learned in play and built in, so a fresh install has every default sound from
the start. (The lantern took narrowing down: `chain_cut` loads in its room with
nothing visibly using it, so six of the room's objects were tried together,
then one at a time.) They're kept in the code rather
than as the setting's default because the settings loader adds saved list
entries onto a list's defaults, which would double them up.

All the sounds that turn up in an area are looked for in one pass over it,
and the Knight's own sounds are worked out once a session. The look reads
sound sources, components' fields, state machines' actions and variables, and
animations' events (an animation can hand a clip to a script as it plays).
A state machine that has never run (on an object that isn't switched on yet)
hasn't unpacked its actions, so each state's saved action data is read as
well. (Added for `chain_cut`, which the first look found loaded in
`Cliffs_06`, the Nightmare Lantern's room, with nothing visibly using it.)

If nothing in the loaded areas visibly uses the sound, the mod guesses: an
object named for the sound's owner (its first word, e.g. anything called
"Hornet" for `Hornet_Dialogue_Generic_02`; up to three, outermost only) may
still bring it along through a reference the look can't see. Those go in
`SoundPreloadGuesses` and are preloaded at the next start. If the sound is
then loaded, they move to `SoundPreloads`; if not, those areas go in
`SoundsWithoutPreload` for it. Either way the log says so ("Guessed preload
for ...").

Giving up is per area: `SoundsWithoutPreload` holds `name (Area)` for an area
already looked through, or a bare `name` for a sound that needs no preload at
all (the Knight's own, Dirtmouth's). A sound kept from one area with no
preload found is looked for again in each new area, but only cheaply: once
kept it always looks loaded, so a full look everywhere would cost a second or
two per area. Instead, objects named for its owner there (anything with
"chain" in it, for `chain_cut`) are checked; one that visibly uses it becomes
a preload, and ones that don't are tried as guesses at the next start.

Sounds a preload brings along unseen are only in memory for a moment: the
game unloads them as unused at the next area change. So right after
preloading, every wanted sound that's loaded is kept ("Kept sounds the
preloads brought along: ..."), which holds it for the session.

A sound in `SoundsWithoutPreload` (nothing preloadable found, or only objects
spawned during play use it) is kept for the session wherever it's met, and
isn't looked for again, since the look is slow in a big area. Take a name out
to have it looked for again. (A search of everything in memory was tried
during development for the tonks and Hornet's spin, found nothing, and was
removed.)

Any area where looking after sounds takes over a quarter of a second logs how
long it took ("Looking after sounds in ... took ... ms"), as does start-up.

If a preload comes back empty (the object isn't at that path, which another
mod changing the area could cause), it's warned about and the sound loads
when you visit instead.

## Lettering

All the minigame's text is in WBXKomiX Medium, the font of the original's
menu blocks: the blocks themselves, the credits and the How To Play panel
(baked into their textures, as in the original), and the text the mod writes
as it goes (Home Runs, the level line top right, the How To Play steps, and
the Play Ball prompt and reward notes over the Dirtmouth bat).

The font's licence doesn't allow passing the file on, and Unity can't read a
font file at run time anyway, so `Tools/font_atlas.py Resources` letters
every character the font has (white, at 96 pixels an em) onto
`comic_font.png`, and writes where each one sits and how far it moves the pen
to `comic_font.txt`. `ComicFont` reads both and lays text out from them
(newlines, and breaking at spaces where a box has a width); `ComicText`
draws that on the canvas, and the Dirtmouth bat builds a mesh from it.
Quirks of the font: there are no lower-case letters (both cases are the
capitals), no `% ^ { | } ~`, which are left as spaces, and its apostrophe is a
double mark, so the sheet's `'` is its comma lifted to the capitals' height.

Sizes are the height of an em on the 1920 x 1080 canvas: 38 for the
corners, 56 and 29 for How To Play. The lettering is wide, so they're under
the 44 and 34 the game's own font had there. The Play Ball prompt is 0.26 units
an em, about the height of the game's own prompts' capitals.

The corner text is the menu blocks' navy (`#1B1464`; the original's
`#444488` blended into the sky). When the sky goes dark (from 0.3 toward
night to 0.55, so a Path of Pain game and its finale but not a home run's
show) it turns to the How To Play panel's cream, since navy would vanish
against the night sky.

## Log messages

Always: a configured sound isn't loaded (once per name); the sounds file
couldn't be written; the pause switch couldn't be found; a texture (or the lettering sheet) is missing from the DLL;
the sprite shader couldn't be found; the derby was closed by a scene load; a
level cleared for the first time; the bat was moved by Bat Placement.

With DetailedLogging: the sounds file being updated (and how many sounds it
lists); no mixer group found for the derby's sounds; where the bat was placed; every Up press in Dirtmouth,
with the Knight's position and distance from the bench.

## Hornet on the mound

Hollow Knight draws Hornet side-on almost everywhere, but a few of her frames
face the camera. Strung together, they make a head-on pitch (frame numbers
from 1):

| Moment | Frames | From |
|---|---|---|
| Set (between pitches) | Den Idle 1 | Hornet Anim (her NPC set, Beast's Den) |
| Windup, from 0.42 s before the release | Barb Throw Antic 2, 3, 4 (needle overhead) | Hornet Boss Anim |
| Release, then follow-through | Throw Recover 2, 4 (a low lunge) | Hornet Boss Anim |
| Recover, to 0.67 s after | Barb Throw Recover 3, 4, then Den Idle | both |

The frames are drawn straight from the game's sprite definitions onto a mesh
(not through its animator), so the two sets can be mixed. Each set has its own
origin; frames are lined up by her feet (the bottom of each set's standing
frame). She stands 5 units tall on the grass just behind the release point,
tinted with the dusk and the fireworks like the field. The windup fits in the
shortest pitch delay (1 s). `DerbyPitcher`'s `Throw` table holds the frames
and times.

**Her art** is preloaded at start-up from `Fungus1_02/Hornet Encounter GP1`
(her NPC set, found in play) and `GG_Hornet_1/Boss Holder/Hornet Boss 1` (her
fight set, from her Hall of Gods arena). Preloads load an area as it's built,
not as the save has it, so beating her doesn't matter. If either fails, the
mod falls back to finding her art wherever the game has it loaded, and
learning a preload from an object named Hornet (not her needle, which her
fight makes during play, or her corpse) into `PitcherPreloads`. A learned
preload that doesn't load is forgotten at the next start.

## Dumping sprites

The tool that saved Hornet's animations as images now lives in its own mod,
Sprite Dumper (a separate project), so it can be used for other mods. Its
README says how to use it.

## Checked in game

- Pause leaves the derby; the game's pause menu stays closed.
- Keyboard and mouse, and controller: aiming, the menu, swinging.
- Menu sounds (`menu:select`, `menu:submit`, `menu:cancel`).
- Alt-tabbing holds the derby still until the game is back in front.
- The Play Ball prompt stays above the bat on every visit to Dirtmouth.
- The lettering: Home Runs and the level line in the top corners (navy at
  dusk, cream through a Path of Pain game), and the Play Ball prompt and
  reward notes over the bat (centred, names kept whole when a note wraps),
  and How To Play's steps fitting their panel above "click to return".
- Sounds and preloads found in play: `mosquito_wall_hit` (Greenpath Squit),
  `fungus_balloon_death_final_pop` (Fungal Wastes Fungoon); the glow shader
  is in the game.
- In a randomizer save, the bat stands in the same spot.
- Single-player only: not made for HKMP.
- Guessed preloads: `Ruins1_27/Hornet Fountain Encounter` (City of Tears
  fountain) brings `Hornet_Dialogue_Generic_02` and `_03`, though nothing on
  it visibly uses them. `hornet_needle_thow_spin` comes with Hornet's other
  preloads the same unseen way, so it's there from the start too.
- Guessed preload `Room_Colosseum_Bronze/Colosseum Manager/Waves/Wave 29/Colosseum Cage Zote`
  brings `Zote_Tonk` and `Zote_Tonk_big`; both play in the derby.
- After the first session's one-off looks (the Knight and Dirtmouth took
  about 8 s once), later sessions show no slow areas.
- Hornet's yells as she pitches; her theme (`S45 HORNET-110`, kept with her
  Godhome preload) in place of Dirtmouth's music, through the music mixer.

- Hornet on the mound: both preloads work (`Fungus1_02/Hornet Encounter GP1`,
  `GG_Hornet_1/Boss Holder/Hornet Boss 1`); from video, her frames line up by
  her feet, her size and timing read well, and the ball leaves from her hand.

- Hornet's theme at 40% of the game's music volume (`MusicVolume` 0.4) sounds right.

## Still to check

- Sudden death: a home run on the last pitch brings another pitch (the top
  right says "Sudden Death!"), and the first pitch after that which isn't a
  home run ends the game, clearing the level if the home runs reached the
  target. How To Play's new line fits on one line.

Checked since: a Randomizer seed generates with the checks (so the logic
names are right; the OutOfLocations retries in the log are the Randomizer's
usual ones, and it finished), and clearing Greenpath gave the item placed
there (1 Geo, the Randomizer's filler); in another seed the Path of Pain
gave the Royal Waterways Map, so the checks draw from the whole item pool.
The build with the Randomizer references works. Rewards in a normal save:
each level's relic once, the note over the bat (several at once too), and
the relics count like any others. A fresh install (no settings file,
nothing learned in play) works from the first start, the Path of Pain's
World Series show included.

## Later (not this phase)

- A more interesting reward than relics: say, a baseball bat for the Knight
  to use as a weapon.
