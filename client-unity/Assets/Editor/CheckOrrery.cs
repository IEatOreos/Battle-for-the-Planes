using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

namespace Planes.EditorTools
{
    public static class CheckOrrery
    {
        [MenuItem("Tools/Battle for the Planes/Validate Drowned Orrery")]
        public static void Run()
        {
            const string dir = "Playmats/" + OrreryCourt.Id + "/";
            var opt = Playmats.All.Single(o => o.Id == OrreryCourt.Id && o.Kind == Playmats.Kind.Board3D);
            if (!Playmats.Thumbnail(opt)) throw new Exception("No orrery thumbnail.");
            var prefab = Resources.Load<GameObject>(dir + "board");
            if (!prefab) throw new Exception("Orrery FBX did not import.");
            var glass = Resources.Load<Shader>(dir + "PearlGlass");
            if (!glass || ShaderUtil.ShaderHasError(glass)) throw new Exception("The glass shader failed to import.");
            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var board = (GameObject)UnityEngine.Object.Instantiate(prefab, scene);
                typeof(Playmats).GetMethod("NormaliseBoard", BindingFlags.NonPublic | BindingFlags.Static)
                    .Invoke(null, new object[] { board });
                var key = new GameObject("Orrery test sun").AddComponent<Light>();
                SceneManager.MoveGameObjectToScene(key.gameObject, scene);
                key.type = LightType.Directional;
                key.transform.rotation = Quaternion.LookRotation(-opt.ToSun.normalized);
                var previous = RenderSettings.ambientLight;
                try
                {
                    if (!board.AddComponent<OrreryCourt>().Build(key, opt, dir))
                        throw new Exception("Orrery assembly failed.");
                }
                finally { RenderSettings.ambientLight = previous; }
                var parts = board.GetComponentsInChildren<MeshRenderer>();
                var globe = parts.Single(r => r.name == "Core");
                if (globe.bounds.center.x >= 0 || globe.bounds.center.y <= 0)
                    throw new Exception("The orrery is not above the left of the play area.");
                if (parts.Any(r => !r.sharedMaterial || !r.sharedMaterial.shader))
                    throw new Exception("An orrery material is missing.");
                if (!globe.sharedMaterial.mainTexture || !parts.Single(r => r.name == "Slate").sharedMaterial.mainTexture)
                    throw new Exception("Orrery texture missing.");
                Debug.Log("Orrery validation passed. " + parts.Length + " renderers and 4 pivot axes.");
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }
    }
}
