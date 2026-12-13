using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Run once after importing. No source changes to existing menu or tutorial scripts.
public static class InstallForestBackstory
{
    const string StoryPath = "Assets/Scenes/Level-ForestBackstory-narges.unity";
    const string TutorialPath = "Assets/Scenes/Level-Tutorial-v2-narges.unity";
    const string MenuPath = "Assets/Scenes/Main_Menu.unity";
    const string StoryName = "Level-ForestBackstory-narges";
    const string TutorialName = "Level-Tutorial-v2-narges";

    [MenuItem("Tools/Forest Backstory/Install and Connect")]
    static void Install()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogWarning("Exit Play Mode before installing the backstory."); return; }
        if (!AssetDatabase.LoadAssetAtPath<SceneAsset>(StoryPath) || !AssetDatabase.LoadAssetAtPath<SceneAsset>(TutorialPath))
        { EditorUtility.DisplayDialog("Forest Backstory", "Cannot find the backstory or the tutorial scene in Assets/Scenes. Check the ZIP extraction and use the main tutorial scene, not the older duplicate.", "OK"); return; }
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        var originalActive = SceneManager.GetActiveScene();
        int tutorialManagers = 0, menuLinks = 0;
        try
        {
            // Register the exact canonical paths, not the stale duplicate scene in a subfolder.
            var build = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            EnableScene(build, StoryPath); EnableScene(build, TutorialPath);
            EditorBuildSettings.scenes = build.ToArray();

            EditScene(TutorialPath, scene =>
            {
                bool changed = false;
                foreach (var root in scene.GetRootGameObjects())
                foreach (var component in root.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (!component || component.GetType().Name != "ForestTutorialV2") continue;
                    var so = new SerializedObject(component);
                    var field = so.FindProperty("showBackstory");
                    if (field == null || field.propertyType != SerializedPropertyType.Boolean) continue;
                    tutorialManagers++;
                    if (field.boolValue) { field.boolValue = false; so.ApplyModifiedPropertiesWithoutUndo(); changed = true; }
                }
                return changed;
            });
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(MenuPath))
            {
                EditScene(MenuPath, scene =>
                {
                    bool changed = false;
                    foreach (var root in scene.GetRootGameObjects())
                    foreach (var button in root.GetComponentsInChildren<Button>(true))
                    {
                        var so = new SerializedObject(button);
                        var calls = so.FindProperty("m_OnClick.m_PersistentCalls.m_Calls");
                        if (calls == null || !calls.isArray) continue;
                        for (int i=0; i<calls.arraySize; i++)
                        {
                            var call = calls.GetArrayElementAtIndex(i);
                            var method = call.FindPropertyRelative("m_MethodName");
                            var arg = call.FindPropertyRelative("m_Arguments.m_StringArgument");
                            if (method == null || arg == null || method.stringValue != "LoadLevel") continue;
                            string name = Path.GetFileNameWithoutExtension(arg.stringValue.Replace('\\','/'));
                            if (string.Equals(name, StoryName, StringComparison.OrdinalIgnoreCase)) { menuLinks++; continue; }
                            if (!string.Equals(name, TutorialName, StringComparison.OrdinalIgnoreCase)) continue;
                            arg.stringValue = StoryName; menuLinks++; changed = true;
                        }
                        so.ApplyModifiedPropertiesWithoutUndo();
                    }
                    return changed;
                });
            }
            AssetDatabase.SaveAssets();
        }
        catch (Exception ex) { Debug.LogException(ex); EditorUtility.DisplayDialog("Forest Backstory", "Installation encountered an error. Check the Console before playing.", "OK"); return; }
        finally { if (originalActive.IsValid() && originalActive.isLoaded) SceneManager.SetActiveScene(originalActive); }
        string result = "Both scenes registered.\nTutorial managers configured: " + tutorialManagers + "\nTutorial menu links found: " + menuLinks;
        if (tutorialManagers == 0) result += "\nSelect Forest Tutorial Manager V2 in the tutorial and uncheck Show Backstory manually.";
        if (menuLinks == 0) result += "\nNo existing tutorial button was found. Set the tutorial button's LoadLevel string to " + StoryName + ".";
        result += "\nOpen the backstory scene and press Play to test. If a custom Build Profile overrides the scene list, add both scenes there too.";
        Debug.Log("Forest Backstory: " + result);
        EditorUtility.DisplayDialog("Forest Backstory", result, "OK");
    }
    static void EnableScene(List<EditorBuildSettingsScene> scenes, string path)
    {
        int index = scenes.FindIndex(x => string.Equals(x.path, path, StringComparison.Ordinal));
        if (index < 0) scenes.Add(new EditorBuildSettingsScene(path, true));
        else if (!scenes[index].enabled) scenes[index] = new EditorBuildSettingsScene(path, true);
    }
    static void EditScene(string path, Func<Scene, bool> edit)
    {
        Scene scene = SceneManager.GetSceneByPath(path);
        bool opened = !scene.IsValid() || !scene.isLoaded;
        if (opened) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
        try
        {
            if (edit(scene))
            {
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Failed to save " + path);
            }
        }
        finally { if (opened && scene.IsValid() && scene.isLoaded) EditorSceneManager.CloseScene(scene, true); }
    }
}
