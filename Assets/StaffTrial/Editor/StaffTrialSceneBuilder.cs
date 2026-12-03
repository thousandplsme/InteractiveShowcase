using System;
using System.IO;
using System.Linq;
using InteractiveShowcase.Editor;
using InteractiveShowcase.FortuneTrial;
using InteractiveShowcase.FortuneTrial.Editor;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;

namespace InteractiveShowcase.StaffTrial.Editor
{
    public static class StaffTrialSceneBuilder
    {
        private const string Heading = "体験を選ぶ";
        private const string ReturnLabel = "一覧に戻る";
        private static readonly string[] Titles = { "スロット", "おみくじ", "お絵かき", "PCパーツガチャ" };
        private static readonly string[] Details = { "記号が止まる瞬間を見る", "今日の運勢を引く", "顔を動かして線を描く", "何のパーツが出るか試す" };

        private static readonly Color Background = new Color32(12, 19, 28, 255);
        private static readonly Color Panel = new Color32(26, 43, 58, 255);
        private static readonly Color Highlight = new Color32(39, 68, 83, 255);
        private static readonly Color Pressed = new Color32(34, 87, 87, 255);
        private static readonly Color Accent = new Color32(120, 224, 203, 255);
        private static readonly Color Secondary = new Color32(186, 204, 217, 255);

        public static string Create() => PrototypeSceneAuthoring.Create("Assets/Prototype0/Scenes/Prototype0.unity",
            StaffTrialMenu.ScenePath, Configure);

        private static void Configure(Scene scene)
        {
            string glyphs = Heading + ReturnLabel + StaffTrialMenu.LoadFailure + StaffTrialMenu.CloseFailure
                + string.Concat(Titles) + string.Concat(Details);
            var font = PrototypeSceneAuthoring.Font("Assets/StaffTrial/Fonts/Staff Trial SDF.asset", glyphs);
            var camera = PrototypeSceneAuthoring.Component<Camera>(scene);
            foreach (var root in scene.GetRootGameObjects())
                if (root != camera.gameObject) UnityEngine.Object.DestroyImmediate(root);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Background;

            var canvas = new GameObject("StaffTrial", typeof(RectTransform), typeof(Canvas),
                typeof(UnityEngine.UI.CanvasScaler), typeof(UnityEngine.UI.GraphicRaycaster), typeof(StaffTrialMenu))
                .GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 30;
            var scaler = canvas.GetComponent<UnityEngine.UI.CanvasScaler>();
            scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = .5f;

            var input = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            input.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();

            var menu = Box("ModeList", canvas.transform, Vector2.zero, Vector2.one);
            var background = menu.gameObject.AddComponent<UnityEngine.UI.Image>();
            background.color = Background;
            background.raycastTarget = false;
            var heading = Label(menu, font, "Heading", Heading, 76, new Vector2(.12f, .76f), new Vector2(.88f, .91f));
            heading.fontStyle = FontStyles.Bold;
            heading.alignment = TextAlignmentOptions.MidlineLeft;

            var buttons = new UnityEngine.UI.Button[Titles.Length];
            for (int i = 0; i < buttons.Length; i++)
            {
                float left = i % 2 == 0 ? .12f : .52f;
                float bottom = i < 2 ? .45f : .16f;
                var button = MakeButton("Prototype" + (i + 2), menu, new Vector2(left, bottom), new Vector2(left + .36f, bottom + .23f));
                var block = Box("Accent", button.transform, new Vector2(.055f, .77f), new Vector2(.15f, .79f))
                    .gameObject.AddComponent<UnityEngine.UI.Image>();
                block.color = Accent;
                block.raycastTarget = false;
                var title = Label(button.transform, font, "Title", Titles[i], 57, new Vector2(.055f, .38f), new Vector2(.96f, .70f));
                title.fontStyle = FontStyles.Bold;
                title.alignment = TextAlignmentOptions.MidlineLeft;
                var detail = Label(button.transform, font, "Detail", Details[i], 31, new Vector2(.055f, .16f), new Vector2(.96f, .37f));
                detail.color = Secondary;
                detail.alignment = TextAlignmentOptions.MidlineLeft;
                buttons[i] = button;
            }

            var back = MakeButton("BackToList", canvas.transform, new Vector2(.022f, .908f), new Vector2(.155f, .978f));
            Label(back.transform, font, "Title", ReturnLabel, 34, Vector2.zero, Vector2.one);
            back.gameObject.SetActive(false);
            var status = Label(canvas.transform, font, "Status", "", 29, new Vector2(.12f, .04f), new Vector2(.88f, .13f));
            status.color = Secondary;

            var settings = new SerializedObject(canvas.GetComponent<StaffTrialMenu>());
            settings.FindProperty("menu").objectReferenceValue = menu.gameObject;
            settings.FindProperty("back").objectReferenceValue = back;
            settings.FindProperty("status").objectReferenceValue = status;
            settings.FindProperty("menuCamera").objectReferenceValue = camera;
            var modes = settings.FindProperty("modes");
            modes.arraySize = buttons.Length;
            for (int i = 0; i < buttons.Length; i++)
            {
                string path = $"Assets/Prototype{i + 2}/Scenes/Prototype{i + 2}.unity";
                if (AssetDatabase.LoadAssetAtPath<SceneAsset>(path) == null) throw new FileNotFoundException(path);
                var mode = modes.GetArrayElementAtIndex(i);
                mode.FindPropertyRelative("scenePath").stringValue = path;
                mode.FindPropertyRelative("button").objectReferenceValue = buttons[i];
            }
            settings.ApplyModifiedPropertiesWithoutUndo();
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(FortuneTrialController.ScenePath) != null)
                AppendFortuneTrial(canvas.GetComponent<StaffTrialMenu>());
        }

        public static string UpdateFortuneTrialEntry()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
                throw new InvalidOperationException("Edit mode required.");
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("Save open changes first.");

            var scene = SceneManager.GetSceneByPath(StaffTrialMenu.ScenePath);
            bool opened = !scene.isLoaded;
            var previous = SceneManager.GetActiveScene();
            if (opened) scene = EditorSceneManager.OpenScene(StaffTrialMenu.ScenePath, OpenSceneMode.Additive);
            try
            {
                SceneManager.SetActiveScene(scene);
                if (AppendFortuneTrial(PrototypeSceneAuthoring.Component<StaffTrialMenu>(scene)) && !EditorSceneManager.SaveScene(scene))
                    throw new IOException("Could not save the staff trial menu.");
                return StaffTrialMenu.ScenePath;
            }
            finally
            {
                if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
                if (opened) EditorSceneManager.CloseScene(scene, true);
            }
        }

        private static bool AppendFortuneTrial(StaffTrialMenu controller)
        {
            var settings = new SerializedObject(controller);
            var modes = settings.FindProperty("modes");
            for (int i = 0; i < modes.arraySize; i++)
                if (modes.GetArrayElementAtIndex(i).FindPropertyRelative("scenePath").stringValue == FortuneTrialController.ScenePath)
                    return false;
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FortuneTrialSceneBuilder.FontPath);
            if (font == null || AssetDatabase.LoadAssetAtPath<SceneAsset>(FortuneTrialController.ScenePath) == null)
                throw new FileNotFoundException("Create the fortune comparison scene first.");

            var menu = (GameObject)settings.FindProperty("menu").objectReferenceValue;
            var button = MakeButton("FortuneTrial", menu.transform, new Vector2(.12f, .055f), new Vector2(.88f, .145f));
            var label = Label(button.transform, font, "Title", FortuneTrialController.ModeTitle, 43,
                new Vector2(.03f, .02f), new Vector2(.97f, .98f));
            label.fontStyle = FontStyles.Bold;
            var status = (TMP_Text)settings.FindProperty("status").objectReferenceValue;
            status.rectTransform.anchorMin = new Vector2(.12f, .005f);
            status.rectTransform.anchorMax = new Vector2(.88f, .045f);
            int index = modes.arraySize;
            modes.arraySize++;
            var mode = modes.GetArrayElementAtIndex(index);
            mode.FindPropertyRelative("scenePath").stringValue = FortuneTrialController.ScenePath;
            mode.FindPropertyRelative("button").objectReferenceValue = button;
            settings.ApplyModifiedPropertiesWithoutUndo();
            return true;
        }

        private static RectTransform Box(string name, Transform parent, Vector2 min, Vector2 max)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            PrototypeSceneAuthoring.Stretch(rect, parent, min, max);
            return rect;
        }

        private static UnityEngine.UI.Button MakeButton(string name, Transform parent, Vector2 min, Vector2 max)
        {
            var rect = Box(name, parent, min, max);
            var image = rect.gameObject.AddComponent<UnityEngine.UI.Image>();
            var button = rect.gameObject.AddComponent<UnityEngine.UI.Button>();
            button.targetGraphic = image;
            button.colors = new UnityEngine.UI.ColorBlock
            {
                normalColor = Panel,
                highlightedColor = Highlight,
                pressedColor = Pressed,
                selectedColor = Highlight,
                disabledColor = Background,
                colorMultiplier = 1,
                fadeDuration = .12f
            };
            button.navigation = new UnityEngine.UI.Navigation { mode = UnityEngine.UI.Navigation.Mode.None };
            return button;
        }

        private static TMP_Text Label(Transform parent, TMP_FontAsset font, string name, string value, float size, Vector2 min, Vector2 max)
        {
            var text = PrototypeSceneAuthoring.Label(parent, font, name, value, size, min.y, max.y);
            text.rectTransform.anchorMin = min;
            text.rectTransform.anchorMax = max;
            text.enableAutoSizing = true;
            text.fontSizeMin = size * .55f;
            text.fontSizeMax = size;
            return text;
        }
    }
}
