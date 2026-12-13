using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;

namespace Whiteboard.Core.Models
{
    [DataContract]
    public sealed class MindNode
    {
        [DataMember(Order = 0)] public string Id { get; set; } = Guid.NewGuid().ToString("N");
        [DataMember(Order = 1, EmitDefaultValue = false)] public string ParentId { get; set; }
        [DataMember(Order = 2)] public string Text { get; set; }
        [DataMember(Order = 3, EmitDefaultValue = false)] public string PictureId { get; set; }
        [DataMember(Order = 4, EmitDefaultValue = false)] public bool Collapsed { get; set; }
        public MindNode Clone() => (MindNode)MemberwiseClone();
    }

    public enum MindLayout { Right, Down, Left }
    public enum MindDrop { Child, Before, After }

    [DataContract]
    public sealed class BoardMindMap
    {
        public const int MaximumNodes = 160;
        public const int MaximumLevels = 12;
        public const int MaximumText = 80;
        // Sibling order is the order in this flat list. IDs are local to the map.
        [DataMember(Order = 0)] public List<MindNode> Nodes { get; set; } = new List<MindNode>();
        [DataMember(Order = 1)] public MindLayout Layout { get; set; }
        [DataMember(Order = 2)] public int Theme { get; set; }

        public MindNode Root => Nodes.Single(n => n.ParentId == null);
        public MindNode Find(string id) => Nodes.FirstOrDefault(n => n.Id == id);
        public IEnumerable<MindNode> Children(string id) => Nodes.Where(n => n.ParentId == id);
        public BoardMindMap Clone() => new BoardMindMap { Layout = Layout, Theme = Theme, Nodes = Nodes.Select(n => n.Clone()).ToList() };

        public static BoardMindMap Create()
        {
            var map = new BoardMindMap();
            var root = new MindNode { Text = "中心主题" };
            map.Nodes.Add(root);
            for (int i = 1; i <= 3; i++) map.Nodes.Add(new MindNode { ParentId = root.Id, Text = "分支 " + i });
            return map;
        }

        public void Validate()
        {
            if (Nodes == null || Nodes.Count < 1 || Nodes.Count > MaximumNodes || !Enum.IsDefined(typeof(MindLayout), Layout) || Theme < 0 || Theme > 3)
                throw new InvalidOperationException("导图布局、主题或节点数无效。每张导图最多 160 个节点。");
            var byId = new Dictionary<string, MindNode>();
            foreach (var node in Nodes)
            {
                if (node == null || string.IsNullOrWhiteSpace(node.Id) || node.Id.Length > 64 || byId.ContainsKey(node.Id) ||
                    string.IsNullOrWhiteSpace(node.Text) || node.Text.Length > MaximumText || node.Text.Any(char.IsControl))
                    throw new InvalidOperationException("节点标识或文字无效。主题需填写 1 至 80 个字符。");
                byId.Add(node.Id, node);
            }
            if (Nodes.Count(n => n.ParentId == null) != 1) throw new InvalidOperationException("导图必须有且仅有一个中心主题。");
            foreach (var node in Nodes)
            {
                var current = node;
                for (int level = 1; current.ParentId != null; level++)
                {
                    if (level >= MaximumLevels || !byId.TryGetValue(current.ParentId, out current))
                        throw new InvalidOperationException("导图分支不能成环或断开，最多支持 12 层。");
                }
            }
        }

        public IEnumerable<MindNode> BreadthFirst(MindNode start)
        {
            var queue = new Queue<MindNode>();
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                var node = queue.Dequeue();
                yield return node;
                foreach (var child in Children(node.Id)) queue.Enqueue(child);
            }
        }

        public HashSet<string> InitiallyVisible()
        {
            var visible = new HashSet<string> { Root.Id };
            foreach (var node in BreadthFirst(Root))
                if (!node.Collapsed && visible.Contains(node.Id)) visible.UnionWith(Children(node.Id).Select(c => c.Id));
            return visible;
        }

        public MindNode Add(string id, bool child)
        {
            var anchor = Find(id);
            if (anchor == null || !child && anchor.ParentId == null) throw new InvalidOperationException("中心主题没有同级节点，请添加子级。");
            var next = new MindNode { ParentId = child ? id : anchor.ParentId, Text = "新主题" };
            Nodes.Insert(child ? Nodes.Count : Nodes.IndexOf(anchor) + 1, next);
            try { Validate(); }
            catch { Nodes.Remove(next); throw; }
            if (child) anchor.Collapsed = false;
            return next;
        }

        public string RemoveBranch(string id)
        {
            var node = Find(id);
            if (node?.ParentId == null) throw new InvalidOperationException("不能删除中心主题。");
            var ids = new HashSet<string>(BreadthFirst(node).Select(n => n.Id));
            Nodes.RemoveAll(n => ids.Contains(n.Id));
            if (!Children(node.ParentId).Any()) Find(node.ParentId).Collapsed = false;
            return node.ParentId;
        }

        public void Move(string id, string targetId, MindDrop drop)
        {
            var node = Find(id);
            var target = Find(targetId);
            if (node?.ParentId == null || target == null || target.ParentId == null && drop != MindDrop.Child ||
                BreadthFirst(node).Any(n => n == target)) throw new InvalidOperationException("无法移动到自身或下级分支，中心主题不能移动。");
            int oldIndex = Nodes.IndexOf(node);
            string oldParent = node.ParentId;
            Nodes.RemoveAt(oldIndex);
            node.ParentId = drop == MindDrop.Child ? target.Id : target.ParentId;
            Nodes.Insert(drop == MindDrop.Child ? Nodes.Count : Nodes.IndexOf(target) + (drop == MindDrop.After ? 1 : 0), node);
            try { Validate(); }
            catch
            {
                Nodes.Remove(node);
                node.ParentId = oldParent;
                Nodes.Insert(oldIndex, node);
                throw;
            }
            Find(node.ParentId).Collapsed = false;
            if (!Children(oldParent).Any()) Find(oldParent).Collapsed = false;
        }
    }
}
