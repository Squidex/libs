// ==========================================================================
//  Squidex Headless CMS
// ==========================================================================
//  Copyright (c) Squidex UG (haftungsbeschraenkt)
//  All rights reserved. Licensed under the MIT license.
// ==========================================================================

namespace Squidex.Events;

public class RetrySubscriptionTests
{
    private readonly IEventStore eventStore = A.Fake<IEventStore>();
    private readonly IEventSubscriber<StoredEvent> eventSubscriber = A.Fake<IEventSubscriber<StoredEvent>>();
    private readonly IEventSubscription eventSubscription = A.Fake<IEventSubscription>();
    private readonly IEventSubscriber<StoredEvent> sutSubscriber;
    private readonly RetrySubscription<StoredEvent> sut;

    public RetrySubscriptionTests()
    {
        A.CallTo(() => eventStore.CreateSubscription(A<IEventSubscriber<StoredEvent>>._, A<StreamFilter>._, A<StreamPosition>._))
            .Returns(eventSubscription);

        sut = new RetrySubscription<StoredEvent>(eventSubscriber, s => eventStore.CreateSubscription(s, default)) { ReconnectWaitMs = 50 };
        sutSubscriber = sut;
    }

    [Fact]
    public void Should_subscribe_after_constructor()
    {
        sut.Dispose();

        A.CallTo(() => eventStore.CreateSubscription(sut, A<StreamFilter>._, A<StreamPosition>._))
            .MustHaveHappened();
    }

    [Fact]
    public async Task Should_reopen_subscription_once_if_exception_is_retrieved()
    {
        var ex = new SubscriptionException("Error");

        await OnErrorAsync(eventSubscription, ex, times: 1);

        await Task.Delay(1000);

        sut.Dispose();

        A.CallTo(() => eventSubscription.Dispose())
            .MustHaveHappened(2, Times.Exactly);

        A.CallTo(() => eventStore.CreateSubscription(A<IEventSubscriber<StoredEvent>>._, A<StreamFilter>._, A<StreamPosition>._))
            .MustHaveHappened(2, Times.Exactly);

        A.CallTo(() => eventSubscriber.OnErrorAsync(eventSubscription, A<SubscriptionException>._))
            .MustNotHaveHappened();
    }

    [Fact]
    public async Task Should_not_reopen_subscription_if_disposed_while_waiting_for_reconnect()
    {
        sut.ReconnectWaitMs = 500;

        var reconnectTask = OnErrorAsync(eventSubscription, new SubscriptionException("Error"), times: 1);

        sut.Dispose();

        await reconnectTask;
        await Task.Delay(1000);

        Assert.False(sut.IsSubscribed);

        A.CallTo(() => eventStore.CreateSubscription(A<IEventSubscriber<StoredEvent>>._, A<StreamFilter>._, A<StreamPosition>._))
            .MustHaveHappenedOnceExactly();
    }

    [Fact]
    public async Task Should_forward_error_from_inner_subscription_if_failed_often()
    {
        var ex = new SubscriptionException("Error");

        await OnErrorAsync(eventSubscription, ex, times: 6);

        sut.Dispose();

        A.CallTo(() => eventSubscriber.OnErrorAsync(sut, ex))
            .MustHaveHappened();
    }

    [Fact]
    public async Task Should_ignore_stopped_error_from_inner_subscription_if_failed_often()
    {
        var ex = new SubscriptionStoppedException();

        await OnErrorAsync(eventSubscription, ex, times: 6);

        sut.Dispose();

        A.CallTo(() => eventSubscriber.OnErrorAsync(sut, ex))
            .MustNotHaveHappened();

        A.CallTo(() => eventSubscription.Dispose())
            .MustHaveHappenedOnceExactly();
    }

    [Fact]
    public async Task Should_forward_cancellation_error_from_inner_subscription_if_failed_often()
    {
        var ex = new SubscriptionException(new OperationCanceledException());

        await OnErrorAsync(eventSubscription, ex, times: 6);

        sut.Dispose();

        A.CallTo(() => eventSubscriber.OnErrorAsync(sut, ex))
            .MustHaveHappened();
    }

    [Fact]
    public async Task Should_not_forward_error_if_exception_is_raised_after_unsubscribe()
    {
        var ex = new SubscriptionException("Error");

        await OnErrorAsync(eventSubscription, ex, times: 1);

        sut.Dispose();

        A.CallTo(() => eventSubscriber.OnErrorAsync(eventSubscription, A<SubscriptionException>._))
            .MustNotHaveHappened();
    }

    [Fact]
    public async Task Should_forward_event_from_inner_subscription()
    {
        var @event = new StoredEvent("Stream", "1", 2, new EventData("Type", [], "Payload"));

        await OnNextAsync(eventSubscription, @event);

        sut.Dispose();

        A.CallTo(() => eventSubscriber.OnNextAsync(sut, @event))
            .MustHaveHappened();
    }

    [Fact]
    public async Task Should_not_forward_event_if_message_is_from_another_subscription()
    {
        var @event = new StoredEvent("Stream", "1", 2, new EventData("Type", [], "Payload"));

        await OnNextAsync(A.Fake<IEventSubscription>(), @event);

        sut.Dispose();

        A.CallTo(() => eventSubscriber.OnNextAsync(A<IEventSubscription>._, A<StoredEvent>._))
            .MustNotHaveHappened();
    }

    [Fact]
    public async Task Should_be_able_to_unsubscribe_within_exception_handler()
    {
        var ex = new SubscriptionException("Error");

        A.CallTo(() => eventSubscriber.OnErrorAsync(A<IEventSubscription>._, A<SubscriptionException>._))
            .Invokes(() => sut.Dispose());

        await OnErrorAsync(eventSubscription, ex, times: 6);

        Assert.False(sut.IsSubscribed);
    }

    [Fact]
    public async Task Should_be_able_to_unsubscribe_within_event_handler()
    {
        var @event = new StoredEvent("Stream", "1", 2, new EventData("Type", [], "Payload"));

        A.CallTo(() => eventSubscriber.OnNextAsync(A<IEventSubscription>._, A<StoredEvent>._))
            .Invokes(() => sut.Dispose());

        await OnNextAsync(eventSubscription, @event);

        Assert.False(sut.IsSubscribed);
    }

    [Fact]
    public void Should_forward_event_raised_before_subscription_is_returned()
    {
        var @event = new StoredEvent("Stream", "1", 2, new EventData("Type", [], "Payload"));

        var retry = new RetrySubscription<StoredEvent>(eventSubscriber, s =>
        {
            var subscription = A.Fake<IEventSubscription>();

            s.OnNextAsync(subscription, @event).AsTask().Wait();

            return subscription;
        });

        retry.Dispose();

        A.CallTo(() => eventSubscriber.OnNextAsync(retry, @event))
            .MustHaveHappenedOnceExactly();
    }

    [Fact]
    public async Task Should_forward_event_raised_from_other_thread_before_subscription_is_returned()
    {
        var @event = new StoredEvent("Stream", "1", 2, new EventData("Type", [], "Payload"));

        Task? eventTask = null;

        var retry = new RetrySubscription<StoredEvent>(eventSubscriber, s =>
        {
            var subscription = A.Fake<IEventSubscription>();

            eventTask = Task.Run(() => s.OnNextAsync(subscription, @event).AsTask());

            // Give the other thread time to raise the event before the subscription is returned.
            Thread.Sleep(200);

            return subscription;
        });

        await eventTask!;

        retry.Dispose();

        A.CallTo(() => eventSubscriber.OnNextAsync(retry, @event))
            .MustHaveHappenedOnceExactly();
    }

    [Fact]
    public async Task Should_reconnect_if_error_raised_before_subscription_is_returned()
    {
        var subscription1 = A.Fake<IEventSubscription>();
        var subscription2 = A.Fake<IEventSubscription>();

        Task? errorTask = null;

        var calls = 0;
        var retry = new RetrySubscription<StoredEvent>(eventSubscriber, s =>
        {
            calls++;

            if (calls == 1)
            {
                errorTask = s.OnErrorAsync(subscription1, new SubscriptionException("Error")).AsTask();
                return subscription1;
            }

            return subscription2;
        })
        { ReconnectWaitMs = 50 };

        await errorTask!;

        Assert.True(retry.IsSubscribed);
        Assert.Equal(2, calls);

        retry.Dispose();

        A.CallTo(() => subscription1.Dispose())
            .MustHaveHappenedOnceExactly();

        A.CallTo(() => subscription2.Dispose())
            .MustHaveHappenedOnceExactly();

        A.CallTo(() => eventSubscriber.OnErrorAsync(A<IEventSubscription>._, A<SubscriptionException>._))
            .MustNotHaveHappened();
    }

    private async ValueTask OnErrorAsync(IEventSubscription subscriber, SubscriptionException ex, int times)
    {
        for (var i = 0; i < times; i++)
        {
            await sutSubscriber.OnErrorAsync(subscriber, ex);
        }
    }

    private ValueTask OnNextAsync(IEventSubscription subscriber, StoredEvent ev)
    {
        return sutSubscriber.OnNextAsync(subscriber, ev);
    }
}
