using System;
using UnityEngine;
using Penetration.Vehicle;

namespace Penetration.Combat
{
    [DefaultExecutionOrder(5), DisallowMultipleComponent, RequireComponent(typeof(CombatWorld), typeof(CombatEffects))]
    public sealed class ProvingGroundRange : MonoBehaviour
    {
        [SerializeField] private CombatVehicle player;
        [SerializeField] private GameObject alternate;
        [SerializeField] private CombatVehicle[] targets;
        [SerializeField] private Transform servicePad;
        private CombatWorld world;
        private CombatVehicle[] props;
        public CombatWorld World => world;
        public CombatVehicle[] Targets => targets;
        public CombatVehicle Player => player;
        public bool ExerciseUsed { get; private set; }
        public bool AtServicePad => (player.transform.position - servicePad.position).sqrMagnitude < 16f;
        public Vector3 Pad => servicePad.position;

        public void Configure(CombatVehicle actor, CombatVehicle[] targets, Transform pad)
        {
            player = actor;
            this.targets = targets;
            servicePad = pad;
        }

        public void ConfigureAlternate(GameObject prefab) => alternate = prefab;

        private void Awake()
        {
            world = GetComponent<CombatWorld>();
            var option = alternate != null ? alternate.GetComponent<CombatVehicle>() : null;
            player = VehicleSelection.Spawn(player, option, VehicleSelection.PlayerMarkI, VehicleSelection.PlayerPaint);
            if (option != null)
            {
                var point = new Vector3(-8f, .04f, 16f);
                if (Terrain.activeTerrain is { } ground)
                    point.y += ground.SampleHeight(point) + ground.transform.position.y;
                var target = Instantiate(option, point, Quaternion.Euler(0f, 148f, 0f), transform);
                Array.Resize(ref targets, targets.Length + 1);
                targets[^1] = VehicleSelection.Spawn(target, null, false, 0, true);
            }
            props = GetComponentsInChildren<CombatVehicle>();
        }

        private void Start()
        {
            player.Attach(world);
            foreach (var target in props)
                target.Attach(world);
            ResetRoster();
            world.SetArmorObserver(player);
#if UNITY_EDITOR
            gameObject.AddComponent<ArmorRangeDisplay>().Configure(world, player);
#endif
        }

        public bool ServiceExercise()
        {
            if (ExerciseUsed || !AtServicePad || player.IsDestroyed) return false;
            ExerciseUsed = true;
            foreach (var module in player.Profile.Modules)
            {
                if (module.Id == ModuleId.LeftTrack)
                {
                    var half = (module.Integrity - module.CriticalAt + 1f) * .5f;
                    world.TrainingImpact(player, module.Id, 18, half);
                    world.TrainingImpact(player, module.Id, 18, half);
                }
                else if (module.Id == player.Mount.GunModule)
                    world.TrainingImpact(player, module.Id, 18, module.Integrity - module.DamagedAt + 1f);
            }
            return true;
        }

        public void Restore()
        {
            world.ResetShots();
            player.ResetCombat();
            foreach (var target in props)
                target.ResetCombat();
            ResetRoster();
            ExerciseUsed = false;
        }

        private void ResetRoster()
        {
            world.Roster.Begin(0);
            world.Roster.Add(player, BattleTeam.First, false, PlayerNickname.Load());
            foreach (var target in props)
                if (target != player) world.Roster.Add(target, BattleTeam.Neutral, false, target.Label);
        }
    }
}
