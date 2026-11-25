using System.Windows.Controls;

namespace Cadenza;

// Checks that a recycled WPF row container really represents the requested item before it can be measured.
internal static class DataGridRowRealization
{
    // Returns only a current container whose item identity matches the requested row.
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
