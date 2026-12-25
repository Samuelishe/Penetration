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

            PlayerOpeningYaw = playerPose.rotation.eulerAngles.y;
            Reset(player, playerTracks, playerPose);
            Reset(opponent, opponentTracks, opponentPose);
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
            position.y = terrain.transform.position.y + terrain.SampleHeight(position) + .045f;
            var direction = toward - point;
            return new Pose(position, Quaternion.LookRotation(new Vector3(direction.x, 0f, direction.y)));
        }

        private static void Reset(CombatVehicle actor, TrackedVehicle tracks, Pose spawn)
        {
            tracks.ResetAt(spawn.position, spawn.rotation);
            VehicleSelection.ResetTracks(actor);
            actor.ResetCombat();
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
