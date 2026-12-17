# BadBox

A chiptune music maker in the spirit of browser tools like BeepBox: patterns, a sequence grid,
a piano roll and simple retro synthesizers. Built with C#, .NET 10 and Avalonia, so it runs on
Windows, macOS and Linux.

*A Bad Ideas Works production. Where bad ideas receive suspiciously serious engineering.*

## Run it

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```sh
dotnet run --project src/BadBox.App
```

Press **Space** or the big round button to play the demo song. Playback repeats the loop region.

- **Sequence grid** (top): each row is a channel, each box is a bar, and the number is the pattern
  that plays there. Click a box to edit it; scroll over it to change the pattern number (0 = silence).
  Drag across the bar numbers to set the loop; double-click them to loop the whole song.
  Shift+click to select a block of boxes to copy, paste or clear; right-click for insert/delete bar and
  "make pattern unique" (patterns are shared between bars until you do).
- **Channels**: rename by clicking the name, **M** mutes, **S** solos, **•••** duplicates or deletes.
  **+ Channel** adds one. **Bars** and **Beats** set the song length and time signature.
- **Piano roll** (bottom): click empty space to add a note (drag right to make it longer). Click a note to
  select it, drag to move it (across bar lines too), grab its end to resize, Ctrl+drag to copy,
  right-click to delete. Shift+click and Shift+drag select several. **Show** sets how many bars you see.
  The **velocity** lane below sets how loud each note is. **Key** and scale highlight fitting notes.
  Click the note names on the left to hear a pitch. Drawing into an empty bar creates a new pattern.
- **Computer keyboard**: Z S X D C V G B H N J M play a piano octave, Q 2 W 3 E R 5 T 6 Y 7 U the one
  above; Page Up/Down change octave. With **Step input** on, what you play is written at the cursor.
- **MIDI keyboard**: pick it in the list under the piano roll (Windows and macOS). It plays the selected
  channel, with velocity.
- **Recording**: switch on the red **record** button (Ctrl+R) and press Play: notes you play (MIDI or
  computer keyboard) are written into the selected channel, snapped to the grid (**Quantize**), corrected
  for audio latency. Each run is one undo step. **Count-in** (on by default) gives you one bar of clicks
  before recording starts; **Click** in the top bar turns on a metronome for any playback.
- **Hum to notes** (Ctrl+H, the **Hum…** button under the piano roll): hum, sing or whistle a melody into the
  microphone (or load a WAV) and get notes in the selected channel. With "play the song while I record" your
  humming lines up with the bars. It corrects your tuning and can snap to the song's scale. One melody at a
  time; the result is a draft to fix in the piano roll.
- **Shortcuts**: the **?** button lists them all (copy/paste, transpose with arrows, Ctrl+D duplicate…).
  **Grid** sets the snap, including triplets.
- **Side panel**: the selected channel's volume and pan, and its instrument, in tabs:
  - **Sound**: chip (classic waveforms, or draw your own) or FM (4 operators); level; unison.
  - **Pitch**: detune, glide, vibrato, pitch sweep (kick drums, lasers).
  - **Env**: the volume envelope. **Filter**: low/high/band-pass with resonance and its own envelope.
  - **FX**: distortion, bitcrush, chorus, delay (synced to the tempo), reverb.
  - **Presets…** loads one of 21 built-in instruments or your own, and saves the current one.
  Sliders: Shift+drag for fine control, mouse wheel or arrow keys for small steps, double-click to
  reset. Click a value to type it (`250`, `1.5s`, `2.4k`, `L 30`, `1/8 dotted`…).
- **New** (Ctrl+N) starts an empty song with a lead, bass and drums ready, or the demo. New and Open are
  undoable, and if the current song has unsaved changes they ask first (closing the window too). A "•"
  in the window title means unsaved changes. **Save** (Ctrl+S) writes to the song's file, asking where only
  the first time; **Save as** (Ctrl+Shift+S, or the arrow next to Save) picks a new file. The arrow next to
  **Open** lists recent songs.
- **Export** (Ctrl+E): the whole song or stems (one WAV per channel), as 16-bit, 24-bit or 32-bit float,
  at 44.1 to 96 kHz, or a **MIDI file** (notes only) for other music software. **Import MIDI** is in the
  menu next to Open: each part becomes a channel, repeated bars share patterns.
- **Autosave**: unsaved work is copied every 30 seconds to BadBox's own app-data folder (never over your
  files; the status bar shows "Autosaved 14:32"). If BadBox closes unexpectedly, the next start offers it
  back. Closing normally removes the copy.
- **Undo / Redo**: Ctrl+Z and Ctrl+Y (or Ctrl+Shift+Z; Cmd on macOS). Covers every edit. Undo jumps to
  what changed so you can see it.

See [ROADMAP.md](ROADMAP.md) for where this is going.
- Patterns are shared: change pattern 2 and every bar that plays pattern 2 changes too.

## Project layout

| Project | What it does | Depends on |
| --- | --- | --- |
| `src/BadBox.Core` | Song model (song → channels → patterns → notes), instruments and presets, the `.badbox` JSON format | nothing |
| `src/BadBox.Audio` | The synthesizer: oscillators, FM, filter, envelopes, effects, sequencer, WAV export. Pure C#, no platform code | Core |
| `src/BadBox.Audio.OpenAL` | Real-time playback through OpenAL Soft (bundled for Win/Linux/macOS) | Audio |
| `src/BadBox.Midi` | MIDI file import/export and MIDI keyboard input (DryWetMIDI) | Core |
| `src/BadBox.App` | The Avalonia UI (MVVM with CommunityToolkit.Mvvm) | all of the above |
| `tests/BadBox.Tests` | Unit tests, including checks that rendered audio has the right pitch | Core, Audio |
| `tests/BadBox.App.Tests` | UI tests: drive the real window headlessly with simulated mouse and keyboard | App |
| `tools/BadBox.Screenshots` | Renders the UI without a screen and saves PNGs, one per theme | App |

How sound gets made: `Sequencer` walks the song tick by tick (96 ticks per beat) and starts a `Voice`
for each note (several with unison). A voice is an oscillator (chip waveform or 4-operator FM) with
pitch modulation, then a resonant filter, then the volume envelope. Each channel's `ChannelProcessor`
sums its voices and runs the instrument's effects: distortion → bitcrush → pan → chorus → delay →
reverb → channel volume. `MasterBus` applies master volume and a limiter. An `IAudioOutput` pulls the result in blocks on its own thread. What the output actually plays
is a `LiveMixer`: the song (when playing) plus note previews, so you hear notes while editing even when
the song is stopped.

How editing and audio stay apart: the audio thread never reads the `Song` the UI is editing. After every
edit the UI builds a `SongSnapshot` (an immutable copy, cheap because note lists are already immutable)
and hands it over; the audio thread switches to it between blocks.

How the piano roll is built: `PianoRollViewModel` holds all the editing logic (selection, gestures,
clipboard) in ticks and pitches, with no pixels; the `PianoRoll`, `RollRuler` and `VelocityLane` controls
just draw it and pass mouse positions in. That's why the editing is covered by plain unit-style tests.

How undo works: every edit is done first, then recorded in `UndoHistory` (Core) with two small
functions, one to undo it and one to redo it. Note edits use one generic version of this: snapshot the
channel's patterns before and after (`EditChannel`). Edits that share a merge key in a row (a note plus
the drag that lengthens it, or a burst of tempo clicks) collapse into one undo step. Undo actions always
refer to model objects (a `Channel`, a `Pattern`, a bar number), never to view models, which get rebuilt.

## Icons

Artwork by Tom: the complete pack as delivered is in `art/icon-pack` (see its README and preview). The app
uses copies: `Assets/Icons/*.svg`, `Assets/logo.svg`, `Assets/badbox.ico` (window and exe icon). `IconLibrary`
reads the SVGs (path, circle, rect) and the `Icon` control draws them in the current text colour, so every
theme recolours them. To add an icon: drop the SVG in `Assets/Icons` and use `<controls:Icon Kind="name" />`.
`IconTests` checks every icon loads and every name the app uses exists. What to draw: `docs/ICON-SPEC.md`.

## Themes

A theme is a ResourceDictionary of `BB.*` brushes in `src/BadBox.App/Themes/`. The UI only uses those
brushes, through `DynamicResource`, so switching themes restyles everything live. To add a theme,
copy an existing file, change the colours, and register it in `ThemeManager.All`.

## Handy commands

```sh
dotnet test                                                    # run the tests
dotnet run --project tools/BadBox.Screenshots -- screenshots   # PNG of the UI for each theme
```
