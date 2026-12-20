using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Planes
{
    // Mesh names are the material slots of build_orrery.py. Ring origins are at the pearl.
    public sealed class OrreryCourt : MonoBehaviour
    {
        public const string Id = "orrery3d";
        readonly List<Material> owned = new List<Material>();
        readonly Transform[] rings = new Transform[4];
        readonly Vector3[] axes = new Vector3[4];
        Material ocean, slateMaterial, mineral;
        Renderer globe;
        float drive;
        Light sun, pearl, tideLight;
        Playmats.Option option;
        Vector3 initialScale, initialPosition;
        float elapsed, boost, zoom, phase;
        string folder;

        public bool Build(Light key, Playmats.Option opt, string dir)
        {
            sun = key;
            option = opt;
            folder = dir;
            var slots = new Dictionary<string, Material>();
            Renderer floor = null, core = null, slate = null;
            var parts = GetComponentsInChildren<MeshRenderer>();
            foreach (var r in parts)
            {
                string name = r.name;
                if (name == "Floor") floor = r;
                if (name == "Slate") slate = r;
                if (name == "Core") core = r;
                if (name.StartsWith("Orbit")) name = name.Substring(name.IndexOf('_') + 1);
                if (name == "Pin") name = "Opal";
                if (!slots.TryGetValue(name, out Material m)) slots[name] = m = Surface(name);
                r.sharedMaterial = m;
                if (name == "Crystal" || name == "Gleam")
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            if (core == null || floor == null || slate == null)
            {
                Debug.LogError("Orrery FBX needs Core, Floor and Slate meshes.");
                enabled = false;
                return false;
            }
            // NormaliseBoard uses the buried plinth. Here the playable plane is the slate above it.
            if (core.bounds.center.y < floor.bounds.center.y) transform.Rotate(180, 0, 0, Space.World);
            if (core.bounds.center.x > 0) transform.Rotate(0, 180, 0, Space.World);
            transform.position -= Vector3.up * slate.bounds.max.y;
            initialScale = transform.localScale;
            initialPosition = transform.position;
            globe = core;
            // A separate gold pin marks the axis in each carrier. Group its enamel,
            // trim and jewels under a common pivot, from outer cradle to inner spindle.
            Transform parent = transform;
            for (int i = rings.Length - 1; i >= 0; i--)
            {
                string prefix = "Orbit" + i + "_";
                Transform pivot = new GameObject("Carrier" + i).transform;
                pivot.SetParent(parent, false);
                pivot.position = core.bounds.center;
                foreach (var part in parts)
                {
                    if (!part.name.StartsWith(prefix)) continue;
                    if (part.name == prefix + "Pin")
                        axes[i] = pivot.InverseTransformDirection(part.bounds.center - pivot.position).normalized;
                    part.transform.SetParent(pivot, true);
                }
                if (axes[i].sqrMagnitude < .5f)
                {
                    Debug.LogError("Orrery FBX is missing the bearing for " + prefix + "Pin.");
                    enabled = false;
                    return false;
                }
                rings[i] = parent = pivot;
            }
            pearl = Accent("Pearl light", core.bounds.center + Vector3.up * .82f, new Color(.05f,.82f,1), 3.6f);
            tideLight = Accent("Tidal landing", new Vector3(7.78f,.68f,0), new Color(.04f,.85f,1), 2.1f);
            UpdateCourt(0f, false);
            return true;
        }

        Light Accent(string label, Vector3 point, Color color, float range)
        {
            var o = new GameObject(label);
            o.transform.SetParent(transform, false);
            o.transform.position = point;
            var l = o.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            l.range = range;
            l.renderMode = LightRenderMode.ForcePixel;
            l.cullingMask = ~(1 << TableView.CardLayer);
            return l;
        }

        Material Surface(string key)
        {
            var m = new Material(Shader.Find("Standard")) { name = "Orrery " + key };
            owned.Add(m);
            string map = null, rgb = "FFFFFF";
            float metal = 0, gloss = .4f, emission = 0;
            switch (key)
            {
                case "Slate":
                    map = "court";
                    slateMaterial = m;
                    m.SetTexture("_EmissionMap", Resources.Load<Texture2D>(folder + "stone_court_gilt"));
                    m.EnableKeyword("_EMISSION");
                    m.SetTexture("_MetallicGlossMap", Resources.Load<Texture2D>(folder + "stone_court_finish"));
                    m.SetFloat("_GlossMapScale", 1f);
                    m.EnableKeyword("_METALLICGLOSSMAP");
                    break;
                case "Base": map = "slate"; break;
                case "Column": map = "ivory"; gloss = .57f; break;
                case "Brass": map = "gold"; metal = .55f; gloss = .66f; break;
                case "Bronze": rgb = "934F29"; metal = .54f; gloss = .56f; emission = .085f; break;
                case "Gilt": rgb = "FFCD75"; metal = .63f; gloss = .76f; emission = .19f; break;
                case "Enamel": rgb = "23656D"; metal = .22f; gloss = .68f; break;
                case "Opal": rgb = "16BFAA"; emission = .35f; gloss = .86f; break;
                case "Gleam": rgb = "FFF2CE"; emission = 1.2f; break;
                case "Crystal":
                    var glass = Resources.Load<Shader>(folder + "PearlGlass");
                    if (glass && glass.isSupported) { m.shader = glass; return m; }
                    // Keep the inner sphere visible on hardware without the glass pass.
                    m.SetInt("_SrcBlend", 1);
                    m.SetInt("_DstBlend", 10);
                    m.SetInt("_ZWrite", 0);
                    m.EnableKeyword("_ALPHAPREMULTIPLY_ON");
                    m.color = new Color(.8f,1,.95f,.08f);
                    m.renderQueue = 3000;
                    return m;
                case "Core":
                    mineral = m;
                    m.mainTexture = Resources.Load<Texture2D>(folder + "pearl");
                    m.SetTexture("_EmissionMap", m.mainTexture);
                    emission = .9f; gloss = .79f; break;
                case "Lamp": rgb = "FF9619"; emission = 1.6f; break;
                case "Coral": rgb = "BC3222"; break;
                case "Tips": rgb = "FF8653"; break;
                case "Sea": ocean = m; rgb = "067078"; gloss = .81f; emission = .18f; break;

                default: map = "cliff"; gloss = .23f; break;
            }
            if (key == "Bronze" || key == "Gilt" || key == "Enamel")
            {
                m.SetTexture("_BumpMap", Resources.Load<Texture2D>(folder + "stone_gold_normal"));
                m.SetFloat("_BumpScale", .32f);
                m.EnableKeyword("_NORMALMAP");
            }
            if (map != null) m.mainTexture = Resources.Load<Texture2D>(folder + "stone_" + map);
            if (map != null || key == "Sea")
            {
                m.SetTexture("_BumpMap", Resources.Load<Texture2D>(folder + "stone_" + (map ?? "slate") + "_normal"));
                m.SetFloat("_BumpScale", key == "Sea" ? 1.28f : .57f);
                m.EnableKeyword("_NORMALMAP");
            }
            ColorUtility.TryParseHtmlString("#" + rgb, out Color c);
            m.color = c;
            m.SetFloat("_Metallic", metal);
            m.SetFloat("_Glossiness", gloss);
            if (emission > 0) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", c * emission); }
            return m;
        }

        void LateUpdate()
        {
            if (!sun || !pearl) return;
            UpdateCourt(Settings.Ambience ? Time.deltaTime : 0f, true);
        }

        void UpdateCourt(float dt, bool handleInput)
        {
            float z = Mathf.Max(1, TableView.Zoom);
            if (zoom != z)
            {
                zoom = z;
                transform.localScale = initialScale / z;
                transform.position = initialPosition / z;
                pearl.range = 3.6f / z;
                tideLight.range = 2.1f / z;
            }
            elapsed += dt;
            phase += dt;
            var cam = TableView.CardCamera;
            if (handleInput && cam && Input.GetMouseButtonDown(0) &&
                (!EventSystem.current || !EventSystem.current.IsPointerOverGameObject()))
            {
                Ray ray = cam.ScreenPointToRay(Input.mousePosition);
                if (new Plane(Vector3.up, Vector3.up * (globe.bounds.center.y)).Raycast(ray, out float distance))
                {
                    var p = ray.GetPoint(distance) * z;
                    if (dt > 0f && Vector3.Distance(p, globe.bounds.center * z) < 1.5f) boost = 6;
                    if (new Plane(Vector3.up, Vector3.zero).Raycast(ray, out float groundDistance))
                    {
                        var hit = ray.GetPoint(groundDistance) * z;
                        if (hit.x > 6 && hit.x < 8 && Mathf.Abs(hit.z) < 1.8f)
                            phase = Mathf.Floor(phase / 60) * 60 + 60;
                    }
                }
            }
            boost = Mathf.Max(0, boost - dt * 2);
            drive += dt * (1 + boost);
            // The outer frames rock in their bearings. The two inner dials counter-rotate.
            rings[3].localRotation = Quaternion.AngleAxis(13 * Mathf.Sin(drive * .18f), axes[3]);
            rings[2].localRotation = Quaternion.AngleAxis(18 * Mathf.Sin(drive * .31f), axes[2]);
            rings[1].localRotation = Quaternion.AngleAxis(-drive * 7, axes[1]);
            rings[0].localRotation = Quaternion.AngleAxis(drive * 11, axes[0]);
            if (mineral) mineral.mainTextureOffset = new Vector2(drive * .008f, 0);
            if (mineral) mineral.SetColor("_EmissionColor", Color.white * (.88f + boost * .12f + .08f * Mathf.Sin(elapsed * 1.85f)));
            float night = .5f - .5f * Mathf.Cos(phase * Mathf.PI / 60);
            sun.color = Color.Lerp(option.SunColor, new Color(.36f,.61f,1), night);
            sun.intensity = Mathf.Lerp(option.SunIntensity,.46f,night);
            RenderSettings.ambientLight = Color.Lerp(option.Ambient, new Color(.105f,.175f,.275f),night);
            pearl.intensity = 1.44f + .26f * Mathf.Sin(elapsed*2) + boost * .4f;
            tideLight.intensity = .83f + night*.64f;
            if (slateMaterial)
                slateMaterial.SetColor("_EmissionColor", Color.Lerp(new Color(.18f,.09f,.026f), new Color(.58f,.32f,.095f), night));
            if (ocean) ocean.mainTextureOffset = new Vector2(.042f,.027f) * elapsed;
        }

        void OnDestroy()
        {
            foreach (var m in owned)
            {
                if (!m) continue;
                if (Application.isPlaying) Destroy(m);
                else DestroyImmediate(m);
            }
        }
    }
}

