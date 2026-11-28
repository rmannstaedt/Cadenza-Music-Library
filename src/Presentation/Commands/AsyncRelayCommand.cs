using System.Windows.Input;

namespace Cadenza.Presentation.Commands;

// Adapts asynchronous view actions to WPF commands and prevents duplicate execution while one is running.
public sealed class AsyncRelayCommand : ICommand
{
    private readonly Func<Task> execute;
    private readonly Func<bool>? canExecute;
    private readonly Action<Exception>? handleException;
    private bool isExecuting;

    // Accepts an asynchronous action, its availability rule, and an optional application error callback.
    public AsyncRelayCommand(
        Func<Task> execute,
        Func<bool>? canExecute = null,
        Action<Exception>? handleException = null)
    {
        this.execute = execute;
        this.canExecute = canExecute;
        this.handleException = handleException;
    }

    public event EventHandler? CanExecuteChanged;

    // Keeps the action disabled until the current execution finishes and the caller's conditions allow another.
    public bool CanExecute(object? parameter)
    {
        return !isExecuting && (canExecute?.Invoke() ?? true);
    }

    // Runs the action once, routes handled errors to the owner, and restores command availability in cleanup.
    public async void Execute(object? parameter)
    {
        if (!CanExecute(parameter))
        {
            return;
        }

        isExecuting = true;
        RaiseCanExecuteChanged();

        try
        {
            await execute();
        }
        catch (Exception exception)
        {
            if (handleException is null)
            {
                // Preserve WPF command failure behavior unless a caller supplies an explicit policy.
                throw;
            }

            handleException(exception);
        }
        finally
        {
            isExecuting = false;
            RaiseCanExecuteChanged();
        }
    }

    // Prompts bound controls to reevaluate the action when its dependent state changes.
    public void RaiseCanExecuteChanged()
    {
        CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }
}
