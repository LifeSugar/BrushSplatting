using System.IO;
using UnityEngine;
using UnityEditor;

namespace BrushSplatting.Editor
{
    public sealed class BrushPresetWindow : EditorWindow
    {
        Texture2D[] pictures;
        string source;
        Vector2 scroll;
        bool pending;
        [MenuItem("Brush Splatting/Brush presets",false,1)]
        static void Open()
        {
            var w=GetWindow<BrushPresetWindow>("笔触预设");
            w.minSize=new Vector2(345,375);
            w.pending=true;w.Show();
        }
        void OnEnable(){pending=true;Undo.undoRedoPerformed+=Repaint;}
        void OnDisable(){Undo.undoRedoPerformed-=Repaint;Clear();}
        void Clear()
        {
            if(pictures!=null)foreach(var t in pictures)if(t)DestroyImmediate(t);
            pictures=null;
        }
        void Update()
        {
            if(!pending || EditorApplication.isCompiling || EditorApplication.isPlayingOrWillChangePlaymode)return;
            pending=false;
            if(!Camera.main)return;
            Clear();source=Camera.main.gameObject.scene.name;
            pictures=Render(Camera.main,768,false);
            Repaint();
        }
        static Texture2D[] Render(Camera camera,int width,bool export)
        {
            var f=BrushSet.Feature;
            var local=camera.TryGetComponent<GalleryFlow>(out var flow)&&flow.isActiveAndEnabled;
            var cfg=local?flow.paint:f.settings;
            var scene=camera.gameObject.scene.name;
            int height=Mathf.RoundToInt(width/(local?1.5f:scene=="Pyramid"?1.25f:16f/9f));
            var oldTarget=camera.targetTexture;var oldActive=RenderTexture.active;
            var target=RenderTexture.GetTemporary(width,height,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            var frames=new Texture2D[f.PresetCount];
            if(export)Directory.CreateDirectory("Library/BrushPresets");
            try
            {
                var temp=JsonUtility.FromJson<BrushSettings>(JsonUtility.ToJson(cfg));
                if(local)flow.paint=temp;else f.settings=temp;
                camera.targetTexture=target;
                temp.view=BrushView.Painting;
                temp.path=BrushPath.Optimized;
                temp.persistence=0;
                for(int i=0;i<frames.Length;i++)
                {
                    temp.preset=i;
                    camera.Render();RenderTexture.active=target;
                    var image=new Texture2D(width,height,TextureFormat.RGB24,false){hideFlags=HideFlags.HideAndDontSave};
                    image.ReadPixels(new Rect(0,0,width,height),0,0,false);
                    if(export)
                    {
                        File.WriteAllBytes("Library/BrushPresets/"+scene+"-"+i+".png",image.EncodeToPNG());
                        DestroyImmediate(image);
                    }
                    else {image.Apply(false,true);frames[i]=image;}
                }
                return frames;
            }
            catch
            {
                foreach(var t in frames)if(t)DestroyImmediate(t);
                throw;
            }
            finally
            {
                if(local)flow.paint=cfg;else f.settings=cfg;
                camera.targetTexture=oldTarget;RenderTexture.active=oldActive;
                RenderTexture.ReleaseTemporary(target);
            }
        }
        [MenuItem("Brush Splatting/Export preset comparisons")]
        static void Export()
        {
            if(!Camera.main){Debug.LogWarning("A Main Camera is required.");return;}
            Render(Camera.main,1280,true);
            Debug.Log("Brush comparisons saved in Library/BrushPresets");
        }
        void OnGUI()
        {
            var f=BrushSet.Feature;if(!f)return;
            var cam=Camera.main;var flow=cam?cam.GetComponent<GalleryFlow>():null;
            bool local=flow && flow.isActiveAndEnabled;
            var cfg=local?flow.paint:f.settings;
            Object owner=local?(Object)flow:f;
            GUILayout.Space(8);
            using(new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("笔触预设",EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();
                using(new EditorGUI.DisabledScope(Application.isPlaying))
                {
                    if(GUILayout.Button("刷新预览"))pending=true;
                    if(GUILayout.Button("导出对照"))Export();
                }
            }
            if(!Application.isPlaying && Camera.main && source!=Camera.main.gameObject.scene.name)pending=true;
            scroll=EditorGUILayout.BeginScrollView(scroll);
            int columns=position.width>625?3:2;
            for(int i=0;i<f.PresetCount;i+=columns)
            {
                using(new EditorGUILayout.HorizontalScope())
                for(int j=i;j<i+columns;j++)
                {
                    float width=(position.width-25)/columns;
                    if(j>=f.PresetCount){GUILayout.Space(width);continue;}
                    bool active=j==cfg.preset;
                    var shot=pictures!=null && j<pictures.Length?pictures[j]:null;
                    var rect=GUILayoutUtility.GetRect(width,shot?width*shot.height/shot.width+26:38);
                    EditorGUI.DrawRect(rect,active?new Color(.82f,.63f,.35f):new Color(.22f,.22f,.22f));
                    if(shot)GUI.DrawTexture(new Rect(rect.x+2,rect.y+2,rect.width-4,rect.height-29),shot,ScaleMode.ScaleToFit);
                    var label=new GUIStyle(EditorStyles.boldLabel){alignment=TextAnchor.MiddleCenter};
                    label.normal.textColor=active?Color.black:Color.white;
                    GUI.Label(new Rect(rect.x,rect.yMax-26,rect.width,25),(active?"●  ":"")+f.PresetName(j,true),label);
                    if(GUI.Button(rect,GUIContent.none,GUIStyle.none))
                    {
                        if(!Application.isPlaying)Undo.RecordObject(owner,"Select brush preset");
                        cfg.preset=j;
                        if(!Application.isPlaying)EditorUtility.SetDirty(owner);
                        SceneView.RepaintAll();EditorApplication.QueuePlayerLoopUpdate();Repaint();
                    }
                }
                GUILayout.Space(5);
            }
            var pen=f.PresetAt(cfg.preset);
            EditorGUILayout.HelpBox(pen?pen.notes:"原版圆角榛形笔，沿形体和引导线铺色。",MessageType.None);
            if(pen && GUILayout.Button("在 Inspector 中调整预设"))Selection.activeObject=pen;
            EditorGUILayout.EndScrollView();
            GUILayout.Label(local?"画廊相机  ·  运行时 B 切换，空格暂停":"全局渲染器  ·  运行时 B 切换，P 打开选择面板",EditorStyles.miniLabel);
        }
    }
}
