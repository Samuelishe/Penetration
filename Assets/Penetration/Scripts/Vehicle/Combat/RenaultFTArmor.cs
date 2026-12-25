using System;
using UnityEngine;

namespace Penetration.Combat
{
    internal static class RenaultFTArmor
    {
        internal const string ProfileId = "renault-ft.girod.sa18";
        private const float DriverArmor = 32f;
        private const float FrontCheekSlope = .30573f; // cot(73°) от продольной оси башни.
        private static readonly ArmorPlate Hull = new("Корпус", 34f);
        private static readonly ArmorPlate UpperFront = new("Верхний лоб", 101f);
        private static readonly ArmorPlate LowerFront = new("Нижний лоб", 98f);
        private static readonly ArmorPlate HullNose = new("Нос корпуса", 103f);
        private static readonly ArmorPlate EngineSide = new("Борт моторного отсека", 26f, ModuleId.Engine);
        private static readonly ArmorPlate EngineRear = new("Моторный отсек", 21f, ModuleId.Engine);
        private static readonly ArmorPlate EngineHatch = new("Крышка моторного отсека", 26f, ModuleId.Engine);
        private static readonly ArmorPlate Visor = new("Щиток мехвода", DriverArmor);
        private static readonly ArmorPlate DriverHatch = new("Нижняя дверца мехвода", 36f);
        private static readonly ArmorPlate TurretFront = new("Лоб башни", 104f, ModuleId.Traverse);
        private static readonly ArmorPlate TurretShoulder = new("Переход к борту башни", 72f, ModuleId.Traverse);
        private static readonly ArmorPlate FrontRoof = new("Передняя часть крыши башни", 58f);
        private static readonly ArmorPlate Turret = new("Башня", 38f, ModuleId.Traverse);
        private static readonly ArmorPlate TurretRear = new("Корма башни", 27f, ModuleId.Traverse);
        private static readonly ArmorPlate RearHatch = new("Задний люк башни", 27f, ModuleId.Traverse);
        private static readonly ArmorPlate CupolaHatch = new("Верхний люк", 32f);
        private static readonly ArmorPlate Mantlet = new("Маска орудия", 108f, ModuleId.Gun);
        private static readonly ArmorPlate Gun = new("Орудие", 18f, ModuleId.Gun, true);
        private static readonly ArmorPlate LeftTrack = new("Левая гусеница", 16f, ModuleId.LeftTrack, true);
        private static readonly ArmorPlate RightTrack = new("Правая гусеница", 16f, ModuleId.RightTrack, true);
        private static readonly ArmorPlate Tail = new("Хвост", 16f, external: true);

        internal static void Bind(CombatVehicle owner, ArmorModel model)
        {
            var turretCenter = owner.transform.InverseTransformPoint(owner.Mount.Turret.position);
            foreach (var filter in owner.GetComponentsInChildren<MeshFilter>())
            {
                var visual = filter;
                Func<Vector3, Vector3, int, ArmorPlate> select;
                switch (filter.name)
                {
                    case "Hull":
                    case "Hull_Fittings":
                        select = HullPlate;
                        break;
                    case "Driver_Visor_Hinge":
                        select = (_, _, _) => Visor;
                        break;
                    case "Driver_Hatch_L":
                    case "Driver_Hatch_R":
                        select = (_, _, _) => DriverHatch;
                        break;
                    case "Turret_Girod_Casting":
                        select = (point, normal, _) => CastingPlate(point, normal, turretCenter);
                        break;
                    case "Turret_Ring":
                        select = (_, _, _) => Turret;
                        break;
                    case "Cupola_Base":
                    case "Cupola_Lid":
                        select = (_, _, _) => CupolaHatch;
                        break;
                    case "Turret_Rear_Hatch_L":
                    case "Turret_Rear_Hatch_R":
                        select = (_, _, _) => RearHatch;
                        break;
                    case "Gun_Pitch_SA18":
                        visual = owner.Mount.RecoilSurface != null ? owner.Mount.RecoilSurface : filter;
                        var gun = visual.GetComponent<MeshRenderer>().sharedMaterials;
                        select = (p, _, index) => p.z < .805f &&
                            gun[index].name != "Blued_steel" && gun[index].name != "Recesses" ? Mantlet : Gun;
                        break;
                    case "Trench_Tail":
                        select = (_, _, _) => Tail;
                        break;
                    default:
                        var track = TrackPlate(filter.name);
                        if (track == null) continue;
                        select = (_, _, _) => track;
                        break;
                }
                model.Add(new ArmorSurface(owner, visual, select));
            }
        }

        private static ArmorPlate CastingPlate(Vector3 point, Vector3 normal, Vector3 turretCenter)
        {
            // Угол сектора задаётся положением щеки на отливке. Нормаль отделяет стенку от крыши.
            var radial = point - turretCenter;
            var width = Mathf.Abs(radial.x);
            if (normal.y >= .76f && radial.z > 0f) return FrontRoof;
            if (radial.z > width * FrontCheekSlope && normal.z > 0f ||
                point.z > .42f && normal.z > .65f) return TurretFront;
            if (radial.z > width * .14054f && normal.z > 0f) return TurretShoulder;
            return point.z < .10f && normal.z < -.65f ? TurretRear : Turret;
        }

        private static ArmorPlate HullPlate(Vector3 point, Vector3 normal, int _)
        {
            if (point.z < -.83f)
            {
                if (normal.z < -.65f && point.y < 1.05f) return EngineRear;
                return normal.y > .55f ? EngineHatch : EngineSide;
            }

            if (point.z > .68f && normal.z > .24f && Mathf.Abs(normal.x) < .85f)
                return point.z < 1f && point.y > 1.12f ? UpperFront :
                    point.z > 1.43f ? LowerFront : HullNose;
            return Hull;
        }

        private static ArmorPlate TrackPlate(string name)
        {
            var separator = name.IndexOf('_');
            if (separator < 0 || separator + 1 == name.Length ||
                name.Substring(0, separator) is not
                    ("Track" or "Suspension" or "ReturnRoller" or "Spring" or "Bogie" or "RoadWheel" or "Idler" or "Sprocket"))
                return null;
            return name[separator + 1] switch { 'L' => LeftTrack, 'R' => RightTrack, _ => null };
        }
    }
}
