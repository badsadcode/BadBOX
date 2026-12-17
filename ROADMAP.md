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

## Phase 3: Editing power

- [ ] Select multiple notes; copy, paste, drag to move, transpose
- [ ] Per-note volume (velocity)
- [ ] Zoom; piano roll spanning several bars
- [ ] Scale / key highlighting
- [ ] Play notes from the computer keyboard
- [ ] Keyboard shortcuts for everything common
- [ ] Copy/paste of patterns and bars in the sequence

## Phase 4: Input and output

- [ ] MIDI keyboard input and recording
- [ ] MIDI file import and export
- [ ] WAV export options: 24-bit, sample rate, per-channel stems
- [ ] Autosave and crash recovery, recent files

## Phase 5: Later

- [ ] Automation lanes (volume, filter, etc. changing over time)
- [ ] Mixer view
- [ ] The mystery feature

## Known limitations / tech debt

- The sequence grid rebuilds all its rows after structural edits. Fine up to a few thousand cells; if very
  long songs feel slow, switch to virtualized rows.
- The audio thread allocates a little when a snapshot arrives (arrays of channel states). Harmless so far;
  revisit if we ever hear glitches during heavy editing.
- Window icon is still the Avalonia default.
- Effects come in a fixed order (distortion → bitcrush → chorus → delay → reverb), one of each. A free-form
  effect rack would be more flexible; not needed yet.
- Reverb and chorus come after the pan, so a hard-panned channel's reverb spreads to both sides (normal for a
  send-style reverb, but worth knowing).
- FM operators use `Math.Sin` per sample. Fine at current speeds (≥5× real time with everything switched on);
  a sine lookup table is the obvious optimisation if needed.
