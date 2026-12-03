using System;
using System.Linq;
using InteractiveShowcase.Editor;
using InteractiveShowcase.Prototype2;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace InteractiveShowcase.Prototype5.Editor
{
    public static class Prototype5SceneBuilder
    {
        private const string FontPath = "Assets/Prototype5/Fonts/P5 Parts SDF.asset";

        public static string Create(string settingsPath = null) => PrototypeSceneAuthoring.Create("Assets/Prototype0/Scenes/Prototype0.unity",
            "Assets/Prototype5/Scenes/Prototype5.unity", scene => Configure(scene, settingsPath));

        public static string RefreshFont(string settingsPath = null)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
                throw new InvalidOperationException("Wait for the Editor and stop Play first.");
            FontFor(GachaSettings.Load(settingsPath));
            return FontPath;
        }

        private static void Configure(Scene scene, string settingsPath)
        {
            ImportPartSprites();
            var settings = GachaSettings.Load(settingsPath);
            var receiver = PrototypeSceneAuthoring.Component<UdpVisionReceiver>(scene);
            var marker = PrototypeSceneAuthoring.Component<CircleMarker>(scene);
            var canvas = PrototypeSceneAuthoring.Component<Canvas>(scene);
            var font = FontFor(settings);

            var artwork = new GameObject("PartArt", typeof(RectTransform), typeof(CanvasRenderer), typeof(UnityEngine.UI.Image))
                .GetComponent<UnityEngine.UI.Image>();
            PrototypeSceneAuthoring.Stretch(artwork.rectTransform, canvas.transform, new Vector2(.08f, .39f), new Vector2(.92f, .79f));
            artwork.preserveAspect = true;
            artwork.raycastTarget = false;
            artwork.transform.SetAsFirstSibling();

            var instruction = PrototypeSceneAuthoring.Label(canvas.transform, font, "Instruction", SlotController.OfflineText, 64, .82f, .96f);
            var caption = PrototypeSceneAuthoring.Label(canvas.transform, font, "PartName", "", 92, .25f, .38f);
            var rarity = PrototypeSceneAuthoring.Label(canvas.transform, font, "Rarity", "", 48, .17f, .24f);
            rarity.color = new Color(1f, .8f, .43f, 1f);
            PrototypeSceneAuthoring.Label(canvas.transform, font, "Privacy", SlotController.Privacy, 30, .04f, .14f);

            var controller = receiver.gameObject.AddComponent<GachaController>();
            controller.Configure(receiver, marker, artwork, instruction, caption, rarity);
            artwork.gameObject.SetActive(false);
            caption.gameObject.SetActive(false);
            rarity.gameObject.SetActive(false);
        }

        private static TMP_FontAsset FontFor(GachaSettings settings)
        {
            string glyphs = GachaController.Invite + SlotController.OfflineText + SlotController.StartingText
                + SlotController.ExitText + SlotController.Privacy + string.Concat(settings.Results.Select(result => result.Name + result.Rarity));
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
            if (font == null) return PrototypeSceneAuthoring.Font(FontPath, glyphs);
            if (font.HasCharacters(glyphs, out uint[] _, false, false)) return font;

            // Extend the P5 atlas in place so references in the saved scene stay valid.
            try
            {
                font.atlasPopulationMode = AtlasPopulationMode.Dynamic;
                if (!font.TryAddCharacters(glyphs, out string missing))
                    throw new InvalidOperationException("Missing glyphs: " + missing);
            }
            finally { font.atlasPopulationMode = AtlasPopulationMode.Static; }
            EditorUtility.SetDirty(font.atlasTexture);
            EditorUtility.SetDirty(font);
            AssetDatabase.SaveAssetIfDirty(font);
            return font;
        }

        private static void ImportPartSprites()
        {
            const string artFolder = "Assets/Prototype5/Resources/Prototype5";
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { artFolder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (AssetImporter.GetAtPath(path) is not TextureImporter importer)
                    throw new InvalidOperationException("Missing texture importer: " + path);
                if (importer.textureType == TextureImporterType.Sprite && importer.spriteImportMode == SpriteImportMode.Single
                    && importer.alphaIsTransparency && !importer.mipmapEnabled && importer.textureCompression == TextureImporterCompression.Uncompressed)
                    continue;
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = false;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }
        }
    }
}
