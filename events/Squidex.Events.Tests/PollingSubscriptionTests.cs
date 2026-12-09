// ==========================================================================
//  Squidex Headless CMS
// ==========================================================================
//  Copyright (c) Squidex UG (haftungsbeschraenkt)
//  All rights reserved. Licensed under the MIT license.
// ==========================================================================

using System.Globalization;
using System.Runtime.CompilerServices;

namespace Squidex.Events;

public class PollingSubscriptionTests
{
    private readonly IEventStore eventStore = A.Fake<IEventStore>();
    private readonly IEventSubscriber<StoredEvent> eventSubscriber = A.Fake<IEventSubscriber<StoredEvent>>();
    private readonly StreamFilter filter = StreamFilter.Name("my-stream");
    private readonly string position = Guid.NewGuid().ToString();

    [Fact]
    public async Task Should_subscribe_on_start()
    {
        await SubscribeAsync(false);

        A.CallTo(() => eventStore.QueryAllAsync(filter, position, A<int>._, A<CancellationToken>._))
            .MustHaveHappenedOnceExactly();
    }

    [Fact]
    public async Task Should_forward_exception_to_subscriber()
    {
        var ex = new InvalidOperationException();

        A.CallTo(() => eventStore.QueryAllAsync(filter, position, A<int>._, A<CancellationToken>._))
            .Throws(ex);

        var sut = await SubscribeAsync(false);

        A.CallTo(() => eventSubscriber.OnErrorAsync(sut, A<SubscriptionException>.That.Matches(x => x.InnerException == ex)))
            .MustHaveHappened();
    }

    [Fact]
    public async Task Should_stop_polling_after_exception()
    {
        var ex = new InvalidOperationException();

        A.CallTo(() => eventStore.QueryAllAsync(filter, position, A<int>._, A<CancellationToken>._))
            .Throws(ex);

        var sut = new PollingSubscription(eventStore, eventSubscriber, filter, position, TimeSpan.FromSeconds(5));
        try
        {
            for (var i = 0; i < 3; i++)
            {
                await Task.Delay(200);
                sut.WakeUp();
            }

            await Task.Delay(200);
        }
        finally
        {
            sut.Dispose();
        }

        A.CallTo(() => eventStore.QueryAllAsync(filter, A<StreamPosition>._, A<int>._, A<CancellationToken>._))
            .MustHaveHappenedOnceExactly();

        A.CallTo(() => eventSubscriber.OnErrorAsync(sut, A<SubscriptionException>.That.Matches(x => x.InnerException == ex)))
            .MustHaveHappenedOnceExactly();
    }

    [Fact]
    public async Task Should_forward_unexpected_operation_cancelled_exception_to_subscriber()
    {
        var ex = new OperationCanceledException();

        A.CallTo(() => eventStore.QueryAllAsync(filter, position, A<int>._, A<CancellationToken>._))
            .Throws(ex);

        var sut = await SubscribeAsync(false);

        A.CallTo(() => eventSubscriber.OnErrorAsync(sut, A<SubscriptionException>.That.Matches(x => x.InnerException == ex)))
            .MustHaveHappened();
    }

    [Fact]
    public async Task Should_forward_stopped_exception_to_subscriber_if_stopped()
    {
        A.CallTo(() => eventStore.QueryAllAsync(filter, position, A<int>._, A<CancellationToken>._))
            .ReturnsLazily(x => WaitForeverAsync(x.GetArgument<CancellationToken>(3)));

        var sut = await SubscribeAsync(false);
        await Task.Delay(200);

        A.CallTo(() => eventSubscriber.OnErrorAsync(sut, A<SubscriptionStoppedException>._))
            .MustHaveHappenedOnceExactly();

        A.CallTo(() => eventSubscriber.OnErrorAsync(sut, A<SubscriptionException>.That.Not.IsInstanceOf(typeof(SubscriptionStoppedException))))
            .MustNotHaveHappened();
    }

    [Fact]
    public async Task Should_forward_aggregate_operation_cancelled_exception_to_subscriber()
    {
        var ex = new AggregateException(new OperationCanceledException());

        A.CallTo(() => eventStore.QueryAllAsync(filter, position, A<int>._, A<CancellationToken>._))
            .Throws(ex);

        var sut = await SubscribeAsync(false);

        A.CallTo(() => eventSubscriber.OnErrorAsync(sut, A<SubscriptionException>.That.Matches(x => x.InnerException == ex)))
            .MustHaveHappened();
    }

    [Fact]
    public async Task Should_wake_up()
    {
        var sut = await SubscribeAsync(true);

        A.CallTo(() => eventStore.QueryAllAsync(filter, A<StreamPosition>._, A<int>._, A<CancellationToken>._))
            .MustHaveHappened(2, Times.Exactly);
    }

    [Fact]
    public async Task Should_forward_events_to_subscriber()
    {
        var events = Enumerable.Range(0, 50).Select(CreateEvent).ToArray();

        var receivedEvents = new List<StoredEvent>();

        A.CallTo(() => eventStore.QueryAllAsync(filter, position, A<int>._, A<CancellationToken>._))
            .Returns(events.ToAsyncEnumerable());

        A.CallTo(() => eventSubscriber.OnNextAsync(A<IEventSubscription>._, A<StoredEvent>._))
            .Invokes(x => receivedEvents.Add(x.GetArgument<StoredEvent>(1)!));

        await SubscribeAsync(true);

        receivedEvents.Should().BeEquivalentTo(events);
    }

    [Fact]
    public async Task Should_continue_on_last_position()
    {
        var events1 = Enumerable.Range(10, 10).Select(CreateEvent).ToArray();
        var events2 = Enumerable.Range(20, 10).Select(CreateEvent).ToArray();

        var lastPosition = events1[^1].EventPosition;

        var receivedEvents = new List<StoredEvent>();

        A.CallTo(() => eventStore.QueryAllAsync(filter, position, A<int>._, A<CancellationToken>._))
            .Returns(events1.ToAsyncEnumerable());

        A.CallTo(() => eventStore.QueryAllAsync(filter, lastPosition, A<int>._, A<CancellationToken>._))
            .Returns(events2.ToAsyncEnumerable());

        A.CallTo(() => eventSubscriber.OnNextAsync(A<IEventSubscription>._, A<StoredEvent>._))
            .Invokes(x => receivedEvents.Add(x.GetArgument<StoredEvent>(1)!));

        await SubscribeAsync(true);

        receivedEvents.Should().BeEquivalentTo(events1.Union(events2));
    }

    private static async IAsyncEnumerable<StoredEvent> WaitForeverAsync(
        [EnumeratorCancellation] CancellationToken ct)
    {
        await Task.Delay(Timeout.Infinite, ct);

        yield break;
    }

    private StoredEvent CreateEvent(int offset)
    {
        return new StoredEvent(
            "my-stream",
            offset.ToString(CultureInfo.InvariantCulture)!,
            offset,
            new EventData(
                "type",
                new EnvelopeHeaders
                {
                    ["EventId"] = Guid.NewGuid().ToString(),
                },
                "payload"));
    }

    private async Task<IEventSubscription> SubscribeAsync(bool wakeup = true)
    {
        var sut = new PollingSubscription(eventStore, eventSubscriber, filter, position, TimeSpan.FromSeconds(5));

        try
        {
            if (wakeup)
            {
                sut.WakeUp();
            }

            await Task.Delay(200);
        }
        finally
        {
            sut.Dispose();
        }

        return sut;
    }
}
