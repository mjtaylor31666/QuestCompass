using System;
using System.Collections.Generic;
using Dalamud.Configuration;

namespace QuestCompass;

[Serializable]
public sealed class QueueConfiguration : IPluginConfiguration
{
    public int Version { get; set; } = 1;
    public bool IncludeAetherCurrentQuests { get; set; } = true;
    public bool IncludeCraftingGatheringQuests { get; set; } = true;
    public bool SmartQueueMode { get; set; } = true;
    public bool OnlyWigglySupportedQuests { get; set; } = false;
    public bool CurrentJobOnly { get; set; } = false;
    public Dictionary<ulong, List<uint>> Queues { get; set; } = new();

    public Dictionary<ulong, Dictionary<uint, string>> SkippedQuests { get; set; } = new();

    // v0.8's strict setting could hide every quest on builds with inaccessible
    // scripts. Move old configurations to the approved Smart default once.
    internal bool Upgrade()
    {
        if (Version >= 2) return false;
        Version = 2;
        SmartQueueMode = true;
        OnlyWigglySupportedQuests = false;
        return true;
    }

    internal QuestSkipList SkipsForCharacter(ulong contentId)
    {
        SkippedQuests ??= new();
        if (!SkippedQuests.TryGetValue(contentId, out var reasons) || reasons == null)
            SkippedQuests[contentId] = reasons = new();
        return new QuestSkipList(reasons);
    }

    public QuestQueue ForCharacter(ulong contentId)
    {
        Queues ??= new();
        if (!Queues.TryGetValue(contentId, out var ids) || ids == null)
        {
            ids = new();
            Queues[contentId] = ids;
        }
        return new QuestQueue(ids);
    }
}
