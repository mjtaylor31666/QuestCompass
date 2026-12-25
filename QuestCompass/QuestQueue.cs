using System;
using System.Collections.Generic;

namespace QuestCompass;

/// <summary>An ordered set of quest sheet row IDs backed by a character's saved list.</summary>
public sealed class QuestQueue
{
    private readonly List<uint> items;
    private readonly HashSet<uint> membership = new();

    public QuestQueue(List<uint> items)
    {
        this.items = items;
        items.RemoveAll(id => id == 0 || !membership.Add(id));
    }

    public IReadOnlyList<uint> Items => items;
    public int Count => items.Count;
    public bool Contains(uint id) => membership.Contains(id);

    public bool SetQueued(uint id, bool queued)
    {
        if (!queued)
        {
            if (!membership.Remove(id)) return false;
            items.Remove(id);
            return true;
        }
        if (id == 0 || !membership.Add(id)) return false;
        items.Add(id);
        return true;
    }

    // Place all currently shown quests at the front in the provided priority order.
    // Preserve other saved quests (such as accepted ones) in their previous order.
    public bool QueueAll(IEnumerable<uint> rankedIds)
    {
        var seen = new HashSet<uint>();
        var ranked = new List<uint>();
        foreach (var id in rankedIds)
            if (id != 0 && seen.Add(id)) ranked.Add(id);
        if (ranked.Count == 0) return false;

        foreach (var id in items)
            if (seen.Add(id)) ranked.Add(id);
        if (items.Count == ranked.Count)
        {
            bool identical = true;
            for (int i = 0; i < items.Count; i++)
                if (items[i] != ranked[i]) { identical = false; break; }
            if (identical) return false;
        }
        items.Clear();
        items.AddRange(ranked);
        membership.Clear();
        membership.UnionWith(ranked);
        return true;
    }

    public bool Move(uint id, int direction, Func<uint, bool>? included = null)
    {
        if (direction != -1 && direction != 1) return false;
        int current = items.IndexOf(id);
        if (current < 0 || (included != null && !included(id))) return false;
        int target = current + direction;
        while (target >= 0 && target < items.Count && included != null && !included(items[target]))
            target += direction;
        if (target < 0 || target >= items.Count) return false;
        (items[current], items[target]) = (items[target], items[current]);
        return true;
    }

    public bool RemoveWhere(Predicate<uint> predicate)
    {
        return items.RemoveAll(id =>
        {
            if (!predicate(id)) return false;
            membership.Remove(id);
            return true;
        }) > 0;
    }
}
