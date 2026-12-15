using System.Collections;
using System.Linq;
using Fusion;
using WaterBalloonWar.Characters;
using WaterBalloonWar.Gameplay;
using WaterBalloonWar.Net;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.TestTools;
using Assert = NUnit.Framework.Assert;

namespace WaterBalloonWar.Tests
{
    /// <summary>Boots Splash Lagoon through Fusion (Single mode = offline, same code as online) and plays it.</summary>
    public class ArenaPlayTests
    {
        [UnitySetUp]
        public IEnumerator Load()
        {
            Time.timeScale = 1;
            NetSession.StayOnShutdown = true;
            var start = NetSession.Begin(GameMode.Single);
            yield return new WaitUntil(() => start.IsCompleted);
            Assert.IsTrue(start.Result.Ok, "Offline session failed: " + start.Result.ShutdownReason);
            float limit = Time.realtimeSinceStartup + 20f;
            yield return new WaitUntil(() => (MatchManager.Instance != null && MatchManager.Instance.IsReady && MatchManager.Instance.Fighters.Count == 6) || Time.realtimeSinceStartup > limit);
            Assert.IsTrue(MatchManager.Instance != null && MatchManager.Instance.Fighters.Count == 6, "Splash Lagoon didn't start with 6 players within 20 s");
        }

        [UnityTearDown]
        public IEnumerator Reset()
        {
            Time.timeScale = 1;
            PlayerInputSource.Clear();
            if (NetSession.Current != null) { var stop = NetSession.Current.Runner.Shutdown(); yield return new WaitUntil(() => stop.IsCompleted); }
            UnityEngine.SceneManagement.SceneManager.LoadScene(NetSession.MenuSceneName);
            yield return null; yield return null;
        }

        static IEnumerator WaitForPlaying(MatchManager m)
        {
            float limit = Time.realtimeSinceStartup + 15f;
            yield return new WaitUntil(() => m.State == MatchManager.Phase.Playing || Time.realtimeSinceStartup > limit);
            Assert.AreEqual(MatchManager.Phase.Playing, m.State, "Countdown never finished");
        }

        [UnityTest]
        public IEnumerator SpawnsTwoTeamsOfThree()
        {
            var m = MatchManager.Instance;
            Assert.AreEqual(MatchManager.Phase.Countdown, m.State);
            Assert.NotNull(m.Player, "local player's character");
            Assert.AreEqual(3, m.Fighters.Count(f => f.Team == ParkLayout.Blue));
            Assert.AreEqual(3, m.Fighters.Count(f => f.Team == ParkLayout.Red));
            Assert.IsTrue(m.Fighters.All(f => f.AmmoCount == ParkLayout.MaxAmmo && f.S.Wet == 0), "full of balloons, dry");
            Assert.IsTrue(m.Fighters.All(f => (f.Team == ParkLayout.Blue) == (f.transform.position.x < 0)), "each team starts at its own base");
            Assert.AreEqual(0, m.ScoreBlue + m.ScoreRed);
            Assert.Greater(NavMesh.CalculateTriangulation().vertices.Length, 100, "NavMesh baked into the park");
            Assert.IsTrue(NavMesh.SamplePosition(ParkLayout.BucketSpot, out _, 1f, NavMesh.AllAreas), "bots can reach the tower deck");
            yield return WaitForPlaying(m);
        }

        [UnityTest]
        public IEnumerator PlayerMovesWithTouchJoystick()
        {
            var m = MatchManager.Instance;
            yield return WaitForPlaying(m);
            var start = m.Player.transform.position;
            PlayerInputSource.TouchMove = new Vector2(1, 0);
            yield return new WaitForSeconds(0.6f);
            PlayerInputSource.TouchMove = Vector2.zero;
            if (Vector3.Distance(start, m.Player.transform.position) < 1.5f)
            {
                start = m.Player.transform.position; PlayerInputSource.TouchMove = new Vector2(0, 1);
                yield return new WaitForSeconds(0.6f); PlayerInputSource.TouchMove = Vector2.zero;
            }
            Assert.Greater(Vector3.Distance(start, m.Player.transform.position), 1.5f);
            Assert.Greater(m.Player.transform.position.y, -1.2f, "stays on the ground");
        }

        /// <summary>Three balloons soak an opponent: they sit out, the thrower's team scores, then they come back dry at their base.</summary>
        [UnityTest]
        public IEnumerator BalloonsSoakAndScore()
        {
            var m = MatchManager.Instance;
            yield return WaitForPlaying(m);
            foreach (var f in m.Fighters) f.Net.ScriptedInput = new Scripted();   // everyone stands still
            var thrower = m.Fighters.First(f => f.Team == ParkLayout.Blue);
            var target = m.Fighters.First(f => f.Team == ParkLayout.Red);
            Teleport(thrower, new Vector3(-14f, 0.1f, 12.5f), 90);   // north lawn, facing east
            Teleport(target, new Vector3(-7f, 0.1f, 12.5f), 270);
            yield return new WaitForSeconds(0.3f);
            int launched = BalloonSystem.Launched;
            var hand = new Scripted { Throw = true };
            thrower.Net.ScriptedInput = hand;
            float limit = Time.realtimeSinceStartup + 6f;
            yield return new WaitUntil(() => target.IsSoaked || Time.realtimeSinceStartup > limit);
            hand.Throw = false;
            Assert.Greater(BalloonSystem.Launched, launched, "balloons were thrown");
            Assert.IsTrue(target.IsSoaked, $"target soaked after hits (wet {target.S.Wet}, hits {target.S.Hits})");
            Assert.GreaterOrEqual(thrower.S.SoakedOthers, 1);
            Assert.AreEqual(1, m.ScoreBlue, "Blue scored");
            Assert.Less(thrower.S.Ammo, ParkLayout.MaxAmmo, "balloons used");
            limit = Time.realtimeSinceStartup + 5f;
            yield return new WaitUntil(() => !target.IsSoaked || Time.realtimeSinceStartup > limit);
            Assert.IsFalse(target.IsSoaked, "back in the game");
            yield return new WaitForSeconds(0.3f);
            Assert.AreEqual(0, target.S.Wet, "dry again");
            Assert.Greater(target.transform.position.x, 15f, "respawned at the Red base");
        }

        /// <summary>Standing at your own station refills balloons; the slide carries you from the deck into the pool.</summary>
        [UnityTest]
        public IEnumerator RefillAndSlide()
        {
            var m = MatchManager.Instance;
            yield return WaitForPlaying(m);
            foreach (var f in m.Fighters) f.Net.ScriptedInput = new Scripted();
            var me = m.Fighters.First(f => f.Team == ParkLayout.Blue);
            var s = me.Net.State; s.Ammo = 0; me.Net.State = s;
            Teleport(me, ParkLayout.RefillStation(ParkLayout.Blue) + new Vector3(1.4f, 0.1f, 0), 90);
            yield return new WaitForSeconds(1.6f);
            Assert.AreEqual(ParkLayout.MaxAmmo, me.AmmoCount, "refilled at the station");

            var start = ParkLayout.SlideStart(1);
            Teleport(me, start + new Vector3(0, 0.15f, 0.6f), 180);
            me.Net.ScriptedInput = new Scripted { Move = new Vector2(0, -1) };
            float limit = Time.realtimeSinceStartup + 3f;
            yield return new WaitUntil(() => me.IsSliding || Time.realtimeSinceStartup > limit);
            Assert.IsTrue(me.IsSliding, "stepped onto the slide");
            me.Net.ScriptedInput = new Scripted();
            limit = Time.realtimeSinceStartup + 5f;
            yield return new WaitUntil(() => !me.IsSliding || Time.realtimeSinceStartup > limit);
            yield return new WaitForSeconds(0.6f);
            Assert.IsTrue(me.InWater, $"landed in the pool at {me.transform.position}");
        }

        class Scripted : IFighterInput
        {
            public bool Throw; public Vector2 Move;
            public FighterCommand Read(Fighter self, float dt) => new FighterCommand { Throw = Throw, Move = Move };
        }

        static void Teleport(Fighter f, Vector3 pos, float yaw)
        {
            var ncc = f.GetComponent<Fusion.NetworkCharacterController>();
            ncc.Teleport(pos, Quaternion.Euler(0, yaw, 0));
            var s = f.Net.State; s.MoveVel = Vector3.zero; s.KnockVel = Vector3.zero; s.DodgeTimer = 0; s.Slide = 0; f.Net.State = s;
        }

        [UnityTest, Timeout(260000)]
        public IEnumerator RoundEndsWithAResult()
        {
            var m = MatchManager.Instance;
            WaterBalloonWar.Audio.GameAudio.Played.Clear();
            float limit = Time.realtimeSinceStartup + 210f;
            yield return new WaitUntil(() => m.State == MatchManager.Phase.Results || Time.realtimeSinceStartup > limit);
            Assert.AreEqual(MatchManager.Phase.Results, m.State, "No result after 210 s");
            yield return null; yield return null;
            Debug.Log($"[WB] Result: Blue {m.ScoreBlue} : {m.ScoreRed} Red after {m.Elapsed:0} s; {(m.IsDraw ? "draw" : ParkLayout.TeamNames[m.WinnerTeam] + " won")}; balloons thrown {BalloonSystem.Launched}");
            var played = WaterBalloonWar.Audio.GameAudio.Played;
            Debug.Log("[WB] Sounds played: " + string.Join(", ", played.OrderBy(x => x)) + " | music: " + WaterBalloonWar.Audio.GameAudio.CurrentMusic?.name);
            foreach (var need in new[] { "WB_Count", "WB_Go", "WB_Throw", "WB_Pop" }) Assert.IsTrue(played.Contains(need), "missing sound " + need);
            Assert.IsTrue(played.Contains(m.LocalWon || m.IsDraw ? "WB_Victory" : "WB_Defeat"), "end-of-round jingle");
            Assert.AreEqual("WB_Battle", WaterBalloonWar.Audio.GameAudio.CurrentMusic?.name);
            Assert.Greater(m.ScoreBlue + m.ScoreRed, 0, "bots soaked somebody");
        }
    }
}
