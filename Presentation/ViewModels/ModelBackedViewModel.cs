using System.Runtime.CompilerServices;

namespace MusicLibrary.Presentation.ViewModels;

public abstract class ModelBackedViewModel<TModel> : ObservableObject
{
    protected ModelBackedViewModel(TModel model)
    {
        Model = model;
    }

    protected TModel Model { get; }

    protected bool SetModelProperty<T>(
        T currentValue,
        T newValue,
        Action<T> updateModel,
        [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(currentValue, newValue))
        {
            return false;
        }

        updateModel(newValue);
        OnPropertyChanged(propertyName);
        return true;
    }
}
