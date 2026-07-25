using System.Windows.Controls;

namespace MusicLibrary;

internal static class DataGridRowRealization
{
    public static bool TryGet<TRow>(DataGrid grid, TRow item, out DataGridRow row)
        where TRow : class
    {
        if (grid.ItemContainerGenerator.ContainerFromItem(item) is DataGridRow generatedRow
            && ReferenceEquals(generatedRow.Item, item)
            && ReferenceEquals(generatedRow.DataContext, item))
        {
            row = generatedRow;
            return true;
        }

        row = null!;
        return false;
    }
}
