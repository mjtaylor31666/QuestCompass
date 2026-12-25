using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Bindings.ImGui;
using Lumina.Excel.Sheets;

namespace QuestCompass;

/// <summary>Reads the installed game's reward sheets on demand, not external quest sites.</summary>
internal sealed class QuestRewardTooltip
{
    private readonly Dictionary<uint, string> cache = new();
    private Dictionary<uint, string>? duties;
    private HashSet<uint>? aetherQuests;

    public void DrawIfHovered(uint rowId, string name)
    {
        if (!ImGui.IsItemHovered()) return;
        if (!cache.TryGetValue(rowId, out var description))
        {
            try { description = Build(rowId); }
            catch (Exception e)
            {
                Plugin.Log.Warning(e, "Could not read rewards for quest {Id}", rowId);
                description = "Reward details could not be read. Check the in-game journal.";
            }
            cache[rowId] = description;
        }

        ImGui.BeginTooltip();
        try
        {
            ImGui.PushTextWrapPos(ImGui.GetFontSize() * 36);
            try
            {
                ImGui.TextUnformatted(name);
                ImGui.Separator();
                ImGui.TextUnformatted(description);
            }
            finally { ImGui.PopTextWrapPos(); }
        }
        finally { ImGui.EndTooltip(); }
    }

    private string Build(uint rowId)
    {
        var data = Plugin.Data;
        if (!data.GetExcelSheet<Quest>().TryGetRow(rowId, out var q))
            return "Quest reward data not found.";

        var rewards = new List<string>();
        var choices = new List<string>();
        var unlocks = new List<string>();

        if (q.GilReward > 0) rewards.Add($"{q.GilReward:N0} gil");
        if (q.ExpFactor > 0)
        {
            // The sheet stores a factor, not an exact award. Level sync and
            // quest-specific modifiers can change the actual amount.
            var level = (uint)q.ClassJobLevel.First();
            if (data.GetExcelSheet<ParamGrow>().TryGetRow(level, out var growth))
            {
                decimal xp = (decimal)q.ExpFactor * (decimal)growth.ScaledQuestXP *
                             (decimal)growth.QuestExpModifier / 100m;
                if (xp > 0)
                    rewards.Add($"About {Math.Floor(xp):N0} base EXP (may vary with level/sync)");
                else rewards.Add("Experience (amount varies)");
            }
            else rewards.Add("Experience (amount varies)");
        }

        void AddItem(List<string> target, uint itemId, long count, string suffix = "")
        {
            if (itemId == 0 || count <= 0) return;
            var name = data.GetExcelSheet<Item>().TryGetRow(itemId, out var item)
                ? item.Name.ExtractText() : "";
            if (string.IsNullOrWhiteSpace(name)) name = $"Item #{itemId}";
            target.Add($"{count:N0} × {name}{suffix}");
        }

        AddItem(rewards, q.CurrencyReward.RowId, q.CurrencyRewardCount);
        for (int i = 0; i < q.Reward.Count; i++)
        {
            uint id = q.Reward[i].RowId;
            if (id == 0) continue;
            // The Reward reference is conditional: only types 1, 3 and 5
            // represent Item rows. Never interpret job/rank reward IDs as items.
            switch (q.ItemRewardType)
            {
                case 1:
                case 3:
                case 5:
                    AddItem(rewards, id, q.ItemCountReward[i]);
                    break;
                case 6:
                    if (data.GetSubrowExcelSheet<QuestClassJobReward>().TryGetRow(id, out var jobs))
                    {
                        foreach (var job in jobs)
                        {
                            var jobRewards = new List<string>();
                            for (int j = 0; j < job.RewardItem.Count; j++)
                                AddItem(jobRewards, job.RewardItem[j].RowId, job.RewardAmount[j]);
                            if (jobRewards.Count == 0) continue;
                            string category = job.ClassJobCategory.RowId != 0
                                ? job.ClassJobCategory.Value.Name.ExtractText() : "Job-dependent";
                            rewards.Add(category + " rewards: " + string.Join(", ", jobRewards));
                        }
                    }
                    break;
                case 7:
                    if (data.GetExcelSheet<BeastRankBonus>().TryGetRow(id, out var rank))
                    {
                        if (data.GetExcelSheet<Item>().TryGetRow(rank.Item.RowId, out var item))
                            rewards.Add($"{item.Name.ExtractText()} (quantity depends on society rank)");
                    }
                    break;
                default:
                    rewards.Add("Additional reward (see in-game quest journal)");
                    break;
            }
        }
        for (int i = 0; i < q.OptionalItemReward.Count; i++)
            AddItem(choices, q.OptionalItemReward[i].RowId, q.OptionalItemCountReward[i],
                q.OptionalItemIsHQReward[i] ? " (HQ)" : "");

        if (q.TomestoneCountReward > 0)
            rewards.Add($"{q.TomestoneCountReward:N0} tomestones (type may vary)");
        if (q.ReputationReward > 0)
            rewards.Add($"{q.ReputationReward:N0} society reputation");

        void AddUnlock(string kind, string name)
        {
            if (!string.IsNullOrWhiteSpace(name)) unlocks.Add($"{kind}: {name}");
        }

        if (q.EmoteReward.RowId != 0) AddUnlock("Emote", q.EmoteReward.Value.Name.ExtractText());
        if (q.ActionReward.RowId != 0) AddUnlock("Action", q.ActionReward.Value.Name.ExtractText());
        foreach (var action in q.GeneralActionReward)
            if (action.RowId != 0) AddUnlock("General action", action.Value.Name.ExtractText());
        if (q.ClassJobUnlock.RowId != 0) AddUnlock("Class/job", q.ClassJobUnlock.Value.Name.ExtractText());

        if (q.InstanceContentUnlock.RowId != 0)
        {
            duties ??= data.GetExcelSheet<ContentFinderCondition>()
                .Where(d => d.ContentLinkType == 1 && d.Content.RowId != 0 && !d.Name.IsEmpty)
                .GroupBy(d => d.Content.RowId)
                .ToDictionary(g => g.Key, g => g.First().Name.ExtractText());
            unlocks.Add(duties.TryGetValue(q.InstanceContentUnlock.RowId, out var duty)
                ? $"Duty: {duty}" : "Unlocks a duty");
        }

        aetherQuests ??= data.GetExcelSheet<AetherCurrent>()
            .Select(a => a.Quest.RowId).Where(id => id != 0).ToHashSet();
        if (aetherQuests.Contains(rowId)) unlocks.Add("Aether current");

        foreach (var other in new[] { q.OtherReward, q.QuestRewardOtherDisplay })
            if (other.RowId != 0)
                AddUnlock("Other reward", other.Value.Name.ExtractText());

        if (q.EventIconType.RowId == 3) unlocks.Add("Main story progression");
        if (q.EventIconType.RowId == 8 && unlocks.Count == 0)
            unlocks.Add("Feature unlock (see journal for details)");

        var sections = new List<string>();
        if (rewards.Count > 0) sections.Add("Rewards\n• " + string.Join("\n• ", rewards.Distinct()));
        if (choices.Count > 0) sections.Add("Choose one reward\n• " + string.Join("\n• ", choices.Distinct()));
        if (unlocks.Count > 0) sections.Add("Unlocks / progression\n• " + string.Join("\n• ", unlocks.Distinct()));
        if (sections.Count == 0)
            return "No explicit rewards listed in the game sheet. Check the quest journal for scripted or hidden rewards.";
        return string.Join("\n\n", sections) +
               "\n\nSome scripted or conditional rewards may not be listed.";
    }
}
