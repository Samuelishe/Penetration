using System;
using NUnit.Framework;
using Penetration.Combat;
using UnityEditor;
using UnityEngine;

namespace Penetration.Tests
{
    public sealed class SA18AccuracyTests
    {
        private const int Samples = 8192;
        private const int Seed = 34157;
        private enum Condition { Settled, Driving, Turning, GunDamage }

        [Test]
        public void SettledDispersionIsDistanceDependentInTheWorldAndWorsensWithMotionAndDamage()
        {
            var weapon = AssetDatabase.LoadAssetAtPath<WeaponDefinition>("Assets/Penetration/Data/SA18.asset");
            Assert.That(weapon, Is.Not.Null);
            var distances = new[] { 18f, 39f, 80f };
            var settled = new int[distances.Length];
            for (var index = 0; index < distances.Length; index++)
            {
                var distance = distances[index];
                settled[index] = Measure(weapon, distance, Condition.Settled);
                foreach (var condition in new[] { Condition.Driving, Condition.Turning, Condition.GunDamage })
                    Assert.That(Measure(weapon, distance, condition), Is.LessThan(settled[index] - Samples / 130));
            }

            Assert.That(settled[0], Is.GreaterThan(.85f * Samples));
            Assert.That(settled[1], Is.InRange((int)(.32f * Samples), (int)(.86f * Samples)));
            Assert.That(settled[2], Is.InRange((int)(.06f * Samples), (int)(.44f * Samples)));
        }

        private static int Measure(WeaponDefinition weapon, float distance, Condition condition)
        {
            var state = new WeaponState(weapon, Seed);
            var ammunition = state.SelectedAmmo;
            var muzzle = new Vector3(0f, 1.74f, 0f);
            var target = new Vector3(0f, 1.02f, distance);
            var direction = (ProjectileTrajectory.Elevate(muzzle, target, ammunition) - muzzle).normalized;
            var radial = new float[Samples];
            var hits = 0;
            var angle = 0f;
            for (var index = 0; index < Samples; index++)
            {
                state.Reset();
                var moving = condition == Condition.Driving;
                var turning = condition == Condition.Turning;
                state.Aim(.02f, moving ? 3.1f : 0f, turning ? .8f : 0f,
                    turning ? weapon.YawSpeed : 0f, turning ? weapon.PitchSpeed : 0f,
                    condition == Condition.GunDamage);
                angle = state.Spread;
                if (!state.TryFire(direction, true, false, out var scattered))
                    Assert.Fail("A loaded weapon must produce a flight direction.");
                var duration = distance / (ammunition.Speed * scattered.z);
                var crossing = muzzle + ProjectileTrajectory.Displacement(scattered * ammunition.Speed, ammunition.Drop, duration);
                if (HitsFrontalSilhouette(crossing)) hits++;
                radial[index] = new Vector2(crossing.x - target.x, crossing.y - target.y).magnitude;
            }

            Array.Sort(radial);
            var cone = Mathf.Tan(angle * Mathf.Deg2Rad) * distance;
            var median = radial[Samples / 2];
            var p95 = radial[(int)(Samples * .95f)];
            var central = Array.BinarySearch(radial, cone * .5f);
            if (central < 0) central = ~central;
            var centralShare = central / (float)Samples;
            var centerRange = condition switch
            {
                Condition.Settled or Condition.GunDamage => (.44f, .52f),
                Condition.Driving => (.37f, .45f),
                _ => (.30f, .40f)
            };
            Assert.That(centralShare, Is.InRange(centerRange.Item1, centerRange.Item2));
            Assert.That(median / cone, Is.InRange(.48f, .71f));
            Assert.That(p95 / cone, Is.InRange(.83f, 1.01f));
            Assert.That(radial[^1] / cone, Is.LessThan(1.025f));
            Assert.That(radial[^1] / cone, Is.GreaterThan(.88f));
            TestContext.WriteLine(FormattableString.Invariant(
                $"SA18 seed={Seed} n={Samples} range={distance:F0}m condition={condition} cone={angle:F2}deg hits={hits} ({100f * hits / Samples:F1}%) innerHalf={100f * centralShare:F1}% p50={median:F3}m p95={p95:F3}m"));
            return hits;
        }

        private static bool HitsFrontalSilhouette(Vector3 point)
        {
            var width = Mathf.Abs(point.x);
            return width <= .50f && point.y is >= .24f and <= 1.43f ||
                width <= .43f && point.y is > 1.43f and <= 2.10f ||
                width is >= .49f and <= .86f && point.y is >= .11f and <= .92f;
        }
    }
}
