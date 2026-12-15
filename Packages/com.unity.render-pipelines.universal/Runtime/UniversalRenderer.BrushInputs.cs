namespace UnityEngine.Rendering.Universal
{
    // Borrowed for the current camera only. Never release or retain across frame boundaries.
    // The GBuffer already contains world normals; requesting Input.Normal would force a prepass.
    public sealed partial class UniversalRenderer
    {
        public bool TryGetBrushInputs(out RTHandle depth, out RTHandle normals, out RTHandle velocity)
        {
            depth = m_DepthTexture;
            velocity = m_MotionVectorColor;
            normals = renderingModeActual == RenderingMode.Deferred && m_DeferredLights.GbufferAttachments != null
                ? m_DeferredLights.GbufferAttachments[m_DeferredLights.GBufferNormalSmoothnessIndex] : null;
            return depth != null && normals != null && velocity != null;
        }
    }
}
