using UnityEngine;
using UnityEngine.SceneManagement;
namespace BrushSplatting
{
    public class StudioPreview : MonoBehaviour
    {
        public Transform moving;
        Vector3 home, objectHome;
        BrushSettings original;
        BrushSplatFeature feature;
        float seconds;
        bool motion,showPresets;
        float presetToast;
        void OnGUI()
        {
            if(!feature || (!showPresets && Time.unscaledTime>presetToast))return;
            var config=feature.settings;
            if(!showPresets)
            {
                GUI.Box(new Rect(14,14,213,26),"Brush  /  "+feature.PresetName(config.preset));
                return;
            }
            float w=Mathf.Min(133,(Screen.width-28f)/Mathf.Min(feature.PresetCount,3));
            var previous=GUI.backgroundColor;
            for(int i=0;i<feature.PresetCount;++i)
            {
                GUI.backgroundColor=config.preset==i?new Color(1,.72f,.35f):previous;
                if(GUI.Button(new Rect(14+w*(i%3),14+33*(i/3),w-3,30),feature.PresetName(i)))
                    config.preset=i;
            }
            GUI.backgroundColor=previous;
        }
        void Awake()
        {
            home=transform.position;
            if(moving)objectHome=moving.position;
        }
        void OnDisable()
        {
            if(feature && original!=null)feature.settings=original;
        }
        public void Pose(float t)
        {
            transform.position=home+new Vector3(Mathf.Sin(t)*.61f,Mathf.Sin(2*t)*.08f,0);
            if(moving)moving.position=objectHome+new Vector3(2.8f*Mathf.Sin(t*.8f),.32f*Mathf.Abs(Mathf.Sin(3*t)),0);
        }
        void Update()
        {
            if(!feature && BrushSplatFeature.Current)
            {
                feature=BrushSplatFeature.Current;
                original=feature.settings;
                feature.settings=JsonUtility.FromJson<BrushSettings>(JsonUtility.ToJson(original));
            }
            if(!feature)return;
            var s=feature.settings;
            if(Input.GetKeyDown(KeyCode.P))showPresets=!showPresets;
            if(Input.GetKeyDown(KeyCode.B))
            {
                int step=Input.GetKey(KeyCode.LeftShift)||Input.GetKey(KeyCode.RightShift)?-1:1;
                s.preset=(s.preset+feature.PresetCount+step)%feature.PresetCount;
                presetToast=Time.unscaledTime+1.25f;
            }
            if(Input.GetKeyDown(KeyCode.Tab)) s.view=s.view==BrushView.Source?BrushView.Painting:BrushView.Source;
            if(Input.GetKeyDown(KeyCode.Space))motion=!motion;
            if(Input.GetKeyDown(KeyCode.Alpha1))SceneManager.LoadScene("StillLife");
            if(Input.GetKeyDown(KeyCode.Alpha2))SceneManager.LoadScene("Primitives");
            if(Input.GetKeyDown(KeyCode.Alpha3))SceneManager.LoadScene("Intersection");
            if(Input.GetKeyDown(KeyCode.Alpha4))SceneManager.LoadScene("Pyramid");
            if(Input.GetKeyDown(KeyCode.S))s.view=s.view==BrushView.Split?BrushView.Painting:BrushView.Split;
            if(s.view==BrushView.Split)s.split=Mathf.Clamp01(Input.mousePosition.x/Screen.width);
            if(Input.GetKeyDown(KeyCode.G) && TryGetComponent<BrushGuides>(out var guides))guides.enabled=!guides.enabled;
            if(Input.GetKeyDown(KeyCode.LeftBracket))s.simplify=Mathf.Max(0,s.simplify-.1f);
            if(Input.GetKeyDown(KeyCode.RightBracket))s.simplify=Mathf.Min(1,s.simplify+.1f);
            if(Input.GetKeyDown(KeyCode.V))s.view=s.view==BrushView.Guides?BrushView.Painting:BrushView.Guides;
            if(Input.GetKeyDown(KeyCode.D))s.view=(BrushView)(((int)s.view+1)%8);
            if(Input.GetKeyDown(KeyCode.R)){seconds=0;motion=false;Pose(0);s.view=BrushView.Painting;}
            if(motion){seconds+=Time.deltaTime;Pose(seconds);}
            if(!Application.isEditor && Input.GetKeyDown(KeyCode.Escape))Application.Quit();
        }
    }
}

