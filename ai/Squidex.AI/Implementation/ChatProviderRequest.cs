// ==========================================================================
//  Squidex Headless CMS
// ==========================================================================
//  Copyright (c) Squidex UG (haftungsbeschraenkt)
//  All rights reserved. Licensed under the MIT license.
// ==========================================================================

namespace Squidex.AI.Implementation;

public sealed class ChatProviderRequest
{
    public required ChatContext Context { get; init; }

    public required ChatHistory History { get; init; }

    public required List<IChatTool> Tools { get; init; }

    public required Dictionary<string, string> ToolData { get; init; }

    public required string? Tool { get; set; }

    public required IChatAgent ChatAgent { get; init; }
}
