using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;

namespace Clouds
{
    // The clouds picture of this frame and camera, for effects drawn later (the god rays of the fog hide behind the clouds).
    public sealed class CloudsFrameData : ContextItem
    {
        public TextureHandle texture;

        public override void Reset()
        {
            texture = TextureHandle.nullHandle;
        }
    }
}
