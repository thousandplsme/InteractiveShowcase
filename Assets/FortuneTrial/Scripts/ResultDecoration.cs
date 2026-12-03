using UnityEngine;
using UnityEngine.UI;

namespace InteractiveShowcase.FortuneTrial
{
    public enum ResultEffect { None, Medals, Balls }

    // A short visual effect. It reads only the elapsed time after the result is shown.
    public sealed class ResultDecoration : MaskableGraphic
    {
        private static readonly Color Gold = new Color32(254, 188, 84, 255);
        private static readonly Color Rim = new Color32(117, 73, 40, 255);
        private static readonly Color Steel = new Color32(211, 246, 253, 255);
        private static readonly Color Peg = new Color32(47, 108, 132, 255);
        private ResultEffect effect;
        private float age;

        public void Draw(ResultEffect mode, float time)
        {
            if (mode == effect && Mathf.Approximately(age, time)) return;
            effect = mode;
            age = time;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (effect == ResultEffect.None) return;
            Rect rect = GetPixelAdjustedRect();
            float diameter = Mathf.Min(rect.width, rect.height) * .13f;
            for (int side = 0; side < 2; side++)
            {
                float x = side == 0 ? .16f : .84f;
                if (effect == ResultEffect.Medals) DrawMedals(mesh, rect, x, diameter);
                else DrawBalls(mesh, rect, x, diameter);
            }
        }

        private void DrawMedals(VertexHelper mesh, Rect rect, float x, float diameter)
        {
            for (int i = 0; i < 7; i++)
            {
                float time = (age - i * .085f) / .53f;
                if (time < 0) continue;
                float p = Mathf.Clamp01(time);
                float floor = .22f + (i / 3) * .095f;
                float height = Mathf.Lerp(.87f, floor, p * p);
                float lift = p > .84f ? Mathf.Sin((p - .84f) / .16f * Mathf.PI) * .065f : 0;
                var point = At(rect, x + (i % 3 - 1) * .038f, height + lift);
                float width = Mathf.Lerp(Mathf.Abs(Mathf.Cos(time * 7f)) * .65f + .23f, 1f, p);
                Disc(mesh, point, diameter * .48f * width, diameter * .31f, Rim);
                Disc(mesh, point + Vector2.up * diameter * .035f, diameter * .38f * width, diameter * .25f, Gold);
            }
        }

        private void DrawBalls(VertexHelper mesh, Rect rect, float x, float diameter)
        {
            for (int i = 0; i < 5; i++)
            {
                Disc(mesh, At(rect, x + (i % 2 == 0 ? -.027f : .027f), .79f - i * .12f),
                    diameter * .16f, diameter * .16f, Peg);
            }
            var cup = At(rect, x, .16f);
            Quad(mesh, new Rect(cup.x - diameter, cup.y - diameter * .3f, diameter * 2, diameter * .18f), Peg);
            Quad(mesh, new Rect(cup.x - diameter, cup.y - diameter * .3f, diameter * .15f, diameter * .65f), Peg);
            Quad(mesh, new Rect(cup.x + diameter * .85f, cup.y - diameter * .3f, diameter * .15f, diameter * .65f), Peg);
            for (int i = 0; i < 3; i++)
            {
                float time = (age - i * .18f) / .85f;
                if (time < 0) continue;
                float p = Mathf.Clamp01(time);
                float bounce = Mathf.Sin(p * Mathf.PI * 5f) * (1f - p);
                var point = At(rect, x + bounce * .05f + p * (i - 1) * .024f, Mathf.Lerp(.89f, .18f, p));
                Disc(mesh, point, diameter * .27f, diameter * .27f, Peg);
                Disc(mesh, point + Vector2.up * diameter * .07f, diameter * .2f, diameter * .2f, Steel);
            }
        }

        private static Vector2 At(Rect rect, float x, float y) => new Vector2(rect.xMin + x * rect.width, rect.yMin + y * rect.height);

        private static void Disc(VertexHelper mesh, Vector2 center, float xRadius, float yRadius, Color32 color)
        {
            const int edges = 16;
            int first = mesh.currentVertCount;
            mesh.AddVert(center, color, Vector2.zero);
            for (int i = 0; i <= edges; i++)
            {
                float angle = -i * 2f * Mathf.PI / edges;
                mesh.AddVert(center + new Vector2(Mathf.Cos(angle) * xRadius, Mathf.Sin(angle) * yRadius), color, Vector2.zero);
                if (i != 0) mesh.AddTriangle(first, first + i, first + i + 1);
            }
        }

        private static void Quad(VertexHelper mesh, Rect rect, Color32 color)
        {
            int first = mesh.currentVertCount;
            mesh.AddVert(rect.min, color, Vector2.zero);
            mesh.AddVert(new Vector2(rect.xMin, rect.yMax), color, Vector2.zero);
            mesh.AddVert(rect.max, color, Vector2.zero);
            mesh.AddVert(new Vector2(rect.xMax, rect.yMin), color, Vector2.zero);
            mesh.AddTriangle(first, first + 1, first + 2);
            mesh.AddTriangle(first, first + 2, first + 3);
        }
    }
}
