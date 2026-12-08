using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace WorldEncounter.Characters.Tests
{
    public sealed class CharacterRulesTests
    {
        private static readonly IReadOnlyDictionary<string, Benefits> NoBenefits = new Dictionary<string, Benefits>();

        [Test]
        public void StatsUseFlatThenPercentThenMultiplierAndPublishOnRead()
        {
            var stats = new StatCollection();
            stats.Add("power", 20, 0, 60);
            int changes = 0;
            stats.StatChanged += (_, _, _) => changes++;
            stats.AddModifiers("gear", new[] { new Modifier("power", ModifierKind.Flat, 10), new Modifier("power", ModifierKind.AdditivePercent, 0.1f) });
            stats.AddModifiers("tree", new[] { new Modifier("power", ModifierKind.AdditivePercent, 0.4f), new Modifier("power", ModifierKind.Multiplier, 2f) });

            Assert.That(changes, Is.Zero);
            Assert.That(stats.Get("power"), Is.EqualTo(60));
            Assert.That(stats.Get("power"), Is.EqualTo(60));
            Assert.That(changes, Is.EqualTo(1));
            stats.RemoveSource("tree");
            Assert.That(stats.Get("power"), Is.EqualTo(33).Within(0.001f));
            stats.RemoveSource("gear");
            Assert.That(stats.Get("power"), Is.EqualTo(20));
        }

        [Test]
        public void ResourceIsClampedWhenMaximumFalls()
        {
            var stats = new StatCollection();
            stats.Add("health", 100, 0, 200);
            stats.AddModifiers("armor", new[] { new Modifier("health", ModifierKind.Flat, 30) });
            var health = new ResourcePool(stats, "health");
            Assert.That(health.Current, Is.EqualTo(130));
            stats.RemoveSource("armor");
            Assert.That(health.Current, Is.EqualTo(100));
            Assert.That(health.Spend(101), Is.False);
            Assert.That(health.Spend(25), Is.True);
            Assert.That(health.Current, Is.EqualTo(75));
        }

        [Test]
        public void InventoryStacksAndRefusesAnAdditionWithoutEnoughRoom()
        {
            var inventory = new Inventory(2, _ => 10);
            Assert.That(inventory.Add("crystal", 13), Is.EqualTo(Result.Success));
            Assert.That(inventory.Add("crystal", 8), Is.EqualTo(Result.Full));
            Assert.That(inventory[1].Quantity, Is.EqualTo(3));
            Assert.That(inventory.Remove(0, 4), Is.EqualTo(Result.Success));
            Assert.That(inventory.Move(1, 0), Is.EqualTo(Result.Success));
            Assert.That(inventory[0].Quantity, Is.EqualTo(9));
            Assert.That(inventory[1], Is.Null);
        }

        [Test]
        public void TwoHandedSwapIsAtomicWhenBothOldWeaponsCannotFit()
        {
            var inventory = new Inventory(2, _ => 1);
            var effects = new AbilitySet();
            var weaponGrants = new Benefits(Array.Empty<Modifier>(), new[] { new Grant("fire", 2) });
            var equipment = new Equipment(inventory,
                id => new EquipmentRules(SlotCategory.Weapon, id == "staff", false, 1, Array.Empty<Modifier>(),
                    id == "staff" ? Benefits.Empty : weaponGrants),
                (_, slot) => slot == EquipmentSlot.MainHandLeft || slot == EquipmentSlot.MainHandRight,
                _ => true, effects.ReplaceSources);
            ItemInstance sword = new ItemInstance("sword", 1);
            ItemInstance wand = new ItemInstance("wand", 1);
            Assert.That(equipment.Restore(EquipmentSlot.MainHandLeft, sword), Is.True);
            Assert.That(equipment.Restore(EquipmentSlot.MainHandRight, wand), Is.True);
            inventory.Add("staff", 1);
            inventory.Add("other", 1);
            ItemInstance staff = inventory[0];

            Assert.That(equipment.Equip(0, EquipmentSlot.MainHandRight), Is.EqualTo(Result.Full));
            Assert.That(inventory[0], Is.SameAs(staff));
            Assert.That(equipment[EquipmentSlot.MainHandLeft], Is.SameAs(sword));
            Assert.That(equipment[EquipmentSlot.MainHandRight], Is.SameAs(wand));
            Assert.That(effects.Has("fire"), Is.True);

            inventory.Remove(1, 1);
            Assert.That(equipment.Equip(0, EquipmentSlot.MainHandRight), Is.EqualTo(Result.Success));
            Assert.That(equipment[EquipmentSlot.MainHandLeft], Is.SameAs(staff));
            Assert.That(equipment[EquipmentSlot.MainHandRight], Is.SameAs(staff));
            Assert.That(effects.Has("fire"), Is.False);
            Assert.That(inventory[0].InstanceId, Is.EqualTo(wand.InstanceId));
            Assert.That(inventory[1].InstanceId, Is.EqualTo(sword.InstanceId));
            Assert.That(equipment.Unequip(EquipmentSlot.MainHandLeft), Is.EqualTo(Result.Full));
            Assert.That(equipment[EquipmentSlot.MainHandRight], Is.SameAs(staff));
        }

        [Test]
        public void SkillsSurviveOneGrantAndRetainCooldownWhenRegranted()
        {
            var abilities = new AbilitySet();
            var benefits = new Benefits(Array.Empty<Modifier>(), new[] { new Grant("fire", 2) });
            int revoked = 0, granted = 0;
            abilities.AbilityRevoked += _ => revoked++;
            abilities.AbilityGranted += _ => granted++;
            abilities.ReplaceSources(Array.Empty<string>(), new Dictionary<string, Benefits> { { "sword", benefits }, { "wand", benefits } });
            abilities.Runtime("fire").StartCooldown(10, 4);
            abilities.ReplaceSources(new[] { "sword" }, NoBenefits);
            Assert.That(abilities.Has("fire"), Is.True);
            abilities.ReplaceSources(new[] { "wand" }, new Dictionary<string, Benefits> { { "tree", benefits } });
            Assert.That(granted, Is.EqualTo(1));
            Assert.That(revoked, Is.Zero);
            abilities.ReplaceSources(new[] { "tree" }, NoBenefits);
            Assert.That(abilities.Has("fire"), Is.False);
            Assert.That(revoked, Is.EqualTo(1));
            abilities.ReplaceSources(Array.Empty<string>(), new Dictionary<string, Benefits> { { "sword", benefits } });
            Assert.That(abilities.Runtime("fire").Remaining(11), Is.EqualTo(3));
        }

        [Test]
        public void SkillTreeChecksPointsRankAndAlternativePrerequisitesOnRefund()
        {
            var nodes = new Dictionary<string, SkillNodeRules>
            {
                { "a", new SkillNodeRules("a", 1, Array.Empty<Prerequisite>(), false, new[] { Benefits.Empty }) },
                { "b", new SkillNodeRules("b", 1, Array.Empty<Prerequisite>(), false, new[] { Benefits.Empty }) },
                { "end", new SkillNodeRules("end", 2, new[] { new Prerequisite("a", 1), new Prerequisite("b", 1) }, true, new[] { Benefits.Empty }) }
            };
            var tree = new SkillTreeState(nodes, 1, (_, _) => { });
            Assert.That(tree.Unlock("end"), Is.EqualTo(Result.Requirements));
            Assert.That(tree.Unlock("a"), Is.EqualTo(Result.Success));
            Assert.That(tree.Unlock("a"), Is.EqualTo(Result.MaxRank));
            Assert.That(tree.Unlock("end"), Is.EqualTo(Result.InsufficientPoints));
            tree.AddPoints(3);
            Assert.That(tree.Unlock("end"), Is.EqualTo(Result.Success));
            Assert.That(tree.RefundRank("a"), Is.EqualTo(Result.DependentNode));
            Assert.That(tree.Unlock("b"), Is.EqualTo(Result.Success));
            Assert.That(tree.RefundRank("a"), Is.EqualTo(Result.Success));
            Assert.That(tree.RefundRank("b"), Is.EqualTo(Result.DependentNode));
            tree.RefundAll();
            Assert.That(tree.Rank("end"), Is.Zero);
            Assert.That(tree.Points, Is.EqualTo(4));
        }

        [Test]
        public void SaveVersionZeroMigratesOrderedInventoryAndDefaultLevel()
        {
            var old = new CharacterSave { inventory = new[] { new ItemSave(), new ItemSave() } };
            Assert.That(old.Upgrade(), Is.True);
            Assert.That(old.version, Is.EqualTo(CharacterSave.CurrentVersion));
            Assert.That(old.inventory[1].slot, Is.EqualTo(1));
            Assert.That(old.level, Is.EqualTo(1));
            Assert.That(new CharacterSave { version = CharacterSave.CurrentVersion + 1 }.Upgrade(), Is.False);
        }
    }
}
