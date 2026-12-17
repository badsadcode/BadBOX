# BadBox icon specification

What artwork BadBox needs and how to deliver it so it can go straight into the app.
Three groups: **the app icon** (most important), **interface icons** (buttons), and **waveform pictograms**.

---

## 1. App icon (must have)

The icon on the exe, the taskbar, the window title bar and in Alt+Tab. Today it's Avalonia's placeholder logo.

**Deliver**
- **Master artwork: SVG** (preferred) **or PNG 1024×1024** with a transparent background.
- **Optional:** hand-tuned small sizes as separate PNGs: **16, 24, 32 and 48 px**. Icons scaled down
  from 1024 px usually go blurry at 16 px; a version simplified by hand for the small sizes looks much
  sharper. If you skip these, I'll generate them from the master.
- I'll build the Windows `.ico` from these (16, 20, 24, 32, 40, 48, 64, 256 px). macOS `.icns` and Linux
  PNGs come from the same master later.

**Design rules**
- It has to read at **16×16 px** in the taskbar and title bar. One bold shape beats fine detail; no text
  inside the icon (the word "BADBOX" disappears at small sizes).
- Fill most of the square. Windows doesn't add a background tile, so a full-bleed square, a rounded
  square or a bold silhouette all work. Leave about 4% padding so it doesn't touch the edges.
- It must work on **light and dark** taskbars: avoid a very dark icon with no outline, or a very
  light one with no outline.
- Colours are your choice; the current accent is hot pink `#FF4FD8` on deep purple `#0E0B1A`
  (the Midnight Neon theme), if you want it to match.
- Ideas, if useful: a box with a square-wave or pulse on it, a cartridge, a little speaker or tape.
  Original artwork please, not modelled on another app's logo.

---

## 2. Interface icons (nice to have)

Most buttons are text today (Open, Save, M, S…). Icons make the top bar and toolbars more compact and
more professional-looking. Text stays as a tooltip.

**Deliver: SVG**, one file per icon, named as in the table (e.g. `play.svg`).

**Style rules (important, so they work in every theme)**
- **24×24 canvas**, artwork inside the central **20×20** (2 px padding).
- **Single colour, outline style**: stroke **1.75–2 px**, round caps and joins, no fills except small solid
  shapes (e.g. the play triangle may be solid). The app recolours them per theme, so don't bake in colour;
  plain black is fine.
- No gradients, no text, no shadows, no embedded bitmaps. Keep each one as one or a few simple paths.
- All icons should look like one family: same stroke weight, same corner rounding, same level of detail.
- Must stay recognisable at **16 px**.

### Must have (top bar and transport)
| File | Used for | Notes |
| --- | --- | --- |
| `play.svg` | Play | solid triangle is fine |
| `stop.svg` | Stop | solid rounded square |
| `undo.svg` | Undo | curved arrow left |
| `redo.svg` | Redo | mirror of undo |
| `new.svg` | New song | blank page with a plus, or a sparkle |
| `open.svg` | Open song | folder |
| `save.svg` | Save song | classic floppy or down-into-tray |
| `export.svg` | Export WAV | waveform with an arrow out |
| `help.svg` | Shortcuts list | question mark in a circle |
| `presets.svg` | Presets menu | stack of cards, or a star |

### Should have (sequence, piano roll, panels)
| File | Used for | Notes |
| --- | --- | --- |
| `add-channel.svg` | + Channel | plus, maybe with a row/track hint |
| `more.svg` | the ••• channel menu | three dots, horizontal |
| `mute.svg` | Mute | speaker with a cross |
| `solo.svg` | Solo | headphones, or speaker with a single wave |
| `loop.svg` | Loop label / loop whole song | circular arrows |
| `step-input.svg` | Step input toggle | pencil over a keyboard key, or a record dot |
| `keyboard.svg` | Keyboard (octave) section | three piano keys |
| `chevron-left.svg`, `chevron-right.svg` | Previous / next pattern | simple chevrons |
| `chevron-up.svg`, `chevron-down.svg` | Octave up / down | simple chevrons |
| `insert-bar.svg`, `delete-bar.svg` | Sequence right-click menu | a column with + / − |
| `make-unique.svg` | "Make pattern unique" | two overlapping squares, one split off |

### Instrument panel tabs (should have)
| File | Tab |
| --- | --- |
| `tab-sound.svg` | Sound (a waveform) |
| `tab-pitch.svg` | Pitch (an up/down arrow on a curve, or a tuning fork) |
| `tab-envelope.svg` | Env (the classic ADSR shape: up, down, flat, down) |
| `tab-filter.svg` | Filter (a low-pass curve with a small resonance bump) |
| `tab-fx.svg` | FX (a sparkle or a knob) |

---

## 3. Waveform pictograms (nice to have)

Small pictures in the waveform picker, next to the names. Same style rules as section 2
(24×24, single colour, 2 px stroke), drawn as **one cycle of the wave**.

`wave-square.svg`, `wave-pulse25.svg` (high for ¼ of the cycle), `wave-pulse12.svg` (high for ⅛),
`wave-triangle.svg`, `wave-saw.svg`, `wave-sine.svg`, `wave-noise.svg` (random jagged line),
`wave-metal-noise.svg` (jagged, visibly repeating), `wave-drawn.svg` (a pencil, or a freehand curve).

---

## Optional

- **Logo / wordmark** (`logo.svg`): replaces the "BADBOX" text in the top bar. About 120×28 px on screen;
  must work in single colour, or tell me which part takes the theme's accent colour (the "BAD" part is
  pink today).
- **File icon** for `.badbox` song files (Windows Explorer). Same deliverables as the app icon. Only useful
  once the installer registers the file type, so it can wait.

## Delivery checklist

1. App icon: SVG or 1024 PNG, plus optional 16/24/32/48 PNGs.
2. Interface icons: SVGs named as above. Partial sets are fine; I'll wire in whatever arrives and keep
   text for the rest.
3. One zip is perfect. If something in this spec doesn't fit your idea, change it and tell me: it's a
   starting point, not a contract.
