// ==========================================================================
//  Squidex Headless CMS
// ==========================================================================
//  Copyright (c) Squidex UG (haftungsbeschraenkt)
//  All rights reserved. Licensed under the MIT license.
// ==========================================================================

using NodaTime;

namespace Squidex.Flows.CronJobs.Internal;

public sealed record CronJobEntry<T>
{
    public required CronJob<T> Job { get; set; }

    public required Instant NextTime { get; set; }
}
