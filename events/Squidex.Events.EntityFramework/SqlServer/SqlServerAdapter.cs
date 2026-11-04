// ==========================================================================
//  Squidex Headless CMS
// ==========================================================================
//  Copyright (c) Squidex UG (haftungsbeschraenkt)
//  All rights reserved. Licensed under the MIT license.
// ==========================================================================

using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Squidex.Events.EntityFramework.SqlServer;

public sealed class SqlServerAdapter(ILogger<SqlServerAdapter> log) : IProviderAdapter
{
    public async Task InitializeAsync(DbContext dbContext,
        CancellationToken ct)
    {
        await CreateTemporaryTableAsync(dbContext, ct);
        await CreateUpdatePositionAsync(dbContext, ct);
        await CreateUpdatePositionsAsync(dbContext, ct);
        await InitialPositionAsync(dbContext, ct);
    }

    private async Task CreateUpdatePositionAsync(DbContext dbContext,
        CancellationToken ct)
    {
        var sql = $@"
CREATE OR ALTER PROCEDURE UpdatePositionV2
    @eventId UNIQUEIDENTIFIER
AS
BEGIN
	SET NOCOUNT ON;

    DECLARE @newPosition BIGINT;

    -- Update position
    UPDATE EventPosition
    SET Position = Position + 1
    WHERE Id = 1;

    -- Fetch new position
    SELECT @newPosition = Position
    FROM EventPosition
    WHERE Id = 1;

    -- Update Events table
    UPDATE Events
    SET Position = @newPosition
    WHERE Id = @eventId;

    SELECT @newPosition AS NewPosition;
END;";
        await ExecutePrivilegedAsync(dbContext, "procedure UpdatePositionV2", sql, ct);
    }

    private async Task CreateUpdatePositionsAsync(DbContext dbContext,
        CancellationToken ct)
    {
        var sql = $@"
CREATE OR ALTER PROCEDURE UpdatePositionsV2
    @eventIds EventIdTableType READONLY
AS
BEGIN
	SET NOCOUNT ON;

    DECLARE @newPosition BIGINT;
    DECLARE @count INT;

    SELECT @count = COUNT(*) FROM @eventIds;

    -- Update position
    UPDATE EventPosition
    SET Position = Position +  @count
    WHERE Id = 1;

    -- Fetch new position
    SELECT @newPosition = Position
    FROM EventPosition
    WHERE Id = 1;

    -- Update Events table
    UPDATE Events
    SET Position = @newPosition - @count + eventId.Idx
    FROM Events targetEvent
    JOIN @eventIds eventId ON targetEvent.Id = eventId.Id;

    SELECT @newPosition AS NewPosition;
END;";
        await ExecutePrivilegedAsync(dbContext, "procedure UpdatePositionsV2", sql, ct);
    }

    private async Task InitialPositionAsync(DbContext dbContext,
        CancellationToken ct)
    {
        try
        {
            var sql = $@"
IF NOT EXISTS(
    SELECT 1
    FROM EventPosition
    WHERE Id = 1
)
BEGIN
    INSERT INTO EventPosition(Id, Position)
    VALUES(1, 1);
END;";
            await dbContext.Database.ExecuteSqlRawAsync(sql, ct);
        }
        catch (Exception ex) when (HasErrorNumber(ex, 2627))
        {
            // Another instance has inserted the row between the check and the insert.
        }
    }

    private async Task CreateTemporaryTableAsync(DbContext dbContext,
        CancellationToken ct)
    {
        var sql = $@"
CREATE TYPE EventIdTableType AS TABLE
(
    Id  UNIQUEIDENTIFIER,
    Idx INT
);";
        await ExecutePrivilegedAsync(dbContext, "type EventIdTableType", sql, ct);
    }

    private async Task ExecutePrivilegedAsync(DbContext dbContext, string objectName, string sql,
        CancellationToken ct)
    {
        // Creating a procedure or a type needs more privileges than the data manipulation statements of the
        // event store. Therefore a failure is not fatal, the statement is written to the log instead, so that
        // an administrator can execute it manually with a privileged account.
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
            // The object has been created before, either by another instance or by an administrator.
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
        // 219: The type already exists, 2714: There is already an object with that name.
        return HasErrorNumber(exception, 219, 2714);
    }

    private static bool IsPrivilegeMissing(Exception exception)
    {
        // Creating a procedure or a type needs the CREATE PROCEDURE and CREATE TYPE permissions and the
        // ALTER permission for the schema. Error messages are localized, therefore use the error numbers.
        // 229, 230: Permission denied on object, 262: CREATE permission denied, 297, 300: Action not permitted,
        // 15151: Object cannot be found or is not permitted, 15247: User does not have permission.
        return HasErrorNumber(exception, 229, 230, 262, 297, 300, 15151, 15247);
    }

    public async Task<long> UpdatePositionAsync(DbContext dbContext, Guid id,
        CancellationToken ct)
    {
        // Autoincremented positions are not necessarily in the correct order.
        // Therefore we have to create a positions table by ourself and create the next position in the same transaction.
        // Read comments from the following article: https://dev.to/kspeakman/event-storage-in-postgres-4dk2
        var query = dbContext.Database.SqlQuery<long>($"EXEC UpdatePositionV2 {id}");

        return (await query.ToListAsync(ct)).Single();
    }

    public async Task<long> UpdatePositionsAsync(DbContext dbContext, Guid[] ids,
        CancellationToken ct)
    {
        var dataTable = new DataTable();
        dataTable.Columns.Add("Id", typeof(Guid));
        dataTable.Columns.Add("Index", typeof(int));

        var i = 1;
        foreach (var id in ids)
        {
            dataTable.Rows.Add(id, i);
            i++;
        }

        var parameter = new SqlParameter("@eventIds", SqlDbType.Structured)
        {
            Value = dataTable,
            // The table structure does not really matter.
            TypeName = "EventIdTableType",
        };

        // Autoincremented positions are not necessarily in the correct order.
        // Therefore we have to create a positions table by ourself and create the next position in the same transaction.
        // Read comments from the following article: https://dev.to/kspeakman/event-storage-in-postgres-4dk2
        var query = dbContext.Database.SqlQueryRaw<long>($"EXEC UpdatePositionsV2 @eventIds", parameter);

        return (await query.ToListAsync(ct)).Single();
    }

    public bool IsDuplicateException(Exception exception)
    {
        // Error messages are localized, therefore use the error numbers.
        // 2601: Unique index, 2627: Primary key, 1205: Deadlock victim, which has been rolled back and can be retried.
        return HasErrorNumber(exception, 2601, 2627, 1205);
    }

    private static bool HasErrorNumber(Exception exception, params int[] numbers)
    {
        Exception? ex = exception;

        while (ex != null)
        {
            if (ex is SqlException sqlException && numbers.Contains(sqlException.Number))
            {
                return true;
            }

            ex = ex.InnerException;
        }

        return false;
    }
}
