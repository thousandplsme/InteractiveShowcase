// Reusable, in-memory Pipeline entry points; never saved under Assets.
using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class ValidationEditor
{
    [Serializable] private sealed class SavedState
    {
        public SceneSetup[] scenes;
        public bool runInBackground;
    }

    public static string Check()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
            throw new InvalidOperationException("Editor must be idle, compiled, and outside Play mode.");
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            var scene = SceneManager.GetSceneAt(i);
            if (scene.isDirty || (string.IsNullOrEmpty(scene.path) && (scene.rootCount > 0 || SceneManager.sceneCount > 1)))
                throw new InvalidOperationException("Unsaved scene: save it before running validation.");
        }
        string status = "Temp/pipeline_test_status.json";
        if (File.Exists(status) && System.Text.RegularExpressions.Regex.IsMatch(File.ReadAllText(status), "\"status\"\\s*:\\s*\"running\""))
            throw new InvalidOperationException("Another test run is active.");
        return "ready";
    }

    public static string BeginTests(string directory)
    {
        Check();
        var state = new SavedState { scenes = EditorSceneManager.GetSceneManagerSetup(), runInBackground = Application.runInBackground };
        File.WriteAllText(Path.Combine(directory, "editor-state.json"), JsonUtility.ToJson(state));
        SessionState.SetString("InteractiveShowcase.ValidationOutput", directory);
        // Prevent an authored scene's OnEnable from binding the exhibition port on Play entry.
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        Application.runInBackground = true;
        return "isolated";
    }

    public static string EndTests(string directory)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Stop the test Play mode before restoring scenes.");
        var state = JsonUtility.FromJson<SavedState>(File.ReadAllText(Path.Combine(directory, "editor-state.json")));
        SessionState.EraseString("InteractiveShowcase.ValidationOutput");
        Application.runInBackground = state.runInBackground;
        if (state.scenes.Length > 0 && !string.IsNullOrEmpty(state.scenes[0].path))
            EditorSceneManager.RestoreSceneManagerSetup(state.scenes);
        else EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        return "restored";
    }
}
