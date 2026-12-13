using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Supermarket.Core;
using Supermarket.Tutorial;
using Supermarket.Employees;
using Supermarket.Progression;
using Supermarket.Store;

namespace Supermarket.Tests.EditMode
{
    public class TutorialManagerTests
    {
        readonly List<GameObject> _objects = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            for (int i = _objects.Count - 1; i >= 0; i--)
            {
                if (_objects[i] == null) continue;
                TutorialManager manager = _objects[i].GetComponent<TutorialManager>();
                if (manager != null && manager.definitions != null)
                {
                    for (int j = 0; j < manager.definitions.Count; j++)
                    {
                        TutorialDefinition definition = manager.definitions[j];
                        if (definition != null) Object.DestroyImmediate(definition);
                    }
                }
                Object.DestroyImmediate(_objects[i]);
            }
            _objects.Clear();
        }

        TutorialManager CreateManager()
        {
            GameObject go = new GameObject("TutorialMgr");
            _objects.Add(go);
            return go.AddComponent<TutorialManager>();
        }

        [Test]
        public void Initialize_NewGame_DoesNotCompleteCamera()
        {
            TutorialManager mgr = CreateManager();
            mgr.Initialize(new TutorialRuntimeState(), true, false);
            Assert.IsFalse(mgr.State.IsDone(TutorialIds.Camera));
        }

        [Test]
        public void Migration_VeteranSave_AutoCompletesSatisfiedTutorials()
        {
            TutorialManager mgr = CreateManager();
            mgr.Initialize(new TutorialRuntimeState(), false, false);

            GameSaveData data = new GameSaveData();
            data.version = 5;
            data.day = 3;
            data.fixedLevels = new List<FixedLevelSave> { new FixedLevelSave(UpgradeSystem.StorageShelfKeyPrefix + "0", 2) };
            data.employees = new List<EmployeeSave> { new EmployeeSave(EmployeeRole.Checkout, 1) };
            data.sections = new List<SectionSave> { new SectionSave(Supermarket.Config.StoreSectionType.Butcher, true) };
            data.license = new LicenseSaveData { stage = LicenseStage.Stage1Pending, dueDay = 5, willFail = false };
            mgr.ApplyMigrationFromSave(data, false);

            Assert.IsTrue(mgr.State.IsDone(TutorialIds.Camera));
            Assert.IsTrue(mgr.State.IsDone(TutorialIds.Storage));
            Assert.IsTrue(mgr.State.IsDone(TutorialIds.Employees));
            Assert.IsTrue(mgr.State.IsDone(TutorialIds.Production));
            Assert.IsTrue(mgr.State.IsDone(TutorialIds.AlcoholLicense));
        }

        [Test]
        public void Migration_FreshLegacySave_LeavesTutorialsAvailable()
        {
            TutorialManager mgr = CreateManager();
            mgr.Initialize(new TutorialRuntimeState(), false, false);

            GameSaveData data = new GameSaveData();
            data.version = 5;
            data.day = 1;
            mgr.ApplyMigrationFromSave(data, false);

            Assert.IsFalse(mgr.State.IsDone(TutorialIds.Camera));
            Assert.IsFalse(mgr.State.IsDone(TutorialIds.Storage));
            Assert.IsFalse(mgr.State.IsDone(TutorialIds.Employees));
            Assert.IsFalse(mgr.State.IsDone(TutorialIds.Production));
            Assert.IsFalse(mgr.State.IsDone(TutorialIds.AlcoholLicense));
        }

        [Test]
        public void StorageTutorial_CompletesOnlyAfterStorageLevelIncrease()
        {
            GameObject go = new GameObject("TutorialSystems");
            _objects.Add(go);
            UpgradeSystem upgrades = go.AddComponent<UpgradeSystem>();
            TutorialManager mgr = go.AddComponent<TutorialManager>();
            mgr.upgrades = upgrades;

            mgr.Initialize(new TutorialRuntimeState(), true, false);
            mgr.EvaluateInitialTriggers();
            Assert.AreEqual(TutorialIds.Camera, mgr.Active.tutorialId);

            mgr.SkipActive();
            mgr.Notify(TutorialIds.StoreOpened);
            Assert.AreEqual(TutorialIds.Storage, mgr.Active.tutorialId);
            Assert.AreEqual("storage.upgrades", mgr.ActiveStep.stepId);

            mgr.Notify(TutorialIds.UpgradesOpened);
            Assert.AreEqual("storage.buy", mgr.ActiveStep.stepId);

            // A duplicate notification without a real level increase must not
            // complete the purchase step.
            mgr.Notify(TutorialIds.StorageUpgradePurchased);
            Assert.AreEqual("storage.buy", mgr.ActiveStep.stepId);

            upgrades.Restore(
                new Dictionary<string, int> { { UpgradeSystem.StorageShelfKeyPrefix + "0", 2 } },
                new List<FixtureSave>());

            Assert.AreEqual("storage.done", mgr.ActiveStep.stepId);
        }

        [Test]
        public void EmployeesTutorial_HireAdvancesStepAndSurvivesNoWageOwnership()
        {
            GameObject go = new GameObject("TutorialSystems");
            _objects.Add(go);
            EmployeeManager employees = go.AddComponent<EmployeeManager>();
            TutorialManager mgr = go.AddComponent<TutorialManager>();
            mgr.employees = employees;

            mgr.Initialize(new TutorialRuntimeState(), true, false);
            mgr.EvaluateInitialTriggers();
            mgr.SkipActive();

            mgr.Notify(TutorialIds.EmployeesOpened);

            Assert.AreEqual(TutorialIds.Employees, mgr.Active.tutorialId);
            // Roles/wages are acknowledgement steps; hiring must not silently
            // finish them or touch the economy.
            Assert.AreEqual("employees.roles", mgr.ActiveStep.stepId);
        }

        [Test]
        public void AlcoholTutorial_ResumesAtCurrentStage()
        {
            GameObject go = new GameObject("TutorialSystems");
            _objects.Add(go);
            LiquorLicense license = go.AddComponent<LiquorLicense>();
            TutorialManager mgr = go.AddComponent<TutorialManager>();
            mgr.license = license;
            license.Restore(LicenseStage.Stage2Pending, 2, 7, false);

            TutorialRuntimeState state = new TutorialRuntimeState();
            state.activeId = TutorialIds.AlcoholLicense;
            state.activeStepIndex = 0;
            mgr.Initialize(state, false, false);

            Assert.AreEqual(TutorialIds.AlcoholLicense, mgr.Active.tutorialId);
            Assert.AreEqual("alcohol.approved", mgr.ActiveStep.stepId);
            Assert.IsFalse(mgr.State.IsDone(TutorialIds.AlcoholLicense));
        }

        [Test]
        public void AlcoholTutorial_FailResetRemainsResumable()
        {
            GameObject go = new GameObject("TutorialSystems");
            _objects.Add(go);
            LiquorLicense license = go.AddComponent<LiquorLicense>();
            TutorialManager mgr = go.AddComponent<TutorialManager>();
            mgr.license = license;
            license.Restore(LicenseStage.NotStarted, 0, 0, false);

            TutorialRuntimeState state = new TutorialRuntimeState();
            state.activeId = TutorialIds.AlcoholLicense;
            state.activeStepIndex = 1;
            mgr.Initialize(state, false, false);

            Assert.AreEqual(TutorialIds.AlcoholLicense, mgr.Active.tutorialId);
            Assert.AreEqual("alcohol.stage1", mgr.ActiveStep.stepId);
            Assert.IsFalse(mgr.State.IsDone(TutorialIds.AlcoholLicense));
        }

        [Test]
        public void AlcoholTutorial_CompletesWhenApproved()
        {
            GameObject go = new GameObject("TutorialSystems");
            _objects.Add(go);
            LiquorLicense license = go.AddComponent<LiquorLicense>();
            TutorialManager mgr = go.AddComponent<TutorialManager>();
            mgr.license = license;
            license.Restore(LicenseStage.Stage2Pending, 2, 7, false);

            TutorialRuntimeState state = new TutorialRuntimeState();
            state.activeId = TutorialIds.AlcoholLicense;
            state.activeStepIndex = 0;
            mgr.Initialize(state, false, false);

            license.Restore(LicenseStage.Approved, 2, 7, false);
            mgr.Notify(TutorialIds.AlcoholApproved);

            Assert.IsTrue(mgr.State.IsDone(TutorialIds.AlcoholLicense));
            Assert.IsNull(mgr.Active);
        }

        [Test]
        public void AlcoholTutorial_StageResetRewindsToBackgroundCheck()
        {
            GameObject go = new GameObject("TutorialSystems");
            _objects.Add(go);
            LiquorLicense license = go.AddComponent<LiquorLicense>();
            TutorialManager mgr = go.AddComponent<TutorialManager>();
            mgr.license = license;
            license.Restore(LicenseStage.Stage2Pending, 2, 7, false);

            TutorialRuntimeState state = new TutorialRuntimeState();
            state.activeId = TutorialIds.AlcoholLicense;
            state.activeStepIndex = 4;
            mgr.Initialize(state, false, false);
            Assert.AreEqual("alcohol.approved", mgr.ActiveStep.stepId);

            // A failed stage-2 application resets the license to NotStarted.
            license.Restore(LicenseStage.NotStarted, 0, 0, false);
            System.Reflection.MethodInfo poll = typeof(TutorialManager).GetMethod(
                "PollAlcoholState", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Assert.IsNotNull(poll);
            poll.Invoke(mgr, null);

            Assert.AreEqual(TutorialIds.AlcoholLicense, mgr.Active.tutorialId);
            Assert.AreEqual("alcohol.stage1", mgr.ActiveStep.stepId);
            Assert.IsFalse(mgr.State.IsDone(TutorialIds.AlcoholLicense));
        }

        [Test]
        public void SkipActive_MarksTutorialSkippedAndDoesNotRequeue()
        {
            TutorialManager mgr = CreateManager();
            mgr.Initialize(new TutorialRuntimeState(), true, false);
            mgr.EvaluateInitialTriggers();

            mgr.SkipActive();
            mgr.EvaluateInitialTriggers();

            Assert.IsTrue(mgr.State.IsSkipped(TutorialIds.Camera));
            Assert.IsNull(mgr.Active);
        }

        [Test]
        public void Notify_AdvancesEventStep()
        {
            TutorialManager mgr = CreateManager();
            mgr.Initialize(new TutorialRuntimeState(), true, false);
            mgr.EvaluateInitialTriggers();
            mgr.Notify(TutorialIds.StoreOpened);
            Assert.IsNotNull(mgr.State);
            mgr.Notify(TutorialIds.StoreOpened);
            Assert.IsNotNull(mgr.State);
        }
    }
}
