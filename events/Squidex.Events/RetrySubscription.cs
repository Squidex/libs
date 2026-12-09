// ==========================================================================
//  Squidex Headless CMS
// ==========================================================================
//  Copyright (c) Squidex UG (haftungsbeschraenkt)
//  All rights reserved. Licensed under the MIT license.
// ==========================================================================

using Squidex.Events.Utils;

namespace Squidex.Events;

public sealed class RetrySubscription<T> : IEventSubscription, IEventSubscriber<T>
{
    private readonly RetryWindow retryWindow = new RetryWindow(TimeSpan.FromMinutes(5), 5);
    private readonly CancellationTokenSource disposeToken = new CancellationTokenSource();
    private readonly IEventSubscriber<T> eventSubscriber;
    private readonly EventSubscriptionSource<T> eventSource;
    private IEventSubscription? currentSubscription;
    private bool isSubscribing;
    private bool isFailedWhileSubscribing;

    public int ReconnectWaitMs { get; set; } = 5000;

    public bool IsSubscribed => currentSubscription != null;

    public RetrySubscription(IEventSubscriber<T> eventSubscriber,
        EventSubscriptionSource<T> eventSource)
    {
        ArgumentNullException.ThrowIfNull(eventSubscriber);
        ArgumentNullException.ThrowIfNull(eventSource);

        this.eventSubscriber = eventSubscriber;
        this.eventSource = eventSource;

        Subscribe();
    }

    public void Dispose()
    {
        lock (retryWindow)
        {
            disposeToken.Cancel();
        }

        Unsubscribe();
    }

    private void Subscribe()
    {
        lock (retryWindow)
        {
            // Never resurrect the subscription after it has been disposed during the reconnect delay.
            if (currentSubscription != null || disposeToken.IsCancellationRequested)
            {
                return;
            }

            // The source can raise events and errors before it returns the subscription.
            IEventSubscription subscription;
            try
            {
                isSubscribing = true;
                isFailedWhileSubscribing = false;

                subscription = eventSource(this);
            }
            finally
            {
                isSubscribing = false;
            }

            if (isFailedWhileSubscribing)
            {
                // The error handler has already scheduled the reconnect.
                subscription.Dispose();
                return;
            }

            currentSubscription = subscription;
        }
    }

    private bool IsCurrent(IEventSubscription subscription)
    {
        // Other threads wait here until the subscription has been assigned.
        lock (retryWindow)
        {
            if (isSubscribing)
            {
                return !isFailedWhileSubscribing;
            }

            return ReferenceEquals(subscription, currentSubscription);
        }
    }

    private bool TryUnsubscribeFailed(IEventSubscription subscription)
    {
        lock (retryWindow)
        {
            if (!IsCurrent(subscription))
            {
                return false;
            }

            if (isSubscribing)
            {
                isFailedWhileSubscribing = true;
                return true;
            }

            Unsubscribe();
            return true;
        }
    }

    private void Unsubscribe()
    {
        lock (retryWindow)
        {
            if (currentSubscription == null)
            {
                return;
            }

            // Clear the field first, so that callbacks during disposal are ignored.
            var subscription = currentSubscription;
            currentSubscription = null;

            subscription.Dispose();
        }
    }

    public void WakeUp()
    {
        currentSubscription?.WakeUp();
    }

    public ValueTask CompleteAsync()
    {
        return currentSubscription?.CompleteAsync() ?? default;
    }

    async ValueTask IEventSubscriber<T>.OnNextAsync(IEventSubscription subscription, T @event)
    {
        if (!IsCurrent(subscription))
        {
            return;
        }

        await eventSubscriber.OnNextAsync(this, @event);
    }

    async ValueTask IEventSubscriber<T>.OnErrorAsync(IEventSubscription subscription, SubscriptionException exception)
    {
        // Only a stopped subscription is ignored, everything else (including timeouts) is a real error.
        if (exception is SubscriptionStoppedException)
        {
            return;
        }

        if (!TryUnsubscribeFailed(subscription))
        {
            return;
        }

        if (!retryWindow.CanRetryAfterFailure())
        {
            await eventSubscriber.OnErrorAsync(this, exception);
            return;
        }

        try
        {
            await Task.Delay(ReconnectWaitMs, disposeToken.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        Subscribe();
    }
}
