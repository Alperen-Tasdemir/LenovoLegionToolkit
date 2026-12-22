using System;
using System.Threading.Tasks;
using Avalonia.Threading;
using LenovoLegionToolkit.Lib.Utils;

namespace LenovoLegionToolkit.Avalonia.Services;

public sealed class AvaloniaMainThreadDispatcher : IMainThreadDispatcher
{
    public void Dispatch(Action callback)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            callback();
            return;
        }

        Dispatcher.UIThread.Invoke(callback);
    }

    public Task DispatchAsync(Func<Task> callback)
    {
        if (Dispatcher.UIThread.CheckAccess())
            return callback();

        return Dispatcher.UIThread.InvokeAsync(callback);
    }
}
