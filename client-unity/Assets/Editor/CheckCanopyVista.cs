using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Planes.EditorTools
{
    public static class CheckCanopyVista
    {
        [MenuItem("Tools/Battle for the Planes/Validate Canopy Vista")]
        public static void Run()
        {
            var opt = Playmats.All.Single(o => o.Id == "canopy-vista" && o.Kind == Playmats.Kind.Image);
            if (!Playmats.Thumbnail(opt)) throw new Exception("No Canopy Vista thumbnail.");
            var art = Resources.Load<Texture2D>("Playmats/" + opt.Id);
            if (!art) throw new Exception("Canopy Vista art did not import.");
            if (art.width != 1672 || art.height != 941)
                throw new Exception("Canopy Vista art imported at " + art.width + " x " + art.height + " (scaled?).");
            var shader = Resources.Load<Shader>("Playmats/" + opt.SkyShader);
            if (!shader) throw new Exception("CanopyVista.shader did not import.");
            if (ShaderUtil.ShaderHasError(shader))
            {
                foreach (var m in ShaderUtil.GetShaderMessages(shader)) Debug.LogError(m.message + " line " + m.line);
                throw new Exception("CanopyVista.shader has errors.");
            }
            if (!shader.isSupported) throw new Exception("CanopyVista.shader is not supported on this graphics API.");
            Debug.Log("Canopy Vista validation passed: " + art.width + " x " + art.height + ", shader " + shader.name + ".");
        }
    }
}
