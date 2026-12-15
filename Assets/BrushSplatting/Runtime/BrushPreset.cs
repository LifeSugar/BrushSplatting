using UnityEngine;
namespace BrushSplatting
{
    [CreateAssetMenu(menuName="Brush Splatting/Brush Preset")]
    public sealed class BrushPreset : ScriptableObject
    {
        public string title, label;
        [TextArea] public string notes;
        [Tooltip("8 x 8 brush sheet, linear RGB = height, coverage and pigment grain.")]
        public Texture2D atlas;
        [Header("Shape and spacing")]
        [Range(.3f,2)] public float spacing=1;
        [Range(.3f,2.5f)] public float length=1;
        [Range(.2f,3)] public float width=1;
        [Range(0,80)] public float crossingAngle;
        [Range(-1,1)] public float simplifyOffset;
        [Range(.1f,1.6f)] public float rangeScale=1;
        [Range(.1f,1.6f)] public float jitterScale=1;
        [Header("Paint and surface")]
        [Range(.3f,2)] public float pressure=1;
        [Range(0,2)] public float dragScale=1;
        [Range(0,2)] public float variationScale=1;
        [Range(0,3)] public float reliefScale=1;
        [Range(0,3)] public float canvasScale=1;
        [Range(.1f,4)] public float grainScale=1;
    }
}
