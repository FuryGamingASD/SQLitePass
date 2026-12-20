namespace SQLitePass.Core.Models;

public sealed record AutoTypeCandidate(Guid Id, long Revision, string Title)
{
    public string? UserName { get; init; }
}

public sealed record AutoTypeCandidateChoices(IReadOnlyList<AutoTypeCandidate> Candidates, bool TooMany);
