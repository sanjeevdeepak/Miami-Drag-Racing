using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

[ExecuteAlways]
public sealed class OceanDriveLighting : MonoBehaviour
{
    [SerializeField] private Texture2D streetLighting;
    [SerializeField] private Transform[] raceCars;
    [SerializeField, Range(0.6f, 1f)] private float sceneRenderScale = 672f / 1080f;
    [SerializeField] private Vector4 tunnelBounds;
    [SerializeField] private Vector4 tunnelRamps;
    [SerializeField] private Vector4 tunnelRoad;
    [SerializeField] private Vector4 tunnelReturn;

    private static readonly int StreetLightMap = Shader.PropertyToID("_OD_StreetLightMap");
    private static readonly int HasStreetLighting = Shader.PropertyToID("_OD_HasStreetLighting");
    private static readonly int CarPositions = Shader.PropertyToID("_OD_CarPositions");
    private static readonly int CarForwards = Shader.PropertyToID("_OD_CarForwards");

    private readonly Vector4[] carPositions = new Vector4[2];
    private readonly Vector4[] carForwards = new Vector4[2];
    private readonly CarController[] drivers = new CarController[2];
    private UniversalRenderPipelineAsset pipeline;
    private float previousRenderScale;
    private UpscalingFilterSelection previousUpscalingFilter;

    private void OnEnable()
    {
        PublishStreetLighting();
        if (!Application.isPlaying)
            return;

        for (int i = 0; i < drivers.Length; i++)
        {
            Transform car = i < raceCars.Length ? raceCars[i] : null;
            drivers[i] = car ? car.GetComponent<CarController>() : null;
        }

        pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (pipeline)
        {
            previousRenderScale = pipeline.renderScale;
            previousUpscalingFilter = pipeline.upscalingFilter;
            pipeline.renderScale = sceneRenderScale;
            pipeline.upscalingFilter = UpscalingFilterSelection.Linear;
        }
    }

    private void PublishStreetLighting()
    {
        Shader.SetGlobalTexture(StreetLightMap, streetLighting ? streetLighting : Texture2D.blackTexture);
        Shader.SetGlobalFloat(HasStreetLighting, streetLighting ? 1f : 0f);
        Shader.SetGlobalVector("_OD_TunnelBounds", tunnelBounds);
        Shader.SetGlobalVector("_OD_TunnelRamps", tunnelRamps);
        Shader.SetGlobalVector("_OD_TunnelRoad", tunnelRoad);
        Shader.SetGlobalVector("_OD_TunnelReturn", tunnelReturn);
    }

    private void LateUpdate()
    {
        for (int i = 0; i < carPositions.Length; i++)
        {
            Transform car = i < raceCars.Length ? raceCars[i] : null;
            carPositions[i] = car ? (Vector4)car.position : Vector4.zero;
            carPositions[i].w = car ? 1f : 0f;
            carForwards[i] = car ? (Vector4)car.forward : Vector4.zero;
            carForwards[i].w = drivers[i] ? drivers[i].BrakeInput : 0f;
        }

        Shader.SetGlobalVectorArray(CarPositions, carPositions);
        Shader.SetGlobalVectorArray(CarForwards, carForwards);
    }

    private void OnDisable()
    {
        Shader.SetGlobalFloat(HasStreetLighting, 0f);
        Shader.SetGlobalTexture(StreetLightMap, Texture2D.blackTexture);
        Shader.SetGlobalVector("_OD_TunnelBounds", Vector4.zero);
        System.Array.Clear(carPositions, 0, carPositions.Length);
        Shader.SetGlobalVectorArray(CarPositions, carPositions);

        if (pipeline)
        {
            if (Mathf.Approximately(pipeline.renderScale, sceneRenderScale))
                pipeline.renderScale = previousRenderScale;
            if (pipeline.upscalingFilter == UpscalingFilterSelection.Linear)
                pipeline.upscalingFilter = previousUpscalingFilter;
        }
        pipeline = null;
    }
}

