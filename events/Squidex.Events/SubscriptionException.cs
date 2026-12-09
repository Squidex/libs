// ==========================================================================
//  Squidex Headless CMS
// ==========================================================================
//  Copyright (c) Squidex UG (haftungsbeschraenkt)
//  All rights reserved. Licensed under the MIT license.
// ==========================================================================

namespace Squidex.Events;

public class SubscriptionException : Exception
{
    public SubscriptionException(string message, Exception? inner = null)
        : base(message, inner)
    {
    }

    public SubscriptionException(Exception inner)
        : base(inner.Message, inner)
    {
    }
}
