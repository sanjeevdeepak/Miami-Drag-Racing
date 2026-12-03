using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

public sealed class RaceSpeedBlur : ScriptableRendererFeature
{
    [SerializeField] private Shader shader;

    private Material material;
    private SpeedBlurPass pass;

    public override void Create()
    {
        CoreUtils.Destroy(material);
        material = shader ? CoreUtils.CreateEngineMaterial(shader) : null;
        pass = material ? new SpeedBlurPass(material) : null;
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        Camera view = renderingData.cameraData.camera;
        if (pass != null && view.cameraType == CameraType.Game
            && view.TryGetComponent(out RaceChaseCamera chase) && chase.isActiveAndEnabled
            && chase.BlurSettings.z > 0.001f)
            renderer.EnqueuePass(pass);
    }

    protected override void Dispose(bool disposing) => CoreUtils.Destroy(material);

    private sealed class SpeedBlurPass : ScriptableRenderPass
    {
        private static readonly List<ShaderTagId> OpaquePasses = new()
        {
            new ShaderTagId("UniversalForward"),
            new ShaderTagId("UniversalForwardOnly"),
            new ShaderTagId("UniversalGBuffer"),
            new ShaderTagId("SRPDefaultUnlit")
        };

        private static readonly int SourceId = Shader.PropertyToID("_BlitTexture");
        private static readonly int ScaleBiasId = Shader.PropertyToID("_BlitScaleBias");
        private static readonly int CarMaskId = Shader.PropertyToID("_RaceCarMask");
        private static readonly int BlurId = Shader.PropertyToID("_RaceBlur");
        private static readonly Vector4 FullTexture = new Vector4(1f, 1f, 0f, 0f);
        private static readonly MaterialPropertyBlock Properties = new();
        private readonly Material material;

        public SpeedBlurPass(Material material)
        {
            this.material = material;
            renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
            requiresIntermediateTexture = true;
        }

        private sealed class MaskData
        {
            public RendererListHandle renderers;
        }

        private sealed class BlurData
        {
            public Material material;
            public TextureHandle source;
            public TextureHandle carMask;
            public Vector4 blur;
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
        {
            var resources = frameData.Get<UniversalResourceData>();
            var view = frameData.Get<UniversalCameraData>();
            if (resources.isActiveTargetBackBuffer || !resources.activeDepthTexture.IsValid()
                || !view.camera.TryGetComponent(out RaceChaseCamera chase))
                return;

            TextureHandle source = resources.activeColorTexture;
            TextureDesc colorDesc = graph.GetTextureDesc(source);
            TextureDesc maskDesc = colorDesc;
            maskDesc.name = "Race car blur mask";
            maskDesc.colorFormat = GraphicsFormat.R8_UNorm;
            maskDesc.clearBuffer = true;
            maskDesc.clearColor = Color.black;
            TextureHandle carMask = graph.CreateTexture(maskDesc);

            using (var builder = graph.AddRasterRenderPass<MaskData>("Mask both race cars", out var data))
            {
                var rendering = frameData.Get<UniversalRenderingData>();
                var lights = frameData.Get<UniversalLightData>();
                DrawingSettings drawing = RenderingUtils.CreateDrawingSettings(
                    OpaquePasses, rendering, view, lights, view.defaultOpaqueSortFlags);
                drawing.overrideMaterial = material;
                drawing.overrideMaterialPassIndex = 0;
                var filter = new FilteringSettings(RenderQueueRange.all, -1, RaceChaseCamera.CarMask);
                data.renderers = graph.CreateRendererList(new RendererListParams(rendering.cullResults, drawing, filter));
                builder.UseRendererList(data.renderers);
                builder.SetRenderAttachment(carMask, 0, AccessFlags.Write);
                builder.SetRenderAttachmentDepth(resources.activeDepthTexture, AccessFlags.Read);
                builder.SetRenderFunc(static (MaskData mask, RasterGraphContext ctx) =>
                    ctx.cmd.DrawRendererList(mask.renderers));
            }

            colorDesc.name = "Directional scenery blur";
            colorDesc.clearBuffer = false;
            TextureHandle destination = graph.CreateTexture(colorDesc);

            using (var builder = graph.AddRasterRenderPass<BlurData>("Blur the passing scenery", out var data))
            {
                data.material = material;
                data.source = source;
                data.carMask = carMask;
                Vector3 blur = chase.BlurSettings;
                data.blur = new Vector4(blur.x, blur.y, blur.z, view.camera.aspect);
                builder.UseTexture(data.source);
                builder.UseTexture(data.carMask);
                builder.SetRenderAttachment(destination, 0, AccessFlags.WriteAll);
                builder.SetRenderFunc(static (BlurData blur, RasterGraphContext ctx) =>
                {
                    Properties.Clear();
                    Properties.SetTexture(SourceId, (RTHandle)blur.source);
                    Properties.SetTexture(CarMaskId, (RTHandle)blur.carMask);
                    Properties.SetVector(ScaleBiasId, FullTexture);
                    Properties.SetVector(BlurId, blur.blur);
                    ctx.cmd.DrawProcedural(Matrix4x4.identity, blur.material, 1, MeshTopology.Triangles, 3, 1, Properties);
                });
            }

            resources.cameraColor = destination;
        }
    }
}
