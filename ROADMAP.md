# BadBox roadmap

Goal: a capable chiptune-plus music tool, not a toy. **Synth only**: every sound is generated, songs are
small self-contained files. (Samples are out of scope for now; the instrument design should still allow a
sampler to be added later as just another instrument type.)

Each phase is several sessions of work. Sound-design phases need a human listening: tests can prove a
filter cuts the right frequencies, not that it sounds good.

## Phase 1: Foundation ✅

- [x] Stereo signal chain: voice → channel volume/pan → master bus → limiter
- [x] Tick-based timing (96 per beat) with grid snap, including triplets
- [x] File format v2, with automatic upgrade of v1 files
- [x] Audio thread reads immutable song snapshots (safe live editing)
- [x] Add, delete and duplicate channels (up to 32); change bar count and beats per bar
- [x] Loop region (drag across bar numbers)
- [x] Mute, solo, channel volume and pan
- [x] Instrument panel: waveform, level, detune, ADSR envelope
- [x] Master volume
- [x] Everything above is undoable

## Phase 2: Sound design ✅

- [x] Filter (low/high/band pass) with resonance and its own envelope
- [x] Vibrato, glide (slides from the previous note), pitch sweep envelope
- [x] Unison (up to 4 detuned copies per note)
- [x] Hand-drawn waveforms
- [x] FM instrument type: 4 operators, 6 algorithms, feedback, per-operator decay
- [x] Better drums: pitch sweep, metallic noise, filtered noise, drum presets (kick, snare, hats, tom)
- [x] Effects per instrument: distortion, bitcrush, chorus, tempo-synced ping-pong delay, reverb
- [x] 21 built-in presets; user presets saved as `.badboxinst` files
- [x] File format v3 (v2 files load unchanged)
- [ ] Not done, deliberately: a "drum kit" instrument type (one channel, different drum per pitch). One channel
      per drum works today; revisit if songs end up with too many drum channels.

## Phase 3: Editing power ✅

- [x] Select notes (click, Shift+click, Shift+drag box); move, resize, Ctrl+drag to copy, right-drag to erase
- [x] Copy, cut, paste at a cursor, duplicate (Ctrl+D); transpose and nudge with the arrow keys
- [x] Per-note velocity with a velocity lane; new notes reuse the last velocity
- [x] Piano roll showing 1, 2, 4 or 8 bars; notes can move across bar lines; Ctrl+wheel row height
- [x] Key and scale highlighting
- [x] Play notes on the computer keyboard (two octaves, tracker layout); step input with chords
- [x] Shortcuts for everything common, listed under the "?" button
- [x] Sequence: Shift+click ranges, copy / paste / clear, insert and delete bars, make a shared pattern unique
- [x] File format v4 (velocity, key, scale)
- [ ] Not done: horizontal scrolling inside a view (the view jumps by whole bars instead), snap-to-scale

## Feedback round 1 ✅

- [x] New song (empty template or demo); New and Open are undoable instead of asking "are you sure?"
- [x] Precise sliders: Shift+drag fine, wheel and arrow steps, type exact values, bipolar fill
- [x] Tighter layout
- [x] Unsaved-changes warning on close, New and Open (Save / Don't save / Cancel); "•" in the window title
- [x] Save (Ctrl+S) re-saves to the song's file; Save as (Ctrl+Shift+S) picks a new one
- [x] Icons by Tom ("Pulse Cart" pack in `art/icon-pack`): app/exe icon, logo, interface icons, waveform
      pictograms. Drawn by our own `Icon` control in the theme's text colour.
- [ ] `.badbox` file icon is ready in `art/icon-pack/optional`; needs an installer to register the file type
- [x] A more professional-looking UI: see "Redesign" below

## Phase 4: Input and output ✅

- [x] MIDI keyboard input (Windows and macOS) and recording while playing (MIDI or computer keyboard),
      quantized to the grid, latency-compensated, one undo step per take
- [x] Metronome ("Click", accent on the first beat) and a one-bar count-in before recording (on by default)
- [x] MIDI file import and export (Export → "MIDI file"; arrow next to Open → "Import MIDI file…")
- [x] WAV export options: 16-bit (dithered), 24-bit, 32-bit float; 44.1–96 kHz; stems (one file per channel,
      equal length, skip the limiter so they sum exactly to the mix)
- [x] Autosave (every 30 s, to app data, never over your files) and crash recovery at the next start
- [x] Recent files (arrow next to Open)

## Hum to notes ✅

- [x] Microphone (record, optionally while the song plays, latency taken off) or a WAV file
- [x] YIN pitch tracking, notes split at pitch changes and syllable dips, tuning correction (up to ±50 cents),
      snap to the song's scale (default when one is set), quantize, velocity from loudness
- [x] Preview of the pitch curve and found notes; inserted as one undo step at the cursor, selected
- [ ] Not possible here: chords or whole mixes (polyphonic transcription). One melody at a time.
- [x] Count-in and metronome click while humming along with the song

## Redesign ✅

Following Tom's "Pulse Deck" mockup:

- [x] Hardware look: bevelled buttons, recessed fields, LED-coloured toggles, corner screws; JetBrains Mono
      for labels, buttons and numbers; all three themes extended with the new colours
- [x] Own title bar with File / Edit / View / ? menus, the song name and the theme picker
- [x] Deck: transport (with a loop switch), performance toggles, song display (position, BPM, beats),
      bars, export, master knob
- [x] Numbered sections; sequence with channel strips and recessed cells; piano keys in the roll
- [x] Synth panel: CHIP / FM switch, waveform screen and wave buttons, knobs everywhere it makes sense,
      envelope screens, a decorative grille
- [ ] To check on real Windows: dragging, snapping and maximising the window with the custom title bar

## Phase 5: Later

- [ ] Automation lanes (volume, filter, etc. changing over time)
- [ ] Mixer view
- [ ] The mystery feature

## Known limitations / tech debt

- The sequence grid rebuilds all its rows after structural edits. Fine up to a few thousand cells; if very
  long songs feel slow, switch to virtualized rows.
- The audio thread allocates a little when a snapshot arrives (arrays of channel states). Harmless so far;
  revisit if we ever hear glitches during heavy editing.
- Effects come in a fixed order (distortion → bitcrush → chorus → delay → reverb), one of each. A free-form
  effect rack would be more flexible; not needed yet.
- Reverb and chorus come after the pan, so a hard-panned channel's reverb spreads to both sides (normal for a
  send-style reverb, but worth knowing).
- Every note edit is recorded by snapshotting the channel's patterns before and after (`MainViewModel.EditChannel`).
  Cheap because note lists are immutable; if songs ever get huge, snapshot only the patterns touched.
- FM operators use `Math.Sin` per sample. Fine at current speeds (≥5× real time with everything switched on);
  a sine lookup table is the obvious optimisation if needed.
