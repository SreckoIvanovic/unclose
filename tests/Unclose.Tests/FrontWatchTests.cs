using Unclose.Services;
using Xunit;

namespace Unclose.Tests;

public class FrontWatchTests
{
    private const nint Before = 1, After = 2;

    // What the shortcut goes by in the end, when Windows gives these answers one after the other and then stays with the last
    private static nint InTheEnd(nint changedTo, params nint[] answers)
    {
        nint told = Before;
        int i = 0;
        var watch = new FrontWatch(() => answers[Math.Min(i++, answers.Length - 1)], window => told = window);
        watch.Changed(changedTo);
        while (watch.Ask()) { }
        Assert.Equal(FrontWatch.Times, i);
        return told;
    }

    [Fact]
    public void The_window_from_before_is_not_the_last_word() => Assert.Equal(After, InTheEnd(After, Before, Before, Before, After));

    [Fact]
    public void Nobody_in_front_for_a_while_changes_nothing()
    {
        var told = new List<nint>();
        int i = 0;
        var watch = new FrontWatch(() => ++i < 10 ? 0 : After, told.Add);
        watch.Changed(After);
        while (watch.Ask()) { }
        Assert.DoesNotContain(0, told);
    }

    [Fact]
    public void Nobody_in_front_for_good_counts() => Assert.Equal(0, InTheEnd(After, 0));

    [Fact]
    public void Another_change_starts_over()
    {
        int asked = 0;
        var watch = new FrontWatch(() => { asked++; return After; }, _ => { });
        watch.Changed(After);
        for (int i = 0; i < FrontWatch.Times - 1; i++) Assert.True(watch.Ask());
        watch.Changed(After);
        Assert.True(watch.Ask());
        Assert.Equal(FrontWatch.Times, asked);
    }
}
