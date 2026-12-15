using System;
using System.Linq;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Build.Reporting;
using Object = UnityEngine.Object;

namespace BrushSplatting.Editor
{
    public static class BrushSetup
    {
        internal const string Dir="Assets/BrushSplatting/";
        public const string ScenePath=Dir+"Demo/StillLife.unity";
        const string RendererPath=Dir+"Settings/BrushDeferred.asset";
        const string PipelinePath=Dir+"Settings/BrushPipeline.asset";
        const string AtlasPath=Dir+"Settings/Filbert64.asset";
        static T Load<T>(string path) where T:Object => AssetDatabase.LoadAssetAtPath<T>(path);

        // Original bristle profiles. RGB = relief, mask, pigment grain. Border for mip footprints.
        [MenuItem("Brush Splatting/Regenerate brush atlas")]
        public static void Atlas()
        {
            var tex=Load<Texture2D>(AtlasPath);
            bool fresh=!tex;
            if(fresh)tex=new Texture2D(1024,512,TextureFormat.RGBA32,true,true){name="Filbert64",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Trilinear};
            var pixels=new Color32[1024*512];
            float Smooth(float a,float b,float x)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,x));
            var rand=new System.Random(7917);
            float R()=> (float)rand.NextDouble();
            for(int k=0;k<64;k++)
            {
                float y0=R()*180,x0=R()*130,bend=(R()-.5f)*.62f, taper=R()*.25f;
                float tilt=(R()-.5f)*.48f, split=R()*.45f, length=.77f+R()*.13f;
                for(int y=0;y<64;y++)
                for(int x=0;x<128;x++)
                {
                    float u=(x+.5f)/64-1,v=(y+.5f)/32-1;
                    float t=v+bend*(u*u-.36f)+tilt*u*.27f;
                    float fine=Mathf.PerlinNoise(x0+u*.71f,y0+t*25);
                    float body=Mathf.PerlinNoise(x0+u*1.35f,t*7+y0);
                    float load=Mathf.PerlinNoise(x0+u*3,t*4+y0);
                    float end=length-Mathf.Abs(u+tilt*t*.46f+(body-.5f)*.27f+(fine-.5f)*.21f)
                        -.12f*t*t;
                    float side=.88f-Mathf.Abs(t)-u*u*(.13f+taper)+(body-.5f)*.27f;
                    float mask=Smooth(-.04f,.08f,Mathf.Min(side,end))*Smooth(1,.89f,Mathf.Max(Mathf.Abs(u),Mathf.Abs(v)));
                    float grain=Smooth(.04f,.41f,fine*.64f+load*.36f);
                    float h=mask*(.26f+fine*.46f+body*.17f+load*.16f);
                    mask*=Mathf.Lerp(1-split,1,grain);
                    pixels[(k/8*64+y)*1024+k%8*128+x]=new Color(h,mask,fine,1);
                }
            }
            tex.SetPixels32(pixels);tex.Apply(true);
            if(fresh) AssetDatabase.CreateAsset(tex,AtlasPath);
            EditorUtility.SetDirty(tex);AssetDatabase.SaveAssets();
        }

        [MenuItem("Brush Splatting/Set up deferred pipeline")]
        public static void Install()
        {
            if(!Load<Texture2D>(AtlasPath)) Atlas();
            var renderer=Load<UniversalRendererData>(RendererPath);
            if(!renderer)
            {
                renderer=ScriptableObject.CreateInstance<UniversalRendererData>();
                renderer.postProcessData=Load<PostProcessData>("Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset");
                AssetDatabase.CreateAsset(renderer,RendererPath);
                ResourceReloader.ReloadAllNullIn(renderer,UniversalRenderPipelineAsset.packagePath);
            }
            renderer.renderingMode=RenderingMode.Deferred;
            renderer.accurateGbufferNormals=false;
            renderer.intermediateTextureMode=IntermediateTextureMode.Always;
            var feature=renderer.rendererFeatures.OfType<BrushSplatFeature>().FirstOrDefault();
            if (!feature)
            {
                feature=ScriptableObject.CreateInstance<BrushSplatFeature>();
                feature.name="Brush Splatting";
                AssetDatabase.AddObjectToAsset(feature,renderer);
                renderer.rendererFeatures.Add(feature);
            }
            feature.program=Load<ComputeShader>(Dir+"Shaders/Brush.compute");
            feature.present=Load<Shader>(Dir+"Shaders/Present.shader");
            feature.atlas=Load<Texture2D>(AtlasPath);
            if(!feature.program || !feature.atlas || !feature.present)throw new InvalidOperationException("Missing brush resources");
            var so=new SerializedObject(renderer);
            var map=so.FindProperty("m_RendererFeatureMap");
            map.arraySize=renderer.rendererFeatures.Count;
            for(int i=0;i<map.arraySize;i++)
            {
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(renderer.rendererFeatures[i],out string _,out long fileId);
                map.GetArrayElementAtIndex(i).longValue=fileId;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            feature.Create();
            EditorUtility.SetDirty(feature);EditorUtility.SetDirty(renderer);
            var pipeline=Load<UniversalRenderPipelineAsset>(PipelinePath);
            if (!pipeline)
            {
                pipeline=UniversalRenderPipelineAsset.Create(renderer);
                AssetDatabase.CreateAsset(pipeline,PipelinePath);
            }
            pipeline.msaaSampleCount=1;
            pipeline.supportsHDR=true;
            pipeline.supportsCameraDepthTexture=true;
            pipeline.shadowDistance=65;
            EditorUtility.SetDirty(pipeline);
            GraphicsSettings.defaultRenderPipeline=pipeline;
            QualitySettings.renderPipeline=pipeline;
            AssetDatabase.SaveAssets();
            Debug.Log("Brush Splatting | "+renderer.renderingMode+" | "+GraphicsSettings.currentRenderPipeline.name);
        }
        [MenuItem("Brush Splatting/Select renderer settings")]
        public static void SelectRenderer()=>Selection.activeObject=Load<UniversalRendererData>(RendererPath);

        [MenuItem("Brush Splatting/Build verification player")]
        static void Build()=>EditorApplication.update+=Next;
        static void Next(){ EditorApplication.update-=Next; BuildPlayer(); }
        public static void BuildPlayer()
        {
            var dir=Path.GetFullPath("Build/Windows");
            Directory.CreateDirectory(dir);
            PlayerSettings.enableFrameTimingStats=true;
            var result=BuildPipeline.BuildPlayer(new BuildPlayerOptions{
                scenes=new[]{ScenePath,Studio.PrimitivesPath,Studio.Crossing,Pyramid.Path},locationPathName=Path.Combine(dir,"BrushSplatting.exe"),
                target=BuildTarget.StandaloneWindows64,options=BuildOptions.Development});
            if(File.Exists("Tools/BrushClock.dll"))File.Copy("Tools/BrushClock.dll",Path.Combine(dir,"BrushClock.dll"),true);
            File.WriteAllText(Path.Combine(dir,"status.txt"),result.summary.result.ToString()+" "+DateTime.UtcNow.ToString("O"));
            if(result.summary.result!=BuildResult.Succeeded)Debug.LogError(result.summary.result);
        }
    }
}


