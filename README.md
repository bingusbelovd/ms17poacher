# MS-17 Poacher

An unmanned twin-hull carrier aircraft. The bay between its hulls takes boxes of small missiles, a 155 mm gun, or a load to set down behind the front.

![The Poacher lets go of the Spring Gun](docs/img/drop.jpg)

Rank 1. 14.5 M$, about 18 with the standard load. Flies from land bases and large carriers with ski-jump and wires. Slow, not stealthy, no match for a fighter.

## The bay

![Boxes of small missiles in the bay](docs/img/cargo_bay.jpg)

**Up to four boxes.** The front ones fire first.

| Box | Missiles | For |
|---|---|---|
| AGM-13 | 8 | tanks |
| AGM-14 | 10 | other vehicles |
| AShM-18, front only | 3 | busying a ship's defences |
| AShM-30, rear only | 1 | sinking the ship |
| IRM-S1 | 8 | aircraft close by |
| ADM-15 | 4 | decoys, 2 M$ each: draw fire before a strike |

**Or one big store:** AShM-300, AGM-99, the RG-155 Airburst Cannon, or a load to drop:

- **SG-155 Spring Gun:** a gun on a sled. Eight guided shells at vehicles 4 to 15 km; mark them with your laser.
- **Light Munitions Container:** rearms ground vehicles and landed aircraft within 100 m.
- **Light Naval Container:** rearms ships within 200 m: most of a patrol boat's load.
- **Mk. 21 DDU:** opens on land and guards it with a Gatling (1.5 km), 4 AGM-48 (4 km), 4 IRM-S1 (3.5 km).

## Dropping

**Spring Gun:** level at 60 m/s and 4 m over an open field. From 8 m it breaks.

**The other three:** low and level. Above 10 m and over deep water a parachute opens. Only the naval one floats. Transports carry them too.

All four are in the mission editor.

- A container serves units in range until empty. Hard impacts may detonate it.
- The DDU's missiles need distance, most of all ahead: 800 m to a vehicle, 1.9 km to a low helicopter. Set it down in sight of the road, the threat to its side. It stays shut on ships.

## Install

1. Install BepInEx 5 (Windows x64), start the game once.
2. Put Blueprinter 2.2.1 or newer in `BepInEx/plugins`.
3. Unpack `MS17Poacher_1.1.3.zip` into an empty `BepInEx/plugins/MS17Poacher`.

For Nuclear Option 0.35. In multiplayer all need the same version of both mods.

## Known issues

- Tried with two players on one PC only, no dedicated server.
- Late joiners may still see used loads.

## AI assistance

Model, textures, code and tests made with AI (Claude). The idea, role and decisions are mine.

## Credits and licence

See `CREDITS.md`, `LICENSE` and `LICENSE-ASSETS.md`. Unofficial, not affiliated with Shockfront Studios. No game files.
