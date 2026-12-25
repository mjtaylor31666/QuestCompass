using System;

namespace QuestCompass;

/// <summary>Case-insensitive search across a quest's visible descriptive fields.</summary>
internal static class QuestSearch
{
    public static bool Matches(string? query, string name, string? detail = null, string? job = null)
    {
        string term = query?.Trim() ?? "";
        return term.Length == 0 ||
            name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
            detail?.Contains(term, StringComparison.OrdinalIgnoreCase) == true ||
            job?.Contains(term, StringComparison.OrdinalIgnoreCase) == true;
    }
}
