using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services;

public sealed record AutoTypeSessionCandidate<TSession>(TSession Session, string VaultLabel, AutoTypeCandidate Candidate);

public sealed record AutoTypeCandidateAggregation<TSession>(
    IReadOnlyList<AutoTypeSessionCandidate<TSession>> Candidates, bool TooMany);

public static class AutoTypeCandidateAggregator
{
    public const int DefaultMaximumCandidates = 100;

    public static AutoTypeCandidateAggregation<TSession> Combine<TSession>(
        IEnumerable<(TSession Session, string VaultLabel, AutoTypeCandidateChoices Choices)> sessions,
        int maximumCandidates = DefaultMaximumCandidates)
    {
        ArgumentNullException.ThrowIfNull(sessions);
        if (maximumCandidates is < 1 or > 1000) throw new ArgumentOutOfRangeException(nameof(maximumCandidates));

        var candidates = new List<AutoTypeSessionCandidate<TSession>>();
        foreach (var (session, vaultLabel, choices) in sessions)
        {
            ArgumentNullException.ThrowIfNull(choices);
            if (choices.TooMany || candidates.Count + choices.Candidates.Count > maximumCandidates)
                return new([], TooMany: true);
            foreach (AutoTypeCandidate candidate in choices.Candidates)
                candidates.Add(new(session, vaultLabel, candidate));
        }
        return new(candidates, TooMany: false);
    }
}
