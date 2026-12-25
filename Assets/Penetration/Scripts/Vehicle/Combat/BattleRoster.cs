using System;
using System.Collections.Generic;
using UnityEngine;

namespace Penetration.Combat
{
    internal enum BattleTeam { Neutral, First, Second }

    internal sealed class BattleParticipant
    {
        internal int Id { get; }
        internal string Nickname { get; }
        internal BattleTeam Team { get; }
        internal bool IsAI { get; }
        internal CombatVehicle Vehicle { get; }

        internal BattleParticipant(int id, string nickname, BattleTeam team, bool isAI, CombatVehicle vehicle)
        {
            Id = id;
            Nickname = nickname;
            Team = team;
            IsAI = isAI;
            Vehicle = vehicle;
        }
    }

    internal sealed class BattleRoster
    {
        private static readonly string[] BotNames =
        {
            "ПельменьНаГусеницах", "ДедНаРеверсе", "БронеКабачок", "ВодительТабуретки", "Рикошетыч",
            "ГусеничныйКот", "МастерЗаднегоХода", "КустПереехал",
            "PotatoCommander", "TrackEnjoyer", "SirCampALot", "OopsNoAmmo", "CertifiedBush",
            "TacticalTurnip", "ReverseGear", "TinyTurret"
        };

        private readonly List<BattleParticipant> participants = new();
        private readonly HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> available = new();
        private System.Random random;
        internal IReadOnlyList<BattleParticipant> Participants => participants;
        internal int Generation { get; private set; }

        internal void Begin(int seed)
        {
            Generation++;
            participants.Clear();
            names.Clear();
            available.Clear();
            available.AddRange(BotNames);
            random = new System.Random(seed);
        }

        internal void Add(CombatVehicle vehicle, BattleTeam team, bool isAI, string nickname = null)
        {
            var id = participants.Count + 1;
            if (isAI)
            {
                while (available.Count > 0)
                {
                    var position = random.Next(available.Count);
                    nickname = available[position];
                    available.RemoveAt(position);
                    if (!names.Contains(nickname)) break;
                }
            }
            var requested = nickname ?? (isAI ? "Бот" : PlayerNickname.Default);
            nickname = requested;
            for (var suffix = 2; !names.Add(nickname); suffix++) nickname = $"{requested} {suffix}";
            participants.Add(new BattleParticipant(id, nickname, team, isAI, vehicle));
        }
    }

    internal static class PlayerNickname
    {
        internal const string Default = "Игрок";
        internal const int MaxLength = 24;
        private const string Key = "penetration.player.nickname";

        internal static string Load() => Normalize(PlayerPrefs.GetString(Key, Default));

        internal static string Save(string value)
        {
            var nickname = Normalize(value);
            PlayerPrefs.SetString(Key, nickname);
            PlayerPrefs.Save();
            return nickname;
        }

        internal static string Normalize(string value)
        {
            var nickname = value?.Trim();
            if (string.IsNullOrWhiteSpace(nickname) || Array.Exists(nickname.ToCharArray(), char.IsControl))
                return Default;
            if (nickname.Length <= MaxLength) return nickname;
            var length = char.IsHighSurrogate(nickname[MaxLength - 1]) ? MaxLength - 1 : MaxLength;
            return nickname[..length].TrimEnd();
        }
    }
}
