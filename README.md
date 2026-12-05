# Stand Resolute

A Vintage Story 1.22.x mod. Resolute Storms are the opposite of temporal storms: the sky turns
gold, rifts cannot open, and winged **Valkoyev** descend to hunt drifters.

![preview](preview.png)

## Resolute Storms

- Come every 20 to 40 in-game days and last 3 to 4 in-game hours (never during a temporal storm).
- Warm golden sky and drifting light motes while active.
- No new rifts can open anywhere.
- Drifters killed during the storm keep only 15% of their temporal gear drops.
- Valkoyev drop in around each player (up to 4 nearby), and leave upward when the storm ends.
- Admin command: `/resolutestorm start [days]` (default: a random 3 to 4 hours), `/resolutestorm stop`, `/resolutestorm next`.

## Valkoyev

- A seraph 20% taller than a player, with white-and-gold wings, full meteoric iron plate
  (meteoric steel if the Meteoric Steel mod provides it), a meteoric spear and a Temporal Gear Amulet.
- Switches between walking and hovering. Hovers above its prey while fighting.
- Never attacks players unless attacked first.
- Hunts drifters, bowtorns and shivers on sight: spear up close, a golden sonic blast at range.
- Bears and wolves flee from them.
- Drops: always 1 temporal gear; often Enlightened Glass; sometimes white cloth; sometimes a
  Glowing Brick (if Stability Spikes is installed); rarely a piece of its armor, spear or amulet.
- Spawn item in the AlmostMods creative tab (golden feather).

## Enlightened Glass and rift bottles

- **Enlightened Glass**: placeable yellowish glass block that gives off yellow light (level 5).
- **Enlightened Bottle** (grid): 1 Enlightened Glass.
- Use an empty bottle within 5 blocks of a rift to seal it inside (**Bottled Rift**).
- Use a Bottled Rift on a block to release the rift there. Released rifts stay until you bottle them again.

All numbers can be changed in `VintagestoryData/ModConfig/standresolute.json`.

## Building

Requires the .NET 10 SDK and Vintage Story 1.22 installed. Run `./build.ps1`; the zip lands in `dist/`.
Set `VINTAGE_STORY` if the game is not at `%APPDATA%\Vintagestory`.
`tools/` holds the Python scripts that generated the shapes, textures and entity file.

## License and credits

Idea and design by Gecko (CanadianHarp85). Built in whole or in part by Claude (Anthropic) and/or ChatGPT (OpenAI).
Anyone may make new versions for newer Vintage Story releases without asking, as long as they credit
Gecko for the idea and publicly state the mod was built by Claude and/or ChatGPT. See [LICENSE](LICENSE).
