using System;
using UnityEngine;

namespace BrushSplatting
{
    // Curves live in the camera's composition, with (0,0) at lower left.
    // Fixed reference aspect preserves the shape when the player window is resized.
    [DisallowMultipleComponent,RequireComponent(typeof(Camera))]
    public sealed class BrushGuides : MonoBehaviour
    {
        [Serializable] public class Curve
        {
            public Vector2 start=new Vector2(.12f,.32f),handleA=new Vector2(.33f,.75f),
                handleB=new Vector2(.66f,.75f),end=new Vector2(.88f,.32f);
            [Range(.015f,.65f)] public float radius=.25f;
            [Range(0,1)] public float strength=1;
            public Vector2 At(float t)
            {
                float s=1-t;
                return s*s*s*start+3*s*s*t*handleA+3*s*t*t*handleB+t*t*t*end;
            }
        }
        [Range(.5f,3)] public float referenceAspect=1.777778f;
        [Range(0,1)] public float influence=.92f;
        [Range(0,1)] public float protectEdges=.9f;
        [Range(0,1)] public float sweep=.74f;
        public Curve[] curves={new Curve()};
        Texture2D field;
        bool dirty=true;
        public void Invalidate()=>dirty=true;
        void OnValidate()=>Invalidate();
        void OnDisable()
        {
            if(field)UnityEngine.Rendering.CoreUtils.Destroy(field);
            field=null;dirty=true;
        }
        // Bake once per edit. Never upload paths or stroke data on a normal frame.
        internal Texture2D Field()
        {
            if(!dirty && field)return field;
            const int h=96;
            int w=Mathf.RoundToInt(h*referenceAspect);
            if(!field || field.width!=w)
            {
                if(field)UnityEngine.Rendering.CoreUtils.Destroy(field);
                field=new Texture2D(w,h,TextureFormat.RGBAHalf,false,true){
                    name="Brush guide · axial tangents",hideFlags=HideFlags.HideAndDontSave,
                    wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
            }
            var result=new Color[w*h];
            var nearest=new Color[w*h];
            var scale=new Vector2(w,h);
            foreach(var c in curves)
            {
                if(c==null||c.strength<=0||c.radius<=0)continue;
                Array.Clear(nearest,0,nearest.Length);
                float r=c.radius*h;
                Vector2 a=c.start*scale;
                for(int i=1;i<=32;i++)
                {
                    Vector2 b=c.At(i/32f)*scale,ab=b-a;
                    if(ab.sqrMagnitude<1e-6f){a=b;continue;}
                    Vector2 t=ab.normalized;
                    int x0=Mathf.Max(0,Mathf.FloorToInt(Mathf.Min(a.x,b.x)-r));
                    int x1=Mathf.Min(w-1,Mathf.CeilToInt(Mathf.Max(a.x,b.x)+r));
                    int y0=Mathf.Max(0,Mathf.FloorToInt(Mathf.Min(a.y,b.y)-r));
                    int y1=Mathf.Min(h-1,Mathf.CeilToInt(Mathf.Max(a.y,b.y)+r));
                    for(int y=y0;y<=y1;y++)for(int x=x0;x<=x1;x++)
                    {
                        int index=x+y*w;
                        var p=new Vector2(x+.5f,y+.5f)-a;
                        float along=Mathf.Clamp01(Vector2.Dot(p,ab)/ab.sqrMagnitude);
                        float distance=(p-ab*along).magnitude;
                        float v=Mathf.SmoothStep(1,0,distance/r)*c.strength;
                        if(v>nearest[index].b)nearest[index]=new Color((t.x*t.x-t.y*t.y)*v,2*t.x*t.y*v,v,v*(i-1+along)/32f);
                    }
                    a=b;
                }
                for(int i=0;i<result.Length;i++)result[i]+=nearest[i];
            }
            field.SetPixels(result);field.Apply(false,false);dirty=false;
            return field;
        }
    }
}
