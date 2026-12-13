using System.Collections.Generic;
using NUnit.Framework;
using Supermarket.Config;
using Supermarket.Core;
using Supermarket.Progression.Tasks;
using Supermarket.Store;
using UnityEngine;
using GameWallet = Supermarket.Economy.Economy;

namespace Supermarket.Tests
{
    public class TaskSystemTests
    {
        [Test]
        public void LoadDefinitions_ParsesStarterTasks_AndRejectsDuplicates()
        {
            GameObject go = new GameObject("TaskManager");
            TaskManager manager = go.AddComponent<TaskManager>();

            const string json = "{\n" +
                "  \"tasks\": [\n" +
                "    { \"id\": \"buy_butcher\", \"type\": \"UnlockSection\", \"target\": \"Butcher\", \"title\": \"Open the Butcher\", \"description\": \"d\", \"reward\": 150 },\n" +
                "    { \"id\": \"buy_butcher\", \"type\": \"UnlockSection\", \"target\": \"Butcher\", \"title\": \"Dup\", \"description\": \"d\", \"reward\": 150 },\n" +
                "    { \"id\": \"bad\", \"type\": \"Nope\", \"target\": \"Butcher\", \"title\": \"Bad\", \"description\": \"d\", \"reward\": 1 }\n" +
                "  ]\n" +
                "}";

            manager.LoadDefinitions(json, false);

            Assert.That(manager.Definitions.Count, Is.EqualTo(1));
            Assert.That(manager.Definitions[0].id, Is.EqualTo("buy_butcher"));
            Assert.That(manager.Definitions[0].Condition, Is.EqualTo(TaskCondition.UnlockSection));

            Object.DestroyImmediate(go);
        }

        [Test]
        public void SetProgression_ShowsActiveSetTitle_AndAdvancesWhenComplete()
        {
            GameObject root = new GameObject("TaskRoot");
            SectionManager sections = root.AddComponent<SectionManager>();
            TaskManager tasks = root.AddComponent<TaskManager>();
            tasks.Bind(sections, null, null);

            const string json = "{" +
                "\"sets\":[" +
                "{" +
                    "\"id\":\"set_a\",\"title\":\"Tutorial\",\"tasks\":[" +
                        "{\"id\":\"t1\",\"type\":\"UnlockSection\",\"target\":\"Butcher\",\"title\":\"A\",\"description\":\"d\",\"reward\":0}" +
                    "]" +
                "}," +
                "{" +
                    "\"id\":\"set_b\",\"title\":\"Free Play\",\"tasks\":[" +
                        "{\"id\":\"t2\",\"type\":\"Never\",\"title\":\"Last\",\"description\":\"d\",\"reward\":0}" +
                    "]" +
                "}" +
                "]}";

            tasks.LoadDefinitions(json);
            tasks.EvaluateAll(false);

            Assert.That(tasks.CurrentSetTitle, Is.EqualTo("Tutorial"));
            Assert.That(tasks.Definitions.Count, Is.EqualTo(1));
            Assert.That(tasks.Definitions[0].id, Is.EqualTo("t1"));

            var wallet = root.AddComponent<GameWallet>();
            wallet.Initialize(10000);
            sections.economy = wallet;
            sections.TryUnlock(StoreSectionType.Butcher);
            tasks.EvaluateAll(false);

            Assert.That(tasks.IsComplete("t1"), Is.True);
            Assert.That(tasks.CurrentSetTitle, Is.EqualTo("Free Play"));
            Assert.That(tasks.Definitions.Count, Is.EqualTo(1));
            Assert.That(tasks.Definitions[0].id, Is.EqualTo("t2"));
            Assert.That(tasks.IsComplete("t2"), Is.False);

            Object.DestroyImmediate(root);
        }

        [Test]
        public void UnlockSectionTask_CompletesOnce_GrantsReward_AndPersists()
        {
            GameObject root = new GameObject("TaskRoot");
            SectionManager sections = root.AddComponent<SectionManager>();
            GameWallet economy = root.AddComponent<GameWallet>();
            NotificationCenter notices = root.AddComponent<NotificationCenter>();
            TaskManager tasks = root.AddComponent<TaskManager>();

            economy.Initialize(0);
            sections.economy = economy;
            tasks.Bind(sections, economy, notices);
            tasks.LoadDefinitions("{\"tasks\":[{\"id\":\"buy_butcher\",\"type\":\"UnlockSection\",\"target\":\"Butcher\",\"title\":\"Open the Butcher\",\"description\":\"d\",\"reward\":150}]}");
            tasks.EvaluateAll(false);

            Assert.That(tasks.IsComplete("buy_butcher"), Is.False);

            sections.TryUnlock(StoreSectionType.Butcher);
            tasks.EvaluateAll(false);

            Assert.That(tasks.IsComplete("buy_butcher"), Is.True);
            Assert.That(economy.Balance, Is.EqualTo(150));

            // Re-evaluating should not pay twice.
            tasks.EvaluateAll(false);
            Assert.That(economy.Balance, Is.EqualTo(150));

            List<string> snapshot = tasks.Snapshot();
            TaskManager restored = root.AddComponent<TaskManager>();
            restored.LoadDefinitions("{\"tasks\":[{\"id\":\"buy_butcher\",\"type\":\"UnlockSection\",\"target\":\"Butcher\",\"title\":\"Open the Butcher\",\"description\":\"d\",\"reward\":150}]}");
            restored.Restore(snapshot);
            Assert.That(restored.IsComplete("buy_butcher"), Is.True);

            Object.DestroyImmediate(root);
        }

        [Test]
        public void SaveData_CompletedTasksRoundTrip()
        {
            GameSaveData data = new GameSaveData();
            data.completedTasks.Add("buy_butcher");
            data.completedTasks.Add("buy_bakery");

            string json = JsonUtility.ToJson(data);
            GameSaveData loaded = JsonUtility.FromJson<GameSaveData>(json);

            Assert.That(loaded.completedTasks, Is.Not.Null);
            Assert.That(loaded.completedTasks.Count, Is.EqualTo(2));
            Assert.That(loaded.completedTasks, Does.Contain("buy_butcher"));
            Assert.That(loaded.completedTasks, Does.Contain("buy_bakery"));
        }
    }
}
