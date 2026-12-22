using Base.Core;

namespace Base.Tests;

public sealed class FsrsTests
{
    private static readonly DateTimeOffset Time = new(2026, 7, 29, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void SchedulerIsDeterministicAndSeparatesRatings()
    {
        // taken over from the old app's SchedulerIsDeterministicAndSeparatesRatings
        var state = new CardState(Stability: 2, Difficulty: 5, Due: Time, Lapses: 0, Reps: 2, LastReviewed: Time.AddDays(-2));
        var first = Fsrs.Review(state, Rating.Good, Time);
        var second = Fsrs.Review(state, Rating.Good, Time);
        var again = Fsrs.Review(state, Rating.Again, Time);
        Assert.Equal(first, second);
        Assert.True(first.Due > again.Due);
        Assert.True(first.Stability > again.Stability);
    }

    [Fact]
    public void NewCardsReceiveKnownGoldenMasterIntervals()
    {
        // taken over exactly from the old app's NewCardsReceiveKnownGoldenMasterIntervals
        var state = CardState.New(Time);
        var good = Fsrs.Review(state, Rating.Good, Time);
        var easy = Fsrs.Review(state, Rating.Easy, Time);
        Assert.Equal(2.4d, good.Stability);
        Assert.Equal(4.85d, good.Difficulty);
        Assert.Equal(5.8d, easy.Stability);
        Assert.Equal(4.35d, easy.Difficulty);
    }

    [Fact]
    public void RetrievabilityFallsWithTimeAndIsNineTenthsAtTheStability()
    {
        var card = new CardState(Stability: 10, Difficulty: 5, Due: Time, Lapses: 0, Reps: 3, LastReviewed: Time);
        Assert.Equal(1d, Fsrs.Retrievability(card, Time));
        Assert.Equal(0.9d, Fsrs.Retrievability(card, Time.AddDays(10)), 12);
        Assert.Equal(0.81d, Fsrs.Retrievability(card, Time.AddDays(20)), 12);
        Assert.Equal(1d, Fsrs.Retrievability(card, Time.AddDays(-1)));      // a clock that runs behind
        Assert.Equal(0d, Fsrs.Retrievability(CardState.New(Time), Time));
    }

    [Fact]
    public void AgainDueAfterTenMinutesAndCountsLapseOnlyForKnownCards()
    {
        var fresh = Fsrs.Review(CardState.New(Time), Rating.Again, Time);
        Assert.Equal(Time.AddMinutes(10), fresh.Due);
        Assert.Equal(0, fresh.Lapses);
        Assert.Equal(1, fresh.Reps);

        var known = new CardState(3, 5, Time, 0, 3, Time.AddDays(-3));
        var lapsed = Fsrs.Review(known, Rating.Again, Time);
        Assert.Equal(1, lapsed.Lapses);
        Assert.Equal(4, lapsed.Reps);
        Assert.Equal(Time, lapsed.LastReviewed);
    }

    [Fact]
    public void NewCardGoodIsDueInAboutTwoPointFourDays()
    {
        var good = Fsrs.Review(CardState.New(Time), Rating.Good, Time);
        Assert.Equal(Time.AddDays(2.4d), good.Due);
    }

    [Fact]
    public void DifficultyStaysBetweenOneAndTen()
    {
        var high = Fsrs.Review(new CardState(1, 9.8, Time, 0, 2, Time), Rating.Again, Time);
        Assert.Equal(10d, high.Difficulty);
        var low = Fsrs.Review(new CardState(1, 1.2, Time, 0, 2, Time), Rating.Easy, Time);
        Assert.Equal(1d, low.Difficulty);
    }

    [Fact]
    public void ManyEasyRatingsAtZeroElapsedTimeStayInRange()
    {
        // 40 ratings in one moment used to multiply the stability until the due date was out of range
        var state = CardState.New(Time);
        for (var i = 0; i < 40; i++) state = Fsrs.Review(state, Rating.Easy, Time);
        Assert.Equal(Fsrs.MaxDays, state.Stability);
        Assert.Equal(Time.AddDays(Fsrs.MaxDays), state.Due);
        Assert.Equal(40, state.Reps);
    }

    [Fact]
    public void SevenWrongAnswersInOneEveningAreOneLapse()
    {
        var state = new CardState(Stability: 20, Difficulty: 5, Due: Time.AddDays(-1), Lapses: 0, Reps: 5, LastReviewed: Time.AddDays(-21));
        for (var i = 0; i < 7; i++) state = Fsrs.Review(state, Rating.Again, Time.AddMinutes(i * 11));
        Assert.Equal(1, state.Lapses);
        Assert.Equal(12, state.Reps);
        // after it was answered right and forgotten again, it is a second lapse
        state = Fsrs.Review(state, Rating.Good, Time.AddDays(1));
        state = Fsrs.Review(state, Rating.Again, Time.AddDays(10));
        Assert.Equal(2, state.Lapses);
    }

    [Fact]
    public void NextStabilityIsPinnedForAReviewedCard()
    {
        var state = new CardState(Stability: 2, Difficulty: 5, Due: Time, Lapses: 0, Reps: 2, LastReviewed: Time.AddDays(-2));
        // retrievability 0.9^(2/2) = 0.9, forgetting 0.1, difficulty 5.0 - 0.15 = 4.85 (Good), factor 1 + 5.15 / 18
        Assert.Equal(4.964389d, Fsrs.Review(state, Rating.Good, Time).Stability, 6);
        Assert.Equal(2.31d, Fsrs.Review(state, Rating.Hard, Time).Stability, 6);
    }
}
