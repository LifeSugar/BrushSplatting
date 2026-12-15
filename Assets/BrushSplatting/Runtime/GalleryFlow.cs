using UnityEngine;

namespace BrushSplatting
{
    [DisallowMultipleComponent, RequireComponent(typeof(Camera))]
    public sealed class GalleryFlow : MonoBehaviour
    {
        public BrushSettings paint = new BrushSettings();
        [Range(0, 1)] public float current = .5f;
        [Range(0, .99f)] public float damping = .8f;
        [Min(.1f)] public float cycleSeconds = 12f;
        public float Phase { get; private set; }
        bool paused;

        void Update()
        {
            if (Input.GetKeyDown(KeyCode.Space)) paused = !paused;
            if (!paused)
                Phase = Mathf.Repeat(Phase + Time.deltaTime / Mathf.Max(.1f, cycleSeconds), 1f);

            var feature = BrushSplatFeature.Current;
            if (feature && Input.GetKeyDown(KeyCode.B))
            {
                int step = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) ? -1 : 1;
                paint.preset = (paint.preset + step + feature.PresetCount) % feature.PresetCount;
            }
        }
    }
}
