using System;
using System.Collections.Generic;
using System.Linq;

namespace QuestCompass;

/// <summary>Skip markers are separate from the saved ordered quest list.</summary>
internal sealed class QuestSkipList
{
    private readonly Dictionary<uint, string> reasons;
    public QuestSkipList(Dictionary<uint, string> reasons) => this.reasons = reasons;
    public int Count => reasons.Count;
    public bool Contains(uint id) => reasons.ContainsKey(id);
    public string Reason(uint id) => reasons.TryGetValue(id, out var reason) ? reason : "";
    public bool Mark(uint id, string reason) => id != 0 && reasons.TryAdd(id, reason);
    public bool Retry(uint id) => reasons.Remove(id);
    public bool RetryAll()
    {
        if (reasons.Count == 0) return false;
        reasons.Clear();
        return true;
    }
    public bool Prune(Func<uint, bool> remove)
    {
        bool changed = false;
        foreach (var id in reasons.Keys.Where(remove).ToArray())
            changed |= reasons.Remove(id);
        return changed;
    }
}
