// Battle for the Planes - the pack opening's 3D foil pouch, and its sounds.
//
// The pouch (see PackWrap.cs for the sheets and their tear) lives far below the scene on two layers of its own,
// with its own camera that draws only it, into two transparent render textures shown in the opening overlay:
// the back sheet under the card stack and the front sheet over it, so the stack sits inside the pack until the
// front tears open. The overlay's units are the camera's units at the pouch's depth, so a point placed at
// (x, y) in the overlay lands on screen exactly where a UI element at (x, y) would. One shared material per
// sheet; each pouch sets its own print and highlights with a MaterialPropertyBlock.
//
// PackSounds plays the opening's cues (Resources/Audio/pack/<cue>: foil, snap, impact, flick, rare, mythic) when
// those clips exist; until then it is silent. Queued cues are dropped when the opening is skipped or closed.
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
        bool gone;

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
            pouch.localScale = Vector3.one * Mathf.Max(0.001f, pose.Scale);

            frontSheet.Deform(pose.Tear, 1.3f);
            frontMesh.vertices = frontSheet.Pos;
            frontMesh.normals = frontSheet.Nrm;
            frontMesh.RecalculateBounds();

            block.Clear();
            block.SetTexture("_MainTex", front.Print != null ? front.Print : Texture2D.whiteTexture);
            block.SetColor("_Tint", front.Print != null ? Color.white : front.Tint);
            block.SetFloat("_GlintPos", pose.GlintAt);
            block.SetFloat("_Glint", pose.Glint);
            block.SetFloat("_Backlight", pose.Backlight);
            frontR.SetPropertyBlock(block);
            backR.SetPropertyBlock(block);
            backR.enabled = pose.ShowBack;

            var a = new Color(1f, 1f, 1f, Mathf.Clamp01(pose.Alpha));
            frontImg.color = a;
            backImg.color = a;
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
            if (frontRT != null) { frontRT.Release(); UnityEngine.Object.Destroy(frontRT); }
            if (backRT != null) { backRT.Release(); UnityEngine.Object.Destroy(backRT); }
        }
    }

    /// <summary>The opening's sound cues, played at their time on the opening's own clock.</summary>
    public sealed class PackSounds
    {
        static readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        readonly AudioSource source;
        readonly List<KeyValuePair<float, string>> queue = new List<KeyValuePair<float, string>>();

        public PackSounds(GameObject host)
        {
            source = host.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
        }

        static AudioClip Clip(string cue)
        {
            AudioClip c;
            if (!clips.TryGetValue(cue, out c)) clips[cue] = c = Resources.Load<AudioClip>("Audio/pack/" + cue);
            return c;
        }

        /// <summary>Plays a cue when the clock reaches at (at once if it has).</summary>
        public void Play(string cue, float at)
        {
            if (Clip(cue) == null) return;      // no clip yet: nothing to queue
            queue.Add(new KeyValuePair<float, string>(at, cue));
        }

        public void Update(float clock)
        {
            for (int i = queue.Count - 1; i >= 0; i--)
            {
                if (queue[i].Key > clock) continue;
                var c = Clip(queue[i].Value);
                queue.RemoveAt(i);
                if (c != null && source != null) source.PlayOneShot(c);
            }
        }

        /// <summary>Drops every queued cue and stops what is playing.</summary>
        public void Cancel()
        {
            queue.Clear();
            if (source != null) source.Stop();
        }
    }
}
