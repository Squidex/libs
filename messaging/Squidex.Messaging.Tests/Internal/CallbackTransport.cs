// ==========================================================================
//  Squidex Headless CMS
// ==========================================================================
//  Copyright (c) Squidex UG (haftungsbeschraenkt)
//  All rights reserved. Licensed under the MIT license.
// ==========================================================================

using Squidex.Messaging.Implementation;

namespace Squidex.Messaging.Internal;

internal sealed class CallbackTransport : IMessagingTransport
{
    public MessageTransportCallback? Callback { get; private set; }

    public Task InitializeAsync(CancellationToken ct)
    {
        return Task.CompletedTask;
    }

    public Task ReleaseAsync(CancellationToken ct)
    {
        return Task.CompletedTask;
    }

    public Task<IAsyncDisposable?> CreateChannelAsync(ChannelName channel, string instanceName, bool consume, ProducerOptions producerOptions,
        CancellationToken ct)
    {
        return Task.FromResult<IAsyncDisposable?>(null);
    }

    public Task ProduceAsync(ChannelName channel, string instanceName, TransportMessage transportMessage,
        CancellationToken ct)
    {
        return Task.CompletedTask;
    }

    public Task<IAsyncDisposable> SubscribeAsync(ChannelName channel, string instanceName, MessageTransportCallback callback,
        CancellationToken ct)
    {
        Callback = callback;

        return Task.FromResult<IAsyncDisposable>(new DelegateAsyncDisposable(() => default));
    }
}
