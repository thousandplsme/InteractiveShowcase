using System;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace InteractiveShowcase.Prototype2.Editor
{
    public static class Prototype2SceneBuilder
    {
        public const string ScenePath = "Assets/Prototype2/Scenes/Prototype2.unity";
        public const string FontPath = "Assets/Prototype2/Fonts/P2 Symbols SDF.asset";

        public static string Create()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play first.");
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("Unsaved scene; not modified.");
            if (File.Exists(ScenePath)) throw new InvalidOperationException("P2 scene already exists; not overwritten.");
            Directory.CreateDirectory("Assets/Prototype2/Scenes");
            Directory.CreateDirectory("Assets/Prototype2/Fonts");
            AssetDatabase.Refresh();
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
            if (font == null)
            {
                var source = AssetDatabase.LoadAssetAtPath<Font>("Assets/Prototype1/Fonts/MPLUS1p-Regular.ttf");
                font = TMP_FontAsset.CreateFontAsset(source, 90, 8, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 1024, 1024);
                font.name = "P2 Symbols SDF";
                AssetDatabase.CreateAsset(font, FontPath);
                font.atlasTextures[0].name = "P2 Atlas";
                AssetDatabase.AddObjectToAsset(font.atlasTextures[0], font);
                font.material.name = "P2 Material";
                AssetDatabase.AddObjectToAsset(font.material, font);
                string characters = SlotController.Invite + SlotController.StartingText + SlotController.ResultText
                    + SlotController.OfflineText + SlotController.ExitText + SlotController.Privacy + string.Concat(SlotController.Symbols);
                if (!font.TryAddCharacters(characters, out string missing)) throw new InvalidOperationException("Missing glyphs: " + missing);
                font.atlasPopulationMode = AtlasPopulationMode.Static;
                EditorUtility.SetDirty(font);
                AssetDatabase.SaveAssetIfDirty(font);
            }
            if (!AssetDatabase.CopyAsset("Assets/Prototype0/Scenes/Prototype0.unity", ScenePath)) throw new IOException("Scene copy failed.");
            var previous = SceneManager.GetActiveScene();
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            try
            {
                UdpVisionReceiver receiver = null;
                CircleMarker marker = null;
                Canvas canvas = null;
                foreach (var root in scene.GetRootGameObjects())
                {
                    receiver = receiver ?? root.GetComponentInChildren<UdpVisionReceiver>(true);
                    marker = marker ?? root.GetComponentInChildren<CircleMarker>(true);
                    canvas = canvas ?? root.GetComponentInChildren<Canvas>(true);
                }
                if (receiver == null || marker == null || canvas == null) throw new InvalidOperationException("P0 references missing.");
                var header = Text(canvas.transform, font, "Instruction", SlotController.OfflineText, 64, .82f, .96f);
                var glyph = Text(canvas.transform, font, "Symbol", "★", 220, .43f, .77f);
                var message = Text(canvas.transform, font, "Message", "", 92, .26f, .44f);
                Text(canvas.transform, font, "Privacy", SlotController.Privacy, 30, .04f, .14f);
                var controller = receiver.gameObject.AddComponent<SlotController>();
                controller.Configure(receiver, marker, header, glyph, message);
                glyph.gameObject.SetActive(false); message.gameObject.SetActive(false);
                EditorSceneManager.SaveScene(scene);
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
                SceneManager.SetActiveScene(previous);
            }
            return "P2 scene created with validated Japanese and symbol glyphs.";
        }

        private static TMP_Text Text(Transform parent, TMP_FontAsset font, string name, string content, int size, float bottom, float top)
        {
            var obj = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            var rect = obj.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(.05f, bottom); rect.anchorMax = new Vector2(.95f, top);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var text = obj.GetComponent<TextMeshProUGUI>();
            text.font = font; text.fontSize = size; text.text = content; text.color = Color.white;
            text.alignment = TextAlignmentOptions.Center; text.raycastTarget = false;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            return text;
        }
    }
}
