// ==========================================================================
//  Squidex Headless CMS
// ==========================================================================
//  Copyright (c) Squidex UG (haftungsbeschraenkt)
//  All rights reserved. Licensed under the MIT license.
// ==========================================================================

using Microsoft.Extensions.Logging;
using MongoDB.Driver;
using Squidex.Hosting;

namespace Squidex.Messaging.Mongo;

internal sealed class MongoSubscription : IAsyncDisposable, IMessageAck
{
    private static readonly UpdateDefinitionBuilder<MongoMessage> Update = Builders<MongoMessage>.Update;
    private static readonly FilterDefinitionBuilder<MongoMessage> Filter = Builders<MongoMessage>.Filter;
    private readonly FilterDefinition<MongoMessage> unhandledFilter;
    private readonly string? channelName;
    private readonly IMongoCollection<MongoMessage> collection;
    private readonly MongoTransportOptions options;
    private readonly TimeProvider timeProvider;
    private readonly SimpleTimer timer;
    private readonly ILogger log;

    public MongoSubscription(
        MessageTransportCallback callback,
        IMongoCollection<MongoMessage> collection,
        string? channelName,
        string? queueFilter,
        MongoTransportOptions options,
        TimeProvider timeProvider,
        ILogger log)
    {
        this.channelName = channelName;
        this.collection = collection;
        this.log = log;
        this.options = options;
        this.timeProvider = timeProvider;

        // Build the constant part of the filter once. A LINQ expression would have to be translated to
        // BSON by the driver on every single poll, forever, even when the queue is empty.
        unhandledFilter =
            queueFilter != null
                ? Filter.And(
                    Filter.Eq(x => x.TimeHandled, null),
                    Filter.Eq(x => x.QueueName, queueFilter))
                : Filter.And(
                    Filter.Eq(x => x.TimeHandled, null),
                    Filter.Ne(x => x.QueueName, null));

        timer = new SimpleTimer(async ct =>
        {
            while (await PollMessageAsync(callback, ct))
            {
                // If we have received a message it is very likely to fetch another one, so we loop until the queue is empty.
            }
        }, options.PollingInterval, log);
    }

    private Task<bool> PollMessageAsync(MessageTransportCallback callback,
        CancellationToken ct)
    {
        if (options.Prefetch <= 0)
        {
            return PollNormalAsync(callback, ct);
        }

        return PollPrefetchAsync(callback, ct);
    }

    private async Task<bool> PollNormalAsync(MessageTransportCallback callback,
        CancellationToken ct)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;

        // We can fetch an document in one go with this operation.
        var mongoMessage =
            await collection.FindOneAndUpdateAsync(CreateFilter(now),
                Update
                    .Set(x => x.TimeHandled, now),
                cancellationToken: ct);

        if (mongoMessage == null || ct.IsCancellationRequested)
        {
            return false;
        }

        await callback(mongoMessage.ToTransportResult(), this, ct);
        return true;
    }

    private async Task<bool> PollPrefetchAsync(MessageTransportCallback callback,
        CancellationToken ct)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;

        // There is no way to limit the updates, therefore we have to query candidates first.
        var candidates =
            await collection.Find(CreateFilter(now))
                .Limit(options.Prefetch)
                .Project<MongoMessageId>(Builders<MongoMessage>.Projection.Include(x => x.Id))
                .ToListAsync(ct);

        if (candidates.Count == 0 || ct.IsCancellationRequested)
        {
            return false;
        }

        var ids = candidates.Select(x => x.Id).ToList();

        // We cannot modify many documents at the same time and return them, therefore we try this approach.
        var updateId = Guid.NewGuid().ToString();

        var update =
            await collection.UpdateManyAsync(Filter.And(Filter.In(x => x.Id, ids), Filter.Eq(x => x.PrefetchId, null)),
                Update
                    .Set(x => x.TimeHandled, now)
                    .Set(x => x.PrefetchId, updateId),
                cancellationToken: ct);

        // If nothing has been updated, the documents have been fetched by another consumer.
        if (ct.IsCancellationRequested || (update.IsModifiedCountAvailable && update.ModifiedCount == 0))
        {
            return false;
        }

        // Get the documents that just have been updated.
        var mongoMessages =
            await collection.Find(Filter.Eq(x => x.PrefetchId, updateId))
                .ToListAsync(ct);

        if (mongoMessages.Count == 0)
        {
            return false;
        }

        for (var i = 0; i < mongoMessages.Count; i++)
        {
            if (ct.IsCancellationRequested)
            {
                return false;
            }

            var mongoMessage = mongoMessages[i];

            // The first message has just been claimed. The others might have been reset by the cleaner while we handled the previous messages.
            if (i > 0 && !await ClaimPrefetchedAsync(mongoMessage.Id, updateId, ct))
            {
                continue;
            }

            await callback(mongoMessage.ToTransportResult(), this, ct);
        }

        return true;
    }

    private async Task<bool> ClaimPrefetchedAsync(string id, string prefetchId,
        CancellationToken ct)
    {
        // Also restarts the timeout, because the message is only handled from now on.
        var update =
            await collection.UpdateOneAsync(Filter.And(Filter.Eq(x => x.Id, id), Filter.Eq(x => x.PrefetchId, prefetchId)),
                Update
                    .Set(x => x.TimeHandled, timeProvider.GetUtcNow().UtcDateTime),
                cancellationToken: ct);

        return !update.IsAcknowledged || update.MatchedCount > 0;
    }

    private FilterDefinition<MongoMessage> CreateFilter(DateTime now)
    {
        return Filter.And(unhandledFilter, Filter.Gt(x => x.TimeToLive, now));
    }

    public ValueTask DisposeAsync()
    {
        return timer.DisposeAsync();
    }

    public async Task OnErrorAsync(TransportResult result,
        CancellationToken ct)
    {
        if (timer.IsDisposed)
        {
            return;
        }

        if (result.Data is not string id)
        {
            LogMessages.TransportMessageHasNoMongoDbId(log);
            return;
        }

        try
        {
            await collection.UpdateOneAsync(Filter.Eq(x => x.Id, id), Update.Set(x => x.TimeHandled, null), null, ct);
        }
        catch (Exception ex)
        {
            LogMessages.FailedToPutMessageBackIntoQueue(log, ex, channelName);
        }
    }

    public async Task OnSuccessAsync(TransportResult result,
        CancellationToken ct)
    {
        if (timer.IsDisposed)
        {
            return;
        }

        if (result.Data is not string id)
        {
            LogMessages.TransportMessageHasNoMongoDbId(log);
            return;
        }

        try
        {
            await collection.DeleteOneAsync(Filter.Eq(x => x.Id, id), ct);
        }
        catch (Exception ex)
        {
            LogMessages.FailedToRemoveMessageFromQueue(log, ex, channelName);
        }
    }
}
