using System.Data;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Data.SqlClient;
using NexoERP.Api.Data;

namespace NexoERP.Api.MasterData;

public sealed record ArticlePriceListItem(long Id, string Code, string Name, string? Category, string? Brand, decimal? Price);
public sealed record ArticlePriceListChange(string Code, decimal Price, [property: JsonRequired] decimal? PreviousPrice);
public sealed record ArticlePriceListUpdate(ArticlePriceListChange[] Items);
public sealed record ArticlePriceListIssue(string Code, string Reason);
public sealed record ArticlePriceListUpdateResult(int Updated, IReadOnlyList<ArticlePriceListIssue> Conflicts);

public sealed class ArticlePriceListRepository(TenantConnectionFactory connections)
{
    private const int MaximumBatch = 500;
    private const decimal MaximumPrice = 9999999999999999.99m;

    public async Task<IReadOnlyList<ArticlePriceListItem>> ListAsync(long company, CancellationToken ct)
    {
        await using var connection = await connections.OpenAsync(company, false, ct);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT a.ArticuloId,a.Codigo,a.Descripcion,NULLIF(a.TipoInventario,'SIN_CLASIFICAR'),
                   COALESCE(manual.Nombre,m.Marca),a.PrecioListaConIva
            FROM inv.Articulo a
            OUTER APPLY inv.fn_MarcaPorReferenciaDescripcion(a.EmpresaId,a.Codigo,a.Descripcion) m
            LEFT JOIN inv.Marca manual ON manual.EmpresaId=a.EmpresaId AND manual.MarcaId=a.MarcaId
            WHERE a.EmpresaId=@Company AND a.Activo=1
            ORDER BY a.Codigo,a.ArticuloId;
            """;
        command.Parameters.Add("@Company", SqlDbType.BigInt).Value = company;
        var result = new List<ArticlePriceListItem>();
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            result.Add(new(reader.GetInt64(0), reader.GetString(1), reader.GetString(2), NullableText(reader, 3),
                NullableText(reader, 4), reader.IsDBNull(5) ? null : reader.GetDecimal(5)));
        return result;
    }

    public async Task<ArticlePriceListUpdateResult> UpdateAsync(long company, long actor, ArticlePriceListUpdate request, CancellationToken ct)
    {
        var incoming = request.Items;
        if (incoming is not { Length: > 0 and <= MaximumBatch })
            throw new ArgumentException($"Envía entre 1 y {MaximumBatch} precios por lote.");

        var codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var items = new List<ArticlePriceListChange>(incoming.Length);
        foreach (var item in incoming)
        {
            var code = item?.Code?.Trim();
            if (item is null || string.IsNullOrWhiteSpace(code) || code.Length > 50)
                throw new ArgumentException("Hay un código de artículo vacío o mayor de 50 caracteres.");
            if (!codes.Add(code)) throw new ArgumentException($"El código {code} está repetido en el lote.");
            if (!IsValidPrice(item.Price, positive: true))
                throw new ArgumentException($"El precio de {code} debe ser positivo, con hasta dos decimales.");
            if (item.PreviousPrice.HasValue && !IsValidPrice(item.PreviousPrice.Value, positive: false))
                throw new ArgumentException($"El precio anterior de {code} no es válido.");
            items.Add(item with { Code = code });
        }

        // Read and lock each matching article first, then apply all updates together with the audit events.
        // Resolve codes using the database's collation as well as checking for case-only repeats above.
        const string sql = """
            SELECT Code,Price,PreviousPrice
            INTO #Incoming
            FROM OPENJSON(@Items) WITH(Code nvarchar(50),Price decimal(18,2),PreviousPrice decimal(18,2));

            SELECT input.Code,input.Price,input.PreviousPrice,a.ArticuloId,a.PrecioListaConIva,a.Activo
            INTO #Compared
            FROM #Incoming input
            LEFT JOIN inv.Articulo a WITH(UPDLOCK,HOLDLOCK)
              ON a.EmpresaId=@Company AND a.Codigo=input.Code COLLATE DATABASE_DEFAULT;

            IF EXISTS (SELECT ArticuloId FROM #Compared WHERE ArticuloId IS NOT NULL GROUP BY ArticuloId HAVING COUNT(*)>1)
            BEGIN
                SELECT CAST(1 AS bit) AS Duplicate,CAST(0 AS int) AS Updated;
                RETURN;
            END;

            IF EXISTS (
                SELECT 1 FROM #Compared
                WHERE ArticuloId IS NULL OR Activo=0 OR PrecioListaConIva<>PreviousPrice
                   OR (PrecioListaConIva IS NULL AND PreviousPrice IS NOT NULL)
                   OR (PrecioListaConIva IS NOT NULL AND PreviousPrice IS NULL)
            )
            BEGIN
                SELECT CAST(0 AS bit) AS Duplicate,CAST(0 AS int) AS Updated;
                SELECT Code,
                    CASE WHEN ArticuloId IS NULL OR Activo=0 THEN 'ARTICULO_NO_ACTIVO'
                         ELSE 'PRECIO_CAMBIO' END
                FROM #Compared
                WHERE ArticuloId IS NULL OR Activo=0 OR PrecioListaConIva<>PreviousPrice
                   OR (PrecioListaConIva IS NULL AND PreviousPrice IS NOT NULL)
                   OR (PrecioListaConIva IS NOT NULL AND PreviousPrice IS NULL)
                ORDER BY Code;
                RETURN;
            END;

            DECLARE @Changes TABLE(ArticuloId bigint, Code nvarchar(50), BeforePrice decimal(18,2) NULL, AfterPrice decimal(18,2));
            UPDATE a
                SET PrecioListaConIva=c.Price
                OUTPUT inserted.ArticuloId,inserted.Codigo,deleted.PrecioListaConIva,inserted.PrecioListaConIva
                    INTO @Changes(ArticuloId, Code, BeforePrice, AfterPrice)
            FROM inv.Articulo a
            JOIN #Compared c ON c.ArticuloId=a.ArticuloId
            WHERE a.EmpresaId=@Company AND (a.PrecioListaConIva IS NULL OR a.PrecioListaConIva<>c.Price);

            INSERT audit.Evento(EmpresaId,UsuarioId,Operacion,Entidad,EntidadId,ValoresAnteriores,ValoresPosteriores,AplicacionOrigen)
            SELECT @Company,@Actor,'PRECIO_LISTA_ACTUALIZADO','inv.Articulo',CONVERT(nvarchar(100),c.ArticuloId),
                (SELECT c.Code AS Codigo,c.BeforePrice AS PrecioListaConIva FOR JSON PATH,WITHOUT_ARRAY_WRAPPER,INCLUDE_NULL_VALUES),
                (SELECT c.Code AS Codigo,c.AfterPrice AS PrecioListaConIva FOR JSON PATH,WITHOUT_ARRAY_WRAPPER),
                'MAESTROS'
            FROM @Changes c;

            SELECT CAST(0 AS bit) AS Duplicate,COUNT(*) AS Updated FROM @Changes;
            """;

        await using var connection = await connections.OpenAsync(company, false, ct);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        command.Parameters.Add("@Company", SqlDbType.BigInt).Value = company;
        command.Parameters.Add("@Actor", SqlDbType.BigInt).Value = actor;
        command.Parameters.Add("@Items", SqlDbType.NVarChar, -1).Value = JsonSerializer.Serialize(items);
        var conflicts = new List<ArticlePriceListIssue>();
        int updated;
        await using (var reader = await command.ExecuteReaderAsync(ct))
        {
            if (!await reader.ReadAsync(ct)) throw new InvalidOperationException("No se confirmó la actualización de precios.");
            if (reader.GetBoolean(0)) throw new ArgumentException("Dos códigos del lote corresponden al mismo artículo.");
            updated = reader.GetInt32(1);
            if (await reader.NextResultAsync(ct))
                while (await reader.ReadAsync(ct))
                    conflicts.Add(new(reader.GetString(0), reader.GetString(1)));
        }
        if (conflicts.Count == 0) await transaction.CommitAsync(ct);
        else await transaction.RollbackAsync(ct);
        return new(updated, conflicts);
    }

    private static bool IsValidPrice(decimal value, bool positive) =>
        (positive ? value > 0 : value >= 0) && value <= MaximumPrice && decimal.Round(value, 2) == value;

    private static string? NullableText(SqlDataReader reader, int index) => reader.IsDBNull(index) ? null : reader.GetString(index);
}
