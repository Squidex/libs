// ==========================================================================
//  Squidex Headless CMS
// ==========================================================================
//  Copyright (c) Squidex UG (haftungsbeschraenkt)
//  All rights reserved. Licensed under the MIT license.
// ==========================================================================

namespace Squidex.AI.Implementation;

public sealed class ImageRequest
{
    public required ChatContext Context { get; init; }

    public required Dictionary<string, string> ToolData { get; init; }

    public required string Query { get; init; }

    public required IChatAgent ChatAgent { get; init; }
}
