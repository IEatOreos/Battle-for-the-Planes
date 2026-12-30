// Battle for the Planes - the pack opening's 3D foil pouch, and its sounds.
//
// The pouch (see PackWrap.cs for the sheets and their tear) lives far below the scene on two layers of its own,
// with its own camera that draws only it, into two transparent render textures shown in the opening overlay:
// the back sheet under the card stack and the front sheet over it, so the stack sits inside the pack until the
// front tears open. The overlay's units are the camera's units at the pouch's depth, so a point placed at
// (x, y) in the overlay lands on screen exactly where a UI element at (x, y) would. One shared material per
// sheet; each pouch sets its own print and highlights with a MaterialPropertyBlock.
//
// PackSounds plays the opening's cues (Resources/Audio/pack/<cue>.wav, listed in docs/art-slots.md); a cue
// without a file is silent. Queued cues are dropped when the opening is skipped or closed.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Planes
{
    public sealed class PackPouch3D : IPackWrap
    {
        const int FrontLayer = 31, BackLayer = 30;
        const float Fov = 20f;
        static readonly Vector2 Region = new Vector2(1400f, 1080f);   // the part of the overlay the pouch can reach
        static Material frontMat, backMat, compositeMat;

        readonly PackFront front;
        readonly PouchSheet frontSheet, backSheet;
        readonly GameObject rig;
        readonly Transform pouch;
        readonly Camera cam;
        readonly Mesh frontMesh, backMesh;
        readonly MeshRenderer frontR, backR;
        readonly RenderTexture frontRT, backRT;
        readonly RawImage frontImg, backImg;
        readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        readonly Text code;        // a plain pack's set code, as the strip writes it (null: the front has a print)
        bool gone;
        float lastSwell;
        static Texture crinkle;

        /// <summary>The 3D pouch, or null where it cannot be drawn (the caller then uses FlatPackWrap).</summary>
        public static IPackWrap TryCreate(RectTransform backHost, RectTransform frontHost, PackFront front)
        {
            try
            {
                if (frontMat == null)
                {
                    var foil = Resources.Load<Shader>("Shaders/PackFoil");
                    var comp = Resources.Load<Shader>("Shaders/PackComposite");
                    if (foil == null || !foil.isSupported || comp == null || !comp.isSupported) return null;
                    frontMat = new Material(foil) { name = "PackFoilFront" };
                    frontMat.SetFloat("_Mode", 0f);
                    backMat = new Material(foil) { name = "PackFoilBack" };
                    backMat.SetFloat("_Mode", 1f);
                    compositeMat = new Material(comp) { name = "PackComposite" };
                }
                return new PackPouch3D(backHost, frontHost, front);
            }
            catch (Exception e)
            {
                Debug.LogWarning("The 3D pack could not be made, using the flat one: " + e.Message);
                return null;
            }
        }

        PackPouch3D(RectTransform backHost, RectTransform frontHost, PackFront front)
        {
            this.front = front;
            frontSheet = new PouchSheet(front, false, true);
            backSheet = new PouchSheet(front, true, true);

            // render textures at the screen's own sharpness (capped), the front one smoothed more
            var canvas = frontHost.GetComponentInParent<Canvas>();
            float px = canvas != null ? canvas.rootCanvas.scaleFactor : Screen.height / 1080f;
            px = Mathf.Clamp(px, 0.5f, 1.5f);
            int w = Mathf.RoundToInt(Region.x * px), h = Mathf.RoundToInt(Region.y * px);
            frontRT = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4, name = "PackPouchFront" };
            backRT = new RenderTexture(w, h, 16, RenderTextureFormat.ARGB32) { antiAliasing = 2, name = "PackPouchBack" };
            frontRT.Create();
            backRT.Create();
            backImg = Show("FoilBack", backHost, backRT);
            frontImg = Show("FoilFront", frontHost, frontRT);
            if (front.Plain)
            {
                code = UIKit.Title("Code", frontHost, PackProducts.SetOf(front.Set), 60, new Color(1, 1, 1, 0f));
                code.rectTransform.sizeDelta = new Vector2(300, 90);
                code.raycastTarget = false;
                MenuKit.Shadowed(code, 1f);
            }

            rig = new GameObject("PackPouchRig");
            rig.transform.position = new Vector3(0f, -20000f, 0f);
            pouch = new GameObject("Pouch").transform;
            pouch.SetParent(rig.transform, false);
            frontMesh = Build(frontSheet, "PackPouchFront");
            backMesh = Build(backSheet, "PackPouchBack");
            frontR = Part("Front", frontMesh, frontMat, FrontLayer);
            backR = Part("Back", backMesh, backMat, BackLayer);

            var camGo = new GameObject("PackPouchCamera");
            camGo.transform.SetParent(rig.transform, false);
            float dist = Region.y / 2f / Mathf.Tan(Fov * 0.5f * Mathf.Deg2Rad);
            camGo.transform.localPosition = new Vector3(0f, 0f, -dist);
            cam = camGo.AddComponent<Camera>();
            cam.enabled = false;                       // drawn by hand, twice a frame
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            cam.fieldOfView = Fov;
            cam.aspect = Region.x / Region.y;
            cam.nearClipPlane = dist - 900f;
            cam.farClipPlane = dist + 900f;
            cam.allowHDR = false;
            cam.allowMSAA = true;
            cam.useOcclusionCulling = false;
            cam.cullingMask = 0;
        }

        static RawImage Show(string name, RectTransform host, RenderTexture rt)
        {
            var img = UIKit.Rect(name, host).gameObject.AddComponent<RawImage>();
            img.rectTransform.Place(0f, 0f, Region.x, Region.y);
            img.texture = rt;
            img.material = compositeMat;
            img.raycastTarget = false;
            return img;
        }

        static Mesh Build(PouchSheet s, string name)
        {
            var m = new Mesh { name = name };
            m.MarkDynamic();
            m.vertices = s.Pos;
            m.normals = s.Nrm;
            m.uv = s.Uv;
            m.triangles = s.Tris;
            m.RecalculateBounds();
            return m;
        }

        MeshRenderer Part(string name, Mesh mesh, Material mat, int layer)
        {
            var go = new GameObject(name);
            go.layer = layer;
            go.transform.SetParent(pouch, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            return r;
        }

        public void Show(PouchPose pose)
        {
            if (gone) return;
            pouch.localPosition = new Vector3(pose.Center.x, pose.Center.y, 0f);
            pouch.localRotation = Quaternion.AngleAxis(pose.Roll, Vector3.forward) * Quaternion.AngleAxis(pose.Yaw, Vector3.up);
            float k = Mathf.Max(0.001f, pose.Scale);
            pouch.localScale = new Vector3(k * (1f - pose.Squash), k * (1f + pose.Stretch), k);

            frontSheet.Deform(pose.Tear, 1.3f, pose.Swell);
            frontMesh.vertices = frontSheet.Pos;
            frontMesh.normals = frontSheet.Nrm;
            frontMesh.RecalculateBounds();
            if (pose.Swell != lastSwell)
            {
                lastSwell = pose.Swell;
                backSheet.Deform(0f, 0f, pose.Swell);
                backMesh.vertices = backSheet.Pos;
                backMesh.normals = backSheet.Nrm;
                backMesh.RecalculateBounds();
            }

            block.Clear();
            block.SetTexture("_MainTex", front.Print != null ? front.Print : Texture2D.whiteTexture);
            block.SetColor("_Tint", front.Print != null ? Color.white : front.Tint);
            block.SetFloat("_GlintPos", pose.GlintAt);
            block.SetFloat("_Glint", pose.Glint);
            block.SetFloat("_Backlight", pose.Backlight);
            block.SetFloat("_Seam", pose.Seam);
            block.SetFloat("_SheenPos", pose.SheenAt);
            block.SetFloat("_Sheen", pose.Sheen);
            block.SetTexture("_BackTex", front.Back != null ? front.Back : Texture2D.blackTexture);
            block.SetFloat("_HasBack", front.Back != null ? 1f : 0f);
            block.SetTexture("_InsideTex", front.Inside != null ? front.Inside : Texture2D.whiteTexture);
            block.SetFloat("_HasInside", front.Inside != null ? 1f : 0f);
            if (crinkle == null) crinkle = ArtSlots.Texture("pack/foil_crinkle");
            block.SetTexture("_CrinkleTex", crinkle != null ? crinkle : Texture2D.grayTexture);
            frontR.SetPropertyBlock(block);
            backR.SetPropertyBlock(block);
            backR.enabled = pose.ShowBack;

            var a = new Color(1f, 1f, 1f, Mathf.Clamp01(pose.Alpha));
            frontImg.color = a;
            backImg.color = a;
            if (code != null)
            {
                // it rides on the front, and goes as the front tears
                code.rectTransform.anchoredPosition = pose.Center;
                code.rectTransform.localScale = new Vector3(pose.Scale * Mathf.Cos(pose.Yaw * Mathf.Deg2Rad), pose.Scale, 1f);
                code.rectTransform.localEulerAngles = new Vector3(0f, 0f, pose.Roll);
                code.color = new Color(1, 1, 1, 0.92f * a.a * (1f - Mathf.Clamp01(pose.Tear * 4f)));
            }
            if (pose.Alpha <= 0f) return;
            cam.targetTexture = backRT;
            cam.cullingMask = 1 << BackLayer;
            cam.Render();
            cam.targetTexture = frontRT;
            cam.cullingMask = 1 << FrontLayer;
            cam.Render();
            cam.targetTexture = null;
        }

        public void Dispose()
        {
            if (gone) return;
            gone = true;
            if (rig != null) UnityEngine.Object.Destroy(rig);
            if (frontMesh != null) UnityEngine.Object.Destroy(frontMesh);
            if (backMesh != null) UnityEngine.Object.Destroy(backMesh);
            if (frontImg != null) UnityEngine.Object.Destroy(frontImg.gameObject);
            if (backImg != null) UnityEngine.Object.Destroy(backImg.gameObject);
            if (code != null) UnityEngine.Object.Destroy(code.gameObject);
            if (frontRT != null) { frontRT.Release(); UnityEngine.Object.Destroy(frontRT); }
            if (backRT != null) { backRT.Release(); UnityEngine.Object.Destroy(backRT); }
        }
    }

    /// <summary>The opening's sound cues (Resources/Audio/pack/<cue>.wav, or takes <cue>_01, _02, _03 picked at
    /// random; a cue with a folder, "pack_obs/Hobbit/P02_Deal", is one recorded take under Resources/Audio), played at their time on the opening's own clock through a few voices, so overlapping sounds and
    /// their small pitch changes never cut each other off. A cue with no file is silent.</summary>
    public sealed class PackSounds
    {
        const int Voices = 12;
        static readonly Dictionary<string, AudioClip[]> clips = new Dictionary<string, AudioClip[]>();
        static readonly Dictionary<string, int> lastTake = new Dictionary<string, int>();
        static readonly System.Random dice = new System.Random();
        static AudioSource shared;
        readonly AudioSource[] voices = new AudioSource[Voices];
        readonly AudioSource bed;
        float bedTarget, bedLevel;
        readonly List<Cue> queue = new List<Cue>();

        struct Cue { public float At, Jitter, Volume; public string Name; }

        public PackSounds(GameObject host)
        {
            for (int i = 0; i < Voices; i++) voices[i] = Voice(host);
            bed = Voice(host);
            bed.loop = true;
            bed.volume = 0f;
        }

        static AudioSource Voice(GameObject host)
        {
            var a = host.AddComponent<AudioSource>();
            a.playOnAwake = false;
            a.spatialBlend = 0f;
            return a;
        }

        static AudioClip[] Clips(string cue)
        {
            AudioClip[] c;
            if (clips.TryGetValue(cue, out c)) return c;
            var found = new List<AudioClip>();
            // a cue with a folder is a recorded take under Audio/ ("pack_obs/StarTrek/P01_Deal"), always one file
            if (cue.IndexOf('/') >= 0)
            {
                var rec = Resources.Load<AudioClip>("Audio/" + cue);
                clips[cue] = c = rec != null ? new[] { rec } : new AudioClip[0];
                return c;
            }
            var one = Resources.Load<AudioClip>("Audio/pack/" + cue);
            if (one != null) found.Add(one);
            for (int i = 1; i <= 3; i++)
            {
                var take = Resources.Load<AudioClip>("Audio/pack/" + cue + "_0" + i);
                if (take != null) found.Add(take);
            }
            clips[cue] = c = found.ToArray();
            return c;
        }

        /// <summary>Plays a cue when the clock reaches at (at once if it has), its pitch varied by up to
        /// jitter (0.045 = 4.5%) so a sound repeated many times never sounds like one recording.</summary>
        public void Play(string cue, float at, float jitter = 0f, float volume = 1f)
        {
            if (Clips(cue).Length == 0) return;      // no file yet: nothing to queue
            queue.Add(new Cue { At = at, Name = cue, Jitter = jitter, Volume = volume });
        }

        /// <summary>A looping bed under the opening (ambient_chamber), faded in or out.</summary>
        public void Ambience(string cue, bool on)
        {
            var c = Clips(cue);
            if (c.Length == 0 || bed == null) return;
            if (on && bed.clip != c[0]) { bed.clip = c[0]; bed.Play(); }
            bedTarget = on ? 0.55f : 0f;
        }

        public void Update(float clock)
        {
            for (int i = queue.Count - 1; i >= 0; i--)
            {
                if (queue[i].At > clock) continue;
                var q = queue[i];
                queue.RemoveAt(i);
                var c = Clips(q.Name);
                if (c.Length == 0) continue;
                var v = FreeVoice();
                if (v == null) continue;
                v.pitch = 1f + q.Jitter * (float)(dice.NextDouble() * 2.0 - 1.0);
                v.volume = q.Volume;
                v.clip = c[Take(q.Name, c.Length)];
                v.Play();
            }
            if (bed != null && bed.clip != null)
            {
                bedLevel = Mathf.MoveTowards(bedLevel, bedTarget, Time.unscaledDeltaTime * 0.8f);
                bed.volume = bedLevel;
                if (bedLevel <= 0f && bedTarget <= 0f && bed.isPlaying) bed.Stop();
            }
        }

        /// <summary>A silent voice, else the one closest to finishing, so a long reveal chime is never cut off by
        /// the quick landings and flips that follow it.</summary>
        AudioSource FreeVoice()
        {
            AudioSource best = null;
            float left = float.MaxValue;
            foreach (var v in voices)
            {
                if (v == null) continue;
                if (!v.isPlaying || v.clip == null) return v;
                float l = (v.clip.length - v.time) / Mathf.Max(0.01f, Mathf.Abs(v.pitch));
                if (l < left) { left = l; best = v; }
            }
            return best;
        }

        /// <summary>Which take of a cue to play: random, but never the same take twice in a row.</summary>
        static int Take(string cue, int takes)
        {
            if (takes <= 1) return 0;
            int last;
            if (!lastTake.TryGetValue(cue, out last)) last = -1;
            int pick = dice.Next(last >= 0 ? takes - 1 : takes);
            if (last >= 0 && pick >= last) pick++;
            lastTake[cue] = pick;
            return pick;
        }

        /// <summary>Drops every queued cue; what is still sounding (a long recorded deal or reveal) fades out over a
        /// moment instead of stopping dead (the ambience fades on its own). Nothing skipped is played later.</summary>
        public void Cancel()
        {
            queue.Clear();
            foreach (var v in voices)
            {
                if (v == null) continue;
                if (v.isPlaying && v.clip != null) Tails.Fade(v, 0.18f);
                v.Stop();
            }
        }

        /// <summary>Carries a sound on, from where it is, on a voice that outlives the opening, fading to silence:
        /// so skipping, closing or leaving the page mid-sound never ends in a click.</summary>
        sealed class Tails : MonoBehaviour
        {
            static Tails host;
            readonly List<AudioSource> fading = new List<AudioSource>();
            readonly List<float> rate = new List<float>();

            public static void Fade(AudioSource from, float seconds)
            {
                if (host == null)
                {
                    var go = new GameObject("PackSoundTails");
                    UnityEngine.Object.DontDestroyOnLoad(go);
                    host = go.AddComponent<Tails>();
                }
                AudioSource v = null;
                foreach (var a in host.GetComponents<AudioSource>()) if (!a.isPlaying) { v = a; break; }
                if (v == null) v = Voice(host.gameObject);
                v.clip = from.clip;
                v.pitch = from.pitch;
                v.volume = from.volume;
                v.time = Mathf.Min(from.time, Mathf.Max(0f, from.clip.length - 0.01f));
                v.Play();
                int i = host.fading.IndexOf(v);
                if (i < 0) { host.fading.Add(v); host.rate.Add(0f); i = host.fading.Count - 1; }
                host.rate[i] = from.volume / Mathf.Max(0.02f, seconds);
            }

            void Update()
            {
                float dt = Time.unscaledDeltaTime;
                for (int i = fading.Count - 1; i >= 0; i--)
                {
                    var v = fading[i];
                    if (v == null) { fading.RemoveAt(i); rate.RemoveAt(i); continue; }
                    v.volume = Mathf.MoveTowards(v.volume, 0f, rate[i] * dt);
                    if (v.volume > 0f && v.isPlaying) continue;
                    v.Stop();
                    fading.RemoveAt(i);
                    rate.RemoveAt(i);
                }
            }
        }

        /// <summary>A cue played straight away outside an opening (the pack under the cursor on the Packs page).</summary>
        public static void Now(string cue, float jitter = 0.04f, float volume = 0.8f)
        {
            var c = Clips(cue);
            if (c.Length == 0) return;
            if (shared == null)
            {
                var go = new GameObject("PackSoundsShared");
                UnityEngine.Object.DontDestroyOnLoad(go);
                shared = Voice(go);
            }
            shared.pitch = 1f + jitter * (float)(dice.NextDouble() * 2.0 - 1.0);
            shared.PlayOneShot(c[Take(cue, c.Length)], volume);
        }
    }
}
