using InteractiveShowcase.Editor;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace InteractiveShowcase.StorefrontPreview.Editor
{
    public static class StorefrontPreviewSceneBuilder
    {
        private static readonly Color Cream = new Color32(255, 249, 229, 255);
        private static readonly Color Ink = new Color32(31, 57, 66, 255);
        private static readonly Color Mint = new Color32(201, 237, 223, 255);
        private static readonly Color Teal = new Color32(43, 144, 136, 255);
        private static readonly Color Honey = new Color32(255, 204, 73, 255);
        private static readonly Color Gold = new Color32(224, 151, 45, 255);
        private static readonly Color Peach = new Color32(255, 150, 126, 255);
        private static readonly Color Face = new Color32(255, 242, 188, 255);

        public static string Create() => PrototypeSceneAuthoring.Create(
            Prototype0SceneBuilder.ScenePath, StorefrontPreviewController.ScenePath, Build);

        private static void Build(Scene scene)
        {
            var receiver = PrototypeSceneAuthoring.Component<UdpVisionReceiver>(scene);
            Object.DestroyImmediate(receiver.GetComponent<FaceFollower>());
            Object.DestroyImmediate(PrototypeSceneAuthoring.Component<CircleMarker>(scene).gameObject);
            var canvas = PrototypeSceneAuthoring.Component<Canvas>(scene).transform;
            canvas.Find("Background").GetComponent<UnityEngine.UI.Image>().color = Cream;
            PrototypeSceneAuthoring.Component<Camera>(scene).backgroundColor = Cream;

            string glyphs = StorefrontPreviewController.InviteTitle + StorefrontPreviewController.InviteHint
                + StorefrontPreviewController.GreetingTitle + StorefrontPreviewController.GreetingHint
                + StorefrontPreviewController.OfflineTitle + StorefrontPreviewController.OfflineHint
                + StorefrontPreviewController.Privacy;
            var font = PrototypeSceneAuthoring.Font("Assets/StorefrontPreview/Fonts/Storefront SDF.asset",
                glyphs.Replace("\n", ""));

            var headline = Text(canvas, font, "Headline", StorefrontPreviewController.OfflineTitle,
                145, .093f, .43f, .53f, .85f);
            headline.fontStyle = FontStyles.Bold;
            headline.lineSpacing = -12;
            var hint = Text(canvas, font, "Hint", StorefrontPreviewController.OfflineHint, 49, .095f, .31f, .51f, .412f);
            Text(canvas, font, "Privacy", StorefrontPreviewController.Privacy, 24, .095f, .052f, .58f, .115f);

            var stage = Rect("CharacterStage", canvas, new Vector2(.73f, .53f), Vector2.zero, new Vector2(570, 570));
            var halo = Disc("Halo", stage, Mint, 540, 0, 0);
            Disc("InnerHalo", halo.transform, new Color32(255, 255, 255, 76), 425, 0, 0);
            Disc("UpperDot", stage, Peach, 30, 208, 219);
            Disc("LowerDot", stage, Teal, 36, 246, -187);
            Disc("LeftDot", stage, Honey, 18, -241, -148);
            Star("IdleStar", stage, Color.white, 44, -190, 156);

            var sparkles = Rect("GreetingSparkles", stage, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero);
            Star("UpperStar", sparkles, Gold, 56, 160, 208);
            Star("RightStar", sparkles, Teal, 45, 238, 95);
            Star("LeftStar", sparkles, Peach, 54, -230, 45);
            Star("LowerStar", sparkles, Color.white, 43, 181, -148);
            sparkles.gameObject.SetActive(false);

            var figure = Rect("Character", stage, new Vector2(.5f, .5f), new Vector2(0, -3), new Vector2(420, 420));
            Disc("LeftEar", figure, Teal, 103, -163, 22);
            Disc("RightEar", figure, Teal, 103, 163, 22);
            Disc("BodyDepth", figure, Gold, 360, 0, -11);
            Disc("Body", figure, Honey, 360, 0, 6);
            Disc("Face", figure, Face, 293, 0, 4);
            Disc("LeftCheek", figure, Peach, 44, -101, -37);
            Disc("RightCheek", figure, Peach, 44, 101, -37);
            Eye(figure, "LeftEye", -58);
            Eye(figure, "RightEye", 58);
            Disc("Smile", figure, Ink, 54, 0, -41);
            Disc("SmileTop", figure, Face, 60, 0, -23);
            Disc("BodyHighlight", figure, new Color32(255, 232, 148, 255), 14, -88, 144);

            var controller = receiver.gameObject.AddComponent<StorefrontPreviewController>();
            var fields = new SerializedObject(controller);
            fields.FindProperty("receiver").objectReferenceValue = receiver;
            fields.FindProperty("headline").objectReferenceValue = headline;
            fields.FindProperty("hint").objectReferenceValue = hint;
            fields.FindProperty("figure").objectReferenceValue = figure;
            fields.FindProperty("halo").objectReferenceValue = halo;
            fields.FindProperty("greetingSparkles").objectReferenceValue = sparkles;
            fields.FindProperty("greetingHalo").colorValue = new Color32(255, 218, 176, 255);
            fields.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void Eye(Transform parent, string name, float x)
        {
            var eye = Disc(name, parent, Ink, 43, x, 37);
            Disc("Highlight", eye.transform, Color.white, 14, -7, 8);
        }

        private static void Star(string name, Transform parent, Color color, float size, float x, float y)
        {
            var center = Rect(name, parent, new Vector2(.5f, .5f), new Vector2(x, y), Vector2.zero);
            Disc("Vertical", center, color, size, 0, 0).rectTransform.localScale = new Vector3(.38f, 1, 1);
            Disc("Horizontal", center, color, size, 0, 0).rectTransform.localScale = new Vector3(1, .38f, 1);
        }

        private static CircleMarker Disc(string name, Transform parent, Color color, float size, float x, float y)
        {
            var rect = Rect(name, parent, new Vector2(.5f, .5f), new Vector2(x, y), new Vector2(size, size));
            var shape = rect.gameObject.AddComponent<CircleMarker>();
            shape.color = color;
            shape.raycastTarget = false;
            return shape;
        }

        private static RectTransform Rect(string name, Transform parent, Vector2 anchor, Vector2 position, Vector2 size)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = anchor;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        private static TMP_Text Text(Transform parent, TMP_FontAsset font, string name, string value,
            float maxSize, float left, float bottom, float right, float top)
        {
            var text = PrototypeSceneAuthoring.Label(parent, font, name, value, maxSize, bottom, top);
            PrototypeSceneAuthoring.Stretch(text.rectTransform, parent, new Vector2(left, bottom), new Vector2(right, top));
            text.color = Ink;
            text.alignment = TextAlignmentOptions.MidlineLeft;
            text.enableAutoSizing = true;
            text.fontSizeMin = maxSize * .65f;
            text.fontSizeMax = maxSize;
            return text;
        }
    }
}
