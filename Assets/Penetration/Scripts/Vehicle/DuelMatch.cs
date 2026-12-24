using System;
using Penetration.Combat;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Penetration.Vehicle
{
    [DefaultExecutionOrder(10), DisallowMultipleComponent]
    [RequireComponent(typeof(CombatWorld), typeof(CombatEffects))]
    public sealed class DuelMatch : MonoBehaviour
    {
        public enum Result { Active, Victory, Defeat, Draw }
        public const string BattleScene = "Duel";
        public const string RangeScene = "ProvingGround";
        private const float VisionInterval = .14f;

        [SerializeField] private CombatVehicle player, opponent;
        [SerializeField] private BotBehaviorProfile behavior;
        [SerializeField] private Vector3[] positions;
        [SerializeField] private Terrain terrain;
        [SerializeField, Min(1f)] private float visionRange = 120f;
        [SerializeField, Min(0f)] private float memory = 7f;
        private TrackedVehicle playerTracks, opponentTracks;
        private Pose playerSpawn, opponentSpawn;
        private BattleContact playerSight, botSight;
        private DuelBot bot;
        private BreakableObstacle[] obstacles;
        private float time, untilSight;

        public CombatVehicle Player => player;
        public CombatVehicle Opponent => opponent;
        public CombatWorld World { get; private set; }
        public Result Outcome { get; private set; }
        internal DuelBot Bot => bot;
        internal BattleContact BotSight => botSight;
        internal BattleContact PlayerSight => playerSight;
        internal Vector3[] Positions => positions;
        internal Terrain Ground => terrain;

        public void Configure(CombatVehicle actor, CombatVehicle enemy, BotBehaviorProfile profile, Vector3[] waypoints,
            Terrain combatTerrain)
        {
            player = actor;
            opponent = enemy;
            behavior = profile;
            positions = waypoints;
            terrain = combatTerrain;
        }

        private void Awake()
        {
            World = GetComponent<CombatWorld>();
            playerTracks = player.GetComponent<TrackedVehicle>();
            opponentTracks = opponent.GetComponent<TrackedVehicle>();
            playerSpawn = new Pose(player.transform.position, player.transform.rotation);
            opponentSpawn = new Pose(opponent.transform.position, opponent.transform.rotation);
            obstacles = GetComponentsInChildren<BreakableObstacle>();
        }

        private void Start() => Restart();

        public void Restart() => Restart(Guid.NewGuid().GetHashCode());

        internal void Restart(int seed)
        {
            player.Attach(World);
            opponent.Attach(World);
            World.ResetShots();
            foreach (var obstacle in obstacles) obstacle.Restore();
            Reset(player, playerTracks, playerSpawn);
            Reset(opponent, opponentTracks, opponentSpawn);
            Physics.SyncTransforms();
            Outcome = Result.Active;
            time = untilSight = 0f;
            playerSight = botSight = default;
            bot = new DuelBot(opponent, behavior, gameObject.scene.GetPhysicsScene(), positions, terrain, seed);
            Observe();
        }

        private static void Reset(CombatVehicle actor, TrackedVehicle tracks, Pose spawn)
        {
            tracks.ResetAt(spawn.position, spawn.rotation);
            actor.GetComponent<RenaultFTVisuals>().ResetMotion();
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
            opponent.SetBattleVisible(playerSight.Visible);
        }

        private void Read(ref BattleContact contact, CombatVehicle observer, CombatVehicle target)
        {
            var seen = BattleVision.CanSee(World, observer, target, visionRange);
            contact.Update(seen, seen ? target.PhysicsPosition : default,
                seen ? target.PhysicsRotation * Vector3.forward : default, time, memory);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void OpenBattleByDefault()
        {
            if (Application.isEditor || SceneManager.GetActiveScene().name != RangeScene) return;
            var arguments = Environment.GetCommandLineArgs();
            foreach (var argument in arguments)
                if (argument is "-penetration-range" or "-penetration-smoke" or "-penetration-vehicle-smoke" or
                    "-penetration-combat-smoke" or "-penetration-impact-review")
                    return;
            SceneManager.LoadSceneAsync(BattleScene);
        }
    }
}
