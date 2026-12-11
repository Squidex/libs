// ==========================================================================
//  Squidex Headless CMS
// ==========================================================================
//  Copyright (c) Squidex UG (haftungsbeschraenkt)
//  All rights reserved. Licensed under the MIT license.
// ==========================================================================

using Microsoft.Extensions.DependencyInjection;
using Squidex.Hosting;
using TestHelpers;

namespace Squidex.Messaging;

[Trait("Category", "Dependencies")]
public class KafkaTransportTests(KafkaFixture fixture) : IClassFixture<KafkaFixture>
{
    [Fact]
    public async Task Should_consume_messages_after_consume_error()
    {
        var services =
            new ServiceCollection()
                .AddLogging()
                .AddMessaging()
                .AddKafkaTransport(TestUtils.Configuration, options =>
                {
                    options.BootstrapServers = fixture.Kafka.GetBootstrapAddress();
                    options.GroupId = Guid.NewGuid().ToString();
                    options.TopicMetadataRefreshIntervalMs = 1000;
                })
                .Services
                .BuildServiceProvider();

        foreach (var initializable in services.GetRequiredService<IEnumerable<IInitializable>>())
        {
            await initializable.InitializeAsync(default);
        }

        var sut = services.GetRequiredService<IMessagingTransport>();

        // The topic does not exist yet, so the first consume calls fail.
        var channel = new ChannelName($"topic_{Guid.NewGuid()}");

        var received = new TaskCompletionSource();

        await using var subscription = await sut.SubscribeAsync(channel, "instance", (result, ack, ct) =>
        {
            received.TrySetResult();
            return Task.CompletedTask;
        }, default);

        await Task.Delay(3000);

        await sut.ProduceAsync(channel, "instance", new TransportMessage([1], null, []), default);

        await received.Task.WaitAsync(TimeSpan.FromSeconds(30));
    }
}
