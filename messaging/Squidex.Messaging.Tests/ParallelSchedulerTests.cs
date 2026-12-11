// ==========================================================================
//  Squidex Headless CMS
// ==========================================================================
//  Copyright (c) Squidex UG (haftungsbeschraenkt)
//  All rights reserved. Licensed under the MIT license.
// ==========================================================================

using Microsoft.Extensions.DependencyInjection;
using Squidex.Hosting;
using Squidex.Messaging.Implementation;
using Squidex.Messaging.Implementation.Scheduler;
using Squidex.Messaging.Internal;

namespace Squidex.Messaging;

public class ParallelSchedulerTests
{
    private sealed class SlowHandler : IMessageHandler<TestMessage>
    {
        public TaskCompletionSource Started { get; } = new TaskCompletionSource();

        public bool IsCompleted { get; private set; }

        public async Task HandleAsync(TestMessage message,
            CancellationToken ct)
        {
            Started.TrySetResult();

            await Task.Delay(500, default);

            IsCompleted = true;
        }
    }

    [Fact]
    public async Task Should_execute_actions_in_parallel()
    {
        var sut = new ParallelScheduler(4);

        var numStarted = 0;
        var allStarted = new TaskCompletionSource();

        async Task ExecuteAsync(int args, CancellationToken ct)
        {
            if (Interlocked.Increment(ref numStarted) == 4)
            {
                allStarted.TrySetResult();
            }

            // Only completes if all actions run at the same time.
            await allStarted.Task;
        }

        for (var i = 0; i < 4; i++)
        {
            await sut.ExecuteAsync(i, ExecuteAsync, default).WaitAsync(TimeSpan.FromSeconds(5));
        }

        await allStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task Should_cancel_waiting_for_free_slot()
    {
        var sut = new ParallelScheduler(1);

        var blocker = new TaskCompletionSource();

        await sut.ExecuteAsync(0, (_, _) => blocker.Task, default);

        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));

        var waitingTask = sut.ExecuteAsync(1, (_, _) => Task.CompletedTask, cts.Token);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waitingTask.WaitAsync(TimeSpan.FromSeconds(5)));

        blocker.SetResult();
    }

    [Fact]
    public async Task Should_wait_for_running_handlers_when_consumer_stops()
    {
        var channel = new ChannelName("queue");
        var transport = new CallbackTransport();
        var handler = new SlowHandler();

        var services =
            new ServiceCollection()
                .AddLogging()
                .AddMessaging()
                    .AddChannel(channel, true, options =>
                    {
                        options.Scheduler = new ParallelScheduler(2);
                    })
                    .AddHandler(handler)
                    .Services
                .AddSingleton<IMessagingTransport>(transport)
                .BuildServiceProvider();

        var consumer = services.GetRequiredService<IEnumerable<IBackgroundProcess>>().Single(x => x.Name.Contains(channel.Name, StringComparison.Ordinal));

        await consumer.StartAsync(default);

        var serializer = services.GetRequiredService<IMessagingSerializer>();
        var serialized = serializer.Serialize(new TestMessage(Guid.NewGuid(), 1));

        var headers = new TransportHeaders()
            .Set(HeaderNames.Type, serialized.TypeString)
            .Set(HeaderNames.Format, serialized.Format);

        var ack = A.Fake<IMessageAck>();

        // The parallel scheduler only queues the message, so the callback returns before the handler completes.
        await transport.Callback!(new TransportResult(new TransportMessage(serialized.Data, null, headers), null), ack, default);

        // Messages that have not been started yet are skipped when the consumer stops, but running handlers must complete.
        await handler.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));

        await consumer.StopAsync(default);

        Assert.True(handler.IsCompleted);
    }
}
