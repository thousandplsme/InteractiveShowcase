using System;
using System.IO;
using System.Linq;
using InteractiveShowcase.Prototype2;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TextCore.LowLevel;

namespace InteractiveShowcase.Prototype3.Editor
{
    public static class Prototype3SceneBuilder
    {
        private const string SourceScene = "Assets/Prototype2/Scenes/Prototype2.unity";
        private const string ScenePath = "Assets/Prototype3/Scenes/Prototype3.unity";
        private const string FontPath = "Assets/Prototype3/Fonts/P3 Fortune SDF.asset";

        public static string Create()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
                throw new InvalidOperationException("Wait for the Editor and stop Play first.");
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("Unsaved scene; not modified.");
            if (File.Exists(ScenePath)) throw new InvalidOperationException("P3 scene already exists; not overwritten.");

            Directory.CreateDirectory("Assets/Prototype3/Scenes");
            Directory.CreateDirectory("Assets/Prototype3/Fonts");
            AssetDatabase.Refresh();
            var font = GetFont();
            if (!AssetDatabase.CopyAsset(SourceScene, ScenePath)) throw new IOException("P3 scene copy failed.");

            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            try
            {
                var roots = scene.GetRootGameObjects();
                var previous = roots.SelectMany(root => root.GetComponentsInChildren<SlotController>(true)).Single();
                var references = new SerializedObject(previous);
                var receiver = (UdpVisionReceiver)references.FindProperty("receiver").objectReferenceValue;
                var marker = (CircleMarker)references.FindProperty("marker").objectReferenceValue;
                var instruction = (TMP_Text)references.FindProperty("instruction").objectReferenceValue;
                var center = (TMP_Text)references.FindProperty("symbol").objectReferenceValue;
                var message = (TMP_Text)references.FindProperty("message").objectReferenceValue;
                if (receiver == null || marker == null || instruction == null || center == null || message == null)
                    throw new InvalidOperationException("Source scene has missing references.");

                foreach (var label in roots.SelectMany(root => root.GetComponentsInChildren<TMP_Text>(true)))
                {
                    label.font = font;
                    label.fontSharedMaterial = font.material;
                    label.richText = false;
                }
                center.name = "FortuneDisplay";
                center.text = "";
                var controller = previous.gameObject.AddComponent<FortuneController>();
                controller.Configure(receiver, marker, instruction, center, message);
                UnityEngine.Object.DestroyImmediate(previous);
                if (!EditorSceneManager.SaveScene(scene)) throw new IOException("P3 scene save failed.");
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
            }
            return ScenePath;
        }

        private static TMP_FontAsset GetFont()
        {
            string glyphs = SlotController.Invite + SlotController.StartingText + SlotController.OfflineText
                + SlotController.ExitText + SlotController.Privacy + string.Concat(SlotController.Symbols)
                + string.Concat(FortuneSettings.Load().Results.Select(result => result.Name));
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
            if (font != null)
            {
                if (!font.HasCharacters(glyphs, out uint[] missing, false, false))
                    throw new InvalidOperationException("Existing P3 font is missing " + missing.Length + " glyphs.");
                return font;
            }

            var source = AssetDatabase.LoadAssetAtPath<Font>("Assets/Prototype1/Fonts/MPLUS1p-Regular.ttf");
            font = TMP_FontAsset.CreateFontAsset(source, 90, 8, GlyphRenderMode.SDFAA, 1024, 1024);
            font.name = "P3 Fortune SDF";
            if (!font.TryAddCharacters(glyphs, out string missingCharacters))
                throw new InvalidOperationException("Missing glyphs: " + missingCharacters);
            AssetDatabase.CreateAsset(font, FontPath);
            font.atlasTextures[0].name = "P3 Atlas";
            AssetDatabase.AddObjectToAsset(font.atlasTextures[0], font);
            font.material.name = "P3 Material";
            AssetDatabase.AddObjectToAsset(font.material, font);
            font.atlasPopulationMode = AtlasPopulationMode.Static;
            EditorUtility.SetDirty(font);
            AssetDatabase.SaveAssetIfDirty(font);
            return font;
        }
    }
}
