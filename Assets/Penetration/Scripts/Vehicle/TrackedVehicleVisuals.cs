using System;
using Penetration.Combat;
using UnityEngine;

namespace Penetration.Vehicle
{
    [DisallowMultipleComponent, RequireComponent(typeof(TrackedVehicle))]
    public sealed class TrackedVehicleVisuals : MonoBehaviour
    {
        [Serializable]
        public struct Wheel
        {
            public Transform Pivot;
            [Min(.01f)] public float Radius;
        }

        [SerializeField] private Transform[] leftLinks, rightLinks;
        [SerializeField] private Wheel[] leftWheels = Array.Empty<Wheel>(), rightWheels = Array.Empty<Wheel>();
        [SerializeField] private Material[] paints;
        [SerializeField] private Renderer alternateMarking;
        [SerializeField] private int markingPaintIndex;

        private TrackedVehicle vehicle;
        private CombatVehicle combat;
        private Belt left, right;
        private MeshRenderer[] steelPanels;
        private Material[][] originalSlots;

        public int PaintIndex { get; private set; }
        public int PaintCount => paints.Length;
        public float LeftPhase => left.Phase;
        public float RightPhase => right.Phase;

        public void Configure(Transform[] leftShoes, Transform[] rightShoes, Material[] armorPaint,
            Renderer marking, int markedPaint, Wheel[] leftRotors, Wheel[] rightRotors)
        {
            leftLinks = leftShoes;
            rightLinks = rightShoes;
            paints = armorPaint;
            alternateMarking = marking;
            markingPaintIndex = markedPaint;
            leftWheels = leftRotors;
            rightWheels = rightRotors;
        }

        private void Awake()
        {
            vehicle = GetComponent<TrackedVehicle>();
            combat = GetComponent<CombatVehicle>();
            left = new Belt(transform, leftLinks, leftWheels);
            right = new Belt(transform, rightLinks, rightWheels);
        }

        public void SelectPaint(int index)
        {
            if ((uint)index >= paints.Length) return;
            if (steelPanels == null)
            {
                // Включаем созданный GunMount визуальный меш отдачи, если у него окрашенные детали.
                steelPanels = Array.FindAll(GetComponentsInChildren<MeshRenderer>(), renderer =>
                    Array.IndexOf(renderer.sharedMaterials, paints[0]) >= 0);
                originalSlots = Array.ConvertAll(steelPanels, renderer => renderer.sharedMaterials);
            }
            PaintIndex = index;
            if (alternateMarking != null) alternateMarking.enabled = index == markingPaintIndex;
            for (var renderer = 0; renderer < steelPanels.Length; renderer++)
            {
                var slots = Array.ConvertAll(originalSlots[renderer], slot => slot == paints[0] ? paints[index] : slot);
                steelPanels[renderer].sharedMaterials = slots;
            }
        }

        public void ResetMotion()
        {
            left.Move(0f, true);
            right.Move(0f, true);
        }

        private void LateUpdate() => Animate(Time.deltaTime);

        internal void Animate(float seconds)
        {
            left.Move(Speed(vehicle.LeftTrack, ModuleId.LeftTrack) * seconds);
            right.Move(Speed(vehicle.RightTrack, ModuleId.RightTrack) * seconds);
        }

        private float Speed(TrackedVehicle.TrackState track, ModuleId side)
        {
            if (combat != null && (combat.IsDestroyed || combat.Damage.Factor(side) <= 0f)) return 0f;
            return track.Contacts == 0 ? track.BeltSpeed :
                track.GroundSpeed + Mathf.Clamp(track.BeltSpeed - track.GroundSpeed, -.9f, .9f) * .55f;
        }

        private sealed class Belt
        {
            private readonly Transform root;
            private readonly Transform[] shoes;
            private readonly Vector3[] points, axes;
            private readonly Quaternion[] rotations;
            private readonly float[] distances;
            private readonly float length, halfPitch;
            private readonly Wheel[] wheels;
            private readonly Quaternion[] wheelRest;
            private readonly Vector3[] wheelAxes;
            private readonly float[] wheelAngles;

            public float Phase { get; private set; }

            public Belt(Transform root, Transform[] shoes, Wheel[] wheels)
            {
                this.root = root;
                this.shoes = shoes;
                this.wheels = wheels;
                points = Array.ConvertAll(shoes, shoe => root.InverseTransformPoint(shoe.position));
                rotations = Array.ConvertAll(shoes, shoe => Quaternion.Inverse(root.rotation) * shoe.rotation);
                distances = new float[shoes.Length + 1];
                for (var i = 0; i < shoes.Length; i++)
                    distances[i + 1] = distances[i] + Vector3.Distance(points[i], points[(i + 1) % shoes.Length]);
                length = distances[^1];
                halfPitch = length / shoes.Length * .40f;
                axes = Array.ConvertAll(distances, Along);
                wheelRest = Array.ConvertAll(wheels, wheel => wheel.Pivot.localRotation);
                wheelAxes = Array.ConvertAll(wheels, wheel => wheel.Pivot.parent.InverseTransformDirection(root.right));
                wheelAngles = new float[wheels.Length];
            }

            public void Move(float travel, bool reset = false)
            {
                if (travel == 0f && !reset) return;
                Phase = reset ? 0f : Mathf.Repeat(Phase + travel, length);
                for (var i = 0; i < shoes.Length; i++)
                {
                    var distance = distances[i] + Phase;
                    var bend = Quaternion.FromToRotation(axes[i], Along(distance));
                    shoes[i].SetPositionAndRotation(root.TransformPoint(Sample(distance)),
                        root.rotation * bend * rotations[i]);
                }
                for (var i = 0; i < wheels.Length; i++)
                {
                    wheelAngles[i] = reset ? 0f : Mathf.Repeat(wheelAngles[i] + travel / wheels[i].Radius * Mathf.Rad2Deg, 360f);
                    wheels[i].Pivot.localRotation = Quaternion.AngleAxis(wheelAngles[i], wheelAxes[i]) * wheelRest[i];
                }
            }

            private Vector3 Along(float distance) => Sample(distance + halfPitch) - Sample(distance - halfPitch);

            private Vector3 Sample(float distance)
            {
                distance = Mathf.Repeat(distance, length);
                var i = Array.BinarySearch(distances, distance);
                if (i < 0) i = ~i - 1;
                return Vector3.Lerp(points[i], points[(i + 1) % points.Length],
                    Mathf.InverseLerp(distances[i], distances[i + 1], distance));
            }
        }
    }
}
