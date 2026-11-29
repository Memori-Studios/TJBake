# TJBake

GPU animation baking for Unity. TJBake samples a rigged, animated prefab into a bone matrix texture and plain mesh
files, then plays them back on the GPU with no Animator at runtime. Thousands of animated characters cost a few draw
calls.

It was built for modding [Tabletop Tavern](https://store.steampowered.com/app/3337380), where players reskin the
game's units. Nothing in the package is specific to that game: any project can bake with it and play the result back
on ordinary MeshRenderers or on an Entities Graphics batch.

## Use it

- `Window > TJBake`: the baker. It makes a bake profile from the selected prefab, then checks, bakes and previews it
  into a folder of files. See Bake a character.
- `TJBakeVisualLoader.Load(folder, owned)`: loads a baked folder into meshes, textures and materials that the caller
  owns. Every count and offset is bounds-checked, and a damaged or hostile file is refused with one clear message.
  `ReadManifest(folder, out error)` checks the manifest alone.
- `TJBakePreviewPlayer`: plays a baked folder on MeshRenderers in edit mode or play mode. Call `LoadFolder(path)` and
  `Play(slot)`; it ticks itself.
- `TJBakePlayback`: the playback rules for a host of your own, such as an Entities Graphics batch. `Play` starts a slot
  and `Step` advances it. The state's vectors are what the `TJBake/Unit` shader reads.
- `TJBakeRagdoll.Record` (Editor): records a death clip. See Record a ragdoll death.

## What you get

- **A file format** with no Unity serialization in it: a JSON manifest, a half-float matrix file, anchor matrices and
  meshes. Any language can read it. See [the format](Documentation~/format.md).
- **A shader**, `TJBake/Unit`, built on URP Lit with forward, shadow, depth and depth-normal passes, so baked
  characters light, shadow and outline like any other mesh.

## Install

In Unity 6 or later with URP, open `Window > Package Manager`, press `+`, choose **Install package from git URL** and
enter:

```text
https://github.com/Memori-Studios/TJBake.git
```

## Bake a character

1. Select your rigged character prefab in the Project window. It needs a SkinnedMeshRenderer and an Animator whose
   controller holds the clips you want.
2. Open `Window > TJBake` and press **New profile from the selected prefab**. TJBake creates a profile next to the
   prefab and guesses a clip for each slot by name.
3. Check every slot. Each slot has a clip and a kind: it loops, it plays once and returns to idle, or it plays once and
   holds its last frame (deaths). A returning slot hands back at `returnAt`, a fraction of the clip: the time of a clip event whose function or string
   parameter contains `ReturnToIdle`, otherwise 0.9. You can also type it in.
4. Add anchors for anything the character holds or wears (`Add anchor at bone`), then list the props under
   **Attachments**: a prop prefab, the anchor it follows, and its role. A prop built from several meshes bakes as one
   attachment per material.
5. Pick the output folder. For a Tabletop Tavern mod that is `Mods/<YourMod>/unit_visuals/<UnitName>`.
6. Press **Check**, then **Bake**, then **Preview** to watch it play in the Scene view.

Optional: add lower-detail prefabs that share the same bone names as LOD1 and LOD2, with a screen-height switch for
each, and a rider profile for a mounted unit (the mount needs a `saddle` attachment).

A bake from code can make its own LOD1 instead: `TJBakeRequest.AutoLodKeep` (the share of triangles to keep, such as
0.25) and `AutoLodSwitch` (the screen height below which it shows). Each LOD0 mesh of each variant gets a lighter copy.
It can add a LOD2 as well: `AutoLod2Vertices` (about how many vertices each variant's LOD2 meshes have in all) and
`AutoLod2Switch` (its screen height). `AutoLod2Folds` names bones whose weights move to their nearest kept parent, such
as `TJBakeFigure.FoldsFar` for a Synty rig, and each LOD2 vertex keeps its two strongest bones. `AutoLodKeepSeams` simplifies a textured or
atlas mesh as it is, keeping its UV and normal seams, instead of colouring each new triangle with one UV.

## Record a ragdoll death

A death clip can be recorded instead of authored. `TJBakeRagdoll.Record` (Editor only) takes the rig as a torso with
limbs hanging off it and plays a fall: the torso is one rigid body of joints, each limb a stick that swings from its
joint within a swing limit, with a floor, friction and gravity, started by a push that is full at the torso's top and
nothing at its feet. It returns an `AnimationClip` you hand to the baker as a slot like any other.

```csharp
var rig = new TJBakeRagdollRig { Root = prefab, Pelvis = hips };
rig.Limbs.Add(new TJBakeRagdollLimb { Bone = head, Tip = new Vector3(0f, 0.28f, 0f), Radius = 0.13f, MaxSwing = 50f });
rig.Limbs.Add(new TJBakeRagdollLimb { Bone = armL, Tip = new Vector3(0f, -0.7f, 0f) });
// ... the other limbs: Tip is the free end in the bone's own space.
var options = new TJBakeRagdollOptions { Push = new Vector3(0f, 1.5f, -4f), Seed = 1 };
AnimationClip fall = TJBakeRagdoll.Record(rig, options, "death1");
```

The push is in the root's space, so a negative Z drops a character that faces +Z onto its back. `Variation` lets the
seed vary the push and jolt the limbs; the same rig, options and seed always record the same clip, so a bake made from
recordings is repeatable on any machine. Each limb's parent must be part of the torso (limbs hang from the body, not
from each other), and bones you don't list are left alone.

## Limits

- 4 bone influences per vertex. Rigs with more are renormalized to their strongest four.
- Up to 5461 bones and 16384 frames in total across all slots.
- 24, 30 or 60 frames per second, the same for every slot.
- Root motion is not baked. The character animates in place.
- No crossfade between LODs; the switch is a hard cut.

## Licence

MIT. See [LICENSE.md](LICENSE.md). Pull requests are welcome under the same licence; see
[CONTRIBUTING.md](CONTRIBUTING.md).

The technique, bone matrices baked into a texture and fetched in the vertex shader, is public and old (GPU Gems 3,
2007, chapter 2, among others). This package is an independent implementation and contains no third-party code or
assets.
