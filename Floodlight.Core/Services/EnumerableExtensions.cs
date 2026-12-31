namespace Floodlight.Core.Services;

public static class EnumerableExtensions
{
    public static IEnumerable<T> ShuffleList<T>(this IEnumerable<T> source)
    {
        var list = source.ToList();
        var rng = new Random();
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
        return list;
    }
}