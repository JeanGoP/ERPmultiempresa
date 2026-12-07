using System.Data;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;

namespace NexoERP.Api.Zeus;

public sealed class ZeusInventoryArticleWriter(ZeusConnectionStore connections, ZeusInventoryArticleTrackingRepository tracking,
    ILogger<ZeusInventoryArticleWriter> logger)
{
    internal sealed record NewArticle(string Code, string Description, string Unit, bool Serial, bool Lot, bool Perishable,
        decimal? Vat, string? Presentation);

    internal sealed record InventoryArticle(string Presentation, string? Group, string? Type, string? Valuation,
        bool Disabled, bool Serial, bool Lot, bool Perishable, decimal? Vat);

    public async Task EnsureCreatedAsync(long company, SqlConnection local, SqlTransaction localTransaction,
        IReadOnlyDictionary<long, string?> presentations, string source, string? reference, CancellationToken ct)
    {
        if (presentations.Count == 0) return;

        var articles = await ReadLocalArticlesAsync(company, local, localTransaction, presentations, ct);
        var attempt = await tracking.StartAsync(company, source, reference,
            articles.Select(article => new ZeusArticlePostingItem(article.Code, article.Description, article.Presentation)).ToArray(), ct);
        IReadOnlyList<ZeusArticlePostingResult> results;
        try
        {
            var target = await connections.ResolveInventoryArticleDestinationAsync(company, local, localTransaction, ct);
            await using var inventory = new SqlConnection(target.ConnectionString);
            await inventory.OpenAsync(ct);
            results = await WriteAsync(inventory, articles, target.TemplateCode, target.TemplatePresentation, ct);
        }
        catch (Exception error) when (error is SqlException or ArgumentException or OperationCanceledException)
        {
            var message = error switch
            {
                SqlException { Number: 52173 } => "El código, la presentación o la descripción tienen caracteres que la base de inventario no admite.",
                SqlException { Number: 52174 or 229 or 2812 } => "Revisa el permiso de ejecución de SpWSG_Articulo en la conexión de inventario.",
                SqlException sql => $"El alta en inventario quedó sin confirmar (SQL {sql.Number}). Revisa la conexión y el artículo modelo.",
                OperationCanceledException => "Se interrumpió la solicitud antes de confirmar el alta en inventario.",
                _ => error.Message
            };
            await CompleteAttemptAsync(company, attempt, articles.Select(article => new ZeusArticlePostingResult(
                article.Code, article.Presentation, "REQUIERE_REVISION", message)).ToArray());
            if (error is SqlException) throw new ArgumentException(message, error);
            throw;
        }
        await CompleteAttemptAsync(company, attempt, results);
    }

    private async Task CompleteAttemptAsync(long company, Guid attempt, IReadOnlyList<ZeusArticlePostingResult> results)
    {
        try { await tracking.CompleteAsync(company, attempt, results, CancellationToken.None); }
        catch (SqlException error)
        {
            // Se conserva el intento inicial para revisión si falla el guardado del estado final.
            logger.LogWarning("Pendiente el estado del alta {Intento} de la empresa {EmpresaId}. Código SQL {CodigoSql}.",
                attempt, company, error.Number);
        }
    }

    private static async Task<IReadOnlyList<NewArticle>> ReadLocalArticlesAsync(long company, SqlConnection local,
        SqlTransaction transaction, IReadOnlyDictionary<long, string?> presentations, CancellationToken ct)
    {
        await using var command = ZeusRepository.Command(local, """
            SELECT a.ArticuloId,a.Codigo,a.Descripcion,u.Nombre,a.ManejaSerial,a.ManejaLote,a.RequiereVencimiento,a.PorcentajeIvaVenta
            FROM inv.Articulo a
            JOIN inv.UnidadMedida u ON u.EmpresaId=a.EmpresaId AND u.UnidadMedidaId=a.UnidadBaseId
            JOIN OPENJSON(@Articles) WITH (Id bigint '$') ids ON ids.Id=a.ArticuloId
            WHERE a.EmpresaId=@E AND a.Activo=1 AND a.Tipo IN('INVENTARIO','ACTIVO_FIJO');
            """, company, transaction);
        command.Parameters.Add("@Articles", SqlDbType.NVarChar, -1).Value = System.Text.Json.JsonSerializer.Serialize(presentations.Keys);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var result = new List<NewArticle>(presentations.Count);
        while (await reader.ReadAsync(ct))
        {
            result.Add(new(reader.GetString(1).Trim(), reader.GetString(2).Trim(), reader.GetString(3).Trim(),
                reader.GetBoolean(4), reader.GetBoolean(5), reader.GetBoolean(6), reader.IsDBNull(7) ? null : reader.GetDecimal(7),
                presentations[reader.GetInt64(0)]?.Trim()));
        }
        if (result.Count != presentations.Count) throw new ArgumentException("No se pudieron validar todos los artículos nuevos de esta empresa.");
        return result;
    }

    internal static async Task<IReadOnlyList<ZeusArticlePostingResult>> WriteAsync(SqlConnection inventory, IReadOnlyList<NewArticle> articles,
        string? templateCode, string? templatePresentation, CancellationToken ct)
    {
        await using var transaction = (SqlTransaction)await inventory.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        InventoryArticle? template = null;
        var results = new List<ZeusArticlePostingResult>(articles.Count);
        foreach (var article in articles.OrderBy(item => item.Code, StringComparer.OrdinalIgnoreCase))
        {
            ValidateText(article.Code, 50, "código del artículo");
            var presentation = string.IsNullOrWhiteSpace(article.Presentation) ? null : article.Presentation;
            if (presentation is not null) ValidateText(presentation, 150, "presentación del artículo");
            var existing = await FindAsync(inventory, transaction, article.Code, presentation, ct);
            if (existing is not null)
            {
                VerifyControls(article, existing);
                results.Add(new(article.Code, existing.Presentation, "YA_EXISTIA"));
                continue;
            }

            if (string.IsNullOrWhiteSpace(templateCode))
                throw new ArgumentException($"Para crear {article.Code}, configura un artículo modelo en Integraciones.");
            ValidateText(templateCode, 50, "código del artículo modelo");
            if (string.IsNullOrWhiteSpace(templatePresentation)) templatePresentation = null;
            else ValidateText(templatePresentation, 150, "presentación del artículo modelo");

            template ??= await FindAsync(inventory, transaction, templateCode, templatePresentation, ct)
                ?? throw new ArgumentException("El artículo modelo configurado en Integraciones no existe en la base de inventario.");
            presentation ??= article.Unit.ToUpperInvariant();
            var xml = BuildXml(article, template, presentation);
            await InsertAsync(inventory, transaction, xml, ct);
            var inserted = await FindAsync(inventory, transaction, article.Code, presentation, ct)
                ?? throw new ArgumentException($"Inventario no confirmó el alta de {article.Code}.");
            VerifyControls(article, inserted);
            if (inserted.Group != template.Group || inserted.Type != template.Type || inserted.Valuation != template.Valuation
                || (article.Vat ?? template.Vat) is decimal vat && inserted.Vat != vat)
                throw new ArgumentException($"Inventario devolvió grupo, tipo, valorización o IVA distintos a los solicitados para {article.Code}.");
            results.Add(new(article.Code, inserted.Presentation, "CONFIRMADO"));
        }

        await transaction.CommitAsync(ct);
        return results;
    }

    private static async Task<InventoryArticle?> FindAsync(SqlConnection connection, SqlTransaction transaction,
        string code, string? presentation, CancellationToken ct)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandTimeout = 12;
        command.CommandText = """
            DECLARE @Code varchar(50)=CONVERT(varchar(50),@UnicodeCode),
                    @Presentation varchar(150)=CONVERT(varchar(150),@UnicodePresentation);
            IF CONVERT(nvarchar(50),@Code) COLLATE Latin1_General_100_BIN2 <> @UnicodeCode COLLATE Latin1_General_100_BIN2
              OR CONVERT(nvarchar(150),@Presentation) COLLATE Latin1_General_100_BIN2 <> @UnicodePresentation COLLATE Latin1_General_100_BIN2
                THROW 52173,'La referencia no es representable en inventario.',1;
            SELECT TOP(2) RTRIM(Presentacion),RTRIM(CONVERT(varchar(50),Grupo)),RTRIM(Tipo),RTRIM([Valorización]),
                CONVERT(bit,ISNULL(DesHabilitado,0)),CONVERT(bit,ISNULL(ExigeSerie,0)),
                CONVERT(bit,ISNULL(Lote,0)),CONVERT(bit,ISNULL(Perecedero,0)),CONVERT(decimal(18,4),PorcentajeIva)
            FROM dbo.Articulo WITH(UPDLOCK,HOLDLOCK)
            WHERE Codigo=@Code AND (@Presentation IS NULL OR Presentacion=@Presentation)
            ORDER BY ISNULL(DesHabilitado,0),IdArticulo;
            """;
        command.Parameters.Add("@UnicodeCode", SqlDbType.NVarChar, 50).Value = code;
        command.Parameters.Add("@UnicodePresentation", SqlDbType.NVarChar, 150).Value = (object?)presentation ?? DBNull.Value;
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) return null;
        var article = new InventoryArticle(Text(0) ?? "", Text(1), Text(2), Text(3), reader.GetBoolean(4),
            reader.GetBoolean(5), reader.GetBoolean(6), reader.GetBoolean(7), reader.IsDBNull(8) ? null : reader.GetDecimal(8));
        if (article.Disabled || string.IsNullOrEmpty(article.Presentation))
            throw new ArgumentException($"La referencia {code} está inactiva o no tiene presentación en inventario.");
        if (await reader.ReadAsync(ct) && !reader.GetBoolean(4))
            throw new ArgumentException($"La referencia {code} tiene varias presentaciones activas. Indica la presentación exacta de inventario.");
        return article;

        string? Text(int index) => reader.IsDBNull(index) ? null : reader.GetString(index);
    }

    private static async Task InsertAsync(SqlConnection connection, SqlTransaction transaction, string xml, CancellationToken ct)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandTimeout = 20;
        command.CommandText = """
            IF ISNULL(HAS_PERMS_BY_NAME(N'dbo.SpWSG_Articulo','OBJECT','EXECUTE'),0)<>1
                THROW 52174,'Falta permiso de alta en inventario.',1;
            DECLARE @Payload varchar(max)=CONVERT(varchar(max),@Xml),@Result int;
            IF CONVERT(nvarchar(max),@Payload) COLLATE Latin1_General_100_BIN2 <> @Xml COLLATE Latin1_General_100_BIN2
                THROW 52173,'El artículo no es representable en inventario.',1;
            EXEC @Result=dbo.SpWSG_Articulo @XML=@Payload;
            IF @Result<>0 THROW 52175,'Inventario rechazó el artículo.',1;
            """;
        command.Parameters.Add("@Xml", SqlDbType.NVarChar, -1).Value = xml;
        await command.ExecuteNonQueryAsync(ct);
    }

    internal static string BuildXml(NewArticle article, InventoryArticle template, string presentation)
    {
        ValidateText(article.Description, 1000, "descripción del artículo", allowLineBreaks: true);
        ValidateText(presentation, 150, "presentación del artículo");
        if (string.IsNullOrWhiteSpace(template.Group) || string.IsNullOrWhiteSpace(template.Type) || string.IsNullOrWhiteSpace(template.Valuation))
            throw new ArgumentException("Completa grupo, tipo y valorización del artículo modelo en inventario.");
        var vat = article.Vat ?? template.Vat;
        if (vat is decimal rate && rate != decimal.Truncate(rate))
            throw new ArgumentException($"La tarifa de IVA de {article.Code} usa decimales que SpWSG_Articulo no conserva.");

        var name = article.Description.Length <= 100 ? article.Description : article.Description[..100];
        if (char.IsHighSurrogate(name[^1])) name = name[..^1];
        return new XElement("Articulo", new XElement("Op", "I"), new XElement("Codigo", article.Code),
            new XElement("Nombre", name), new XElement("Descripcion", article.Description), new XElement("Grupo", template.Group),
            new XElement("Tipo", template.Type), new XElement("Valorizacion", template.Valuation), new XElement("Presentacion", presentation),
            new XElement("DesHabilitado", 0), new XElement("ExigeSerie", article.Serial ? 1 : 0), new XElement("Lote", article.Lot ? 1 : 0),
            new XElement("Perecedero", article.Perishable ? 1 : 0), vat.HasValue ? new XElement("PorcentajeIva", vat.Value) : null)
            .ToString(SaveOptions.DisableFormatting);
    }

    private static void VerifyControls(NewArticle source, InventoryArticle target)
    {
        if (source.Serial != target.Serial || source.Lot != target.Lot || source.Perishable != target.Perishable)
            throw new ArgumentException($"Los controles de serie, lote o vencimiento de {source.Code} no coinciden con inventario.");
    }

    private static void ValidateText(string value, int maximum, string field, bool allowLineBreaks = false)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > maximum
            || value.Any(c => char.IsControl(c) && !(allowLineBreaks && c is ('\r' or '\n' or '\t'))))
            throw new ArgumentException($"Completa {field} con un valor válido de hasta {maximum} caracteres.");
        try { XmlConvert.VerifyXmlChars(value); }
        catch (XmlException) { throw new ArgumentException($"El {field} contiene caracteres no válidos."); }
    }
}
