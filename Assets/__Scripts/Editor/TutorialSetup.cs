using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Supermarket.Core;
using Supermarket.EditorTools;
using Supermarket.Tutorial;
using Supermarket.UI;

namespace Supermarket.Editor
{
    /// <summary>
    /// Creates the tutorial definition assets and the authored overlay prefab,
    /// then wires the tutorial components into the GameSystems object. Safe to
    /// rerun: definition assets, the overlay prefab, and scene components are
    /// reused. The overlay prefab is the editable source of truth for the card
    /// placement, so it is only created when missing and is never overwritten.
    /// </summary>
    public static class TutorialSetup
    {
        const string TutorialFolder = "Assets/_ScriptableObjects/Tutorials";
        const string PrefabFolder = "Assets/_Prefabs/UI";
        const string ScenePath = "Assets/_Scenes/__Scene_0.unity";

        [MenuItem("Tools/Supermarket/Tutorial/Setup Tutorial System")]
        public static void Setup()
        {
            if (EditorApplication.isPlaying)
            {
                Debug.LogError("Exit play mode before setting up the tutorial system.");
                return;
            }

            EnsureFolders();
            List<TutorialDefinition> definitions = EnsureDefinitions();
            TutorialOverlayView viewPrefab = EnsureOverlayPrefab();
            EnsureSceneWiring(definitions, viewPrefab);

            AssetDatabase.SaveAssets();
            Debug.Log("Tutorial setup complete.");
        }

        /// <summary>Idempotent entry point used by FinalGameSetup.</summary>
        public static void EnsureSetup()
        {
            EnsureFolders();
            List<TutorialDefinition> definitions = EnsureDefinitions();
            TutorialOverlayView viewPrefab = EnsureOverlayPrefab();
            EnsureSceneWiring(definitions, viewPrefab);
        }

        static void EnsureFolders()
        {
            EnsureFolder("Assets/_ScriptableObjects");
            EnsureFolder(TutorialFolder);
            EnsureFolder("Assets/_Prefabs");
            EnsureFolder(PrefabFolder);
        }

        static List<TutorialDefinition> EnsureDefinitions()
        {
            List<TutorialDefinition> defaults = TutorialManager.CreateDefaultDefinitions();
            List<TutorialDefinition> result = new List<TutorialDefinition>();

            for (int i = 0; i < defaults.Count; i++)
            {
                TutorialDefinition source = defaults[i];
                if (source == null) continue;

                string path = TutorialFolder + "/TD_" + FileNameFor(source.tutorialId) + ".asset";
                TutorialDefinition asset = AssetDatabase.LoadAssetAtPath<TutorialDefinition>(path);
                if (asset == null)
                {
                    asset = Object.Instantiate(source);
                    asset.name = "TD_" + FileNameFor(source.tutorialId);
                    AssetDatabase.CreateAsset(asset, path);
                    EditorUtility.SetDirty(asset);
                }
                result.Add(asset);
            }

            for (int i = 0; i < defaults.Count; i++)
                if (defaults[i] != null) Object.DestroyImmediate(defaults[i]);

            return result;
        }

        static string FileNameFor(string tutorialId)
        {
            if (string.IsNullOrEmpty(tutorialId)) return "Tutorial";
            string value = tutorialId.Replace("tutorial.", string.Empty);
            value = value.Replace('.', '_');
            return value.Length == 0 ? "Tutorial" : value;
        }

        static TutorialOverlayView EnsureOverlayPrefab()
        {
            return AuthoredUICreator.EnsureTutorialOverlayPrefab();
        }

        static void EnsureSceneWiring(List<TutorialDefinition> definitions, TutorialOverlayView viewPrefab)
        {
            Scene scene = SceneManager.GetActiveScene();
            if (!scene.IsValid() || scene.path != ScenePath)
                scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            GameObject host = GameObject.Find("GameSystems") ?? new GameObject("GameSystems");
            GameManager game = FindScene<GameManager>() ?? GetOrAdd<GameManager>(host);
            HUDController hud = FindScene<HUDController>() ?? GetOrAdd<HUDController>(host);

            TutorialTargetRegistry targets = GetOrAdd<TutorialTargetRegistry>(host);
            TutorialUIController ui = GetOrAdd<TutorialUIController>(host);
            TutorialManager tutorial = GetOrAdd<TutorialManager>(host);

            if (tutorial.definitions == null) tutorial.definitions = new List<TutorialDefinition>();
            for (int i = 0; i < definitions.Count; i++)
            {
                TutorialDefinition definition = definitions[i];
                if (definition == null || tutorial.definitions.Contains(definition)) continue;
                tutorial.definitions.Add(definition);
            }

            SetObj(ui, "manager", tutorial);
            if (ui.viewPrefab == null) SetObj(ui, "viewPrefab", viewPrefab);

            SetObj(tutorial, "ui", ui);
            SetObj(tutorial, "targets", targets);
            SetObj(tutorial, "game", game);
            SetObj(tutorial, "clock", FindScene<GameClock>());
            SetObj(tutorial, "cameraMovement", FindScene<CameraMovement>());
            SetObj(tutorial, "hud", hud);
            SetObj(tutorial, "employees", FindScene<Supermarket.Employees.EmployeeManager>());
            SetObj(tutorial, "upgrades", FindScene<Supermarket.Store.UpgradeSystem>());
            SetObj(tutorial, "inventory", FindScene<Supermarket.Products.Inventory>());
            SetObj(tutorial, "sections", FindScene<Supermarket.Store.SectionManager>());
            SetObj(tutorial, "license", FindScene<Supermarket.Progression.LiquorLicense>());
            SetObj(tutorial, "config", AssetDatabase.LoadAssetAtPath<Supermarket.Config.GameConfig>("Assets/_ScriptableObjects/Game/GameConfig.asset"));

            SetObj(game, "tutorial", tutorial);
            SetObj(hud, "tutorial", tutorial);
            SetObj(hud, "tutorialTargets", targets);

            EditorUtility.SetDirty(tutorial);
            EditorUtility.SetDirty(ui);
            EditorUtility.SetDirty(targets);
            EditorUtility.SetDirty(game);
            EditorUtility.SetDirty(hud);
            EditorUtility.SetDirty(host);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        static T FindScene<T>() where T : Object
        {
            return Object.FindFirstObjectByType<T>();
        }

        static T GetOrAdd<T>(GameObject host) where T : Component
        {
            T component = host.GetComponent<T>();
            return component != null ? component : host.AddComponent<T>();
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            int slash = path.LastIndexOf('/');
            if (slash <= 0) return;
            string parent = path.Substring(0, slash);
            string name = path.Substring(slash + 1);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, name);
        }

        static void SetObj(Object target, string fieldName, Object value)
        {
            if (target == null) return;
            FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (field == null)
            {
                Debug.LogWarning("Tutorial setup could not find field " + fieldName + " on " + target.GetType().Name + ".");
                return;
            }
            field.SetValue(target, value);
            EditorUtility.SetDirty(target);
        }
    }
}
