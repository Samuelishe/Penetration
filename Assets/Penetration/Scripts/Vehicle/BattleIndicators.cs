using System;
using System.Collections.Generic;
using Penetration.Combat;
using UnityEngine;
using UnityEngine.UIElements;

namespace Penetration.Vehicle
{
    internal sealed class BattleIndicators : IDisposable
    {
        private const float Width = 164f, Height = 52f;
        private const float FireInterval = .48f, PopupDuration = 1.35f;
        private static readonly Color Friendly = new(.53f, .76f, .54f);
        private static readonly Color Enemy = new(.89f, .49f, .44f);
        private static readonly Color Neutral = new(.74f, .75f, .64f);

        private sealed class Popup
        {
            internal readonly Label Label = Text("", "battle-popup");
            internal float Remaining;
        }

        private sealed class Marker
        {
            internal readonly VisualElement Plate = Element("battle-marker");
            internal readonly Label Model = Text("", "battle-model"), Nick = Text("", "battle-nick");
            internal readonly Label AI = Text("AI", "battle-ai"), Health = Text("", "battle-hp");
            internal readonly VisualElement Fill = Element("battle-fill");
            private readonly VisualElement mass = new() { pickingMode = PickingMode.Ignore };
            internal readonly Popup[] Popups = { new(), new(), new(), new() };
            internal BattleParticipant Participant;
            internal int LastHealth, FireDamage, NextPopup;
            internal float HealthFraction, FireTime;
            internal Vector3 Projection;

            internal Marker(VisualElement layer)
            {
                Plate.style.width = Width;
                Plate.style.height = Height;
                var identity = Element("battle-identity");
                identity.Add(AI);
                identity.Add(Nick);
                var track = Element("battle-track");
                track.Add(Fill);
                Plate.Add(Model);
                mass.style.position = Position.Absolute;
                mass.style.left = 4;
                mass.style.top = 2;
                mass.style.width = 20;
                mass.style.height = 16;
                Plate.Add(mass);
                Plate.Add(identity);
                Plate.Add(track);
                Plate.Add(Health);
                layer.Add(Plate);
                foreach (var popup in Popups) layer.Add(popup.Label);
                Clear();
            }

            internal void Bind(BattleParticipant participant, BattleTeam localTeam)
            {
                Participant = participant;
                Model.text = participant.Vehicle.ModelName;
                Show(mass, participant.Vehicle.HasMassClass);
                if (participant.Vehicle.HasMassClass)
                    mass.style.backgroundImage = new StyleBackground(MassClassIcon.Get(participant.Vehicle.MassClass));
                Nick.text = participant.Nickname;
                Plate.name = $"battle-marker-{participant.Id}";
                var color = participant.Team == BattleTeam.Neutral ? Neutral :
                    participant.Team == localTeam ? Friendly : Enemy;
                Fill.style.backgroundColor = Nick.style.color = color;
                AI.style.color = color;
                Show(AI, participant.IsAI);
                Clear();
            }

            internal void Clear()
            {
                LastHealth = -1;
                HealthFraction = 1f;
                FireDamage = NextPopup = 0;
                FireTime = 0f;
                Show(Plate, false);
                foreach (var popup in Popups)
                {
                    popup.Remaining = 0f;
                    Show(popup.Label, false);
                }
            }
        }

        private readonly VisualElement layer;
        private readonly CombatWorld world;
        private readonly CombatVehicle local;
        private readonly List<Marker> markers = new();
        private readonly List<Marker> projected = new();
        private readonly List<Rect> occupied = new();
        private readonly Dictionary<CombatVehicle, Marker> byVehicle = new();
        private int generation = -1, participantCount;

        internal BattleIndicators(VisualElement parent, CombatWorld world, CombatVehicle local)
        {
            this.world = world;
            this.local = local;
            layer = Element("battle-layer");
            parent.Add(layer);
            world.Feedback += OnFeedback;
            world.VisibilityChanged += OnVisibilityChanged;
        }

        internal void Update(Camera camera, float width, float height, float seconds)
        {
            BindRoster();
            if (width < 220f || height < 120f || camera == null) return;
            projected.Clear();
            occupied.Clear();
            foreach (var marker in byVehicle.Values)
            {
                var vehicle = marker.Participant.Vehicle;
                if (vehicle == null || !vehicle.isActiveAndEnabled || !vehicle.BattleVisible)
                {
                    marker.Clear();
                    continue;
                }

                var state = vehicle.Damage;
                var fraction = (float)state.Health / state.Maximum;
                var justSeen = marker.LastHealth < 0;
                if (marker.LastHealth != state.Health)
                {
                    marker.LastHealth = state.Health;
                    marker.Health.text = $"{state.Health} / {state.Maximum}";
                }
                marker.HealthFraction = justSeen ? fraction :
                    Mathf.Lerp(marker.HealthFraction, fraction, 1f - Mathf.Exp(-9f * seconds));
                marker.Fill.style.width = Length.Percent(marker.HealthFraction * 100f);

                foreach (var popup in marker.Popups) popup.Remaining -= seconds;
                if (marker.FireDamage > 0)
                {
                    marker.FireTime += seconds;
                    if (marker.FireTime >= FireInterval || state.FireRemaining <= 0f)
                    {
                        Pop(marker, new BattleFeedback(vehicle, BattleFeedbackKind.Fire, marker.FireDamage));
                        marker.FireDamage = 0;
                        marker.FireTime = 0f;
                    }
                }

                marker.Projection = camera.WorldToViewportPoint(vehicle.IndicatorAnchor);
                var point = marker.Projection;
                if (point.z > camera.nearClipPlane && point.x is >= 0f and <= 1f && point.y >= 0f &&
                    (point.y <= 1f || camera.WorldToViewportPoint(vehicle.transform.position).y < 1f))
                    projected.Add(marker);
                else Hide(marker);
            }

            projected.Sort(CompareDepth);
            foreach (var marker in projected) Arrange(marker, width, height);
        }

        private void BindRoster()
        {
            var roster = world.Roster;
            if (generation != roster.Generation)
            {
                generation = roster.Generation;
                participantCount = 0;
                byVehicle.Clear();
                foreach (var marker in markers) marker.Clear();
            }
            var participants = roster.Participants;
            if (participantCount == participants.Count) return;
            var localTeam = BattleTeam.Neutral;
            foreach (var participant in participants)
                if (participant.Vehicle == local) localTeam = participant.Team;
            for (; participantCount < participants.Count; participantCount++)
            {
                var participant = participants[participantCount];
                if (participant.Vehicle == null || participant.Vehicle == local) continue;
                if (byVehicle.Count == markers.Count) markers.Add(new Marker(layer));
                var marker = markers[byVehicle.Count];
                marker.Bind(participant, localTeam);
                byVehicle.Add(participant.Vehicle, marker);
            }
        }

        private void Arrange(Marker marker, float width, float height)
        {
            var point = marker.Projection;
            var alive = !marker.Participant.Vehicle.IsDestroyed;
            var reserved = 0f;
            foreach (var popup in marker.Popups)
                if (popup.Remaining > 0f) reserved += PopupHeight(popup) + 3f;
            if (!alive && reserved == 0f)
            {
                Hide(marker);
                return;
            }

            var x = Mathf.Clamp(point.x * width - Width * .5f, 6f, width - Width - 6f);
            if (reserved > 0f) reserved += 24f;
            var top = Mathf.Clamp((1f - point.y) * height - Height, 6f + reserved, height - Height - 6f);
            var card = new Rect(x, top, Width, Height);
            var fits = false;
            for (var row = 0; row < 3; row++)
            {
                card.y = top - row * (Height + 6f + reserved);
                if (card.y < 6f + reserved) break;
                var bounds = new Rect(card.x - 3f, card.y - reserved, Width + 6f, Height + reserved);
                if (Overlaps(bounds)) continue;
                occupied.Add(bounds);
                fits = true;
                break;
            }
            if (!fits)
            {
                Hide(marker);
                return;
            }

            Show(marker.Plate, alive);
            Move(marker.Plate, card.x, card.y);
            var nextTop = card.y;
            for (var distance = 1; distance <= marker.Popups.Length; distance++)
            {
                var popup = marker.Popups[(marker.NextPopup - distance + marker.Popups.Length) % marker.Popups.Length];
                var root = popup.Label;
                Show(root, popup.Remaining > 0f);
                if (popup.Remaining <= 0f) continue;
                var progress = 1f - popup.Remaining / PopupDuration;
                var left = Mathf.Clamp(card.center.x - 106f, 4f, width - 216f);
                nextTop = Mathf.Min(nextTop, card.y - progress * 24f) - PopupHeight(popup) - 3f;
                Move(root, left, Mathf.Max(2f, nextTop));
                root.style.opacity = Mathf.Clamp01(popup.Remaining / .42f);
            }
        }

        private static float PopupHeight(Popup popup) => popup.Label.text.Contains('\n') ? 40f : 22f;

        private bool Overlaps(Rect bounds)
        {
            foreach (var existing in occupied)
                if (bounds.Overlaps(existing)) return true;
            return false;
        }

        private void OnFeedback(BattleFeedback feedback)
        {
            if (!feedback.Vehicle.BattleVisible) return;
            BindRoster();
            if (!byVehicle.TryGetValue(feedback.Vehicle, out var marker)) return;
            if (feedback.Kind == BattleFeedbackKind.Fire) marker.FireDamage += feedback.Damage;
            else Pop(marker, feedback);
        }

        private void OnVisibilityChanged(CombatVehicle vehicle, bool visible)
        {
            if (!visible && byVehicle.TryGetValue(vehicle, out var marker)) marker.Clear();
        }

        private static void Pop(Marker marker, BattleFeedback feedback)
        {
            var slot = marker.Popups[marker.NextPopup];
            marker.NextPopup = (marker.NextPopup + 1) % marker.Popups.Length;
            slot.Remaining = PopupDuration;
            var label = slot.Label;
            var external = feedback.Module == ModuleId.None ? "" : feedback.Vehicle.ModuleLabel(feedback.Module) + " · урон";
            var detail = external.Length > 0 ? "\n" + external : "";
            label.text = feedback.Kind switch
            {
                BattleFeedbackKind.Blocked => "Не пробил" + detail,
                BattleFeedbackKind.Ricochet => "Рикошет" + detail,
                BattleFeedbackKind.ExternalModule => external,
                BattleFeedbackKind.Detonation => $"Взрыв боеукладки\n−{feedback.Damage}",
                _ => $"−{feedback.Damage}"
            };
            label.style.color = feedback.Kind switch
            {
                BattleFeedbackKind.Ricochet => new Color(.72f, .82f, .95f),
                BattleFeedbackKind.Fire or BattleFeedbackKind.Detonation => new Color(1f, .66f, .46f),
                BattleFeedbackKind.Damage => new Color(1f, .84f, .53f),
                _ => new Color(.90f, .89f, .82f)
            };
            label.style.opacity = 1f;
            label.BringToFront();
        }

        private static int CompareDepth(Marker first, Marker second)
        {
            var depth = first.Projection.z.CompareTo(second.Projection.z);
            return depth == 0 ? first.Participant.Id.CompareTo(second.Participant.Id) : depth;
        }

        private static void Hide(Marker marker)
        {
            Show(marker.Plate, false);
            foreach (var popup in marker.Popups) Show(popup.Label, false);
        }

        private static void Show(VisualElement element, bool visible)
        {
            var display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (element.style.display.value != display) element.style.display = display;
        }

        private static void Move(VisualElement element, float left, float top)
        {
            element.transform.position = new Vector3(left, top);
        }

        private static VisualElement Element(string style)
        {
            var element = new VisualElement { pickingMode = PickingMode.Ignore };
            element.AddToClassList(style);
            return element;
        }

        private static Label Text(string text, string style)
        {
            var label = new Label(text) { pickingMode = PickingMode.Ignore, enableRichText = false };
            label.AddToClassList(style);
            return label;
        }

        public void Dispose()
        {
            world.Feedback -= OnFeedback;
            world.VisibilityChanged -= OnVisibilityChanged;
            layer.RemoveFromHierarchy();
        }
    }
}
