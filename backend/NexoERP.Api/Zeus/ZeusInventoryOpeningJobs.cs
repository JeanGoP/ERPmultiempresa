using System.Data;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using NexoERP.Api.Data;

namespace NexoERP.Api.Zeus;

public sealed record ZeusInventoryOpeningStatus(string Estado, DateOnly FechaContable, string? Error,
    ZeusInventoryOpeningResult? Resultado);

public sealed class ZeusInventoryOpeningJobs(TenantConnectionFactory connections)
{
    internal sealed record Job(long Company, long User, DateOnly Date, string Server, string Database, Guid Id, Guid Token);

    public async Task<ZeusInventoryOpeningStatus> EnqueueAsync(long company, long user, DateOnly date, CancellationToken ct)
    {
        if (date == default) throw new ArgumentException("Selecciona la fecha contable del saldo inicial.");
        await using var connection = await connections.OpenAsync(company, false, ct);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        await using var command = ZeusRepository.Command(connection, """
            DECLARE @Servidor nvarchar(150), @Base nvarchar(128), @Estado varchar(24), @Lock int,
                    @Resource nvarchar(255)=CONCAT(N'inv.solicitud-saldo-inicial:',@E);
            EXEC @Lock=sys.sp_getapplock @Resource=@Resource,@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=5000;
            IF @Lock<0 THROW 52191,'Ya se está registrando una solicitud de saldo inicial para la empresa.',1;
            SELECT @Servidor=TRIM(Servidor),@Base=TRIM(BaseDatosInventario)
            FROM core.ZeusConexion WITH(HOLDLOCK) WHERE EmpresaId=@E;
            IF NULLIF(@Base,N'') IS NULL THROW 52192,'Configura la base de inventario en Empresas → Conexiones SQL.',1;

            SELECT @Estado=Estado FROM inv.SolicitudSaldoInicialInventario WITH(UPDLOCK,HOLDLOCK) WHERE EmpresaId=@E;
            IF ISNULL(@Estado,'') NOT IN('PENDIENTE','PROCESANDO')
                AND NOT EXISTS(SELECT 1 FROM inv.SolicitudSaldoInicialInventario
                    WHERE EmpresaId=@E AND Estado='COMPLETADO' AND Servidor=@Servidor AND [Base]=@Base)
            BEGIN
                IF (SELECT COUNT(*) FROM core.PeriodoInventario WHERE EmpresaId=@E AND @Fecha BETWEEN FechaInicio AND FechaFin
                    AND Estado IN('ABIERTO','REABIERTO'))<>1
                    THROW 52194,'La fecha contable debe corresponder a un único período de inventario abierto.',1;
                IF @Estado IS NULL
                    INSERT inv.SolicitudSaldoInicialInventario(EmpresaId,SolicitudId,FechaContable,UsuarioId,Servidor,[Base],Estado)
                    VALUES(@E,NEWID(),@Fecha,@Usuario,@Servidor,@Base,'PENDIENTE');
                ELSE
                    UPDATE inv.SolicitudSaldoInicialInventario SET SolicitudId=NEWID(),FechaContable=@Fecha,UsuarioId=@Usuario,
                        Servidor=@Servidor,[Base]=@Base,Estado='PENDIENTE',Token=NULL,OcupadaHastaUtc=NULL,Resultado=NULL,Error=NULL,
                        ActualizadoEnUtc=SYSUTCDATETIME() WHERE EmpresaId=@E;
            END;
            SELECT Estado,FechaContable,Error,Resultado FROM inv.SolicitudSaldoInicialInventario WHERE EmpresaId=@E;
            """, company, transaction);
        command.Parameters.Add("@Fecha", SqlDbType.Date).Value = date.ToDateTime(TimeOnly.MinValue);
        command.Parameters.Add("@Usuario", SqlDbType.BigInt).Value = user;
        var result = await ReadAsync(command, ct) ?? throw new InvalidOperationException("No se pudo registrar la solicitud del saldo inicial.");
        await transaction.CommitAsync(ct);
        return result;
    }

    public async Task<ZeusInventoryOpeningStatus?> GetAsync(long company, CancellationToken ct)
    {
        await using var connection = await connections.OpenAsync(company, false, ct);
        await using var command = ZeusRepository.Command(connection, """
            SELECT s.Estado,s.FechaContable,s.Error,s.Resultado
            FROM inv.SolicitudSaldoInicialInventario s LEFT JOIN core.ZeusConexion z ON z.EmpresaId=s.EmpresaId
            WHERE s.EmpresaId=@E AND (s.Estado<>'COMPLETADO' OR
                (s.Servidor=TRIM(z.Servidor) COLLATE Latin1_General_100_CI_AS
                    AND s.[Base]=TRIM(z.BaseDatosInventario) COLLATE Latin1_General_100_CI_AS));
            """, company);
        return await ReadAsync(command, ct);
    }

    internal async Task<Job?> ClaimAsync(CancellationToken ct)
    {
        await using var connection = await connections.OpenAsync(null, true, ct);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            WITH Siguiente AS (
                SELECT TOP(1) * FROM inv.SolicitudSaldoInicialInventario WITH(UPDLOCK,READPAST,READCOMMITTEDLOCK)
                WHERE Estado='PENDIENTE' OR (Estado='PROCESANDO' AND OcupadaHastaUtc<SYSUTCDATETIME())
                ORDER BY ActualizadoEnUtc,EmpresaId
            )
            UPDATE Siguiente SET Estado='PROCESANDO',Token=NEWID(),OcupadaHastaUtc=DATEADD(MINUTE,8,SYSUTCDATETIME()),
                ActualizadoEnUtc=SYSUTCDATETIME()
            OUTPUT inserted.EmpresaId,inserted.UsuarioId,inserted.FechaContable,inserted.Servidor,inserted.[Base],
                inserted.SolicitudId,inserted.Token;
            """;
        await using var reader = await command.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? new Job(reader.GetInt64(0), reader.GetInt64(1), DateOnly.FromDateTime(reader.GetDateTime(2)),
            reader.GetString(3), reader.GetString(4), reader.GetGuid(5), reader.GetGuid(6)) : null;
    }

    internal async Task CompleteAsync(Job job, ZeusInventoryOpeningResult? result, string? error, CancellationToken ct)
    {
        await using var connection = await connections.OpenAsync(job.Company, false, ct);
        await using var command = ZeusRepository.Command(connection, """
            UPDATE inv.SolicitudSaldoInicialInventario SET Estado=@Estado,Resultado=@Resultado,Error=@Error,
                Token=NULL,OcupadaHastaUtc=NULL,ActualizadoEnUtc=SYSUTCDATETIME()
            WHERE EmpresaId=@E AND SolicitudId=@Id AND Token=@Token AND Estado='PROCESANDO';
            """, job.Company);
        command.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = job.Id;
        command.Parameters.Add("@Token", SqlDbType.UniqueIdentifier).Value = job.Token;
        command.Parameters.Add("@Estado", SqlDbType.VarChar, 24).Value = result is null ? "REQUIERE_REVISION" : "COMPLETADO";
        command.Parameters.Add("@Resultado", SqlDbType.NVarChar, -1).Value = result is null ? DBNull.Value : JsonSerializer.Serialize(result);
        command.Parameters.Add("@Error", SqlDbType.NVarChar, 1500).Value = (object?)error ?? DBNull.Value;
        await command.ExecuteNonQueryAsync(ct);
    }

    private static async Task<ZeusInventoryOpeningStatus?> ReadAsync(SqlCommand command, CancellationToken ct)
    {
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) return null;
        return new(reader.GetString(0), DateOnly.FromDateTime(reader.GetDateTime(1)), reader.IsDBNull(2) ? null : reader.GetString(2),
            reader.IsDBNull(3) ? null : JsonSerializer.Deserialize<ZeusInventoryOpeningResult>(reader.GetString(3)));
    }
}

public sealed class ZeusInventoryOpeningWorker(IServiceScopeFactory scopes, ILogger<ZeusInventoryOpeningWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var jobs = scope.ServiceProvider.GetRequiredService<ZeusInventoryOpeningJobs>();
                var job = await jobs.ClaimAsync(stoppingToken);
                if (job is null)
                {
                    await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
                    continue;
                }

                var opening = scope.ServiceProvider.GetRequiredService<ZeusInventoryOpeningBalance>();
                ZeusInventoryOpeningResult? result = null;
                string? message = null;
                try { result = await opening.ImportAsync(job.Company, job.User, job.Date, stoppingToken, job.Server, job.Database); }
                catch (Exception error) when (error is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
                {
                    message = error switch
                    {
                        ArgumentException => error.Message,
                        SqlException { Number: >= 52180 and <= 52209 or >= 51100 and <= 51109 } => error.Message,
                        SqlException sql => $"El saldo inicial quedó por confirmar (SQL {sql.Number}). Revisa la conexión y vuelve a consultar el resultado.",
                        _ => "No se pudo confirmar el saldo inicial. Revisa el resultado antes de reintentar."
                    };
                    logger.LogWarning("Saldo inicial {Solicitud} de la empresa {Empresa} quedó por revisar: {Mensaje}.", job.Id, job.Company, message);
                }
                await jobs.CompleteAsync(job, result, message, CancellationToken.None);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception error)
            {
                logger.LogWarning("La cola de saldo inicial no pudo actualizarse: {Tipo}.", error.GetType().Name);
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }
}
