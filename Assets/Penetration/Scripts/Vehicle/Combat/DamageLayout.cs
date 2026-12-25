using System.Collections.Generic;
using UnityEngine;

namespace Penetration.Combat
{
    internal readonly struct DamageContact
    {
        public readonly int Index;
        public readonly bool Crew;
        public readonly float Distance;

        public DamageContact(int index, bool crew, float distance)
        {
            Index = index;
            Crew = crew;
            Distance = distance;
        }
    }

    internal sealed class DamageLayout
    {
        private readonly Transform hull, turret;
        private readonly Matrix4x4 turretAxes;
        internal TankCombatProfile Profile { get; }

        internal DamageLayout(TankCombatProfile profile, Transform hull, Transform turret)
        {
            Profile = profile;
            this.hull = hull;
            this.turret = turret;
            turretAxes = turret == null ? Matrix4x4.identity : turret.worldToLocalMatrix *
                Matrix4x4.TRS(turret.position, hull.rotation, hull.lossyScale);
        }

        internal Matrix4x4 Matrix(LocalHitBox box) => box.Anchor == Compartment.Turret && turret != null
            ? turret.localToWorldMatrix * turretAxes : hull.localToWorldMatrix;

        internal void Collect(Vector3 point, Vector3 direction, float reach, List<DamageContact> contacts)
        {
            contacts.Clear();
            if (reach <= 0f) return;
            for (var index = 0; index < Profile.Modules.Length; index++)
            {
                var nearest = float.PositiveInfinity;
                foreach (var box in Profile.Modules[index].Volumes)
                    if (Intersect(box, point, direction, out var along) && along < nearest) nearest = along;
                if (nearest <= reach) contacts.Add(new DamageContact(index, false, nearest));
            }
            for (var index = 0; index < Profile.Crew.Length; index++)
                if (Intersect(Profile.Crew[index].Volume, point, direction, out var along) && along <= reach)
                    contacts.Add(new DamageContact(index, true, along));
            contacts.Sort((first, second) => first.Distance.CompareTo(second.Distance));
        }

        internal string Label(DamageContact contact) => contact.Crew
            ? Profile.Crew[contact.Index].Label : Profile.Modules[contact.Index].Label;

        internal float Reach(Ammunition ammo, ArmorResistance armor) =>
            ammo.InteriorReach * Mathf.Lerp(Profile.InteriorMinimumFraction, 1f,
                Mathf.Clamp01(armor.Margin / ammo.Penetration));

        private bool Intersect(LocalHitBox box, Vector3 origin, Vector3 direction, out float along)
        {
            var inverse = Matrix(box).inverse;
            var start = inverse.MultiplyPoint3x4(origin);
            var local = inverse.MultiplyVector(direction);
            var bounds = new Bounds(box.Center, box.Size);
            along = 0f;
            if (bounds.Contains(start)) return true;
            if (!bounds.IntersectRay(new Ray(start, local), out var localDistance)) return false;
            along = localDistance / local.magnitude;
            return along >= 0f;
        }
    }
}
