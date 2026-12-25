using System;
using System.Collections.Generic;

namespace QuestCompass;

internal enum AutoQueueDecision
{
    Empty, Disconnected, Busy, WaitingForGame, Blocked, WaitingForQuest, RetryRequired, Start
}

// Pure scheduling policy. An IPC acknowledgement is not quest completion.
// Never send another start while an earlier request is still in progress.
internal sealed class AutoQueueAdvance
{
    private static readonly TimeSpan IdleGrace = TimeSpan.FromSeconds(10);
    private DateTime? idleSince;
    private bool retryRequired;
    public uint? ActiveRequest { get; private set; }

    public static uint? FirstUnfinished(IEnumerable<uint> ids, Func<uint, bool> completed,
        Func<uint, bool>? included = null)
    {
        foreach (var id in ids)
            if ((included == null || included(id)) && !completed(id)) return id;
        return null;
    }

    public void Reset()
    {
        ActiveRequest = null;
        idleSince = null;
        retryRequired = false;
    }

    public void RecordStart(uint id, bool accepted, DateTime now)
    {
        ActiveRequest = id;
        idleSince = now;
        retryRequired = !accepted;
    }

    public AutoQueueDecision Evaluate(DateTime now, uint? firstUnfinished,
        bool connected, bool running, bool gameReady, bool eligible,
        bool activeStillQueued, bool activeCompleted)
    {
        if (ActiveRequest.HasValue && (!activeStillQueued || activeCompleted))
            Reset();

        if (!firstUnfinished.HasValue) return AutoQueueDecision.Empty;
        if (!connected)
        {
            idleSince = null;
            return AutoQueueDecision.Disconnected;
        }
        if (ActiveRequest.HasValue)
        {
            if (retryRequired) return AutoQueueDecision.RetryRequired;
            if (running || !gameReady)
            {
                idleSince = null;
                return AutoQueueDecision.WaitingForQuest;
            }
            idleSince ??= now;
            if (now - idleSince.Value < IdleGrace) return AutoQueueDecision.WaitingForQuest;
            retryRequired = true;
            return AutoQueueDecision.RetryRequired;
        }

        if (running) return AutoQueueDecision.Busy;
        if (!gameReady) return AutoQueueDecision.WaitingForGame;
        if (!eligible) return AutoQueueDecision.Blocked;
        return AutoQueueDecision.Start;
    }
}
