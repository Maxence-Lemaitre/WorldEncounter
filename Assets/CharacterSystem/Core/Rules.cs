using System;

namespace WorldEncounter.Characters
{
    public enum Result
    {
        Success, Invalid, Full, Empty, Incompatible, Requirements, Busy, NotGranted,
        Cooldown, InsufficientResource, InvalidTarget, InsufficientPoints, MaxRank, DependentNode,
        FileMissing, InvalidSave, FileError
    }

    public enum ModifierKind { Flat, AdditivePercent, Multiplier }
    public enum EquipmentSlot { Head, Chest, Gloves, Boots, MainHandLeft, MainHandRight }
    public enum SlotCategory { Helmet, Armor, Gloves, Boots, Weapon, Shield }
    public enum ItemRarity { Common, Uncommon, Rare }
    public enum TargetKind { Self, Direction, Ground, Target }

    public readonly struct Modifier
    {
        public readonly string StatId;
        public readonly ModifierKind Kind;
        public readonly float Value;

        public Modifier(string statId, ModifierKind kind, float value)
        {
            StatId = statId;
            Kind = kind;
            Value = value;
        }
    }

    public readonly struct Grant
    {
        public readonly string AbilityId;
        public readonly int SuggestedSlot;

        public Grant(string abilityId, int suggestedSlot = 0)
        {
            AbilityId = abilityId;
            SuggestedSlot = suggestedSlot;
        }
    }

    public sealed class Benefits
    {
        public static readonly Benefits Empty = new Benefits(Array.Empty<Modifier>(), Array.Empty<Grant>());
        public readonly Modifier[] Modifiers;
        public readonly Grant[] Grants;

        public Benefits(Modifier[] modifiers, Grant[] grants)
        {
            Modifiers = modifiers;
            Grants = grants;
        }
    }
}
