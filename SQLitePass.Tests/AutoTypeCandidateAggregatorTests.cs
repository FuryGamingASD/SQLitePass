using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

namespace SQLitePass.Tests;

public sealed class AutoTypeCandidateAggregatorTests
{
    [Fact]
    public void SameEntryIdentityAcrossVaultsRemainsTwoSessionBoundCandidates()
    {
        Guid entryId = Guid.NewGuid();
        const long revision = 7;
        var firstSession = new object();
        var secondSession = new object();
        var firstCandidate = new AutoTypeCandidate(entryId, revision, "First synthetic entry");
        var secondCandidate = new AutoTypeCandidate(entryId, revision, "Second synthetic entry");

        AutoTypeCandidateAggregation<object> result = AutoTypeCandidateAggregator.Combine([
            (firstSession, "first.kpd", new AutoTypeCandidateChoices([firstCandidate], false)),
            (secondSession, "second.kpd", new AutoTypeCandidateChoices([secondCandidate], false))
        ]);

        Assert.False(result.TooMany);
        Assert.Equal(2, result.Candidates.Count);
        Assert.Same(firstSession, result.Candidates[0].Session);
        Assert.Same(secondSession, result.Candidates[1].Session);
        Assert.Same(firstCandidate, result.Candidates[0].Candidate);
        Assert.Same(secondCandidate, result.Candidates[1].Candidate);
        Assert.All(result.Candidates, candidate =>
        {
            Assert.Equal(entryId, candidate.Candidate.Id);
            Assert.Equal(revision, candidate.Candidate.Revision);
        });
    }

    [Fact]
    public void AggregationFailsClosedWhenAnyVaultHasTooManyCandidates()
    {
        var first = new AutoTypeCandidate(Guid.NewGuid(), 1, "First");
        var second = new AutoTypeCandidate(Guid.NewGuid(), 1, "Second");
        AutoTypeCandidateAggregation<string> result = AutoTypeCandidateAggregator.Combine([
            ("first", "first.kpd", new AutoTypeCandidateChoices([first], false)),
            ("second", "second.kpd", new AutoTypeCandidateChoices([second], true))
        ]);

        Assert.True(result.TooMany);
        Assert.Empty(result.Candidates);
    }
}
