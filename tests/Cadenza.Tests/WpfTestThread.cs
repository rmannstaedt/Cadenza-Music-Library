using System.Runtime.ExceptionServices;
using System.Windows.Threading;
using FluentAssertions;

namespace Cadenza.Tests;

internal static class WpfTestThread
{
    public static void RunWithDispatcher(Func<Task> action)
    {
        Run(() =>
        {
            var dispatcher = Dispatcher.CurrentDispatcher;
            var frame = new DispatcherFrame();
            ExceptionDispatchInfo? failure = null;
            dispatcher.BeginInvoke(new Action(async () =>
            {
                try
                {
                    await action();
                }
                catch (Exception exception)
                {
                    failure = ExceptionDispatchInfo.Capture(exception);
                }
                finally
                {
                    frame.Continue = false;
                }
            }));
            Dispatcher.PushFrame(frame);
            failure?.Throw();
        });
    }

    public static void Run(Action action)
    {
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception exception)
            {
                failure = ExceptionDispatchInfo.Capture(exception);
            }
            finally
            {
                Dispatcher.CurrentDispatcher.InvokeShutdown();
            }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join(TimeSpan.FromSeconds(15)).Should().BeTrue("the isolated WPF operation must finish");
        failure?.Throw();
    }
}
