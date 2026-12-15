using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.Experimental.Rendering;

namespace BrushSplatting
{
    public enum BrushView { Painting, Source, Edges, Direction, Radius, Coverage, Relief, TileLoad, Split, Guides }
    public enum BrushPath { Optimized, PixelSampling, NoEarlyOut, NoBins }

    [Serializable]
    public class BrushSettings
    {
        [Min(0),Tooltip("0 = original filbert. Use Brush Splatting > Brush presets to compare.")]
        public int preset;
        [Range(0,1)] public float strength = 1;
        [Range(.55f, 3)] public float size = 1.88f;
        [Tooltip("Separates fine contour work from broad underlying marks. Zero restores the original distribution.")]
        [Range(0,1)] public float sizeRange = .76f;
        [Tooltip("Trade small disconnected marks for longer continuous passages.")]
        [Range(0,1)] public float simplify = .7f;
        [Range(0,1)] public float detail = .44f;
        [Range(0,1)] public float curl = .42f;
        [Range(0,1)] public float drag = .48f;
        [Range(0,1)] public float variation = .76f;
        [Range(.25f,2)] public float chroma = .80f;
        [Range(-2,1)] public float exposure = -.65f;
        [Range(0,2)] public float relief = .8f;
        [Range(0,1)] public float canvas = .22f;
        [Range(0,.92f)] public float persistence = .67f;
        [Range(0,1)] public float split = .5f;
        public int seed = 119;
        public BrushView view;
        [Tooltip("Diagnostic paths for GPU comparisons. Keep Optimized for normal use.")]
        public BrushPath path;
    }

    // Runs after the scene lighting and transparency passes, before the URP color grade.
    public sealed class BrushSplatFeature : ScriptableRendererFeature
    {
        public ComputeShader program;
        public Shader present;
        public Texture2D atlas;
        public BrushPreset[] presets=Array.Empty<BrushPreset>();
        public int PresetCount=>1+(presets?.Length??0);
        public BrushPreset PresetAt(int index)=>index>0 && index<PresetCount?presets[index-1]:null;
        public string PresetName(int index,bool chinese=false)
        {
            var p=PresetAt(index);
            return p?(chinese?p.title:p.label):(chinese?"经典榛形":"Filbert");
        }
        public BrushSettings settings = new BrushSettings();
        public bool sceneView = true;
        public static BrushSplatFeature Current { get; private set; }
        public static readonly UnityEngine.Profiling.CustomSampler[] Timers={
            UnityEngine.Profiling.CustomSampler.Create("Brush.Total",true),
            UnityEngine.Profiling.CustomSampler.Create("Brush.Field",true),
            UnityEngine.Profiling.CustomSampler.Create("Brush.Generate",true),
            UnityEngine.Profiling.CustomSampler.Create("Brush.Tiles",true),
            UnityEngine.Profiling.CustomSampler.Create("Brush.Finish",true)
        };
        public static int LastStrokeCapacity {get;private set;}
        public static int LastRenderFrame {get;private set;}
        public static bool HistoryApplied {get;private set;}
        SplatPass pass;
        public override void Create()
        {
            pass?.Release();
            pass = null;
            if (program && present && atlas && SystemInfo.supportsComputeShaders)
                pass = new SplatPass(this);
            Current = this;
        }
        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData data)
        {
            CameraData cd = data.cameraData;
            var active=cd.camera.TryGetComponent<GalleryFlow>(out var flow)&&flow.isActiveAndEnabled?flow.paint:settings;
            if (pass == null || cd.renderType != CameraRenderType.Base ||
                (cd.cameraType != CameraType.Game && !(cd.isSceneViewCamera && sceneView)) ||
                cd.cameraTargetDescriptor.dimension != TextureDimension.Tex2D ||
                cd.cameraTargetDescriptor.msaaSamples != 1 || cd.cameraTargetDescriptor.useDynamicScale ||
                active.strength <= 0 || active.view == BrushView.Source) return;
            renderer.EnqueuePass(pass);
        }
        protected override void Dispose(bool disposing)
        {
            pass?.Release(); pass = null;
            if (Current == this) Current = null;
        }

        sealed class SplatPass : ScriptableRenderPass
        {
            readonly BrushSplatFeature owner;
            readonly ComputeShader cs;
            readonly Material present;
            readonly int analyze, spread, settle, clear, generate, raster, finish;
            readonly int[] variants = new int[4];
            readonly Dictionary<int, CameraHistory> history = new Dictionary<int, CameraHistory>();
            readonly List<int> stale = new List<int>();
            readonly Vector4[] grids = new Vector4[3];
            GraphicsBuffer strokes, bins;
            RTHandle fieldA,fieldB,paint;
            static readonly int[] passes = {0,1,2};
            sealed class CameraHistory
            {
                public RTHandle previous, current, field;
                public int last = -100;
                public int mode, seed;
                public Camera camera;
                public Matrix4x4 projection;
                public Quaternion orientation;
                public Vector3 position;
                public void Free(){ previous?.Release(); current?.Release();field?.Release(); }
            }

            public SplatPass(BrushSplatFeature f)
            {
                owner=f; cs=f.program;
                present=CoreUtils.CreateEngineMaterial(f.present);
                analyze=cs.FindKernel("Analyze"); spread=cs.FindKernel("Spread");
                settle=cs.FindKernel("Settle");
                clear=cs.FindKernel("ClearBins"); generate=cs.FindKernel("Generate");
                raster=cs.FindKernel("Raster");
                variants[0]=raster;
                variants[1]=cs.FindKernel("PixelReference");
                variants[2]=cs.FindKernel("AllLayers");
                variants[3]=cs.FindKernel("GridReference");
                finish=cs.FindKernel("ResolvePaint");
                renderPassEvent=RenderPassEvent.BeforeRenderingPostProcessing;
                ConfigureInput(ScriptableRenderPassInput.Depth | 
                               ScriptableRenderPassInput.Motion);
            }
            public void Release()
            {
                CoreUtils.Destroy(present);
                fieldA?.Release(); fieldB?.Release(); paint?.Release();
                strokes?.Dispose(); bins?.Dispose();
                foreach(var item in history.Values) item.Free();
                history.Clear();
            }
            static void Ensure(ref GraphicsBuffer b, int count, int stride, string label)
            {
                if (b!=null && b.count>=count) return;
                b?.Dispose();
                b=new GraphicsBuffer(GraphicsBuffer.Target.Structured, count, stride){name=label};
            }
            static bool Make(ref RTHandle rt, RenderTextureDescriptor d, string name)
            {
                // URP compares names as well as descriptors. Keep the physical texture's name
                // across ping-pong swaps or both history targets get reallocated every frame.
                return RenderingUtils.ReAllocateIfNeeded(ref rt,d,FilterMode.Bilinear,TextureWrapMode.Clamp,name:rt?.name??name);
            }
            static int Div(int n,int d)=> (n+d-1)/d;
            public override void Execute(ScriptableRenderContext context, ref RenderingData data)
            {
                ref var cd=ref data.cameraData;
                if (!(cd.renderer is UniversalRenderer ur) ||
                    !ur.TryGetBrushInputs(out var depth,out var normals,out var velocity)) return;
                var camera=cd.camera;
                bool art=camera.TryGetComponent<GalleryFlow>(out var flow) && flow.isActiveAndEnabled;
                var cfg=art?flow.paint:owner.settings;
                bool local=camera.TryGetComponent<BrushPalette>(out var palette) && palette.isActiveAndEnabled;
                float relief=local?palette.relief:cfg.relief;
                float canvas=local?palette.canvas:cfg.canvas;
                var pen=owner.PresetAt(cfg.preset);
                if(pen && !pen.atlas)pen=null;
                float simplify=cfg.simplify,sizeSpread=cfg.sizeRange,size=local?palette.size:cfg.size;
                float curl=local?palette.curl:cfg.curl,drag=cfg.drag,variation=local?palette.variation:cfg.variation;
                if(pen)
                {
                    size*=pen.spacing;
                    simplify=Mathf.Clamp01(simplify+pen.simplifyOffset);
                    sizeSpread=Mathf.Clamp01(sizeSpread*pen.rangeScale);
                    curl=Mathf.Clamp01(curl*pen.jitterScale);
                    drag=Mathf.Clamp01(drag*pen.dragScale);
                    variation=Mathf.Clamp01(variation*pen.variationScale);
                    relief=Mathf.Min(2,relief*pen.reliefScale);
                    canvas=Mathf.Clamp01(canvas*pen.canvasScale);
                }
                var desc=cd.cameraTargetDescriptor;
                int w=desc.width,h=desc.height,tx=Div(w,16),ty=Div(h,16);
                int fw=Div(w,2),fh=Div(h,2);
                int id=camera.GetInstanceID();
                int frame=Time.frameCount;
                stale.Clear();
                foreach(var kv in history)
                    if (!kv.Value.camera || frame-kv.Value.last>240) stale.Add(kv.Key);
                foreach(int key in stale){history[key].Free();history.Remove(key);}
                if (!history.TryGetValue(id,out var hist))
                    history.Add(id,hist=new CameraHistory{camera=camera});
                desc.depthBufferBits=0; desc.msaaSamples=1;desc.bindMS=false;
                desc.graphicsFormat=GraphicsFormat.R16G16B16A16_SFloat;
                desc.enableRandomWrite=true;desc.useMipMap=false;desc.autoGenerateMips=false;
                desc.memoryless=RenderTextureMemoryless.None;
                bool reset=Make(ref hist.previous,desc,"Brush.HistoryA");
                reset|=Make(ref hist.current,desc,"Brush.HistoryB");
                Make(ref paint,desc,"Brush.Pigment");
                desc.width=fw;desc.height=fh;
                Make(ref fieldA,desc,"Brush.TensorA");
                Make(ref fieldB,desc,"Brush.TensorB");
                if(art)reset|=Make(ref hist.field,desc,"Brush.PreviousTensor");
                int pitch=Mathf.Max(4,Mathf.RoundToInt(5.25f*size*h/1080f));
                int count=0;
                foreach (int layer in passes)
                {
                    float spacing=layer==0?(.72f+.18f*simplify):(layer==1?2.05f:5.85f);
                    int step=Mathf.Max(4,Mathf.RoundToInt(pitch*Mathf.Lerp(1<<layer,spacing,sizeSpread)));
                    int nx=Div(w,step),ny=Div(h,step);
                    grids[layer]=new Vector4(nx,ny,step,count);
                    count+=nx*ny;
                }
                LastStrokeCapacity=count;
                LastRenderFrame=frame;
                Ensure(ref strokes,count,48,"Brush.Strokes");
                Ensure(ref bins,tx*ty*12,4,"Brush.TileBits");
                int mode=(int)cfg.view*8+(int)cfg.path+128*cfg.preset;
                bool temporal=!reset && hist.last==frame-1 && hist.mode==mode &&
                    hist.seed==cfg.seed && hist.projection==camera.nonJitteredProjectionMatrix &&
                    Quaternion.Angle(camera.transform.rotation,hist.orientation)<16f &&
                    (camera.transform.position-hist.position).sqrMagnitude<16f &&
                    (cfg.view==BrushView.Painting || cfg.view==BrushView.Split) && Application.isPlaying;
                HistoryApplied=temporal && cfg.persistence>0;
                hist.last=frame;hist.mode=mode;hist.seed=cfg.seed;
                hist.orientation=camera.transform.rotation;hist.position=camera.transform.position;
                hist.projection=camera.nonJitteredProjectionMatrix;

                var cmd=CommandBufferPool.Get();
                var src=cd.renderer.cameraColorTargetHandle;
                BrushBench.Mark(cmd,1);
                cmd.BeginSample(Timers[0]);
                cmd.SetComputeVectorParam(cs,"_Size",new Vector4(w,h,1f/w,1f/h));
                cmd.SetComputeVectorParam(cs,"_Layout",new Vector4(tx,ty,fw,fh));
                cmd.SetComputeVectorArrayParam(cs,"_Grid",grids);
                cmd.SetComputeVectorParam(cs,"_Mark",new Vector4(cfg.detail,curl,drag,variation));
                cmd.SetComputeVectorParam(cs,"_Nib",pen?new Vector4(pen.length,pen.width,pen.pressure,pen.crossingAngle*Mathf.Deg2Rad):new Vector4(1,1,1,0));
                cmd.SetComputeFloatParam(cs,"_Grain",pen?pen.grainScale:1);
                bool guided=camera.TryGetComponent<BrushGuides>(out var guides) && guides.isActiveAndEnabled && guides.influence>0;
                Texture guide=guided?guides.Field():Texture2D.blackTexture;
                cmd.SetComputeTextureParam(cs,generate,"_Vectors",guide);
                cmd.SetComputeTextureParam(cs,finish,"_Vectors",guide);
                cmd.SetComputeVectorParam(cs,"_Current",art?new Vector4(flow.Phase,flow.current,temporal?flow.damping:0,1):Vector4.zero);
                cmd.SetComputeVectorParam(cs,"_Guide",guided?new Vector4(w/(float)h/guides.referenceAspect,guides.influence,guides.protectEdges,guides.sweep):Vector4.zero);
                cmd.SetComputeFloatParam(cs,"_Simplify",simplify);
                cmd.SetComputeVectorParam(cs,"_Look",new Vector4(local?palette.chroma:cfg.chroma,sizeSpread,canvas,cfg.strength));
                cmd.SetComputeVectorParam(cs,"_Frame",new Vector4(temporal?cfg.persistence:0,cfg.split,cfg.seed,(int)cfg.view));
                cmd.SetComputeFloatParam(cs,"_Exposure",Mathf.Pow(2,local?palette.exposure:cfg.exposure));
                cmd.SetComputeIntParam(cs,"_StrokeCount",count);
                cmd.SetComputeIntParam(cs,"_Path",(int)cfg.path);
                cmd.BeginSample(Timers[1]);
                cmd.SetComputeTextureParam(cs,analyze,"_Lit",src.nameID);
                cmd.SetComputeTextureParam(cs,analyze,"_Depth",depth.nameID);
                cmd.SetComputeTextureParam(cs,analyze,"_Normals",normals.nameID);
                cmd.SetComputeTextureParam(cs,analyze,"_OutField",fieldA.nameID);
                int gx=Div(fw,8),gy=Div(fh,8);
                cmd.DispatchCompute(cs,analyze,gx,gy,1);
                for(int i=0;i<5;++i)
                {
                    cmd.SetComputeIntParam(cs,"_Step",(1<<(i+1))-1);
                    cmd.SetComputeTextureParam(cs,spread,"_Field",fieldA.nameID);
                    cmd.SetComputeTextureParam(cs,spread,"_OutField",fieldB.nameID);
                    cmd.DispatchCompute(cs,spread,gx,gy,1);
                    (fieldA,fieldB)=(fieldB,fieldA);
                }
                if(art)
                {
                    cmd.SetComputeTextureParam(cs,settle,"_Field",fieldA.nameID);
                    cmd.SetComputeTextureParam(cs,settle,"_OldTensor",hist.field.nameID);
                    cmd.SetComputeTextureParam(cs,settle,"_OutField",fieldB.nameID);
                    cmd.DispatchCompute(cs,settle,gx,gy,1);
                    cmd.CopyTexture(fieldB.nameID,hist.field.nameID);
                    (fieldA,fieldB)=(fieldB,fieldA);
                }
                cmd.EndSample(Timers[1]);
                BrushBench.Mark(cmd,2);

                cmd.BeginSample(Timers[2]);
                cmd.SetComputeBufferParam(cs,clear,"_Bits",bins);
                cmd.DispatchCompute(cs,clear,Div(tx*ty*12,128),1,1);
                cmd.SetComputeBufferParam(cs,generate,"_Bits",bins);
                cmd.SetComputeBufferParam(cs,generate,"_OutStrokes",strokes);
                cmd.SetComputeTextureParam(cs,generate,"_Lit",src.nameID);
                cmd.SetComputeTextureParam(cs,generate,"_Depth",depth.nameID);
                cmd.SetComputeTextureParam(cs,generate,"_Field",fieldA.nameID);
                cmd.DispatchCompute(cs,generate,Div(count,128),1,1);
                cmd.EndSample(Timers[2]);
                BrushBench.Mark(cmd,3);

                int kernel=variants[(int)cfg.path];
                cmd.BeginSample(Timers[3]);
                cmd.SetComputeBufferParam(cs,kernel,"_Strokes",strokes);
                if(cfg.path!=BrushPath.NoBins)cmd.SetComputeBufferParam(cs,kernel,"_TileBits",bins);
                cmd.SetComputeTextureParam(cs,kernel,"_Lit",src.nameID);
                cmd.SetComputeTextureParam(cs,kernel,"_Atlas",pen?pen.atlas:owner.atlas);
                cmd.SetComputeTextureParam(cs,kernel,"_PaintOut",paint.nameID);
                cmd.DispatchCompute(cs,kernel,tx,ty,1);
                cmd.EndSample(Timers[3]);
                BrushBench.Mark(cmd,4);

                cmd.BeginSample(Timers[4]);
                cmd.SetComputeTextureParam(cs,finish,"_Pigment",paint.nameID);
                cmd.SetComputeTextureParam(cs,finish,"_Field",fieldA.nameID);
                cmd.SetComputeTextureParam(cs,finish,"_Lit",src.nameID);
                cmd.SetComputeTextureParam(cs,finish,"_Depth",depth.nameID);
                cmd.SetComputeTextureParam(cs,finish,"_Velocity",velocity.nameID);
                cmd.SetComputeTextureParam(cs,finish,"_Previous",hist.previous.nameID);
                cmd.SetComputeTextureParam(cs,finish,"_Final",hist.current.nameID);
                cmd.DispatchCompute(cs,finish,Div(w,8),Div(h,8),1);
                cmd.SetGlobalTexture("_BrushRelief",paint.nameID);
                
                cmd.SetGlobalVector("_BrushStyle",new Vector4(relief,canvas,cfg.strength,cfg.split));
                cmd.SetGlobalInt("_BrushDebug",(int)cfg.view);
                Blitter.BlitCameraTexture(cmd,hist.current,src,RenderBufferLoadAction.Load,RenderBufferStoreAction.Store,present,0);
                cmd.EndSample(Timers[4]);
                BrushBench.Mark(cmd,5);
                cmd.EndSample(Timers[0]);
                (hist.current,hist.previous)=(hist.previous,hist.current);
                context.ExecuteCommandBuffer(cmd);
                CommandBufferPool.Release(cmd);
            }
        }
    }
}




