using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace Team2.Birding
{
    // The pass, reticle and picker all use this same lower-left viewport rectangle.
    internal struct WatchView
    {
        public Vector2 Origin { get; private set; }
        public float Span { get; private set; }
        public float Zoom => 1f / Span;
        public Vector2 Center => Origin + Vector2.one * (.5f * Span);
        public Vector2 Display(Vector2 point) => (point - Origin) / Span;

        public static WatchView Frame(Vector2 focus, float zoom)
        {
            // The controller owns the configured zoom range. Geometry only protects
            // the full-frame lower bound, including the 1x view outside watching mode.
            float span = 1f / Mathf.Max(1f, zoom);
            return new WatchView
            {
                Span = span,
                Origin = new Vector2(Mathf.Clamp(focus.x - span * .5f, 0f, 1f - span),
                                     Mathf.Clamp(focus.y - span * .5f, 0f, 1f - span))
            };
        }

        public static WatchView Wide => Frame(new Vector2(.5f, .5f), 1f);

        // Smooth deliberate motion, but bound lag so a fast bird cannot leave the crop.
        public WatchView Follow(Vector2 point, float zoom, float deltaTime, float response)
        {
            float k = 1f - Mathf.Exp(-Mathf.Max(0f, deltaTime) / Mathf.Max(.01f, response));
            Vector2 center = Vector2.Lerp(Center, point, k);
            float limit = .27f / Mathf.Max(1f, zoom);
            center.x = Mathf.Clamp(center.x, point.x - limit, point.x + limit);
            center.y = Mathf.Clamp(center.y, point.y - limit, point.y + limit);
            return Frame(center, zoom);
        }

        public static bool Inside(Vector2 point) =>
            point.x >= 0f && point.x <= 1f && point.y >= 0f && point.y <= 1f;

        public static string Direction(Vector2 point)
        {
            Vector2 diff = point - new Vector2(.5f, .5f);
            if (Mathf.Abs(diff.x) >= Mathf.Abs(diff.y)) return diff.x < 0 ? "左" : "右";
            return diff.y < 0 ? "下" : "上";
        }
    }

    // Crops the finished AR composite, leaving screen-space overlay UI unscaled.
    // No renderer asset, shader variant, camera pose or projection matrix is changed.
    internal sealed class WatchZoomPass : ScriptableRenderPass
    {
        internal WatchView View;
        internal int RecordedFrame = -1;

        internal WatchZoomPass()
        {
            renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing;
            requiresIntermediateTexture = true;
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var resources = frame.Get<UniversalResourceData>();
            if (resources.isActiveTargetBackBuffer || !resources.activeColorTexture.IsValid()) return;
            TextureHandle source = resources.activeColorTexture;
            var desc = graph.GetTextureDesc(source);
            desc.name = "Birding / Magnified color";
            desc.clearBuffer = false;
            desc.msaaSamples = MSAASamples.None;
            desc.bindTextureMS = false;
            TextureHandle result = graph.CreateTexture(desc);
            // Both targets are intermediate URP camera textures with the same UV origin.
            graph.AddBlitPass(source, result, Vector2.one * View.Span, View.Origin,
                passName: "Birding / Digital zoom");
            resources.cameraColor = result;
            RecordedFrame = Time.frameCount;
        }
    }
}
