using System.Reflection;
using NUnit.Framework;
using Supermarket.Config;
using Supermarket.Employees;
using Supermarket.Products;
using Supermarket.Progression;
using Supermarket.Store;
using Supermarket.Tutorial;
using Supermarket.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Supermarket.Tests
{
    /// <summary>
    /// Guards the authored Canvas prefabs that replaced runtime-generated UI.
    /// Display wiring is verified here; gameplay text logic stays in the controllers.
    /// </summary>
    public class AuthoredUITests
    {
        [Test]
        public void HudPrefab_ExposesRequiredDisplayReferences()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Prefabs/UI/TycoonHUD.prefab");
            Assert.IsNotNull(prefab, "Authored HUD prefab is missing.");

            HUDView view = prefab.GetComponent<HUDView>();
            Assert.IsNotNull(view, "HUDView is missing from the authored HUD prefab.");

            Assert.IsNotNull(view.dayText);
            Assert.IsNotNull(view.storeButton);
            Assert.IsNotNull(view.noticesContainer);
            Assert.IsNotNull(view.modalRoot);
            Assert.IsNotNull(view.modalCloseButton);
            Assert.IsNotNull(view.employeesTab);
            Assert.IsNotNull(view.upgradesTab);
            Assert.IsNotNull(view.ordersTab);
            Assert.IsNotNull(view.modalContent);
            Assert.IsNotNull(view.modalScroll);
            Assert.IsNotNull(view.toastTemplate);
            Assert.IsNotNull(view.toastTemplate.GetComponent<HudToastView>());

            Assert.IsNotNull(view.tasksPanel, "TasksPanel prefab instance is not assigned in the HUD prefab.");
            Assert.IsNotNull(view.tasks, "HudTasksView is not assigned in the HUD prefab.");
            Assert.AreSame(view.tasksPanel, view.tasks.gameObject);
            Assert.IsTrue(PrefabUtility.IsPartOfPrefabInstance(view.tasksPanel),
                "HUD tasks panel should be a TasksPanel prefab instance, not a loose copy.");
            GameObject tasksSource = PrefabUtility.GetCorrespondingObjectFromSource(view.tasksPanel);
            Assert.IsNotNull(tasksSource);
            Assert.AreEqual("Assets/_Prefabs/UI/TasksPanel.prefab", AssetDatabase.GetAssetPath(tasksSource));
            Assert.IsNotNull(view.tasks.headingText);
            Assert.IsNotNull(view.tasks.listContainer);
            Assert.IsNotNull(view.tasks.rowTemplate);

            Canvas canvas = prefab.GetComponent<Canvas>();
            Assert.IsNotNull(canvas);
            Assert.AreEqual(RenderMode.ScreenSpaceOverlay, canvas.renderMode);
            Assert.AreEqual(90, canvas.sortingOrder);
        }

        [Test]
        public void TasksPanelPrefab_ExposesTaskDisplayReferences()
        {
            GameObject prefab = FindTasksPanelPrefab();
            Assert.IsNotNull(prefab, "Tasks panel prefab is missing under Assets/_Prefabs/UI.");

            HudTasksView view = prefab.GetComponent<HudTasksView>();
            Assert.IsNotNull(view);
            Assert.IsNotNull(view.headingText);
            Assert.IsNotNull(view.listContainer);
            Assert.IsNotNull(view.rowTemplate);

            HudTaskRowView row = view.rowTemplate.GetComponent<HudTaskRowView>();
            Assert.IsNotNull(row);
            Assert.IsNotNull(row.titleText);
            Assert.IsNotNull(row.descriptionText);
            Assert.IsNotNull(row.rewardText);
            Assert.IsNotNull(row.statusText);
        }

        static GameObject FindTasksPanelPrefab()
        {
            string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/_Prefabs/UI" });
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab != null && prefab.GetComponent<HudTasksView>() != null)
                    return prefab;
            }
            return AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Prefabs/UI/TasksPanel.prefab");
        }

        [Test]
        public void HudPrefab_ContainsStaticTabBodies()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Prefabs/UI/TycoonHUD.prefab");
            HUDView view = prefab.GetComponent<HUDView>();
            Assert.IsNotNull(view, "HUDView is missing from the authored HUD prefab.");

            Assert.IsNotNull(view.employeesPanel, "Employees body is not authored.");
            Assert.IsNotNull(view.upgradesPanel, "Upgrades body is not authored.");
            Assert.IsNotNull(view.ordersPanel, "Orders body is not authored.");
            Assert.IsTrue(view.employeesPanel.activeSelf, "Employees body should be the default visible tab.");
            Assert.IsFalse(view.upgradesPanel.activeSelf, "Upgrades body should start hidden.");
            Assert.IsFalse(view.ordersPanel.activeSelf, "Orders body should start hidden.");

            Assert.IsNotNull(view.employees);
            Assert.IsNotNull(view.upgrades);
            Assert.IsNotNull(view.orders);

            Assert.AreEqual(6, view.employees.rows.Length);
            Assert.AreEqual(5, view.employees.sectionHeadings.Length);
            Assert.IsNotNull(view.employees.wagesText);
            AssertStaticRows(view.employees.rows);
            foreach (Text heading in view.employees.sectionHeadings) Assert.IsNotNull(heading);

            Assert.AreEqual(5, view.upgrades.sectionRows.Length);
            Assert.AreEqual(5, view.upgrades.storageRows.Length);
            Assert.AreEqual(2, view.upgrades.butcherRows.Length);
            Assert.AreEqual(2, view.upgrades.bakeryRows.Length);
            Assert.AreEqual(2, view.upgrades.deliRows.Length);
            Assert.AreEqual(12, view.upgrades.alcoholFixtureRows.Length);
            Assert.IsNotNull(view.upgrades.alcoholFixtureRows[0].priceText,
                "The single alcohol storage upgrade row needs a cost label.");
            for (int i = 1; i < view.upgrades.alcoholFixtureRows.Length; i++)
                Assert.IsFalse(view.upgrades.alcoholFixtureRows[i].gameObject.activeSelf,
                    "Only the shared alcohol storage row should be visible.");
            Assert.IsNotNull(view.upgrades.storageInfoText);
            Assert.IsNotNull(view.upgrades.licenseStatusText);
            Assert.IsNotNull(view.upgrades.licenseStage1Row);
            Assert.IsNotNull(view.upgrades.licenseStage2Row);
            Assert.IsNotNull(view.upgrades.alcoholSectionPurchaseRow);
            Assert.IsNotNull(view.upgrades.alcoholEmptyText);
            AssertStaticRows(view.upgrades.sectionRows);
            AssertStaticRows(view.upgrades.storageRows);
            AssertStaticRows(view.upgrades.butcherRows);
            AssertStaticRows(view.upgrades.bakeryRows);
            AssertStaticRows(view.upgrades.deliRows);
            AssertStaticRows(view.upgrades.alcoholFixtureRows);
            AssertUpgradeRow(view.upgrades.licenseStage1Row);
            AssertUpgradeRow(view.upgrades.licenseStage2Row);
            AssertUpgradeRow(view.upgrades.alcoholSectionPurchaseRow);

            Transform upgrades = prefab.transform.Find("Modal/Window/Body/Content/Upgrades Panel");
            string[] expectedSections = { "Section Storage", "Section Butcher", "Section Bakery", "Section Deli", "Section Alcohol" };
            string[] expectedTitles = { "Storage", "Butcher", "Bakery", "Deli", "Alcohol" };
            for (int i = 0; i < expectedSections.Length; i++)
            {
                Assert.AreEqual(expectedSections[i], view.upgrades.sectionRows[i].name);
                AssertUpgradeRow(view.upgrades.sectionRows[i]);
                Assert.Less(view.upgrades.sectionRows[i].priceText.rectTransform.anchorMin.x,
                    view.upgrades.sectionRows[i].rightButton.GetComponent<RectTransform>().anchorMin.x,
                    "Price label should sit to the left of the buy button.");
                Assert.AreEqual(expectedTitles[i], view.upgrades.sectionRows[i].label.text.Trim());
                Assert.IsNull(upgrades.Find(expectedTitles[i] + "Heading"),
                    expectedTitles[i] + " should have only its title row, not a second heading.");
            }

            string[] excluded =
            {
                "SectionAccessHeading", "UpgradePathsHeading", "CheckoutHeading",
                "CheckoutLane", "GeneralHeading", "GeneralEmpty"
            };
            foreach (string name in excluded)
            {
                Transform child = upgrades.Find(name);
                Assert.IsNotNull(child, name + " should remain authored but hidden.");
                Assert.IsFalse(child.gameObject.activeSelf, name + " should not appear in the Upgrades tab.");
            }

            Assert.AreEqual(16, view.orders.rows.Length);
            Assert.IsNotNull(view.orders.topTotalText);
            Assert.IsNotNull(view.orders.topSubmitButton);
            Assert.IsNotNull(view.orders.bottomTotalText);
            Assert.IsNotNull(view.orders.bottomSubmitButton);
            Assert.IsNotNull(view.orders.clearCartButton);
            foreach (HudOrderRowView row in view.orders.rows) AssertOrderRow(row);
        }

        [Test]
        public void BuildMenuPrefab_ExposesRequiredDisplayReferences()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Prefabs/UI/BuildMenu.prefab");
            Assert.IsNotNull(prefab, "Authored Build Menu prefab is missing.");

            BuildMenuView view = prefab.GetComponent<BuildMenuView>();
            Assert.IsNotNull(view, "BuildMenuView is missing from the authored Build Menu prefab.");

            Assert.IsNotNull(view.buildBar);
            Assert.IsNotNull(view.hintsText);
            Assert.IsNotNull(view.messageText);
            Assert.IsNotNull(view.messageGroup);
            Assert.IsNotNull(view.hotbarContainer);
            Assert.IsNotNull(view.rotateButton);
            Assert.IsNotNull(view.closeButton);
            Assert.IsNotNull(view.currencyText);
            Assert.IsNotNull(view.rateText);
            Assert.IsNotNull(view.currencyOutline);
            Assert.AreEqual(4, view.currencyOutline.Length);
            foreach (Image outline in view.currencyOutline) Assert.IsNotNull(outline);
            Assert.IsNotNull(view.buildModeButton);
            Assert.IsNotNull(view.buildModeLabel);
            Assert.IsNotNull(view.hotbarItemTemplate);

            Assert.IsNotNull(view.hotbarItemTemplate.GetComponent<BuildMenuItemView>());

            Canvas canvas = prefab.GetComponent<Canvas>();
            Assert.IsNotNull(canvas);
            Assert.AreEqual(RenderMode.ScreenSpaceOverlay, canvas.renderMode);
            Assert.AreEqual(100, canvas.sortingOrder);
        }

        [Test]
        public void DaySummaryPrefab_ExposesReportReferences()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Prefabs/UI/DaySummary.prefab");
            Assert.IsNotNull(prefab, "Authored Day Summary prefab is missing.");

            DaySummaryView view = prefab.GetComponent<DaySummaryView>();
            Assert.IsNotNull(view, "DaySummaryView is missing from the authored Day Summary prefab.");
            Assert.IsNotNull(view.dayTitle);
            Assert.IsNotNull(view.salesText);
            Assert.IsNotNull(view.ordersText);
            Assert.IsNotNull(view.payrollText);
            Assert.IsNotNull(view.profitText);
            Assert.IsNotNull(view.continueButton);

            Canvas canvas = prefab.GetComponent<Canvas>();
            Assert.IsNotNull(canvas);
            Assert.AreEqual(RenderMode.ScreenSpaceOverlay, canvas.renderMode);
            Assert.AreEqual(110, canvas.sortingOrder);
        }

        [Test]
        public void GameOverPrefab_ExposesRestartPromptReferences()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Prefabs/UI/GameOver.prefab");
            Assert.IsNotNull(prefab, "Authored Game Over prefab is missing.");

            GameOverView view = prefab.GetComponent<GameOverView>();
            Assert.IsNotNull(view, "GameOverView is missing from the authored Game Over prefab.");
            Assert.IsNotNull(view.titleText);
            Assert.IsNotNull(view.messageText);
            Assert.IsNotNull(view.balanceText);
            Assert.IsNotNull(view.newGameButton);

            Canvas canvas = prefab.GetComponent<Canvas>();
            Assert.IsNotNull(canvas);
            Assert.AreEqual(RenderMode.ScreenSpaceOverlay, canvas.renderMode);
            Assert.Greater(canvas.sortingOrder, 110, "Game over must draw above the daily report.");
        }

        [Test]
        public void TutorialOverlayPrefab_PlacesCardFromPrefabRect()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Prefabs/UI/TutorialOverlay.prefab");
            Assert.IsNotNull(prefab, "Authored Tutorial Overlay prefab is missing.");

            TutorialOverlayView view = prefab.GetComponent<TutorialOverlayView>();
            Assert.IsNotNull(view, "TutorialOverlayView is missing from the authored overlay prefab.");
            Assert.IsNotNull(view.root, "The overlay view must point at the card.");
            Assert.AreEqual("Window", view.root.name);
            Assert.AreNotSame(prefab.transform, view.root.transform,
                "The canvas root RectTransform is driven by Unity; placement must use the card child.");

            RectTransform card = view.root.transform as RectTransform;
            Assert.IsNotNull(card, "The overlay card needs a RectTransform.");
            TutorialOverlayPlacement placement = view.CapturePlacement();
            Assert.AreEqual(card.anchorMin, placement.anchorMin);
            Assert.AreEqual(card.anchorMax, placement.anchorMax);
            Assert.AreEqual(card.pivot, placement.pivot);
            Assert.AreEqual(card.anchoredPosition, placement.anchoredPosition);
            Assert.AreEqual(card.sizeDelta, placement.sizeDelta);
            Assert.AreEqual(new Vector2(0.5f, 1f), placement.anchorMin, "The card is anchored top-center.");
            Assert.Greater(placement.sizeDelta.y, TutorialUIController.MinimizedHeight,
                "The authored card must be taller than the minimized title row.");

            Assert.IsNotNull(view.highlightRect, "Highlight rect must be authored so target highlighting works.");
            Assert.IsFalse(view.highlightRect.gameObject.activeSelf, "Highlight should start hidden.");

            Assert.IsNotNull(view.minimizeButton, "The card needs the 'V' minimize button.");
            Assert.IsNotNull(view.restoreButton, "The card needs the '/\\' restore button.");
            Assert.AreEqual("V", view.minimizeButton.GetComponentInChildren<Text>().text);
            Assert.AreEqual("/\\", view.restoreButton.GetComponentInChildren<Text>().text);
            Assert.IsTrue(view.minimizeButton.gameObject.activeSelf, "Minimize is shown while the card is expanded.");
            Assert.IsFalse(view.restoreButton.gameObject.activeSelf, "Restore is hidden while the card is expanded.");

            Canvas canvas = prefab.GetComponent<Canvas>();
            Assert.IsNotNull(canvas);
            Assert.AreEqual(RenderMode.ScreenSpaceOverlay, canvas.renderMode);
            Assert.AreEqual(105, canvas.sortingOrder);
        }

        [Test]
        public void TutorialUIController_MinimizesToTitleRowAndRestores()
        {
            GameObject host = new GameObject("Tutorial Overlay Minimize Test", typeof(RectTransform));
            GameObject card = new GameObject("Window", typeof(RectTransform));
            GameObject body = new GameObject("Body", typeof(RectTransform));
            GameObject step = new GameObject("Step", typeof(RectTransform));
            GameObject prompt = new GameObject("Prompt", typeof(RectTransform));
            GameObject continueButton = new GameObject("Continue", typeof(RectTransform));
            GameObject skipButton = new GameObject("Skip Tutorial", typeof(RectTransform));
            GameObject minimizeButton = new GameObject("Minimize", typeof(RectTransform));
            GameObject restoreButton = new GameObject("Restore", typeof(RectTransform));
            try
            {
                card.transform.SetParent(host.transform, false);
                body.transform.SetParent(card.transform, false);
                step.transform.SetParent(card.transform, false);
                prompt.transform.SetParent(card.transform, false);
                continueButton.transform.SetParent(card.transform, false);
                skipButton.transform.SetParent(card.transform, false);
                minimizeButton.transform.SetParent(card.transform, false);
                restoreButton.transform.SetParent(card.transform, false);

                TutorialOverlayView view = host.AddComponent<TutorialOverlayView>();
                view.root = card;
                view.bodyText = body.AddComponent<Text>();
                view.stepText = step.AddComponent<Text>();
                view.promptText = prompt.AddComponent<Text>();
                view.continueButton = continueButton.AddComponent<Button>();
                view.skipButton = skipButton.AddComponent<Button>();
                view.minimizeButton = minimizeButton.AddComponent<Button>();
                view.restoreButton = restoreButton.AddComponent<Button>();

                RectTransform cardRect = (RectTransform)card.transform;
                cardRect.anchorMin = new Vector2(0.5f, 1f);
                cardRect.anchorMax = new Vector2(0.5f, 1f);
                cardRect.pivot = new Vector2(0.5f, 1f);
                cardRect.anchoredPosition = new Vector2(0f, -830f);
                cardRect.sizeDelta = new Vector2(900f, 250f);

                TutorialUIController controller = host.AddComponent<TutorialUIController>();
                controller.view = view;
                controller.SetMinimized(true);

                Assert.AreEqual(TutorialUIController.MinimizedHeight, cardRect.sizeDelta.y, 0.01f);
                Assert.AreEqual(900f, cardRect.sizeDelta.x, 0.01f);
                // Collapsing closes toward the bottom of the expanded card:
                // the bottom edge stays at -830 - 250 = -1080, so with the
                // top pivot (0.5, 1) the collapsed row drops by 250 - 64 = 186.
                Assert.AreEqual(new Vector2(0f, -1016f), cardRect.anchoredPosition);
                float expandedBottom = -830f - 250f;
                float minimizedBottom = cardRect.anchoredPosition.y - cardRect.pivot.y * cardRect.sizeDelta.y;
                Assert.AreEqual(expandedBottom, minimizedBottom, 0.01f,
                    "Minimized row should sit at the bottom edge of the expanded card.");
                Assert.IsFalse(body.activeSelf, "Body is hidden while minimized.");
                Assert.IsFalse(step.activeSelf, "Step count is hidden while minimized.");
                Assert.IsFalse(prompt.activeSelf, "Prompt is hidden while minimized.");
                Assert.IsFalse(continueButton.activeSelf, "Continue is hidden while minimized.");
                Assert.IsFalse(skipButton.activeSelf, "Skip is hidden while minimized.");
                Assert.IsFalse(minimizeButton.activeSelf, "Minimize is hidden while the card is collapsed.");
                Assert.IsTrue(restoreButton.activeSelf, "Restore is shown while the card is collapsed.");

                controller.SetMinimized(false);

                Assert.AreEqual(250f, cardRect.sizeDelta.y, 0.01f);
                Assert.AreEqual(new Vector2(0f, -830f), cardRect.anchoredPosition,
                    "Restoring should return the card to its authored expanded placement.");
                Assert.IsTrue(body.activeSelf);
                Assert.IsTrue(step.activeSelf);
                Assert.IsTrue(minimizeButton.activeSelf);
                Assert.IsFalse(restoreButton.activeSelf);
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void TutorialUIController_HighlightTracksTargetVisibility()
        {
            GameObject host = new GameObject("Tutorial Highlight Test", typeof(RectTransform));
            GameObject card = new GameObject("Window", typeof(RectTransform));
            GameObject highlight = new GameObject("Highlight", typeof(RectTransform));
            GameObject panel = new GameObject("Panel", typeof(RectTransform));
            GameObject target = new GameObject("Target", typeof(RectTransform));
            try
            {
                card.transform.SetParent(host.transform, false);
                highlight.transform.SetParent(host.transform, false);
                panel.transform.SetParent(host.transform, false);
                target.transform.SetParent(panel.transform, false);
                highlight.SetActive(false);
                panel.SetActive(false);
                ((RectTransform)target.transform).sizeDelta = new Vector2(200f, 50f);

                TutorialOverlayView view = host.AddComponent<TutorialOverlayView>();
                view.root = card;
                view.highlightRect = (RectTransform)highlight.transform;

                TutorialTargetRegistry registry = host.AddComponent<TutorialTargetRegistry>();
                registry.RegisterUI("test.target", (RectTransform)target.transform);

                TutorialStep step = new TutorialStep
                {
                    targetKind = TutorialTargetKind.UI,
                    targetKey = "test.target"
                };

                TutorialUIController controller = host.AddComponent<TutorialUIController>();
                controller.view = view;

                // Target inside a closed panel: no stray highlight box.
                controller.SetTarget(registry, step);
                Assert.IsFalse(highlight.activeSelf,
                    "Highlight must stay hidden while the target is inactive in the hierarchy.");

                // Opening the panel reveals the target; the per-frame refresh
                // (LateUpdate, driven by reflection in EditMode) frames it.
                panel.SetActive(true);
                RefreshHighlightViaLateUpdate(controller);
                Assert.IsTrue(highlight.activeSelf, "Highlight should frame a visible target.");
                Assert.AreEqual(new Vector2(216f, 66f), ((RectTransform)highlight.transform).sizeDelta);

                // Closing the panel again hides the highlight.
                panel.SetActive(false);
                RefreshHighlightViaLateUpdate(controller);
                Assert.IsFalse(highlight.activeSelf,
                    "Highlight must hide as soon as the target becomes inactive.");
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }

        static void RefreshHighlightViaLateUpdate(TutorialUIController controller)
        {
            MethodInfo lateUpdate = typeof(TutorialUIController).GetMethod(
                "LateUpdate", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(lateUpdate, "TutorialUIController should refresh its highlight every frame.");
            lateUpdate.Invoke(controller, null);
        }

        [Test]
        public void TutorialOverlayPlacement_RoundTripsRectValues()
        {
            GameObject host = new GameObject("Tutorial Overlay Placement Test", typeof(RectTransform));
            GameObject card = new GameObject("Window", typeof(RectTransform));
            try
            {
                card.transform.SetParent(host.transform, false);
                TutorialOverlayView view = host.AddComponent<TutorialOverlayView>();
                view.root = card;

                TutorialOverlayPlacement placement = new TutorialOverlayPlacement
                {
                    anchorMin = new Vector2(0f, 0f),
                    anchorMax = new Vector2(1f, 1f),
                    pivot = new Vector2(0.25f, 0.75f),
                    anchoredPosition = new Vector2(-40f, 18f),
                    sizeDelta = new Vector2(-120f, -60f)
                };
                view.ApplyPlacement(placement);

                TutorialOverlayPlacement captured = view.CapturePlacement();
                Assert.AreEqual(placement.anchorMin, captured.anchorMin);
                Assert.AreEqual(placement.anchorMax, captured.anchorMax);
                Assert.AreEqual(placement.pivot, captured.pivot);
                Assert.AreEqual(placement.anchoredPosition, captured.anchoredPosition);
                Assert.AreEqual(placement.sizeDelta, captured.sizeDelta);
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void LicenseStatus_MapsStateMachineToThreeLabels()
        {
            Assert.AreEqual("Incomplete", HUDController.LicenseStatus(null));

            GameObject host = new GameObject("License Test Host");
            try
            {
                LiquorLicense license = host.AddComponent<LiquorLicense>();
                Assert.AreEqual("Incomplete", HUDController.LicenseStatus(license));

                license.Restore(LicenseStage.Stage1Pending, 5, false);
                Assert.AreEqual("In Progress", HUDController.LicenseStatus(license));
                license.Restore(LicenseStage.Stage1Approved, 5, false);
                Assert.AreEqual("In Progress", HUDController.LicenseStatus(license));
                license.Restore(LicenseStage.Stage2Pending, 5, false);
                Assert.AreEqual("In Progress", HUDController.LicenseStatus(license));
                license.Restore(LicenseStage.Approved, 0, false);
                Assert.AreEqual("Complete", HUDController.LicenseStatus(license));
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void OrderTotals_UseGreenWhenAffordableAndRedOtherwise()
        {
            Color affordable = HUDController.TotalCostColor(true);
            Color unaffordable = HUDController.TotalCostColor(false);
            Assert.Greater(affordable.g, affordable.r, "Affordable total should be green.");
            Assert.Greater(unaffordable.r, unaffordable.g, "Unaffordable total should be red.");
        }

        [Test]
        public void EmployeeWages_UseConfiguredDailyAmounts()
        {
            EmployeeConfig config = ScriptableObject.CreateInstance<EmployeeConfig>();
            config.checkoutWage = 90;
            config.unloaderWage = 85;
            config.stockerWage = 80;
            try
            {
                Assert.AreEqual(90, HUDController.WageFor(config, EmployeeRole.Checkout));
                Assert.AreEqual(85, HUDController.WageFor(config, EmployeeRole.Unloader));
                Assert.AreEqual(80, HUDController.WageFor(config, EmployeeRole.Stocker));
                Assert.AreEqual(0, HUDController.WageFor(null, EmployeeRole.Checkout));
            }
            finally
            {
                Object.DestroyImmediate(config);
            }
        }

        [Test]
        public void OrderManager_CanGateProductsAndCalculateCartCost()
        {
            ProductCatalog catalog = ScriptableObject.CreateInstance<ProductCatalog>();
            catalog.products.Add(new ProductInfo
            {
                id = "milk", displayName = "Milk", unitCost = 12f, section = StoreSectionType.General, kind = ProductKind.Shelf
            });
            catalog.products.Add(new ProductInfo
            {
                id = "beer", displayName = "Beer", unitCost = 18f,
                section = StoreSectionType.Alcohol, requiresLicense = true, kind = ProductKind.Shelf
            });

            GameObject host = new GameObject("Order Test Host");
            GameObject progressionHost = new GameObject("Progression Test Host");
            try
            {
                OrderManager manager = host.AddComponent<OrderManager>();
                manager.catalog = catalog;
                manager.ReloadOrderProducts();
                Assert.AreEqual(36, manager.OrderCost("milk", 3));
                Assert.AreEqual(0, manager.OrderCost("milk", 0));
                Assert.IsTrue(manager.CanOrderProduct(catalog.products[0]));

                manager.ProductOrderGate = delegate { return false; };
                Assert.IsFalse(manager.CanOrderProduct(catalog.products[0]), "Storage gate should block ordering.");

                manager.ProductOrderGate = delegate { return true; };
                ProgressionManager progression = progressionHost.AddComponent<ProgressionManager>();
                manager.progression = progression;
                Assert.IsFalse(manager.CanOrderProduct(catalog.products[1]), "License gate should block alcohol orders.");
            }
            finally
            {
                Object.DestroyImmediate(host);
                Object.DestroyImmediate(progressionHost);
                Object.DestroyImmediate(catalog);
            }
        }

        [Test]
        public void OrderProductLoader_LoadsSupportedOrderProducts()
        {
            const string json = "{\"products\":[" +
                "{\"id\":\"milk\",\"name\":\"Milk\",\"section\":\"General\",\"orderPrice\":12.0,\"sellPrice\":22.0,\"baseDailyDemand\":16.0}," +
                "{\"id\":\"beer\",\"name\":\"Beer\",\"section\":\"Alcohol\",\"orderPrice\":18.0,\"sellPrice\":38.0,\"baseDailyDemand\":12.0,\"requiresLicense\":true}," +
                "{\"id\":\"raw_meat\",\"name\":\"Raw Meat\",\"section\":\"Butcher\",\"orderPrice\":20.0,\"sellPrice\":0.0,\"baseDailyDemand\":0.0}," +
                "{\"id\":\"flour\",\"name\":\"Flour\",\"section\":\"Bakery\",\"orderPrice\":8.0,\"sellPrice\":0.0,\"baseDailyDemand\":0.0}," +
                "{\"id\":\"bad_section\",\"name\":\"Bad\",\"section\":\"Checkout\",\"orderPrice\":1.0,\"sellPrice\":2.0}," +
                "{\"id\":\"\",\"name\":\"Bad\",\"section\":\"General\",\"orderPrice\":1.0,\"sellPrice\":2.0}" +
                "]}";

            var products = OrderProductLoader.LoadFromJson(json);

            Assert.AreEqual(4, products.Count);
            Assert.AreEqual("milk", products[0].id);
            Assert.AreEqual(StoreSectionType.General, products[0].section);
            Assert.AreEqual(12f, products[0].unitCost, 0.001f);
            Assert.AreEqual(22f, products[0].salePrice, 0.001f);
            Assert.AreEqual("beer", products[1].id);
            Assert.AreEqual(StoreSectionType.Alcohol, products[1].section);
            Assert.IsTrue(products[1].requiresLicense);
            Assert.AreEqual("raw_meat", products[2].id);
            Assert.AreEqual(StoreSectionType.Butcher, products[2].section);
            Assert.AreEqual(0f, products[2].baseDailyDemand, 0.001f);
            Assert.AreEqual("flour", products[3].id);
            Assert.AreEqual(StoreSectionType.Bakery, products[3].section);
        }

        [Test]
        public void OrderManager_LoadsOrderableProductsFromJson()
        {
            ProductCatalog catalog = ScriptableObject.CreateInstance<ProductCatalog>();
            catalog.products.Add(new ProductInfo { id = "raw_meat", displayName = "Raw Meat", section = StoreSectionType.Butcher, kind = ProductKind.Shelf, unitCost = 20f });

            TextAsset json = new TextAsset("{\"products\":[{\"id\":\"milk\",\"name\":\"Milk\",\"section\":\"General\",\"orderPrice\":5.0,\"sellPrice\":9.0,\"baseDailyDemand\":10.0}]}");
            GameObject host = new GameObject("Order Json Host");
            try
            {
                OrderManager manager = host.AddComponent<OrderManager>();
                manager.catalog = catalog;
                manager.orderProductsJson = json;
                manager.ReloadOrderProducts();

                Assert.AreEqual(1, manager.OrderableProducts.Count);
                Assert.AreEqual("milk", manager.OrderableProducts[0].id);
                Assert.AreEqual(15, manager.OrderCost("milk", 3));
                Assert.IsNotNull(catalog.Get("milk"), "Order product should sync into catalog for shared systems.");
                Assert.IsNotNull(catalog.Get("raw_meat"), "Non-order catalog products must remain.");
            }
            finally
            {
                Object.DestroyImmediate(host);
                Object.DestroyImmediate(json);
                Object.DestroyImmediate(catalog);
            }
        }

        [Test]
        public void SectionManager_ExposesExpectedDefaultLocks()
        {
            GameObject host = new GameObject("Section Test Host");
            try
            {
                SectionManager sections = host.AddComponent<SectionManager>();
                sections.ResetToDefaults();
                Assert.IsTrue(sections.IsUnlocked(StoreSectionType.Storage));
                Assert.IsFalse(sections.IsUnlocked(StoreSectionType.Butcher));
                Assert.IsFalse(sections.IsUnlocked(StoreSectionType.Alcohol));
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }

        static void AssertStaticRows(HudRowView[] rows)
        {
            Assert.IsNotNull(rows);
            foreach (HudRowView row in rows) Assert.IsNotNull(row);
        }

        static void AssertUpgradeRow(HudRowView row)
        {
            Assert.IsNotNull(row);
            Assert.IsNotNull(row.label);
            Assert.IsNotNull(row.priceText, "Upgrade rows need a cost label.");
            Assert.IsTrue(row.leftButton != null || row.rightButton != null, "Upgrade rows need an action button.");
        }

        static void AssertOrderRow(HudOrderRowView row)
        {
            Assert.IsNotNull(row);
            Assert.IsNotNull(row.nameText);
            Assert.IsNotNull(row.costText);
            Assert.IsNotNull(row.suggestionText);
            Assert.IsNotNull(row.quantityInput);
            Assert.IsNotNull(row.orderButton);
            Assert.IsNotNull(row.background);
        }
    }
}
