// ==========================================================================
//  Squidex Headless CMS
// ==========================================================================
//  Copyright (c) Squidex UG (haftungsbeschraenkt)
//  All rights reserved. Licensed under the MIT license.
// ==========================================================================

namespace Squidex.Flows.CronJobs;

public sealed record CronJob<TContext>
{
    public required string Id { get; set; }

    public required string CronExpression { get; set; }

    public required string? CronTimezone { get; set; }

    public required TContext Context { get; set; }
}
