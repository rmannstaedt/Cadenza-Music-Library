using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Cadenza.Presentation.ViewModels;

namespace Cadenza;

// Routes a WPF drag to the same draft that handles keyboard moves and shows the insertion line.
public partial class GenreLayoutWindow : Window
{
    private readonly GenreLayoutViewModel editor;
    private Point dragStart;
    private GenreLayoutRow? dragRow;

    public GenreLayoutWindow(GenreLayoutViewModel editor, Window owner)
    {
        this.editor = editor;
        InitializeComponent();
        Owner = owner;
        DataContext = editor;
        Loaded += (_, _) => LayoutList.Focus();
        editor.Committed += OnCommitted;
    }

    protected override void OnClosing(CancelEventArgs args)
    {
        base.OnClosing(args);
        args.Cancel |= !editor.CanEdit;
    }

    protected override void OnClosed(EventArgs args)
    {
        editor.Committed -= OnCommitted;
        base.OnClosed(args);
    }

    private void OnCommitted(object? sender, EventArgs args) => DialogResult = true;

    private void OnLayoutKeyDown(object sender, KeyEventArgs args)
    {
        if (Keyboard.Modifiers != ModifierKeys.Alt)
        {
            return;
        }
        var command = (args.Key == Key.System ? args.SystemKey : args.Key) switch
        {
            Key.Up => editor.MoveUpCommand,
            Key.Down => editor.MoveDownCommand,
            _ => null
        };
        if (command is not null)
        {
            args.Handled = true;
            if (command.CanExecute(null))
            {
                command.Execute(null);
                LayoutList.ScrollIntoView(editor.SelectedItem);
            }
        }
    }

    private void OnDragStart(object sender, MouseButtonEventArgs args)
    {
        dragStart = args.GetPosition(LayoutList);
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

        var offset = args.GetPosition(LayoutList) - dragStart;
        if (Math.Abs(offset.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(offset.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        dragRow = null;
        DragDrop.DoDragDrop(LayoutList, row, DragDropEffects.Move);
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
        RevealNeighborAtEdge(drop.Target, args.GetPosition(LayoutList).Y);
        var position = drop.Container.TranslatePoint(new Point(0, drop.After ? drop.Container.ActualHeight : 0), DropOverlay);
        Canvas.SetLeft(DropLine, 2);
        Canvas.SetTop(DropLine, position.Y - 1);
        DropLine.Width = Math.Max(0, drop.Container.ActualWidth - 4);
        DropLine.Visibility = Visibility.Visible;
    }

    private void RevealNeighborAtEdge(GenreLayoutRow target, double pointerY)
    {
        var offset = pointerY < 18 ? -1 : pointerY > LayoutList.ActualHeight - 18 ? 1 : 0;
        var index = editor.Items.IndexOf(target) + offset;
        if (offset != 0 && index >= 0 && index < editor.Items.Count)
        {
            LayoutList.ScrollIntoView(editor.Items[index]);
        }
    }

    private void OnDragLeave(object sender, DragEventArgs args) => HideDropLine();

    private void OnDrop(object sender, DragEventArgs args)
    {
        HideDropLine();
        args.Handled = true;
        if (GetDrop(args) is { } drop)
        {
            editor.Move(drop.Source, drop.Target, drop.After);
            LayoutList.ScrollIntoView(drop.Source);
        }
    }

    private (GenreLayoutRow Source, GenreLayoutRow Target, ListBoxItem Container, bool After)? GetDrop(DragEventArgs args)
    {
        if (args.Data.GetData(typeof(GenreLayoutRow)) is not GenreLayoutRow source || !editor.Items.Contains(source)
            || GetContainer(args.OriginalSource) is not { DataContext: GenreLayoutRow target } container || source == target)
        {
            return null;
        }

        return (source, target, container, args.GetPosition(container).Y >= container.ActualHeight / 2);
    }

    private ListBoxItem? GetContainer(object originalSource) => originalSource is DependencyObject element
        ? ItemsControl.ContainerFromElement(LayoutList, element) as ListBoxItem : null;

    private void HideDropLine() => DropLine.Visibility = Visibility.Collapsed;
}
