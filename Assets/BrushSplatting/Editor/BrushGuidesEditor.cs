using UnityEditor;
using UnityEngine;
namespace BrushSplatting.Editor
{
    [CustomEditor(typeof(BrushGuides))]
    public sealed class BrushGuidesEditor : UnityEditor.Editor
    {
        RenderTexture shot;
        bool refresh=true;
        int active=-1;
        void OnDisable(){if(shot){shot.Release();DestroyImmediate(shot);}}
        public override void OnInspectorGUI()
        {
            var g=(BrushGuides)target;
            var cam=g.GetComponent<Camera>();
            EditorGUILayout.HelpBox("Drag gold endpoints and cyan handles directly on the preview. Coordinates are relative to the camera frame. Radius is a fraction of frame height.",MessageType.None);
            var rect=GUILayoutUtility.GetAspectRect(g.referenceAspect);
            var evt=Event.current;
            if(evt.type==EventType.Repaint && cam && cam.gameObject.scene.isLoaded && !EditorApplication.isPlaying)
            {
                int w=Mathf.RoundToInt(432*g.referenceAspect);
                if(!shot||shot.width!=w)
                {
                    OnDisable();shot=new RenderTexture(w,432,24){hideFlags=HideFlags.HideAndDontSave};refresh=true;
                }
                if(refresh)
                {
                    var prev=cam.targetTexture;
                    var rt=RenderTexture.active;
                    try{cam.targetTexture=shot;cam.Render();refresh=false;}
                    finally{cam.targetTexture=prev;RenderTexture.active=rt;}
                }
            }
            if(shot)GUI.DrawTexture(rect,shot);
            else EditorGUI.DrawRect(rect,new Color(.1f,.12f,.14f));
            Vector2 Pos(Vector2 p)=>new Vector2(rect.x+p.x*rect.width,rect.yMax-p.y*rect.height);
            int hit=-1;
            float d=100;
            var oldColor=Handles.color;
            Handles.BeginGUI();
            for(int i=0;i<g.curves.Length;i++)
            {
                var curve=g.curves[i];
                if(curve==null)continue;
                Vector2[] p={Pos(curve.start),Pos(curve.handleA),Pos(curve.handleB),Pos(curve.end)};
                Handles.color=new Color(.8f,1,1,.78f);
                Handles.DrawLine(p[0],p[1]);Handles.DrawLine(p[2],p[3]);
                Handles.DrawBezier(p[0],p[3],p[1],p[2],new Color(0,0,0,.58f),null,4);
                Handles.DrawBezier(p[0],p[3],p[1],p[2],new Color(1,.84f,.43f),null,2);
                for(int j=0;j<4;j++)
                {
                    float dist=(p[j]-evt.mousePosition).sqrMagnitude;
                    if(dist<d){hit=4*i+j;d=dist;}
                    Handles.color=Color.black;Handles.DrawSolidDisc(p[j],Vector3.forward,5);
                    Handles.color=j==0||j==3?new Color(1,.7f,.2f):Color.cyan;
                    Handles.DrawSolidDisc(p[j],Vector3.forward,3.6f);
                }
            }
            Handles.EndGUI();Handles.color=oldColor;
            var id=GUIUtility.GetControlID(FocusType.Passive);
            if(evt.type==EventType.MouseDown && evt.button==0 && hit>=0)
            {GUIUtility.hotControl=id;active=hit;evt.Use();}
            if(GUIUtility.hotControl==id && evt.type==EventType.MouseDrag && active>=0)
            {
                Undo.RecordObject(g,"Move brush guide");
                Vector2 p=Rect.PointToNormalized(rect,evt.mousePosition);p.y=1-p.y;
                var c=g.curves[active/4];
                switch(active%4){case 0:c.start=p;break;case 1:c.handleA=p;break;case 2:c.handleB=p;break;case 3:c.end=p;break;}
                g.Invalidate();EditorUtility.SetDirty(g);refresh=true;Repaint();SceneView.RepaintAll();evt.Use();
            }
            if(GUIUtility.hotControl==id && evt.rawType==EventType.MouseUp)
            {GUIUtility.hotControl=0;active=-1;evt.Use();}
            bool update=GUILayout.Button("Update camera preview");
            if(DrawDefaultInspector()||update){g.Invalidate();refresh=true;Repaint();}
        }
    }
}
