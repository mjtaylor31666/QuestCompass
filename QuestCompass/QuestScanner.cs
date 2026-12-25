using System;
using System.Collections.Generic;
using System.Linq;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Lumina.Excel.Sheets;

namespace QuestCompass;

public sealed record Entry(ushort Id, uint RowId, string Name, int Level, string Job, int Score, string Why);

public sealed class QuestScanner
{
    private const uint IconMsq = 3, IconFeature = 8;

    private readonly WigglyBridge bridge;
    private readonly List<Quest> quests;
    private readonly Dictionary<uint, List<uint>> children = new();
    private readonly Dictionary<uint, int> downstream = new();
    private readonly HashSet<uint> aether;
    private readonly HashSet<uint> craftingGathering = new();
    private readonly Dictionary<uint, string> jobUnlocks = new();

    public QuestScanner(WigglyBridge bridge)
    {
        this.bridge = bridge;
        quests = Plugin.Data.GetExcelSheet<Quest>()
            .Where(q => !q.Name.IsEmpty && q.IssuerStart.RowId != 0)
            .ToList();

        foreach (var q in quests)
            foreach (var prev in q.PreviousQuest.Where(p => p.RowId != 0))
            {
                if (!children.TryGetValue(prev.RowId, out var list))
                    children[prev.RowId] = list = new();
                list.Add(q.RowId);
            }

        aether = Plugin.Data.GetExcelSheet<AetherCurrent>()
            .Select(a => a.Quest.RowId).Where(id => id != 0).ToHashSet();

        foreach (var job in Plugin.Data.GetExcelSheet<ClassJob>())
            if (job.UnlockQuest.RowId != 0)
                jobUnlocks[job.UnlockQuest.RowId] = job.Name.ExtractText();

        // Job flags on ClassJobCategory use English abbreviations, regardless
        // of the player's client language. DohDolJobIndex is -1 for battle jobs.
        var jobs = Plugin.Data.GetExcelSheet<ClassJob>(Dalamud.Game.ClientLanguage.English)
            .Where(j => j.RowId != 0 && !j.Abbreviation.IsEmpty).ToArray();
        var tradeJobs = jobs.Where(j => j.DohDolJobIndex >= 0).Select(j => j.RowId).ToHashSet();
        var tradeUnlockQuests = jobs.Where(j => tradeJobs.Contains(j.RowId) && j.UnlockQuest.RowId != 0)
            .Select(j => j.UnlockQuest.RowId).ToHashSet();
        var jobFlags = jobs.Select(j => (IsTrade: tradeJobs.Contains(j.RowId),
            Property: typeof(ClassJobCategory).GetProperty(j.Abbreviation.ExtractText()))).ToArray();

        var tradeCategories = new HashSet<uint>();
        foreach (var category in Plugin.Data.GetExcelSheet<ClassJobCategory>())
        {
            bool allowsTrade = false, allowsOther = false;
            foreach (var flag in jobFlags)
            {
                if (flag.Property?.GetValue(category) is not true) continue;
                if (flag.IsTrade) allowsTrade = true;
                else allowsOther = true;
            }
            if (QuestFilter.IsTradeOnlyCategory(allowsTrade, allowsOther))
                tradeCategories.Add(category.RowId);
        }

        // Identify explicit DoH/DoL requirements, guild/class unlocks and
        // dedicated class-supply/custom-delivery quests even if available
        // to inspect or accept on another class. Do not exclude all-job quests
        // merely because a crafter/gatherer could also complete them.
        foreach (var quest in quests)
        {
            if (tradeCategories.Contains(quest.ClassJobCategory0.RowId) ||
                tradeCategories.Contains(quest.ClassJobCategory1.RowId) ||
                tradeJobs.Contains(quest.ClassJobRequired.RowId) ||
                tradeJobs.Contains(quest.ClassJobUnlock.RowId) ||
                tradeUnlockQuests.Contains(quest.RowId) ||
                quest.QuestClassJobSupply.RowId != 0 ||
                quest.SatisfactionNpc.RowId != 0)
                craftingGathering.Add(quest.RowId);
        }
    }

    /// <summary>Uses the same AetherCurrent sheet mapping as quest prioritization.</summary>
    public bool IsAetherCurrentQuest(uint rowId) => aether.Contains(rowId);

    public bool IsCraftingGatheringQuest(uint rowId) => craftingGathering.Contains(rowId);

    internal QuestKind GetQuestKinds(uint rowId)
    {
        var kinds = QuestKind.None;
        if (IsAetherCurrentQuest(rowId)) kinds |= QuestKind.AetherCurrent;
        if (IsCraftingGatheringQuest(rowId)) kinds |= QuestKind.CraftingGathering;
        return kinds;
    }

    /// <summary>Number of MSQ and blue quests further down this quest's chain.</summary>
    private int Downstream(uint rowId, Dictionary<uint, uint> icons)
    {
        if (downstream.TryGetValue(rowId, out var cached)) return cached;

        var seen = new HashSet<uint>();
        var stack = new Stack<uint>();
        stack.Push(rowId);
        while (stack.Count > 0)
        {
            if (!children.TryGetValue(stack.Pop(), out var next)) continue;
            foreach (var child in next)
                if (seen.Add(child)) stack.Push(child);
        }

        return downstream[rowId] = seen.Count(id => icons.TryGetValue(id, out var i) && i is IconMsq or IconFeature);
    }

    public unsafe List<Entry> Scan()
    {
        bridge.Probe();
        var player = PlayerState.Instance();
        var icons = quests.ToDictionary(q => q.RowId, q => q.EventIconType.RowId);
        var done = quests.ToDictionary(q => q.RowId, q => bridge.IsComplete((ushort)q.RowId));

        var jobs = new List<(string Abbr, int Level)>();
        foreach (var job in Plugin.Data.GetExcelSheet<ClassJob>())
        {
            if (job.RowId == 0 || job.ExpArrayIndex < 0) continue;
            int level = player->ClassJobLevels[job.ExpArrayIndex];
            // Advanced jobs share EXP slots with their base class, so check they are unlocked.
            if (job.UnlockQuest.RowId != 0 && !bridge.IsComplete((ushort)job.UnlockQuest.RowId)) continue;
            if (level > 0) jobs.Add((job.Abbreviation.ExtractText(), level));
        }

        var result = new List<Entry>();
        foreach (var q in quests)
        {
            var id = (ushort)q.RowId;
            // Skip finished, accepted, repeatable and seasonal quests.
            if (done[q.RowId] || q.IsRepeatable || q.Festival.RowId != 0) continue;
            if (QuestManager.Instance()->IsQuestAccepted(id)) continue;
            if (q.GrandCompany.RowId != 0 && q.GrandCompany.RowId != player->GrandCompany) continue;

            bool Done(uint r) => done.TryGetValue(r, out var d) && d;

            var prev = q.PreviousQuest.Where(p => p.RowId != 0).Select(p => p.RowId).ToList();
            if (prev.Count > 0 && !(q.PreviousQuestJoin == 2 ? prev.Any(Done) : prev.All(Done))) continue;

            var locks = q.QuestLock.Where(p => p.RowId != 0).Select(p => p.RowId).ToList();
            if (locks.Count > 0 && (q.QuestLockJoin == 2 ? locks.Any(Done) : locks.All(Done))) continue;

            var duties = q.InstanceContent.Where(c => c.RowId != 0).Select(c => c.RowId).ToList();
            if (duties.Count > 0)
            {
                bool Cleared(uint d) => UIState.IsInstanceContentCompleted(d);
                if (!(q.InstanceContentJoin == 2 ? duties.Any(Cleared) : duties.All(Cleared))) continue;
            }

            int need = q.ClassJobLevel.First();
            var category = q.ClassJobCategory0.Value;
            var eligible = jobs
                .Where(j => j.Level >= need &&
                            typeof(ClassJobCategory).GetProperty(j.Abbr)?.GetValue(category) is true)
                .OrderByDescending(j => j.Level)
                .ToList();
            if (eligible.Count == 0) continue;

            var score = 0;
            var why = new List<string>();
            void Add(int points, string reason) { score += points; why.Add(reason); }

            if (icons[q.RowId] == IconMsq) Add(10000, "Main story");
            if (jobUnlocks.TryGetValue(q.RowId, out var jobName)) Add(5000, $"Unlocks {jobName}");
            if (q.InstanceContentUnlock.RowId != 0) Add(3000, "Unlocks a duty");
            if (IsAetherCurrentQuest(q.RowId)) Add(2000, "Aether current");
            if (icons[q.RowId] == IconFeature) Add(1500, "Feature unlock (blue)");
            var chain = Downstream(q.RowId, icons);
            if (chain > 0) Add(Math.Min(chain, 40) * 100, $"Leads to {chain} key quests");

            result.Add(new Entry(id, q.RowId, q.Name.ExtractText(), need, eligible[0].Abbr,
                score, string.Join(", ", why)));
        }

        return result.OrderByDescending(e => e.Score).ThenBy(e => e.Level).ThenBy(e => e.Name).ToList();
    }
}
