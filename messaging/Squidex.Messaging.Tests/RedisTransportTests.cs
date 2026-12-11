// ==========================================================================
//  Squidex Headless CMS
// ==========================================================================
//  Copyright (c) Squidex UG (haftungsbeschraenkt)
//  All rights reserved. Licensed under the MIT license.
// ==========================================================================

using Microsoft.Extensions.DependencyInjection;
using Squidex.Hosting;
using Squidex.Messaging.Redis;
using StackExchange.Redis;
using TestHelpers;

namespace Squidex.Messaging;

public class RedisTransportTests(RedisFixture fixture) : IClassFixture<RedisFixture>
{
    [Fact]
    public async Task Should_not_drain_queue_when_subscription_is_stopped()
    {
        var sut = await CreateTransportAsync();

        var channel = new ChannelName($"queue_{Guid.NewGuid()}");

        for (var i = 0; i < 50; i++)
        {
            await sut.ProduceAsync(channel, "instance", new TransportMessage([1], null, []), default);
        }

        var numHandled = 0;
        var numIgnored = 0;

        var subscription = await sut.SubscribeAsync(channel, "instance", async (result, ack, ct) =>
        {
            // The consumer ignores messages after it has been stopped.
            if (ct.IsCancellationRequested)
            {
                Interlocked.Increment(ref numIgnored);
                return;
            }

            Interlocked.Increment(ref numHandled);
            await Task.Delay(20, default);
        }, default);

        await Task.Delay(500);
        await subscription.DisposeAsync();

        // Only the message that is popped at the moment of the shutdown might be lost.
        Assert.True(numIgnored <= 1, $"{numIgnored} messages have been popped and ignored.");
        Assert.True(numHandled < 50);
    }

    private async Task<RedisTransport> CreateTransportAsync()
    {
        var services =
            new ServiceCollection()
                .AddLogging()
                .AddMessaging()
                .AddRedisTransport(TestUtils.Configuration, options =>
                {
                    options.PollingInterval = TimeSpan.FromSeconds(0.1);
                    options.ConnectionFactory = log =>
                    {
                        return Task.FromResult<IConnectionMultiplexer>(fixture.Connection);
                    };
                })
                .Services
                .BuildServiceProvider();

        var transport = services.GetRequiredService<RedisTransport>();

        await ((IInitializable)transport).InitializeAsync(default);

        return transport;
    }
}
