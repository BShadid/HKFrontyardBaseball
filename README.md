# Frontyard Baseball

![A home run: Hornet pitches, the bat connects, the camera follows the ball over the fence, and it bursts into a firework](media/home-run.gif)

A home run derby in Dirtmouth. A bat leans against the well; stand
next to it and press **Up** (the "Play Ball!" prompt shows when you're close
enough) to step up to the plate.

![The Knight walks up to the bat by the well, presses Up, and steps into the derby](media/entering.gif)

It's a port of [frontyard-baseball](https://github.com/baronbird/frontyard-baseball),
a three.js and Cannon.js game made for CSE40166 Computer Graphics in Fall 2017,
rebuilt in Unity inside Hollow Knight. The rules, the field, the pitches and
the swing are the original's.

## How to play

- **Aim:** move the mouse, or use the movement keys or stick, to put the red
  marker where the ball will cross the plate.
- **Swing:** click, or press Attack. Meet the ball early to pull it left,
  late to push it right, and just under its middle to lift it.
- **Score:** 20 pitches per game; anything over the outfield fence high enough
  is a home run. Hit one on the last pitch and it's sudden death: Hornet keeps
  pitching until you don't, so there's always a way to win while a pitch is
  left.
- **Levels:** after Start Game, pick a level. Hit enough home runs in one game
  to clear it, and the next opens:
  - **Greenpath:** 8 home runs in 20 pitches. Hornet's theme.
  - **Godhome:** 12 in 20, against faster pitches. Her Godhome theme, louder.
  - **The Path of Pain:** 32 in 40, against the fastest pitches, with an
    unpredictable wait before each one, under a dark sky with no fireworks
    until you clear it. Its music builds as your home runs mount, as it does
    along the real path.

  <img src="media/levels-new-save.png" alt="The level blocks in a new save: Greenpath open, Godhome and the Path of Pain locked" width="49%"> <img src="media/levels-cleared.png" alt="The level blocks with all three levels cleared" width="49%">

  <img src="media/path-of-pain.gif" alt="Hornet on the mound turns dark and glows red as the Path of Pain begins, then winds up and pitches" width="400">
- **Rewards:** clearing each level earns a relic, once per save: a Wanderer's
  Journal, a King's Idol and an Arcane Egg. With Randomizer 4 installed,
  each clear is an item check instead (in seeds made with Randomizer Checks
  on), and the three relics join the item pool.
- **Menu:** click a block, or pick one with Up/Down and press Jump or Attack.
  Right-click or the menu Back button goes back from the levels.
- **Leave:** press Pause at any time to put the bat down and go back to
  Dirtmouth.

The Knight can't be hurt while playing.

## Settings

Options > Mods > Frontyard Baseball:

- **Bat Placement:** while on, pressing Up anywhere in Dirtmouth moves the bat
  to the Knight's feet. Turn it off again to play.
- **Randomizer Checks:** with Randomizer 4, make each level's clear an item
  check in new seeds. On by default.
- **Unlock All Levels:** every level open, for testing; the save's cleared levels
  are kept as they are.
- **Detailed Logging:** extra detail in `ModLog.txt`, for reporting problems,
  and a list of the game's sounds you can give the derby (see DEVELOPING.md).

Each level's target can be changed in the settings file
(`Level1HomeRunsToClear` and so on), as can the fireworks (`Fireworks`), the
ball's trail (`BallTrail`) and whether Hornet pitches (`HornetPitches`).

Each save file keeps its own progress: every save starts at Greenpath, and
earns each level's reward once. The settings and the bat's spot are saved in
`FrontyardMod.GlobalSettings.json`. See [DEVELOPING.md](DEVELOPING.md)
for every setting.

## Credits

Frontyard Baseball by Sam Berning and Ben Shadid. Hollow Knight port by TCM.
The textures are the original game's: the menu blocks, the field, the bat's
wood grain, the ball's seams and the chain-link fence (which the original
never got to use).

## License

MIT; see [LICENSE](LICENSE). Hollow Knight's sounds, music and Hornet's art
aren't included: the mod borrows them from your copy of the game while it runs.
