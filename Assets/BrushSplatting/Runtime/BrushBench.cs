using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Collections.Generic;
using UnityEngine;
using System.Runtime.InteropServices;
using UnityEngine.SceneManagement;
using Stopwatch=System.Diagnostics.Stopwatch;

namespace BrushSplatting
{
    // Opt-in verification path. Regular play never reads pixels or forces GPU synchronization.
    public sealed class BrushBench : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Entry()
        {
            if(Application.isEditor || !Environment.GetCommandLineArgs().Contains("-brushBench"))return;
            var go=new GameObject("Brush validation");
            DontDestroyOnLoad(go);go.AddComponent<BrushBench>();
        }
        static readonly string[] Names={"Source","Optimized","PixelSampling","NoEarlyOut","NoBins","Motion","PreviousRange","Dense","Unguided"};
        [DllImport("BrushClock")]static extern IntPtr setupClock(IntPtr texture);
        [DllImport("BrushClock")]static extern void resetClock();
        [DllImport("BrushClock")]static extern int clockStatus();
        [DllImport("BrushClock")]static extern double readClock(int frame,int metric);
        [DllImport("BrushClock")]static extern void releaseClock();
        static IntPtr timer;
        static bool measuring;
        internal static void Mark(UnityEngine.Rendering.CommandBuffer cmd,int mark)
        {
            if(measuring)cmd.IssuePluginEvent(timer,mark);
        }
        static readonly CultureInfo En=CultureInfo.InvariantCulture;
        string folder;
        int errors;
        void OnEnable()=>Application.logMessageReceived+=Error;
        void OnDisable()=>Application.logMessageReceived-=Error;
        void Error(string message,string trace,LogType kind)
        {
            if(kind==LogType.Error || kind==LogType.Exception || kind==LogType.Assert)errors++;
        }
        RenderTexture target;
        void Save(string name)
        {
            var old=RenderTexture.active;
            RenderTexture.active=target;
            var image=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
            image.ReadPixels(new Rect(0,0,image.width,image.height),0,0,false);
            File.WriteAllBytes(Path.Combine(folder,name+".png"),image.EncodeToPNG());
            Destroy(image);
            RenderTexture.active=old;
        }
        static double P(List<double> a,double t)
        {
            a.Sort();return a.Count==0? -1:a[Mathf.Clamp((int)Math.Ceiling(a.Count*t)-1,0,a.Count-1)];
        }
        IEnumerator Start()
        {
            QualitySettings.vSyncCount=0;Application.targetFrameRate=-1;
            Application.runInBackground=true;
            bool presets=Environment.GetCommandLineArgs().Contains("-brushPresetBench");
            folder=Path.GetFullPath(Path.Combine(Application.dataPath,presets?"../PresetMeasurements":"../Measurements"));
            Directory.CreateDirectory(folder);
            var output=Path.Combine(folder,"frames.csv");
            File.WriteAllText(output,"scene,path,width,height,candidates,N,mean_wall_ms,p50_wall_ms,p95_wall_ms,p50_frame_gpu_ms,p95_frame_gpu_ms,N_brush_gpu,p50_brush_ms,p95_brush_ms,field_ms,generate_ms,tiles_ms,finish_ms\n");
            var info=SystemInfo.graphicsDeviceName+" / "+SystemInfo.graphicsDeviceType+" / "+Application.unityVersion;
            File.WriteAllText(Path.Combine(folder,"device.txt"),info);
            if(SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Direct3D11 ||
                !File.Exists(Path.Combine(Application.dataPath,"../BrushClock.dll")))
            {Debug.LogError("Verification needs DX11 and Tools/build-clock.cmd before player build.");Application.Quit(3);yield break;}
            target=new RenderTexture(1920,1080,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            target.Create();
            timer=setupClock(target.GetNativeTexturePtr());
            if(timer==IntPtr.Zero){Debug.LogError("DX11 timestamp queries unavailable");Application.Quit(4);yield break;}
            for(int scene=0;scene<4;scene++)
            {
                if(scene!=0)yield return SceneManager.LoadSceneAsync(scene);
                var camera=Camera.main;
                camera.enabled=false;
                camera.targetTexture=target;
                for(int frame=0;frame<30;frame++){camera.Render();yield return null;}
                var name=SceneManager.GetActiveScene().name;
                var preview=camera.GetComponent<StudioPreview>();
                var feature=BrushSplatFeature.Current;
                if(!feature || BrushSplatFeature.LastRenderFrame<Time.frameCount-3)
                {
                    Debug.LogError("No active deferred brush pass: "+feature+" | "+UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline+" frame "+Time.frameCount+" last "+BrushSplatFeature.LastRenderFrame);Application.Quit(2);yield break;
                }
                var cfg=feature.settings;
                var palette=camera.GetComponent<BrushPalette>();
                var guides=camera.GetComponent<BrushGuides>();
                float influence=guides?guides.influence:0;
                float size=palette?palette.size:cfg.size,range=cfg.sizeRange;
                int samples=presets?feature.PresetCount+1:Names.Length;
                for(int test=0;test<samples;test++)
                {
                    int path=presets?Math.Min(1,test):test;
                    cfg.preset=presets?Math.Max(0,test-1):0;
                    string variant=presets && path>0?"Preset"+cfg.preset:Names[path];
                    bool motion=path==5;
                    if(guides)guides.influence=path==8?0:influence;
                    cfg.view=path==0?BrushView.Source:BrushView.Painting;
                    cfg.path=(BrushPath)(path==0||path>=5?0:path-1);
                    cfg.sizeRange=path==6?0:range;
                    if(palette)palette.size=path==7?.60f:size;
                    else cfg.size=path==7?.60f:size;
                    preview.Pose(0);
                    cfg.persistence=0;
                    for(int i=0;i<6;i++){camera.Render();yield return null;}
                    Save(name+"-"+variant);
                    if(presets && path>0)
                    {
                        cfg.path=BrushPath.NoBins;camera.Render();
                        Save(name+"-"+variant+"-Reference");
                        cfg.path=BrushPath.Optimized;
                    }
                    yield return null;
                    cfg.persistence=.67f;
                    for(int i=0;i<65;i++)
                    {
                        if(motion)preview.Pose((i-65)/60f);
                        camera.Render();yield return null;
                    }
                    const int count=240;
                    var times=Enumerable.Range(0,7).Select(i=>new List<double>(count)).ToArray();
                    resetClock();
                    GL.IssuePluginEvent(timer,path==0?8:9);
                    measuring=true;
                    long stamp=Stopwatch.GetTimestamp(),begin=stamp;
                    for(int i=0;i<count;i++)
                    {
                        if(motion)preview.Pose(i/60f);
                        GL.IssuePluginEvent(timer,0);
                        camera.Render();
                        GL.IssuePluginEvent(timer,6);
                        yield return null;
                        long now=Stopwatch.GetTimestamp();
                        times[0].Add((now-stamp)*1000.0/Stopwatch.Frequency);stamp=now;
                    }
                    measuring=false;
                    GL.IssuePluginEvent(timer,10);
                    float until=Time.realtimeSinceStartup+20;
                    while(clockStatus()==0 && Time.realtimeSinceStartup<until)yield return null;
                    if(clockStatus()!=1){Debug.LogError("Invalid GPU timestamp batch "+clockStatus());Application.Quit(5);yield break;}
                    for(int i=0;i<count;i++)for(int j=0;j<6;j++)
                    {
                        double ms=readClock(i,j);
                        if(ms>0)times[j+1].Add(ms);
                    }
                    double avg=(stamp-begin)*1000.0/(Stopwatch.Frequency*count);
                    string row=name+","+variant+","+target.width+","+target.height+","+
                        (path==0?0:BrushSplatFeature.LastStrokeCapacity)+","+count+","+
                        string.Join(",",new[]{avg,P(times[0],.5),P(times[0],.95),P(times[1],.5),P(times[1],.95),
                        times[2].Count,P(times[2],.5),P(times[2],.95),P(times[3],.5),P(times[4],.5),P(times[5],.5),P(times[6],.5)}
                        .Select(t=>t.ToString("F5",En)));
                    File.AppendAllText(output,row+"\n");Debug.Log(row);
                    if(motion){Save(name+"-InMotion");yield return null;}
                }
                cfg.preset=0;
                if(guides)guides.influence=influence;
                if(presets)continue;
                cfg.sizeRange=range;cfg.size=size;
                // Exercise non-aligned edge tiles at the minimum pitch outside the timed section.
                target.Release();target.width=1365;target.height=769;target.Create();
                if(palette)palette.size=.60f;else cfg.size=.60f;
                cfg.persistence=0;
                foreach(var path in new[]{BrushPath.Optimized,BrushPath.NoBins})
                {
                    cfg.path=path;camera.Render();yield return null;Save(name+"-Odd"+path);
                }
                cfg.path=BrushPath.Optimized;
                if(palette)palette.size=size;else cfg.size=size;
                target.Release();target.width=1920;target.height=1080;target.Create();
                preview.Pose(0);
            }
            releaseClock();target.Release();
            File.WriteAllText(Path.Combine(folder,"complete.txt"),"Errors="+errors+" "+DateTime.UtcNow.ToString("O"));
            Application.Quit(errors>0?1:0);
        }
    }
}
