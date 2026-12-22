namespace GlassIsland.Tests;

public class CollectionTests
{
    [Fact]
    public void Lru_cache_drops_the_least_recently_used_entry()
    {
        var c = new LruCache<string, int?>(2);
        c.Set("a", 1);
        c.Set("b", null);
        Assert.True(c.TryGet("a", out _));     // "b" is now the oldest
        c.Set("c", 3);
        Assert.Equal(2, c.Count);
        Assert.False(c.Contains("b"));
        Assert.True(c.TryGet("a", out var a) && a == 1);
    }

    [Fact]
    public void Lru_cache_replaces_and_removes()
    {
        var c = new LruCache<string, int>(2);
        c.Set("a", 1);
        c.Set("a", 2);
        Assert.Equal(1, c.Count);
        Assert.True(c.TryGet("a", out var v) && v == 2);
        c.Remove("a");
        c.Remove("a");
        Assert.False(c.TryGet("a", out _));
    }

    [Fact]
    public void Recent_list_ignores_case_and_moves_to_the_front()
    {
        List<string> list = [@"C:\Steam\one", @"C:\Steam\two"];
        RecentList.Touch(list, @"c:\steam\TWO");
        Assert.Equal([@"c:\steam\TWO", @"C:\Steam\one"], list);
        RecentList.Touch(list, @"C:\Steam\three");
        Assert.Equal(3, list.Count);
    }
}
