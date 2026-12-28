using System.IO;
using AeroSimVR.World;
using UnityEngine;

namespace AeroSimVR.Editor
{
    /// <summary>Review captures of the sortie scene from given viewpoints and weather, in edit mode.</summary>
    public static class WorldShots
    {
        public static void Shot(string file, Vector3 from, Vector3 to, WeatherKind weather, float fov = 60f, int w = 960, int h = 540, bool night = false)
        {
            var wc = Object.FindAnyObjectByType<WeatherController>(); if (wc != null) wc.Apply(weather, night); SceneLamp.Publish();
            var go = new GameObject("Shot") { hideFlags = HideFlags.HideAndDontSave }; var cam = go.AddComponent<Camera>();
            go.transform.position = from; go.transform.LookAt(to); cam.fieldOfView = fov; cam.nearClipPlane = .1f; cam.farClipPlane = 120000f; cam.clearFlags = CameraClearFlags.Skybox;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 }; cam.targetTexture = rt; cam.Render(); cam.Render();
            var old = RenderTexture.active; RenderTexture.active = rt; var t = new Texture2D(w, h, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, w, h), 0, 0); t.Apply(); RenderTexture.active = old;
            File.WriteAllBytes(file, t.EncodeToPNG()); Object.DestroyImmediate(t); cam.targetTexture = null; Object.DestroyImmediate(go); rt.Release();
        }

        /// <summary>Standard set into a folder.</summary>
        public static void Set(string dir)
        {
            Directory.CreateDirectory(dir); var t = Object.FindAnyObjectByType<WorldTerrain>(); var r = t.canyonRoute; Vector3 up = Vector3.up;
            Shot(dir + "/1_field.png", new Vector3(-60, 45, -500), new Vector3(-60, 0, 700), WeatherKind.Clear);
            Shot(dir + "/2_air.png", new Vector3(0, 1500, 1500), r[60] + up * 400, WeatherKind.Clear);
            Shot(dir + "/3_canyon.png", r[70] + up * 140, r[105] + up * 130, WeatherKind.Clear);
            Shot(dir + "/4_bridge.png", r[(int)(r.Length * .42f) - 22] + up * 110, r[(int)(r.Length * .42f)] + up * 150, WeatherKind.GoldenHour);
            Shot(dir + "/5_lake.png", r[r.Length - 25] + up * 260, t.lakeCentre + new Vector3(1200, 0, 1500), WeatherKind.Snow);
            Shot(dir + "/6_storm.png", r[150] + up * 600, r[210] + up * 200, WeatherKind.Storm);
        }
    }
}
