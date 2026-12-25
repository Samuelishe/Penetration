using System;
using Penetration.Combat;
using UnityEngine;

namespace Penetration.Vehicle
{
    [DefaultExecutionOrder(10), DisallowMultipleComponent]
    [RequireComponent(typeof(CombatWorld), typeof(CombatEffects))]
    public sealed class DuelMatch : MonoBehaviour
    {
        [Serializable]
        public struct Opening
        {
            public string Name;
            public Vector2 Player, Opponent;

            public Opening(string name, Vector2 player, Vector2 opponent)
            {
                Name = name;
                Player = player;
                Opponent = opponent;
            }
        }

        public enum Result
        {
            Active,
            Victory,
            Defeat,
            Draw
        }

        public const string BattleScene = "Duel";
        public const string RangeScene = "ProvingGround";
        private const float VisionInterval = .14f;

        [SerializeField] private CombatVehicle player, opponent;
        [SerializeField] private GameObject alternate;
        [SerializeField] private BotBehaviorProfile behavior;
        [SerializeField] private Vector3[] positions;
        [SerializeField] private Terrain terrain;
        [SerializeField] private Transform[] passages;
        [SerializeField] private Opening[] openings = Array.Empty<Opening>();
        [SerializeField, Min(1f)] private float visionRange = 120f;
        [SerializeField, Min(0f)] private float proximitySpotting = 15f;
        [SerializeField, Min(0f)] private float spottingRetention = 10f;
        private TrackedVehicle playerTracks, opponentTracks;
        private Pose playerSpawn, opponentSpawn;
        private BattleContact playerSight, botSight;
        private DuelBot bot;
        private BreakableObstacle[] obstacles;
        private float time, untilSight;
        private int openingIndex = -1;

        public CombatVehicle Player => player;
        public CombatVehicle Opponent => opponent;
        public CombatWorld World { get; private set; }
        public Result Outcome { get; private set; }
        internal DuelBot Bot => bot;
        internal BattleContact BotSight => botSight;
        internal BattleContact PlayerSight => playerSight;
        internal Vector3[] Positions => positions;
        internal Terrain Ground => terrain;
        internal Transform[] Passages => passages;
        internal int OpeningCount => openings.Length;
        internal int OpeningIndex => openingIndex;
        public string OpeningName => openingIndex >= 0 && openings.Length > 0 ? openings[openingIndex].Name : "";
        public float PlayerOpeningYaw { get; private set; }

        public void Configure(CombatVehicle actor, CombatVehicle enemy, BotBehaviorProfile profile,
            Terrain combatTerrain, Transform[] doorways)
        {
            player = actor;
            opponent = enemy;
            behavior = profile;
            terrain = combatTerrain;
            passages = doorways;
        }

        public void ConfigureLayout(Opening[] choices, Vector3[] waypoints)
        {
            openings = choices;
            positions = waypoints;
        }

        public void ConfigureAlternate(GameObject prefab) => alternate = prefab;

        private void Awake()
        {
            World = GetComponent<CombatWorld>();
            var option = alternate != null ? alternate.GetComponent<CombatVehicle>() : null;
            player = VehicleSelection.Spawn(player, option, VehicleSelection.PlayerMarkI, VehicleSelection.PlayerPaint);
            opponent = VehicleSelection.Spawn(opponent, option, VehicleSelection.OpponentMarkI, VehicleSelection.OpponentPaint);
            playerTracks = player.GetComponent<TrackedVehicle>();
            opponentTracks = opponent.GetComponent<TrackedVehicle>();
            playerSpawn = new Pose(player.transform.position, player.transform.rotation);
            opponentSpawn = new Pose(opponent.transform.position, opponent.transform.rotation);
            obstacles = GetComponentsInChildren<BreakableObstacle>();
        }

        private void Start() => Restart();

        public void Restart()
        {
            var seed = Guid.NewGuid().GetHashCode();
            var available = openings.Length > 1 && openingIndex >= 0 ? openings.Length - 1 : openings.Length;
            var choice = available > 0 ? new System.Random(seed).Next(available) : 0;
            if (available != openings.Length && choice >= openingIndex) choice++;
            Restart(seed, choice);
        }

        internal void Restart(int seed, int opening = 0)
        {
            player.Attach(World);
            opponent.Attach(World);
            World.ResetShots();
            World.Roster.Begin(seed);
            World.Roster.Add(player, BattleTeam.First, false, PlayerNickname.Load());
            World.Roster.Add(opponent, BattleTeam.Second, true);
            foreach (var obstacle in obstacles) obstacle.Restore();
            openingIndex = opening;
            var playerPose = playerSpawn;
            var opponentPose = opponentSpawn;
            if (openings.Length > 0)
            {
                var pair = openings[opening];
                playerPose = OpeningPose(pair.Player, pair.Opponent);
                opponentPose = OpeningPose(pair.Opponent, pair.Player);
            }

            player.ResetCombat();
            opponent.ResetCombat();
            Physics.SyncTransforms();
            playerPose = GroundedPose(playerTracks, opponentTracks.Body, playerPose, opponentPose.position);
            Reset(player, playerTracks, playerPose);
            Physics.SyncTransforms();
            opponentPose = GroundedPose(opponentTracks, null, opponentPose, playerPose.position);
            Reset(opponent, opponentTracks, opponentPose);
            PlayerOpeningYaw = Quaternion.LookRotation(Vector3.ProjectOnPlane(
                playerPose.rotation * Vector3.forward, Vector3.up)).eulerAngles.y;
            Physics.SyncTransforms();
            Outcome = Result.Active;
            time = untilSight = 0f;
            playerSight = botSight = default;
            bot = new DuelBot(opponent, behavior, gameObject.scene.GetPhysicsScene(), positions, terrain, passages,
                seed);
            Observe();
        }

        private Pose OpeningPose(Vector2 point, Vector2 toward)
        {
            var position = new Vector3(point.x, 0f, point.y);
            var direction = toward - point;
            return new Pose(position, Quaternion.LookRotation(new Vector3(direction.x, 0f, direction.y)));
        }

        private Pose GroundedPose(TrackedVehicle tracks, Rigidbody pending, Pose anchor, Vector3 toward)
        {
            if (terrain == null) return anchor;
            var physics = gameObject.scene.GetPhysicsScene();
            var shapes = tracks.GetComponentsInChildren<Collider>();
            var overlaps = new Collider[32];
            var profile = tracks.Profile;
            var last = profile.StationCount - 1;
            var span = profile.GetMount(last, false).z - profile.GetMount(0, false).z;
            for (var ring = 0; ring <= 8; ring++)
            {
                var count = ring == 0 ? 1 : 8;
                for (var offset = 0; offset < count; offset++)
                {
                    var angle = offset * Mathf.PI / 4f;
                    var point = anchor.position + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * (ring * 1.5f);
                    var forward = Vector3.ProjectOnPlane(toward - point, Vector3.up).normalized;
                    if (forward.sqrMagnitude < .01f) forward = anchor.rotation * Vector3.forward;
                    var flat = Quaternion.LookRotation(forward);
                    var right = flat * Vector3.right;
                    var front = (Height(0, last) + Height(1, last)) * .5f;
                    var back = (Height(0, 0) + Height(1, 0)) * .5f;
                    var lateral = (Height(1, 0) + Height(1, last) - Height(0, 0) - Height(0, last)) * .5f;
                    var up = (Vector3.up - forward * ((front - back) / span) -
                              right * (lateral / (2f * profile.HalfTrackGauge))).normalized;
                    if (up.y < .978f) continue;
                    var rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(forward, up), up);
                    var compression = Mathf.Min(profile.Travel, tracks.Body.mass * -Physics.gravity.y * up.y /
                        (profile.StationCount * 2 * profile.Spring));
                    var suspension = profile.RayLength - compression;
                    var average = 0f;
                    var highest = float.NegativeInfinity;
                    for (var side = 0; side < 2; side++)
                        for (var station = 0; station <= last; station++)
                        {
                            var foot = rotation * (profile.GetMount(station, side == 1) - Vector3.up * suspension);
                            var level = GroundHeight(point + foot) - foot.y;
                            average += level;
                            highest = Mathf.Max(highest, level);
                        }

                    average /= profile.StationCount * 2;
                    if (highest - average > .11f) continue;
                    point.y = average + .02f;
                    for (var lift = 0; lift <= 2; lift++, point.y += .04f)
                        if (HasSpawnClearance(tracks, pending, shapes, physics, overlaps, point, rotation))
                            return new Pose(point, rotation);

                    float Height(int side, int station) =>
                        GroundHeight(point + flat * profile.GetMount(station, side == 1));
                }
            }
            throw new InvalidOperationException($"Нет свободной стартовой площадки для {tracks.name} у {anchor.position}.");
        }

        private float GroundHeight(Vector3 point) => terrain.transform.position.y + terrain.SampleHeight(point);

        private bool HasSpawnClearance(TrackedVehicle tracks, Rigidbody pending, Collider[] shapes,
            PhysicsScene physics, Collider[] overlaps, Vector3 position, Quaternion rotation)
        {
            var body = tracks.Body;
            var delta = rotation * Quaternion.Inverse(tracks.transform.rotation);
            foreach (var shape in shapes)
            {
                if (!shape.enabled || shape.isTrigger || shape.attachedRigidbody != body) continue;
                var part = shape.transform;
                var targetPosition = position + delta * (part.position - tracks.transform.position);
                var targetRotation = delta * part.rotation;
                var bounds = shape.bounds;
                var center = position + delta * (bounds.center - tracks.transform.position);
                var count = physics.OverlapBox(center, bounds.extents + Vector3.one * .01f, overlaps, delta,
                    CombatCover.MovementLayers, QueryTriggerInteraction.Ignore);
                if (count == overlaps.Length) return false;
                for (var index = 0; index < count; index++)
                {
                    var other = overlaps[index];
                    if (other is TerrainCollider || other.attachedRigidbody == body ||
                        pending != null && other.attachedRigidbody == pending ||
                        Physics.GetIgnoreLayerCollision(shape.gameObject.layer, other.gameObject.layer)) continue;
                    if (Physics.ComputePenetration(shape, targetPosition, targetRotation,
                            other, other.transform.position, other.transform.rotation, out _, out _)) return false;
                }

                if (shape is BoxCollider box)
                {
                    for (var x = -1; x <= 1; x++)
                        for (var z = -2; z <= 2; z++)
                            if (Buried(box.center + Vector3.Scale(box.size, new Vector3(x * .5f, -.5f, z * .25f))))
                                return false;
                }
                else if (shape is MeshCollider mesh)
                    foreach (var vertex in mesh.sharedMesh.vertices)
                        if (Buried(vertex)) return false;

                bool Buried(Vector3 local)
                {
                    var world = targetPosition + delta * part.TransformVector(local);
                    return world.y < GroundHeight(world) + .015f;
                }
            }
            return true;
        }

        private static void Reset(CombatVehicle actor, TrackedVehicle tracks, Pose spawn)
        {
            tracks.ResetAt(spawn.position, spawn.rotation);
            VehicleSelection.ResetTracks(actor);
        }

        private void FixedUpdate() => Step(Time.fixedDeltaTime);

        internal void Step(float seconds)
        {
            if (bot == null || Outcome != Result.Active) return;
            if (player.IsDestroyed || opponent.IsDestroyed)
            {
                Outcome = player.IsDestroyed ? opponent.IsDestroyed ? Result.Draw : Result.Defeat : Result.Victory;
                bot.Stop();
                playerTracks.SetCommand(default);
                World.StopShells();
                Observe();
                return;
            }

            time += seconds;
            untilSight -= seconds;
            if (untilSight <= 0f) Observe();
            bot.Tick(botSight, time, seconds);
        }

        internal void Observe()
        {
            untilSight = VisionInterval;
            Read(ref playerSight, player, opponent);
            Read(ref botSight, opponent, player);
            opponent.SetBattleVisible(playerSight.Spotted);
        }

        private void Read(ref BattleContact contact, CombatVehicle observer, CombatVehicle target)
        {
            var seen = BattleVision.CanSee(World, observer, target,
                Mathf.Min(visionRange, observer.Profile.ViewRange), proximitySpotting);
            contact.Update(seen, seen ? target.PhysicsPosition : default,
                seen ? target.PhysicsRotation * Vector3.forward : default, time, spottingRetention);
        }

    }
}
