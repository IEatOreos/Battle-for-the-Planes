// Battle for the Planes - the battlefields (the table the cards are played on).
//
// Every battlefield lies on the same 16 x 9 m table seen by the tilted table camera (TableView), so
// cards sit on all of them in the same perspective:
//   * 3D boards are models from Resources/Playmats/<id>/board.fbx with their own textures, a matching
//     sun, small coloured lights (lights.json), glowing floor inlays and drifting motes,
//   * painted boards use Resources/Playmats/<id> with an optional animated sky shader.
//
// All battlefield art is original (see client-unity/Assets/Resources/Playmats/CREDITS.md).
// The choice is remembered between runs (PlayerPrefs "playmat").
using System;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Planes
{
    public static class Playmats
    {
        public enum Kind { Image, Board3D }
        public enum Motes { None, Pollen, Stars, Snow, Embers, Wisps }

        public class Option
        {
            public string Id, Name, Blurb; public Kind Kind;
            public string SkyShader;
            // direction toward the sun (x right, y up, z far side), its colour, and the fill light
            public Vector3 ToSun = new Vector3(-0.55f, 0.56f, 0.62f);
            public Color SunColor = new Color(1f, 0.95f, 0.86f);
            public float SunIntensity = 1.1f;
            public Color Ambient = new Color(0.42f, 0.46f, 0.52f);
            // multiplied into card art so cards pick up the table's light
            public Color CardTint = new Color(0.97f, 0.96f, 0.93f);
            // surfaces
            public float FloorGloss = 0.12f, StoneGloss = 0.10f, AccentGloss = 0.45f;
            public Color Water = new Color(0.05f, 0.24f, 0.25f), WaterGlow = Color.black;
            public Color Metal = new Color(0.78f, 0.62f, 0.32f);
            public Color GlowA = Color.black, GlowB = Color.black;
            /// <summary>How strongly the floor's glowing inlays shine (0 = the board has none).</summary>
            public float FloorGlow;
            /// <summary>How much the small lights flicker (candles, coals).</summary>
            public float Flicker;
            public Motes Motes = Motes.Pollen;
            public Color MoteColor = new Color(1f, 0.96f, 0.78f, 0.55f);
            /// <summary>The land around the table (surround.fbx): how glossy its ground is, and how brightly any
            /// glowing cracks or star dust in the ground shine.</summary>
            public float GroundGloss = 0.06f, GroundGlow = 1f;
            public Option(string id, string name, Kind kind, string blurb) { Id = id; Name = name; Kind = kind; Blurb = blurb; }
        }

        public static readonly Option[] All =
        {
            new Option("courtyard3d", "Overgrown Courtyard", Kind.Board3D, "Sunlit flagstones reclaimed by moss, vines and wildflowers.")
            {
                CardTint = new Color(0.95f, 0.95f, 0.91f),
            },
            new Option("suntemple3d", "Jungle Sun Temple", Kind.Board3D, "Pale sandstone and a great sun mosaic, deep in the jungle.")
            {
                ToSun = new Vector3(-0.60f, 0.55f, 0.58f),
                // pale sandstone: a softer sun and fill so it doesn't wash out (Unity has no tone mapping here)
                SunColor = new Color(1f, 0.88f, 0.70f),
                SunIntensity = 0.78f,
                Ambient = new Color(0.30f, 0.28f, 0.26f),
                CardTint = new Color(1f, 0.94f, 0.85f),
            },
            new Option("astral3d", "Astral Observatory", Kind.Board3D, "Midnight marble, brass star charts and a ring of glowing runes.")
            {
                ToSun = new Vector3(-0.50f, 0.70f, 0.50f),
                SunColor = new Color(0.62f, 0.72f, 1f),
                SunIntensity = 1.0f,
                Ambient = new Color(0.24f, 0.28f, 0.44f),
                CardTint = new Color(0.93f, 0.95f, 1f),
                FloorGloss = 0.55f, StoneGloss = 0.40f, AccentGloss = 0.6f,
                Water = new Color(0.02f, 0.05f, 0.14f),
                Metal = new Color(0.86f, 0.66f, 0.30f),
                GlowA = new Color(0.20f, 0.95f, 0.86f), GlowB = new Color(0.75f, 0.85f, 1f),
                FloorGlow = 1.35f,
                GroundGloss = 0.4f, GroundGlow = 0.9f,
                Motes = Motes.Stars, MoteColor = new Color(0.62f, 1f, 0.94f, 0.7f),
            },
            new Option("frostkeep3d", "Frostbound Keep", Kind.Board3D, "Snow-swept flagstones around a carved snowflake seal.")
            {
                ToSun = new Vector3(-0.62f, 0.50f, 0.40f),
                SunColor = new Color(1f, 0.95f, 0.90f),
                SunIntensity = 0.80f,
                Ambient = new Color(0.36f, 0.42f, 0.52f),
                CardTint = new Color(0.95f, 0.97f, 1f),
                FloorGloss = 0.22f, AccentGloss = 0.30f,
                Water = new Color(0.52f, 0.72f, 0.84f),
                Metal = new Color(0.62f, 0.68f, 0.76f),
                GlowA = new Color(0.45f, 0.85f, 1f), GlowB = new Color(1f, 0.55f, 0.15f),
                FloorGlow = 0.8f, Flicker = 0.10f,
                GroundGloss = 0.2f,
                Motes = Motes.Snow, MoteColor = new Color(1f, 1f, 1f, 0.8f),
            },
            new Option("emberforge3d", "Emberforge Caldera", Kind.Board3D, "Basalt columns veined with lava around a burning forge.")
            {
                ToSun = new Vector3(-0.55f, 0.62f, 0.45f),
                SunColor = new Color(1f, 0.66f, 0.46f),
                SunIntensity = 0.95f,
                Ambient = new Color(0.30f, 0.19f, 0.16f),
                CardTint = new Color(1f, 0.95f, 0.90f),
                AccentGloss = 0.7f,
                Water = new Color(0.9f, 0.3f, 0.05f), WaterGlow = new Color(1f, 0.42f, 0.08f),
                Metal = new Color(0.30f, 0.27f, 0.26f),
                GlowA = new Color(1f, 0.42f, 0.06f), GlowB = new Color(1f, 0.80f, 0.30f),
                FloorGlow = 1.15f, Flicker = 0.22f,
                GroundGlow = 1.1f,
                Motes = Motes.Embers, MoteColor = new Color(1f, 0.62f, 0.20f, 0.85f),
            },
            new Option("mooncrypt3d", "Moonlit Crypt", Kind.Board3D, "Slate, silver moon phases and candlelight among the tombs.")
            {
                ToSun = new Vector3(0.52f, 0.66f, 0.48f),
                SunColor = new Color(0.64f, 0.74f, 1f),
                SunIntensity = 0.95f,
                Ambient = new Color(0.24f, 0.24f, 0.38f),
                CardTint = new Color(0.95f, 0.94f, 1f),
                AccentGloss = 0.5f,
                Water = new Color(0.03f, 0.06f, 0.08f),
                Metal = new Color(0.20f, 0.20f, 0.23f),
                GlowA = new Color(1f, 0.62f, 0.22f), GlowB = new Color(0.62f, 0.42f, 1f),
                FloorGlow = 1.3f, Flicker = 0.28f,
                Motes = Motes.Wisps, MoteColor = new Color(0.78f, 0.66f, 1f, 0.6f),
            },
            new Option(OrreryCourt.Id, "Drowned Orrery 3D", Kind.Board3D, "Click the pearl to spin the rings. Click the steps to switch day and night.")
            {
                ToSun = new Vector3(-1f, .66f, .63f),
                SunColor = new Color(1f, .87f, .7f),
                Ambient = new Color(.28f, .39f, .49f),
                Motes = Motes.Stars,
                MoteColor = new Color(.45f, .9f, 1f, .56f),
            },
            new Option("sandstone-medallion", "Sandstone Medallion", Kind.Image, "A painted desert court around a carved medallion.")
            {
                CardTint = new Color(1f, 0.95f, 0.88f), MoteColor = new Color(1f, 0.92f, 0.72f, 0.45f),
            },
            new Option("river-valley", "River Valley", Kind.Image, "A painted valley where a river winds between green banks.")
            {
                CardTint = new Color(0.97f, 0.97f, 0.93f),
            },
            new Option("drowned-orrery", "Orrery Painting", Kind.Image, "An ancient sea serpent guards a sunken observatory. Its brass rings catch the last light as the tide turns.")
            {
                SkyShader = "DrownedOrrery",
                CardTint = new Color(0.96f, 0.98f, 1f),
                MoteColor = new Color(0.41f, 0.94f, 1f, 0.65f),
            },
            new Option("blind-eternities", "The Blind Eternities", Kind.Image, "Between worlds, currents of raw mana tear the last fragments of matter into light.")
            {
                SkyShader = "BlindEternities",
                CardTint = new Color(0.98f, 0.97f, 1f),
                Motes = Motes.None,
            },
            new Option("canopy-vista", "Canopy Vista", Kind.Image, "A mossy stone clearing in the jungle canopy, where a waterfall spills over the edge and sunlit pollen drifts.")
            {
                SkyShader = "CanopyVista",
                Motes = Motes.None,
            },
            new Option("izzet-stormcoil", "Izzet Stormcoil Foundry", Kind.Image, "Blue lightning dances between the coils as a dragon furnace casts sparks over the work floor.")
            {
                SkyShader = "IzzetStormcoil",
                Motes = Motes.None,
            },
            new Option("azorius-highcourt", "Azorius Highcourt", Kind.Image, "A turquoise watercourse encircles the marble court seal.")
            {
                SkyShader = "AzoriusHighcourt",
                Motes = Motes.None,
            },
            new Option("rakdos-gorge", "Rakdos Gorge", Kind.Image, "A basalt causeway spans a volcanic rift above the spires of Ravnica.")
            {
                SkyShader = "RakdosGorge",
                Motes = Motes.None,
            },
        };

        static GameObject board, sun, flat, extras, surround;
        static int current = -1;

        public static Option Current { get { return All[Mathf.Clamp(current, 0, All.Length - 1)]; } }
        public static int CurrentIndex { get { return Mathf.Clamp(current, 0, All.Length - 1); } }
        public static event Action Changed;

        /// <summary>Sets up the table camera and the saved battlefield. Call once at start-up.</summary>
        public static void Init(RectTransform root, Camera camera)
        {
            TableView.Setup(camera);
            string saved = PlayerPrefs.GetString("playmat", All[0].Id);
            int idx = Array.FindIndex(All, o => o.Id == saved);
            Select(idx < 0 ? 0 : idx);
        }

        public static void Next() { Select((CurrentIndex + 1) % All.Length); }

        public static void Select(string id)
        {
            int idx = Array.FindIndex(All, o => o.Id == id);
            if (idx >= 0) Select(idx);
        }

        /// <summary>The small picture of a battlefield shown in the menus (null if it is missing).</summary>
        public static Texture2D Thumbnail(Option opt)
        {
            return Skin.Texture("Playmats/thumbs/" + opt.Id);
        }

        /// <summary>Builds the current battlefield again (after a setting that affects it changed).</summary>
        public static void Refresh()
        {
            if (current >= 0) Select(current);
        }

        public static void Select(int index)
        {
            index = Mathf.Clamp(index, 0, All.Length - 1);
            var opt = All[index];
            ClearBoard();
            bool ok = opt.Kind == Kind.Board3D ? ShowBoard(opt) : ShowFlat(opt);
            if (!ok)
            {
                Debug.LogWarning("Battlefield '" + opt.Id + "' is missing from Resources/Playmats.");
                ClearBoard();
                // fall back to the first battlefield that can be shown
                for (int i = 0; i < All.Length && !ok; i++)
                {
                    if (i == index) continue;
                    ok = All[i].Kind == Kind.Board3D ? ShowBoard(All[i]) : ShowFlat(All[i]);
                    if (ok) { index = i; opt = All[i]; }
                    else ClearBoard();
                }
            }
            current = index;
            if (PlayerPrefs.GetString("playmat", "") != opt.Id)
            {
                PlayerPrefs.SetString("playmat", opt.Id);
                PlayerPrefs.Save();
            }
            if (Changed != null) Changed();
        }

        static void ClearBoard()
        {
            if (board != null)
            {
                // Stop the old lighting controller before the new board sets its ambient light.
                board.SetActive(false);
                Object.Destroy(board);
            }
            if (sun != null) Object.Destroy(sun);
            if (flat != null) Object.Destroy(flat);
            if (extras != null) Object.Destroy(extras);
            if (surround != null) Object.Destroy(surround);
            board = null; sun = null; flat = null; extras = null; surround = null;
        }

        /// <summary>A flat picture lying on the table, unlit so its colours stay as painted.</summary>
        static bool ShowFlat(Option opt)
        {
            var tex = Resources.Load<Texture2D>("Playmats/" + opt.Id);
            if (tex == null) return false;
            if (opt.SkyShader != null)
            {
                var sky = Resources.Load<Shader>("Playmats/" + opt.SkyShader);
                if (sky != null && sky.isSupported)
                {
                    flat = IllustratedSky.Create(opt.Name, tex, sky);
                    return true;
                }
            }
            flat = GameObject.CreatePrimitive(PrimitiveType.Quad);
            flat.name = "PlaymatFlat";
            Object.Destroy(flat.GetComponent<Collider>());
            flat.transform.rotation = Quaternion.Euler(90f, 0, 0);      // face up
            // the picture spans the 16 x 9 m view; stretch 10% so the tilted view never sees its edge
            flat.transform.localScale = new Vector3(16f * 1.1f, 9f * 1.1f, 1f);
            var shader = Shader.Find("Unlit/Texture") ?? Shader.Find("Standard");
            var m = new Material(shader) { mainTexture = tex };
            flat.GetComponent<Renderer>().sharedMaterial = m;
            flat.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            extras = new GameObject("PlaymatExtras");
            // the painting covers the table; the land around it is a lit 3D model, so it needs the sun
            if (AddSurround(opt, "Playmats/" + opt.Id + "-world/", null) != null) AddSun(opt);
            AddMotes(extras.transform, opt);
            return true;
        }

        static void AddSun(Option opt)
        {
            sun = new GameObject("PlaymatSun");
            var l = sun.AddComponent<Light>();
            l.type = LightType.Directional;
            l.color = opt.SunColor;
            l.intensity = opt.SunIntensity;
            l.shadows = Settings.BoardShadows ? LightShadows.Soft : LightShadows.None;
            l.shadowStrength = 0.8f;
            l.cullingMask = ~(1 << TableView.CardLayer);
            sun.transform.rotation = Quaternion.LookRotation(-opt.ToSun.normalized);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = opt.Ambient;
            QualitySettings.shadowDistance = Mathf.Max(QualitySettings.shadowDistance, 45f);
        }

        /// <summary>The land around the table: ground out to the edges of any window, with plants, rocks and ruins,
        /// so a wide screen never looks past the board into black. Lined up with the board by its reference floor.</summary>
        static Light[] AddSurround(Option opt, string dir, Light[] boardLights)
        {
            var prefab = Resources.Load<GameObject>(dir + "surround");
            if (prefab == null) return null;
            surround = Object.Instantiate(prefab);
            surround.name = "PlaymatSurround";
            NormaliseBoard(surround);
            ApplyMaterials(surround, dir, opt);
            // the reference floor and the two orientation markers are only for lining the model up
            foreach (var r in surround.GetComponentsInChildren<Renderer>())
            {
                string n = r.gameObject.name;
                if (n == "Floor" || n == "Masonry" || n == "Leaves") r.enabled = false;
            }
            var lights = AddLights(extras.transform, dir, "surround_lights");
            if (boardLights == null || boardLights.Length == 0) return lights;
            var all = new Light[boardLights.Length + lights.Length];
            boardLights.CopyTo(all, 0);
            lights.CopyTo(all, boardLights.Length);
            return all;
        }

        static bool ShowBoard(Option opt)
        {
            string dir = "Playmats/" + opt.Id + "/";
            var prefab = Resources.Load<GameObject>(dir + "board");
            if (prefab == null) return false;
            board = Object.Instantiate(prefab);
            board.name = "Playmat3D";
            NormaliseBoard(board);
            var floor = opt.Id == OrreryCourt.Id ? null : ApplyMaterials(board, dir, opt);

            sun = new GameObject("PlaymatSun");
            var l = sun.AddComponent<Light>();
            l.type = LightType.Directional;
            l.color = opt.SunColor;
            l.intensity = opt.SunIntensity;
            l.shadows = Settings.BoardShadows ? LightShadows.Soft : LightShadows.None;
            l.shadowStrength = 0.8f;
            l.cullingMask = ~(1 << TableView.CardLayer);
            sun.transform.rotation = Quaternion.LookRotation(-opt.ToSun.normalized);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = opt.Ambient;
            QualitySettings.shadowDistance = Mathf.Max(QualitySettings.shadowDistance, 45f);

            // lanterns, candles, crystals and lava: small coloured lights placed by the board's builder
            extras = new GameObject("PlaymatExtras");
            var lights = AddLights(extras.transform, dir, "lights");
            if (opt.Id == OrreryCourt.Id && !board.AddComponent<OrreryCourt>().Build(l, opt, dir))
                return false;
            lights = AddSurround(opt, dir, lights) ?? lights;
            var life = extras.AddComponent<BoardLife>();
            life.Floor = opt.FloorGlow > 0f ? floor : null;
            life.FloorGlow = opt.FloorGlow;
            life.Flicker = opt.Flicker;
            life.Lights = lights;
            AddMotes(extras.transform, opt);
            return true;
        }

        [Serializable] class LightDef { public float x = 0, y = 1, z = 0, r = 1, g = 1, b = 1, intensity = 1, range = 5; }
        [Serializable] class LightSet { public LightDef[] lights = null; }

        static Light[] AddLights(Transform parent, string dir, string file_)
        {
            var file = Resources.Load<TextAsset>(dir + file_);
            if (file == null) return new Light[0];
            LightSet set = null;
            try { set = JsonUtility.FromJson<LightSet>(file.text); }
            catch (Exception e) { Debug.LogWarning("Could not read " + dir + file_ + ".json: " + e.Message); }
            if (set == null || set.lights == null) return new Light[0];
            int existing = parent.GetComponentsInChildren<Light>().Length;
            QualitySettings.pixelLightCount = Mathf.Max(QualitySettings.pixelLightCount, existing + set.lights.Length + 1);
            var result = new Light[set.lights.Length];
            for (int i = 0; i < set.lights.Length; i++)
            {
                var d = set.lights[i];
                var go = new GameObject("PlaymatLight" + i);
                go.transform.SetParent(parent, false);
                go.transform.position = new Vector3(d.x, Mathf.Max(0.35f, d.y), d.z);
                var p = go.AddComponent<Light>();
                p.type = LightType.Point;
                p.color = new Color(d.r, d.g, d.b);
                p.intensity = d.intensity * 1.15f;
                p.range = d.range;
                p.shadows = LightShadows.None;
                p.renderMode = LightRenderMode.ForcePixel;
                p.cullingMask = ~(1 << TableView.CardLayer);
                result[i] = p;
            }
            return result;
        }

        /// <summary>Slow drifting specks above the board (pollen, snow, embers...). Cards are drawn over them.</summary>
        static void AddMotes(Transform parent, Option opt)
        {
            if (opt.Motes == Motes.None || !Settings.Ambience) return;
            var shader = Shader.Find("Sprites/Default");
            var dot = Skin.Texture("UI/glow");
            if (shader == null || dot == null) return;

            var go = new GameObject("Motes");
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            float life = 10f, rate = 6f, sizeMin = 0.05f, sizeMax = 0.11f, height = 0.5f, thick = 0.6f;
            float riseMin = 0.02f, riseMax = 0.10f, drift = 0.12f;
            switch (opt.Motes)
            {
                case Motes.Stars: rate = 5f; sizeMin = 0.04f; sizeMax = 0.10f; riseMin = 0.03f; riseMax = 0.12f; drift = 0.05f; break;
                case Motes.Snow: rate = 16f; life = 9f; sizeMin = 0.05f; sizeMax = 0.12f; height = 3.2f; thick = 0.4f; riseMin = -0.42f; riseMax = -0.24f; drift = 0.16f; break;
                case Motes.Embers: rate = 9f; life = 6f; sizeMin = 0.035f; sizeMax = 0.08f; height = 0.2f; thick = 0.2f; riseMin = 0.25f; riseMax = 0.6f; drift = 0.14f; break;
                case Motes.Wisps: rate = 4f; life = 12f; sizeMin = 0.06f; sizeMax = 0.14f; riseMin = 0.01f; riseMax = 0.07f; drift = 0.08f; break;
            }
            go.transform.position = new Vector3(0, height, 0);

            var main = ps.main;
            main.loop = true;
            main.prewarm = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.7f, life * 1.2f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            var dim = opt.MoteColor; dim.a *= 0.45f;
            main.startColor = new ParticleSystem.MinMaxGradient(dim, opt.MoteColor);
            main.maxParticles = 260;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var emission = ps.emission;
            emission.rateOverTime = rate;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(17.5f, thick, 10f);

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(-drift, drift);
            vel.y = new ParticleSystem.MinMaxCurve(riseMin, riseMax);
            vel.z = new ParticleSystem.MinMaxCurve(-drift * 0.6f, drift * 0.6f);

            var fade = new Gradient();
            fade.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.18f), new GradientAlphaKey(1f, 0.72f), new GradientAlphaKey(0f, 1f) });
            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = new ParticleSystem.MinMaxGradient(fade);

            var rend = go.GetComponent<ParticleSystemRenderer>();
            var mat = new Material(shader);
            mat.mainTexture = dot;
            rend.sharedMaterial = mat;
            rend.shadowCastingMode = ShadowCastingMode.Off;
            rend.receiveShadows = false;
            ps.Play();
        }

        /// <summary>Makes the imported model lie flat, centred, 17.6 m wide, with its ruins on the far side,
        /// whatever axis and unit conversion the FBX import applied.</summary>
        static void NormaliseBoard(GameObject go)
        {
            var floor = Find(go.transform, "Floor");
            if (floor == null) return;
            Bounds b = floor.GetComponent<Renderer>().bounds;
            if (b.size.y > b.size.z) // imported standing up
            {
                go.transform.Rotate(-90f, 0, 0, Space.World);
                b = floor.GetComponent<Renderer>().bounds;
                if (b.size.y > b.size.z) { go.transform.Rotate(180f, 0, 0, Space.World); b = floor.GetComponent<Renderer>().bounds; }
            }
            // leaves must be above the floor; if they ended up below it the model is upside down
            var leaves = Find(go.transform, "Leaves");
            if (leaves != null && leaves.GetComponent<Renderer>().bounds.center.y < floor.GetComponent<Renderer>().bounds.center.y)
                go.transform.Rotate(0, 0, 180f, Space.World);
            b = floor.GetComponent<Renderer>().bounds;
            float s = 17.6f / Mathf.Max(0.001f, b.size.x);
            go.transform.localScale *= s;
            // the ruins belong on the far side of the table
            var masonry = Find(go.transform, "Masonry");
            if (masonry != null && masonry.GetComponent<Renderer>().bounds.center.z < floor.GetComponent<Renderer>().bounds.center.z)
                go.transform.Rotate(0, 180f, 0, Space.World);
            b = floor.GetComponent<Renderer>().bounds;
            go.transform.position -= new Vector3(b.center.x, b.max.y, b.center.z);
        }

        static Transform Find(Transform t, string name)
        {
            if (t.name == name) return t;
            foreach (Transform c in t) { var r = Find(c, name); if (r != null) return r; }
            return null;
        }

        /// <summary>Gives every part of the model its material, chosen by the part's name. Returns the floor material.</summary>
        static Material ApplyMaterials(GameObject go, string dir, Option opt)
        {
            var floor = MakeMaterial(dir + "floor_albedo", dir + "floor_normal", opt.FloorGloss, 1f);
            if (opt.FloorGlow > 0f)
            {
                var glow = Resources.Load<Texture2D>(dir + "floor_emission");
                if (glow != null && floor.HasProperty("_EmissionMap"))
                {
                    floor.SetTexture("_EmissionMap", glow);
                    floor.SetColor("_EmissionColor", Color.white * opt.FloorGlow);
                    floor.EnableKeyword("_EMISSION");
                    floor.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
                }
            }
            var stone = MakeMaterial(dir + "stone_albedo", dir + "stone_normal", opt.StoneGloss, 0.8f);
            var leaf = MakeMaterial(dir + "leaf_atlas", null, 0.35f, 0f);
            Material mosaic = null, water = null, metal = null, glowA = null, glowB = null, ground = null, bark = null;
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                string n = r.gameObject.name;
                // the land around the board names its parts "Surround" + the same names as the board's
                if (n.StartsWith("Surround")) n = n.Substring("Surround".Length);
                var cast = ShadowCastingMode.On;
                if (n.StartsWith("Ground"))
                {
                    if (ground == null) ground = GroundMaterial(dir, opt);
                    r.sharedMaterial = ground;
                    cast = ShadowCastingMode.Off;
                }
                else if (n.StartsWith("Bark"))
                {
                    if (bark == null) bark = MakeMaterial(dir + "bark_albedo", dir + "bark_normal", 0.08f, 1f);
                    r.sharedMaterial = bark;
                }
                else if (n.StartsWith("Masonry")) r.sharedMaterial = stone;
                else if (n.StartsWith("Leaves")) r.sharedMaterial = leaf;
                else if (n.StartsWith("Canopy")) { r.sharedMaterial = leaf; cast = ShadowCastingMode.ShadowsOnly; }
                else if (n.StartsWith("Mosaic"))
                {
                    if (mosaic == null) mosaic = MakeMaterial(dir + "mosaic_albedo", dir + "mosaic_normal", opt.AccentGloss, 1f);
                    r.sharedMaterial = mosaic;
                }
                else if (n.StartsWith("Water"))
                {
                    if (water == null)
                    {
                        water = MakeMaterial(null, null, 0.95f, 0f);
                        water.color = opt.Water;
                        if (opt.WaterGlow.maxColorComponent > 0f) Emit(water, opt.WaterGlow * 1.2f);
                    }
                    r.sharedMaterial = water;
                    cast = ShadowCastingMode.Off;
                }
                else if (n.StartsWith("Metal"))
                {
                    if (metal == null)
                    {
                        metal = MakeMaterial(null, null, 0.62f, 0f);
                        metal.color = opt.Metal;
                        // only partly metallic: there is no sky here for a mirror finish to reflect
                        if (metal.HasProperty("_Metallic")) metal.SetFloat("_Metallic", 0.45f);
                    }
                    r.sharedMaterial = metal;
                }
                else if (n.StartsWith("GlowA"))
                {
                    if (glowA == null) { glowA = MakeMaterial(null, null, 0.4f, 0f); glowA.color = opt.GlowA; Emit(glowA, opt.GlowA * 1.3f); }
                    r.sharedMaterial = glowA;
                    cast = ShadowCastingMode.Off;
                }
                else if (n.StartsWith("GlowB"))
                {
                    if (glowB == null) { glowB = MakeMaterial(null, null, 0.4f, 0f); glowB.color = opt.GlowB; Emit(glowB, opt.GlowB * 1.3f); }
                    r.sharedMaterial = glowB;
                    cast = ShadowCastingMode.Off;
                }
                else { r.sharedMaterial = floor; if (n.StartsWith("Floor")) cast = ShadowCastingMode.Off; }
                r.shadowCastingMode = cast;
                r.receiveShadows = true;
            }
            return floor;
        }

        static Material GroundMaterial(string dir, Option opt)
        {
            var m = MakeMaterial(dir + "ground_albedo", dir + "ground_normal", opt.GroundGloss, 1f);
            var glow = Resources.Load<Texture2D>(dir + "ground_emission");
            if (glow != null && m.HasProperty("_EmissionMap"))
            {
                m.SetTexture("_EmissionMap", glow);
                m.SetColor("_EmissionColor", Color.white * opt.GroundGlow);
                m.EnableKeyword("_EMISSION");
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            }
            return m;
        }

        static void Emit(Material m, Color color)
        {
            if (!m.HasProperty("_EmissionColor")) return;
            m.SetColor("_EmissionColor", color);
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
        }

        static Material MakeMaterial(string albedo, string normal, float gloss, float bump)
        {
            var shader = Shader.Find("Standard") ?? Shader.Find("Legacy Shaders/Bumped Diffuse") ?? Shader.Find("Diffuse");
            var m = new Material(shader);
            var a = albedo != null ? Resources.Load<Texture2D>(albedo) : null;
            if (a != null) m.mainTexture = a;
            if (normal != null)
            {
                var n = Resources.Load<Texture2D>(normal);
                if (n != null && m.HasProperty("_BumpMap"))
                {
                    m.SetTexture("_BumpMap", n);
                    if (m.HasProperty("_BumpScale")) m.SetFloat("_BumpScale", bump);
                    m.EnableKeyword("_NORMALMAP");
                }
            }
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", gloss);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            return m;
        }
    }

    /// <summary>Keeps a 3D battlefield alive: the floor's glowing inlays breathe slowly and the small lights flicker.</summary>
    public class BoardLife : MonoBehaviour
    {
        public Material Floor;
        public float FloorGlow, Flicker;
        public Light[] Lights;
        float[] baseIntensity;

        void Start()
        {
            baseIntensity = new float[Lights != null ? Lights.Length : 0];
            for (int i = 0; i < baseIntensity.Length; i++) baseIntensity[i] = Lights[i] != null ? Lights[i].intensity : 0f;
        }

        void Update()
        {
            float t = Time.time;
            if (Floor != null) Floor.SetColor("_EmissionColor", Color.white * FloorGlow * (1f + 0.14f * Mathf.Sin(t * 1.1f)));
            if (Flicker <= 0f || Lights == null) return;
            for (int i = 0; i < Lights.Length; i++)
            {
                if (Lights[i] == null) continue;
                float n = Mathf.PerlinNoise(t * 3.3f, i * 7.31f) - 0.5f;
                Lights[i].intensity = baseIntensity[i] * (1f + Flicker * 2f * n);
            }
        }
    }
}
