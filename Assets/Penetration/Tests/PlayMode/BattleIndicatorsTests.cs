using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Penetration.Combat;
using Penetration.Vehicle;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Penetration.Tests
{
    public sealed class BattleIndicatorsTests
    {
        [Test]
        public void RosterReservesThePlayerNameAndKeepsUniqueIdsAndBotNames()
        {
            var roster = new BattleRoster();
            roster.Begin(12);
            roster.Add(null, BattleTeam.First, false, "PotatoCommander");
            for (var index = 0; index < 12; index++) roster.Add(null, BattleTeam.Second, true);
            var names = roster.Participants.Select(participant => participant.Nickname).ToArray();
            Assert.That(names.Distinct(System.StringComparer.OrdinalIgnoreCase).Count(), Is.EqualTo(names.Length));
            Assert.That(roster.Participants.Select(participant => participant.Id).Distinct().Count(), Is.EqualTo(names.Length));
            Assert.That(roster.Participants.Skip(1).All(participant => participant.IsAI), Is.True);
            Assert.That(roster.Participants.Select(participant => participant.Nickname), Is.EqualTo(names));
            var generation = roster.Generation;
            roster.Begin(13);
            Assert.That(roster.Generation, Is.GreaterThan(generation));
            Assert.That(roster.Participants, Is.Empty);
            Assert.That(PlayerNickname.Normalize("   "), Is.EqualTo("Игрок"));
            Assert.That(PlayerNickname.Normalize("  Водитель  "), Is.EqualTo("Водитель"));
        }

        [UnityTest]
        public IEnumerator MarkersFollowVehiclesAndKeepSpottedStateAndSmoothHealth()
        {
            yield return SceneManager.LoadSceneAsync(DuelMatch.BattleScene);
            yield return null;
            var duel = Object.FindAnyObjectByType<DuelMatch>();
            duel.enabled = false;
            var target = duel.Opponent;
            var player = duel.Player;
            var camera = new GameObject("Marker test camera").AddComponent<Camera>();
            camera.enabled = false;
            camera.fieldOfView = 58f;
            camera.transform.SetPositionAndRotation(target.transform.position + new Vector3(0f, 2f, -12f),
                Quaternion.identity);
            var root = new VisualElement();
            using var overlay = new BattleIndicators(root, duel.World, player);
            target.SetBattleVisible(true);
            overlay.Update(camera, 960f, 540f, .016f);
            var marker = root.Q<VisualElement>("battle-marker-2");
            Assert.That(root.Q<VisualElement>("battle-marker-1"), Is.Null);
            Assert.That(marker.style.display.value, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(marker.Q<Label>(className: "battle-model").text, Is.EqualTo("Renault FT"));
            Assert.That(marker.Q<Label>(className: "battle-ai").style.display.value, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(marker.Q<Label>(className: "battle-nick").text,
                Is.EqualTo(duel.World.Roster.Participants[1].Nickname));
            var initial = marker.transform.position;
            target.GetComponent<TrackedVehicle>().ResetAt(target.transform.position + Vector3.right * 1.3f,
                target.transform.rotation);
            yield return new WaitForFixedUpdate();
            yield return null;
            overlay.Update(camera, 960f, 540f, .016f);
            Assert.That(marker.transform.position.x, Is.GreaterThan(initial.x + 10f));

            var shift = marker.transform.position.x;
            camera.fieldOfView = 18f;
            overlay.Update(camera, 1280f, 720f, .016f);
            var pixel = camera.WorldToViewportPoint(target.IndicatorAnchor);
            Assert.That(marker.transform.position.x, Is.EqualTo(pixel.x * 1280f - 82f).Within(.1f));
            Assert.That(marker.transform.position.x, Is.GreaterThan(shift));

            target.Damage.Apply(new Shot(420, player.Weapon.SelectedAmmo, default, Vector3.forward), 26f, 1f, ModuleId.None);
            overlay.Update(camera, 1280f, 720f, .04f);
            var fill = marker.Q<VisualElement>(className: "battle-fill");
            Assert.That(fill.style.width.value.value, Is.InRange(86.1f, 99.9f));
            Assert.That(marker.Q<Label>(className: "battle-hp").text, Is.EqualTo("430 / 500"));
            overlay.Update(camera, 1280f, 720f, 1f);
            Assert.That(fill.style.width.value.value, Is.EqualTo(86f).Within(.01f));

            target.Damage.DamageModule(ModuleId.FuelTank, 84f);
            target.Advance(.5f);
            target.SetBattleVisible(false);
            target.Advance(.5f);
            overlay.Update(camera, 1280f, 720f, 1f);
            Assert.That(marker.style.display.value, Is.EqualTo(DisplayStyle.None));
            Assert.That(Popups(root), Is.Empty);
            target.SetBattleVisible(true);
            overlay.Update(camera, 1280f, 720f, .05f);
            Assert.That(Popups(root), Is.Empty, "Spotted targets must not replay an unseen hit or pending fire damage.");

            duel.Restart(42);
            yield return new WaitForFixedUpdate();
            yield return null;
            camera.transform.position = target.transform.position + new Vector3(0f, 2f, -12f);
            target.SetBattleVisible(true);
            overlay.Update(camera, 1280f, 720f, .05f);
            Assert.That(root.Q<VisualElement>("battle-marker-2"), Is.SameAs(marker));
            Assert.That(marker.Q<Label>(className: "battle-hp").text, Is.EqualTo("500 / 500"));
            Assert.That(Popups(root), Is.Empty);
            Object.Destroy(camera.gameObject);
        }

        [UnityTest]
        public IEnumerator FireBatchesActualLossAndAmmoDetonationReportsRemainingHullHp()
        {
            yield return SceneManager.LoadSceneAsync(DuelMatch.RangeScene);
            yield return null;
            var range = Object.FindAnyObjectByType<ProvingGroundRange>();
            var target = range.Targets[0];
            var root = new VisualElement();
            using var overlay = new BattleIndicators(root, range.World, range.Player);
            var camera = new GameObject("Damage feedback camera").AddComponent<Camera>();
            camera.enabled = false;
            camera.transform.position = target.transform.position + new Vector3(0f, 2f, -12f);
            var emitted = new List<BattleFeedback>();
            range.World.Feedback += emitted.Add;
            var initial = target.Damage.Health;
            target.Damage.DamageModule(ModuleId.FuelTank, 84f);
            for (var index = 0; index < 3; index++) target.Advance(.125f);
            overlay.Update(camera, 960f, 540f, .375f);
            Assert.That(Popups(root), Is.Empty);
            target.Advance(.125f);
            overlay.Update(camera, 960f, 540f, .125f);
            Assert.That(Popups(root), Is.EqualTo(new[] { "−4" }));
            target.Advance(.25f);
            Assert.That(target.Extinguish(), Is.True);
            overlay.Update(camera, 960f, 540f, .25f);
            Assert.That(Popups(root), Does.Contain("−2"));
            target.Advance(1f);
            Assert.That(emitted.Sum(item => item.Damage), Is.EqualTo(initial - target.Damage.Health));
            Assert.That(target.Damage.Health, Is.EqualTo(494));

            for (var strike = 0; strike < 3; strike++) target.Damage.DamageModule(ModuleId.AmmoRack, 34f);
            Assert.That(target.Damage.Condition(ModuleId.AmmoRack), Is.EqualTo(ModuleCondition.Critical));
            var round = range.Player.Weapon.SelectedAmmo;
            round.Drop = 0f;
            var direction = -target.transform.right;
            var start = RackPath(target, round, direction);
            emitted.Clear();
            range.World.Launch(range.Player, round, start, direction);
            range.World.Step(.05f);
            Assert.That(emitted, Has.Count.EqualTo(1));
            Assert.That(emitted[0].Kind, Is.EqualTo(BattleFeedbackKind.Detonation));
            Assert.That(emitted[0].Damage, Is.EqualTo(494));
            Assert.That(range.Player.LastImpact.Damage, Is.EqualTo(494));
            overlay.Update(camera, 960f, 540f, .1f);
            var participant = range.World.Roster.Participants.Single(item => item.Vehicle == target);
            var marker = root.Q<VisualElement>($"battle-marker-{participant.Id}");
            Assert.That(marker.style.display.value, Is.EqualTo(DisplayStyle.None));
            Assert.That(Popups(root), Does.Contain("Взрыв боеукладки\n−494"));
            range.Restore();
            overlay.Update(camera, 960f, 540f, .1f);
            Assert.That(Popups(root), Is.Empty);
            Assert.That(target.Damage.Health, Is.EqualTo(500));
            Object.Destroy(camera.gameObject);
        }

        private static string[] Popups(VisualElement root) => root.Query<Label>(className: "battle-popup").ToList()
            .Where(item => item.style.display.value == DisplayStyle.Flex).Select(item => item.text).ToArray();

        private static Vector3 RackPath(CombatVehicle target, Ammunition round, Vector3 direction)
        {
            var contacts = new List<DamageContact>();
            var crossed = new HashSet<(CombatVehicle, ArmorPlate)>();
            for (var y = .63f; y < 1.2f; y += .03f)
            for (var z = -.62f; z < -.05f; z += .04f)
            {
                crossed.Clear();
                var ammo = round;
                var start = target.transform.TransformPoint(new Vector3(2f, y, z));
                while (true)
                {
                    var contact = default(CombatContact);
                    var found = false;
                    target.Armor.Trace(new Ray(start, direction), 3f, crossed, ref contact, ref found);
                    if (!found) break;
                    var plate = contact.Plate;
                    var resistance = new ArmorResistance(plate.Millimeters, ArmorPlate.Facing(direction, contact.Normal),
                        ammo.Penetration);
                    if (resistance.Outcome != HitOutcome.Penetration) break;
                    if (!plate.External)
                    {
                        target.Layout.Collect(contact.Point + direction * .001f, direction,
                            target.Layout.Reach(ammo, resistance), contacts);
                        if (contacts.Any(hit => !hit.Crew && target.Profile.Modules[hit.Index].Id == ModuleId.AmmoRack))
                            return start;
                        break;
                    }
                    crossed.Add((target, plate));
                    ammo.Penetration = resistance.Margin;
                }
            }
            throw new AssertionException("No SA18 path to the ammo rack.");
        }
    }
}
