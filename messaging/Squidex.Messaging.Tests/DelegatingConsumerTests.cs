// ==========================================================================
//  Squidex Headless CMS
// ==========================================================================
//  Copyright (c) Squidex UG (haftungsbeschraenkt)
//  All rights reserved. Licensed under the MIT license.
// ==========================================================================

using Microsoft.Extensions.DependencyInjection;
using Squidex.Hosting;
using Squidex.Messaging.Implementation;
using Squidex.Messaging.Internal;

namespace Squidex.Messaging;

public class DelegatingConsumerTests
{
    private sealed class BlockingHandler : IMessageHandler<TestMessage>
    {
        public bool IsCancelled { get; private set; }

        public async Task HandleAsync(TestMessage message,
            CancellationToken ct)
        {
            try
            {
                await Task.Delay(Timeout.Infinite, ct);
            }
            catch (OperationCanceledException)
            {
                IsCancelled = true;
                throw;
            }
        }
    }

    private sealed class RecordingHandler : IMessageHandler<TestMessage>
    {
        public bool IsCancelledOnStart { get; private set; }

        public Task HandleAsync(TestMessage message,
            CancellationToken ct)
        {
            IsCancelledOnStart = ct.IsCancellationRequested;
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task Should_apply_timeout_to_all_handlers_of_message()
    {
        var channel = new ChannelName("queue");
        var transport = new CallbackTransport();
        var handler1 = new BlockingHandler();
        var handler2 = new RecordingHandler();

        var services =
            new ServiceCollection()
                .AddLogging()
                .AddMessaging()
                    .AddChannel(channel, true, options =>
                    {
                        options.Timeout = TimeSpan.FromMilliseconds(100);
                    })
                    .AddHandler(handler1)
                    .AddHandler(handler2)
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

        // The inline scheduler runs the handlers one after another, so the second handler starts after the first one has used up the timeout.
        await transport.Callback!(new TransportResult(new TransportMessage(serialized.Data, null, headers), null), A.Fake<IMessageAck>(), default);

        Assert.True(handler1.IsCancelled);
        Assert.True(handler2.IsCancelledOnStart);
    }
}
