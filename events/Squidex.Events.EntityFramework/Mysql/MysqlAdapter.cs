// ==========================================================================
//  Squidex Headless CMS
// ==========================================================================
//  Copyright (c) Squidex UG (haftungsbeschraenkt)
//  All rights reserved. Licensed under the MIT license.
// ==========================================================================

using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Squidex.Events.EntityFramework.Mysql;

public sealed class MysqlAdapter(ILogger<MysqlAdapter> log) : IProviderAdapter
{
    public async Task InitializeAsync(DbContext dbContext,
        CancellationToken ct)
    {
        await CreateUpdatePositionAsync(dbContext, ct);
        await CreateUpdatePositionsAsync(dbContext, ct);
        await InitialPositionAsync(dbContext, ct);
    }

    private async Task CreateUpdatePositionAsync(DbContext dbContext,
        CancellationToken ct)
    {
        var sql = $@"
CREATE FUNCTION UpdatePositionV2(eventId CHAR(36)) RETURNS BIGINT
READS SQL DATA
DETERMINISTIC
BEGIN
    DECLARE newPosition BIGINT;

    -- Update and fetch new position
    UPDATE EventPosition
    SET Position = Position + 1
    WHERE Id = 1;

    SELECT Position INTO newPosition
    FROM EventPosition
    WHERE Id = 1;

    UPDATE Events
    SET Position = newPosition
    WHERE Id = eventId;

    RETURN newPosition;
END;";
        await ExecutePrivilegedAsync(dbContext, "function UpdatePositionV2", sql, ct);
    }

    private async Task CreateUpdatePositionsAsync(DbContext dbContext,
        CancellationToken ct)
    {
        var sql = $@"
CREATE FUNCTION UpdatePositionsV2(eventIds TEXT) RETURNS BIGINT
READS SQL DATA
DETERMINISTIC
BEGIN
    DECLARE eventIdsOffset INT DEFAULT 1;
    DECLARE currentId CHAR(36);
    DECLARE currentPosition BIGINT;
    DECLARE total INT;

    SELECT Position INTO currentPosition
    FROM EventPosition
    WHERE Id = 1
    FOR UPDATE;

    WHILE LENGTH(eventIds) > 0 DO
        SET eventIdsOffset = LOCATE(',', eventIds);

        IF eventIdsOffset > 0 THEN
            SET currentId = TRIM(SUBSTRING(eventIds, 1, eventIdsOffset - 1));
            SET eventIds = SUBSTRING(eventIds, eventIdsOffset + 1);
        ELSE
            SET currentId = TRIM(eventIds);
            SET eventIds = ''; -- Done
        END IF;

        SET currentPosition = currentPosition + 1;

        UPDATE Events
        SET Position = currentPosition
        WHERE Id = currentId;
    END WHILE;

    -- Update new position
    UPDATE EventPosition
    SET Position = currentPosition
    WHERE Id = 1;

    RETURN currentPosition;
END;";
        await ExecutePrivilegedAsync(dbContext, "function UpdatePositionsV2", sql, ct);
    }

    private static async Task InitialPositionAsync(DbContext dbContext,
        CancellationToken ct)
    {
        var sql = $@"
INSERT INTO EventPosition (Id, Position) 
VALUES (1, 1) 
ON DUPLICATE KEY UPDATE Id = Id;";
        await dbContext.Database.ExecuteSqlRawAsync(sql, ct);
    }

    public async Task<long> UpdatePositionAsync(DbContext dbContext, Guid id,
        CancellationToken ct)
    {
        var parameter = id.ToString();

        // Autoincremented positions are not necessarily in the correct order.
        // Therefore we have to create a positions table by ourself and create the next position in the same transaction.
        // Read comments from the following article: https://dev.to/kspeakman/event-storage-in-postgres-4dk2
        var query = dbContext.Database.SqlQuery<long>($"SELECT UpdatePositionV2({parameter})");

        return (await query.ToListAsync(ct)).Single();
    }

    public async Task<long> UpdatePositionsAsync(DbContext dbContext, Guid[] ids,
        CancellationToken ct)
    {
        var parameter = string.Join(',', ids);

        // Autoincremented positions are not necessarily in the correct order.
        // Therefore we have to create a positions table by ourself and create the next position in the same transaction.
        // Read comments from the following article: https://dev.to/kspeakman/event-storage-in-postgres-4dk2
        var query = dbContext.Database.SqlQuery<long>($"SELECT UpdatePositionsV2({parameter})");

        return (await query.ToListAsync(ct)).Single();
    }

    private async Task ExecutePrivilegedAsync(DbContext dbContext, string objectName, string sql,
        CancellationToken ct)
    {
        // Creating a function needs more privileges than the data manipulation statements of the event store.
        // Therefore a failure is not fatal, the statement is written to the log instead, so that an
        // administrator can execute it manually with a privileged account.
        try
        {
            await dbContext.Database.ExecuteSqlRawAsync(sql, ct);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (IsAlreadyCreated(ex))
        {
            // The function has been created before, either by another instance or by an administrator.
        }
        catch (Exception ex) when (IsPrivilegeMissing(ex))
        {
            LogMessages.InsufficientPrivileges(log, ex, objectName, sql);
        }
        catch (Exception ex)
        {
            // Unexpected errors are still fatal, but the statement is logged to simplify the diagnosis.
            LogMessages.CreationFailed(log, ex, objectName, sql);
            throw;
        }
    }

    private static bool IsAlreadyCreated(Exception exception)
    {
        Exception? ex = exception;

        while (ex != null)
        {
            // MySQL does not support CREATE FUNCTION IF NOT EXISTS, therefore the error has to be handled.
            if (ex.Message.Contains("already exists", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            ex = ex.InnerException;
        }

        return false;
    }

    private static bool IsPrivilegeMissing(Exception exception)
    {
        Exception? ex = exception;

        while (ex != null)
        {
            // Creating a function needs the CREATE ROUTINE privilege and, when binary logging is enabled without
            // log_bin_trust_function_creators, also the SUPER privilege. There is no driver dependency in this
            // package to check the error numbers 1142, 1227, 1370 and 1419, therefore the message is used.
            if (ex.Message.Contains("access denied", StringComparison.OrdinalIgnoreCase) ||
                ex.Message.Contains("privilege", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            ex = ex.InnerException;
        }

        return false;
    }

    public bool IsDuplicateException(Exception exception)
    {
        Exception? ex = exception;

        while (ex != null)
        {
            // Primary Key and Unique Index constraint
            if (ex.Message.Contains("Duplicate entry", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            // A deadlock victim has been rolled back and can be retried like a conflict.
            if (ex is DbException { SqlState: "40001" })
            {
                return true;
            }

            ex = ex.InnerException;
        }

        return false;
    }
}
