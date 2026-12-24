# COTI - Clip-On Thermal Imager

A clip-on thermal imager for **SPT 5.0** (4.0.x), **SPT 4.1** (3.7.x) and **SPT 4.0** (2.1.0, expected to be the last
release of that line). 4.0.0 is a new line for SPT 5.0 only; see [Moving to SPT 5.0](#moving-to-spt-50-400) before you
copy anything over. It clamps to the objective of a night vision device and
injects a thermal overlay **into the tube's circle**, so heat signatures stand out while the night
vision image shows through everywhere else - the way a real fused clip-on works, rather than
replacing your view with a thermal one.

Modelled on the Safran DSI AN/PAS-29B.

---

## What it does

- **Fused, not switched.** The thermal image is added inside the night vision circle only. Anything
  cooler than the heat threshold contributes exactly nothing, so the tube image stays readable.
- **Heat from what is actually happening, read against the air.** Each thing's heat comes from its
  state in the raid: people read at their body temperature, burning fires read hot, and a barrel or
  suppressor heats only from firing. What draws is how much hotter than the air it is, so people
  stand out most on a cold night and less on a hot day, and cultists, only a little above the air,
  are faint everywhere. Corpses keep the heat they had at death, as on the game's own T-7. Unlit
  lamps, unlit fire barrels, grenades, blood, tritium sights and glossy surfaces stay dark.
- **Glass blocks heat, and reflects it.** A window hides anything warm behind it. With `Glass` on
  `Reflections`, the default, the pane also mirrors the people in front of it, you included: faint
  face-on, strong at a shallow angle. A magnified scope's own front and eyepiece glass do the same,
  so your eyepiece seen from outside shows your head and shoulders. Red dots and holographic sights
  are never glass.

  ![A window at night: Reflections beside Plain](media/330-window-reflection.jpg)

  ![A scope eyepiece reflecting the shooter, Reflections against Plain](media/330-scope-eyepiece.jpg)

- **Lamps.** A lit searchlight reads hot at its lens and warm around its head; a lit flashlight
  reads faintly warm from its lens back. Every other lamp stays cold, and so do lasers and infrared
  illuminators. The searchlights that heat are listed in `lamps.json` beside the DLL.
- **Two modes.** Outline draws the edges of hot things; Full fills them in. `Alt+N` switches between
  them, and the display names the new mode with the calibration click.
- **Around a scope, never in it.** The goggle sensor sits on your helmet and cannot see through a scope, so when you
  aim one the goggle view keeps its heat all around it, cut off exactly where the scope itself covers it, and the
  outer tubes of a quad keep theirs. Inside the scope it is the scope's own picture, or a TSR's thermal image (below).
  A variable scope turned down to 1x is still a scope: no goggle heat shows inside it at any zoom.
  Red dots and other open sights keep the goggle heat through their window. Behind a thermal sight such as the
  REAP-IR or the RS-32, the imager stands down and the sight's own picture is left alone.
- **Its own power.** `Ctrl+N` toggles the imager independently of the goggles, like the real device's
  own button. It never touches a TR-1 or TSR, which have their own key. The night vision stays on when the thermal goes off. Powering up shows the device's
  own `Initializing...`, then the thermal arrives with the core's calibration click; powering down
  shows `Power Off...`. Switch the sequence off in F12 for an instant toggle.
- **Mounts to the game's own goggles** - PVS-14, N-15, GPNVG-18, PNV-10T, PNV-57E and, on SPT 5.0, PVS-31A - each with its
  own tuned position. Goggles from other mods are covered by addon files (see `ADDONS.md`). A device
  whose mod is not installed is skipped silently.
- **Other players see it on you.** It renders on your head in third person and is hidden from your
  own first-person view, using the game's own mechanism for worn gear.
- **Found where night vision is found.** It spawns in the same containers and loose-loot positions
  as the goggles it clips to, at a fraction of their rate, and is sold by Peacekeeper. Bots don't
  carry it by default; `loot.onBots` lets them.

## A COTI on every tube

Every tube of a goggle takes its own COTI, in any combination from one to four: four on a GPNVG-18
or Argus Chimera, two on an N-15, PNV-57E, DTNVS, PVS-31A, PVS-31 or AN/PVS-5A, one on a PVS-14 or
PNV-10T. Each tube's circle lights only when that tube carries a COTI, and overlapping circles do
not double the heat. `Ctrl+N` and `Alt+N` drive them all together.

![Four COTIs on a GPNVG-18, first person](media/330-multitube-view.jpg)

The slots are named by position and listed left to right:

| Goggle | Slots |
|---|---|
| Quad (GPNVG-18, Argus Chimera) | ECOTI OL, ECOTI L, ECOTI R, ECOTI OR |
| Dual, and the AN/PVS-5A | ECOTI L, ECOTI R |
| Mono (PVS-14, PNV-10T) | ECOTI |

![The four slots in the inspect window](media/330-slot-labels.jpg)

ECOTI R is the slot a single COTI always used, so one already fitted stays where it is, and a single
COTI dropped onto a goggle still lands there. More COTIs fill the centre pair first, then the outer
tubes. Each circle is centred in BorkelRNVG's tube hole, measured from his masks at their default
size, so there is nothing to tune.

On a C11 True North goggle whose pods fold separately (True North 4.0.20 or later), flipping one pod
up switches off that pod's COTIs while the other stays lit.

**Before going back to an older COTI**, or to an older single-tube addon file, take the extra COTIs
off. COTIs in ECOTI L, OR or OL are lost after one saved raid, with no error.

## Moving and resizing the circles (3.7.0 and 4.0.0)

Each tube's circle can be moved and resized on its own, per goggle. Open **SIC -> ECOTI -> Mount editor**, pick the goggle
and look at the game-sized screen in the corner of the view.

1. Click a circle in the screen to select it, then drag it. The text inside it follows. The tube model in the 3D view does
   not move.
2. Drag the handle on the selected circle's rim to resize it. Or type values in the inspector's **Circle** section:
   **Right** and **Up** in screen heights (0.1 is a tenth of the screen's height), and **Size**, a multiplier (1 is the
   default). Blank means the default.
3. **Reset to default** puts the circle back. A circle moves at most half a screen height each way and is sized from 0.5
   to 1.5 times the default.
4. Press **Save**. A raid already running takes the change; otherwise it applies in the next raid.

A goggle you never touch looks exactly as before. The move is the same distance on 16:9, 16:10 and 21:9. A goggle with
one circle keeps its mask. An older COTI ignores the change and draws the circles at the default places, and a goggle
saved from an older mount editor loses it.

## TR-1 thermal sight riser (SPT 4.1 and 5.0)

A second device, for the rifle rather than the goggles: the TR-1, a riser that goes on the top rail under a red dot or
holographic sight and draws the heat inside that sight's own window. No goggles needed. It comes in black and tan.

- **Under your own sight.** Most red dots and holographic sights fit on it, the game's and other mods', and so do
  mounts that carry a micro dot. Magnified scopes do not. It is a rifle and carbine part, and it cannot share a gun
  with a flip-up rear sight, since it reaches back over where those sit. A server owner can take any sight that does
  not sit right off it on the ECOTI **Thermal Riser Compatibility** page.
- **Its own power.** `Shift+N` switches the riser on the weapon in hand, and it is the only key that does: `Ctrl+N`
  is the goggle COTI's alone. Both can be on together; the goggle view stays full and the riser draws its own heat
  in the window. The sight shows `Initializing...`, then the mode, and `Power Off...` on the way down, at one letter
  height for the glass. A green LED on the back glows while the riser is on, and other players see it too. `T` and
  `Ctrl+T` leave it alone, so it never switches with your flashlight. Rebind it in F12 (Controls, Riser Power
  Toggle). Shift is also Sprint, so a press while running forward starts a sprint as well.
- **With Better Tactical Devices Handling.** `T` still leaves the riser alone, and so does BTDH's own tactical key.
  BTDH's wheel lists the riser and the TSR rings, and a click on their tile runs the same power sequence as `Shift+N`. The
  goggle-mounted COTI is not in the wheel and keeps `Ctrl+N`. Needs BTDH 2.0.0 on SPT 5.0 or 1.3.1 on
  SPT 4.1; the game's log shows
  `BTDH compatibility enabled` at start-up when COTI has found it.
- **The same image.** Heat draws white-hot in the window, in Outline or Full. `Alt+N` switches the one mode both
  devices share; the new mode's name shows in the riser's sight while you aim through it, otherwise in the goggle
  view.
- **Through a magnifier.** With a magnifier behind the dot, such as the HHS-1's G33, the heat shows magnified as well,
  and so do the riser's messages, flat on the magnified lens at the same letter height.
- **Where to get one.** Peacekeeper sells both colours at loyalty level 3 for $1,500, three of each, the same limit
  as the COTI. It also turns up rarely wherever night vision spawns, and now and then on a bot's rifle, including
  bots dressed by Acid's Progressive Bot System.
- **Bots** that carry one never use it as a flashlight; they use their real light, or none.

## TSR thermal scope rings (SPT 4.1 and 5.0)

A one-piece scope ring mount with the thermal unit built into a housing on its side, for magnified scopes. It feeds
its thermal image into the scope it holds, magnified with it. One model per ring size, each in black and tan:

| Model | Rings | Holds |
|---|---|---|
| TSR-1 | 30 mm | 30 mm scopes |
| TSR-2 | 34 mm | 34 mm scopes |
| TSR-3 | 35 mm | 35 mm scopes |

- **Fits like the mount it is.** A TSR goes wherever a one-piece scope mount of its size goes and takes the same
  scopes, other mods' riflescopes of its size included. Its top rails take red dots, and a red dot there draws the
  TSR's heat too. A TR-1 cannot go on a TSR. A server owner can take any scope that does not sit right in it on the
  ECOTI **Thermal Scope Ring Compatibility** page.
- **Footprint.** TSR-1 and TSR-2 inherit a one-row footprint modifier from the ring mount they are built on, so a gun
  carrying one is a row taller in the grid; TSR-3 has none. A server owner can drop it on the ECOTI page (**Thermal scope
  rings**) or in `config/config.json` (`riser.rings.dropExtraSize`, off by default); restart the server and relaunch the
  client after changing it.
- **The same controls.** `Shift+N` powers it, `Alt+N` switches the mode, and it shows the same boot and mode messages
  in the scope, with a green LED on the back that other players see. While it is off, the scope shows the plain
  picture; the goggle COTI never draws inside it.
- **Works with PiP-Disabler** (3.4.2 and later). With PiP-Disabler the scope's picture is the zoomed screen, and the TSR
  draws its heat across the lens, aligned at every zoom. Since 3.4.3 the rifle, your hands and the TSR stay whole around
  a scope on a TSR or the TR-1 instead of PiP-Disabler's cut, and the heat fades with PiP-Disabler's vignette.
- **Where to get one.** Peacekeeper sells all six at loyalty level 3 for $1,750, three of each. They also turn up
  wherever night vision spawns, as often together as the TR-1, and now and then on a bot's rifle.

## Moving to SPT 5.0 (4.0.0)

4.0.0 is built for SPT 5.0 only, and 3.7.x for 4.1 only; stay on 3.7.x if you run 4.1. A 5.0 install takes the new archive,
not a copy of the 3.x files.

- **Carries over:** the mod id, the item ids, the device files (the same format on both lines, including each tube's
  circle) and the meaning of every `config/config.json` setting.
- **Does not:** the 3.x client plugin and server files, and the 4.1 bundles.
- **New in 4.0.3:** the PVS-31A of SPT 5.0 fits without an addon.
- **New in 4.0.2:** the TR-1 riser and the TSR rings can be switched from the wheel of Better Tactical Devices Handling 2.0.0.
- **Fixed in 4.0.1:** a red dot on the TR-1 riser shows the heat and the riser's messages again. Updating no longer resets your settings: the
  server creates `config/` when it is missing and leaves your files alone. The device files in `nvghostcompat/` are still replaced, so keep a
  copy if you changed a circle or a position in the mount editor.
- **Added in 4.0.0:** per-tube circle position and size in the mount editor, `riser.rings.dropExtraSize` (TSR-1 and TSR-2
  stop adding a row to the gun's grid; off by default, restart the server after changing it), and heat that shows through
  foliage.
- **Also in 4.0.0:** on a Fika headless host COTI's client half does nothing, so it costs the host no frame time.
- **Checked on 5.0** (test installs, 2026-12-10 to 2026-12-17): the goggle power sequence and thermal image; the TR-1 riser
  with a red dot; a TSR ring on a red dot and on a magnified scope (heat inside the lens at 1x and at 6x, the reticle drawn
  over it); the mount editor (drag, resize, typed values, reset, save, reload, and a push into a running raid with no
  restart); the ring footprint setting (grid size with it on and off); heat through foliage (a bush and a pine on Customs,
  a pine forest on Shoreline); open ground, a building and a window with no holes or missing patches; and two clients in
  one Fika raid hosted by the headless (each saw the other's heat, and the green LED on the other's ring, lit and dark
  with its owner's power).
- **Not checked:** an SPT 5.0 server older than the build this was written against (`0208cf7`); heat through foliage
  with bots moving through a forest; the headless host's COTI stand-down on its own.
- **Known limits on 5.0:** the riser's sight window does not draw the Power Off and Initializing messages (the game's
  font calls do not exist in this build); lamps and fires whose materials carry their own property block (fire barrel
  coals, some lamps) take heat from the renderer-wide values only. The dead body outline report (Forge issue 11) is open.

## Requirements

- **SPT 5.0, 4.1 or 4.0.** 5.0 takes the 4.x line, 4.1 the 3.x line, 4.0 the 2.x line; 2.1.0 is expected to be the last
  for 4.0.
- **Borkel's Realistic NVGs - recommended, not required.** Nothing here depends on it. It is
  recommended because it gives night vision the masked, feathered tube the overlay is designed to sit
  inside; on vanilla night vision the effect still works but sits in a plainer picture. The circles
  assume Borkel's default mask size: changing his Mask size multiplier moves his holes but not COTI's
  circles.

## Installing

Server half → `SPT_Runtime/user/mods/LennoxP90-COTI/` (5.0 and 4.1) or `SPT/user/mods/LennoxP90-COTI/` (4.0)
Client half → `BepInEx/plugins/LennoxP90-COTI/` (same path on every version)

Open the archive with 7-Zip and drag all of its contents into your SPT folder. Both halves are needed on every version: the server registers the item, its slot on each night
vision device, and the trader offer; the client does the rendering.

## Building

One tree builds each SPT generation; choose it with `-p:SptTarget` (`4.1` default, `5.0`). Full commands are in
`docs/BUILDING.md`. In short:

```
dotnet build Coti.Client.Bep5 -c Release                              # 4.1 client
dotnet build Coti.Server -c Release                                   # 4.1 server
dotnet build Coti.Server.Web -c Release                               # 4.1 web pages
dotnet build Coti.Client.Bep6 -c Release                              # 5.0 client
dotnet build Coti.Server -c Release -p:SptTarget=5.0                  # Core from NuGet, no game install needed
dotnet build Coti.Server.Web -c Release -p:SptTarget=5.0
```

The client builds against a live game install (`-p:SptRoot=<folder holding EscapeFromTarkov.exe>`; for 5.0 it must
have been launched once so BepInEx has generated its interop assemblies). Each target stages into
`dist\<Configuration>\spt-4.1\` or `spt-5.0\`, laid out so the contents drop straight into the matching SPT folder.
`bundles\` (4.1) and `bundles-u6\` (5.0) hold the prebuilt Unity artifacts; the Unity project that produces them is not
part of this repository, since the model it embeds is licensed rather than free.

## Settings

Image and control settings are on the **F12** page. What the item costs and how often it turns up
are server-side, in `SPT_Runtime/user/mods/LennoxP90-COTI/config/config.json` - a server restart applies them.

| Setting | |
|---|---|
| `trader.loyaltyLevel` / `priceUsd` / `buyLimit` | Peacekeeper's offer. Defaults to LL4, $2000, three per profile. |
| `loot.enabled` | Turn off to make the trader the only source. |
| `loot.weightFraction` | Spawn weight relative to the night vision already at each spot. `0.25` makes it a quarter as likely as the goggles themselves. |
| `loot.onBots` | Off by default, so bots never carry a COTI. With Acid's Progressive Bot System, on means every bot that spawns with night vision at night has one on every tube. |
| `riser.trader.loyaltyLevel` / `priceUsd` / `buyLimit` | Peacekeeper's TR-1 offer, the same values for both colours, and the level and limit of every TSR. Defaults to LL3, $1500, three. SPT 4.1 and 5.0. |
| `riser.trader.ringPriceUsd` | Peacekeeper's price for each TSR. Default $1750. |
| `riser.loot.enabled` | Turn off to make the trader the only source of TR-1s and TSRs. |
| `riser.loot.weightFraction` | The TR-1's spawn weight relative to the night vision at each spot, shared between the two colours; the six TSRs together take the same again. `0.3` makes each a little more common than the COTI (`0.25`). |
| `riser.loot.onBots` / `botChance` | On by default, with `0.05`: of the TR-1s and TSRs a bot would be given, one in twenty stays on the gun; a TSR that goes leaves its plain mount and scope. Off takes them all off bots. With Acid's Progressive Bot System they are in its bot pools too. |
| `flea.playerSellable` | Off by default, so the only flea listing is Peacekeeper's own, at `priceUsd`. On also lets SPT list simulated player offers and lets players sell their own. SPT prices those listings itself, not from `priceUsd`: expect roughly two to three times Peacekeeper's price. |

The F12 page:

| Section | Setting | |
|---|---|---|
| **Image** | Enabled | Master switch. Safe to toggle any time, including mid-raid. |
| | Heat Threshold | How hot something must be before it shows. Raise it if the overlay washes the picture out; lower it to pick up cooler things. |
| | Overlay Intensity | Brightness of the heat that does show. Lower it if bodies read as solid white blobs rather than shapes. |
| | Full Mode Fill (%) | How bright Full mode fills a hot shape inside its outline. Default 45; 100 is a solid shape; Outline mode ignores it. An install still holding the old default of 55 moves to 45 once. |
| | Glass | Default `Reflections`. Glass blocks heat either way. `Plain` draws the pane blank; `Reflections` also mirrors the bodies in front of it, you included. Measured free, so pick by taste. |
| | Scope Glass Reflections | On by default. A magnified scope's front and eyepiece glass reflect like a window while Glass is on Reflections; off, scope glass stays plain. Measured free. |
| | Glass Reflection Brightness | Default 0.5, from 0 to 1. How bright glass reflections draw while Glass is on Reflections. The same reflections show and outline at any value; lower only dims them. At 0.5 none draws brighter than half a real body; 1 is the old look. Not measured on its own; a preference. |
| | Heat Brightness | Default 1, from 0.25 to 2. Dims or brightens how heat draws without changing what is detected. |
| | Render Flashlight Heat | On by default. A lit flashlight's head shows faintly warm, from its lens back; lasers and infrared illuminators stay cold. Off, every flashlight reads cold. Not measured on its own; a preference. |
| | Render Searchlight Heat | On by default. A lit searchlight shows hot at its lens and warm around it; every other lamp stays cold. Off, searchlights read cold too. Measured free: with 1000 lit searchlights in view, turning it off moved the median frame from 3.51 ms to 3.50 ms. |
| | Hide Dead Bodies | Off by default. Dead bodies read cold, at the air's temperature, in the goggle COTI, the TR-1 and the TSRs alike; they still block heat behind them. Takes up to half a second to apply. Not measured on its own: it adds no work per frame. |
| | Sensor Refresh (Hz) | The thermal image updates at this rate and holds in between, as a real low-refresh core does. Default 60; 0 updates every frame and costs the most. Measured on 3.2.0 at 1x: 0.25 ms a frame at 0, against nothing measurable at 60. The saving shrinks at lower frame rates. **Potential FPS improvement:** keep it at 60 or lower. |
| **Colour** | COTI / Thermal Riser / Thermal Scope Ring Colour | The heat colour of each device, set separately. `Default` keeps the usual look (the goggle follows the tube's colour, the TR-1 and TSRs are white-hot). `Custom` uses the Custom Colour below and replaces the tube's own colour where heat shows. `RainbowWave` puts a full rainbow on every body, head to toe, sweeping down it; `RainbowStatic` holds it still. Measured free. |
| | ... Custom Colour | The colour used while that device is on Custom: a swatch, sliders and a hex box. Alpha is ignored; Heat Brightness and Overlay Intensity set how strongly it draws. |
| | ... Rainbow Speed | How fast RainbowWave moves, in colour cycles per second. Default 0.25. |
| **Controls** | Power Toggle | The goggle COTI's power, never a TR-1's or TSR's. Click and press the combination you want. Default `Ctrl+N`. Keep a modifier - EFT does not demand an exact match on its own binds, so a bare `N` would toggle the goggles too. |
| | Riser Power Toggle | The power of the TR-1 or TSR on the gun in hand, and the only key for them. Default `Shift+N`, unbound in Tarkov's own defaults; Shift is Sprint, so a press while running forward also sprints. With one on the gun in hand, `Shift+N` no longer toggles the goggles. |
| | Mode Toggle | Switches Outline and Full for both devices. Default `Alt+N`. The name shows in the riser's sight while you aim through it, otherwise in the goggle view. |
| | Thermal Mode | The mode the device powers up in. Mode Toggle changes it. |
| **Power Sequence** | Enabled | On by default. Off makes `Ctrl+N` and `Shift+N` switch the thermal instantly, with no messages and no click. |
| | Initializing / Warm-up Gap / Power Off Seconds | How long each stage lasts. Defaults 1.2, 0.3 and 1.5 - a little quicker than the real device. |
| | Click Volume | The calibration click, on top of the game's own volume. 0 mutes it. |
| **Debug** | Verbose Logging | Off for normal play. Writes detailed diagnostics to the BepInEx log if you are reporting a problem. |

Deliberately not exposed: the per-device mask geometry and the mount poses. Those are not preferences, they are measured values - exposing them mostly
offers a way to break the effect.

## Performance

The imager renders the scene a second time, off-screen, and composites the result inside the tube.
That pass runs only while the device is powered on and clipped to a host, and it is built to cost as
little as possible:

- **A heat-only shader.** The thermal camera draws each surface once, in a single unlit pass that
  writes its heat or black, instead of a full lit render plus the game's thermal post-processing.
- **Rendered at the sensor's rate.** The image updates at `Sensor Refresh` (60 Hz) and holds in
  between; at a high frame rate most frames render nothing.
- **Only the circles.** The camera renders just the part of the view inside the tubes' circles.
- **One magnified camera.** Only one device draws a magnified view at a time. With the goggle COTI on, the 1x camera
  keeps drawing behind a magnified scope, since the goggle view keeps its heat around the scope; with only a riser,
  it rests.
- **Culled like your eyes.** The thermal skips what the main view would cull at the same distance.
- **No world scans mid-raid.** Things register as they appear, and the one-off setup runs during the
  deploy countdown.

Measured on SPT 4.1, same install and scene, an empty test range at about 330 fps, median of three
runs. Cost is COTI's own, over the same view with it off:

| With the imager on | 3.1.0 | 3.3.0 |
|---|---|---|
| Frame time at 1x | 0.46 to 0.53 ms | 0.02 to 0.06 ms |
| Frame time through a magnified scope, goggle heat drawn in it (gone in 3.4.0) | 0.60 to 0.67 ms | 0.13 ms |
| Frame time through a scope, goggle heat around it only (the only case since 3.4.0) | 0.32 ms | 0.05 ms |
| GPU time | 0.22 to 0.51 ms | nothing measurable |

That range is the imager's lightest case, with no terrain and few bodies; a full map costs more. On
Streets the 1x thermal scene still costs about 2.6 to 2.8 ms of GPU time at the view tested.

Other measurements:

- **Hitches.** On Streets with bots, frames over 50 ms in the two minutes after the first
  flip-down went from about 30 to none. The stall on the first flip-down and the hitches every 10
  and 30 seconds are gone.
- **Reflections.** With ten bodies mirrored in a pane filling the view, the frame took 4.62 ms on
  Reflections against 4.61 ms on Plain. Scope glass cost the thermal camera 0.03 ms, the same as a
  holographic sight.
- **More COTIs.** Four against one on Customs added about 0.2 ms a frame and 0.27 ms of GPU, inside
  the run-to-run spread of a single COTI.

## Credits

**3D model by [3DMA - 3D Military Assets](https://www.3dmilitaryassets.com/)**, used under their
Extended Licence.

The display text is set in **Nunito** by The Nunito Project Authors, under the SIL Open Font
Licence 1.1 (`fonts/OFL.txt`).

Thanks to Eukyre for pointing out that worn gear wants a dress script - that turned out to be
exactly how the device is hidden from the wearer's own view.

## Licence

The mod's own code is free to use. The 3D model is **not** - it is licensed from 3DMA and is
redistributed only in compiled form inside the asset bundle, as their licence permits. Do not
extract, redistribute, or reuse the model, its mesh or its textures.
