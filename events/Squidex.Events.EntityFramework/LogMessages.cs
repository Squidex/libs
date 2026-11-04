// ==========================================================================
//  Squidex Headless CMS
// ==========================================================================
//  Copyright (c) Squidex UG (haftungsbeschraenkt)
//  All rights reserved. Licensed under the MIT license.
// ==========================================================================

using Microsoft.Extensions.Logging;

namespace Squidex.Events.EntityFramework;

internal static partial class LogMessages
{
    [LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "Insufficient privileges to create {objectName}. Ask an administrator to execute the following statement manually:\n{sql}")]
    public static partial void InsufficientPrivileges(ILogger logger, Exception exception, string objectName, string sql);

    [LoggerMessage(EventId = 2, Level = LogLevel.Error, Message = "Failed to create {objectName}. If the problem cannot be solved, ask an administrator to execute the following statement manually:\n{sql}")]
    public static partial void CreationFailed(ILogger logger, Exception exception, string objectName, string sql);
}
