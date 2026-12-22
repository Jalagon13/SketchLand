using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace SketchLand.EditorTools
{
    [InitializeOnLoad]
    internal static class ProjectTreeLines
    {
        const float Indent = 14f;
        const float FoldoutCenter = 8f;

        sealed class Node
        {
            public Node Parent;
            public bool HasNextSibling;
        }

        static readonly Dictionary<string, Node> nodes = new();
        static readonly Dictionary<Node, Node> lastChild = new();
        static float previousY;

        static ProjectTreeLines()
        {
            EditorApplication.projectWindowItemOnGUI += Draw;
            EditorApplication.projectChanged += Reset;
        }

        static void Reset()
        {
            nodes.Clear();
            lastChild.Clear();
            EditorApplication.RepaintProjectWindow();
        }

        static Node GetNode(string guid)
        {
            if (string.IsNullOrEmpty(guid))
                return null;
            if (nodes.TryGetValue(guid, out var node))
                return node;

            string path = AssetDatabase.GUIDToAssetPath(guid);
            int slash = path.LastIndexOf('/');
            node = new Node();
            nodes.Add(guid, node);
            if (slash > 0)
                node.Parent = GetNode(AssetDatabase.AssetPathToGUID(path.Substring(0, slash)));
            return node;
        }

        static void Draw(string guid, Rect row)
        {
            if (Event.current.type != EventType.Repaint || row.height > 20f)
                return;

            // Animated rows can overlap or restart in a clipped coordinate space.
            // Only reset sibling discovery, never the ancestry used for drawing.
            if (row.y <= previousY)
                lastChild.Clear();
            previousY = row.y;

            Node node = GetNode(guid);
            if (node?.Parent == null)
                return;

            if (lastChild.TryGetValue(node.Parent, out var previous) &&
                previous != node && !previous.HasNextSibling)
            {
                previous.HasNextSibling = true;
                EditorApplication.RepaintProjectWindow();
            }
            lastChild[node.Parent] = node;

            float x = row.x - Indent - FoldoutCenter;
            if (x < 0f)
                return;

            // Let Unity move and clip these row-local strokes with the foldout.
            Color color = EditorGUIUtility.isProSkin ? Color.white : Color.gray;
            float height = node.HasNextSibling ? row.height : row.height / 2f + 1f;
            EditorGUI.DrawRect(new Rect(x, row.y, 1f, height), color);
            EditorGUI.DrawRect(new Rect(x, row.center.y, 8f, 1f), color);

            for (Node parent = node.Parent; parent != null; parent = parent.Parent)
            {
                x -= Indent;
                if (x < 0f)
                    break;
                if (parent.HasNextSibling)
                    EditorGUI.DrawRect(new Rect(x, row.y, 1f, row.height), color);
            }
        }
    }
}
