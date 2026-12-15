using UnityEngine;

namespace BrushSplatting
{
    [DisallowMultipleComponent,RequireComponent(typeof(Camera))]
    public sealed class BrushPalette : MonoBehaviour
    {
        [Range(.55f,3)] public float size=1.52f;
        [Range(.25f,2)] public float chroma=.70f;
        [Range(-2,1)] public float exposure=-.76f;
        [Range(0,1)] public float curl=.64f;
        [Range(0,1)] public float variation=.53f;
        [Range(0,1)] public float canvas=.62f;
        [Range(0,2)] public float relief=1.12f;
    }
}
