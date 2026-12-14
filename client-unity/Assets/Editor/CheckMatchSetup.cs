using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Planes.EditorTools
{
    // Checks the battle setup window's art and shader: every picture is there, imported at full size with the
    // settings from MenuArtImportSettings, the plate shader compiles, and the fonts load. Run it from the menu or
    // with  Unity -batchmode -quit -projectPath client-unity -executeMethod Planes.EditorTools.CheckMatchSetup.Run
    public static class CheckMatchSetup
    {
        // key -> size in pixels (the art is drawn at 2x the 1920 x 1080 reference)
        static readonly Dictionary<string, Vector2Int> Art = new Dictionary<string, Vector2Int>
        {
            { "match/banner_mask", new Vector2Int(720, 1408) }, { "match/deck", new Vector2Int(720, 1408) },
            { "match/opponent", new Vector2Int(720, 1408) }, { "match/field", new Vector2Int(1952, 1112) },
            { "match/field_mask", new Vector2Int(1952, 1112) }, { "match/header", new Vector2Int(1800, 84) },
            { "match/selected", new Vector2Int(344, 208) }, { "match/next", new Vector2Int(88, 160) },
            { "match/change", new Vector2Int(536, 120) }, { "match/edit", new Vector2Int(536, 120) },
            { "match/dawn", new Vector2Int(756, 1008) }, { "match/mage", new Vector2Int(756, 1008) },
            { "home/play", new Vector2Int(720, 224) },
        };

        [MenuItem("Tools/Battle for the Planes/Check Match Setup art")]
        public static void Run()
        {
            var problems = new List<string>();
            foreach (var kv in Art)
            {
                string path = "Assets/Resources/Art/" + kv.Key + ".png";
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                var tex = Resources.Load<Texture2D>("Art/" + kv.Key);
                if (importer == null || tex == null) { problems.Add(kv.Key + ": missing"); continue; }
                if (tex.width != kv.Value.x || tex.height != kv.Value.y)
                    problems.Add(kv.Key + ": imported at " + tex.width + " x " + tex.height + ", expected " + kv.Value.x + " x " + kv.Value.y);
                if (!kv.Key.StartsWith("match/")) continue;
                if (importer.npotScale != TextureImporterNPOTScale.None) problems.Add(kv.Key + ": NPOT scaling is on");
                if (importer.wrapMode != TextureWrapMode.Clamp) problems.Add(kv.Key + ": not clamped");
                if (!importer.sRGBTexture) problems.Add(kv.Key + ": not sRGB");
                if (importer.maxTextureSize < 4096) problems.Add(kv.Key + ": max size " + importer.maxTextureSize);
                if (!importer.alphaIsTransparency) problems.Add(kv.Key + ": alpha is not transparency");
                if (importer.filterMode != FilterMode.Bilinear) problems.Add(kv.Key + ": filter " + importer.filterMode);
            }

            var shader = Resources.Load<Shader>("Shaders/UIBrighten");
            if (shader == null) problems.Add("Shaders/UIBrighten: missing");
            else if (ShaderUtil.ShaderHasError(shader)) problems.Add("Shaders/UIBrighten: does not compile");

            foreach (var font in new[] { "Cinzel-Medium", "AlegreyaSans-Regular" })
                if (Resources.Load<Font>("Fonts/" + font) == null) problems.Add("Fonts/" + font + ": missing");

            if (problems.Count == 0) Debug.Log("CheckMatchSetup: all " + Art.Count + " pictures, the plate shader and the fonts are fine.");
            else
            {
                foreach (var p in problems) Debug.LogError("CheckMatchSetup: " + p);
                if (Application.isBatchMode) EditorApplication.Exit(1);
                else throw new Exception("CheckMatchSetup: " + problems.Count + " problem(s), see the Console.");
            }
        }
    }
}
