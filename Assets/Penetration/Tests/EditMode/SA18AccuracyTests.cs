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

        private enum Condition
        {
            Settled,
            Driving,
            Turning,
            GunDamage
        }

        [Test]
        public void SettledDispersionIsDistanceDependentInTheWorldAndWorsensWithMotionAndDamage()
        {
            var weapon = AssetDatabase.LoadAssetAtPath<WeaponDefinition>("Assets/Penetration/Data/SA18.asset");
            Assert.That(weapon, Is.Not.Null);
            var distances = new[] { 22f, 39f, 100f, 200f };
            var settled = new int[distances.Length];
            for (var index = 0; index < distances.Length; index++)
            {
                var distance = distances[index];
                var fullyAimed = Measure(weapon, distance, Condition.Settled);
                settled[index] = fullyAimed.Hits;
                foreach (var condition in new[] { Condition.Driving, Condition.Turning, Condition.GunDamage })
                {
                    var unsettled = Measure(weapon, distance, condition);
                    Assert.That(unsettled.Median, Is.GreaterThan(1.3f * fullyAimed.Median));
                    if (distance > 22f || condition != Condition.GunDamage)
                        Assert.That(unsettled.Hits, Is.LessThan(settled[index] - Samples / 130));
                }
            }

            Assert.That(settled[0], Is.GreaterThan(.97f * Samples));
            Assert.That(settled[1], Is.InRange((int)(.94f * Samples), Samples - 1));
            Assert.That(settled[2], Is.InRange((int)(.50f * Samples), (int)(.65f * Samples)));
            Assert.That(settled[3], Is.InRange((int)(.14f * Samples), (int)(.25f * Samples)));
        }

        private static (int Hits, float Median) Measure(WeaponDefinition weapon, float distance, Condition condition)
        {
            var state = new WeaponState(weapon, Seed);
            var ammunition = state.SelectedAmmo;
            var muzzle = new Vector3(0f, 1.74f, 0f);
            var target = new Vector3(0f, 1.02f, distance);
            var direction = (ProjectileTrajectory.Elevate(muzzle, target, ammunition) - muzzle).normalized;
            var radial = new float[Samples];
            var hits = 0;
            var angle = 0f;
            var spread = default(ShotSpread);
            var sum = Vector2.zero;
            for (var index = 0; index < Samples; index++)
            {
                state.Reset();
                var moving = condition == Condition.Driving;
                var turning = condition == Condition.Turning;
                state.Aim(.02f, moving ? 3.1f : 0f, turning ? .8f : 0f,
                    turning ? weapon.YawSpeed : 0f, turning ? weapon.PitchSpeed : 0f,
                    condition == Condition.GunDamage);
                angle = state.Spread;
                spread = new ShotSpread(muzzle, direction, target, Vector3.forward, ammunition, angle);
                if (!state.TryFire(spread, true, false, out var scattered))
                    Assert.Fail("A loaded weapon must produce a flight direction.");
                var duration = distance / (ammunition.Speed * scattered.z);
                var crossing = muzzle +
                               ProjectileTrajectory.Displacement(scattered * ammunition.Speed, ammunition.Drop,
                                   duration);
                if (HitsFrontalSilhouette(crossing)) hits++;
                var offset = new Vector2(crossing.x - spread.Center.x, crossing.y - spread.Center.y);
                sum += offset;
                radial[index] = offset.magnitude;
            }

            Array.Sort(radial);
            var cone = spread.Radius;
            var median = radial[Samples / 2];
            var p95 = radial[(int)(Samples * .95f)];
            var central = Array.BinarySearch(radial, cone * .5f);
            if (central < 0) central = ~central;
            var centralShare = central / (float)Samples;
            if (condition == Condition.Settled)
            {
                if (distance < weapon.CloseFocusRange)
                {
                    Assert.That(centralShare, Is.GreaterThan(.90f));
                    Assert.That(median / cone, Is.LessThan(.04f));
                }
                else
                {
                    Assert.That(centralShare, Is.InRange(.79f, .85f));
                    Assert.That(median / cone, Is.InRange(.30f, .36f));
                    Assert.That(p95 / cone, Is.InRange(.60f, .66f));
                }
            }

            Assert.That(radial[^1] / cone, Is.LessThanOrEqualTo(1f));
            Assert.That(sum.magnitude / (Samples * cone), Is.LessThan(.015f));
            Assert.That(radial[^1] / cone, Is.GreaterThan(.80f));
            TestContext.WriteLine(FormattableString.Invariant(
                $"SA18 seed={Seed} n={Samples} range={distance:F0}m condition={condition} cone={angle:F2}deg radius={cone:F3}m hits={hits} ({100f * hits / Samples:F1}%) innerHalf={100f * centralShare:F1}% p50={median:F3}m p95={p95:F3}m"));
            return (hits, median);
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
