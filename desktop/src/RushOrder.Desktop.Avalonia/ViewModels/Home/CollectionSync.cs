using System.Collections.ObjectModel;

namespace RushOrder.Desktop.Avalonia.ViewModels.Home;

internal static class CollectionSync
{
    /// <summary>Makes <paramref name="target"/> hold one row per source item, in the source's order,
    /// reusing the rows whose key is still there. Rows are moved and updated rather than replaced,
    /// so a refresh does not rebuild what is on screen.</summary>
    public static void Sync<TRow, TSource, TKey>(
        ObservableCollection<TRow> target, IReadOnlyList<TSource> source,
        Func<TSource, TKey> sourceKey, Func<TRow, TKey> rowKey,
        Func<TSource, TRow> create, Action<TRow, TSource> update)
        where TKey : notnull
    {
        var wanted = source.Select(sourceKey).ToHashSet();
        for (var i = target.Count - 1; i >= 0; i--)
            if (!wanted.Contains(rowKey(target[i]))) target.RemoveAt(i);

        for (var i = 0; i < source.Count; i++)
        {
            var key = sourceKey(source[i]);
            var existing = -1;
            for (var j = i; j < target.Count; j++)
            {
                if (!EqualityComparer<TKey>.Default.Equals(rowKey(target[j]), key)) continue;
                existing = j;
                break;
            }

            if (existing < 0)
            {
                target.Insert(i, create(source[i]));
                continue;
            }

            if (existing != i) target.Move(existing, i);
            update(target[i], source[i]);
        }
    }
}
