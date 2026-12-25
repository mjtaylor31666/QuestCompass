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
    public bool OnlyWigglySupportedQuests { get; set; } = false;
    public bool CurrentJobOnly { get; set; } = false;
    public Dictionary<ulong, List<uint>> Queues { get; set; } = new();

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
