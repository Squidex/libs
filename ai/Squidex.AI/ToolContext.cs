// ==========================================================================
//  Squidex Headless CMS
// ==========================================================================
//  Copyright (c) Squidex UG (haftungsbeschraenkt)
//  All rights reserved. Licensed under the MIT license.
// ==========================================================================

namespace Squidex.AI;

public sealed class ToolContext
{
    public required ChatContext Context { get; init; }

    public required Dictionary<string, string> ToolData { get; init; }

    public required Dictionary<string, ToolValue> Arguments { get; init; }

    public required IChatAgent ChatAgent { get; init; }

    public object? ToolTag { get; init; }
}
