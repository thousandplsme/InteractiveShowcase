using System.Linq;
using InteractiveShowcase.Editor;
using InteractiveShowcase.Prototype2;
using InteractiveShowcase.Prototype3;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace InteractiveShowcase.FortuneTrial.Editor
{
    public static class FortuneTrialSceneBuilder
    {
        public const string FontPath = "Assets/FortuneTrial/Fonts/Fortune Comparison SDF.asset";
        private static readonly Color Ink = new Color32(11, 23, 35, 255);
        private static readonly Color Panel = new Color32(19, 40, 56, 255);
        private static readonly Color ButtonColor = new Color32(33, 61, 79, 255);
        private static readonly Color Light = new Color32(188, 219, 230, 255);

        public static string Create() => PrototypeSceneAuthoring.Create("Assets/Prototype3/Scenes/Prototype3.unity",
            FortuneTrialController.ScenePath, Build);

        private static void Build(Scene scene)
        {
            var prior = PrototypeSceneAuthoring.Component<FortuneController>(scene);
            var serialized = new SerializedObject(prior);
            foreach (string name in new[] { "instruction", "display", "message" })
                Object.DestroyImmediate(((TMP_Text)serialized.FindProperty(name).objectReferenceValue).gameObject);
            var receiver = PrototypeSceneAuthoring.Component<UdpVisionReceiver>(scene);
            Object.DestroyImmediate(prior);
            var camera = PrototypeSceneAuthoring.Component<Camera>(scene);
            camera.gameObject.AddComponent<AudioListener>();
            camera.backgroundColor = Ink;
            var canvas = PrototypeSceneAuthoring.Component<Canvas>(scene);
            canvas.gameObject.AddComponent<GraphicRaycaster>();
            canvas.transform.Find("Background").GetComponent<Image>().color = Ink;

            string glyphs = FortuneTrialController.ModeTitle + FortuneTrialController.IdleLabel + FortuneTrialController.ReadyLabel
                + FortuneTrialController.ExitLabel + FortuneTrialController.ResultLabel + FortuneTrialController.OfflineLabel
                + FortuneTrialController.ErrorLabel + FortuneTrialController.StartLabel + FortuneTrialController.SpinLabel
                + FortuneTrialController.StopLabel + string.Concat(FortuneTrialController.EffectLabels)
                + "音量 消音0123456789%—" + string.Concat(SlotController.Symbols)
                + string.Concat(FortuneSettings.Load().Results.Select(result => result.Name));
            var font = PrototypeSceneAuthoring.Font(FontPath, glyphs);

            var table = Fill("FortunePanel", canvas.transform, Panel, .14f, .155f, .86f, .77f);
            table.transform.SetSiblingIndex(1);
            var accent = Fill("AccentLine", table.transform, Light, 0, .987f, 1, 1);
            var track = Fill("ProgressTrack", table.transform, Ink, .25f, .085f, .75f, .105f);
            var progress = Fill("Progress", track.transform, new Color32(112, 232, 207, 255), 0, 0, 1, 1);
            progress.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Background.psd");
            progress.type = Image.Type.Filled;
            progress.fillMethod = Image.FillMethod.Horizontal;
            progress.fillAmount = 0;

            var effectLayer = new GameObject("ResultDecoration", typeof(RectTransform), typeof(CanvasRenderer), typeof(ResultDecoration))
                .GetComponent<ResultDecoration>();
            Place(effectLayer.rectTransform, table.transform, 0, .12f, 1, .7f);
            effectLayer.raycastTarget = false;
            var center = Text("ResultText", table.transform, font, "—", 140, .26f, .28f, .74f, .74f);
            center.fontStyle = FontStyles.Bold;
            var stage = Text("Stage", table.transform, font, "", 42, .2f, .75f, .8f, .91f);
            stage.color = Light;
            var header = Text("Instruction", canvas.transform, font, FortuneTrialController.OfflineLabel, 52, .16f, .79f, .84f, .90f);

            var character = Fill("CharacterArt", table.transform, Color.white, .44f, .11f, .56f, .27f);
            character.preserveAspect = true;
            character.enabled = false;
            var placeholder = Fill("CharacterPlaceholder", character.transform, ButtonColor, .25f, .13f, .75f, .87f);
            placeholder.rectTransform.localRotation = Quaternion.Euler(0, 0, 45);
            placeholder.gameObject.SetActive(false);

            var effect = Option("ResultEffect", canvas.transform, font, FortuneTrialController.EffectLabels[0], .60f, .025f, .75f, .095f, out var effectLabel);
            var volume = Option("Volume", canvas.transform, font, "音量 25%", .77f, .025f, .90f, .095f, out var volumeLabel);
            var privacy = canvas.transform.Find("Privacy").GetComponent<TMP_Text>();
            Place(privacy.rectTransform, canvas.transform, .12f, .025f, .57f, .095f);
            privacy.fontSize = 20;
            privacy.alignment = TextAlignmentOptions.MidlineLeft;

            var controller = receiver.gameObject.AddComponent<FortuneTrialController>();
            var fields = new SerializedObject(controller);
            Bind(fields, "receiver", receiver);
            Bind(fields, "marker", PrototypeSceneAuthoring.Component<CircleMarker>(scene));
            Bind(fields, "header", header);
            Bind(fields, "stage", stage);
            Bind(fields, "center", center);
            Bind(fields, "effectLabel", effectLabel);
            Bind(fields, "volumeLabel", volumeLabel);
            Bind(fields, "accent", accent);
            Bind(fields, "progress", progress);
            Bind(fields, "characterArt", character);
            Bind(fields, "characterPlaceholder", placeholder.gameObject);
            Bind(fields, "effectButton", effect);
            Bind(fields, "volumeButton", volume);
            Bind(fields, "decoration", effectLayer);
            fields.ApplyModifiedPropertiesWithoutUndo();
            controller.GetComponent<AudioSource>().playOnAwake = false;
        }

        private static void Bind(SerializedObject fields, string name, Object value) => fields.FindProperty(name).objectReferenceValue = value;

        private static Image Fill(string name, Transform parent, Color color, float x, float y, float right, float top)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image)).GetComponent<Image>();
            Place(image.rectTransform, parent, x, y, right, top);
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static TMP_Text Text(string name, Transform parent, TMP_FontAsset font, string content, int size,
            float x, float y, float right, float top)
        {
            var text = PrototypeSceneAuthoring.Label(parent, font, name, content, size, y, top);
            Place(text.rectTransform, parent, x, y, right, top);
            text.enableAutoSizing = true;
            text.fontSizeMin = size * .55f;
            text.fontSizeMax = size;
            return text;
        }

        private static Button Option(string name, Transform parent, TMP_FontAsset font, string caption,
            float x, float y, float right, float top, out TMP_Text label)
        {
            var image = Fill(name, parent, Color.white, x, y, right, top);
            image.raycastTarget = true;
            var button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            var colors = button.colors;
            colors.normalColor = ButtonColor;
            colors.highlightedColor = new Color32(49, 95, 113, 255);
            colors.pressedColor = new Color32(43, 118, 115, 255);
            colors.disabledColor = Panel;
            button.colors = colors;
            label = Text("Label", image.transform, font, caption, 30, .05f, .05f, .95f, .95f);
            return button;
        }

        private static void Place(RectTransform rect, Transform parent, float x, float y, float right, float top)
            => PrototypeSceneAuthoring.Stretch(rect, parent, new Vector2(x, y), new Vector2(right, top));
    }
}
