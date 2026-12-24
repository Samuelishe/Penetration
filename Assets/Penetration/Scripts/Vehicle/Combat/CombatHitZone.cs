using UnityEngine;

namespace Penetration.Combat
{
    [DisallowMultipleComponent]
    public sealed class CombatHitZone : MonoBehaviour
    {
        [SerializeField] private CombatVehicle owner;
        [SerializeField] private Transform visualRoot;
        [SerializeField] private Collider occludingProxy;
        [SerializeField] private string label;
        [SerializeField, Min(.1f)] private float protection;
        [SerializeField, Min(0f)] private float frontalProtection, rearProtection;
        [SerializeField] private ModuleId module;
        public CombatVehicle Owner => owner;
        public string Label => label;
        public ModuleId Module => module;
        internal Collider OccludingProxy => occludingProxy;
        internal Transform VisualRoot => visualRoot != null ? visualRoot : owner.transform;

        internal float ProtectionAt(Vector3 worldNormal)
        {
            var face = transform.InverseTransformDirection(worldNormal).z;
            if (face > .65f && frontalProtection > 0f) return frontalProtection;
            if (face < -.65f && rearProtection > 0f) return rearProtection;
            return protection;
        }

        public void Configure(CombatVehicle vehicle, string zoneLabel, float armor, ModuleId affectedModule,
            Transform surface = null, float frontalArmor = 0f, float rearArmor = 0f, Collider proxy = null)
        {
            owner = vehicle;
            visualRoot = surface;
            occludingProxy = proxy;
            label = zoneLabel;
            protection = armor;
            frontalProtection = frontalArmor;
            rearProtection = rearArmor;
            module = affectedModule;
        }
    }
}
