using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using static UnityEngine.Mathf;
using static BrushSplatting.Editor.BrushSetup;
namespace BrushSplatting.Editor
{
    public static class Pyramid
    {
        const string Root=Dir+"Demo/Pyramid/";
        public const string Path=Dir+"Demo/Pyramid.unity";
        [MenuItem("Brush Splatting/Pyramid of skulls")]
        public static void Show()
        {
            if(SceneManager.GetActiveScene().isDirty)throw new System.Exception("Save current scene first.");
            if(!File.Exists(Path))Build();
            else if(SceneManager.GetActiveScene().path!=Path)EditorSceneManager.OpenScene(Path);
            var sv=SceneView.lastActiveSceneView;
            if(sv)sv.LookAt(Vector3.zero,Quaternion.identity,3.7f,true,true);
        }
#pragma warning disable CS0649
        [System.Serializable] class Model
        {
            public Vector3[] positions,normals;
            public Vector2[] uv;
            public int[] triangles;
        }
#pragma warning restore CS0649
        static T Store<T>(T obj,string name) where T:Object
        {
            var path=Root+name+(obj is Material?".mat":".asset");
            obj.name=name;
            var old=AssetDatabase.LoadAssetAtPath<T>(path);
            if(!old){AssetDatabase.CreateAsset(obj,path);return obj;}
            EditorUtility.CopySerialized(obj,old);
            Object.DestroyImmediate(obj);EditorUtility.SetDirty(old);return old;
        }
        static Color Hex(string value){ColorUtility.TryParseHtmlString("#"+value,out var c);return c;}
        static Material Surface(string title,int size,System.Func<float,float,Color> rgb,float gloss=.08f)
        {
            var map=new Texture2D(size,size,TextureFormat.RGBA32,true,false){wrapMode=TextureWrapMode.Clamp};
            var colors=new Color32[size*size];
            for(int y=0;y<size;y++)for(int x=0;x<size;x++)
                colors[x+y*size]=rgb((float)x/(size-1),(float)y/(size-1));
            map.SetPixels32(colors);map.Apply();
            var m=new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.SetTexture("_BaseMap",Store(map,title+" pigment"));
            m.SetFloat("_Smoothness",gloss);
            m.SetFloat("_SpecularHighlights",0);m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            return Store(m,title);
        }
        static Transform Thing(string title,Mesh mesh,Material mat)
        {
            var go=new GameObject(title);
            go.AddComponent<MeshFilter>().sharedMesh=mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial=mat;
            return go.transform;
        }
        static Mesh Cloth(string title,System.Func<float,float,Vector3> position)
        {
            const int n=85;
            var p=new Vector3[n*n];var uv=new Vector2[n*n];var t=new int[(n-1)*(n-1)*6];
            int k=0;
            for(int j=0;j<n;j++)for(int i=0;i<n;i++)
            {
                int a=j*n+i;float u=(float)i/(n-1),v=(float)j/(n-1);
                p[a]=position(u,v);uv[a]=new Vector2(u,v);
                if(i==n-1||j==n-1)continue;
                t[k++]=a;t[k++]=a+n;t[k++]=a+1;t[k++]=a+1;t[k++]=a+n;t[k++]=a+n+1;
            }
            var m=new Mesh{vertices=p,triangles=t,uv=uv};m.RecalculateNormals();m.RecalculateBounds();
            return Store(m,title);
        }
        static float Noise(float x,float y)=>.59f*PerlinNoise(x,y)+.28f*PerlinNoise(x*3,y*3)+.13f*PerlinNoise(x*11,y*11);
        static void Light(string name,Vector3 direction,string hex,float power,bool key=false)
        {
            var l=new GameObject(name).AddComponent<Light>();
            l.type=LightType.Directional;l.intensity=power;l.color=Hex(hex);
            l.transform.forward=direction.normalized;
            l.transform.position=new Vector3(0,4,0)-l.transform.forward*3;
            if(key){l.shadows=LightShadows.Soft;l.shadowStrength=.94f;l.shadowBias=.034f;l.shadowNormalBias=.08f;RenderSettings.sun=l;}
        }
        // Regenerate only the study's own assets, after exporting Library/Bone.json.
        public static void Build()
        {
            if(SceneManager.GetActiveScene().isDirty)throw new System.Exception("Save current scene first.");
            var data=JsonUtility.FromJson<Model>(File.ReadAllText("Library/Bone.json"));
            if(!AssetDatabase.IsValidFolder(Root.TrimEnd('/')))AssetDatabase.CreateFolder(Dir+"Demo","Pyramid");
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            var camera=new GameObject("Main Camera").AddComponent<Camera>();
            camera.tag="MainCamera";camera.clearFlags=CameraClearFlags.SolidColor;
            camera.backgroundColor=Hex("151512");
            camera.transform.position=new Vector3(0,0,-10);
            camera.orthographic=true;camera.orthographicSize=2.585f;camera.nearClipPlane=.3f;camera.farClipPlane=28;
            camera.GetUniversalAdditionalCameraData().renderPostProcessing=false;
            camera.gameObject.AddComponent<StudioPreview>();
            var palette=camera.gameObject.AddComponent<BrushPalette>();palette.size=2.12f;palette.curl=.38f;
            var g=camera.gameObject.AddComponent<BrushGuides>();
            g.referenceAspect=1.25f;
            BrushGuides.Curve Arc(float x,float y,float a,float b,float c,float d,float u,float v,float radius)=>
                new BrushGuides.Curve{start=new Vector2(x,y),handleA=new Vector2(a,b),handleB=new Vector2(c,d),end=new Vector2(u,v),radius=radius};
            g.curves=new[]{
                Arc(.06f,.97f,.07f,.66f,.35f,.47f,.03f,.16f,.29f),
                Arc(.35f,.77f,.44f,.99f,.60f,.99f,.67f,.75f,.19f),
                Arc(.16f,.34f,.21f,.59f,.36f,.67f,.46f,.42f,.19f),
                Arc(.54f,.24f,.61f,.57f,.81f,.57f,.86f,.27f,.18f),
                Arc(.68f,.94f,.89f,.81f,.96f,.61f,.91f,.36f,.25f),
                Arc(.04f,.04f,.37f,.15f,.73f,.015f,.96f,.19f,.17f)
            };
            var mesh=new Mesh{vertices=data.positions,triangles=data.triangles,normals=data.normals,uv=data.uv};
            mesh.RecalculateBounds();mesh=Store(mesh,"Cranium 8k");
            Transform Skull(string name,string ivory,string patina,Vector3 position,Vector3 rotation,float scale)
            {
                Color pale=Hex(ivory),green=Hex(patina),dark=Hex("403B32");
                var mat=Surface(name,64,(u,v)=>Color.Lerp(dark,Color.Lerp(pale,green,SmoothStep(0,1,InverseLerp(.33f,.82f,v))),Pow(u,.89f)),.17f);
                var tr=Thing(name,mesh,mat);
                tr.SetPositionAndRotation(position,Quaternion.Euler(rotation));tr.localScale=Vector3.one*scale;
                return tr;
            }
            Skull("IV   ·   Charcoal","93895F","53543F",new Vector3(1.69f,.43f,1.62f),new Vector3(2,40,119),.91f);
            Skull("II   ·   Raw sienna","EA9F4B","675634",new Vector3(-1.18f,-.755f,.13f),new Vector3(6,7,22),1.02f);
            Skull("III   ·   Gold ochre","FFB659","67573D",new Vector3(1.19f,-1.184f,-.675f),new Vector3(-1,15,6),1.01f);
            Skull("I   ·   Chalk","FFEAB3","829787",new Vector3(.02f,1.13f,-.15f),new Vector3(-3,-5,-6),1.04f);
            var wall=Cloth("Curtain folds",(u,v)=>{
                float x=(u-.5f)*14,y=(v-.5f)*7;
                return new Vector3(x,y,3.65f+.074f*Sin(x*5.2f+y*1.5f)+.035f*Sin(x*9-y*.7f)+.15f*Noise(x*5,y));
            });
            Color pine=Hex("34403B"),wine=Hex("602D1A"),blue=Hex("10141C"),ash=Hex("42453A");
            Thing("Velvet",wall,Surface("Velvet",512,(u,v)=>{
                float x=(u-.5f)*14,y=(v-.5f)*7,n=Noise(x*3+15,y*1.64f+5);
                var col=Color.Lerp(blue,pine,Clamp01(x*.36f+n));
                col=Color.Lerp(col,wine,Clamp01((-x-1.95f-y*.7f+n*.83f)*.77f));
                col=Color.Lerp(col,ash,Clamp01((Abs(x)+y-3.4f)*.55f+n*.74f-.16f));
                return col*(.31f+n*.89f);
            }));
            var linen=Cloth("Linen folds",(u,v)=>{
                float x=(u-.5f)*14;
                float fold=.065f*Sin(x*5-v*3)+.048f*Sin(x*13+v*15)+.09f*Noise(x*3,v*8);
                return new Vector3(x,-3.78f+v*(2.41f+.225f*x)+fold, v*6-3.45f+fold);
            });
            var copper=Hex("A66333");var white=Hex("FFFBE8");var slate=Hex("899B9B");
            var table=Thing("Table linen",linen,Surface("Linen",512,(u,v)=>{
                float x=(u-.5f)*14,n=Noise(x*3+25,v*9);
                return Color.Lerp(copper,Color.Lerp(white,slate,Clamp01(n*1.1f+v-.91f)),Clamp01((x+1.14f+n*.18f)*16))*(.84f+n*.28f);
            }));
            var tableMat=table.GetComponent<MeshRenderer>().sharedMaterial;
            tableMat.SetTexture("_EmissionMap",tableMat.GetTexture("_BaseMap"));
            tableMat.globalIlluminationFlags=MaterialGlobalIlluminationFlags.None;
            tableMat.SetColor("_EmissionColor",new Color(1.43f,1.46f,1.52f));
            tableMat.EnableKeyword("_EMISSION");
            EditorUtility.SetDirty(tableMat);
            var spot=new GameObject("Pool of light on linen").AddComponent<Light>();
            spot.type=LightType.Spot;spot.transform.position=new Vector3(.34f,-.39f,.08f);
            spot.transform.forward=new Vector3(0,-1,.24f);
            spot.range=3.9f;spot.spotAngle=92;spot.innerSpotAngle=50;spot.intensity=3.5f;
            spot.color=Hex("F3F8FF");
            RenderSettings.skybox=null;RenderSettings.ambientMode=AmbientMode.Trilight;
            RenderSettings.ambientGroundColor=Hex("65543F");RenderSettings.ambientSkyColor=Hex("72858B");RenderSettings.ambientEquatorColor=Hex("535754");
            Light("North window",new Vector3(1,-.58f,.34f),"FFE6CC",3.86f,true);
            Light("Blue reflected light",new Vector3(-.7f,-.25f,.6f),"81BECC",.21f);
            Light("Bounce from linen",new Vector3(.78f,.67f,.54f),"FFDDA8",.73f);
            EditorSceneManager.SaveScene(scene,Path);
            var builds=EditorBuildSettings.scenes.ToList();
            if(!builds.Any(s=>s.path==Path))builds.Add(new EditorBuildSettingsScene(Path,true));
            EditorBuildSettings.scenes=builds.ToArray();
            AssetDatabase.SaveAssets();
        }
    }
}
