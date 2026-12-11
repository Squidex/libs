// ==========================================================================
//  Squidex Headless CMS
// ==========================================================================
//  Copyright (c) Squidex UG (haftungsbeschraenkt)
//  All rights reserved. Licensed under the MIT license.
// ==========================================================================

#pragma warning disable MA0048 // File name must match type name

namespace Squidex.AI;

public abstract record InternalChatEvent
{
}

public abstract record ChatEvent : InternalChatEvent
{
}

public sealed record ChatHistoryLoaded : ChatEvent
{
    public ChatMessage Message { get; set; }
}

public sealed record ToolStartEvent : ChatEvent
{
    public required IChatTool Tool { get; init; }

    public required Dictionary<string, ToolValue> Arguments { get; set; }
}

public sealed record ToolEndEvent : ChatEvent
{
    public required IChatTool Tool { get; init; }

    public required string Result { get; set; }
}

public sealed record MetadataEvent : ChatEvent
{
    public required ChatMetadata Metadata { get; init; }
}

public sealed record ChunkEvent : ChatEvent
{
    public required string Content { get; init; }
}

public sealed record ChatFinishEvent : InternalChatEvent
{
    public required int NumInputTokens { get; init; }

    public required int NumOutputTokens { get; init; }
}
