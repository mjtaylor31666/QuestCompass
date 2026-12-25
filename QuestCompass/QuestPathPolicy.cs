using System;
using System.Collections.Generic;
using System.Linq;

namespace QuestCompass;

internal enum PathSupport { Unknown, Unsupported, Supported }
internal sealed record QuestPathStep(string Interaction, bool Disabled = false);
internal sealed record QuestPathSequence(int Sequence, IReadOnlyList<QuestPathStep> Steps);

internal static class QuestPathPolicy
{
    // Only known scripted interactions qualify; an unfamiliar interaction from a
    // newer engine is unverified. Duty, solo-duty, and manual-progress steps
    // cannot be certified as unattended by inspecting the shipped path alone.
    private static readonly HashSet<string> Scripted = new(StringComparer.Ordinal)
    {
        "None", "Interact", "WalkTo", "AttuneAethernetShard", "AttuneAetheryte",
        "RegisterFreeOrFavoredAetheryte", "AttuneAetherCurrent", "Combat",
        "UseItem", "EquipItem", "PurchaseItem", "EquipRecommended", "Say", "Emote",
        "Action", "StatusOff", "WaitForObjectAtPosition", "Jump", "Dive", "Craft",
        "Gather", "Snipe", "SwitchClass", "UnlockTaxiStand", "AcceptQuest", "CompleteQuest",
    };
    private static readonly HashSet<string> Manual = new(StringComparer.Ordinal)
    {
        "Instruction", "WaitForManualProgress", "Duty", "SinglePlayerDuty",
    };

    public static PathSupport Classify(bool disabled, IReadOnlyList<QuestPathSequence> sequences, bool instant)
    {
        if (disabled || sequences.Count == 0 ||
            sequences.Any(s => s.Sequence is < 0 or > 255 || s.Steps.Count == 0) ||
            sequences.Select(s => s.Sequence).Distinct().Count() != sequences.Count)
            return PathSupport.Unsupported;

        var start = sequences.FirstOrDefault(s => s.Sequence == 0);
        if (start == null || !start.Steps.Any(s => s.Interaction == "AcceptQuest"))
            return PathSupport.Unsupported;

        if (instant)
        {
            if (sequences.Count != 1) return PathSupport.Unsupported;
        }
        else
        {
            var finish = sequences.FirstOrDefault(s => s.Sequence == 255);
            if (finish == null || !finish.Steps.Any(s => s.Interaction == "CompleteQuest"))
                return PathSupport.Unsupported;
            int last = sequences.Where(s => s.Sequence != 255).Max(s => s.Sequence);
            if (sequences.Count != last + 2) return PathSupport.Unsupported;
        }

        var steps = sequences.SelectMany(s => s.Steps).ToArray();
        if (steps.Any(s => s.Disabled || Manual.Contains(s.Interaction))) return PathSupport.Unsupported;
        return steps.All(s => Scripted.Contains(s.Interaction)) ? PathSupport.Supported : PathSupport.Unknown;
    }

    public static bool PassesFilter(bool onlySupported, PathSupport support)
        => !onlySupported || support == PathSupport.Supported;
}
