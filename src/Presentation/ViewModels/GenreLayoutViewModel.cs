using System.Collections.ObjectModel;
using Cadenza.Application.Models;
using Cadenza.Domain.Enums;
using Cadenza.Presentation.Commands;

namespace Cadenza.Presentation.ViewModels;

// Keeps one reorderable navigation draft and applies the order the owner can see in the list.
public sealed class GenreLayoutViewModel : ObservableObject
{
    private readonly IReadOnlyList<GenreNavigationEntry> saved;
    private readonly Func<IReadOnlyList<GenreNavigationEntry>, IReadOnlyList<GenreNavigationEntry>, Task<GenreCatalogSnapshot>> apply;
    private GenreLayoutRow? selectedItem;
    private string? error;
    private bool isBusy;

    public GenreLayoutViewModel(GenreCatalogSnapshot catalog,
        Func<IReadOnlyList<GenreNavigationEntry>, IReadOnlyList<GenreNavigationEntry>, Task<GenreCatalogSnapshot>> apply)
    {
        this.apply = apply;
        saved = catalog.NavigationLayout;
        Items = new ObservableCollection<GenreLayoutRow>(saved.Select(entry =>
            new GenreLayoutRow(entry, entry.GenreKey is { } key ? catalog.Display(new TrackGenre(key)) : "*")));
        MoveUpCommand = new RelayCommand(() => MoveBy(-1), () => CanMove(-1));
        MoveDownCommand = new RelayCommand(() => MoveBy(1), () => CanMove(1));
        AddSpacerCommand = new RelayCommand(AddSpacer, () => CanEdit);
        RemoveSpacerCommand = new RelayCommand(RemoveSpacer, () => CanEdit && SelectedItem?.Entry.SpacerId is not null);
        ApplyCommand = new AsyncRelayCommand(ApplyAsync, () => CanEdit && !saved.SequenceEqual(Items.Select(item => item.Entry)));
        selectedItem = Items.FirstOrDefault();
    }

    public ObservableCollection<GenreLayoutRow> Items { get; }
    public GenreCatalogSnapshot? CommittedCatalog { get; private set; }
    public event EventHandler? Committed;
    public RelayCommand MoveUpCommand { get; }
    public RelayCommand MoveDownCommand { get; }
    public RelayCommand AddSpacerCommand { get; }
    public RelayCommand RemoveSpacerCommand { get; }
    public AsyncRelayCommand ApplyCommand { get; }
    public string? Error { get => error; private set => SetProperty(ref error, value); }
    public bool CanEdit => !isBusy;

    public GenreLayoutRow? SelectedItem
    {
        get => selectedItem;
        set
        {
            if (SetProperty(ref selectedItem, value))
            {
                RefreshCommands();
            }
        }
    }

    public void Move(GenreLayoutRow item, GenreLayoutRow destination, bool after)
    {
        var from = Items.IndexOf(item);
        var target = Items.IndexOf(destination);
        if (!CanEdit || from < 0 || target < 0 || from == target)
        {
            return;
        }

        var insertionPoint = target + (after ? 1 : 0);
        var finalIndex = insertionPoint > from ? insertionPoint - 1 : insertionPoint;
        MoveItem(from, finalIndex);
    }

    private bool CanMove(int offset)
    {
        var index = SelectedItem is null ? -1 : Items.IndexOf(SelectedItem);
        return CanEdit && index >= 0 && index + offset >= 0 && index + offset < Items.Count;
    }

    private void MoveBy(int offset)
    {
        var index = Items.IndexOf(SelectedItem!);
        MoveItem(index, index + offset);
    }

    private void MoveItem(int from, int to)
    {
        if (from != to)
        {
            var item = Items[from];
            Items.Move(from, to);
            SelectedItem = item;
            RefreshCommands();
        }
    }

    private void AddSpacer()
    {
        var row = new GenreLayoutRow(GenreNavigationEntry.ForSpacer(Guid.NewGuid()), "*");
        var index = SelectedItem is null ? Items.Count : Items.IndexOf(SelectedItem) + 1;
        Items.Insert(index, row);
        SelectedItem = row;
        RefreshCommands();
    }

    private void RemoveSpacer()
    {
        var index = Items.IndexOf(SelectedItem!);
        Items.RemoveAt(index);
        SelectedItem = index < Items.Count ? Items[index] : Items.LastOrDefault();
        RefreshCommands();
    }

    private async Task ApplyAsync()
    {
        Error = null;
        SetBusy(true);
        try
        {
            var desired = Items.Select(item => item.Entry).ToArray();
            CommittedCatalog = await apply(saved, desired);
        }
        catch (Exception exception)
        {
            Error = exception.Message;
        }
        finally
        {
            SetBusy(false);
        }
        if (CommittedCatalog is not null)
        {
            Committed?.Invoke(this, EventArgs.Empty);
        }
    }

    private void SetBusy(bool value)
    {
        isBusy = value;
        OnPropertyChanged(nameof(CanEdit));
        RefreshCommands();
    }

    private void RefreshCommands()
    {
        MoveUpCommand.RaiseCanExecuteChanged();
        MoveDownCommand.RaiseCanExecuteChanged();
        AddSpacerCommand.RaiseCanExecuteChanged();
        RemoveSpacerCommand.RaiseCanExecuteChanged();
        ApplyCommand.RaiseCanExecuteChanged();
    }
}

// Adds a readable and accessible name to the identity used by a draft row.
public sealed record GenreLayoutRow(GenreNavigationEntry Entry, string Name)
{
    public string AccessibleName => Entry.SpacerId is not null ? "Genre spacer" : Name;
}
