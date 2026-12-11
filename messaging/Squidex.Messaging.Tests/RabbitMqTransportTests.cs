// ==========================================================================
//  Squidex Headless CMS
// ==========================================================================
//  Copyright (c) Squidex UG (haftungsbeschraenkt)
//  All rights reserved. Licensed under the MIT license.
// ==========================================================================

using Microsoft.Extensions.DependencyInjection;
using RabbitMQ.Client;
using Squidex.Hosting;
using TestHelpers;

namespace Squidex.Messaging;

public class RabbitMqTransportTests(RabbitMqFixture fixture) : IClassFixture<RabbitMqFixture>
{
    [Fact]
    public async Task Should_publish_persistent_messages()
    {
        var services =
            new ServiceCollection()
                .AddLogging()
                .AddMessaging()
                .AddRabbitMqTransport(TestUtils.Configuration, options =>
                {
                    options.Uri = new Uri(fixture.RabbitMq.GetConnectionString());
                })
                .Services
                .BuildServiceProvider();

        foreach (var initializable in services.GetRequiredService<IEnumerable<IInitializable>>())
        {
            await initializable.InitializeAsync(default);
        }

        var sut = services.GetRequiredService<IMessagingTransport>();

        var channel = new ChannelName($"queue_{Guid.NewGuid()}");

        await sut.CreateChannelAsync(channel, "instance", false, new ProducerOptions(), default);
        await sut.ProduceAsync(channel, "instance", new TransportMessage([1], null, []), default);

        var connectionFactory = new ConnectionFactory { Uri = new Uri(fixture.RabbitMq.GetConnectionString()) };

        await using var connection = await connectionFactory.CreateConnectionAsync();
        await using var connectionChannel = await connection.CreateChannelAsync();

        var result = await connectionChannel.BasicGetAsync(channel.Name, true);

        // The queue is durable, but the messages are only kept when the broker restarts if they are persistent.
        Assert.NotNull(result);
        Assert.True(result.BasicProperties.Persistent);
    }
}
