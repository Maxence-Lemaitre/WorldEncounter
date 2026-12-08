using System;
using System.Collections.Generic;

namespace WorldEncounter.Characters
{
    public readonly struct Prerequisite
    {
        public readonly string NodeId;
        public readonly int Rank;

        public Prerequisite(string nodeId, int rank)
        {
            NodeId = nodeId;
            Rank = Math.Max(1, rank);
        }
    }

    public sealed class SkillNodeRules
    {
        public readonly string Id;
        public readonly int Cost;
        public readonly Prerequisite[] Prerequisites;
        public readonly bool AnyPrerequisite;
        public readonly Benefits[] Ranks;

        public SkillNodeRules(string id, int cost, Prerequisite[] prerequisites, bool anyPrerequisite, Benefits[] ranks)
        {
            Id = id;
            Cost = Math.Max(1, cost);
            Prerequisites = prerequisites;
            AnyPrerequisite = anyPrerequisite;
            Ranks = ranks;
        }
    }

    public sealed class SkillTreeState
    {
        private readonly IReadOnlyDictionary<string, SkillNodeRules> nodes;
        private readonly Dictionary<string, int> ranks = new Dictionary<string, int>();
        private readonly Action<IReadOnlyList<string>, IReadOnlyDictionary<string, Benefits>> publish;
        public int Points { get; private set; }
        public event Action<string, int> SkillNodeChanged;
        public event Action<int> PointsChanged;

        public SkillTreeState(IReadOnlyDictionary<string, SkillNodeRules> nodes, int points,
            Action<IReadOnlyList<string>, IReadOnlyDictionary<string, Benefits>> publish)
        {
            this.nodes = nodes;
            Points = Math.Max(0, points);
            this.publish = publish;
        }

        public int Rank(string id) => !string.IsNullOrEmpty(id) && ranks.TryGetValue(id, out int rank) ? rank : 0;

        public void AddPoints(int points)
        {
            if (points <= 0) return;
            Points = (int)Math.Min(int.MaxValue, (long)Points + points);
            PointsChanged?.Invoke(Points);
        }

        public Result CanUnlock(string id)
        {
            if (string.IsNullOrEmpty(id) || !nodes.TryGetValue(id, out SkillNodeRules node)) return Result.Invalid;
            if (Rank(id) >= node.Ranks.Length) return Result.MaxRank;
            if (!MeetsPrerequisites(node)) return Result.Requirements;
            return Points < node.Cost ? Result.InsufficientPoints : Result.Success;
        }

        public Result Unlock(string id)
        {
            Result check = CanUnlock(id);
            if (check != Result.Success) return check;
            Points -= nodes[id].Cost;
            ApplyRank(nodes[id]);
            PointsChanged?.Invoke(Points);
            return Result.Success;
        }

        public Result RefundRank(string id)
        {
            int rank = Rank(id);
            if (rank == 0) return Result.Empty;
            foreach (KeyValuePair<string, SkillNodeRules> pair in nodes)
                if (pair.Key != id && Rank(pair.Key) > 0 && !MeetsPrerequisites(pair.Value, id, rank - 1))
                    return Result.DependentNode;

            ranks[id] = rank - 1;
            Points = (int)Math.Min(int.MaxValue, (long)Points + nodes[id].Cost);
            publish(new[] { Source(id, rank) }, new Dictionary<string, Benefits>());
            SkillNodeChanged?.Invoke(id, rank - 1);
            PointsChanged?.Invoke(Points);
            return Result.Success;
        }

        public void RefundAll()
        {
            var sources = new List<string>();
            var changed = new List<string>();
            long points = Points;
            foreach (KeyValuePair<string, int> pair in ranks)
            {
                if (pair.Value == 0) continue;
                changed.Add(pair.Key);
                points += (long)pair.Value * nodes[pair.Key].Cost;
                for (int rank = 1; rank <= pair.Value; rank++) sources.Add(Source(pair.Key, rank));
            }
            if (changed.Count == 0) return;

            ranks.Clear();
            Points = (int)Math.Min(int.MaxValue, points);
            publish(sources, new Dictionary<string, Benefits>());
            foreach (string id in changed) SkillNodeChanged?.Invoke(id, 0);
            PointsChanged?.Invoke(Points);
        }

        public bool RestoreRank(string id)
        {
            if (string.IsNullOrEmpty(id) || !nodes.TryGetValue(id, out SkillNodeRules node) ||
                Rank(id) >= node.Ranks.Length || !MeetsPrerequisites(node)) return false;
            ApplyRank(node);
            return true;
        }

        private bool MeetsPrerequisites(SkillNodeRules node, string changed = null, int changedRank = 0)
        {
            if (node.Prerequisites.Length == 0) return true;
            foreach (Prerequisite prerequisite in node.Prerequisites)
            {
                int rank = prerequisite.NodeId == changed ? changedRank : Rank(prerequisite.NodeId);
                bool met = rank >= prerequisite.Rank;
                if (met == node.AnyPrerequisite) return met;
            }
            return !node.AnyPrerequisite;
        }

        private void ApplyRank(SkillNodeRules node)
        {
            int rank = Rank(node.Id) + 1;
            ranks[node.Id] = rank;
            publish(Array.Empty<string>(), new Dictionary<string, Benefits> { { Source(node.Id, rank), node.Ranks[rank - 1] } });
            SkillNodeChanged?.Invoke(node.Id, rank);
        }

        private static string Source(string id, int rank) => "skill/" + id + "/" + rank;
    }
}
