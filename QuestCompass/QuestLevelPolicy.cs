using System;
using System.Collections.Generic;
using System.Linq;

namespace QuestCompass;

internal readonly record struct JobLevel(uint JobId, string Abbreviation, int Level, bool Unlocked);

internal sealed record JobRequirement(int MinimumLevel, IReadOnlySet<uint>? AllowedJobs,
    uint RequiredJob = 0)
{
    public bool Matches(JobLevel job) =>
        job.Unlocked && job.Level >= Math.Max(1, MinimumLevel) &&
        (RequiredJob == 0 || RequiredJob == job.JobId) &&
        (AllowedJobs == null || AllowedJobs.Contains(job.JobId));
}

/// <summary>Evaluates declared game-sheet requirements against a live roster of unlocked jobs.</summary>
internal sealed record QuestLevelRequirement(JobRequirement Primary, JobRequirement? Secondary)
{
    // With a current-job restriction, the same equipped job must meet
    // the applicable level/category requirements. Without it, a player
    // can use another unlocked job for a separate secondary requirement.
    public JobLevel? BestEligible(IReadOnlyList<JobLevel> jobs, uint? currentJob = null)
    {
        if (Secondary != null && !jobs.Any(job =>
            (!currentJob.HasValue || job.JobId == currentJob.Value) && Secondary.Matches(job)))
            return null;

        JobLevel? best = null;
        foreach (var job in jobs)
        {
            if (currentJob.HasValue && job.JobId != currentJob.Value) continue;
            if (!Primary.Matches(job)) continue;
            if (!best.HasValue || job.Level > best.Value.Level) best = job;
        }
        return best;
    }
}

internal sealed record JobLevelSnapshot(uint CurrentJobId, IReadOnlyList<JobLevel> Jobs)
{
    public static JobLevelSnapshot Empty { get; } = new(0, Array.Empty<JobLevel>());

    public bool SameAs(JobLevelSnapshot other)
        => CurrentJobId == other.CurrentJobId && Jobs.SequenceEqual(other.Jobs);
}
