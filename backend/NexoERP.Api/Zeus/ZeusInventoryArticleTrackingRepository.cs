using System.Data;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using NexoERP.Api.Data;

namespace NexoERP.Api.Zeus;

internal sealed record ZeusArticlePostingItem(string Codigo, string Descripcion, string? Presentacion);
internal sealed record ZeusArticlePostingResult(string Codigo, string? Presentacion, string Estado, string? Detalle = null);
internal sealed record ZeusArticlePostingEntry(string Codigo, string Descripcion, string? Presentacion, string Origen,
    string? Referencia, string Estado, string? Detalle, DateTime FechaUtc);
internal sealed record ZeusArticlePostingPage(IReadOnlyList<ZeusArticlePostingEntry> Items, int Pagina, bool HayMas);

public sealed class ZeusInventoryArticleTrackingRepository(TenantConnectionFactory connections)
{
    private const int PageSize = 50;

    internal async Task<Guid> StartAsync(long company, string source, string? reference,
        IReadOnlyList<ZeusArticlePostingItem> items, CancellationToken ct)
    {
        if (source is not ("MAESTROS" or "ENTRADA_XML") || reference?.Length > 120 || items.Count == 0 ||
            items.Any(item => string.IsNullOrWhiteSpace(item.Codigo) || item.Codigo.Length > 50 ||
                item.Descripcion.Length > 1000 || item.Presentacion?.Length > 150) ||
            items.Select(item => item.Codigo).Distinct(StringComparer.OrdinalIgnoreCase).Count() != items.Count)
            throw new ArgumentException("Los datos de seguimiento del alta de artículos son inválidos.");

        var attempt = Guid.NewGuid();
        await using var connection = await connections.OpenAsync(company, false, ct);
        await using var command = ZeusRepository.Command(connection, """
            DECLARE @Fecha datetime2=SYSUTCDATETIME();
            INSERT core.ZeusArticuloEnvio(EmpresaId,IntentoId,Codigo,Descripcion,Presentacion,Origen,Referencia,Estado,FechaUtc)
            SELECT @E,@Attempt,Codigo,Descripcion,Presentacion,@Source,@Reference,'EN_PROCESO',@Fecha
            FROM OPENJSON(@Items) WITH(Codigo nvarchar(50),Descripcion nvarchar(1000),Presentacion nvarchar(150));
            """, company);
        command.Parameters.Add("@Attempt", SqlDbType.UniqueIdentifier).Value = attempt;
        command.Parameters.Add("@Source", SqlDbType.VarChar, 15).Value = source;
        command.Parameters.Add("@Reference", SqlDbType.NVarChar, 120).Value = (object?)reference ?? DBNull.Value;
        command.Parameters.Add("@Items", SqlDbType.NVarChar, -1).Value = JsonSerializer.Serialize(items);
        await command.ExecuteNonQueryAsync(ct);
        return attempt;
    }

    internal async Task CompleteAsync(long company, Guid attempt, IReadOnlyList<ZeusArticlePostingResult> results, CancellationToken ct)
    {
        if (attempt == Guid.Empty || results.Count == 0 || results.Any(result =>
                string.IsNullOrWhiteSpace(result.Codigo) || result.Codigo.Length > 50 || result.Presentacion?.Length > 150 ||
                result.Estado is not ("CONFIRMADO" or "YA_EXISTIA" or "REQUIERE_REVISION")) ||
            results.Select(result => result.Codigo).Distinct(StringComparer.OrdinalIgnoreCase).Count() != results.Count)
            throw new ArgumentException("El resultado de seguimiento del alta de artículos es inválido.");

        await using var connection = await connections.OpenAsync(company, false, ct);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        await using var command = ZeusRepository.Command(connection, """
            DECLARE @Resultados TABLE(Codigo nvarchar(50) NOT NULL PRIMARY KEY,Presentacion nvarchar(150) NULL,
                Estado varchar(24) NOT NULL,Detalle nvarchar(1000) NULL);
            INSERT @Resultados(Codigo,Presentacion,Estado,Detalle)
            SELECT Codigo,Presentacion,Estado,LEFT(Detalle,1000)
            FROM OPENJSON(@Results) WITH(Codigo nvarchar(50),Presentacion nvarchar(150),Estado varchar(24),Detalle nvarchar(max));

            IF (SELECT COUNT(*) FROM core.ZeusArticuloEnvio WITH(UPDLOCK,HOLDLOCK) WHERE EmpresaId=@E AND IntentoId=@Attempt)
                  <> (SELECT COUNT(*) FROM @Resultados)
                OR EXISTS(SELECT 1 FROM @Resultados r WHERE NOT EXISTS(
                    SELECT 1 FROM core.ZeusArticuloEnvio a WHERE a.EmpresaId=@E AND a.IntentoId=@Attempt AND a.Codigo=r.Codigo))
                THROW 52176,'El seguimiento no pudo confirmar el conjunto de artículos del intento.',1;

            UPDATE a SET Presentacion=COALESCE(r.Presentacion,a.Presentacion),Estado=r.Estado,Detalle=r.Detalle,FechaUtc=SYSUTCDATETIME()
            FROM core.ZeusArticuloEnvio a JOIN @Resultados r ON r.Codigo=a.Codigo
            WHERE a.EmpresaId=@E AND a.IntentoId=@Attempt AND a.Estado='EN_PROCESO';
            """, company, transaction);
        command.Parameters.Add("@Attempt", SqlDbType.UniqueIdentifier).Value = attempt;
        command.Parameters.Add("@Results", SqlDbType.NVarChar, -1).Value = JsonSerializer.Serialize(results);
        await command.ExecuteNonQueryAsync(ct);
        await transaction.CommitAsync(ct);
    }

    internal async Task<ZeusArticlePostingPage> ListAsync(long company, string? query, int page, CancellationToken ct)
    {
        var filter = query?.Trim() ?? "";
        if (filter.Length > 100 || filter.Any(char.IsControl))
            throw new ArgumentException("Escribe una búsqueda de hasta 100 caracteres.");
        if (page < 1) throw new ArgumentException("Selecciona una página válida.");

        await using var connection = await connections.OpenAsync(company, false, ct);
        await using var command = ZeusRepository.Command(connection, """
            SELECT Codigo,Descripcion,Presentacion,Origen,Referencia,Estado,Detalle,FechaUtc
            FROM core.ZeusArticuloEnvio
            WHERE EmpresaId=@E AND (@Q=N''
                OR CHARINDEX(@Q,Codigo COLLATE Latin1_General_100_CI_AI)>0
                OR CHARINDEX(@Q,Descripcion COLLATE Latin1_General_100_CI_AI)>0
                OR CHARINDEX(@Q,Referencia COLLATE Latin1_General_100_CI_AI)>0
                OR CHARINDEX(@Q,Presentacion COLLATE Latin1_General_100_CI_AI)>0)
            ORDER BY FechaUtc DESC,IntentoId DESC,Codigo
            OFFSET @Offset ROWS FETCH NEXT @Take ROWS ONLY;
            """, company);
        command.Parameters.Add("@Q", SqlDbType.NVarChar, 100).Value = filter;
        command.Parameters.Add("@Offset", SqlDbType.BigInt).Value = (page - 1L) * PageSize;
        command.Parameters.Add("@Take", SqlDbType.Int).Value = PageSize + 1;

        var items = new List<ZeusArticlePostingEntry>(PageSize + 1);
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            items.Add(new(reader.GetString(0), reader.GetString(1), Text(2), reader.GetString(3), Text(4), reader.GetString(5), Text(6),
                DateTime.SpecifyKind(reader.GetDateTime(7), DateTimeKind.Utc)));
        }

        var hasMore = items.Count > PageSize;
        if (hasMore) items.RemoveAt(PageSize);
        return new(items, page, hasMore);

        string? Text(int column) => reader.IsDBNull(column) ? null : reader.GetString(column);
    }
}
