using EgsLibraryImporter.Presentation;
using EgsLibraryImporter.Presentation.Infrastructure;
using EgsLibraryImporter.Presentation.Text;

namespace EgsLibraryImporter.Core.Tests.Presentation;

public sealed class InfrastructureTests
{
    [Fact]
    public async Task AsyncCommand_DoesNotStartTwice_WhileRunning()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var starts = 0;
        var errors = new List<Exception>();
        var command = new AsyncCommand(
            async () =>
            {
                Interlocked.Increment(ref starts);
                await gate.Task;
            },
            null,
            errors.Add);
        var changes = 0;
        command.CanExecuteChanged += (_, _) => changes++;

        var first = command.ExecuteAsync();
        Assert.True(command.IsRunning);
        Assert.False(command.CanExecute(null));
        command.Execute(null);
        await command.ExecuteAsync();
        Assert.Equal(1, starts);

        gate.SetResult();
        await first;

        Assert.False(command.IsRunning);
        Assert.True(command.CanExecute(null));
        Assert.Equal(2, changes);
        Assert.Empty(errors);
    }

    [Fact]
    public async Task AsyncCommand_ExceptionGoesToTheHandler_AndRunningIsReset()
    {
        var errors = new List<Exception>();
        var command = new AsyncCommand(
            async () =>
            {
                await Task.Yield();
                throw new InvalidOperationException("boom");
            },
            null,
            errors.Add);

        await command.ExecuteAsync();

        Assert.False(command.IsRunning);
        Assert.Equal("boom", Assert.Single(errors).Message);

        var sync = new AsyncCommand(() => throw new InvalidOperationException("sync boom"), null, errors.Add);
        await sync.ExecuteAsync();
        Assert.Equal(2, errors.Count);
        Assert.False(sync.IsRunning);
    }

    [Fact]
    public async Task AsyncCommand_ThrowingHandlerOrCanExecute_NeverEscapes()
    {
        var command = new AsyncCommand(() => throw new InvalidOperationException("x"), () => true, _ => throw new InvalidOperationException("handler"));
        await command.ExecuteAsync();
        Assert.False(command.IsRunning);

        var errors = new List<Exception>();
        var guarded = new AsyncCommand(() => Task.CompletedTask, () => throw new InvalidOperationException("can"), errors.Add);
        Assert.False(guarded.CanExecute(null));
        Assert.Single(errors);
    }

    [Fact]
    public void RelayCommand_ExceptionGoesToTheHandler()
    {
        var errors = new List<Exception>();
        var command = new RelayCommand(() => throw new InvalidOperationException("relay"), null, errors.Add);

        command.Execute(null);

        Assert.Equal("relay", Assert.Single(errors).Message);
    }

    [Fact]
    public void UiProgress_WithoutContext_CallsAtOnce_AndSwallowsHandlerErrors()
    {
        var seen = new List<int>();
        var errors = new List<Exception>();
        var progress = new UiProgress<int>(
            v =>
            {
                seen.Add(v);
                if (v == 2)
                {
                    throw new InvalidOperationException("handler");
                }
            },
            errors.Add);

        ((IProgress<int>)progress).Report(1);
        ((IProgress<int>)progress).Report(2);

        Assert.Equal(new[] { 1, 2 }, seen);
        Assert.Single(errors);
    }

    [Fact]
    public void UiProgress_PostsToTheContextCapturedAtCreation()
    {
        var context = new QueueContext();
        var previous = SynchronizationContext.Current;
        UiProgress<int> progress;
        SynchronizationContext.SetSynchronizationContext(context);
        var seen = new List<int>();
        try
        {
            progress = new UiProgress<int>(seen.Add);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        var reporter = new Thread(() => ((IProgress<int>)progress).Report(7));
        reporter.Start();
        reporter.Join();

        Assert.Empty(seen);
        context.RunAll();
        Assert.Equal(new[] { 7 }, seen);
    }

    [Fact]
    public void BusyTracker_AllowsOneOperation_AndRaisesChanges()
    {
        var busy = new BusyTracker();
        var recorder = new PropertyRecorder(busy);

        var scope = busy.TryBegin("first");
        Assert.NotNull(scope);
        Assert.True(busy.IsBusy);
        Assert.Equal("first", busy.CurrentActivity);
        Assert.Null(busy.TryBegin("second"));
        busy.Update("first, step two");
        Assert.Equal("first, step two", busy.CurrentActivity);

        scope.Dispose();
        scope.Dispose();
        Assert.False(busy.IsBusy);
        Assert.Null(busy.CurrentActivity);
        busy.Update("ignored");
        Assert.Null(busy.CurrentActivity);
        Assert.Contains(nameof(BusyTracker.IsBusy), recorder.Names);
        Assert.Contains(nameof(BusyTracker.CurrentActivity), recorder.Names);
    }

    [Fact]
    public void NotificationCenter_SkipsRepeats_KeepsTheNewest_AndDismisses()
    {
        var center = new NotificationCenter();
        var one = new Notification(NotificationSeverity.Info, "t", "m");
        center.Add(one);
        center.Add(one with { });
        Assert.Single(center.Items);

        for (var i = 0; i < NotificationCenter.MaxItems + 5; i++)
        {
            center.Add(new Notification(NotificationSeverity.Info, "t" + i, "m"));
        }

        Assert.Equal(NotificationCenter.MaxItems, center.Items.Count);
        Assert.Equal("t" + (NotificationCenter.MaxItems + 4), center.Items[^1].Title);

        var last = center.Items[^1];
        center.DismissCommand.Execute(last);
        Assert.DoesNotContain(last, center.Items);
        center.ClearCommand.Execute(null);
        Assert.False(center.HasItems);

        center.ReportUnexpected(new InvalidOperationException("CORE-DETAIL"));
        var error = Assert.Single(center.Items);
        Assert.Equal(UiText.UnexpectedErrorTitle, error.Title);
        Assert.Contains("CORE-DETAIL", error.Details, StringComparison.Ordinal);
        Assert.DoesNotContain("CORE-DETAIL", error.Message, StringComparison.Ordinal);
    }

    /// <summary>A synchronization context that queues posts until <see cref="RunAll"/>.</summary>
    private sealed class QueueContext : SynchronizationContext
    {
        private readonly Queue<(SendOrPostCallback Callback, object? State)> _queue = new();

        public override void Post(SendOrPostCallback d, object? state)
        {
            lock (_queue)
            {
                _queue.Enqueue((d, state));
            }
        }

        public void RunAll()
        {
            while (true)
            {
                (SendOrPostCallback Callback, object? State) item;
                lock (_queue)
                {
                    if (_queue.Count == 0)
                    {
                        return;
                    }

                    item = _queue.Dequeue();
                }

                item.Callback(item.State);
            }
        }
    }
}
