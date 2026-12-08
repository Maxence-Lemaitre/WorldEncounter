using System;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace WorldEncounter.Characters.Tests
{
    public sealed class CharacterIntegrationTests
    {
        [Test]
        public void SceneReferencesTheSandboxAndItsProfile()
        {
            const string path = "Assets/Scenes/DEV/CombatsAndPlayer.unity";
            Scene scene = SceneManager.GetSceneByPath(path);
            bool alreadyOpen = scene.IsValid() && scene.isLoaded;
            if (!alreadyOpen) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    if (!root.TryGetComponent(out CombatSandbox sandbox)) continue;
                    var properties = new SerializedObject(sandbox);
                    Assert.That(properties.FindProperty("profile").objectReferenceValue, Is.Not.Null);
                    Assert.That(properties.FindProperty("view").objectReferenceValue, Is.Not.Null);
                    return;
                }
                Assert.Fail("Sandbox component missing in CombatsAndPlayer.");
            }
            finally
            {
                if (!alreadyOpen) EditorSceneManager.CloseScene(scene, true);
            }
        }

        [Test]
        public void AssetProfileRoundTripsEquipmentGrantsStatsAndRanks()
        {
            CharacterDefinition profile = AssetDatabase.LoadAssetAtPath<CharacterDefinition>(
                "Assets/CharacterSystem/Data/Profiles/CombatSandbox.asset");
            Assert.That(profile, Is.Not.Null);
            var go = new GameObject("Character integration test");
            string file = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json");
            try
            {
                Character character = go.AddComponent<Character>();
                character.Initialize(profile);

                Assert.That(character.State.Abilities.Has("sandbox.dash"), Is.True);
                int sword = FindItem(character, "sandbox.sword");
                Assert.That(character.Equip(sword, EquipmentSlot.MainHandRight), Is.EqualTo(Result.Success));
                Assert.That(character.State.Stats.Get("sandbox.strength"), Is.EqualTo(20));
                Assert.That(character.State.Abilities.Has("sandbox.fireball"), Is.True);
                Assert.That(character.Unlock("sandbox.vigor"), Is.EqualTo(Result.Success));
                Assert.That(character.Unlock("sandbox.might"), Is.EqualTo(Result.Success));
                character.State.Resource("sandbox.health").Set(54f);
                string id = character.State.Equipment[EquipmentSlot.MainHandRight].InstanceId;
                Assert.That(character.Save(file), Is.EqualTo(Result.Success));
                Assert.That(character.Save(file), Is.EqualTo(Result.Success));

                character.ResetState();
                Assert.That(character.State.Abilities.Has("sandbox.fireball"), Is.False);
                Assert.That(character.Load(file), Is.EqualTo(Result.Success));
                Assert.That(character.State.Equipment[EquipmentSlot.MainHandRight].InstanceId, Is.EqualTo(id));
                Assert.That(character.State.Stats.Get("sandbox.strength"), Is.EqualTo(25));
                Assert.That(character.State.Stats.Get("sandbox.health"), Is.EqualTo(110));
                Assert.That(character.State.Resource("sandbox.health").Current, Is.EqualTo(54));
                Assert.That(character.State.SkillTree.Points, Is.EqualTo(3));
                Assert.That(character.State.Abilities.Has("sandbox.fireball"), Is.True);

                Assert.That(character.Unequip(EquipmentSlot.MainHandRight), Is.EqualTo(Result.Success));
                Assert.That(character.State.Stats.Get("sandbox.strength"), Is.EqualTo(15));
                Assert.That(character.State.Abilities.Has("sandbox.fireball"), Is.False);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
                File.Delete(file);
            }
        }

        private static int FindItem(Character character, string id)
        {
            for (int i = 0; i < character.State.Inventory.Capacity; i++)
                if (character.State.Inventory[i]?.DefinitionId == id) return i;
            Assert.Fail("Missing test item " + id);
            return -1;
        }
    }
}
