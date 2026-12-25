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
    private readonly ClassJob[] jobRows;
    private readonly Dictionary<uint, QuestLevelRequirement> levelRequirements = new();
    private JobLevelSnapshot levelSnapshot = JobLevelSnapshot.Empty;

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
        jobRows = Plugin.Data.GetExcelSheet<ClassJob>(Dalamud.Game.ClientLanguage.English)
            .Where(j => j.RowId != 0 && j.ExpArrayIndex >= 0 && !j.Abbreviation.IsEmpty)
            .OrderBy(j => j.RowId).ToArray();
        var jobs = jobRows;
        var knownJobIds = jobs.Select(j => j.RowId).ToHashSet();
        var tradeJobs = jobs.Where(j => j.DohDolJobIndex >= 0).Select(j => j.RowId).ToHashSet();
        var tradeUnlockQuests = jobs.Where(j => tradeJobs.Contains(j.RowId) && j.UnlockQuest.RowId != 0)
            .Select(j => j.UnlockQuest.RowId).ToHashSet();
        var jobFlags = jobs.Select(j => (JobId: j.RowId, IsTrade: tradeJobs.Contains(j.RowId),
            Property: typeof(ClassJobCategory).GetProperty(j.Abbreviation.ExtractText()))).ToArray();

        var tradeCategories = new HashSet<uint>();
        var categoryJobs = new Dictionary<uint, IReadOnlySet<uint>>();
        foreach (var category in Plugin.Data.GetExcelSheet<ClassJobCategory>())
        {
            bool allowsTrade = false, allowsOther = false;
            var allowed = new HashSet<uint>();
            foreach (var flag in jobFlags)
            {
                if (flag.Property?.GetValue(category) is not true) continue;
                allowed.Add(flag.JobId);
                if (flag.IsTrade) allowsTrade = true;
                else allowsOther = true;
            }
            categoryJobs[category.RowId] = allowed;
            if (QuestFilter.IsTradeOnlyCategory(allowsTrade, allowsOther))
                tradeCategories.Add(category.RowId);
        }

        // Identify explicit DoH/DoL requirements, guild/class unlocks and
        // dedicated class-supply/custom-delivery quests even if available
        // to inspect or accept on another class. Do not exclude all-job quests
        // merely because a crafter/gatherer could also complete them.
        IReadOnlySet<uint>? AllowedJobs(uint categoryId) =>
            categoryId == 0 ? null : categoryJobs.TryGetValue(categoryId, out var allowed)
                ? allowed : new HashSet<uint>();

        foreach (var quest in quests)
        {
            uint requiredJob = quest.ClassJobRequired.RowId;
            // The job granted by its own unlock quest cannot already be required.
            if (!knownJobIds.Contains(requiredJob) || requiredJob == quest.ClassJobUnlock.RowId) requiredJob = 0;
            var primary = new JobRequirement(quest.ClassJobLevel[0],
                AllowedJobs(quest.ClassJobCategory0.RowId), requiredJob);
            // Only a declared second category with a positive level is an
            // additional gate. An empty/unused second slot is not a gate.
            JobRequirement? secondary = quest.ClassJobLevel[1] > 0 && quest.ClassJobCategory1.RowId != 0
                ? new JobRequirement(quest.ClassJobLevel[1], AllowedJobs(quest.ClassJobCategory1.RowId))
                : null;
            levelRequirements[quest.RowId] = new QuestLevelRequirement(primary, secondary);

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

    // Periodic lightweight roster capture; compare both unlocked states and
    // levels by job, including the currently equipped job.
    public bool RefreshJobLevels()
    {
        if (!Plugin.Client.IsLoggedIn || !Plugin.Player.IsLoaded)
        {
            bool changed = !levelSnapshot.SameAs(JobLevelSnapshot.Empty);
            levelSnapshot = JobLevelSnapshot.Empty;
            return changed;
        }

        uint currentId = Plugin.Player.ClassJob.RowId;
        var jobs = new JobLevel[jobRows.Length];
        for (int i = 0; i < jobRows.Length; i++)
        {
            var job = jobRows[i];
            bool current = job.RowId == currentId;
            int level = current ? Plugin.Player.Level : Plugin.Player.GetClassJobLevel(job);
            bool unlocked = level > 0 && (current || Plugin.Unlocks.IsClassJobUnlocked(job));
            jobs[i] = new JobLevel(job.RowId, job.Abbreviation.ExtractText(), level, unlocked);
        }
        var snapshot = new JobLevelSnapshot(currentId, jobs);
        bool updated = !levelSnapshot.SameAs(snapshot);
        levelSnapshot = snapshot;
        return updated;
    }

    public void ResetJobLevels() => levelSnapshot = JobLevelSnapshot.Empty;

    internal bool MeetsRequiredLevels(uint rowId, bool currentOnly = false)
        => levelRequirements.TryGetValue(rowId, out var requirement) &&
           requirement.BestEligible(levelSnapshot.Jobs, currentOnly ? levelSnapshot.CurrentJobId : null).HasValue;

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
        RefreshJobLevels();
        var manager = QuestManager.Instance();
        if (manager == null) throw new InvalidOperationException("Quest manager is not loaded.");
        var grandCompany = Plugin.Player.GrandCompany.RowId;
        var icons = quests.ToDictionary(q => q.RowId, q => q.EventIconType.RowId);
        var done = quests.ToDictionary(q => q.RowId, q => bridge.IsComplete((ushort)q.RowId));

        var result = new List<Entry>();
        foreach (var q in quests)
        {
            var id = (ushort)q.RowId;
            // Skip finished, accepted, repeatable and seasonal quests.
            if (done[q.RowId] || q.IsRepeatable || q.Festival.RowId != 0) continue;
            if (manager->IsQuestAccepted(id)) continue;
            if (q.GrandCompany.RowId != 0 && q.GrandCompany.RowId != grandCompany) continue;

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

            if (!levelRequirements.TryGetValue(q.RowId, out var requirement)) continue;
            var best = requirement.BestEligible(levelSnapshot.Jobs, levelSnapshot.CurrentJobId) ??
                       requirement.BestEligible(levelSnapshot.Jobs);
            if (!best.HasValue) continue;
            int need = requirement.Primary.MinimumLevel;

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

            result.Add(new Entry(id, q.RowId, q.Name.ExtractText(), need, best.Value.Abbreviation,
                score, string.Join(", ", why)));
        }

        return result.OrderByDescending(e => e.Score).ThenBy(e => e.Level).ThenBy(e => e.Name).ToList();
    }
}
