using NUnit.Framework;
using UnityEngine;
using Supermarket.Core;
using Supermarket.Tutorial;

namespace Supermarket.Tests.EditMode
{
    public class TutorialSaveMigrationTests
    {
        [Test]
        public void SaveData_V6DefaultsToEnabledTutorialState()
        {
            GameSaveData data = JsonUtility.FromJson<GameSaveData>("{\"version\":6}");

            Assert.AreEqual(6, data.version);
            Assert.IsNotNull(data.tutorial);
            Assert.IsTrue(data.tutorial.tutorialsEnabled);
            Assert.AreEqual(string.Empty, data.tutorial.activeId);
            Assert.AreEqual(0, data.tutorial.activeStepIndex);
        }

        [Test]
        public void RuntimeState_NormalizeRepairsMissingCollections()
        {
            TutorialRuntimeState state = new TutorialRuntimeState
            {
                completedIds = null,
                skippedIds = null,
                flags = null,
                activeId = null,
                activeStepIndex = -4
            };

            state.Normalize();

            Assert.IsNotNull(state.completedIds);
            Assert.IsNotNull(state.skippedIds);
            Assert.IsNotNull(state.flags);
            Assert.AreEqual(string.Empty, state.activeId);
            Assert.AreEqual(0, state.activeStepIndex);
        }

        [Test]
        public void RuntimeState_JsonRoundTripPreservesProgress()
        {
            TutorialRuntimeState state = new TutorialRuntimeState
            {
                tutorialsEnabled = false,
                activeId = TutorialIds.AlcoholLicense,
                activeStepIndex = 3
            };
            state.MarkCompleted(TutorialIds.Camera);
            state.MarkSkipped(TutorialIds.Employees);
            state.SetBool(TutorialIds.CameraZoomed, true);
            state.SetInt("counter", 7);

            GameSaveData data = new GameSaveData { version = 6, tutorial = state };
            string json = JsonUtility.ToJson(data);
            GameSaveData restored = JsonUtility.FromJson<GameSaveData>(json);
            restored.tutorial.Normalize();

            Assert.IsFalse(restored.tutorial.tutorialsEnabled);
            Assert.IsTrue(restored.tutorial.IsDone(TutorialIds.Camera));
            Assert.IsTrue(restored.tutorial.IsSkipped(TutorialIds.Employees));
            Assert.AreEqual(TutorialIds.AlcoholLicense, restored.tutorial.activeId);
            Assert.AreEqual(3, restored.tutorial.activeStepIndex);
            Assert.IsTrue(restored.tutorial.GetBool(TutorialIds.CameraZoomed));
            Assert.AreEqual(7, restored.tutorial.GetInt("counter"));
        }

        [Test]
        public void RuntimeState_MarkCompletedAndSkippedAreMutuallyExclusive()
        {
            TutorialRuntimeState state = new TutorialRuntimeState();
            state.MarkSkipped(TutorialIds.Storage);
            Assert.IsTrue(state.IsSkipped(TutorialIds.Storage));
            Assert.IsFalse(state.IsCompleted(TutorialIds.Storage));

            state.MarkCompleted(TutorialIds.Storage);
            Assert.IsTrue(state.IsCompleted(TutorialIds.Storage));
            Assert.IsFalse(state.IsSkipped(TutorialIds.Storage));

            state.MarkSkipped(TutorialIds.Storage);
            Assert.IsTrue(state.IsSkipped(TutorialIds.Storage));
            Assert.IsFalse(state.IsCompleted(TutorialIds.Storage));
        }

        [Test]
        public void LegacySaveMarker_IsStoredAsFlag()
        {
            TutorialRuntimeState state = new TutorialRuntimeState();
            state.SetBool("__legacy_v5", true);

            Assert.IsTrue(state.GetBool("__legacy_v5"));

            state.SetBool("__legacy_v5", false);
            Assert.IsFalse(state.GetBool("__legacy_v5"));
        }
    }
}
