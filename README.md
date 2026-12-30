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
  `ReadManifest(folder, out error)` checks the manifest alone. `packBones: true` packs each bone into 2 texels
  instead of 3 for fewer texel loads a vertex. See Packed bones.
- `TJBakeVisualLoader.Read(folder)` then `Create(files, owned)`: the same load in two steps. `Read` makes no engine
  object, so it can run on a worker thread; `Create` runs on the main thread. `DestroyNow(object)` frees one owned object the
  right way for edit mode or Play.
- `TJBakePreviewPlayer`: plays a baked folder on MeshRenderers in edit mode or play mode. Call `LoadFolder(path)` and
  `Play(slot)`; it ticks itself.
- `TJBakeEntityBuilder` (with Entities): turns a loaded folder into a prefab entity that animates on Entities
  Graphics. See Play on Entities.
- `TJBakePlayback`: the playback rules for a host of your own. `Play` starts a slot and `Step` advances it. The
  state's vectors are what the `TJBake/Unit` shader reads.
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
   parameter contains `ReturnToIdle`, otherwise 0.9. You can also type it in. If the character only has one clip (or a
   few), press **Fill Empty Slots** to pad to the contract's slot count and fill empty slots from the nearest filled
   clip of the same kind, falling back to slot 0's clip.
4. Add anchors for anything the character holds or wears (`Add anchor at bone`), then list the props under
   **Attachments**: a prop prefab, the anchor it follows, and its role. A prop built from several meshes bakes as one
   attachment per material.
5. Pick the output folder. For a Tabletop Tavern mod that is `Mods/<YourMod>/unit_visuals/<UnitName>`.
6. Press **Check**, then **Bake**, then **Preview** to watch it play in the Scene view.

Optional: add lower-detail prefabs that share the same bone names as LOD1 and LOD2, with a screen-height switch for
each, or tick **Auto Lods** under **Level of detail** to generate them automatically from LOD0 (off by default; see
below), and a rider profile for a mounted unit (the mount needs a `saddle` attachment).

Automatic LODs simplify each LOD0 mesh into a lighter LOD1 (`autoLodKeep` / `TJBakeRequest.AutoLodKeep`, the share of
triangles to keep, such as 0.25, and `autoLodSwitch` / `AutoLodSwitch`, the screen height below which it shows) and
optionally a LOD2 (`autoLod2Vertices` / `AutoLod2Vertices`, the target vertex count across each variant's LOD2 meshes,
0 to skip, and `autoLod2Switch` / `AutoLod2Switch`). `autoLodKeepSeams` / `AutoLodKeepSeams` simplifies a textured or
atlas mesh as it is, keeping its UV and normal seams, instead of colouring each new triangle with one UV. From code,
`AutoLod2Folds` can also name bones whose weights move to their nearest kept parent, such as `TJBakeFigure.FoldsFar`
for a Synty rig, and each LOD2 vertex keeps its two strongest bones. In the benchmark (4K, 3,696-vertex figure; see
[Benchmark~/README.md](Benchmark~/README.md)), automatic LODs raise the 60 fps crowd almost tenfold on an RTX 5080
(16,490 → 162,030 units) and ×5.6 on an RTX 3080 (9,380 → 52,390).

## Play on Entities

With `com.unity.entities` and `com.unity.entities.graphics` (1.3 or later) in the project, the package adds the
`MemoriStudios.TJBake.Entities` assembly. Without them it is left out and nothing else changes.

Load the folder at runtime, then build a prefab entity from it. Loading makes meshes, textures and materials in
memory, which a subscene bake cannot save, so a `Baker` cannot do this step.

```csharp
using System.Collections.Generic;
using MemoriStudios.TJBake;
using MemoriStudios.TJBake.Entities;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

public class SpawnBakedUnits : MonoBehaviour
{
    TJBakeEntityHandle _handle;

    void Start()
    {
        EntityManager em = World.DefaultGameObjectInjectionWorld.EntityManager;
        var owned = new List<Object>();
        TJBakeVisual visual = TJBakeVisualLoader.Load(Application.streamingAssetsPath + "/Knight", owned);
        _handle = TJBakeEntityBuilder.Build(em, visual);
        _handle.OwnedObjects.AddRange(owned);

        for (int i = 0; i < 100; i++)
        {
            Entity knight = TJBakeEntityBuilder.Spawn(em, _handle.Prefab);
            em.SetComponentData(knight, LocalTransform.FromPosition(new float3(i % 10, 0, i / 10) * 2f));
            TJBakeControl control = em.GetComponentData<TJBakeControl>(knight);
            control.Slot = 2;
            control.StartNormalizedTime = UnityEngine.Random.value;
            em.SetComponentData(knight, control);
        }
    }

    void OnDestroy()
    {
        if (World.DefaultGameObjectInjectionWorld != null) _handle?.Dispose(World.DefaultGameObjectInjectionWorld.EntityManager);
    }
}
```

- **What to play** is `TJBakeControl` on the spawned root: `Slot`, `TransitionSeconds`, `StartNormalizedTime` (where
  a loop starts, so a crowd does not walk in step), `Speed`, `IdleSlot` and `ReturnBlendSeconds`. Writing the slot that
  already plays does nothing; set `TJBakeRestart.Value` to play it again from the start. When a one-shot hands back to
  idle, playback writes `IdleSlot` into `Slot`.
- **What plays** is `TJBakeAnimState.Playback`. Read it; `TJBakePlaybackSystem` owns it.
- **Props** ride their anchors as child entities with `TJBakeAttachmentFollower` and `TJBakeRole`.
- **Skinned meshes** are the entities with `TJBakeMeshLink`. A LOD0 of one mesh is drawn by the root itself; every
  other mesh is a child of the root.
- **LODs** are an entity each, and Entities Graphics picks one per camera. For big crowds, `new TJBakeEntityOptions {
  LodsOnRoot = true }` draws every LOD from the root where each LOD is one mesh: one entity a unit, so less to move,
  cull and upload each frame. `TJBakeLodSystem` then picks the mesh by the same distances, measured from the main
  camera, so a second camera shows the main camera's LOD. Write the `TJBakeLodView` singleton each frame to measure
  from another view. With no main camera and no singleton, units keep the LOD they have.
- **Variants** are one prefab each: `Build(em, visual, variant)`.
- **A rider** is built with its mount. `Spawn` seats a copy on the mount's saddle prop; `em.Instantiate` alone leaves
  it off, for a game that seats riders its own way (`TJBakeRiderPrefab` names the rider prefab).
- **Your own components on props:** `TJBakeEntityOptions.AttachmentBuilt` runs once per prop with the entity that
  carries its mesh, its role and its tag. `MeshOnChild` puts a prop's mesh one level below its follower.
- **Skip unused passes (opt-in):** loaded visuals keep the `TJBake/Unit` Outline pass (`UniversalForwardOnly`) and
  shadow casting on by default. Call `visual.SetOutlinePassEnabled(false)` (or `visual.SetSilhouette(0)` /
  `TJBakeVisualLoader.SetSilhouette(material, bit)`) to disable the Outline pass on materials that show no outline and
  re-enable it when setting a stencil silhouette bit. Set `TJBakeEntityOptions.CastShadows = false` to drop the
  `ShadowCaster` draw (`ShadowCastingMode.Off`) instead of collapsing vertices in the shader with `_UnitShadowOff`.
- **Clean up** with `TJBakeEntityHandle.Dispose(em)` while the world exists. It destroys the prefabs, unregisters the
  meshes and materials, frees the anchor data and destroys `OwnedObjects`.

## Packed bones

A bone is a 3x4 matrix in 3 texels, and each vertex loads up to 8 bones a frame, twice that in a crossfade.
`TJBakeVisualLoader.Load(folder, owned, packBones: true)` packs every bone into 2 texels at load, a rotation
quaternion and a translation with a uniform scale, and turns on the `_TJBAKE_PACKED_BONES` keyword of the visual's
skinned materials so `TJBake/Unit` reads them. The files on disk are the same either way.

- It is off unless you ask. Packed bones draw the same pose to within the quaternion's half-float rounding: a vertex
  a metre from the model's origin moves about 0.25 mm on average, 0.8 mm at worst.
- A bone scaled unevenly, sheared or mirrored can't pack. Its visual keeps its matrices and draws as before;
  `TJBakeVisual.BonesPacked` says which a visual got, and the bake's report names the first such bone.
- A material of your own on a packed visual's `BoneTexture` needs `TJBakeBonePacking.Keyword` enabled. A copy of one
  of the visual's skinned materials already has it.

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
