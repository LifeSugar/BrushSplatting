using System.Linq;
using UnityEngine;
using UnityEditor;
using UnityEngine.Rendering.Universal;
using static UnityEngine.Mathf;

namespace BrushSplatting.Editor
{
    internal static class BrushSet
    {
        const string Base=BrushSetup.Dir+"Settings/";
        const string Folder=Base+"Presets";
        internal static BrushSplatFeature Feature=>AssetDatabase.LoadAssetAtPath<UniversalRendererData>(Base+"BrushDeferred.asset")
            .rendererFeatures.OfType<BrushSplatFeature>().First();
        static readonly string[] Ids={"Knife","DryFan","Ribbon","Dab","Hatch"};
        static void Defaults(BrushPreset p,int k)
        {
            switch(k)
            {
                case 0:
                    p.title="刮刀厚涂";p.label="Palette knife";p.notes="厚实的斜切边与堆起的颜料。适合岩面、颧骨和亮部。";
                    p.spacing=1.12f;p.length=.86f;p.width=1.85f;p.pressure=1.26f;p.jitterScale=.55f;p.reliefScale=1.26f;
                    p.simplifyOffset=.09f;p.dragScale=.43f;p.variationScale=1.13f;p.canvasScale=.38f;p.grainScale=1.7f;break;
                case 1:
                    p.title="飞白干刷";p.label="Dry fan";p.notes="刷毛分束，尾部露出底色。适合布料、草地和粗糙表面。";
                    p.spacing=1.08f;p.length=1.21f;p.width=1.52f;p.pressure=1.18f;p.jitterScale=.71f;p.reliefScale=1.14f;
                    p.simplifyOffset=.04f;p.dragScale=1.35f;p.canvasScale=1.65f;p.grainScale=3.6f;break;
                case 2:
                    p.title="弧形长锋";p.label="Ribbon";p.notes="两端渐收，笔腹弯曲，沿引导曲线延展。适合云、头发和大块背景。";
                    p.spacing=1.27f;p.length=1.58f;p.width=1.18f;p.pressure=1.35f;p.jitterScale=.32f;p.reliefScale=1.17f;
                    p.simplifyOffset=.06f;p.dragScale=1.58f;p.rangeScale=.87f;p.variationScale=.79f;p.canvasScale=.52f;break;
                case 3:
                    p.title="圆头点彩";p.label="Dabs";p.notes="湿润的圆形色点与短笔交叠，弱化走向，保留冷暖分色。";
                    p.spacing=.58f;p.length=.49f;p.width=1.76f;p.pressure=1.31f;p.rangeScale=.39f;
                    p.simplifyOffset=-.58f;p.dragScale=.19f;p.variationScale=1.38f;p.canvasScale=.58f;p.reliefScale=1.36f;break;
                case 4:
                    p.title="交叉排线";p.label="Hatching";p.notes="两组细线沿局部切线交错，边缘处收拢。适合素描感和暗部塑形。";
                    p.spacing=1.01f;p.length=1.45f;p.width=1.13f;p.pressure=1.56f;p.crossingAngle=39;
                    p.rangeScale=.43f;p.jitterScale=.3f;p.simplifyOffset=-.44f;p.canvasScale=1.1f;
                    p.reliefScale=.57f;p.grainScale=4f;p.variationScale=.74f;break;
            }
        }
        // 64 unique impressions for each tool. Mask, pigment grain and ridge height are independent.
        static void Bake(Texture2D sheet,int tool)
        {
            Color32[] pixels=new Color32[1024*512];
            var random=new System.Random(8145+tool*3781);
            float Rand()=>(float)random.NextDouble();
            float S(float a,float b,float x)=>SmoothStep(0,1,InverseLerp(a,b,x));
            for(int i=0;i<64;i++)
            {
                float phase=Rand()*6.28f,bend=(Rand()<.5f?-1:1)*(.36f+.36f*Rand());
                float lean=(Rand()-.5f)*.59f,x0=Rand()*110+10,y0=Rand()*81+10,reach=.77f+.13f*Rand();
                for(int y=0;y<64;y++)for(int x=0;x<128;x++)
                {
                    float u=(x+.5f)/64-1,v=(y+.5f)/32-1,t=v+lean*u*.38f;
                    float body=PerlinNoise(x0+u*2,y0+t*3)-.5f;
                    float fiber=PerlinNoise(x0+u*.74f,y0+18*t);
                    float m,h,g;
                    if(tool==0)
                    {
                        float a=u+lean*t+.08f*body;
                        float end=reach-Abs(a)+.048f*(fiber-.5f);
                        float side=.81f-Abs(t+u*.16f)+.17f*body;
                        float edge=Min(end,side);
                        float lip=1-S(.008f,.14f,edge);
                        m=S(-.025f,.025f,edge);
                        h=.20f+.14f*body+.68f*lip+.15f*fiber;
                        g=.48f+.38f*body+.36f*lip;
                    }
                    else if(tool==1)
                    {
                        float f=(t+bend*.25f*u*u)/(1+.26f*u);
                        float dry=PerlinNoise(x0+.56f*u,y0+17*f);
                        float clump=PerlinNoise(x0+.25f*u,y0+6*f);
                        float bristle=S(.3f,.58f,dry*.74f+clump*.26f-.07f*u);
                        m=S(1,.56f,Abs(f))*S(reach+.32f*(dry-.3f),.38f,Abs(u))*(.10f+.9f*bristle);
                        h=.1f+.86f*bristle;g=bristle;
                    }
                    else if(tool==2)
                    {
                        float f=t+bend*(u*u-.28f);
                        float b=PerlinNoise(x0+u*.33f,y0+14*f);
                        float contour=.76f*(1-u*u*1.07f)-Abs(f)+.09f*(b-.5f);
                        m=S(-.035f,.08f,contour)*S(.96f,.83f,Abs(u));
                        h=.42f+.46f*b+.21f*Sin(f*13+phase);g=.5f+.31f*Sin(f*10+phase)+.25f*body;
                    }
                    else if(tool==3)
                    {
                        float r=Sqrt(u*u+v*v)+.14f*body;
                        m=S(reach+.06f,reach-.10f,r);
                        h=.82f-.48f*r+.2f*body+.29f*S(.5f,.8f,r);
                        g=.46f+.31f*body+.18f*t;
                    }
                    else
                    {
                        float f=t+.045f*Sin(3*u+phase);
                        float line=Abs(Sin(f*7.8f+phase+.15f*body));
                        float w=.46f+.28f*Sin(phase+f*7)-.17f*u*u;
                        m=S(.93f,.61f,Abs(f))*S(reach+.05f,reach-.2f,Abs(u)+.11f*body)*
                            (.055f+.945f*S(w+.19f,w-.12f,line));
                        h=.33f+.46f*fiber;g=.07f+.55f*line+.28f*body;
                    }
                    m*=S(.97f,.9f,Max(Abs(u),Abs(v)));
                    pixels[(i/8*64+y)*1024+i%8*128+x]=new Color(Clamp01(h)*m,m,Clamp01(g),1);
                }
            }
            sheet.SetPixels32(pixels);sheet.Apply(true);EditorUtility.SetDirty(sheet);
        }
        [MenuItem("Brush Splatting/Tools/Install missing brush presets")]
        internal static void Install()
        {
            if(!AssetDatabase.IsValidFolder(Folder))AssetDatabase.CreateFolder(Base.TrimEnd('/'),"Presets");
            var feature=Feature;
            var list=feature.presets.ToList();
            for(int i=0;i<Ids.Length;i++)
            {
                string file=Folder+"/"+Ids[i]+".asset";
                var preset=AssetDatabase.LoadAssetAtPath<BrushPreset>(file);
                if(!preset)
                {
                    preset=ScriptableObject.CreateInstance<BrushPreset>();
                    Defaults(preset,i);
                    AssetDatabase.CreateAsset(preset,file);
                }
                if(!preset.atlas)
                {
                    var sheet=new Texture2D(1024,512,TextureFormat.RGBA32,true,true)
                        {name=Ids[i]+"64",filterMode=FilterMode.Trilinear,wrapMode=TextureWrapMode.Clamp};
                    Bake(sheet,i);AssetDatabase.AddObjectToAsset(sheet,preset);
                    preset.atlas=sheet;
                    EditorUtility.SetDirty(preset);AssetDatabase.SaveAssetIfDirty(preset);
                }
                if(!list.Contains(preset))list.Add(preset);
            }
            feature.presets=list.ToArray();
            EditorUtility.SetDirty(feature);AssetDatabase.SaveAssetIfDirty(feature);
        }
    }
}

