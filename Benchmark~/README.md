# TJBake benchmark

How many animated characters TJBake draws at 60 fps, measured the way
[Turbo Makes Games' comparison](https://www.youtube.com/watch?v=1-48SI3yoD0) did, so a change to the package can be
shown faster or slower in numbers. Plan and progress: [issue #1](https://github.com/Memori-Studios/TJBake/issues/1).

The folder ends in `~`, so a project that installs TJBake never imports it.

## What it measures

- **N60:** the most units whose median frame stays under 1/60 s, vsync off. The crowd grows by half each step from
  500 until a step fails, then climbs back from the last count that held in eighths of that gap. Each step settles
  1.5 s and samples 2 s.
- Every step is a CSV row: median and 90th-percentile frame time, and main-thread, render-thread and GPU time from
  `FrameTimingManager`.
- The camera pulls back to keep the whole crowd in view, so units shrink on screen as the crowd grows, as in the video.
- The character is built in code (`Assets/Bench/Editor/BenchFigure.cs`): a 21-bone biped of about 4,000 vertices,
  one to three bones a vertex, walking a one-second loop. `-bench-verts <n>` at set-up changes its size.
- Two hosts: TJBake's Entities host, and the video's GameObject baseline (an entity per unit with a companion
  Animator GameObject, synced on the main thread). The baseline lets results here be scaled against the video's.
- Rendering is Unity's URP 3D template as it comes, on Direct3D 12 (Unity 6.3's default): Forward+, 4 shadow cascades to 50 m, soft shadows, SSAO, HDR,
  post-processing on.

## Run it

1. `pwsh -File build-bench.ps1` (Unity 6000.3). Unity can't open a project whose path has a folder ending in `~`
   (no package script binds, so URP never loads), so the script mirrors this folder to
   `%LOCALAPPDATA%\TJBakeBench\project-<id>` (one per checkout), points it at this checkout of TJBake and builds there into `Build/Windows`.
   To work on the benchmark in the Editor, open that working copy and copy changes back.
2. `pwsh -File run-bench.ps1 -Suite diagnose`. The player takes the whole screen at the panel's own resolution; the
   script waits until the PC has been idle 10 minutes (`-Force` skips that). On a screen that isn't 4K, `-RenderScale`
   multiplies the resolution: 1.25 on 3072x1728 renders 3840x2160, the video's 4K.
3. `-Suite lod` and `-Suite lodone` run the crowd with automatic LODs, where the CPU side is the limit: an entity per
   LOD, and every LOD on the unit's root entity (`TJBakeEntityOptions.LodsOnRoot`).
4. Rows land in `results/<machine>-<date>.csv`. Runs from several checkouts on one PC take turns at the screen.

Player switches, for a single run: `-bench-host tjbake|gameobject`, `-bench-mode ramp|fixed`, `-bench-counts
1000,5000`, `-bench-shadows off`, `-bench-shadowpass off`, `-bench-shadowdist <m>`, `-bench-unitshadowoff`,
`-bench-ssao off|afteropaque` (`afteropaque`: SSAO from depth after the opaques, so URP runs no pre-pass),
`-bench-outlinepass off`, `-bench-still`, `-bench-lod auto|one` (`one`: the LODs on each unit's root entity),
`-bench-bones packed` (2 texels a bone), `-bench-renderscale <x>`, `-bench-out <csv>`, `-bench-label <text>`, `-bench-shot <png>` (an off-screen picture of the first step).

## Reading the numbers

This PC is shared with other sessions' Unity Editors, which load the GPU unevenly: the same run minutes apart has
differed by half. Compare only runs taken side by side (one suite, or `-Compare` alternating two players), and trust
ratios over absolute counts. `run-bench.ps1` prints a fitted N60 next to the ramp's own: frame time grows in a straight
line with the crowd, and the fit through every step between 4 and 25 ms is much steadier than the first step past 1/60 s.

## Results

### 2026-12-06, Mewtwo, TJBake 0.3.0 (`0d818d8`)

RTX 5080, Ryzen 9 9900X3D, Direct3D 12, 3840x2160. The figure: 3,696 vertices, 21 bones. One diagnose suite, 6 to 7
other Editors open.

| Run | N60 (fitted) | ms per 1000 units | Against the baseline |
| --- | ---: | ---: | --- |
| Baseline: everything on, no LODs | 16,490 | 1.05 | |
| Shadows off | 16,140 | 0.99 | same |
| SSAO off | 25,490 | 0.64 | +55% |
| Outline pass off | 25,960 | 0.64 | +57% |
| Not moving | 16,350 | 0.94 | same |
| 1920x1080 | 17,420 | 0.91 | same: vertex work, not pixels |
| Automatic LODs | 162,030 | 0.105 | ×9.8; main thread 14.4 ms at 153,900, as much as the GPU |
| GameObject baseline | 4,780 | 3.90 | main-thread bound |

SSAO and the outline pass both off, alternated with the baseline in a later, busier window: 33,460 against 10,370, and
50,990 against 13,730, so 3.1 to 3.7 times as many units.

- TJBake without LODs is limited by GPU vertex work at any resolution. Shadows (to 50 m) and movement barely matter.
- SSAO's depth-normals pre-pass skins every vertex again: about a third of the frame.
- The Outline pass costs another third with no outline drawn, though its vertex shader skips skinning. Why is open.
- Automatic LODs are worth almost ten times, and at that scale the Entities host's main-thread work catches up with the
  GPU.
- The GameObject baseline here (4,780) is 2.5 times the video's (1,900); TJBake here (16,490) is about half the
  video's (31,000). The video's zombie likely has far fewer vertices, and the outline pass is TJBake's alone.

### 2026-12-06, Mewtwo: the depth-normals pre-pass ([#8](https://github.com/Memori-Studios/TJBake/issues/8))

One suite, side by side, twice, 1 to 3 other Editors open. Every run was GPU-bound (19.4 ms of a 19.4 ms frame at
20,250 units). The fewer-bones runs used a trial shader switch that was not kept.

| Run | N60 (fitted) | ms per 1000 units |
| --- | ---: | ---: |
| Baseline | 17,330 and 17,280 | 0.928 and 0.932 |
| Pre-pass skinned with each vertex's 2 strongest bones | 15,570 and 17,290 | 1.083 and 0.931 |
| Pre-pass skinned with 1 bone | 17,250 and 17,330 | 0.933 and 0.929 |
| SSAO from depth, after the opaques (`-bench-ssao afteropaque`) | 25,300 and 25,290 | 0.634 and 0.635 |
| SSAO off | 25,570 and 25,590 | 0.634 and 0.635 |

- A pass costs by the vertices it draws, not by what its vertex shader does with them. Skinning the pre-pass with one
  bone instead of up to three gained nothing, and the Outline pass, which skips skinning, costs as much as this one.
  So fewer bones in the pre-pass is not worth an option. Only drawing fewer vertices there, or not drawing the pass,
  helps.
- URP draws the pre-pass only when something asks for depth or normals before the opaques. SSAO set to **Source:
  Depth** and **After Opaque** reads the depth the picture already wrote, so the pre-pass goes and the frame costs the
  same as with SSAO off: about 46% more units. That is a setting on the game's renderer, not the package, and it
  changes how the occlusion looks (it darkens the lit picture, direct light too), so a game checks it side by side.
  The benchmark's picture is too far out to judge the look.

### 2026-12-06, Mew, TJBake 0.3.0 (`0d818d8`)

RTX 3080, i7-12700K, Direct3D 12, 3840x2160. Same player as Mewtwo's. No Editor open, so nothing else on the GPU.

| Run | N60 (fitted) | ms per 1000 units | Against the baseline |
| --- | ---: | ---: | --- |
| Baseline: everything on, no LODs | 9,380 | 1.71 | |
| Shadows off | 9,350 | 1.72 | same |
| SSAO off | 13,660 | 1.20 | +46% |
| Outline pass off | 14,170 | 1.13 | +51% |
| Not moving | 9,300 | 1.72 | same |
| 1920x1080 | 9,570 | 1.71 | same |
| SSAO and outline pass both off | 26,770 | 0.62 | ×2.9 (baseline run beside it: 9,340) |
| Automatic LODs | 52,390 | 0.33 | ×5.6; at 51,300 the GPU is busy 7.3 ms of a 16.5 ms frame |
| GameObject baseline | 3,040 | 5.84 | main-thread bound |

- Mewtwo's pattern holds on a quiet PC: vertex-bound, SSAO and the outline pass a third each, resolution and shadows
  nothing.
- With automatic LODs the limit is no longer the GPU: at the last count that held, the main thread took 10.7 ms and
  the GPU 7.3 ms of a 16.5 ms frame, so the CPU side (the Entities host and Entities Graphics) sets the ceiling.
  Mew's slower CPU is why LODs gain ×5.6 here against ×9.8 on Mewtwo.
- The GameObject baseline (3,040) is closest to the video's 1,900.

### 2026-12-06, both PCs: the improvements together (`12cc8de`)

The `after` suite, alternated with the `0d818d8` player (`-Compare`), two repeats each. N60 fitted; where the old player
has no such switch it ran its nearest one. Mewtwo had Editors open; Mew had none.

| Run | Mewtwo | Mewtwo, `0d818d8` | Mew | Mew, `0d818d8` |
| --- | ---: | ---: | ---: | ---: |
| Default | 17,800 | 17,630 | 9,350 | 9,290 |
| Outline pass off | 27,060 | 26,710 | 14,290 | 14,120 |
| SSAO with no pre-pass (`-bench-ssao afteropaque`) | 25,740 | - | 13,400 | - |
| Automatic LODs | 173,490 | 172,860 | 58,270 | 52,640 |
| LODs on the root entity (`-bench-lod one`) | 175,460 | - | 96,220 | - |
| All three together | over 230,850 | 172,950 | 167,710 | 60,500 |

- The default draws the same as before and is as fast.
- LODs on the root entity cut Mewtwo's main thread from about 14.5 ms to 6.1 ms; on Mew, whose CPU limits the LOD
  crowd, that nearly doubles it.
- Together, Mew holds 18 times the default crowd. Mewtwo reached the ramp's last step (230,850 units at 9.0 ms, short
  of `-bench-max 250000`), so its real figure is higher.
