using UnityEngine;

namespace Planes
{
    // The playmat stays framed independently of the two-player card zoom.
    public sealed class IllustratedSky : MonoBehaviour
    {
        Material surface;
        float elapsed;
        static readonly int Clock = Shader.PropertyToID("_Clock");

        public static GameObject Create(string title, Texture2D art, Shader shader)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = title;
            var collider = go.GetComponent<Collider>();
            collider.enabled = false;
            Destroy(collider);
            go.transform.rotation = Quaternion.Euler(90f, 0, 0);
            go.transform.localScale = new Vector3(16, 9, 1);
            var sky = go.AddComponent<IllustratedSky>();
            sky.surface = new Material(shader) { mainTexture = art };
            if (sky.surface.HasProperty("_Foreground"))
            {
                var foliage = Resources.Load<Texture2D>("Playmats/" + art.name + "-front");
                if (foliage) sky.surface.SetTexture("_Foreground", foliage);
            }
            var renderer = go.GetComponent<Renderer>();
            renderer.sharedMaterial = sky.surface;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return go;
        }

        void Update()
        {
            if (!Settings.Ambience) return;
            elapsed += Time.deltaTime;
            surface.SetFloat(Clock, elapsed);
        }

        void OnDestroy()
        {
            if (surface) Destroy(surface);
        }
    }
}
