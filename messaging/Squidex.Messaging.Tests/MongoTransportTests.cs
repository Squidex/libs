// ==========================================================================
//  Squidex Headless CMS
// ==========================================================================
//  Copyright (c) Squidex UG (haftungsbeschraenkt)
//  All rights reserved. Licensed under the MIT license.
// ==========================================================================

using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using Squidex.Messaging.Implementation;
using Squidex.Messaging.Mongo;

namespace Squidex.Messaging;

[Collection(MongoMessagingCollection.Name)]
public class MongoTransportTests(MongoMessagingFixture fixture)
{
    [Fact]
    public async Task Should_create_collection_again_if_setup_failed()
    {
        var database = A.Fake<IMongoDatabase>();
        var collection = A.Fake<IMongoCollection<MongoMessage>>();

        A.CallTo(() => database.GetCollection<MongoMessage>(A<string>._, A<MongoCollectionSettings>._))
            .Returns(collection);

        // The first setup fails, e.g. because the database is not reachable for a moment.
        A.CallTo(() => collection.Indexes.CreateManyAsync(A<IEnumerable<CreateIndexModel<MongoMessage>>>._, A<CancellationToken>._))
            .Throws(new TimeoutException()).Once()
            .Then.Returns(new List<string>());

        var sut = new MongoTransport(
            database,
            A.Fake<IMessagingDataProvider>(),
            Options.Create(new MongoTransportOptions()),
            TimeProvider.System,
            A.Fake<ILogger<MongoTransport>>());

        var channel = new ChannelName("queue");
        var message = new TransportMessage([1], null, new TransportHeaders().Set(HeaderNames.Id, Guid.NewGuid()));

        await Assert.ThrowsAsync<TimeoutException>(() => sut.ProduceAsync(channel, "instance", message, default));

        await sut.ProduceAsync(channel, "instance", message, default);

        A.CallTo(() => collection.InsertOneAsync(A<MongoMessage>._, A<InsertOneOptions>._, A<CancellationToken>._))
            .MustHaveHappenedOnceExactly();
    }

    [Fact]
    public async Task Should_not_handle_prefetched_message_twice_if_it_waits_longer_than_timeout()
    {
        var sut = new MongoTransport(
            fixture.MongoDatabase,
            A.Fake<IMessagingDataProvider>(),
            Options.Create(new MongoTransportOptions
            {
                Prefetch = 3,
                PollingInterval = TimeSpan.FromSeconds(0.1),
                UpdateInterval = TimeSpan.FromSeconds(0.1),
            }),
            TimeProvider.System,
            A.Fake<ILogger<MongoTransport>>());

        var channel = new ChannelName($"queue_{Guid.NewGuid()}");

        var handled = new ConcurrentDictionary<string, int>();

        async Task HandleAsync(TransportResult result, IMessageAck ack, CancellationToken ct)
        {
            handled.AddOrUpdate((string)result.Data!, 1, (_, count) => count + 1);

            await Task.Delay(700, default);
            await ack.OnSuccessAsync(result, default);
        }

        // The cleaner resets messages that have been handled longer than the timeout.
        await using var channelDisposable = await sut.CreateChannelAsync(channel, "instance", true, new ProducerOptions { Timeout = TimeSpan.FromSeconds(1) }, default);

        for (var i = 0; i < 3; i++)
        {
            await sut.ProduceAsync(channel, "instance", new TransportMessage([1], null, new TransportHeaders().Set(HeaderNames.Id, Guid.NewGuid())), default);
        }

        // The first subscription prefetches all messages, but the last one waits longer than the timeout.
        await using var subscription1 = await sut.SubscribeAsync(channel, "instance", HandleAsync, default);

        await Task.Delay(500);

        await using var subscription2 = await sut.SubscribeAsync(channel, "instance", HandleAsync, default);

        await Task.Delay(4000);

        Assert.Equal(3, handled.Count);
        Assert.All(handled.Values, count => Assert.Equal(1, count));
    }
}
