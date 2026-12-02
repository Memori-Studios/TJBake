using System.Collections.Generic;
using Unity.Entities;
using Unity.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

namespace MemoriStudios.TJBake.Entities
{
    /// <summary>Everything one built visual registered or allocated, so a caller can drop it in one call.</summary>
    public sealed class TJBakeEntityHandle
    {
        public Entity Prefab;
        public Entity RiderPrefab;
        public BlobAssetReference<TJBakeAnchorBlob> Anchors;
        public BlobAssetReference<TJBakeAnchorBlob> RiderAnchors;
        public readonly List<BatchMeshID> Meshes = new();
        public readonly List<BatchMaterialID> Materials = new();
        // Engine objects destroyed with the handle, such as the list TJBakeVisualLoader.Load filled.
        public readonly List<Object> OwnedObjects = new();

        /// <summary>
        /// Destroys the prefabs, unregisters the meshes and materials, frees the anchors and destroys the owned objects.
        /// Destroy the spawned instances first, and call it while the world still exists.
        /// </summary>
        public void Dispose(EntityManager em)
        {
            if (em.Exists(Prefab)) em.DestroyEntity(Prefab);
            if (em.Exists(RiderPrefab)) em.DestroyEntity(RiderPrefab);
            var graphics = em.World.GetExistingSystemManaged<EntitiesGraphicsSystem>();
            if (graphics != null)
            {
                foreach (BatchMeshID id in Meshes) graphics.UnregisterMesh(id);
                foreach (BatchMaterialID id in Materials) graphics.UnregisterMaterial(id);
            }
            Prefab = Entity.Null;
            RiderPrefab = Entity.Null;
            Meshes.Clear();
            Materials.Clear();
            DisposeBlobs();
            foreach (Object o in OwnedObjects)
            {
                if (o == null) continue;
                if (Application.isPlaying) Object.Destroy(o);
                else Object.DestroyImmediate(o);
            }
            OwnedObjects.Clear();
        }

        /// <summary>
        /// Frees the Persistent anchor blobs only, for a shutdown where the world is already gone. Instances still
        /// alive read freed memory after this, so call it only when no world holds them.
        /// </summary>
        public void DisposeBlobs()
        {
            if (Anchors.IsCreated) Anchors.Dispose();
            if (RiderAnchors.IsCreated) RiderAnchors.Dispose();
        }
    }
}
