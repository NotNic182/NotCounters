using UnityEngine;
using UnityEngine.UI;

namespace NotCounters.Hud
{
    // The AccSaber JPEG has a white surround. Clip its UI quad to the black rim
    // while keeping the same material, tint and aspect handling as the other logos.
    internal sealed class LeaderboardImage : Image
    {
        private static readonly Vector2[] Outline =
        {
            new Vector2(0.5f, 1f), new Vector2(1f, 0.75f), new Vector2(1f, 0.25f),
            new Vector2(0.5f, 0f), new Vector2(0f, 0.25f), new Vector2(0f, 0.75f),
        };

        public bool ClipToHexagon { get; set; }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            base.OnPopulateMesh(mesh);
            if (!ClipToHexagon || mesh.currentVertCount != 4) return;

            UIVertex min = default, max = default;
            mesh.PopulateUIVertex(ref min, 0);
            mesh.PopulateUIVertex(ref max, 2);
            mesh.Clear();
            foreach (var point in Outline)
            {
                var vertex = min;
                vertex.position.x = Mathf.Lerp(min.position.x, max.position.x, point.x);
                vertex.position.y = Mathf.Lerp(min.position.y, max.position.y, point.y);
                vertex.uv0.x = Mathf.Lerp(min.uv0.x, max.uv0.x, point.x);
                vertex.uv0.y = Mathf.Lerp(min.uv0.y, max.uv0.y, point.y);
                mesh.AddVert(vertex);
            }

            for (int i = 2; i < Outline.Length; i++)
                mesh.AddTriangle(0, i - 1, i);
        }
    }
}
