using Unclose.Core;

namespace Unclose.Tests;

public sealed class ClosedListTests
{
    private static readonly DateTime Noon = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    private static ClosedItem Folder(string path, int closedAt, int openedAt = 0) => new()
    {
        Kind = ClosedKind.FolderWindow, AppName = "File Explorer", Folders = [path],
        OpenedAt = Noon.AddSeconds(openedAt), ClosedAt = Noon.AddSeconds(closedAt),
    };

    [Fact]
    public void Comes_back_in_reverse_order()
    {
        var list = new ClosedList();
        list.Add(Folder(@"C:\A", 1));
        list.Add(Folder(@"C:\B", 2));
        list.Add(Folder(@"C:\C", 3));

        Assert.Equal([@"C:\C", @"C:\B", @"C:\A"], Enumerable.Range(0, 3).Select(_ => list.TakeLast()!.Folders[0]));
        Assert.Null(list.TakeLast());
    }

    [Fact]
    public void An_item_that_arrives_late_still_lands_by_its_closing_time()
    {
        var list = new ClosedList();
        list.Add(Folder(@"C:\Later", 5));
        list.Add(Folder(@"C:\Earlier", 4));

        Assert.Equal(@"C:\Later", list.TakeLast()!.Folders[0]);
    }

    [Fact]
    public void Remembers_only_as_many_as_it_should()
    {
        var list = new ClosedList(25);
        for (int i = 0; i < 40; i++) list.Add(Folder($@"C:\{i}", i));

        Assert.Equal(25, list.Items.Count);
        Assert.Equal(@"C:\39", list.Items[0].Folders[0]);
        Assert.Equal(@"C:\15", list.Items[^1].Folders[0]);

        list.Capacity = 10;
        Assert.Equal(10, list.Items.Count);
        Assert.Equal(@"C:\30", list.Items[^1].Folders[0]);
    }

    [Fact]
    public void Closing_the_same_folder_again_moves_it_to_the_top()
    {
        var list = new ClosedList();
        list.Add(Folder(@"C:\A", closedAt: 10));
        list.Add(Folder(@"C:\B", closedAt: 20));
        list.Add(Folder(@"c:\a", closedAt: 40, openedAt: 30));

        Assert.Equal([@"c:\a", @"C:\B"], list.Items.Select(x => x.Folders[0]));
    }

    [Fact]
    public void Two_windows_open_at_the_same_time_stay_two()
    {
        var list = new ClosedList();
        list.Add(Folder(@"C:\A", closedAt: 10, openedAt: 1));
        list.Add(Folder(@"C:\A", closedAt: 11, openedAt: 2));

        Assert.Equal(2, list.Items.Count);
    }

    [Fact]
    public void One_item_can_be_picked_from_the_middle()
    {
        var list = new ClosedList();
        list.Add(Folder(@"C:\A", 1));
        list.Add(Folder(@"C:\B", 2));
        list.Add(Folder(@"C:\C", 3));
        var b = list.Items[1];

        Assert.Same(b, list.Take(b.Id));
        Assert.Null(list.Take(b.Id));
        Assert.Equal(2, list.Items.Count);
    }

    [Fact]
    public void Clear_forgets_everything_and_says_so_once()
    {
        var list = new ClosedList();
        list.Add(Folder(@"C:\A", 1));
        int changes = 0;
        list.Changed += () => changes++;

        list.Clear();
        list.Clear();

        Assert.Empty(list.Items);
        Assert.Equal(1, changes);
    }

    [Fact]
    public void An_excluded_program_can_be_removed_afterwards()
    {
        var list = new ClosedList();
        list.Add(new ClosedItem { ExePath = @"C:\Apps\Secret.exe", ClosedAt = Noon });
        list.Add(Folder(@"C:\A", 1));

        list.RemoveAll(x => ProgramRules.Matches(["secret.exe"], x.ExePath));

        Assert.Equal(ClosedKind.FolderWindow, Assert.Single(list.Items).Kind);
    }

    [Fact]
    public void Loading_sorts_and_trims()
    {
        var list = new ClosedList(2);
        list.Load([Folder(@"C:\Old", 1), Folder(@"C:\New", 3), Folder(@"C:\Mid", 2)]);

        Assert.Equal([@"C:\New", @"C:\Mid"], list.Items.Select(x => x.Folders[0]));
    }
}

public sealed class PendingClosesTests
{
    private static readonly DateTime T0 = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Wait = TimeSpan.FromMilliseconds(500);

    [Fact]
    public void A_tab_whose_window_stays_is_a_closed_tab()
    {
        var p = new PendingCloses<string>();
        p.AddTab(1, "tab", T0);

        Assert.Empty(p.TakeDue(T0.AddMilliseconds(200), Wait));
        Assert.Equal(["tab"], p.TakeDue(T0.AddMilliseconds(500), Wait));
        Assert.Equal(0, p.Count);
    }

    [Fact]
    public void Tabs_that_go_with_their_window_are_one_item()
    {
        var p = new PendingCloses<string>();
        p.AddTab(1, "tab a", T0);
        p.AddTab(2, "tab of another window", T0);
        p.AddTab(1, "tab b", T0.AddMilliseconds(20));
        p.AddWindow(1, "window", T0.AddMilliseconds(175));

        Assert.Equal(["tab of another window", "window"], p.TakeDue(T0.AddSeconds(1), Wait));
    }

    [Fact]
    public void Everything_can_be_taken_at_once()
    {
        var p = new PendingCloses<string>();
        p.AddWindow(1, "a", T0);
        p.AddWindow(2, "b", T0.AddMilliseconds(1));

        Assert.Equal(["a", "b"], p.TakeAll());
    }

    private static ClosedItem ClosedAt(int secondsAgo) => new() { AppName = $"P{secondsAgo}", ClosedAt = new DateTime(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc).AddSeconds(-secondsAgo) };

    [Fact]
    public void Things_closed_within_a_minute_belong_together()
    {
        ClosedItem[] items = [ClosedAt(0), ClosedAt(20), ClosedAt(60), ClosedAt(61), ClosedAt(100), ClosedAt(500)];
        Assert.Equal(items[..3], ClosedList.Together(items, items[0]));
        Assert.Equal(items[..3], ClosedList.Together(items, items[2])); // whichever of them is asked about
        Assert.Equal(items[3..5], ClosedList.Together(items, items[3]));
        Assert.Equal(items[5..], ClosedList.Together(items, items[5]));
    }

    [Fact]
    public void Something_that_is_not_on_the_list_is_alone()
    {
        var other = ClosedAt(1);
        Assert.Equal([other], ClosedList.Together([ClosedAt(0)], other));
        Assert.Equal([other], ClosedList.Together([], other));
    }
}
