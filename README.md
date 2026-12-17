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
- **Channels**: rename by clicking the name, **M** mutes, **S** solos, **•••** duplicates or deletes.
  **+ Channel** adds one. **Bars** and **Beats** set the song length and time signature.
- **Piano roll** (bottom): click to add a note (you hear it), drag right to make it longer, click a note
  to delete it. Click the note names on the left to hear a pitch without adding anything.
  Drawing into an empty bar creates a new pattern automatically.
  **Grid** sets the snap, including triplets.
- **Side panel**: the selected channel's volume and pan, and its instrument, in tabs:
  - **Sound**: chip (classic waveforms, or draw your own) or FM (4 operators); level; unison.
  - **Pitch**: detune, glide, vibrato, pitch sweep (kick drums, lasers).
  - **Env**: the volume envelope. **Filter**: low/high/band-pass with resonance and its own envelope.
  - **FX**: distortion, bitcrush, chorus, delay (synced to the tempo), reverb.
  - **Presets…** loads one of 21 built-in instruments or your own, and saves the current one.
  Double-click any slider to reset it.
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

How undo works: every edit is done first, then recorded in `UndoHistory` (Core) with two small
functions, one to undo it and one to redo it. Edits that share a merge key in a row (a note plus
the drag that lengthens it, or a burst of tempo clicks) collapse into one undo step. Undo actions always
refer to model objects (a `Channel`, a `Pattern`, a bar number), never to view models, which get rebuilt.

## Themes

A theme is a ResourceDictionary of `BB.*` brushes in `src/BadBox.App/Themes/`. The UI only uses those
brushes, through `DynamicResource`, so switching themes restyles everything live. To add a theme,
copy an existing file, change the colours, and register it in `ThemeManager.All`.

## Handy commands

```sh
dotnet test                                                    # run the tests
dotnet run --project tools/BadBox.Screenshots -- screenshots   # PNG of the UI for each theme
```
