using UnityEngine;
using UnityEngine.UI;

namespace ValheimNpcCompanions
{
    // Native vector UI: a neutral Viking bust, no external textures or portrait assets.
    public sealed class VikingSilhouette : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Ellipse(mesh, .5f, .5f, .49f, .49f, new Color(.64f, .44f, .22f, .9f));
            Ellipse(mesh, .5f, .5f, .46f, .46f, new Color(.15f, .12f, .09f, .96f));
            var gold = new Color(.88f, .68f, .38f, 1f);
            Polygon(mesh, gold, new Vector2(.15f,.20f), new Vector2(.22f,.34f), new Vector2(.39f,.41f),
                new Vector2(.61f,.41f), new Vector2(.78f,.34f), new Vector2(.85f,.20f));
            Polygon(mesh, gold, new Vector2(.41f,.35f), new Vector2(.41f,.53f), new Vector2(.59f,.53f), new Vector2(.59f,.35f));
            Ellipse(mesh, .5f, .61f, .17f, .21f, gold);
            // Helmet brim and low crown retain a readable silhouette at small sizes.
            Polygon(mesh, gold, new Vector2(.30f,.67f), new Vector2(.35f,.80f), new Vector2(.50f,.85f),
                new Vector2(.65f,.80f), new Vector2(.70f,.67f));
            Polygon(mesh, gold, new Vector2(.29f,.65f), new Vector2(.29f,.69f), new Vector2(.71f,.69f), new Vector2(.71f,.65f));
        }
        private Vector2 Point(Vector2 value)
        { var r = rectTransform.rect; return new Vector2(r.xMin + value.x * r.width, r.yMin + value.y * r.height); }
        private void Polygon(VertexHelper mesh, Color shade, params Vector2[] points)
        {
            int first = mesh.currentVertCount;
            foreach (var point in points) mesh.AddVert(Point(point), shade, Vector2.zero);
            for (int i = 1; i < points.Length - 1; i++) mesh.AddTriangle(first, first + i, first + i + 1);
        }
        private void Ellipse(VertexHelper mesh, float x, float y, float rx, float ry, Color shade)
        {
            var points = new Vector2[40];
            for (int i = 0; i < points.Length; i++) { float a = i * Mathf.PI * 2 / points.Length; points[i] = new Vector2(x + Mathf.Cos(a)*rx, y + Mathf.Sin(a)*ry); }
            Polygon(mesh, shade, points);
        }
        internal static void Create(Transform parent, float x, float y, float size)
        {
            var go = UiWidgets.Box(parent, "VikingSilhouette", x, y, size, size);
            var graphic = go.AddComponent<VikingSilhouette>(); graphic.raycastTarget = false;
        }
    }
}
