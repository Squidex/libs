// ==========================================================================
//  Squidex Headless CMS
// ==========================================================================
//  Copyright (c) Squidex UG (haftungsbeschraenkt)
//  All rights reserved. Licensed under the MIT license.
// ==========================================================================

namespace Squidex.Events;

public sealed class SubscriptionStoppedException(Exception? inner = null)
    : SubscriptionException("Subscription has been stopped.", inner)
{
}
