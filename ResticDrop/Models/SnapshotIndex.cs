using System;
using System.Collections.Generic;

namespace ResticDrop.Models
{
    /// <summary>
    /// One snapshot's paths, indexed by parent directory.
    ///
    /// A file manager shows one directory at a time. Building the index once
    /// from a single restic ls pass means every later navigation is a dictionary
    /// lookup with no further call to restic.
    /// </summary>
    public class SnapshotIndex
    {
        private readonly Dictionary<string, List<FileNode>> _children =
            new Dictionary<string, List<FileNode>>(StringComparer.OrdinalIgnoreCase);

        private readonly Dictionary<string, FileNode> _byPath =
            new Dictionary<string, FileNode>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The path shown when a snapshot first opens.</summary>
        public const string Root = "/";

        public int Count { get { return _byPath.Count; } }

        public void Add(FileNode node)
        {
            if (node == null || string.IsNullOrEmpty(node.Path)) return;

            _byPath[node.Path] = node;

            var parent = ParentOf(node.Path);
            List<FileNode> siblings;
            if (!_children.TryGetValue(parent, out siblings))
            {
                siblings = new List<FileNode>();
                _children[parent] = siblings;
            }
            siblings.Add(node);
        }

        /// <summary>
        /// Directories first, then files, each group by name. Explorer orders
        /// the same way and the eye expects it.
        /// </summary>
        public void Sort()
        {
            foreach (var pair in _children)
            {
                pair.Value.Sort(Compare);
            }
        }

        private static int Compare(FileNode a, FileNode b)
        {
            if (a.IsDirectory != b.IsDirectory) return a.IsDirectory ? -1 : 1;
            return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
        }

        public List<FileNode> Children(string path)
        {
            List<FileNode> list;
            return _children.TryGetValue(Normalize(path), out list) ? list : new List<FileNode>();
        }

        public bool Has(string path)
        {
            return _children.ContainsKey(Normalize(path));
        }

        public FileNode Node(string path)
        {
            FileNode n;
            return _byPath.TryGetValue(Normalize(path), out n) ? n : null;
        }

        public static string Normalize(string path)
        {
            if (string.IsNullOrEmpty(path)) return Root;
            var p = path.Replace('\\', '/');
            if (p.Length > 1) p = p.TrimEnd('/');
            return p.StartsWith("/") ? p : "/" + p;
        }

        public static string ParentOf(string path)
        {
            var p = Normalize(path);
            if (p == Root) return Root;

            var slash = p.LastIndexOf('/');
            if (slash <= 0) return Root;
            return p.Substring(0, slash);
        }

        public static string LeafOf(string path)
        {
            var p = Normalize(path);
            if (p == Root) return Root;

            var slash = p.LastIndexOf('/');
            return slash >= 0 ? p.Substring(slash + 1) : p;
        }
    }
}
