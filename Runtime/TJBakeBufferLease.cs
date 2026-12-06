using UnityEngine;

namespace MemoriStudios.TJBake
{
    /// <summary>
    /// Holds a <see cref="GraphicsBuffer"/> in a visual's owned <see cref="Object"/> list so owners that destroy
    /// everything they own release the buffer without special-casing it.
    /// </summary>
    internal sealed class TJBakeBufferLease : ScriptableObject
    {
        private GraphicsBuffer _buffer;

        internal static TJBakeBufferLease Wrap(GraphicsBuffer buffer, string name)
        {
            var lease = CreateInstance<TJBakeBufferLease>();
            lease.name = name;
            lease.hideFlags |= HideFlags.DontUnloadUnusedAsset;
            lease._buffer = buffer;
            return lease;
        }

        private void OnDestroy()
        {
            _buffer?.Dispose();
            _buffer = null;
        }
    }
}
