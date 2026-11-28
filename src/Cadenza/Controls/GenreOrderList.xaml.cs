using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Cadenza.Presentation.ViewModels;

namespace Cadenza;

// Shows the genre order and translates WPF drag and keyboard gestures into draft moves.
public partial class GenreOrderList : UserControl
{
    private Point dragStart;
    private GenreLayoutRow? dragRow;

    public GenreOrderList() => InitializeComponent();

    private GenreLayoutViewModel Editor => (GenreLayoutViewModel)DataContext;

    // Returns focus to the selected row after the manager reloads the saved settings.
    internal void FocusSelection()
    {
        if (!IsVisible || !IsEnabled)
        {
            return;
        }

        if (Editor.SelectedItem is { } item)
        {
            Rows.ScrollIntoView(item);
        }
        Rows.Focus();
    }

    private void OnListKeyDown(object sender, KeyEventArgs args)
    {
        if (Keyboard.Modifiers != ModifierKeys.Alt)
        {
            return;
        }
        var command = (args.Key == Key.System ? args.SystemKey : args.Key) switch
        {
            Key.Up => Editor.MoveUpCommand,
            Key.Down => Editor.MoveDownCommand,
            _ => null
        };
        if (command is not null)
        {
            args.Handled = true;
            if (command.CanExecute(null))
            {
                command.Execute(null);
                Rows.ScrollIntoView(Editor.SelectedItem);
            }
        }
    }

    private void OnDragStart(object sender, MouseButtonEventArgs args)
    {
        dragStart = args.GetPosition(Rows);
        dragRow = GetContainer(args.OriginalSource)?.DataContext as GenreLayoutRow;
    }

    private void OnDragMove(object sender, MouseEventArgs args)
    {
        if (args.LeftButton != MouseButtonState.Pressed)
        {
            dragRow = null;
        }
        if (dragRow is not { } row)
        {
            return;
        }

        var offset = args.GetPosition(Rows) - dragStart;
        if (Math.Abs(offset.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(offset.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        dragRow = null;
        DragDrop.DoDragDrop(Rows, row, DragDropEffects.Move);
        HideDropLine();
    }

    private void OnDragOver(object sender, DragEventArgs args)
    {
        args.Handled = true;
        args.Effects = DragDropEffects.None;
        if (GetDrop(args) is not { } drop)
        {
            HideDropLine();
            return;
        }

        args.Effects = DragDropEffects.Move;
        RevealNeighborAtEdge(drop.Target, args.GetPosition(Rows).Y);
        var position = drop.Container.TranslatePoint(new Point(0, drop.After ? drop.Container.ActualHeight : 0), DropOverlay);
        Canvas.SetLeft(DropLine, 2);
        Canvas.SetTop(DropLine, position.Y - 1);
        DropLine.Width = Math.Max(0, drop.Container.ActualWidth - 4);
        DropLine.Visibility = Visibility.Visible;
    }

    private void RevealNeighborAtEdge(GenreLayoutRow target, double pointerY)
    {
        var offset = pointerY < 18 ? -1 : pointerY > Rows.ActualHeight - 18 ? 1 : 0;
        var index = Editor.Items.IndexOf(target) + offset;
        if (offset != 0 && index >= 0 && index < Editor.Items.Count)
        {
            Rows.ScrollIntoView(Editor.Items[index]);
        }
    }

    private void OnDragLeave(object sender, DragEventArgs args) => HideDropLine();

    private void OnDrop(object sender, DragEventArgs args)
    {
        HideDropLine();
        args.Handled = true;
        if (GetDrop(args) is { } drop)
        {
            Editor.Move(drop.Source, drop.Target, drop.After);
            Rows.ScrollIntoView(drop.Source);
        }
    }

    private (GenreLayoutRow Source, GenreLayoutRow Target, ListBoxItem Container, bool After)? GetDrop(DragEventArgs args)
    {
        if (args.Data.GetData(typeof(GenreLayoutRow)) is not GenreLayoutRow source || !Editor.Items.Contains(source)
            || GetContainer(args.OriginalSource) is not { DataContext: GenreLayoutRow target } container || source == target)
        {
            return null;
        }

        return (source, target, container, args.GetPosition(container).Y >= container.ActualHeight / 2);
    }

    private ListBoxItem? GetContainer(object originalSource) => originalSource is DependencyObject element
        ? ItemsControl.ContainerFromElement(Rows, element) as ListBoxItem : null;

    private void HideDropLine() => DropLine.Visibility = Visibility.Collapsed;
}
