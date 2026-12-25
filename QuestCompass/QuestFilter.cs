using System;

namespace QuestCompass;

[Flags]
internal enum QuestKind
{
    None = 0,
    AetherCurrent = 1,
    CraftingGathering = 2,
}

internal static class QuestFilter
{
    // A mixed or all-class category is not a crafting/gathering-only requirement.
    public static bool IsTradeOnlyCategory(bool allowsTrade, bool allowsOtherJobs)
        => allowsTrade && !allowsOtherJobs;

    public static QuestKind DisabledKinds(QuestKind kinds, bool includeAetherCurrent, bool includeCraftingGathering)
    {
        var disabled = QuestKind.None;
        if (!includeAetherCurrent) disabled |= kinds & QuestKind.AetherCurrent;
        if (!includeCraftingGathering) disabled |= kinds & QuestKind.CraftingGathering;
        return disabled;
    }
}
