using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Clouds
{
    // What one camera saw of an effect (clouds or fog) in its last frames: two pictures (one read, one written, swapped every frame), and where the
    // camera and the wind were, so the old picture can be moved to where it belongs now.
    internal sealed class FrameHistory
    {
        private RTHandle first;
        private RTHandle second;
        private bool isSwapped;

        public Matrix4x4 ViewProjection;
        public Vector3 WindOffset;
        public int Frame;
        public bool IsValid { get; private set; }

        public RTHandle Previous => isSwapped ? second : first;
        public RTHandle Next => isSwapped ? first : second;

        /// <summary>Makes the pictures match the size asked for. A new size throws the old pictures away.</summary>
        public void Prepare(RenderTextureDescriptor descriptor, string name)
        {
            bool isNew = RenderingUtils.ReAllocateHandleIfNeeded(ref first, descriptor, FilterMode.Bilinear, TextureWrapMode.Clamp, name: name + "HistoryA");
            isNew |= RenderingUtils.ReAllocateHandleIfNeeded(ref second, descriptor, FilterMode.Bilinear, TextureWrapMode.Clamp, name: name + "HistoryB");
            if (isNew)
            {
                IsValid = false;
            }
        }

        public void Commit(Matrix4x4 viewProjection, Vector3 windOffset)
        {
            ViewProjection = viewProjection;
            WindOffset = windOffset;
            isSwapped = !isSwapped;
            IsValid = true;
            Frame++;
        }

        public void Release()
        {
            first?.Release();
            second?.Release();
        }
    }
}
