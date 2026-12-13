using Supermarket.UI;
using Supermarket.Tutorial;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Supermarket.EditorTools
{
    /// <summary>
    /// Creates missing uGUI Canvas prefabs and validates the authored HUD prefab.
    /// The HUD prefab is the editable source of truth: its tab bodies are normal
    /// Canvas GameObjects that designers can move, restyle, add to, and wire in
    /// the Unity Inspector. This utility never rebuilds or overwrites it.
    /// </summary>
    public static class AuthoredUICreator
    {
        public const string HudPrefabPath = "Assets/_Prefabs/UI/TycoonHUD.prefab";
        public const string BuildMenuPrefabPath = "Assets/_Prefabs/UI/BuildMenu.prefab";
        public const string DaySummaryPrefabPath = "Assets/_Prefabs/UI/DaySummary.prefab";
        public const string GameOverPrefabPath = "Assets/_Prefabs/UI/GameOver.prefab";
        public const string TasksPanelPrefabPath = "Assets/_Prefabs/UI/TasksPanel.prefab";
        public const string TutorialOverlayPrefabPath = "Assets/_Prefabs/UI/TutorialOverlay.prefab";

        static readonly Color CurrencyOutline = new Color(0.29f, 0.86f, 0.44f, 1f);
        static readonly Color BillPaper = new Color(0.84f, 0.94f, 0.79f, 1f);
        static readonly Color BillInset = new Color(0.22f, 0.56f, 0.33f, 0.55f);
        static readonly Color BillMark = new Color(1f, 1f, 1f, 0.95f);

        static readonly Color NormalColor = new Color(0.16f, 0.18f, 0.22f, 1f);
        static readonly Color SelectedColor = new Color(0.18f, 0.52f, 0.9f, 1f);
        static readonly Color HoverColor = new Color(0.24f, 0.27f, 0.33f, 1f);

        static readonly Color BuildNormal = new Color(0.96f, 0.62f, 0.13f, 1f);
        static readonly Color BuildHover = new Color(1f, 0.73f, 0.26f, 1f);
        static readonly Color BuildPressed = new Color(0.84f, 0.51f, 0.09f, 1f);
        static readonly Color BuildLabel = new Color(0.15f, 0.09f, 0.02f, 1f);

        static readonly Color Dark = new Color(0.06f, 0.09f, 0.13f, 0.97f);
        static readonly Color Accent = new Color(0.32f, 0.68f, 0.42f, 1f);
        static readonly Color Warn = new Color(0.92f, 0.49f, 0.28f, 1f);
        static readonly Color Highlight = new Color(0.32f, 0.68f, 0.42f, 0.22f);

        [MenuItem("Tools/Supermarket/UI/Create Authored Canvas Prefabs")]
        public static void CreatePrefabsMenu()
        {
            CreatePrefabs(false);
        }

        /// <summary>Creates missing prefabs and validates the authored HUD prefab.</summary>
        public static void CreatePrefabs(bool overwrite = false)
        {
            // Pick up external prefab edits before validating/embedding so a
            // stale imported HUD asset cannot trigger a spurious warning.
            AssetDatabase.Refresh();
            EnsureFolder("Assets/_Prefabs");
            EnsureFolder("Assets/_Prefabs/UI");
            ValidateTasksPanelPrefab();
            EnsureHudTasksPanel();
            ValidateHudPrefab();
            CreateBuildMenuPrefab(overwrite);
            EnsureBuildMenuOutlineReferences();
            CreateDaySummaryPrefab(overwrite);
            CreateGameOverPrefab(overwrite);
            EnsureTutorialOverlayPrefab();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        /// <summary>Finds the editable task panel prefab, preferring Assets/_Prefabs/UI.</summary>
        public static GameObject FindTasksPanelPrefab()
        {
            string[] guids = AssetDatabase.FindAssets("t:Prefab TasksPanel", new[] { "Assets/_Prefabs/UI" });
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab != null && prefab.GetComponent<HudTasksView>() != null)
                    return prefab;
            }

            guids = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/_Prefabs/UI" });
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab != null && prefab.GetComponent<HudTasksView>() != null)
                    return prefab;
            }

            GameObject fallback = AssetDatabase.LoadAssetAtPath<GameObject>(TasksPanelPrefabPath);
            if (fallback != null && fallback.GetComponent<HudTasksView>() != null) return fallback;
            return null;
        }

        static void ValidateTasksPanelPrefab()
        {
            GameObject prefab = FindTasksPanelPrefab();
            if (prefab == null)
            {
                CreateTasksPanelPrefab();
                prefab = AssetDatabase.LoadAssetAtPath<GameObject>(TasksPanelPrefabPath);
            }
            if (prefab == null)
            {
                Debug.LogWarning("TasksPanel prefab is missing under Assets/_Prefabs/UI.");
                return;
            }

            HudTasksView view = prefab.GetComponent<HudTasksView>();
            if (view == null || view.headingText == null || view.listContainer == null || view.rowTemplate == null)
                Debug.LogWarning("TasksPanel prefab is missing required HudTasksView references.", prefab);
        }

        static void CreateTasksPanelPrefab()
        {
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            GameObject root = CreatePanel("TasksPanel", null, new Color(0.06f, 0.09f, 0.13f, 0.9f),
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(20f, -20f), new Vector2(420f, 360f), false);

            HudTasksView view = root.AddComponent<HudTasksView>();
            view.headingText = CreateText("Heading", root.transform, "Tasks (0/0)", 30, TextAnchor.MiddleLeft,
                new Color(0.91f, 0.94f, 0.97f, 1f), FontStyle.Bold,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(12f, -48f), new Vector2(-12f, -12f));

            GameObject list = Node("List", root.transform);
            RectTransform listRect = list.GetComponent<RectTransform>();
            listRect.anchorMin = Vector2.zero;
            listRect.anchorMax = Vector2.one;
            listRect.offsetMin = new Vector2(12f, 12f);
            listRect.offsetMax = new Vector2(-12f, -56f);
            VerticalLayoutGroup layout = list.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 8f;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            view.listContainer = listRect;

            GameObject row = CreatePanel("TaskRowTemplate", list.transform, new Color(0.12f, 0.14f, 0.18f, 0.95f),
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                Vector2.zero, new Vector2(0f, 84f), false);
            LayoutElement le = row.AddComponent<LayoutElement>();
            le.preferredHeight = 84f;
            HudTaskRowView rowView = row.AddComponent<HudTaskRowView>();
            rowView.background = row.GetComponent<Image>();
            rowView.titleText = CreateText("Title", row.transform, "Task title", 22, TextAnchor.MiddleLeft,
                new Color(0.91f, 0.94f, 0.97f, 1f), FontStyle.Bold,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -36f), new Vector2(-90f, -8f));
            rowView.descriptionText = CreateText("Description", row.transform, "Task description", 18, TextAnchor.UpperLeft,
                new Color(0.78f, 0.82f, 0.86f, 1f), FontStyle.Normal,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(10f, 8f), new Vector2(-90f, -36f));
            rowView.rewardText = CreateText("Reward", row.transform, "+$0", 20, TextAnchor.MiddleRight,
                new Color(0.95f, 0.76f, 0.25f, 1f), FontStyle.Bold,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-88f, -34f), new Vector2(-10f, -8f));
            rowView.statusText = CreateText("Status", row.transform, "Active", 18, TextAnchor.MiddleRight,
                new Color(0.92f, 0.49f, 0.28f, 1f), FontStyle.Bold,
                new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-88f, 8f), new Vector2(-10f, 34f));
            row.SetActive(false);
            view.rowTemplate = row;

            ApplyFont(root, font);
            PrefabUtility.SaveAsPrefabAsset(root, TasksPanelPrefabPath);
            Object.DestroyImmediate(root);
            Debug.Log("Created TasksPanel prefab at " + TasksPanelPrefabPath);
        }

        /// <summary>
        /// Creates the tutorial overlay prefab when it is missing. The prefab is
        /// the editable source of truth for the overlay's card placement, so an
        /// existing asset is always reused and never rebuilt.
        /// </summary>
        public static TutorialOverlayView EnsureTutorialOverlayPrefab()
        {
            GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(TutorialOverlayPrefabPath);
            if (existing != null) return existing.GetComponent<TutorialOverlayView>();

            TutorialOverlayPlacement placement = new TutorialOverlayPlacement();
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            GameObject root = new GameObject("Tutorial Overlay", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(TutorialOverlayView));
            ConfigureCanvas(root, 105);

            GameObject highlight = CreatePanel("Highlight", root.transform, Highlight,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, Vector2.zero, false);
            highlight.SetActive(false);

            GameObject window = CreatePanel("Window", root.transform, Dark,
                placement.anchorMin, placement.anchorMax, placement.pivot,
                placement.anchoredPosition, placement.sizeDelta);

            CreatePanel("Top Rule", window.transform, Accent, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(0.5f, 1f), Vector2.zero, new Vector2(-48f, 4f), false);

            TutorialOverlayView view = root.GetComponent<TutorialOverlayView>();
            view.root = window;
            view.highlightRect = highlight.GetComponent<RectTransform>();

            view.titleText = CreateText("Title", window.transform, "Tutorial", 30,
                TextAnchor.MiddleLeft, Color.white, FontStyle.Bold,
                new Vector2(0f, 1f), new Vector2(0.72f, 1f), new Vector2(24f, -62f), new Vector2(0f, -18f));

            view.stepText = CreateText("Step", window.transform, "Step 1 / 1", 20,
                TextAnchor.MiddleRight, new Color(0.91f, 0.94f, 0.97f, 1f), FontStyle.Bold,
                new Vector2(0.72f, 1f), new Vector2(1f, 1f), new Vector2(0f, -60f), new Vector2(-48f, -20f));

            view.bodyText = CreateText("Body", window.transform, "Tutorial body", 22,
                TextAnchor.UpperLeft, new Color(0.91f, 0.94f, 0.97f, 1f), FontStyle.Normal,
                Vector2.zero, Vector2.one, new Vector2(24f, 78f), new Vector2(-24f, -72f));
            view.bodyText.verticalOverflow = VerticalWrapMode.Overflow;

            view.promptText = CreateText("Prompt", window.transform, "", 19,
                TextAnchor.MiddleLeft, new Color(0.78f, 0.82f, 0.86f, 1f), FontStyle.Italic,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(24f, 72f), new Vector2(-24f, 112f));

            GameObject continueButton = CreateButton("Continue", window.transform,
                new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-24f, 22f), new Vector2(170f, 46f),
                Accent, BuildButtonColors(), "Continue", 22, Color.white);
            view.continueButton = continueButton.GetComponent<Button>();

            GameObject skipButton = CreateButton("Skip Tutorial", window.transform,
                new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-206f, 22f), new Vector2(168f, 46f),
                NormalColor, BuildButtonColors(), "Skip Tutorial", 20, new Color(0.91f, 0.94f, 0.97f, 1f));
            view.skipButton = skipButton.GetComponent<Button>();

            GameObject minimizeButton = CreateButton("Minimize", window.transform,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-8f, -8f), new Vector2(30f, 30f),
                NormalColor, BuildButtonColors(), "V", 20, new Color(0.91f, 0.94f, 0.97f, 1f));
            view.minimizeButton = minimizeButton.GetComponent<Button>();

            GameObject restoreButton = CreateButton("Restore", window.transform,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-8f, -8f), new Vector2(30f, 30f),
                NormalColor, BuildButtonColors(), "/\\", 20, new Color(0.91f, 0.94f, 0.97f, 1f));
            view.restoreButton = restoreButton.GetComponent<Button>();
            restoreButton.SetActive(false);

            ApplyFont(root, font);
            PrefabUtility.SaveAsPrefabAsset(root, TutorialOverlayPrefabPath);
            Object.DestroyImmediate(root);

            GameObject saved = AssetDatabase.LoadAssetAtPath<GameObject>(TutorialOverlayPrefabPath);
            return saved == null ? null : saved.GetComponent<TutorialOverlayView>();
        }

        static void ValidateHudPrefab()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(HudPrefabPath);
            if (prefab == null)
            {
                Debug.LogError("TycoonHUD.prefab is missing. Author the Canvas and tab bodies in the Unity Editor.", prefab);
                return;
            }

            HUDView view = prefab.GetComponent<HUDView>();
            if (view == null)
            {
                Debug.LogError("TycoonHUD.prefab is missing its HUDView component.", prefab);
                return;
            }

            if (view.employeesPanel == null || view.upgradesPanel == null || view.ordersPanel == null)
            {
                Debug.LogError("TycoonHUD.prefab is missing one or more static tab body GameObjects.", prefab);
                return;
            }

            if (view.tasksPanel == null || view.tasks == null)
            {
                Debug.LogWarning("TycoonHUD.prefab is missing task panel references. Assign the TasksPanel prefab instance in the HUD prefab.", prefab);
            }
            else if (view.tasks.listContainer == null || view.tasks.rowTemplate == null)
            {
                Debug.LogWarning("Tasks panel is missing list container/template references.", prefab);
            }

            Debug.Log("TycoonHUD.prefab retained. Edit its Canvas hierarchy directly; tab body visibility is driven by HUDController.", prefab);
        }

        /// <summary>
        /// Embeds/wires the editable TasksPanel prefab instance inside the authored
        /// HUD prefab and assigns <see cref="HUDView.tasksPanel"/>/<see cref="HUDView.tasks"/>.
        /// Idempotent: an already-wired prefab instance is left untouched (no re-save).
        /// </summary>
        public static bool EnsureHudTasksPanel()
        {
            GameObject tasksPanelPrefab = FindTasksPanelPrefab();
            if (tasksPanelPrefab == null)
            {
                Debug.LogError("TasksPanel prefab not found under Assets/_Prefabs/UI. Create or assign the TasksPanel prefab before setup.");
                return false;
            }

            GameObject root = PrefabUtility.LoadPrefabContents(HudPrefabPath);
            if (root == null)
            {
                Debug.LogError("TycoonHUD.prefab is missing. Author the Canvas and tab bodies in the Unity Editor.");
                return false;
            }

            try
            {
                HUDView view = root.GetComponent<HUDView>();
                if (view == null)
                {
                    Debug.LogError("TycoonHUD.prefab is missing its HUDView component.", root);
                    return false;
                }

                bool dirty = false;
                HudTasksView tasks = view.tasks;
                if (tasks == null) tasks = root.GetComponentInChildren<HudTasksView>(true);

                GameObject panel = tasks == null ? null : tasks.gameObject;
                bool staleInstance = false;
                if (panel != null)
                {
                    if (!PrefabUtility.IsPartOfPrefabInstance(panel))
                    {
                        staleInstance = true;
                    }
                    else
                    {
                        Object source = PrefabUtility.GetCorrespondingObjectFromSource(panel);
                        string sourcePath = source == null ? string.Empty : AssetDatabase.GetAssetPath(source);
                        staleInstance = sourcePath != AssetDatabase.GetAssetPath(tasksPanelPrefab);
                    }
                }

                if (staleInstance)
                {
                    // Replace a stale non-prefab (or wrong-source) instance with the
                    // editable TasksPanel prefab instance, preserving its placement.
                    int siblingIndex = panel.transform.GetSiblingIndex();
                    RectTransform oldRect = panel.GetComponent<RectTransform>();
                    GameObject replacement = (GameObject)PrefabUtility.InstantiatePrefab(tasksPanelPrefab, root.transform);
                    replacement.name = tasksPanelPrefab.name;
                    RectTransform newRect = replacement.GetComponent<RectTransform>();
                    if (oldRect != null && newRect != null)
                    {
                        newRect.anchorMin = oldRect.anchorMin;
                        newRect.anchorMax = oldRect.anchorMax;
                        newRect.pivot = oldRect.pivot;
                        newRect.anchoredPosition = oldRect.anchoredPosition;
                        newRect.sizeDelta = oldRect.sizeDelta;
                        newRect.localScale = oldRect.localScale;
                    }
                    replacement.transform.SetSiblingIndex(siblingIndex);
                    Object.DestroyImmediate(panel);
                    panel = replacement;
                    tasks = panel.GetComponent<HudTasksView>();
                    dirty = true;
                }
                else if (tasks == null)
                {
                    panel = (GameObject)PrefabUtility.InstantiatePrefab(tasksPanelPrefab, root.transform);
                    panel.name = tasksPanelPrefab.name;
                    if (view.noticesContainer != null)
                        panel.transform.SetSiblingIndex(view.noticesContainer.GetSiblingIndex());
                    tasks = panel.GetComponent<HudTasksView>();
                    dirty = true;
                }

                if (tasks == null)
                {
                    Debug.LogError("TasksPanel prefab is missing HudTasksView.", tasksPanelPrefab);
                    return false;
                }

                RectTransform rect = tasks.GetComponent<RectTransform>();
                if (rect != null && rect.anchorMin == Vector2.zero && rect.anchorMax == Vector2.one && rect.sizeDelta == Vector2.zero)
                {
                    rect.anchorMin = new Vector2(0f, 1f);
                    rect.anchorMax = new Vector2(0f, 1f);
                    rect.pivot = new Vector2(0f, 1f);
                    rect.anchoredPosition = new Vector2(20f, -20f);
                    rect.sizeDelta = new Vector2(360f, 280f);
                    dirty = true;
                }

                if (view.tasksPanel != tasks.gameObject || view.tasks != tasks)
                {
                    view.tasksPanel = tasks.gameObject;
                    view.tasks = tasks;
                    dirty = true;
                }

                if (dirty)
                {
                    EditorUtility.SetDirty(view);
                    EditorUtility.SetDirty(tasks);
                    PrefabUtility.SaveAsPrefabAsset(root, HudPrefabPath);
                    Debug.Log("Ensured TasksPanel prefab instance is wired in HUD prefab: " + HudPrefabPath);
                }

                return true;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        static void EnsureBuildMenuOutlineReferences()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(BuildMenuPrefabPath);
            if (root == null) return;

            BuildMenuView view = root.GetComponent<BuildMenuView>();
            Transform currency = root.transform.Find("Currency Counter");
            if (view != null && currency != null)
            {
                view.currencyOutline = new[]
                {
                    currency.Find("Outline Top") == null ? null : currency.Find("Outline Top").GetComponent<Image>(),
                    currency.Find("Outline Bottom") == null ? null : currency.Find("Outline Bottom").GetComponent<Image>(),
                    currency.Find("Outline Left") == null ? null : currency.Find("Outline Left").GetComponent<Image>(),
                    currency.Find("Outline Right") == null ? null : currency.Find("Outline Right").GetComponent<Image>()
                };
            }

            PrefabUtility.SaveAsPrefabAsset(root, BuildMenuPrefabPath);
            PrefabUtility.UnloadPrefabContents(root);
        }

        static void CreateDaySummaryPrefab(bool overwrite)
        {
            if (!overwrite && AssetDatabase.LoadAssetAtPath<GameObject>(DaySummaryPrefabPath) != null) return;

            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            GameObject root = new GameObject("Day Summary", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(DaySummaryView));
            ConfigureCanvas(root, 110);

            CreatePanel("Blocker", root.transform, new Color(0f, 0f, 0f, 0.78f),
                Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);

            GameObject window = CreatePanel("Window", root.transform, Dark,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(900f, 560f));

            DaySummaryView view = root.GetComponent<DaySummaryView>();
            view.dayTitle = CreateText("Day Title", window.transform, "Day 1 Complete", 38,
                TextAnchor.MiddleCenter, Color.white, FontStyle.Bold,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(20f, -78f), new Vector2(-20f, -20f));

            CreatePanel("Table Top", window.transform, Accent, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(0.5f, 1f), new Vector2(0f, -96f), new Vector2(-48f, 2f), false);

            view.salesText = CreateSummaryRow(window.transform, "Sales", -112f);
            view.ordersText = CreateSummaryRow(window.transform, "Orders", -188f);
            view.payrollText = CreateSummaryRow(window.transform, "Payroll", -264f);
            CreateSummaryRow(window.transform, "", -340f);
            view.profitText = CreateSummaryRow(window.transform, "Profit", -416f);

            CreatePanel("Table Bottom", window.transform, Accent, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(0.5f, 1f), new Vector2(0f, -492f), new Vector2(-48f, 2f), false);

            GameObject continueButton = CreateButton("Continue", window.transform, new Vector2(0.5f, 0f),
                new Vector2(0.5f, 0f), new Vector2(0f, 30f), new Vector2(230f, 66f),
                Accent, BuildButtonColors(), "Continue", 30, Color.white);
            view.continueButton = continueButton.GetComponent<Button>();

            ApplyFont(root, font);
            PrefabUtility.SaveAsPrefabAsset(root, DaySummaryPrefabPath);
            Object.DestroyImmediate(root);
            Debug.Log("Created Day Summary Canvas prefab at " + DaySummaryPrefabPath);
        }

        static Text CreateSummaryRow(Transform parent, string label, float topOffset)
        {
            GameObject row = CreatePanel("Row " + label, parent, new Color(0.10f, 0.12f, 0.16f, 0.96f),
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, topOffset), new Vector2(-48f, 64f), false);
            if (!string.IsNullOrEmpty(label))
            {
                CreateText("Label", row.transform, label, 26, TextAnchor.MiddleLeft, Color.white,
                    FontStyle.Normal, new Vector2(0f, 0f), new Vector2(0.45f, 1f),
                    new Vector2(18f, 0f), new Vector2(-8f, 0f));
            }
            return CreateText("Value", row.transform, "$0", 28, TextAnchor.MiddleRight, Color.white,
                FontStyle.Bold, new Vector2(0.45f, 0f), new Vector2(1f, 1f),
                new Vector2(8f, 0f), new Vector2(-18f, 0f));
        }

        static void CreateGameOverPrefab(bool overwrite)
        {
            if (!overwrite && AssetDatabase.LoadAssetAtPath<GameObject>(GameOverPrefabPath) != null) return;

            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            GameObject root = new GameObject("Game Over", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(GameOverView));
            ConfigureCanvas(root, 120);

            CreatePanel("Blocker", root.transform, new Color(0f, 0f, 0f, 0.82f),
                Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);

            GameObject window = CreatePanel("Window", root.transform, Dark,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(820f, 440f));

            CreatePanel("Top Rule", window.transform, Warn, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(0.5f, 1f), new Vector2(0f, -24f), new Vector2(-48f, 4f), false);

            GameOverView view = root.GetComponent<GameOverView>();
            view.titleText = CreateText("Title", window.transform, "Game Over", 46,
                TextAnchor.MiddleCenter, Warn, FontStyle.Bold,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(20f, -116f), new Vector2(-20f, -40f));

            view.messageText = CreateText("Message", window.transform,
                "Your store has gone into debt. Start a new game to try again.", 26,
                TextAnchor.MiddleCenter, Color.white, FontStyle.Normal,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(48f, -230f), new Vector2(-48f, -130f));

            view.balanceText = CreateText("Balance", window.transform, "Final balance: -$0", 30,
                TextAnchor.MiddleCenter, new Color(0.91f, 0.94f, 0.97f, 1f), FontStyle.Bold,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(48f, -300f), new Vector2(-48f, -244f));

            GameObject newGameButton = CreateButton("New Game", window.transform, new Vector2(0.5f, 0f),
                new Vector2(0.5f, 0f), new Vector2(0f, 36f), new Vector2(300f, 68f),
                Accent, BuildButtonColors(), "Start New Game", 28, Color.white);
            view.newGameButton = newGameButton.GetComponent<Button>();

            ApplyFont(root, font);
            PrefabUtility.SaveAsPrefabAsset(root, GameOverPrefabPath);
            Object.DestroyImmediate(root);
            Debug.Log("Created Game Over Canvas prefab at " + GameOverPrefabPath);
        }

        static void CreateBuildMenuPrefab(bool overwrite)
        {
            if (!overwrite && AssetDatabase.LoadAssetAtPath<GameObject>(BuildMenuPrefabPath) != null) return;

            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            GameObject root = new GameObject("Build Menu", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(BuildMenuView));

            ConfigureCanvas(root, 100);
            BuildMenuView view = root.GetComponent<BuildMenuView>();

            GameObject bar = CreatePanel("Build Bar", root.transform, new Color(0.055f, 0.065f, 0.085f, 0.94f),
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 16f), new Vector2(-32f, 370f));
            VerticalLayoutGroup vertical = bar.AddComponent<VerticalLayoutGroup>();
            vertical.padding = new RectOffset(14, 14, 10, 10);
            vertical.spacing = 6f;
            vertical.childAlignment = TextAnchor.MiddleCenter;
            vertical.childControlWidth = true;
            vertical.childControlHeight = true;
            vertical.childForceExpandWidth = true;
            vertical.childForceExpandHeight = false;
            view.buildBar = bar;

            GameObject hintsRow = CreateLayoutRow("HintsRow", bar.transform, 38f, 10f);
            Text hintsText = CreateText("Hints", hintsRow.transform,
                "B close  ·  LMB place  ·  RMB remove  ·  R rotate  ·  Esc cancel", 32, TextAnchor.MiddleLeft,
                Color.white, FontStyle.Normal, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            LayoutElement hintsLayout = hintsText.gameObject.AddComponent<LayoutElement>();
            hintsLayout.flexibleWidth = 1f;
            hintsLayout.preferredHeight = 38f;
            view.hintsText = hintsText;

            GameObject messageRow = CreateLayoutRow("MessageRow", bar.transform, 38f, 0f);
            Text messageText = CreateText("Message", messageRow.transform, "", 33, TextAnchor.MiddleCenter,
                Color.white, FontStyle.Normal, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            LayoutElement messageLayout = messageText.gameObject.AddComponent<LayoutElement>();
            messageLayout.flexibleWidth = 1f;
            messageLayout.preferredHeight = 38f;
            CanvasGroup messageGroup = messageText.gameObject.AddComponent<CanvasGroup>();
            messageGroup.alpha = 0f;
            view.messageText = messageText;
            view.messageGroup = messageGroup;

            GameObject itemsRow = CreateLayoutRow("Items", bar.transform, 160f, 8f);
            view.hotbarContainer = itemsRow.GetComponent<RectTransform>();

            GameObject actionsRow = CreateLayoutRow("Actions", bar.transform, 50f, 8f);
            GameObject rotateButton = CreateButton("Rotate", actionsRow.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(170f, 50f), Color.white, BuildButtonColors(), "Rotate (R)", 32, Color.white);
            AddLayoutSize(rotateButton, 170f, 50f);
            GameObject closeButton = CreateButton("Close", actionsRow.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(170f, 50f), Color.white, BuildButtonColors(), "Close (B)", 32, Color.white);
            AddLayoutSize(closeButton, 170f, 50f);
            view.rotateButton = rotateButton.GetComponent<Button>();
            view.closeButton = closeButton.GetComponent<Button>();

            GameObject currency = Node("Currency Counter", root.transform);
            SetRect(currency, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-24f, -24f), new Vector2(312f, 140f));
            AddBorder(currency.transform, CurrencyOutline);

            GameObject bill = CreatePanel("Dollar Bill", currency.transform, BillPaper,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(6f, -8f), new Vector2(54f, 42f), false);
            GameObject inset = CreatePanel("Bill Inset", bill.transform, BillInset,
                Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, false);
            RectTransform insetRect = inset.GetComponent<RectTransform>();
            insetRect.offsetMin = new Vector2(3f, 3f);
            insetRect.offsetMax = new Vector2(-3f, -3f);
            CreateText("Bill Mark", bill.transform, "$", 34, TextAnchor.MiddleCenter, BillMark,
                FontStyle.Bold, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

            Text amount = CreateText("Amount", currency.transform, "$0", 39, TextAnchor.MiddleCenter, Color.white,
                FontStyle.Bold, Vector2.zero, Vector2.one, new Vector2(66f, 80f), new Vector2(-4f, -6f));
            Shadow amountShadow = amount.gameObject.AddComponent<Shadow>();
            amountShadow.effectColor = new Color(0f, 0f, 0f, 0.65f);
            amountShadow.effectDistance = new Vector2(1f, -1f);
            view.currencyText = amount;

            view.rateText = CreateText("Net Rate", currency.transform, "", 30, TextAnchor.MiddleCenter, CurrencyOutline,
                FontStyle.Bold, Vector2.zero, Vector2.one, new Vector2(8f, 6f), new Vector2(-8f, -68f));

            GameObject buildButton = CreateButton("Build Mode Button", root.transform, new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-24f, 24f), new Vector2(200f, 78f), Color.white, BuildModeColors(), "Build", 37, BuildLabel,
                new Vector2(8f, 6f), new Vector2(-8f, -6f));
            view.buildModeButton = buildButton.GetComponent<Button>();
            view.buildModeLabel = buildButton.transform.Find("Label").GetComponent<Text>();

            GameObject templates = Node("Templates", root.transform);
            templates.SetActive(false);
            GameObject itemTemplate = CreatePanel("HotbarItem", templates.transform, Color.white,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(170f, 160f));
            Button itemButton = itemTemplate.AddComponent<Button>();
            itemButton.targetGraphic = itemTemplate.GetComponent<Image>();
            itemButton.transition = Selectable.Transition.ColorTint;
            itemButton.colors = BuildButtonColors();
            AddLayoutSize(itemTemplate, 170f, 160f);
            BuildMenuItemView itemView = itemTemplate.AddComponent<BuildMenuItemView>();
            itemView.button = itemButton;
            itemView.background = itemTemplate.GetComponent<Image>();
            itemView.label = CreateText("Label", itemTemplate.transform, "1. Item\n$0", 33, TextAnchor.MiddleCenter,
                Color.white, FontStyle.Normal, Vector2.zero, Vector2.one, new Vector2(6f, 4f), new Vector2(-6f, -4f));
            view.hotbarItemTemplate = itemTemplate;

            bar.SetActive(false);
            ApplyFont(root, font);

            PrefabUtility.SaveAsPrefabAsset(root, BuildMenuPrefabPath);
            UnityEngine.Object.DestroyImmediate(root);
            Debug.Log("Created missing Build Menu Canvas prefab at " + BuildMenuPrefabPath);
        }

        static void ConfigureCanvas(GameObject root, int sortingOrder)
        {
            RectTransform rect = root.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            Canvas canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;

            CanvasScaler scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
        }

        static GameObject Node(string name, Transform parent)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go;
        }

        static void SetRect(GameObject go, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot,
            Vector2 anchoredPosition, Vector2 sizeDelta)
        {
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = pivot;
            rect.anchoredPosition = anchoredPosition;
            rect.sizeDelta = sizeDelta;
        }

        static GameObject CreatePanel(string name, Transform parent, Color color, Vector2 anchorMin, Vector2 anchorMax,
            Vector2 pivot, Vector2 anchoredPosition, Vector2 sizeDelta, bool raycast = true)
        {
            GameObject go = Node(name, parent);
            SetRect(go, anchorMin, anchorMax, pivot, anchoredPosition, sizeDelta);
            Image image = go.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = raycast;
            return go;
        }

        static Text CreateText(string name, Transform parent, string content, int fontSize, TextAnchor anchor,
            Color color, FontStyle style, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
        {
            GameObject go = Node(name, parent);
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;

            Text text = go.AddComponent<Text>();
            text.text = content;
            text.fontSize = fontSize;
            text.fontStyle = style;
            text.alignment = anchor;
            text.color = color;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            return text;
        }

        static GameObject CreateButton(string name, Transform parent, Vector2 anchor, Vector2 pivot, Vector2 position,
            Vector2 size, Color color, ColorBlock colors, string label, int fontSize, Color labelColor,
            Vector2? labelOffsetMin = null, Vector2? labelOffsetMax = null)
        {
            GameObject go = CreatePanel(name, parent, color, anchor, anchor, pivot, position, size);
            Button button = go.AddComponent<Button>();
            button.targetGraphic = go.GetComponent<Image>();
            button.transition = Selectable.Transition.ColorTint;
            button.colors = colors;

            Vector2 min = labelOffsetMin ?? Vector2.zero;
            Vector2 max = labelOffsetMax ?? Vector2.zero;
            CreateText("Label", go.transform, label, fontSize, TextAnchor.MiddleCenter, labelColor,
                FontStyle.Bold, Vector2.zero, Vector2.one, min, max);
            return go;
        }

        static GameObject CreateLayoutRow(string name, Transform parent, float preferredHeight, float spacing)
        {
            GameObject row = Node(name, parent);
            HorizontalLayoutGroup layout = row.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = spacing;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = true;

            LayoutElement element = row.AddComponent<LayoutElement>();
            element.preferredHeight = preferredHeight;
            element.minHeight = preferredHeight;
            return row;
        }

        static void AddLayoutSize(GameObject go, float width, float height)
        {
            LayoutElement element = go.GetComponent<LayoutElement>();
            if (element == null) element = go.AddComponent<LayoutElement>();
            element.preferredWidth = width;
            element.minWidth = width;
            element.preferredHeight = height;
            element.minHeight = height;
        }

        static void AddBorder(Transform parent, Color color)
        {
            CreateBorder(parent, "Outline Top", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                Vector2.zero, new Vector2(0f, 2f), color);
            CreateBorder(parent, "Outline Bottom", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f),
                Vector2.zero, new Vector2(0f, 2f), color);
            CreateBorder(parent, "Outline Left", new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f),
                Vector2.zero, new Vector2(2f, 0f), color);
            CreateBorder(parent, "Outline Right", new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f),
                Vector2.zero, new Vector2(2f, 0f), color);
        }

        static void CreateBorder(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot,
            Vector2 position, Vector2 size, Color color)
        {
            GameObject go = CreatePanel(name, parent, color, anchorMin, anchorMax, pivot, position, size, false);
            go.GetComponent<Image>().raycastTarget = false;
        }

        static ColorBlock BuildButtonColors()
        {
            ColorBlock colors = ColorBlock.defaultColorBlock;
            colors.normalColor = NormalColor;
            colors.highlightedColor = HoverColor;
            colors.pressedColor = SelectedColor;
            colors.selectedColor = NormalColor;
            colors.disabledColor = new Color(0.1f, 0.1f, 0.1f, 0.5f);
            colors.colorMultiplier = 1f;
            colors.fadeDuration = 0.05f;
            return colors;
        }

        static ColorBlock BuildModeColors()
        {
            ColorBlock colors = ColorBlock.defaultColorBlock;
            colors.normalColor = BuildNormal;
            colors.highlightedColor = BuildHover;
            colors.pressedColor = BuildPressed;
            colors.selectedColor = BuildNormal;
            colors.disabledColor = new Color(0.1f, 0.1f, 0.1f, 0.5f);
            colors.colorMultiplier = 1f;
            colors.fadeDuration = 0.06f;
            return colors;
        }

        static void ApplyFont(GameObject root, Font font)
        {
            Text[] texts = root.GetComponentsInChildren<Text>(true);
            for (int i = 0; i < texts.Length; i++) texts[i].font = font;
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = path.Substring(0, path.LastIndexOf('/'));
            string child = path.Substring(path.LastIndexOf('/') + 1);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, child);
        }
    }
}
