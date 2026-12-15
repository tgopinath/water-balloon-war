using System.Collections;
using System.Linq;
using Fusion;
using WaterBalloonWar.Gameplay;
using WaterBalloonWar.Net;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace WaterBalloonWar.Tests
{
    /// <summary>In-game screenshots of a real bot round (run by name).</summary>
    [Category("Diag"), Explicit("screenshots; run by name")]
    public class DiagTest
    {
        [UnityTest]
        public IEnumerator CaptureInGame()
        {
            NetSession.StayOnShutdown = true;
            var start = NetSession.Begin(GameMode.Single);
            yield return new WaitUntil(() => start.IsCompleted);
            yield return new WaitUntil(() => MatchManager.Instance != null && MatchManager.Instance.IsReady && MatchManager.Instance.Fighters.Count == 6);
            var m = MatchManager.Instance;
            yield return new WaitForSeconds(1.5f);
            yield return Shot("lagoon_ingame_countdown.png");
            yield return new WaitUntil(() => m.State == MatchManager.Phase.Playing);
            var cam = Object.FindAnyObjectByType<FollowCamera>();
            float[] times = { 6f, 18f, 35f, 60f };
            for (int i = 0; i < times.Length; i++)
            {
                yield return new WaitUntil(() => m.Elapsed >= times[i] || m.State != MatchManager.Phase.Playing);
                // frame the closest Blue-Red pair (the action)
                var blue = m.Fighters.Where(f => f.Team == 0 && !f.IsSoaked).ToList(); var red = m.Fighters.Where(f => f.Team == 1 && !f.IsSoaked).ToList();
                var pair = blue.SelectMany(x => red.Select(y => (x, y))).OrderBy(p => Vector3.Distance(p.x.transform.position, p.y.transform.position)).FirstOrDefault();
                if (cam != null && pair.x != null) cam.OverrideTarget = pair.x.transform;
                yield return new WaitForSeconds(0.5f);
                yield return Shot($"lagoon_ingame_{i + 1}.png");
            }
            var stop = NetSession.Current.Runner.Shutdown();
            yield return new WaitUntil(() => stop.IsCompleted);
        }

        /// <summary>A whole bot round, logged every 10 s: positions, ammo, wetness, throws (to check the bots play well).</summary>
        [UnityTest]
        public IEnumerator BotDiag()
        {
            NetSession.StayOnShutdown = true;
            var start = NetSession.Begin(GameMode.Single);
            yield return new WaitUntil(() => start.IsCompleted);
            yield return new WaitUntil(() => MatchManager.Instance != null && MatchManager.Instance.IsReady && MatchManager.Instance.Fighters.Count == 6);
            var m = MatchManager.Instance;
            var brain = m.Player.gameObject.AddComponent<WaterBalloonWar.Characters.BotBrain>(); brain.Skill = 0.7f;
            m.Player.Net.ScriptedInput = brain;   // let the local seat play too
            yield return new WaitUntil(() => m.State == MatchManager.Phase.Playing);
            float next = 0;
            while (m.State == MatchManager.Phase.Playing && m.Elapsed < 185)
            {
                if (m.Elapsed >= next)
                {
                    next += 10;
                    var line = $"[WB] t={m.Elapsed:0} score {m.ScoreBlue}:{m.ScoreRed} bucket={(m.BucketUp ? "up" : "-")} ";
                    foreach (var f in m.Fighters)
                        line += $"| {f.Net.Name}({(f.Team == 0 ? "B" : "R")}) {f.transform.position.x:0},{f.transform.position.y:0.0},{f.transform.position.z:0} ammo {f.AmmoCount} wet {f.S.Wet} thr {f.S.Throws} splats {f.S.Splats} soaks {f.S.SoakedOthers}{(f.IsSliding ? " SLIDE" : "")}{(f.S.HasBucket ? " BUCKET" : "")} ";
                    Debug.Log(line);
                }
                yield return null;
            }
            Debug.Log($"[WB] Diag end: {m.State} score {m.ScoreBlue}:{m.ScoreRed} balloons launched {BalloonSystem.Launched}");
            var stop = NetSession.Current.Runner.Shutdown();
            yield return new WaitUntil(() => stop.IsCompleted);
        }

        static IEnumerator Shot(string file)
        {
            yield return null;
            var cam = Camera.main;
            var canvases = Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None);
            foreach (var c in canvases) { c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = cam; c.planeDistance = 1f; }
            Canvas.ForceUpdateCanvases();
            var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt; cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); tex.Apply();
            cam.targetTexture = null; RenderTexture.active = null;
            foreach (var c in canvases) c.renderMode = RenderMode.ScreenSpaceOverlay;
            System.IO.Directory.CreateDirectory("Documentation/Screenshots");
            System.IO.File.WriteAllBytes("Documentation/Screenshots/" + file, tex.EncodeToPNG());
            Debug.Log($"[WB] Captured {file}");
            Object.Destroy(tex); rt.Release();
        }
    }
}
