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
            public Node LastChild;
            public string Name;
            public bool IsFolder;
            public bool HasNextSibling => Parent != null && Parent.LastChild != this;

            public void AddChild(Node child)
            {
                // The Project browser lists folders before files.
                if (LastChild == null || (LastChild.IsFolder != child.IsFolder
                    ? LastChild.IsFolder
                    : EditorUtility.NaturalCompare(LastChild.Name, child.Name) <= 0))
                    LastChild = child;
            }
        }

        static readonly Dictionary<int, Node> nodes = new();
        static bool indexed;

        static ProjectTreeLines()
        {
            EditorApplication.projectWindowItemInstanceOnGUI += Draw;
            EditorApplication.projectChanged += Reset;
        }

        static void Reset()
        {
            nodes.Clear();
            indexed = false;
            EditorApplication.RepaintProjectWindow();
        }

        // Walk in tree order once per project change. Direct Find calls lack
        // folder depth, and sprite rows share the GUID of their texture.
        static void IndexAssets()
        {
            var tree = new HierarchyIterator(HierarchyType.Assets, false);
            var levels = new List<Node> { new Node() };
            while (tree.Next(null))
            {
                int depth = tree.depth + 1;
                if (depth <= 0)
                    continue;
                while (levels.Count > depth + 1)
                    levels.RemoveAt(levels.Count - 1);

                var node = new Node
                {
                    Parent = levels[depth - 1],
                    Name = tree.name,
                    IsFolder = tree.isFolder
                };
                node.Parent.AddChild(node);
                if (levels.Count > depth)
                    levels[depth] = node;
                else
                    levels.Add(node);
                nodes[tree.entityId] = node;
            }
            indexed = true;
        }

        static void Draw(int instanceId, Rect row)
        {
            if (Event.current.type != EventType.Repaint || row.height > 20f)
                return;

            if (!indexed)
                IndexAssets();
            if (!nodes.TryGetValue(instanceId, out var node) || node.Parent == null)
                return;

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
