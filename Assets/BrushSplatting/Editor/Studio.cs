using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering.Universal;
using UnityEditor;
using UnityEditor.SceneManagement;
using static BrushSplatting.Editor.BrushSetup;

namespace BrushSplatting.Editor
{
    public static class Studio
    {
        public const string PrimitivesPath=Dir+"Demo/Primitives.unity";
        public const string Crossing=Dir+"Demo/Intersection.unity";
        static void Open(string path)
        {
            var scene=SceneManager.GetActiveScene();
            if(scene.isDirty)throw new System.Exception("Save current scene first.");
            if(scene.path!=path)EditorSceneManager.OpenScene(path);
            var sv=SceneView.lastActiveSceneView;
            if(sv)sv.LookAt(new Vector3(0,path==ScenePath?1.91f:path==Crossing?0:1.15f,0),
                Camera.main.transform.rotation,4.25f,path==ScenePath,true);
        }
        [MenuItem("Brush Splatting/Still life")]
        public static void Still()=>Open(ScenePath);
        [MenuItem("Brush Splatting/Primitives")]
        public static void Primitives()=>Open(PrimitivesPath);
        [MenuItem("Brush Splatting/Intersection")]
        public static void Cross()=>Open(Crossing);
        [MenuItem("Brush Splatting/Edit camera curves")]
        public static void Edit()
        {
            var cam=Camera.main;
            if(!cam){Debug.LogWarning("No enabled Main Camera.");return;}
            if(!cam.TryGetComponent<BrushGuides>(out var guides))guides=Undo.AddComponent<BrushGuides>(cam.gameObject);
            Selection.activeGameObject=cam.gameObject;
            UnityEditorInternal.InternalEditorUtility.SetIsInspectorExpanded(guides,true);
            EditorGUIUtility.PingObject(guides);
        }

        [MenuItem("Brush Splatting/Inspect passes")]
        public static void Inspect()
        {
            var cam=Camera.main;
            var feature=AssetDatabase.LoadAssetAtPath<UniversalRendererData>(Dir+"Settings/BrushDeferred.asset").rendererFeatures.OfType<BrushSplatFeature>().First();
            bool local=cam.TryGetComponent<GalleryFlow>(out var flow)&&flow.isActiveAndEnabled;
            var original=local?flow.paint:feature.settings;
            var copy=JsonUtility.FromJson<BrushSettings>(JsonUtility.ToJson(original));
            int height=local?854:SceneManager.GetActiveScene().path==Pyramid.Path?1024:720;
            var temp=RenderTexture.GetTemporary(1280,height,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            var active=RenderTexture.active;
            var oldTarget=cam.targetTexture;
            var im=new Texture2D(temp.width,temp.height,TextureFormat.RGB24,false);
            string suffix="Library/"+SceneManager.GetActiveScene().name;
            void Capture(BrushView view,string label=null)
            {
                copy.view=view;
                cam.Render();RenderTexture.active=temp;
                im.ReadPixels(new Rect(0,0,temp.width,temp.height),0,0);
                File.WriteAllBytes(suffix+(label??view.ToString())+".png",im.EncodeToPNG());
            }
            try
            {
                cam.targetTexture=temp;
                if(local)flow.paint=copy;else feature.settings=copy;
                if(cam.TryGetComponent<BrushGuides>(out var guides)&&guides.enabled)
                {
                    float influence=guides.influence;
                    try{guides.influence=0;Capture(BrushView.Painting,"Free");}
                    finally{guides.influence=influence;}
                }
                copy.sizeRange=0;
                Capture(BrushView.Painting,"Uniform");Capture(BrushView.Radius,"UniformRadius");
                copy.sizeRange=original.sizeRange;
                foreach(var view in new[]{BrushView.Source,BrushView.Painting,BrushView.Edges,BrushView.Direction,BrushView.Radius,BrushView.Relief,BrushView.TileLoad,BrushView.Guides})
                    Capture(view);
            }
            finally
            {
                if(local)flow.paint=original;else feature.settings=original;
                cam.targetTexture=oldTarget;RenderTexture.active=active;
                Object.DestroyImmediate(im);RenderTexture.ReleaseTemporary(temp);
            }
            Debug.Log("Saved brush pass inspection to "+suffix);
        }

    }
}
