using System;

namespace QuestCompass;

internal enum CandidateReadiness { Ready, UnsupportedPath, NotAvailable, WigglyRejected, CheckUnavailable }

internal static class SmartQueuePolicy
{
    public static CandidateReadiness Check(bool smart, PathSupport path, bool? gameAvailable, Func<bool?> liveCheck)
    {
        if (smart && path == PathSupport.Unsupported) return CandidateReadiness.UnsupportedPath;
        if (gameAvailable == null) return CandidateReadiness.CheckUnavailable;
        if (gameAvailable == false) return CandidateReadiness.NotAvailable;
        // A missing/unverified compiled script is NOT evidence of incompatibility.
        // The live engine's registry/lock response is the final start gate.
        return liveCheck() switch
        {
            true => CandidateReadiness.Ready,
            false => CandidateReadiness.WigglyRejected,
            null => CandidateReadiness.CheckUnavailable,
        };
    }

    public static bool ShouldSkip(bool smart, CandidateReadiness readiness)
        => smart && readiness is CandidateReadiness.UnsupportedPath or CandidateReadiness.NotAvailable or CandidateReadiness.WigglyRejected;

    public static string Reason(CandidateReadiness readiness) => readiness switch
    {
        CandidateReadiness.UnsupportedPath => "Known incomplete, disabled or manual WigglyQuest path",
        CandidateReadiness.NotAvailable => "Quest is not currently available in game",
        CandidateReadiness.WigglyRejected => "WigglyQuest reports locked or not registered",
        CandidateReadiness.CheckUnavailable => "Waiting for a reliable compatibility check",
        _ => "Ready",
    };
}
