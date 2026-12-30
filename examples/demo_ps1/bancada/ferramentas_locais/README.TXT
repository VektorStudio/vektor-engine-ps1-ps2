# Retro Regen PS1 Hardware Test Suite

**Version 0.1.2 (September 30, 2026) - emulator-validated bench build, now with reason codes and a Code screen**

A homebrew diagnostic program for unmodified Sony PlayStation consoles,
from the SCPH-1000 through the PSone SCPH-10x. Built for the Retro Regen
refurbishment workflow: run it on every unit before listing, photograph
the summary, move on. Same structure and branding as the GBA, NES and DS
suites: guided Quick Test, individual deep tests, burn-in, and an honest
split between what software can grade and what the operator must judge.

**Ready-to-run files (in `build/` after a build):**

| File | Use |
| --- | --- |
| `rrtest.exe` | Full build, PS-EXE with the splash artwork. CD-R (`RRTEST.EXE`) and emulators. |
| `rrlite.exe` | Lite build, about 162 KB, no splash bitmap. Compressed to 77 KB it becomes the FreePSXBoot memory card payload. |
| `cards/` (after `tools/make_cards.sh`) | Memory card images that start the suite with no CD-R: one per BIOS version, laid out for a PSxMemCard Gen2 / SD2PSX, with `HOW-TO-MEMORY-CARD.txt` and `MODELS.txt`. See `docs/FREEPSXBOOT.md`. |
| `RetroRegen-PS1-Test.cue` + `.bin` | Disc image: both builds, `VERIFY.BIN` (512 KB known data for the CD-ROM test), a CD-DA test track. |

The suite has been exercised in PCSX-Redux (OpenBIOS, software GPU) with
the disc image mounted. **It has not yet been run on a physical
PlayStation.** Work through `docs/FIRST-HARDWARE-CHECKLIST.md` before
relying on it for customer QC. Emulator results establish software
behaviour, not the health of a real drive, panel or controller.

## Running it on a stock console

**The boot jingle (v0.1.5 to v0.1.9, removed in v0.1.10; the tune remains an audio-test item).** The program plays the Retro Regen jingle (2.9 s) the moment it
starts, on three SPU voices plus the SPU noise, before the GPU is touched and timed by root
counter 2, so nothing waits on a dead GPU. Jingle but a black screen: the CPU, the BIOS, the
main RAM and the SPU run; look at the GPU, its video RAM, the video DAC, the multi-out and the
cable. Silence and black: the program never ran (the exploit card or disc, the CD drive on a
disc boot, power, the CPU). The sound leaves by the same path as the AUDIO TEST. It cannot be
cut short (2.9 s; the pads start after it, see 0.1.7). src/jingle.c; tune and tables from ../jingle/
(jingle_hz.h). Built and run in PCSX-Redux (boots through the jingle to the splash and menu);
no audio capture in that harness, so the sound itself is unproven until a console run.

Nothing is installed on or written into the console. See
`docs/FREEPSXBOOT.md` for the step-by-step.

- **Memory card exploit (every retail model):** FreePSXBoot with
  `rrlite.exe` as the payload, on a Bitfunx PSxMemCard Gen2 (sd2psXtd
  firmware) or any writable card. Boot with the lid open, open the memory
  card manager, wait.
- **CD-R through Unirom (US / EU models):** burn the `.cue`, boot Unirom
  from the exploit card, insert the disc, press R1.
- **Emulator:** open `rrtest.exe` in PCSX-Redux or DuckStation and mount
  the `.cue` for the CD-ROM tests.

## What's inside

| Screen | What it does |
| --- | --- |
| Quick Test | Guided checkout: system ID, CPU + GTE, memory (automated), then video solids, ramps, GPU scene, controller (operator-judged: X = PASS, O = FAIL, SELECT = SKIP), stick drift (automated, hands off), audio (operator-judged), then CD-ROM and memory card (automated). Ends in a PASS/FAIL/SKIP summary with runtime, model, BIOS CRC, region and a result code (`RESULT CODE: P1-XXXX-XXXX`) for the board reference app. |
| System Status | BIOS version string, kernel date, region, CRC32 (matches the FreePSXBoot table), model lookup, GPU revision, lines per frame, CPU loop clock estimate, controller types on both ports, memory card presence in both slots. |
| Memory Test | Main RAM above the program (about 1.2 MB, patterns + address decoder), 1 KB scratchpad, all 1 MB VRAM through GPU DMA, 508 KB sound RAM through SPU DMA, CPU math + code CRC, GTE matrix/vector against a software reference. Reports failing address and expected/got. |
| Video Test | Solid fills, gray/RGB ramps (smooth and 16-step), color bars with PLUGE, 8/16 px grid with safe-area box, 1/2/8/16 px checkerboards + flicker, moving block (speed 1-8), a 640x480 interlaced page, PAL/NTSC toggle. |
| GPU Stress Test | Four GTE-transformed gouraud cubes, up to 128 rotating textured RR badges, additive star field, FPS counter from the hardware clock. |
| Controller Test | Live diagram on the Retro Regen DualShock artwork (front view + top view for L1/L2/R1/R2): every held control lights, seen controls keep a soft wash, analog LED follows the pad mode, stick deflection markers. Analog + Rumble screen measures rest offset, jitter, range and settle per stick and grades them GOOD / OK / MARGINAL / REPLACE against `docs/STICK-ACCEPTANCE.md`, plus both motors. Press counters for both ports. Repeated-press drill. Follows whichever port pressed last. |
| Light Gun Test | Optional. GunCon (position in the pad response) and IRQ10 guns (Justifier) with two-shot calibration, five targets, off-screen counting. Demo mode drives the cursor with a pad. |
| Audio Test | One SPU voice: 440 Hz sine, left only, right only, auto pan, 100-6000 Hz sweep, noise generator, 24-voice chord, volume staircase; CD-DA track 2 through the drive's DAC. |
| CD-ROM Test | v0.1.19: a measured drive test. Identify time and licence-wobble counters, volume descriptor, first-attempt read errors the drive itself reports at inner/middle/outer positions at 1x and 2x with the longest inter-sector gap, sustained rates, six timed and verified seeks, sled home switch, and 6 s of CD audio with report packets (speed, dropouts, peak level). A plain-English verdict names the part the pattern points at (sled, spindle, optics, data path, audio path, disc); SELECT explains every line. The laser is never the default answer. Controller unlock (v0.1.18) kept so imports read. |
| Memory Card Test | Both slots: presence, header ("MC" + checksum), directory (save count, free blocks), optional write test on the format's reserved test frame (block 0 frame 63) with restore. Saves are never modified. |
| Burn-In Test | 5/15/30/60 minutes or continuous: CPU battery, 16 KB RAM slices, VRAM DMA round trips, animated badge, periodic chirps, optional CD reads. Live counters, persistent first-error record, hblank-based elapsed time, result code (`P2-XXXX-XXXX`) on the result page. |
| About / Help | Version + build date, session QC checklist, controls, workflow. |

## Controls

- Menus: **Up/Down** move, **X** enter, **O** back. Either port navigates.
- Verdicts: **X** PASS, **O** FAIL, **SELECT** SKIP. After a FAIL: **Up/Down**
  choose the screen that made it fail, **X** record, **O** not sure.
- Quick Test summary and burn-in result: **SELECT** opens the Code screen
  (codes + QR code), **O** returns.
- Controller test screens: hold **START+SELECT** one second to leave (all
  other buttons stay free for testing).
- Video Test: **Left/Right** family, **X** variant, **SELECT** labels,
  **Up/Down** motion speed, **Triangle** PAL/NTSC.
- Audio Test: **X** play/stop the highlighted item.
- Burn-in: **X** sound on/off, **Square** CD reads on/off.

## What is automated vs. operator-observed

**Automated:** BIOS identification and video timing, CPU/GTE battery,
every memory region, CD-ROM reads and seeks, memory card reads. These
grade themselves and are marked AUTO.

**Operator-observed:** picture quality on the attached display, the GPU
scene, controller feel, speaker/headphone output, light gun aim. The suite
drives the hardware and shows the evidence; it never claims an analog part
is good because software drove it. These are marked USER.

**Reads only from the console:** the suite writes to no memory card save,
sends nothing to the drive except reads/seeks/play, and leaves the BIOS
untouched.

## Result codes (v0.1.1) and reason codes (v0.1.2)

The Quick Test summary and the burn-in result page end with a line such as
`RESULT CODE: P1-000C-T00G`: ten characters the technician types into the
Retro Regen board reference web app, which decodes them into the console, the
report type, every automatic step and operator / peripheral step that failed
("no analog pad", "no disc" and "no card" count as not checked, never as
failures) and, for a memory failure, the failing data bit of the first failed
memory (main RAM, sound RAM, VRAM, scratchpad) together with which half of
the 32-bit word it sat in, so two 16-bit DRAM chips can be told apart. The
last character is a check character: a typing mistake is rejected instead of
decoding into a different result. Format, registry and reference decoders:
`result-code/` in the project root (`RESULT-CODE-FORMAT.md`); suite side
`src/rescode.c` with the shared `src/rescode_core.c` and the generated
`src/rescode_tables.h` (tables `P1` Quick Test, `P2` Burn-in). Reference
codes: a complete passing Quick Test `P1-000C-T00G`, a clean burn-in without
disc reads `P2-0000-00R8`. The suite also prints `RR: RESULT INPUTS ...` and
`RR: RESULT CODE ...` on the kernel TTY, which is how the emulator check
proves the shown code: `python tests/check_emu_rescode.py [--full]` runs
`tests/rescode.txt` (and the five-minute `tests/rescode_burnin5.txt`) in
PCSX-Redux and re-encodes every printed input set with the reference;
`tests/check_rescode.py` (needs gcc) proves the table layer on the build
machine. The format is a draft until this suite is released; nothing has run
on a real PlayStation yet.

**Reason code (v0.1.2, table `P3`).** A FAIL on the video solids, video ramps,
GPU scene or audio opens "WHICH SCREEN MADE IT FAIL?" with the screen that was
showing at FAIL already marked (Up/Down, X records, O = not sure); the GPU
scene asks for the layer (background gradient, star field, shaded cubes,
spinning badges). The ROM records the rest by itself: the first control the
controller diagram never saw (or no controller), which stick drifted, the
first CD-ROM stage that failed (drive init, data read, read speed, seek) and
the first memory card slot and stage. The summary then shows
`REASON CODE: P3-XXXX-XXXX` under the result code; it belongs to that result
code (its first field is the result code's check character). Reference pair
from the emulator: `P1-000D-K81S` + `P3-0040-Q3SV` (RED, RGB STEPS, SHADED
CUBES, UP never seen, RIGHT ONLY).

**Code screen (v0.1.2).** SELECT on the Quick Test summary or the burn-in
result shows both codes and a QR code (5 pixels a module, white quiet zone)
of `https://benchassist.retroregen.com/d/<both codes>`, which opens
BenchAssist's Diagnose page with them filled in. Typing the codes stays the
sure way; whether a phone reads the QR off a TV is still to be tried.
`python3 tests/check_emu_reason.py` (in `rr-ps1emu`) runs `tests/reason.txt`:
the pickers start on the screen shown at FAIL, both codes equal the reference,
and each Code screen's screenshot shows the right matrix module for module;
`tests/check_qr_screens.py` (image `rr-qrcheck`) then reads the screenshots
with a real QR reader.

## Building

The MIPS toolchain runs inside a Docker Desktop Linux container so no
unsigned Windows executables are needed (Trend Micro blocks them):

```
build.ps1
```

builds the `rr-ps1dev` image from `docker/Dockerfile` if needed
(Debian + PSn00bSDK 0.24 + CMake + Ninja + Pillow), regenerates the
assets (`tools/mkassets.py`, `tools/mkpad.py`, `tools/mkverify.py`) and
produces both executables and the disc image.

## Emulator scenarios

`tests/run_emu.py <scenario> <outdir> [exe] [cue]` drives PCSX-Redux
headless in the `rr-ps1emu` container. Since v0.1.2 that image is defined in
the project (`docker-ps1emu/`: Ubuntu 26.04 + a pinned PCSX-Redux AppImage,
extracted, + Python and Pillow) and the scripts run inside it:
`docker run --rm --cpus=2 -v <this folder>:/work -w /work rr-ps1emu python3 tests/check_emu_reason.py`.
Inside the container `run_emu.py` starts PCSX-Redux with `-interpreter` (the
pinned build's dynarec stops in Docker). The older setup (AppImage extracted
at `<USER_HOME>\ps1dev\redux-linux`, scripts on the host) still works on the
work PC. The
scenario language (`tests/*.txt`) presses buttons, waits and takes
screenshots; results land as PNGs. `tests/tour.txt` visits every screen,
`tests/quick.txt` runs a guided Quick Test, `tests/cdmc.txt` covers the
CD-ROM, memory card and burn-in screens.

## Layout

```
src/            C sources (PSn00bSDK)
tools/          asset generators
assets/         brand artwork and generated binaries
tests/          emulator scenario runner + scenarios
docs/           FreePSXBoot setup, stick acceptance criteria, first-hardware checklist, validation notes
docker/         build container
licenses/       PSn00bSDK (MPL 2.0) notice
```

## Companion disc (v0.1.12) and the CD-ROM unlock (v0.1.18)

**2026-10-08, corrected the same day.** The burned companion disc (Verbatim CD-R, 10x, verified burn)
failed TOC, volume descriptor and every seek on two PSones whose drives read retail discs normally, and
the first conclusion was "a stock console refuses burned discs by design". Half right: the controller
refuses data from an unlicensed disc only until a running program sends the documented unlock (PSX-SPX
"CDROM Secret Unlock Commands", 50h..56h; what tonyhax and Unirom do on unmodified US/EU consoles), and
the suite had never sent it. v0.1.18 sends it from the memory-card build after the drive is initialised,
reports the controller version, region, every reply, and only calls the unlock proven when a disc the
drive itself called unlicensed reads. Supported on controller firmware vC1 and later in US and European
consoles (every SCPH-101 is vC3); Japanese and Asian controllers ignore it and the screen says so. Nothing
is written to the console; the unlock is volatile controller state. See `docs/CDR-FEASIBILITY.md`,
`docs/CHANGES-v0.1.18.md` and the bench procedure `docs/CDR-UNLOCK-BENCH-TEST.md`. **Not yet proven on
hardware** (the v0.1.18 bench run is pending); until it is, the drive checks on a customer unit use a
retail disc.

The suite runs from the memory card; the companion disc was meant as a reference disc that sits in the
drive for the CD-ROM TEST. Nothing on it starts. `build/RetroRegen-PS1-Companion.bin` + `.cue`, built by
`build.sh` from `companion.xml`:

| On the disc | What the CD-ROM TEST does with it |
|---|---|
| `VERIFY.BIN` (512 KB of a known pattern) | the full verified read (any other disc only gets its volume descriptor read) |
| audio track 2 | CD audio: a tone left only, right only, both (`[]` on the CD-ROM TEST) |
| audio track 3 | the Retro Regen jingle as CD audio |
| `RRTEST.STR` (320 x 240, 15 fps, XA audio, 2x) | `/\` plays it through the MDEC and the XA path: the only checks of the MDEC decoder, the XA audio path and sustained real-time streaming in the suite |

The screen says `COMPANION DISC: FULL VERIFY, CD AUDIO` when it recognises the disc, and after the
stream `FMV <frames> FRM <dropped> DROP <decode errors> ERR END|STOPPED|STALLED`. Dropped frames with a
clean seek sweep point at a marginal laser; picture without sound at the XA / CD-audio path; a broken
picture with sound at the MDEC or its DMA. A burned disc reflects less than a pressed one, so it is the
stricter laser check: a failure on it alone reads "laser marginal", not "drive dead".

**The video.** `tools/make_fmv.sh` (run in the `rr-ps1av` image, `docker-ps1av/` in the project root:
ffmpeg + psxavenc) converts any video ffmpeg reads into `assets/fmv/RRTEST.STR` (version 2 bitstream,
37.8 kHz 4-bit stereo XA, 2336-byte sectors) and the jingle into `assets/fmv/cdda_jingle.wav`. With no
source it generates a 10 s placeholder (colour bars, a moving marker, a frame counter, the jingle). The
disc carries the 1942 Fleischer cartoon "Superman: Terror on the Midway" (public domain in the US, 8 min
21 s at 320 x 240 15 fps, Heath's choice, source under `assets/fmv/source/`; see NOTICE.md). To use
another clip: 320 x 240, 15 fps, progressive, a high-bitrate .mp4 or a PNG sequence with a WAV, then

    docker run --rm --cpus=2 -v <this folder>:/work -w /work rr-ps1av sh tools/make_fmv.sh <that file>

and rebuild. A minute of stream is about 18 MB; 20 to 30 s is plenty. `src/fmv.c` follows PSn00bSDK's
strvideo example (MPL-2.0) and stays under that licence (`licenses/psn00bsdk-modified/`).

## Release notes

- 0.1.17: v0.1.16 on two PSones: **sound RAM passes** (Quick Test 9/10, the
  only FAIL the CD-ROM with the burned companion disc in, which a stock console
  refuses: see the companion disc section). Fixes from the same session: the
  640x480 interlaced page of the VIDEO TEST now asks first and says that a TV is
  needed (the PSone LCD shows it as a washed-out white field with broken lines
  on every console); the DISC ID line no longer claims LICENSED / UNLICENSED
  (the SDK's sync fills one status byte, the decode was reading zeros); BIOS
  CRC 6A0E22A0 (SCPH-101, 4.4 A) added, so the second PSone is no longer
  "UNKNOWN BIOS".
- 0.1.16: v0.1.15 on the PSone: the probe and the diagnosis read clean for the
  first time (`SPU RD A0 E0 LASTBLK 0`, `NOISE 0 STUCK 0`), so the write fix
  holds; the remaining 1756 "errors" started at 08019Ch, past the end of the
  512 KB sound RAM (80000h). The last 8 KB chunk ran 3.75 KB beyond the chip,
  where the addresses wrap into the SPU's capture buffers, which it overwrites
  all the time. Present since v0.1.4. The last chunk now stops at the end of
  the RAM. Nothing on hardware yet.
- 0.1.15: **the sound RAM failure found.** v0.1.14's two-read screen on the PSone
  showed every bad word bad in both reads, all in the last block of each chunk,
  with the same stale value every time (`3745 ERR @030C8 55555555>20FFF011`,
  `NOISE 0 STUCK 14 STALE 0`): the last block of every WRITE was being lost,
  not misread. The suite's transfer routine switched the SPU's transfer mode to
  STOP the instant the DMA finished, while the SPU was still draining its
  16-word FIFO into the RAM; the SDK never stops the mode after a write. The
  routine now gives the busy flag time to assert and waits until it has read
  clear 256 times in a row before touching the mode. Every sound RAM failure
  since v0.1.4, on all three consoles, came from this. The two-read rule and
  the RAW count stay. Also: the memory-card build now shows the real splash
  artwork (256 x 192 in 256 colours, 48 KB; the packed payload is 104 KB of
  the 120 KB a card allows) instead of the badge-and-text stand-in it has had
  since v0.1.0. Nothing on hardware yet.
- 0.1.14: v0.1.13 failed the same way on a third PSone, so both failures are
  the test's. Sound RAM: no bus setting removes the read artefact, so the
  verdict now comes from two reads of every chunk, the second starting one
  block later and running one block longer, so every word is an interior word
  of at least one transfer; a word is bad only when both reads disagree with
  the pattern (a bad cell fails both, a transfer artefact fails one). The
  single-read count stays on the screen as RAW. CD seek sweep: the SDK ends
  every read by firing a pause it does not wait for, and a seek sent right
  after a read overlaps it; the sweep now pauses the drive for real and polls
  it idle before every seek. Nothing on hardware yet.
- 0.1.13: v0.1.11 on a second PSone gave the same two failures with the same
  numbers (sound RAM: 13 bad words of 2048 against 14 on the first console,
  the first bad word at the end of the first chunk both times; seek sweep:
  the same two seeks "E00"), which rules out the chips. Sound RAM: the last
  16-word block of every DMA read comes back before the SPU has filled it, so
  the probe gains variant E (A plus one spare block, ignored) and counts how
  many of A's bad words sit in that last block (`LASTBLK`); the test and the
  NOISE / STUCK / STALE / RETAIN diagnosis then use whichever variant read
  best, and the screen says `READ VARIANT x: VERDICT STANDS` or `UNVERIFIED`.
  Seek sweep: the first long seeks after a read "failed" with no interrupt
  and no error byte while shorter seeks after them passed, i.e. the SDK's
  blocking wait gave up; the sweep now waits for each seek itself, up to 5 s.
  Nothing on hardware yet.
- 0.1.12: the companion disc and the FMV player (above). Companion image built, the
  placeholder stream plays in PCSX-Redux (146 frames, 0 dropped, 0 decode errors,
  ends cleanly, the screen comes back). The XA audio is not captured by that
  harness, so the sound is unheard until a console; nothing on hardware yet.
- 0.1.11: from the v0.1.10 PSone run (2026-10-05: Quick Test 8/9, sound RAM
  3493 errors, probe `SPU RD A14 C9999 D142 1ST 55555555`, seek sweep 3 of 8
  "E00"). The sound RAM test now diagnoses one chunk after the probe:
  NOISE (words that differ between two reads: the read path), STUCK (wrong
  in both reads, the same way: the chip or the write), STALE (stuck words
  still holding the previous pattern: the write did not land), RETAIN
  (right at once, wrong 2 s later: weak cells), shown as `NOISE n STUCK n
  STALE n RETAIN n @addr`. The seek sweep counts a seek by reading a sector
  where it landed instead of trusting the interrupt the sync caught, and a
  failure shows the interrupt type and error byte. The per-region error
  line is shorter and no longer overruns its buffer. Nothing on hardware yet.
- 0.1.10: no boot jingle (Heath, 2026-10-05: a console whose own start-up
  makes a sound, as the PS1's chime does, has already proved the board runs,
  which is all the jingle was for). Start-up is the v0.1.4 sequence again,
  graphics, sound, pads, with the markers blue, purple, teal, grey. The tune
  stays in the AUDIO TEST ("JINGLE: L, R, BOTH") and the Quick Test's audio
  step. Everything from 0.1.6 to 0.1.9 is in. Nothing on hardware yet.
- 0.1.9: from Heath's video of v0.1.8 on the PSone (2026-10-05). The jingle
  is fine: the recording's audio peaks at the tune's own notes (660, 880,
  587, 523, 1046 Hz) for its full 2.9 s, so "random beeps" is the bare sine
  plucks and noise drums through the PSone speaker, with the start-up
  markers flashing beside it. The freeze at the audio step was a 50-character
  line written into a 40-byte buffer in the new audio step (fixed). The static
  after the memory test: the sound RAM test wrote its patterns over the
  samples at 0x1000-0x10FF and the reload did not take, so every later sound
  played the test pattern; the test now starts at 0x1100 and leaves the
  samples alone. And since the read-back has mismatched on the console twice
  without saying why, the test now probes the first chunk with all three bus
  configurations a read can use (A = 220931E1h, C = 02000000h, D =
  200931E1h), uses the first that reads the pattern back, prints the three
  mismatch counts and the first word read (`SPU RD A.. C.. D.. 1ST ..`), and
  says READ-BACK UNVERIFIED when none does. Nothing on hardware yet.
- 0.1.8: v0.1.7 played garbage instead of the jingle, flashed its markers and
  went black on the PSone (2026-10-04). The SDK source settles both: its
  `ResetGraph()` only installs the vertical-blank and GPU handlers when its own
  `ResetCallback()` call succeeds, so the early `ResetCallback()` of v0.1.7
  left every `VSync()` to time out (the black screen); and the sample upload
  by the suite's own DMA is dropped for the SDK's `SpuWrite()`, the path that
  worked in v0.1.4. Start-up is the v0.1.4 order again (graphics, sound,
  pads) with the jingle between sound and pads; the markers are blue, purple,
  teal (jingle playing), olive, grey. If the jingle still sounds harsh, the
  AUDIO TEST's "SINE 440 HZ BOTH" and "JINGLE: L, R, BOTH" items tell the
  sample's tone apart from the tune. Nothing on hardware yet.
- 0.1.7: v0.1.6 stopped on the first start-up marker (dark blue) on the PSone
  (2026-10-04): v0.1.5 had started the pad driver before the jingle so START
  could skip it, but that driver registers interrupt callbacks and runs root
  counter 2, and the SDK's interrupt dispatcher only exists once the graphics
  are reset; the jingle then took the same counter over. Now the dispatcher is
  started first, the SPU is set up with the suite's own bounded DMA, the
  jingle plays with nothing but the SPU and the counter (no skip), and the
  pads start after the graphics as in v0.1.4. Two more markers (dark teal
  while the jingle plays, dark olive while the graphics reset) say where a
  start that stops got. Nothing on hardware yet.
- 0.1.6: after the second PSone run (SCPH-101, 2026-10-04, v0.1.4: Quick Test
  8/10, SOUND RAM and CD-ROM failing). Sound RAM: the DMA read now sets the
  whole SPU bus register to the value psx-spx gives for a stable read
  (`220931E1h`) and puts the BIOS value back afterwards, instead of patching
  four bits into whatever the register held; when every mismatch is a
  halfword read as FFFF (the unstable-read signature) the Memory Test says
  `FFFF READS: BUS CFG xxxxxxxx` instead of blaming the chip. CD-ROM: the seek
  sweep stays inside the data track (it used to end on the start of the audio
  track, where a data seek fails by design), prints every seek's time or the
  drive's error byte, and the first PVD read gets a second try. Audio: the
  looped sine sample's ADPCM flags were 0x06 (no loop END bit), so on a real
  console the SPU ran off the block into the chirp data and stopped: every
  "sustained" tone, and the jingle, was a short blip on hardware ("a single
  beep"); now 0x07. The Quick Test's audio step plays the jingle left, right,
  then both until answered, with the lead voice's envelope level shown live
  (0000 throughout = the SPU is not sounding), and the AUDIO TEST menu has the
  same as an item. Nothing on hardware yet.
- 0.1.5: the boot jingle (emulator only).
- 0.1.4: fix for the sound RAM test stopping a real console (emulator-checked;
  the re-run on the PSone is pending). PSn00bSDK
  0.24's `SpuRead()` overwrote the SPU bus configuration (`BUS_SPU_CFG`),
  which emulators ignore; on the PSone the Quick Test sat on SOUND RAM. The
  test now drives the SPU transfer itself, changes only the read delay, puts
  the register back, and if the SPU or its DMA channel stops answering it
  fails at once and names the step (Memory Test screen: `NO ANSWER: READ STEP
  3 @01000`).
- 0.1.3: **first run on hardware** (PSone SCPH-101, from a PSxMemCard Gen2,
  no CD-R: `docs/FREEPSXBOOT.md`). Start-up marks on a blank screen (dark
  blue, dark purple, dark grey) say how far a start that stops got; the main
  RAM test also covers RAM below a program linked high; `tools/make_cards.sh`
  builds verified memory card images.
- 0.1.2: after a FAIL the Quick Test asks which screen made it fail (video
  solids, ramps, GPU layer, audio side) and records by itself the first
  control never seen, the drifting stick, the first failed CD-ROM stage and
  memory card slot and stage: the reason code (table P3) under the result
  code. SELECT on the summary or the burn-in result opens the Code screen with
  a QR code. No test changed. Emulator validation only.

- 0.1.1: result codes on the Quick Test summary and the burn-in result;
  memory results keep the OR of every failing data bit; the burn-in keeps a
  per-test failure record. No test changed. Emulator validation only.
- 0.1.0: first bench build. Emulator validation only. Justifier button
  bits, PAL vertical centering, GunCon scaling constants, rumble unlock and
  the CPU clock estimate are marked for hardware verification in
  `docs/FIRST-HARDWARE-CHECKLIST.md`.

Sony, PlayStation, DualShock and PSone are trademarks of Sony Interactive
Entertainment. This independent homebrew utility is not affiliated with or
endorsed by Sony.
