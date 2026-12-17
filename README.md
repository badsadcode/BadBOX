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

Press **Space** or the big round button to play the demo song.

- **Sequence grid** (top): each row is a channel, each box is a bar, and the number is the pattern
  that plays there. Click a box to edit it; scroll over it to change the pattern number (0 = silence).
- **Piano roll** (bottom): click to add a note (you hear it), drag right to make it longer, click a note
  to delete it. Click the note names on the left to hear a pitch without adding anything.
  Drawing into an empty bar creates a new pattern automatically.
- **Undo / Redo**: Ctrl+Z and Ctrl+Y (or Ctrl+Shift+Z; Cmd on macOS). Covers notes, pattern numbers,
  waveforms and tempo. Undo jumps to the bar that changed so you can see what happened.
- Patterns are shared: change pattern 2 and every bar that plays pattern 2 changes too.

## Project layout

| Project | What it does | Depends on |
| --- | --- | --- |
| `src/BadBox.Core` | Song model (song → channels → patterns → notes) and the `.badbox` JSON format | nothing |
| `src/BadBox.Audio` | The synthesizer: oscillators, ADSR envelopes, sequencer, WAV export. Pure C#, no platform code | Core |
| `src/BadBox.Audio.OpenAL` | Real-time playback through OpenAL Soft (bundled for Win/Linux/macOS) | Audio |
| `src/BadBox.App` | The Avalonia UI (MVVM with CommunityToolkit.Mvvm) | all of the above |
| `tests/BadBox.Tests` | Unit tests, including checks that rendered audio has the right pitch | Core, Audio |
| `tests/BadBox.App.Tests` | UI tests: drive the real window headlessly with simulated mouse and keyboard | App |
| `tools/BadBox.Screenshots` | Renders the UI without a screen and saves PNGs, one per theme | App |

How sound gets made: `Sequencer` walks the song step by step and starts a `Voice` for each note.
Each voice is an oscillator multiplied by an envelope. The voices are summed and soft-clipped, and
an `IAudioOutput` pulls the result in blocks on its own thread. What the output actually plays is a
`LiveMixer`: the song (when playing) plus note previews, so you hear notes while editing even when
the song is stopped.

How undo works: every edit is done first, then recorded in `UndoHistory` (Core) with two small
functions, one to undo it and one to redo it. Edits that share a merge key in a row (a note plus
the drag that lengthens it, or a burst of tempo clicks) collapse into one undo step.

## Themes

A theme is a ResourceDictionary of `BB.*` brushes in `src/BadBox.App/Themes/`. The UI only uses those
brushes, through `DynamicResource`, so switching themes restyles everything live. To add a theme,
copy an existing file, change the colours, and register it in `ThemeManager.All`.

## Handy commands

```sh
dotnet test                                                    # run the tests
dotnet run --project tools/BadBox.Screenshots -- screenshots   # PNG of the UI for each theme
```
