# GK64 RGB

A small Windows desktop app for the lighting on a GK64 RGB keyboard (USB `1EA7:0907`, model 655491084).

Download the zip from [Releases](https://github.com/BrianLima/GK64-RGB/releases), unzip it and run `GK64-RGB.exe`. There is nothing to install. Windows may warn you the first time because the app is not signed.

This is an unofficial project, not connected to the keyboard's maker. It has been tested on one GK64 with firmware 1.10; other models are not supported.

![The main window running the rainbow effect](docs/rainbow.png)

| Sound bars | Game controller buttons |
|---|---|
| ![Sound bars effect](docs/sound-bars.png) | ![Setting up the frets of a guitar controller](docs/controller.png) |

| Per-key colors | Built-in effects and hotkeys |
|---|---|
| ![Keys painted one by one](docs/per-key.png) | ![List of the keyboard's own effects and Fn shortcuts](docs/hotkeys.png) |

- **Effects:** solid, breathing, color cycle, rainbow, wave, twinkle, rain, fire, ripple and reactive (respond to key presses), sound bars and sound pulse, and per-key colors you paint on the picture of the keyboard.
- **Sound effects** follow whatever the default Windows output is playing, and switch along with it. Audio is only analyzed in memory, never recorded.
- **Keyboard mic** turns on the effect the keyboard draws itself from the microphone under its space bar. The app sets its brightness and sensitivity (1 to 5); its colors are fixed. The keyboard does not pass the sound on to the PC, so no other effect can use this microphone.
- **Built-in effects and hotkeys** (keyboard icon, top right) lists the effects inside the keyboard and every `Fn` shortcut, and can start single key, aurora, ripple and keyboard mic directly.
- **Controller** lights keys while you hold buttons on a game controller, made with guitar controllers and rhythm games in mind. Each button changes the color or the brightness of the keys you choose; triggers and whammy bars do so gradually. Brightness buttons have a transition time of up to 2 seconds. When you hold several buttons that light the same keys, those keys are divided into 2 to 14 groups from left to right and the colors take turns; you can also let them change from key to key, or show only the button pressed last. Guitars, drum kits and Xbox controllers start with their colored buttons laid out across the keyboard. It works in the background, and each controller's buttons are remembered and come back when it is connected. All detected controllers are listed; the lights follow the one used last. Another effect, including the sound ones, can run behind the buttons, with its own colors, speed and brightness.
- **When nothing is playing**, sound bars and sound pulse fade into another effect after 5 seconds of silence and return as soon as there is sound. Choose which one, or *Nothing*, under the sliders.
- **Colors from** lets another effect (rainbow, wave, your painted keys and so on) color sound bars or sound pulse, while the sound sets how bright each key is.
- **Automatic sensitivity** (sound bars and sound pulse) measures the sound against its average loudness over the last 2 to 60 seconds, not counting pauses. In sound bars every column has its own average, so lows and highs move as much as the middle; without automatic sensitivity, each column follows its own loudest recent level, and low, mid and high notes have separate sensitivity sliders. Shorter times adapt faster; longer ones keep quiet passages looking quiet.
- **Rainbow** can move right, left, down or up, in vivid, pastel, sunset, ocean, aurora or candy colors.
- **Profiles:** changes save automatically to the selected profile. Each effect in a profile keeps its own brightness and speed (or sensitivity). Switch profiles in the window or from the tray icon.
- **Look:** follows the Windows light or dark theme and accent color, read when the app starts.
- **Stopping:** turn off *Live lighting*, or choose *Exit* from the tray icon, and the keyboard goes back to its own saved lighting.

The *Mode* indicator (also in the tray tooltip) shows the live effect, or which of the keyboard's own layers is active.

Live effects run only while the app does. **Save to keyboard** permanently replaces the lighting of one onboard layer (1-3) with a profile, which then works without the app; key mappings and macros are left alone. Animations are stored as a loop of frames at about 10 per second. Sound effects, ripple, reactive and controller cannot be saved. The keyboard cannot be read back, so the app keeps its own copy of what it saved for editing. Nothing else writes to the keyboard's memory. Close the GK6 Plus software while using it.
Settings are in `%AppData%\GK64-RGB\settings.json`.

## Building

`.\build.ps1` builds `bin\GK64-RGB.exe` with the C# compiler included with Windows (so the code is C# 5).

- `.\build.ps1 -Test` runs the tests.
- `.\build.ps1 -Probe` builds `bin\Probe.exe`; `Probe.exe live` checks a connected keyboard. `Probe.exe mic [seconds]` tries the microphone and other built-in effects. `Probe.exe controller [seconds]` shows what a game controller reports. `Probe.exe save <layer> <effect> [color]` permanently replaces a layer.
- `.\build.ps1 -Shot` builds `bin\Shot.exe <folder>`, which saves pictures of the window. `bin\Shot.exe docs readme` redraws the ones on this page.

GitHub Actions tests and builds every push. Pushing a version tag (`git tag v1.0.0`, then `git push origin v1.0.0`) also drafts a release with the zip, ready to publish.

Protocol details were learned from [pixeltris/GK6X](https://github.com/pixeltris/GK6X), OpenRGB's Skyloong controller, and the firmware notes in [wgwoods/gk64-python](https://github.com/wgwoods/gk64-python).

## License

GPL v3, see [LICENSE](LICENSE).
