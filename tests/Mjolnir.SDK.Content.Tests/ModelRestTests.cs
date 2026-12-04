using Xunit;

namespace Mjolnir.SDK.Content.Tests;

/// <summary>
/// How far a mod item's collider reaches past its model (ModelRest), along one axis: the room the base's collider left on
/// each side of the base's look, never less than the least room. What the game makes of it is checked in game (UiLab models).
/// </summary>
public class ModelRestTests
{
    private const float Least = ModelRest.MinimumRoom;

    [Fact]
    public void EachSideKeepsTheRoomTheBaseLeftThere()
    {
        // The rope: its collider 7.9 cm below its look, 2 cm above it. The model is 0.3 high.
        var (minimum, maximum) = ModelRest.Span((-0.079f, 0.12f), (0f, 0.1f), (0f, 0.3f), Least);
        Assert.Equal(-0.079f, minimum, 4);
        Assert.Equal(0.3f + Least, maximum, 4); // 2 cm left above is less than the least room
    }

    [Fact]
    public void ABaseWithNoRoomBelowItsLookGetsTheLeastRoom()
    {
        // The cured hide: its collider ends where its look does (measured 2026-12-04).
        var (minimum, maximum) = ModelRest.Span((0f, 0.05f), (0f, 0.05f), (0.01f, 0.2f), Least);
        Assert.Equal(0.01f - Least, minimum, 4);
        Assert.Equal(0.2f + Least, maximum, 4);
    }

    [Fact]
    public void ALookReachingPastTheCollidersStillGetsTheLeastRoom()
    {
        var (minimum, maximum) = ModelRest.Span((0f, 1f), (-0.2f, 1.3f), (0f, 1f), Least);
        Assert.Equal(-Least, minimum, 4);
        Assert.Equal(1f + Least, maximum, 4);
    }

    [Fact]
    public void ABaseWithoutALookGivesTheLeastRoomOnBothSides()
    {
        var (minimum, maximum) = ModelRest.Span((-1f, 1f), null, (0f, 0.4f), Least);
        Assert.Equal(-Least, minimum, 4);
        Assert.Equal(0.4f + Least, maximum, 4);
    }

    [Fact]
    public void TheRoomFollowsTheModelNotTheBasesCollider()
    {
        // The model lies off the base's centre: the room is kept round the model, wherever it is.
        var (minimum, maximum) = ModelRest.Span((-0.5f, 0.5f), (-0.3f, 0.3f), (2f, 3f), Least);
        Assert.Equal(1.8f, minimum, 4);
        Assert.Equal(3.2f, maximum, 4);
    }
}
