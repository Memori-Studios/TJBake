# Changelog

## Unreleased

- `TJBake/Unit` can draw a hit flash as a lift instead of a wash to white (Goblin Hunt GH-1617). A host that sets the
  global `_UnitHitLift` (lift, edge, still-body edge, luminance ceiling) gets the struck unit brightened in its own
  colours from the viewer with a white edge, stronger on a still body (a kill), and only the added light stops at the
  ceiling. Unset, it reads 0 and the flash washes to white as before.

- `TJBake/Unit` can dissolve a unit (Goblin Hunt GH-1349). On a material with the `_TJBAKE_VANISH` keyword, a negative
  `_UnitTint` strength (-1 to 0) cuts the body and its shadow away by bind-pose noise, edged in the tint's colour, and
  drops its outline. Only such a material clips, so other units keep their early depth test. Keyword materials for
  the opaque base look, with and without packed bones, sit in `Resources/TJBakeShaderVariants`, so players keep the
  variant.

- `TJBakeVisualLoader.ReadFile` is public, so a host that reads a visual file itself (Goblin Hunt's figure head
  heights) gets the same size checks and reads a packed file too (Goblin Hunt GH-1151).

- `TJBakeVisualLoader.Read(folder)` reads, checks and packs a folder without making an engine object, so a host can
  run it on a worker thread; `Create(files, owned)` then makes the textures, materials and meshes on the main thread.
  `Load` is the two in a row and gives the same visual as before. A mesh whose file leaves out normals or tangents is
  packed in `Create`, since the engine recalculates those (Tabletop Tavern BUG-1114: a unit placed for the first time
  stalled one frame for 57 to 326 ms while its files were read and packed).

- `TJBake/Unit` has an `OutlineDepth` pass (LightMode `TJBakeOutlineDepth`) for a host's screen-space outline
  (Tabletop Tavern BUG-881). `_UnitOutlineLayers` (per instance) holds the outline states an instance is in as bit
  flags; the host sets the global `_UnitOutlineDrawLayer` to one bit before each draw, and only instances with that bit
  write depth. A host that filtered by rendering layer moved every mesh to a new chunk on each hover; this is a
  per-instance value instead. The default 0 is in no state, and other passes ignore it.

- anim.bin version 2: each half of a bone's rows is stored down the frames as the difference from the frame before, low
  bytes then high bytes. `AnimBin.Read` gives back the same bytes from version 1 or 2 (checked on all 65 Goblin Hunt
  figures), and Steam's download of the animation drops about a third (Goblin Hunt: 64 to 42 MB). `FallsMark` gains
  ", anim 2", so every figure bakes again in the new format (Goblin Hunt GH-1036).

- Automatic LODs in `TJBakeProfile` and `Window > TJBake` (#6). Tick **Auto Lods** under **Level of detail** to pass
  `autoLodKeep`, `autoLodSwitch`, `autoLodKeepSeams`, `autoLod2Vertices` and `autoLod2Switch` through
  `TJBakeProfileBaker` without writing code. Off by default, so existing profiles bake unchanged.
- Fill empty slots in `Window > TJBake` and `TJBakeProfileBaker.FillEmptySlots` (#6): pads a short slot table to the
  contract's required count and fills each empty slot with the nearest filled clip of the same kind, falling back to
  slot 0's clip (or the first filled slot), so a one-clip character bakes without filling all 13 slots by hand. The
  baked file format is unchanged.
- Opt-in helpers to skip passes that draw nothing (#2): `TJBakeVisualLoader.SetOutlinePassEnabled` / `SetSilhouette`
  and `TJBakeVisual.SetOutlinePassEnabled` / `SetSilhouette` toggle `TJBake/Unit`'s `UniversalForwardOnly` Outline pass
  (and keep it aligned with `_UnitSilhouette`), and `TJBakeEntityOptions.CastShadows = false` sets
  `ShadowCastingMode.Off` on the render description so no `ShadowCaster` draw is issued. Defaults are unchanged.
- Entities host: fewer entities per unit (#7). A LOD0 of one mesh is drawn by the root entity instead of a child, so
  a unit without LODs or props is one entity, not two, and the root's state reaches its rows without a lookup. What
  is drawn is unchanged. The root then carries `TJBakeMeshLink` (naming itself) and the render components, so code
  that walks a unit's meshes by `TJBakeMeshLink` still finds them all.
- Entities host: `TJBakeEntityOptions.LodsOnRoot` (off by default) draws every LOD from the root where each LOD is
  one mesh: one entity a unit instead of one per LOD. `TJBakeLodSystem` picks the mesh by Entities Graphics' own
  distance rule, measured from the main camera or from the `TJBakeLodView` singleton, so every camera and the
  shadows show that one view's LOD. Variants with several meshes in a LOD are built as before.
- Benchmark: `-bench-lod one` and the `lod` and `lodone` suites.
- `TJBake/Unit`'s DepthNormals pre-pass (what SSAO asks URP for) no longer declares a tangent input without a normal
  map (#8). The picture is the same. The pass costs by the vertices it draws, not by its skinning: skinning it with one
  bone gained nothing, so no fewer-bones option was added. See the benchmark's README.
- Bones can load packed into 2 texels instead of 3 (#4). `TJBakeVisualLoader.Load(..., packBones: true)` turns each
  bone's 3x4 matrix into a rotation quaternion and a translation with a uniform scale (`TJBakeBonePacking`), and its
  skinned materials turn on `TJBake/Unit`'s `_TJBAKE_PACKED_BONES` keyword, which reads them: 16 texel loads a
  vertex instead of 24, and a bone texture a third smaller. Off, the default, loads and draws as before. The files
  are unchanged; packing happens at load. A visual with a bone scaled unevenly, sheared or mirrored keeps its matrices
  (`TJBakeVisual.BonesPacked` says which a visual got), and the bake's report names the first such bone. Each packed
  bone becomes its matrix again before any blend, so the only difference is the quaternion's half-float rounding.

## [0.3.0] - 2026-12-02

- An Entities host (Tabletop Tavern IDEA-929). With `com.unity.entities` and `com.unity.entities.graphics` 1.3 or later in
  the project, the `MemoriStudios.TJBake.Entities` assembly builds a loaded folder into a prefab entity
  (`TJBakeEntityBuilder.Build`) that animates on Entities Graphics: Burst playback, the shader's per-instance rows,
  props on their anchors, LOD groups, animation-wide render bounds and a rider that `Spawn` seats on the saddle.
  `TJBakeControl` says what to play and `TJBakeEntityHandle.Dispose` frees it all. Without Entities the assembly is
  left out. Checked against Entities 1.4 and 6.6.
- One copy of the playback rules. `TJBakePlayback.Play` and `Step` also take any `ITJBakeClips` (unmanaged
  `TJBakeClip` slots), which the Entities host plays through Burst. `Step` takes a speed, which scales the clips and
  not the blend, and a return blend time. A one-shot now hands back to idle before the frame's blend is worked out,
  so the hand-back frame already shows the idle blending in.

## [0.2.23] - 2026-12-02

- A Humanoid clip imported from a model file no longer sets bones outside the avatar that it holds still to its own
  rig's rest: those bones keep the baked rig's rest, for slots posed by `Sample` and by an Animator state alike
  (`TJBakeClipSampling.Hold`, `Restore`). A troll on goblin clips kept its eyes and brows inside its head (Goblin Hunt
  GH-866). Toe and finger-tip bones on other rigs move back to their rest the same way. `FallsMark` gains `own rest 2`,
  so figures bake again.
- `TJBake/Unit` can draw a trading-card foil sheen (Tabletop Tavern IDEA-900). `_UnitFoil` (per instance, 0 to 1) tints
  the albedo with rainbow bands that sit on the body, slide with time and the view angle and grow toward the
  silhouette, plus a rainbow glint that climbs the model every 3 s. It goes under the tint and the flash, and stone
  dulls it. The default 0 draws nothing and skips the work. A rigid prop can take it by drawing with `TJBake/Unit`:
  with no animation state the shader leaves the mesh as it is.
- Automatic LODs can keep their seams (Tabletop Tavern IDEA-799). `TJBakeRequest.AutoLodKeepSeams` simplifies each body
  mesh as it is (`TJBakeAutoLod.SimplifyKeepingSeams`): corners split at a UV or normal seam stay split and each kept
  vertex keeps its own UV and normal, and the Mesh LOD level nearest the asked share is taken. Off, the default, bakes as
  before. On a Synty atlas body the default path coloured each new triangle with its own UV and split every corner, so a
  LOD1 at half the triangles kept 80 to 113% of the vertices (LevySwordsmen 6,021 to 6,794); kept seams give 2,976.

## [0.2.22] - 2026-11-28

- Each looping slot's ground speed (Goblin Hunt GH-792): `slots[].groundSpeed` in unit.json, `TJBakeSlot.GroundSpeed`
  at runtime, in metres a second at the baked size. The sampler reads it from the feet a clip plants (the median speed
  of each foot over the frames it spends in the lowest quarter of its height), from `TJBakeRequest.Feet`, a Humanoid
  Animator's feet or the bones named like a foot or an ankle, and prints it in the report. A host scales the clip's
  rate by its unit's speed over it so feet stay planted. `TJBakeFigure.FallsMark` gains ", ground speeds", so figures
  baked before it bake again.

## [0.2.21] - 2026-11-23

- An automatic LOD2 (Goblin Hunt GH-680). `TJBakeRequest.AutoLod2Vertices` above 0, with an automatic LOD1, bakes
  each variant's body meshes again with at most about that many vertices among them (`TJBakeAutoLod.SimplifyTo`),
  shown below `AutoLod2Switch`. Bones `AutoLod2Folds` names skin with their nearest kept parent and each vertex keeps
  its two strongest bones (`TJBakeAutoLod.Fold`), so it skins with half the bone reads. `TJBakeFigure.FoldsFar` names
  a Synty rig's fingers, thumbs, toes, face bones and middle spine bone.
- `TJBakeAutoLod.Simplify` picks each corner's normal by the new triangle's own face, and takes the face's normal where
  no source normal comes within 60 degrees of it. A normal turned from the camera lit a host's distance rim as bright
  flecks on a far crowd. Figures need a rebake to pick this up.

## [0.2.20] - 2026-11-21

- `TJBakeFigure.LoadClip` picks the same clip in every checkout (Goblin Hunt GHBUG-281). From a file with several
  takes it returned whichever the asset database listed first, which differs between checkouts, so a jump file
  (`A_POLY_GBL_Jump_Idle_Neut.fbx`, a jump and its landing) baked the landing in one folder and the jump in another. It
  now returns the clip named like the file, or else the first clip by name. `TJBakeFigure.FallsMark` becomes
  `", falls, named clips"`, so `HasStillFalls` asks every figure baked before this to bake once more.

## [0.2.19] - 2026-11-21

- Old bakes can bake again by themselves (Goblin Hunt GHBUG-280). `TJBakeFigure.Write` adds `TJBakeFigure.FallsMark`
  (`", falls"`) to the baker name in unit.json, and `TJBakeFigure.HasStillFalls(manifestText)` is true for a figure
  baked without it, whose falls held one still pose before 0.2.18. A game's "bake what is missing" check calls it.

## [0.2.18] - 2026-11-21

- Ragdoll falls move (Goblin Hunt GHBUG-279). A Generic clip, such as a fall `TJBakeFigure.RecordFalls` records,
  sampled on a root whose Animator is Humanoid had its Transform curves ignored by `AnimationClip.SampleAnimation`, so
  every frame of every fall held one still pose. `TJBakeClipSampling.Sample` plays those curves itself; the sampler
  uses it for every slot that names no Animator state. A slot that holds an empty clip now bakes the rig as handed in
  (its idle pose), not Unity's Humanoid default pose. A game's figures need a rebake to pick this up.

## [0.2.17] - 2026-11-21

- `TJBakeRequest` and the request types it holds moved out of `TJBakeSampler.cs` into their own `TJBakeRequest.cs`;
  no change to how they are used. The 0.2.16 line below now gives the far mesh's real size.

## [0.2.16] - 2026-11-21

- A bake can make its own LOD1 (Goblin Hunt GH-563): set `TJBakeRequest.AutoLodKeep` to the share of triangles to keep
  and `AutoLodSwitch` to the screen height below which it shows. `TJBakeAutoLod.Simplify` joins the corners that share a
  place, simplifies with Unity's Mesh LOD and keeps only the vertices left, so a flat-shaded figure lightens too
  (GoblinWarrior: 8,228 vertices to 2,995 at a quarter). Every variant gets one, mesh for mesh with its LOD0.

## [0.2.15] - 2026-11-21

- A game's figure baker shares its steps from the editor assembly instead of a copy of its own (Goblin Hunt GH-486):
  `TJBakeAtlas` tints an atlas through masks and swaps its colours, `TJBakeSkinning` skins rigid pieces and props onto
  their bones and folds a figure's meshes into one a material, and `TJBakeFigure` makes the flat material, poses Humanoid
  clips with an Animator, records ragdoll falls on a Synty humanoid rig, writes the bake and clears figures off the list.

## [0.2.14] - 2026-11-20

- Loaded meshes take about a third of the memory. The loader packs each vertex: half-float positions, UVs and bone
  indices, 8-bit normals, smoothed normals and weights (rounded so they still add up to one). A mesh too large for
  half floats (positions past 32 units, UVs past 2, bone indices from 2048) keeps 32-bit floats for that attribute.
- Tangents load only for a visual whose materials have a normal map. `ToMesh` takes a `tangents` flag.

## [0.2.13] - 2026-11-20

- Baked textures take a 64th of the memory a 4096 PNG did. The baker writes each as `mat_<n>_<role>.tex.bin`: at
  most 1024 on a side, sampled down from the source's mips, BC7 with every mip (`TJBakeTextureExport`). The loader
  uploads those as they are, and still reads PNG. Bake again to get them.
- Visuals share textures: a file whose content another loaded visual already holds loads once. A visual's owned list
  holds a `TJBakeTextureLease` instead of the texture, and destroying the last lease destroys the texture, so owners
  that destroy everything they own need no change.

## [0.2.12] - 2026-11-19

- `TJBake/Unit`'s outline rims a unit's silhouette only, never the gaps between its parts (armour plates, a limb over
  the torso). The Outline pass is now tagged `UniversalForwardOnly`, so URP draws it right after the body; enable or
  disable it by that tag. A material whose Outline pass is on sets `_UnitSilhouette` to a stencil bit (4 or 8): its
  body marks that bit and its outline skips pixels that carry it. Left at 0, the default, the pass draws nothing. Give
  a crowd's outlines one bit and a lone unit's the other, so the crowd never cuts the lone unit's rim.

## [0.2.11] - 2026-11-18

- README: a Use it section on how a game adds the package.

## [0.2.10] - 2026-11-17

- A unit can hold 4 variants, up from 3: the bake takes up to three `ExtraVariants`, and `unit.json` up to four
  `variants`.

## [0.2.9] - 2026-11-10

- `TJBake/Unit` can keep units readable against the ground, from four globals a host sets from its look. Unset they
  read 0, so a host that never sets them is unchanged.
  - `_UnitBodyFloor`: a soft least luminance (linear, before post) for a unit's lit colour, in the unit's own hue: black
    is drawn at the floor, a pixel far above it is unchanged, and shading between keeps its steps.
  - `_UnitRimColor` (linear rgb, and the fresnel power in w) and `_UnitRimShape` (strength near, strength far, near
    metres, far metres): a rim light that grows with distance from the camera. It takes the unit's `_UnitTint` as the
    tint takes the body, and fades as `_UnitFlash` rises, so a tint and a hit still read over it.
  - `_UnitShadowOff`: 1 collapses the shadow caster before skinning, for a host that draws its own blob under each unit.
- `_UnitOutline` with a width below 0 marks a still body, such as a corpse: no outline, and no rim or floor.

## [0.2.8] - 2026-11-10

- `TJBake/Unit` can outline a unit. `_UnitOutline` (per instance; linear rgb, and a width in w) draws an inverted hull:
  the back faces again, pushed out along smoothed normals and drawn flat in the colour (fog applies), so a rim shows
  round the body. The width is in thousandths of the distance from the camera, so it holds the same share of the
  screen near and far. It is a pass tagged `SRPDefaultUnlit`, which URP draws in its opaque pass with no renderer
  feature. Width 0, and unset, draws nothing: the vertex shader collapses the unit before skinning. A collapsed unit
  still sends its vertices (about 0.5 ms of GPU for 1,600 units on an RTX 5080), so a host with a crowd turns the pass
  off on the materials of units with no outline, `Material.SetShaderPassEnabled("SRPDefaultUnlit", false)`, and draws
  outlined units with a copy that has it on.
- The loader keeps each skinned mesh's normals averaged at every corner in UV5, so the hull holds together at hard
  edges. A mesh without them falls back to its own normals.

## [0.2.7] - 2026-11-10

- `TJBake/Unit` can cast a unit toward a colour. `_UnitTint` (per instance; linear rgb, and a strength from 0 to 1 in
  alpha) blends the albedo toward the colour, after the blood and the stone and before the hit flash, so a struck unit
  still flashes white over its tint. Light and shade stay, since only the albedo changes. Unset reads 0, so a host that
  never writes it is unchanged. Only the forward pass reads it; the shadow and depth passes are the same as before.

## [0.2.6] - 2026-11-09

- `TJBake/Unit` can flash a unit white when it is struck. `_UnitFlash` (per instance, 0 to 1) washes the albedo and the
  emission toward white, so the flash reads in shade too. Unset reads 0, so a host that never writes it is unchanged.

## [0.2.5] - 2026-11-03

- `TJBakeRagdoll.Record` (Editor) records a ragdoll fall as an `AnimationClip`: the rig's torso is one rigid body of
  joints and each limb a stick swinging from its joint, solved position-based with a floor, friction and a swing limit,
  from a push that fades down the torso. The same rig, options and seed record the same clip on any machine, so a host
  can bake death variations without authoring them, and hand them to the baker as slots like any other clip.
- The sampler restores the rig's rest pose before every slot. A clip that leaves a bone unkeyed now shows it at rest,
  not where the previous slot's last frame left it. Re-bake a unit whose clips key only some bones to pick this up.

## [0.2.4] - 2026-10-29

- `TJBake/Unit` can turn a unit to grey stone. `_UnitBlood.w` (per instance, 0 to 1; it was unused) fades the surface
  to a warm grey that keeps the albedo's light and dark, with low smoothness and no metal. The forward pass applies it
  after the blood stain. Nothing changes while it is 0.

## [0.2.3] - 2026-10-28

- A prop made of several meshes bakes as one attachment per material, not one per mesh. A host that hides or swaps
  a prop by its role (a three-piece rifle hidden when the unit draws its sword) now reaches the whole prop. Parts that
  use different materials, or carry different vertex streams, still bake as separate attachments. Re-bake a unit to
  pick this up; the file format is unchanged.

## [0.2.2] - 2026-10-20

- `TJBake/Unit` can stain a unit with blood. `_UnitBlood` (per instance: amount 0 to 1, a seed in yz) drives a tiling
  mask (`_BloodMask`, `_BloodTiling`) projected triplanar in bind-pose model space, so it works on palette-atlas UVs
  and sits still through every pose; `_BloodColor` (alpha 0 = never) and `_BloodGloss` are per material. The forward
  pass has its own fragment entry (`TJBakeForwardFragment`, URP's `LitPassFragment` body) and a nested
  `TJBakeVaryings` carrying the bind-pose position and normal. Nothing changes for a material that leaves the defaults.

## [0.2.1] - 2026-10-19

- `TJBake/Unit` compiles on URP 17.6 (Unity 6.6). URP 17.6's `LitForwardPass.hlsl` includes `LitInput.hlsl` and
  `SurfaceType.hlsl` itself and calls an argument-free `IsSurfaceTypeTransparent()`; `TJBakeInput.hlsl` now keeps both
  files out by their include guards and supplies that function from `_Surface`. On URP 17.3 the guards are never hit.
- Optional progress callback (`TJBakeRequest.Progress`, a `Func<string, float, bool>`): it gets the current step
  (reading meshes, sampling each slot, writing animation, writing meshes and textures, writing the manifest; a rider's
  steps start with `rider:`) and the fraction of the bake done, from 0 to 1. Return true to cancel; the bake then
  throws `OperationCanceledException` and may leave some files in the output folder, so bake into a temporary folder
  if a cancel must keep the old output. Left null, the bake behaves exactly as before.

## [0.2.0] - 2026-10-07

- Several variants in one bake (`TJBakeRequest.ExtraVariants`): later rigs bind to the first rig's skeleton by bone
  name, and the report prints how far each variant's bones sit from the first. A bone only a later variant uses is
  taken from the first rig if it has one.
- Posing through the Animator (`TJBakeSlotRequest.StateName` and `Parameters`): every layer and blend tree bakes the
  way it plays. Root motion is dropped on both paths, so travelling clips animate in place.
- Rigs with no skinned mesh (`PlaceholderWhenNoMesh`) bake a one-millimetre triangle, for invisible clock rigs.
- Host textures: a manifest may name a texture `asset:<name>` that the host loads itself (`TextureReference` when
  baking, `resolveTexture` when loading). Only a host that passes a resolver accepts such names.
- Repeated `bow`, `sword` and `shield` attachments are allowed; `saddle` stays unique.
- Return points come only from clip events named for `ReturnToIdle`; hit and sound events are ignored.
- Prop meshes that are switched off (inactive GameObject or disabled renderer) are skipped, so a prop prefab can pick
  its look by hiding children.
- Materials carry `emissionColor` (HDR), baked from `_EmissionColor` and applied at load; older manifests glow white.
- Attachments carry an optional `tag` (`TJBakeAttachmentRequest.Tag`, `TJBakeAttachment.Tag`) for the host game.
- `TJBakeRequest.RootOffset` bakes a position into the root, after `RootScale`, so a rider can sit above its saddle.
- Loaded textures, meshes and materials are flagged so an unload sweep cannot free them before their owner does.

## [0.1.0] - 2026-10-06

First version.

- Baker window, bake profiles and the sampler: bone matrices, anchor matrices, animation-inclusive bounds, up to 3 LODs
  matched by bone name, an optional rider.
- File format version 1: `unit.json`, `anim.bin`, `anchors.bin`, `*.mesh.bin`, PNG textures.
- `TJBake/Unit` shader on URP Lit with forward, shadow caster, depth only and depth normals passes, per-instance state
  for Entities Graphics and a property block path for MeshRenderers.
- `TJBakeVisualLoader` with bounds-checked readers and one-message refusals.
- `TJBakePreviewPlayer` for edit mode and play mode, with a flat-colour mode for locked or undiscovered cards.
- Edit Mode tests: binary round trips, refusals, a two-bone rig with a known answer, playback rules.
