// ==========================================================================
//  Squidex Headless CMS
// ==========================================================================
//  Copyright (c) Squidex UG (haftungsbeschraenkt)
//  All rights reserved. Licensed under the MIT license.
// ==========================================================================

namespace Squidex.AI;

public sealed record ChatResult
{
    public required ChatMetadata Metadata { get; init; }

    public required List<ToolStartEvent> ToolStarts { get; set; }

    public required List<ToolEndEvent> ToolEnds { get; set; }

    public required string Content { get; init; }
}
