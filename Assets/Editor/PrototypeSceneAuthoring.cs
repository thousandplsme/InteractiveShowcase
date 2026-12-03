using System;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TextCore.LowLevel;

namespace InteractiveShowcase.Editor
{
    internal static class PrototypeSceneAuthoring
    {
        internal static string Create(string source, string target, Action<Scene> configure)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
                throw new InvalidOperationException("Wait for the Editor and stop Play first.");
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("Unsaved scene; not modified.");
            if (File.Exists(target)) throw new InvalidOperationException("Prototype scene already exists; not overwritten.");
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            AssetDatabase.Refresh();
            if (!AssetDatabase.CopyAsset(source, target)) throw new IOException("Prototype scene copy failed.");

            bool saved = false;
            Scene scene = default;
            var previous = SceneManager.GetActiveScene();
            try
            {
                scene = EditorSceneManager.OpenScene(target, OpenSceneMode.Additive);
                SceneManager.SetActiveScene(scene);
                configure(scene);
                saved = EditorSceneManager.SaveScene(scene);
                if (!saved) throw new IOException("Prototype scene save failed.");
            }
            finally
            {
                if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
                if (scene.IsValid() && scene.isLoaded) EditorSceneManager.CloseScene(scene, true);
                if (!saved) AssetDatabase.DeleteAsset(target);
            }
            return target;
        }

        internal static T Component<T>(Scene scene) where T : Component => scene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<T>(true)).Single();

        internal static TMP_FontAsset Font(string path, string glyphs)
        {
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            if (font != null)
            {
                if (!font.HasCharacters(glyphs, out uint[] missing, false, false))
                    throw new InvalidOperationException("Existing font is missing " + missing.Length + " glyphs.");
                return font;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path));
            AssetDatabase.Refresh();
            var source = AssetDatabase.LoadAssetAtPath<Font>("Assets/Prototype1/Fonts/MPLUS1p-Regular.ttf");
            font = TMP_FontAsset.CreateFontAsset(source, 90, 8, GlyphRenderMode.SDFAA, 1024, 1024);
            font.name = Path.GetFileNameWithoutExtension(path);
            if (!font.TryAddCharacters(glyphs, out string absent)) throw new InvalidOperationException("Missing glyphs: " + absent);
            AssetDatabase.CreateAsset(font, path);
            font.atlasTextures[0].name = font.name + " Atlas";
            font.material.name = font.name + " Material";
            AssetDatabase.AddObjectToAsset(font.atlasTextures[0], font);
            AssetDatabase.AddObjectToAsset(font.material, font);
            font.atlasPopulationMode = AtlasPopulationMode.Static;
            EditorUtility.SetDirty(font);
            AssetDatabase.SaveAssetIfDirty(font);
            return font;
        }

        internal static void Stretch(RectTransform rect, Transform parent, Vector2 min, Vector2 max)
        {
            rect.SetParent(parent, false);
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        internal static TMP_Text Label(Transform parent, TMP_FontAsset font, string name, string content, float size, float bottom, float top)
        {
            var obj = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            var text = obj.GetComponent<TextMeshProUGUI>();
            Stretch(text.rectTransform, parent, new Vector2(.05f, bottom), new Vector2(.95f, top));
            text.font = font;
            text.fontSharedMaterial = font.material;
            text.text = content;
            text.fontSize = size;
            text.color = Color.white;
            text.alignment = TextAlignmentOptions.Center;
            text.raycastTarget = false;
            text.richText = false;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            return text;
        }
    }
}
