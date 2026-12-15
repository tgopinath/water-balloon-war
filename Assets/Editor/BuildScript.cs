using System;
using System.IO;
using System.Linq;
using WaterBalloonWar.Characters;
using WaterBalloonWar.Gameplay;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace WaterBalloonWar.EditorTools
{
    /// <summary>Batch builds and art screenshots. See Tools/unity.sh.</summary>
    public static class BuildScript
    {
        [MenuItem("Water Balloon War/Build Android APK")]
        public static void BuildAndroidApk()
        {
            ProjectSetup.Apply();
            string output = $"Builds/Android/WaterBalloonWar-{PlayerSettings.bundleVersion}.apk";
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)));
            EditorUserBuildSettings.buildAppBundle = false;
            PlayerSettings.Android.useCustomKeystore = false; // debug key: sideload/testing only
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                locationPathName = output,
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                options = BuildOptions.None
            });
            var s = report.summary;
            Debug.Log($"[WB] Build {s.result}: {s.outputPath} ({s.totalSize / (1024f * 1024f):0.0} MB, {s.totalErrors} errors, {s.totalTime})");
            if (Application.isBatchMode) EditorApplication.Exit(s.result == BuildResult.Succeeded ? 0 : 1);
        }

        /// <summary>macOS build used as a headless host for two-player tests: run with -batchmode -nographics -kkHost &lt;session&gt;.</summary>
        public static void BuildMacHost()
        {
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                locationPathName = "Builds/MacHost/WaterBalloonHost.app",
                target = BuildTarget.StandaloneOSX,
                targetGroup = BuildTargetGroup.Standalone,
                options = BuildOptions.None
            });
            Debug.Log($"[WB] Mac host build {report.summary.result}");
            if (Application.isBatchMode) EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
        }

        /// <summary>Diagnostics: strip components of the types named in -wbStrip a,b,c from the arena scene, then build the Mac host.</summary>
        public static void BuildMacHostStripped()
        {
            var args = System.Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-wbStrip");
            var names = i >= 0 ? args[i + 1].Split(',') : new string[0];
            var scene = EditorSceneManager.OpenScene(ProjectSetup.ArenaScene);
            int n = 0;
            foreach (var c in Object.FindObjectsByType<Component>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (c != null && names.Contains(c.GetType().Name)) { Object.DestroyImmediate(c); n++; }
            int g = Array.IndexOf(args, "-wbStripGo");
            var gos = g >= 0 ? args[g + 1].Split(',') : new string[0];
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (t != null && gos.Contains(t.name)) { Object.DestroyImmediate(t.gameObject); n++; }
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[WB] Stripped {n} component(s)/object(s): {string.Join(",", names)} {string.Join(",", gos)}");
            BuildMacHost();
        }

        /// <summary>Renders the arena with placeholder fighters from three angles into Documentation/Screenshots.</summary>
        [MenuItem("Water Balloon War/Capture Screenshots")]
        public static void CaptureScreenshots()
        {
            try
            {
                EditorSceneManager.OpenScene(ProjectSetup.ArenaScene);
                var match = Object.FindAnyObjectByType<MatchManager>();
                // six characters posed around the pool and deck
                var spots = new[] { new Vector3(-8.5f, 0, 2.5f), new Vector3(-3.5f, -0.6f, -2f), new Vector3(-11f, 0, -4f), new Vector3(4f, -0.6f, -1f), new Vector3(9.5f, 0, 3.5f), new Vector3(7f, 0, -8f) };
                for (int i = 0; i < 6; i++)
                {
                    var p = spots[i]; p.y = WaterBalloonWar.Gameplay.ParkLayout.GroundHeight(p.x, p.z);
                    Vector3 face = new Vector3(i % 2 == 0 ? 1 : -1, 0, 0.3f);
                    var f = (Component)PrefabUtility.InstantiatePrefab(match.SeatPrefabs[i]);
                    f.transform.SetPositionAndRotation(p, Quaternion.LookRotation(face));
                }
                var bucket = match.BucketView; if (bucket != null) { bucket.SetActive(true); bucket.transform.position = WaterBalloonWar.Gameplay.ParkLayout.BucketSpot + Vector3.up * 0.4f; }
                var cam = Camera.main;
                Directory.CreateDirectory("Documentation/Screenshots");
                Vector3 play = new Vector3(-4f, 0, 0);
                Shot(cam, play + new Vector3(0, 15.5f, -10.5f), play + Vector3.up * 0.8f, "lagoon_gameplay_view.png"); // warm-up
                Shot(cam, play + new Vector3(0, 15.5f, -10.5f), play + Vector3.up * 0.8f, "lagoon_gameplay_view.png");
                Shot(cam, new Vector3(0, 40, -38), new Vector3(0, 0, 3), "lagoon_overview.png");
                Shot(cam, new Vector3(9, 9, -3), new Vector3(0, 3, 8), "lagoon_slide_tower.png");
                Shot(cam, new Vector3(-20, 9, -6), new Vector3(-20, 0, 3), "lagoon_blue_base.png");
                Shot(cam, new Vector3(0, 7, -24), new Vector3(0, 1, -11), "lagoon_beach.png");
                Debug.Log("[WB] Screenshots written.");
                if (Application.isBatchMode) EditorApplication.Exit(0);
            }
            catch (Exception e) { Debug.LogException(e); if (Application.isBatchMode) EditorApplication.Exit(1); }
        }

        static void Shot(Camera cam, Vector3 pos, Vector3 look, string file)
        {
            cam.transform.position = pos;
            cam.transform.rotation = Quaternion.LookRotation(look - pos);
            var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); tex.Apply();
            File.WriteAllBytes(Path.Combine("Documentation/Screenshots", file), tex.EncodeToPNG());
            cam.targetTexture = null; RenderTexture.active = null;
            Object.DestroyImmediate(rt); Object.DestroyImmediate(tex);
        }
    }
}
