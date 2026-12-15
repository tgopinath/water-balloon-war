using WaterBalloonWar.Gameplay;
using UnityEngine;
using UnityEngine.AI;

namespace WaterBalloonWar.Characters
{
    /// <summary>
    /// Water Balloon War bot (host only), moving with the baked NavMesh.
    /// Keeps a throwing distance from the nearest opponent it can see, strafes and lobs balloons; rolls out of the way of
    /// balloons about to land on it; goes to refill when empty (its station, or the pool if that's closer);
    /// the team-mate nearest the tower goes for the super bucket and then hunts a group of opponents with it.
    /// Near the slide tower a bot may take a slide as a route when its goal (an opponent, the pool to refill) lies toward
    /// the pool: off the deck straight away, or up the stairs when that is not much longer than walking round
    /// (how much longer it accepts depends on its own love of slides), and onto a slide to escape a balloon on the deck.
    /// Skill (0..1) scales reaction, accuracy of positioning, dodging and how often it throws.
    /// </summary>
    public class BotBrain : MonoBehaviour, IFighterInput
    {
        [Range(0, 1)] public float Skill = 0.6f;

        NavMeshPath _path;
        readonly Vector3[] _corners = new Vector3[32];
        int _cornerCount, _corner;
        float _replan, _think, _strafeFlip, _dodgeCheck, _throwDelay;
        float _strafe = 1f;
        Vector3 _goal;
        bool _hasGoal, _refilling;
        enum Mode { Fight, Refill, Bucket, Roam }
        Mode _mode;
        // slide route: per-bot taste for the slides (0..1), the slide we're heading for (-1 none), when we gave up on it
        float _slideLove, _routeCheck, _routeTime;
        int _route = -1;
        NavMeshPath _probe;
        readonly Vector3[] _probeCorners = new Vector3[32];

        void Awake()
        {
            _path = new NavMeshPath(); _probe = new NavMeshPath();
            _strafe = Random.value < 0.5f ? 1f : -1f;
            _slideLove = Random.value;
        }

        public FighterCommand Read(Fighter self, float dt)
        {
            var cmd = new FighterCommand();
            var m = MatchManager.Instance;
            if (m == null || !m.IsPlaying || self.IsSoaked || self.StunRemaining > 0) return cmd;
            Vector3 pos = self.transform.position;
            _replan -= dt; _think -= dt; _strafeFlip -= dt; _dodgeCheck -= dt; _throwDelay -= dt; _routeCheck -= dt;
            if (self.IsSliding) _route = -1;

            var enemy = NearestEnemy(self, out float ed);
            bool sees = enemy != null && ed < 16f && Clear(pos, enemy.transform.position);

            // ---- what to do
            var oldMode = _mode;
            // refill: go when empty (or low with nobody in sight), stay until nearly full unless someone comes close
            if (self.S.Ammo < 1f || (self.S.Ammo < 2f && !sees)) _refilling = true;
            if (self.S.Ammo >= ParkLayout.MaxAmmo - 0.5f || (self.S.Ammo >= 1f && sees && ed < 5f)) _refilling = false;
            if (self.S.HasBucket) _mode = Mode.Fight;
            else if (_refilling) _mode = Mode.Refill;
            else if (m.BucketUp && NearestToBucket(self) && (!sees || ed > 7f)) _mode = Mode.Bucket;
            else _mode = enemy != null ? Mode.Fight : Mode.Roam;
            if (_mode != oldMode) { _replan = 0; _routeCheck = 0; if (_mode == Mode.Bucket || pos.y < 1f) _route = -1; }

            // ---- roll away from an incoming balloon
            if (_dodgeCheck <= 0 && self.S.DodgeCooldown <= 0)
            {
                _dodgeCheck = Mathf.Lerp(0.35f, 0.12f, Skill);
                if (Incoming(self, out Vector3 from) && Random.value < Skill * 0.75f)
                {
                    // on the deck next to a slide: ride it out of there instead of rolling
                    int near = OnDeck(self) && _mode != Mode.Bucket ? NearestSlide(pos) : -1;
                    if (near >= 0 && Flat(ParkLayout.SlideStart(near) - pos).magnitude < 2.5f && Random.value < 0.4f + _slideLove * 0.6f)
                    {
                        Vector3 toS = Flat(ParkLayout.SlideStart(near) - pos);
                        cmd.Move = new Vector2(toS.x, toS.z).normalized;
                        return cmd;
                    }
                    Vector3 side = Vector3.Cross(Vector3.up, from - pos).normalized * _strafe;
                    cmd.Move = new Vector2(side.x, side.z);
                    cmd.Dash = true;
                    return cmd;
                }
            }

            switch (_mode)
            {
                case Mode.Refill:
                {
                    Vector3 station = ParkLayout.RefillStation(self.Team);
                    Vector3 pool = PoolPoint(pos);
                    Vector3 target = Vector3.Distance(pos, pool) * 1.8f < Vector3.Distance(pos, station) ? pool : station;
                    if (self.InWater && target == pool) { cmd.Move = Vector2.zero; break; }   // wade and wait
                    cmd.Move = Go(self, target, 1f, dt);
                    if ((pos - station).sqrMagnitude < 1.5f) cmd.Move = Vector2.zero;
                    break;
                }
                case Mode.Bucket:
                    if (_replan <= 0) { Plan(self, ParkLayout.BucketSpot); _replan = 0.8f; }
                    cmd.Move = Steer(pos);
                    break;
                case Mode.Roam:
                    if (!_hasGoal || (pos - _roamGoal).sqrMagnitude < 4f || _think <= 0)
                    {
                        Vector3 toward = new Vector3(self.Team == ParkLayout.Blue ? 10f : -10f, 0, Random.Range(-8f, 8f));
                        _roamGoal = Sample(toward, 4f); _think = Random.Range(3f, 6f); _replan = 0;
                    }
                    cmd.Move = Go(self, _roamGoal, 3f, dt) * 0.8f;
                    break;
                default:
                {
                    // on the tower deck: leave by a slide (the quick way down, and fun)
                    if (pos.y > ParkLayout.DeckY - 0.6f && !self.IsSliding)
                    {
                        int sl = enemy != null && enemy.transform.position.x > 0 ? 1 : 0;
                        Vector3 to0 = ParkLayout.SlideStart(sl) - pos; to0.y = 0;
                        cmd.Move = new Vector2(to0.x, to0.z).normalized;
                        break;
                    }
                    if (enemy == null) break;
                    Vector3 to = enemy.transform.position - pos; to.y = 0;
                    float want = self.S.HasBucket ? 5f : Mathf.Lerp(9.5f, 7.5f, Skill);
                    if (!sees || ed > want + 3f)
                    {
                        cmd.Move = Go(self, enemy.transform.position, Mathf.Lerp(0.9f, 0.45f, Skill), dt);
                    }
                    else
                    {
                        if (_strafeFlip <= 0) { _strafe = -_strafe; _strafeFlip = Random.Range(0.8f, 2f); }
                        Vector3 dir = to.normalized;
                        Vector3 side = Vector3.Cross(Vector3.up, dir) * _strafe;
                        Vector3 move = side * 0.85f + dir * (ed > want ? 0.6f : ed < want - 2.5f ? -0.7f : 0f);
                        if (!Walkable(pos, pos + move.normalized * 1.5f)) { _strafe = -_strafe; move = -side * 0.85f; }
                        cmd.Move = new Vector2(move.x, move.z);
                    }
                    // throw: aim with the stick pointing at the target so soft-aim picks it
                    float range = self.S.HasBucket ? 9f : 13f;
                    if (sees && ed < range && _throwDelay <= 0 && self.S.ThrowCooldown <= 0)
                    {
                        cmd.Throw = true;
                        cmd.Move = new Vector2(to.x, to.z).normalized * 0.3f;
                        _throwDelay = Mathf.Lerp(1.3f, 0.45f, Skill) * Random.Range(0.8f, 1.4f);
                    }
                    break;
                }
            }
            return cmd;
        }

        // ------------------------------------------------------------ slide routes
        Vector3 _roamGoal;

        /// <summary>Head for target, replanning every `every` s; near the tower this may go by a slide.</summary>
        Vector2 Go(Fighter self, Vector3 target, float every, float dt)
        {
            Vector3 pos = self.transform.position;
            bool climbing = _route >= 0 && pos.y > 1f;   // already on the stairs: see it through
            if (!self.IsSliding && (SouthOfTower(target) || climbing))
            {
                // on the deck: the slide on the target's side is the quick way down
                if (OnDeck(self))
                {
                    int sl = _route >= 0 ? _route : target.x > 0 ? 1 : 0;
                    Vector3 to = Flat(ParkLayout.SlideStart(sl) - pos);
                    _route = sl;
                    return new Vector2(to.x, to.z).normalized;
                }
                // round the back of the tower: sometimes worth going up the stairs and sliding
                if (_route < 0 && _routeCheck <= 0 && NearTowerBack(pos))
                {
                    _routeCheck = 1.5f;
                    _route = PickSlideRoute(pos, target);
                    if (_route >= 0) { _routeTime = 14f; _replan = 0; }
                }
            }
            else _route = -1;

            if (_route >= 0)
            {
                _routeTime -= dt;
                if (_routeTime <= 0) { _route = -1; _routeCheck = 4f; _replan = 0; }   // took too long: walk instead
                else
                {
                    if (_replan <= 0) { Plan(self, ParkLayout.SlideStart(_route)); _replan = every; }
                    return Steer(pos);
                }
            }
            if (_replan <= 0) { Plan(self, target); _replan = every; }
            return Steer(pos);
        }

        /// <summary>Slide index if going up the stairs and down a slide beats walking to target, for this bot's taste; else -1.</summary>
        int PickSlideRoute(Vector3 pos, Vector3 target)
        {
            float walk = PathLength(pos, target);
            if (walk <= 0) return -1;
            int sl = target.x > 0 ? 1 : 0;
            Vector3 end = ParkLayout.SlidePoint(sl, 1f);
            float climb = PathLength(pos, ParkLayout.SlideStart(sl));
            if (climb <= 0) return -1;
            float viaSlide = climb + ParkLayout.SlideLength(sl) * 5.4f / ParkLayout.SlideSpeed + Flat(target - end).magnitude * 1.4f;
            float accept = (1.1f + _slideLove * 1.6f) * Random.Range(0.85f, 1.15f);   // slides are fun: keen bots take quite a detour
            return viaSlide < walk * accept ? sl : -1;
        }

        float PathLength(Vector3 from, Vector3 to)
        {
            if (!NavMesh.SamplePosition(from, out var a, 2f, NavMesh.AllAreas) || !NavMesh.SamplePosition(to, out var b, 3f, NavMesh.AllAreas)) return -1;
            if (!NavMesh.CalculatePath(a.position, b.position, NavMesh.AllAreas, _probe) || _probe.status != NavMeshPathStatus.PathComplete) return -1;
            int n = _probe.GetCornersNonAlloc(_probeCorners);
            float len = 0;
            for (int i = 1; i < n; i++) len += Vector3.Distance(_probeCorners[i - 1], _probeCorners[i]);
            return len;
        }

        /// <summary>The target lies on the pool side of the tower (where the slides go).</summary>
        static bool SouthOfTower(Vector3 target) => target.z < ParkLayout.TowerCentre.z - ParkLayout.TowerHalf - 1f;

        /// <summary>Beside or behind the tower (or on its stairs), where the stairs are about as close as the way round.</summary>
        static bool NearTowerBack(Vector3 pos)
        {
            Vector3 t = ParkLayout.TowerCentre;
            return pos.z > t.z - ParkLayout.TowerHalf && pos.z < t.z + ParkLayout.TowerHalf + ParkLayout.StairRun + 3f && Mathf.Abs(pos.x - t.x) < 7f;
        }

        static bool OnDeck(Fighter self) => self.transform.position.y > ParkLayout.DeckY - 0.6f && !self.IsSliding;

        static int NearestSlide(Vector3 pos)
        {
            int best = 0; float bd = float.MaxValue;
            for (int s = 0; s < ParkLayout.SlideCount; s++)
            {
                float d = Flat(ParkLayout.SlideStart(s) - pos).sqrMagnitude;
                if (d < bd) { bd = d; best = s; }
            }
            return best;
        }

        static Vector3 Flat(Vector3 v) { v.y = 0; return v; }

        // ------------------------------------------------------------ sensing
        static Fighter NearestEnemy(Fighter self, out float dist)
        {
            Fighter best = null; dist = float.MaxValue;
            foreach (var f in MatchManager.Instance.Fighters)
            {
                if (f == null || f.Team == self.Team || f.IsSoaked) continue;
                float d = Vector3.Distance(f.transform.position, self.transform.position);
                if (f.S.Shield > 0) d += 4f;
                if (d < dist) { dist = d; best = f; }
            }
            return best;
        }

        static bool NearestToBucket(Fighter self)
        {
            float mine = Vector3.Distance(self.transform.position, ParkLayout.BucketSpot);
            foreach (var f in MatchManager.Instance.Fighters)
                if (f != null && f != self && f.Team == self.Team && !f.IsSoaked && Vector3.Distance(f.transform.position, ParkLayout.BucketSpot) < mine) return false;
            return true;
        }

        /// <summary>An opponent's balloon will land within a metre of us in the next half second.</summary>
        static bool Incoming(Fighter self, out Vector3 from)
        {
            from = default;
            var bs = BalloonSystem.Instance;
            if (bs == null || bs.Runner == null) return false;
            float now = bs.Runner.Tick * bs.Runner.DeltaTime;
            Vector3 me = self.transform.position + Vector3.up * 0.9f;
            for (int i = 0; i < BalloonSystem.Capacity; i++)
            {
                var b = bs.Balloons[i];
                if (!b.Active || b.Team == self.Team) continue;
                float t0 = now - b.LaunchTick * bs.Runner.DeltaTime;
                for (float k = 0.1f; k <= 0.5f; k += 0.1f)
                {
                    if ((BalloonSystem.PositionAt(b, t0 + k) - me).sqrMagnitude < (b.Big ? 9f : 1.2f))
                    {
                        from = b.From; return true;
                    }
                }
            }
            return false;
        }

        static Vector3 PoolPoint(Vector3 pos)
        {
            Vector2 c = ParkLayout.PoolCentre;
            Vector2 d = new Vector2(pos.x - c.x, pos.z - c.y);
            if (d.sqrMagnitude < 0.01f) d = Vector2.right;
            d = d.normalized;
            var p = new Vector3(c.x + d.x * ParkLayout.PoolA * 0.55f, -0.8f, c.y + d.y * ParkLayout.PoolB * 0.55f);
            return p;
        }

        // ------------------------------------------------------------ navigation
        void Plan(Fighter self, Vector3 target)
        {
            _hasGoal = true; _goal = target; _corner = 0; _cornerCount = 0;
            if (!NavMesh.SamplePosition(self.transform.position, out var a, 2f, NavMesh.AllAreas)) return;
            if (!NavMesh.SamplePosition(target, out var b, 3f, NavMesh.AllAreas)) return;
            if (NavMesh.CalculatePath(a.position, b.position, NavMesh.AllAreas, _path) && _path.status != NavMeshPathStatus.PathInvalid)
            {
                _cornerCount = _path.GetCornersNonAlloc(_corners);
                _corner = _cornerCount > 1 ? 1 : 0;
            }
        }

        // stuck detection: if we've been trying to move but haven't, sidestep briefly and re-plan
        Vector3 _lastPos; float _stuckTimer, _unstick; Vector2 _sidestep;

        Vector2 Steer(Vector3 pos)
        {
            _stuckTimer += Time.fixedDeltaTime;
            if (_stuckTimer > 1f)
            {
                if ((pos - _lastPos).sqrMagnitude < 0.09f && _cornerCount > 0)
                {
                    _unstick = 0.45f; _sidestep = Random.insideUnitCircle.normalized; _replan = 0; _corner = Mathf.Min(_corner + 1, _cornerCount);
                }
                _lastPos = pos; _stuckTimer = 0;
            }
            if (_unstick > 0) { _unstick -= Time.fixedDeltaTime; return _sidestep; }
            while (_corner < _cornerCount)
            {
                Vector3 c = _corners[_corner] - pos; c.y = 0;
                if (c.magnitude > 0.6f) return new Vector2(c.x, c.z).normalized;
                _corner++;
            }
            Vector3 g = _goal - pos; g.y = 0;
            return g.magnitude > 0.8f ? new Vector2(g.x, g.z).normalized : Vector2.zero;
        }

        static Vector3 Sample(Vector3 around, float radius)
        {
            for (int i = 0; i < 8; i++)
            {
                var r = Random.insideUnitCircle * radius;
                if (NavMesh.SamplePosition(around + new Vector3(r.x, 0, r.y), out var hit, 3f, NavMesh.AllAreas)) return hit.position;
            }
            return around;
        }

        static bool Walkable(Vector3 a, Vector3 b)
        {
            if (!NavMesh.SamplePosition(a, out var ha, 1f, NavMesh.AllAreas) || !NavMesh.SamplePosition(b, out var hb, 1.2f, NavMesh.AllAreas)) return false;
            return !NavMesh.Raycast(ha.position, hb.position, out _, NavMesh.AllAreas);
        }

        static bool Clear(Vector3 a, Vector3 b)
        {
            a.y += 1.3f; b.y += 1.1f;
            int mask = ~((1 << Fighter.PlayerLayer) | (1 << 2));   // slides block sight, like they stop balloons
            return !Physics.Linecast(a, b, mask, QueryTriggerInteraction.Ignore);
        }
    }
}
