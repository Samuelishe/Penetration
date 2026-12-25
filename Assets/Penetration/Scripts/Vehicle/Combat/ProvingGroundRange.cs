using UnityEngine;

namespace Penetration.Combat
{
    [DisallowMultipleComponent, RequireComponent(typeof(CombatWorld), typeof(CombatEffects))]
    public sealed class ProvingGroundRange : MonoBehaviour
    {
        [SerializeField] private CombatVehicle player;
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

        private void Awake()
        {
            world = GetComponent<CombatWorld>();
            props = GetComponentsInChildren<CombatVehicle>();
        }

        private void Start()
        {
            player.Attach(world);
            foreach (var target in props)
                target.Attach(world);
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
                else if (module.Id == ModuleId.Gun)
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
            ExerciseUsed = false;
        }
    }
}
