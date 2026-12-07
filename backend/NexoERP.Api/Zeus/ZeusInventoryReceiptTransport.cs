using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;

namespace NexoERP.Api.Zeus;

public sealed class ZeusInventoryReceiptTransport(ZeusConnectionStore connections)
{
    private const string Confirmed = "CONTABILIZADO";
    private const string Rejected = "RECHAZADO";
    private const string Uncertain = "INCIERTO";
    internal sealed record Article(string Presentacion,string? Grupo,string? Tipo,string? Valorizacion,bool ExigeSerie=false);
    internal sealed record Concept(string Codigo,string Detalle,decimal Cantidad,decimal Precio,decimal Descuento,decimal Total);
    private sealed record Entry(decimal Consecutivo,string Documento,string Fuente,DateOnly Fecha,string Proveedor,string Factura,
        string Estado,string? Marcador);

    internal async Task<ZeusInventoryReceiptResult> SendAsync(long company,Guid key,ZeusInventoryReceiptSnapshot receipt,CancellationToken ct)
    {
        SqlConnection? connection=null;
        SqlTransaction? transaction=null;
        var writesStarted=false;
        var commitStarted=false;
        try
        {
            Validate(key,receipt);
            connection=await OpenAsync(company,receipt,ct);
            transaction=(SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.Serializable,ct);
            await CheckLedgerRouteAsync(connection,transaction,receipt.BaseContable,ct);
            var ledgerPrefix=LedgerPrefix(receipt.BaseContable);
            var marker=Marker(key);
            await AcquireLockAsync(connection,transaction,receipt,ct);
            var existing=await ReadEntryAsync(connection,transaction,receipt,marker,ct);
            var concepts=await ReadConceptsAsync(connection,transaction,receipt,ct);
            if(existing is not null)
            {
                await VerifyAsync(connection,transaction,ledgerPrefix,receipt,existing,marker,concepts,ct);
                await transaction.RollbackAsync(CancellationToken.None);
                return new(Confirmed,existing.Fuente,existing.Documento,existing.Consecutivo,null);
            }
            var (currency,series,lot)=await CheckDestinationAsync(connection,transaction,receipt,ledgerPrefix,ct);
            var articles=new Dictionary<string,Article>(StringComparer.OrdinalIgnoreCase);
            var pending=new List<(ZeusInventoryReceiptLine Line,Article Template)>();
            Article? template=null;
            foreach(var group in receipt.Productos.GroupBy(line=>line.Codigo,StringComparer.OrdinalIgnoreCase))
            {
                var line=group.First();
                if(group.Any(item=>item.RequiereSerial!=line.RequiereSerial||!Same(item.PresentacionNueva,line.PresentacionNueva)))
                    throw new ArgumentException($"La referencia {line.Codigo} tiene controles de serie o presentaciones distintos en el mismo documento.");
                var existingArticle=await ReadArticleAsync(connection,transaction,line.Codigo,line.PresentacionNueva,ct);
                if(existingArticle is not null)
                {
                    if(existingArticle.ExigeSerie!=line.RequiereSerial)
                        throw new ArgumentException($"El artículo {line.Codigo} tiene un control de series distinto en inventario.");
                    articles.Add(line.Codigo,existingArticle);
                    continue;
                }
                if(string.IsNullOrWhiteSpace(receipt.PlantillaArticulo))
                    throw new ArgumentException($"El artículo {line.Codigo} falta en inventario. Configura una referencia activa como plantilla para crearlo.");
                template??=await ReadArticleAsync(connection,transaction,receipt.PlantillaArticulo,null,ct)
                    ?? throw new ArgumentException("La referencia configurada como plantilla no existe en inventario.");
                if(line.Nombre.Length>100||string.IsNullOrWhiteSpace(template.Grupo)||string.IsNullOrWhiteSpace(template.Tipo)||string.IsNullOrWhiteSpace(template.Valorizacion)
                    ||group.Any(item=>item.IvaPct!=line.IvaPct||!Same(item.Nombre,line.Nombre)))
                    throw new ArgumentException($"No se puede crear {line.Codigo}. Revisa grupo, tipo y valorización de la plantilla, el nombre y el IVA de sus líneas.");
                if(template.ExigeSerie!=line.RequiereSerial)
                    throw new ArgumentException($"Usa una plantilla con el mismo control de series que el artículo {line.Codigo}.");
                if(line.RequiereSerial&&string.IsNullOrWhiteSpace(line.PresentacionNueva))
                    throw new ArgumentException($"Completa el modelo y el color de {line.Codigo} para crear su presentación de inventario.");
                pending.Add((line,template with{Presentacion=line.PresentacionNueva??template.Presentacion}));
            }
            foreach(var (line,articleTemplate) in pending)
            {
                writesStarted=true;
                await CreateArticleAsync(connection,transaction,line,articleTemplate,ct);
                var article=await ReadArticleAsync(connection,transaction,line.Codigo,articleTemplate.Presentacion,ct);
                if(article is null||!Same(article.Presentacion,articleTemplate.Presentacion)
                    ||!Same(article.Grupo,articleTemplate.Grupo)||!Same(article.Tipo,articleTemplate.Tipo)||!Same(article.Valorizacion,articleTemplate.Valorizacion)
                    ||article.ExigeSerie!=line.RequiereSerial)
                    throw new InvalidOperationException($"Inventario no confirmó el alta del artículo {line.Codigo} con los datos de la plantilla.");
                articles.Add(line.Codigo,article);
            }
            var xml=EntryXml(receipt,marker,currency,series,articles,lot,concepts);
            writesStarted=true;
            var number=await CreateEntryAsync(connection,transaction,xml,ct);
            var entry=await ReadEntryAsync(connection,transaction,receipt,marker,ct);
            if(entry is null||entry.Consecutivo!=number)
                throw new InvalidOperationException("Inventario no confirmó el consecutivo y la referencia de la entrada.");
            await VerifyAsync(connection,transaction,ledgerPrefix,receipt,entry,marker,concepts,ct,lot);
            commitStarted=true;
            await transaction.CommitAsync(ct);
            return new(Confirmed,entry.Fuente,entry.Documento,entry.Consecutivo,null);
        }
        catch(Exception error) when (error is ArgumentException or InvalidOperationException or SqlException or OperationCanceledException)
        {
            var rolledBack=await RollbackAsync(transaction);
            if(commitStarted||(writesStarted&&!rolledBack))
                return new(Uncertain,null,null,null,"No se pudo confirmar el resultado. Conciliación requerida antes de volver a enviar.");
            if(error is OperationCanceledException && ct.IsCancellationRequested) throw;
            var message=error is SqlException sql && sql.Number is not (50000 or 52166)
                ? $"La base de inventario rechazó el envío (SQL {sql.Number}). Revisa los permisos y la configuración de los maestros."
                : error.Message;
            return new(Rejected,null,null,null,message);
        }
        finally
        {
            if(transaction is not null) await transaction.DisposeAsync();
            if(connection is not null) await connection.DisposeAsync();
        }
    }

    internal async Task<ZeusInventoryReceiptResult> ReconcileAsync(long company,Guid key,ZeusInventoryReceiptSnapshot receipt,CancellationToken ct)
    {
        try
        {
            Validate(key,receipt);
            await using var connection=await OpenAsync(company,receipt,ct);
            await using var transaction=(SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.Serializable,ct);
            await CheckLedgerRouteAsync(connection,transaction,receipt.BaseContable,ct);
            var marker=Marker(key);
            var entry=await ReadEntryAsync(connection,transaction,receipt,marker,ct);
            if(entry is null)
                return new(Uncertain,null,null,null,"Inventario aún no confirma una entrada con la referencia de este envío.");
            var concepts=await ReadConceptsAsync(connection,transaction,receipt,ct);
            await VerifyAsync(connection,transaction,LedgerPrefix(receipt.BaseContable),receipt,entry,marker,concepts,ct);
            return new(Confirmed,entry.Fuente,entry.Documento,entry.Consecutivo,null);
        }
        catch(Exception error) when(error is ArgumentException or InvalidOperationException or SqlException)
        {
            return new(Uncertain,null,null,null,error is SqlException sql && sql.Number!=52166
                ? $"No se pudo verificar la entrada y su comprobante (SQL {sql.Number})."
                : error.Message);
        }
    }

    private async Task<SqlConnection> OpenAsync(long company,ZeusInventoryReceiptSnapshot receipt,CancellationToken ct)
    {
        var inventory=await connections.ResolveInventoryAsync(company,ct)
            ?? throw new ArgumentException("Falta la conexión privada a la base de inventario.");
        var accounting=await connections.ResolveAsync(company,ct)
            ?? throw new ArgumentException("Falta la conexión privada a la base contable.");
        var inv=new SqlConnectionStringBuilder(inventory);
        var ledger=new SqlConnectionStringBuilder(accounting);
        if(!Same(inv.DataSource,receipt.Servidor)||!Same(ledger.DataSource,receipt.Servidor)
            ||!Same(inv.InitialCatalog,receipt.BaseInventario)||!Same(ledger.InitialCatalog,receipt.BaseContable))
            throw new ArgumentException("El destino configurado cambió desde que se guardó la entrada.");
        inv.ApplicationName="NexoERP.Inventario.Entrada";
        var connection=new SqlConnection(inv.ConnectionString);
        try
        {
            await connection.OpenAsync(ct);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    private static async Task CheckLedgerRouteAsync(SqlConnection connection,SqlTransaction tx,string accounting,CancellationToken ct)
    {
        await using var cmd=Command(connection,tx,"""
            DECLARE @Routes TABLE(Objeto sysname,Servidor sysname,BaseDatos sysname);
            INSERT @Routes
            SELECT 'DOCUMENT',source_server,source_database
            FROM sys.dm_exec_describe_first_result_set(N'SELECT FNTEDCTO FROM dbo.DOCUMENT',NULL,1)
            WHERE name='FNTEDCTO' AND error_number IS NULL AND is_hidden=0 AND source_table='DOCUMENT'
            UNION ALL
            SELECT 'TRANSAC',source_server,source_database
            FROM sys.dm_exec_describe_first_result_set(N'SELECT IDFUENTE FROM dbo.TRANSAC',NULL,1)
            WHERE name='IDFUENTE' AND error_number IS NULL AND is_hidden=0 AND source_table='TRANSAC'
            UNION ALL
            SELECT name,PARSENAME(base_object_name,4),PARSENAME(base_object_name,3)
            FROM sys.synonyms WHERE schema_id=SCHEMA_ID('dbo') AND name IN('DOCUMENT','TRANSAC','spInsertarDatosEnContabilidad');
            IF HAS_PERMS_BY_NAME(DB_NAME(),'DATABASE','VIEW DEFINITION')=1
            BEGIN
                INSERT @Routes
                SELECT o.name,d.referenced_server_name,d.referenced_database_name
                FROM sys.objects o JOIN sys.sql_expression_dependencies d ON d.referencing_id=o.object_id
                WHERE o.schema_id=SCHEMA_ID('dbo') AND o.name IN('DOCUMENT','TRANSAC','spInsertarDatosEnContabilidad','SPMovContableInventario')
                  AND d.referenced_entity_name IN('DOCUMENT','TRANSAC','spInsertarDatosEnContabilidad','spWSG_Contabilidad')
                  AND (d.referenced_database_name IS NOT NULL OR d.referenced_server_name IS NOT NULL);
            END;
            IF EXISTS(SELECT 1 FROM @Routes WHERE (Servidor IS NOT NULL AND UPPER(Servidor)<>UPPER(@@SERVERNAME))
                      OR UPPER(ISNULL(BaseDatos,''))<>UPPER(@Accounting))
                THROW 52166,'La base de inventario está vinculada a otra contabilidad. Revisa las dos bases en la configuración de la empresa.',1;
            IF NOT EXISTS(SELECT 1 FROM @Routes WHERE Objeto='DOCUMENT') OR NOT EXISTS(SELECT 1 FROM @Routes WHERE Objeto='TRANSAC')
                THROW 52166,'No se pudo comprobar a qué base contable está vinculado el inventario. Verifica el destino y el acceso a los metadatos.',1;
            """);
        cmd.Parameters.Add("@Accounting",SqlDbType.NVarChar,128).Value=accounting;
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task<bool> RollbackAsync(SqlTransaction? transaction)
    {
        if(transaction is null) return false;
        try
        {
            await transaction.RollbackAsync(CancellationToken.None);
            return true;
        }
        catch(Exception error) when (error is SqlException or InvalidOperationException) { return false; }
    }

    private static async Task AcquireLockAsync(SqlConnection connection,SqlTransaction tx,ZeusInventoryReceiptSnapshot receipt,CancellationToken ct)
    {
        await using var cmd=Command(connection,tx,"""
            SET XACT_ABORT ON;
            DECLARE @LockResult int;
            EXEC @LockResult=sys.sp_getapplock @Resource=@Lock,@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=10000;
            IF @LockResult<0 THROW 52166,'La factura del proveedor está siendo procesada. Consulta su estado antes de reintentar.',1;
            """);
        var identity=Encoding.UTF8.GetBytes($"{receipt.Proveedor.ToUpperInvariant()}\n{receipt.Factura.ToUpperInvariant()}");
        cmd.Parameters.Add("@Lock",SqlDbType.NVarChar,100).Value="Nexo.Recepcion:"+Convert.ToHexString(SHA256.HashData(identity));
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task<Entry?> ReadEntryAsync(SqlConnection connection,SqlTransaction tx,ZeusInventoryReceiptSnapshot receipt,string marker,CancellationToken ct)
    {
        await using var cmd=Command(connection,tx,"""
            SELECT e.Consecutivo,RTRIM(CONVERT(varchar(30),e.Documento)),RTRIM(CONVERT(varchar(30),e.Fuente)),
                   CONVERT(date,e.Fecha),RTRIM(CONVERT(varchar(50),e.Proveedor)),RTRIM(CONVERT(varchar(50),e.FacturaProveedor)),
                   RTRIM(CONVERT(varchar(30),e.Estado)),a.DatoExterno2
            FROM dbo.Entrada e WITH(UPDLOCK,HOLDLOCK)
            LEFT JOIN dbo.DocumentosDatosAdicionales a WITH(UPDLOCK,HOLDLOCK) ON a.TipoDocumento=2 AND a.Documento=e.Consecutivo
            WHERE (e.Proveedor=@Supplier AND e.FacturaProveedor=@Invoice) OR a.DatoExterno2=@Marker;
            """);
        AddDocumentKey(cmd,receipt,marker);
        await using var reader=await cmd.ExecuteReaderAsync(ct);
        if(!await reader.ReadAsync(ct))return null;
        var entry=new Entry(Convert.ToDecimal(reader.GetValue(0)),Text(reader,1)??"",Text(reader,2)??"",
            DateOnly.FromDateTime(reader.GetDateTime(3)),Text(reader,4)??"",Text(reader,5)??"",Text(reader,6)??"",Text(reader,7));
        if(await reader.ReadAsync(ct)||!Same(marker,entry.Marcador)||!Same(receipt.Proveedor,entry.Proveedor)||!Same(receipt.Factura,entry.Factura))
            throw new ArgumentException("Inventario ya tiene una entrada para esta factura con otra referencia. Revisa el documento original.");
        return entry;
    }

    private static async Task<Article?> ReadArticleAsync(SqlConnection connection,SqlTransaction tx,string code,string? presentation,CancellationToken ct)
    {
        await using var cmd=Command(connection,tx,"""
            IF @Presentation IS NOT NULL AND EXISTS(SELECT 1 FROM dbo.Articulo WITH(UPDLOCK,HOLDLOCK) WHERE Codigo=@Code)
               AND NOT EXISTS(SELECT 1 FROM dbo.Articulo WITH(UPDLOCK,HOLDLOCK) WHERE Codigo=@Code AND Presentacion=@Presentation)
                THROW 52166,'La referencia existe con otra presentación. Revisa su modelo y color en el catálogo de inventario.',1;
            SELECT TOP(2) RTRIM(Presentacion),RTRIM(CONVERT(varchar(100),Grupo)),RTRIM(CONVERT(varchar(30),Tipo)),
                   RTRIM(CONVERT(varchar(30),[Valorización])),CONVERT(bit,ISNULL(DesHabilitado,0)),
                   COUNT(*) OVER(PARTITION BY Presentacion),CONVERT(bit,ISNULL(ExigeSerie,0))
            FROM dbo.Articulo WITH(UPDLOCK,HOLDLOCK) WHERE Codigo=@Code AND (@Presentation IS NULL OR Presentacion=@Presentation)
            ORDER BY ISNULL(DesHabilitado,0),Presentacion;
            """);
        cmd.Parameters.Add("@Code",SqlDbType.VarChar,50).Value=code;
        cmd.Parameters.Add("@Presentation",SqlDbType.VarChar,150).Value=(object?)presentation??DBNull.Value;
        await using var reader=await cmd.ExecuteReaderAsync(ct);
        if(!await reader.ReadAsync(ct))return null;
        var found=Text(reader,0);
        var article=new Article(found??"",Text(reader,1),Text(reader,2),Text(reader,3),reader.GetBoolean(6));
        if(reader.GetBoolean(4)||reader.GetInt32(5)!=1||string.IsNullOrWhiteSpace(found)||(presentation is not null&&!Same(presentation,found))
            ||(await reader.ReadAsync(ct)&&!reader.GetBoolean(4)))
            throw new ArgumentException($"El artículo {code} está inactivo o no tiene una presentación única. Revisa su maestro en inventario.");
        return article;
    }

    private static async Task<(string Currency,string Series,string GeneralLot)> CheckDestinationAsync(SqlConnection connection,SqlTransaction tx,
        ZeusInventoryReceiptSnapshot receipt,string ledgerPrefix,CancellationToken ct)
    {
        await using var cmd=Command(connection,tx,$"""
            IF NOT EXISTS(SELECT 1 FROM dbo.Parametros WHERE Id=3 AND UPPER(RTRIM(Valor))='S')
               OR EXISTS(SELECT 1 FROM dbo.Parametros WHERE Id=18 AND UPPER(RTRIM(Valor))='LOTE')
               OR EXISTS(SELECT 1 FROM dbo.Parametros WHERE Id=10923 AND UPPER(RTRIM(Valor))='S')
                THROW 52166,'El destino no tiene habilitada la contabilización inmediata compatible de entradas.',1;
            IF ISNULL(HAS_PERMS_BY_NAME('dbo.spWSG_EntradaMercancia','OBJECT','EXECUTE'),0)<>1
                THROW 52166,'La conexión de inventario requiere permiso para registrar entradas de mercancía.',1;
            IF NOT EXISTS(SELECT 1 FROM dbo.FUENTES f JOIN dbo.TipoDocumento t ON t.DocumentoContable=f.IDTIPDOC
                          WHERE f.IDFUENTE=@Source AND t.Id=2)
                THROW 52166,'La fuente configurada debe pertenecer al tipo de documento entrada de mercancía.',1;
            IF NOT EXISTS(SELECT 1 FROM dbo.Ubicacion WHERE Codigo='')
               OR NOT EXISTS(SELECT 1 FROM dbo.Clasificacion WHERE Codigo=0)
                THROW 52166,'Inventario requiere los códigos de ubicación y clasificación para estas líneas.',1;
            IF EXISTS(SELECT 1 FROM {ledgerPrefix}TRANSAC WITH(HOLDLOCK)
                      WHERE NUMEFAC=@Invoice AND (CLIPRV=@Supplier OR NITTRA=@Supplier) AND VALORTRA<0 AND STATUSTRA IN('AC','XA'))
                THROW 52166,'La factura ya tiene un comprobante en contabilidad. Identifica el registro de inventario antes de continuar.',1;
            SELECT RTRIM(CONVERT(varchar(3),p.Valor))
            FROM dbo.Parametros p JOIN dbo.Monedas m ON m.IDMONEDA=RTRIM(p.Valor)
            WHERE p.Id=5;
            SELECT DISTINCT RTRIM(CONVERT(varchar(30),Inicio)) FROM dbo.NumCons WHERE IDFUENTE=@Source AND RTRIM(CONVERT(varchar(30),Inicio))=@Series;
            SELECT TOP(1) RTRIM(Codigo),COUNT(*) OVER(PARTITION BY Codigo)
            FROM dbo.Lote WITH(HOLDLOCK) WHERE Codigo IN('0','')
            ORDER BY CASE WHEN Codigo='0' THEN 0 ELSE 1 END;
            """);
        AddDocumentKey(cmd,receipt);
        cmd.Parameters.Add("@Source",SqlDbType.VarChar,2).Value=receipt.Fuente;
        cmd.Parameters.Add("@Series",SqlDbType.VarChar,30).Value=receipt.Serie;
        await using var reader=await cmd.ExecuteReaderAsync(ct);
        if(!await reader.ReadAsync(ct))throw new ArgumentException("La moneda local de la base de inventario no está configurada.");
        var currency=reader.GetString(0);
        await reader.NextResultAsync(ct);
        if(!await reader.ReadAsync(ct))throw new ArgumentException("La serie contable configurada no está disponible para la fuente en inventario.");
        var series=reader.GetString(0);
        await reader.NextResultAsync(ct);
        if(!await reader.ReadAsync(ct)||reader.GetInt32(1)!=1)
            throw new ArgumentException("Inventario requiere un código de lote general único para estas líneas.");
        return (currency,series,reader.GetString(0));
    }

    private static async Task CreateArticleAsync(SqlConnection connection,SqlTransaction tx,ZeusInventoryReceiptLine line,Article template,CancellationToken ct)
    {
        await using var cmd=Procedure(connection,tx,"dbo.spWSG_Articulo",ArticleXml(line,template));
        var result=cmd.Parameters.Add("@Result",SqlDbType.Int);
        result.Direction=ParameterDirection.ReturnValue;
        await cmd.ExecuteNonQueryAsync(ct);
        if(Convert.ToInt32(result.Value)!=0)throw new InvalidOperationException($"Inventario rechazó el alta del artículo {line.Codigo}.");
    }

    private static async Task<decimal> CreateEntryAsync(SqlConnection connection,SqlTransaction tx,string xml,CancellationToken ct)
    {
        await using var cmd=Procedure(connection,tx,"dbo.spWSG_EntradaMercancia",xml);
        cmd.Parameters.Add("@DevolverConsecutivo",SqlDbType.Bit).Value=false;
        var number=cmd.Parameters.Add("@ConsecutivoDevuelto",SqlDbType.Decimal);
        number.Precision=18;
        number.Scale=0;
        number.Direction=ParameterDirection.Output;
        await cmd.ExecuteNonQueryAsync(ct);
        if(number.Value is not decimal value||value<=0)
            throw new InvalidOperationException("Inventario no devolvió un consecutivo de entrada válido.");
        return value;
    }

    private static async Task<IReadOnlyList<Concept>> ReadConceptsAsync(SqlConnection connection,SqlTransaction tx,
        ZeusInventoryReceiptSnapshot receipt,CancellationToken ct)
    {
        var freight=receipt.Fletes.FirstOrDefault()?.ConceptoFlete;
        if(freight is null&&receipt.AjusteAlPeso==0)return [];
        await using var cmd=Command(connection,tx,"""
            SELECT RTRIM(Codigo) FROM dbo.Concepto WITH(HOLDLOCK)
            WHERE Tipo=2 AND Codigo=@Freight AND RTRIM(DBCR) COLLATE Latin1_General_100_CI_AI='DEBITO';
            SELECT RTRIM(Codigo) FROM dbo.Concepto WITH(HOLDLOCK)
            WHERE Tipo=2 AND LTRIM(RTRIM(Nombre)) COLLATE Latin1_General_100_CI_AI=@Name
              AND AfectaInventario=0 AND RTRIM(DBCR) COLLATE Latin1_General_100_CI_AI=@Direction;
            """);
        cmd.Parameters.Add("@Freight",SqlDbType.VarChar,30).Value=(object?)freight??DBNull.Value;
        cmd.Parameters.Add("@Name",SqlDbType.VarChar,30).Value=freight is null?"AJUSTE AL PESO":"IVA EN SERVICIOS";
        cmd.Parameters.Add("@Direction",SqlDbType.VarChar,10).Value=freight is null&&receipt.AjusteAlPeso<0?"CREDITO":"DEBITO";
        await using var reader=await cmd.ExecuteReaderAsync(ct);
        if(freight is not null&&(!await reader.ReadAsync(ct)||await reader.ReadAsync(ct)))
            throw new ArgumentException($"El concepto de flete {freight} debe identificar un concepto de débito de entrada en inventario.");
        if(freight is not null&&receipt.IvaFletes==0)return BuildConcepts(receipt,null);
        await reader.NextResultAsync(ct);
        var code=await reader.ReadAsync(ct)?Text(reader,0):null;
        if(string.IsNullOrWhiteSpace(code)||code.Length>30||await reader.ReadAsync(ct))
            throw new ArgumentException(freight is not null
                ? "Configura un único concepto IVA en servicios para el IVA de fletes en la entrada de inventario."
                : "Configura un único concepto Ajuste al peso del signo requerido para conservar el valor de la factura.");
        return BuildConcepts(receipt,code);
    }

    internal static IReadOnlyList<Concept> BuildConcepts(ZeusInventoryReceiptSnapshot receipt,string? taxOrAdjustmentCode)
    {
        var concepts=receipt.Fletes.Select(line=>new Concept(line.ConceptoFlete!,line.Nombre,line.Cantidad,
            line.PrecioUnitario,line.DescuentoPct,ZeusInventoryVat.Net(line))).ToList();
        var hasFreight=concepts.Count>0;
        var amount=hasFreight?receipt.IvaFletes:Math.Abs(receipt.AjusteAlPeso);
        if(amount==0)return concepts;
        if(string.IsNullOrWhiteSpace(taxOrAdjustmentCode)||concepts.Any(concept=>Same(concept.Codigo,taxOrAdjustmentCode)))
            throw new ArgumentException("El concepto de IVA o ajuste debe estar definido y ser distinto del flete.");
        var detail=hasFreight
            ? (receipt.AjusteAlPeso==0?"IVA DEL FLETE":"IVA DEL FLETE CON REDONDEO XML")
            : "AJUSTE AL PESO";
        concepts.Add(new(taxOrAdjustmentCode,detail,1,amount,0,amount));
        return concepts;
    }

    private static async Task VerifyAsync(SqlConnection connection,SqlTransaction tx,string ledgerPrefix,ZeusInventoryReceiptSnapshot receipt,
        Entry entry,string marker,IReadOnlyList<Concept> concepts,CancellationToken ct,string? lot=null)
    {
        if(entry.Consecutivo<=0||entry.Documento.Length is <1 or >10||!Same(entry.Fuente,receipt.Fuente)
            ||entry.Fecha!=receipt.FechaContable||!Same(entry.Estado,"Procesado")||!Same(entry.Marcador,marker))
            throw new InvalidOperationException("La entrada encontrada no coincide con el estado, fecha o fuente de la recepción.");
        await using var cmd=Command(connection,tx,$"""
            SELECT COUNT_BIG(*) FROM {ledgerPrefix}DOCUMENT
            WHERE FNTEDCTO=@Source AND NUMEDCTO=@Document AND TRY_CONVERT(date,FECHDCTO,111)=@Date
              AND SUDBDCTO=@TotalComprobante AND SUCRDCTO=@TotalComprobante;
            SELECT COALESCE(SUM(CASE WHEN VALORTRA>0 THEN VALORTRA END),0),
                   COALESCE(-SUM(CASE WHEN VALORTRA<0 THEN VALORTRA END),0),
                   COALESCE(-SUM(CASE WHEN INDCPITRA='3' AND NUMEFAC=@Invoice AND (CLIPRV=@Supplier OR NITTRA=@Supplier) THEN VALORTRA END),0)
            FROM {ledgerPrefix}TRANSAC
            WHERE IDFUENTE=@Source AND NUMDOCTRA=@Document AND TRY_CONVERT(date,FECHATRA,111)=@Date AND BU=@BU AND STATUSTRA IN('AC','XA');
            SELECT RTRIM(c.Codigo),COUNT_BIG(*),SUM(CONVERT(decimal(28,4),d.Total)),SUM(CONVERT(decimal(28,4),COALESCE(d.TotalIva,0)))
            FROM dbo.DocumentoConcepto d JOIN dbo.Concepto c ON c.Id=d.Concepto AND c.Tipo=2
            WHERE d.TipoDocumento=2 AND d.Documento=@Entry GROUP BY c.Codigo;
            SELECT CONVERT(decimal(18,6),COALESCE(PorcentajeIVA,0)),SUM(CONVERT(decimal(28,4),COALESCE(TotalIVACompras,0)))
            FROM dbo.MovimientoItems WHERE TipoDocumento=2 AND CodigoDocumento=@Entry
            GROUP BY CONVERT(decimal(18,6),COALESCE(PorcentajeIVA,0));
            """);
        AddDocumentKey(cmd,receipt);
        cmd.Parameters.Add("@Source",SqlDbType.VarChar,2).Value=entry.Fuente;
        cmd.Parameters.Add("@Document",SqlDbType.VarChar,10).Value=entry.Documento;
        cmd.Parameters.Add("@Date",SqlDbType.Date).Value=receipt.FechaContable.ToDateTime(TimeOnly.MinValue);
        cmd.Parameters.Add("@BU",SqlDbType.VarChar,25).Value=receipt.UnidadNegocio;
        var total=cmd.Parameters.Add("@TotalComprobante",SqlDbType.Decimal);
        total.Precision=20;
        total.Scale=4;
        var journalTotal=receipt.Fletes.Any()?receipt.TotalComprobante:receipt.TotalComprobante-Math.Min(0,receipt.AjusteAlPeso);
        total.Value=journalTotal;
        var entryNumber=cmd.Parameters.Add("@Entry",SqlDbType.Decimal);
        entryNumber.Precision=18;
        entryNumber.Scale=0;
        entryNumber.Value=entry.Consecutivo;
        await using(var reader=await cmd.ExecuteReaderAsync(ct))
        {
            if(!await reader.ReadAsync(ct)||reader.GetInt64(0)!=1||!await reader.NextResultAsync(ct)||!await reader.ReadAsync(ct)
                ||reader.GetDecimal(0)!=journalTotal||reader.GetDecimal(1)!=journalTotal
                ||reader.GetDecimal(2)!=receipt.TotalComprobante)
                throw new InvalidOperationException("El comprobante generado no coincide con el proveedor, la factura, el importe y el destino contable esperados.");
            await reader.NextResultAsync(ct);
            var expectedConcepts=concepts.GroupBy(concept=>concept.Codigo,StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group=>group.Key,group=>(Count:group.LongCount(),Total:group.Sum(concept=>concept.Total)),StringComparer.OrdinalIgnoreCase);
            while(await reader.ReadAsync(ct))
                if(expectedConcepts.Remove(Text(reader,0)??"",out var expected)&&
                    (reader.GetInt64(1)!=expected.Count||reader.GetDecimal(2)!=expected.Total||reader.GetDecimal(3)!=0))
                    throw new InvalidOperationException("El importe de los conceptos de la entrada difiere del importe esperado.");
            if(expectedConcepts.Count>0)throw new InvalidOperationException("Inventario no confirmó los conceptos de esta entrada.");
            if(receipt.Productos.All(line=>line.IvaDeclarado.HasValue))
            {
                await reader.NextResultAsync(ct);
                var expected=receipt.Productos.GroupBy(line=>line.IvaPct).ToDictionary(group=>group.Key,group=>group.Sum(line=>line.IvaDeclarado!.Value));
                while(await reader.ReadAsync(ct))
                    if(!expected.Remove(reader.GetDecimal(0),out var vat)||reader.GetDecimal(1)!=vat)
                        throw new InvalidOperationException("El IVA de los productos registrado por inventario difiere del IVA de las líneas del XML.");
                if(expected.Count>0)throw new InvalidOperationException("Inventario no confirmó el IVA de todos los productos de la entrada.");
            }
        }
        await VerifyItemsAsync(connection,tx,receipt,entry.Consecutivo,ct,lot);
    }

    private static async Task VerifyItemsAsync(SqlConnection connection,SqlTransaction tx,ZeusInventoryReceiptSnapshot receipt,
        decimal number,CancellationToken ct,string? lot)
    {
        await using var cmd=Command(connection,tx,"""
            SELECT RTRIM(m.CodigoArticulo),RTRIM(m.CodigoBodega),SUM(CONVERT(decimal(28,6),m.Cantidad)),RTRIM(m.CodigoLote)
            FROM dbo.MovimientoItems m WITH(HOLDLOCK) WHERE m.TipoDocumento=2 AND m.CodigoDocumento=@Receipt
            GROUP BY m.CodigoArticulo,m.CodigoBodega,m.CodigoLote;
            SELECT RTRIM(m.CodigoArticulo),RTRIM(m.CodigoBodega),s.NumerodeSerie
            FROM dbo.MovimientoItems m WITH(HOLDLOCK)
            JOIN dbo.DocumentoItemsSeries s WITH(HOLDLOCK) ON s.DocumentoItems=m.CodigoDocuItem
            WHERE m.TipoDocumento=2 AND m.CodigoDocumento=@Receipt;
            """);
        var id=cmd.Parameters.Add("@Receipt",SqlDbType.Decimal);
        id.Precision=18;
        id.Scale=0;
        id.Value=number;
        var quantities=receipt.Productos.GroupBy(line=>(line.Codigo.ToUpperInvariant(),line.Bodega.ToUpperInvariant()))
            .ToDictionary(group=>group.Key,group=>group.Sum(line=>line.Cantidad));
        var series=receipt.Productos.SelectMany(line=>(line.Series??[]).Select(pair=>(line.Codigo.ToUpperInvariant(),
            line.Bodega.ToUpperInvariant(),pair.ToUpperInvariant()))).ToHashSet();
        await using var reader=await cmd.ExecuteReaderAsync(ct);
        while(await reader.ReadAsync(ct))
        {
            var key=(Text(reader,0)?.ToUpperInvariant()??"",Text(reader,1)?.ToUpperInvariant()??"");
            var registeredLot=Text(reader,3)??"";
            if(!quantities.Remove(key,out var expected)||reader.GetDecimal(2)!=expected
                ||(lot is null?registeredLot is not ("0" or ""):!Same(lot,registeredLot)))
                throw new InvalidOperationException("La entrada generada contiene un artículo, cantidad, bodega o lote distintos de la recepción.");
        }
        if(quantities.Count>0)throw new InvalidOperationException("La entrada generada no contiene todos los artículos de la recepción.");
        await reader.NextResultAsync(ct);
        while(await reader.ReadAsync(ct))
        {
            if(!series.Remove((Text(reader,0)?.ToUpperInvariant()??"",Text(reader,1)?.ToUpperInvariant()??"",Text(reader,2)?.ToUpperInvariant()??"")))
                throw new InvalidOperationException("La entrada generada contiene un chasis o motor distinto de la recepción.");
        }
        if(series.Count>0)throw new InvalidOperationException("La entrada generada no contiene todos los chasis y motores de la recepción.");
    }

    internal static string EntryXml(ZeusInventoryReceiptSnapshot receipt,string marker,string currency,string series,
        IReadOnlyDictionary<string,Article> articles,string generalLot="0",IReadOnlyList<Concept>? concepts=null)
    {
        var root=new XElement("EntradaMercancia",new XElement("Op","I"),new XElement("Cabecera",
            new XElement("Consecutivo",0),new XElement("NumeroDocumento",0),new XElement("Anotaciones",receipt.Referencia),
            new XElement("Proveedor",receipt.Proveedor),new XElement("FacturaProveedor",receipt.Factura),
            new XElement("Fecha",Date(receipt.FechaContable)),new XElement("FechaFactura",Date(receipt.FechaFactura)),
            new XElement("Vencimiento",Date(receipt.Vencimiento)),new XElement("DiasCredito",Math.Max(0,receipt.Vencimiento.DayNumber-receipt.FechaFactura.DayNumber)),
            new XElement("Fuente",receipt.Fuente),new XElement("Serie",series),new XElement("Usuario",receipt.Usuario),
            new XElement("TipoFactura",receipt.TipoFactura),new XElement("Moneda",currency),new XElement("TasaCambio",1),
            new XElement("BU",receipt.UnidadNegocio),new XElement("DatoExterno2",marker)),
            receipt.Productos.Select(line=>new XElement("Productos",new XElement("CodigoArticulo",line.Codigo),
                new XElement("Presentacion",articles[line.Codigo].Presentacion),new XElement("CodigoBodega",line.Bodega),
                new XElement("CodigoLote",line.Lote??generalLot),new XElement("CodigoUbicacion",line.Ubicacion??""),
                new XElement("CodigoClasificacion",0),new XElement("CodigoReferencia",""),new XElement("Serial",string.Join(',',line.Series??[])),
                new XElement("Detalle",line.Nombre),new XElement("Cantidad",line.Cantidad),new XElement("PorcentajeDcto",line.DescuentoPct),
                new XElement("PorcentajeIva",line.IvaPct),new XElement("PrecioUnidad",line.PrecioUnitario),new XElement("Linea",line.Numero))),
            (concepts??[]).Select(concept=>new XElement("Servicios",new XElement("CodigoServicios",concept.Codigo),
                new XElement("Detalle",concept.Detalle),new XElement("Cantidad",concept.Cantidad),
                new XElement("PrecioUnidad",concept.Precio),new XElement("PorcentajeDcto",concept.Descuento),
                new XElement("PorcentajeIva",0),new XElement("BaseRetencion",0),new XElement("PorcentajeImpuesto",0),
                new XElement("Moneda",currency),new XElement("Proveedor",receipt.Proveedor))));
        return root.ToString(SaveOptions.DisableFormatting);
    }

    internal static string ArticleXml(ZeusInventoryReceiptLine line,Article template)=>new XElement("Articulo",
        new XElement("Op","I"),new XElement("Codigo",line.Codigo),new XElement("Nombre",line.Nombre),new XElement("Descripcion",line.Nombre),
        new XElement("Grupo",template.Grupo),new XElement("Tipo",template.Tipo),new XElement("Valorizacion",template.Valorizacion),
        new XElement("Presentacion",template.Presentacion),new XElement("DesHabilitado",0),new XElement("ExigeSerie",line.RequiereSerial?1:0),
        new XElement("Lote",0),new XElement("PorcentajeIva",line.IvaPct)).ToString(SaveOptions.DisableFormatting);

    internal static string Marker(Guid key)=>"NEXO-ENT-"+key.ToString("N");

    internal static void Validate(Guid key,ZeusInventoryReceiptSnapshot receipt)
    {
        static bool Safe(string? value,int max)=>!string.IsNullOrWhiteSpace(value)&&value.Length<=max&&!value.Any(char.IsControl);
        static bool DecimalScale(decimal value)=>Math.Abs(value)<1_000_000_000_000m&&decimal.Round(value,6)==value;
        if(key==Guid.Empty||!Safe(receipt.Proveedor,50)||!Safe(receipt.Factura,15)||!Safe(receipt.Referencia,50)||!Safe(receipt.Fuente,2)
            ||!Safe(receipt.Serie,30)||!Safe(receipt.TipoFactura,10)||!Safe(receipt.UnidadNegocio,25)||!Safe(receipt.Usuario,50)
            ||!Same(receipt.Moneda,"COP")||receipt.FechaContable==default||receipt.FechaFactura==default
            ||receipt.Vencimiento<receipt.FechaFactura||receipt.TotalComprobante is <=0 or >=10_000_000_000_000_000m
            ||decimal.Round(receipt.TotalComprobante,4)!=receipt.TotalComprobante)
            throw new ArgumentException("Completa el proveedor, la factura y la configuración contable de una entrada en COP.");
        if(!receipt.Productos.Any()||receipt.Lineas.Select(line=>line.Numero).Distinct().Count()!=receipt.Lineas.Count
            ||receipt.Lineas.Any(line=>line.Numero<=0||!Safe(line.Codigo,50)||!Safe(line.Nombre,200)
                ||line.Cantidad<=0||line.PrecioUnitario<0||line.IvaPct is <0 or >100||line.DescuentoPct is <0 or >100
                ||!DecimalScale(line.Cantidad)||!DecimalScale(line.PrecioUnitario)||!DecimalScale(line.DescuentoPct)||!DecimalScale(line.IvaPct)
                ||line.Ubicacion is not null&&!Safe(line.Ubicacion,30)||line.PresentacionNueva is not null&&!Safe(line.PresentacionNueva,150)))
            throw new ArgumentException("La entrada contiene cantidades, valores, bodegas o códigos incompatibles con el contrato de inventario.");
        if(receipt.Productos.Any(line=>!Safe(line.Bodega,30))
            ||receipt.Fletes.Select(line=>line.ConceptoFlete).Distinct(StringComparer.OrdinalIgnoreCase).Count()>1
            ||receipt.Fletes.Any(line=>!Safe(line.ConceptoFlete,30)||line.RequiereSerial||!line.IvaDeclarado.HasValue
                ||decimal.Round(line.PrecioUnitario,2)!=line.PrecioUnitario||decimal.Round(ZeusInventoryVat.Net(line),2)!=ZeusInventoryVat.Net(line))
            ||(receipt.Fletes.Any()&&(receipt.IvaFletes<0||decimal.Round(receipt.IvaFletes,2)!=receipt.IvaFletes)))
            throw new ArgumentException("El flete y su IVA deben poder enviarse con el concepto y la precisión de inventario.");
        if(receipt.Lineas.Any(line=>line.RequiereLote||!string.IsNullOrWhiteSpace(line.Lote)))
            throw new ArgumentException("La entrada requiere una equivalencia de lotes antes de enviarla a inventario.");
        var pairs=receipt.Lineas.SelectMany(line=>line.Series??[]).ToArray();
        if(receipt.Lineas.Any(line=>line.RequiereSerial?(line.Series?.Count??0)!=line.Cantidad:(line.Series?.Count??0)>0)
            ||pairs.Any(pair=>!ValidSeriesPair(pair))||pairs.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=pairs.Length)
            throw new ArgumentException("Registra un par de chasis/VIN y motor válido por cada unidad serializada, sin duplicados.");
        decimal gross=0,roundingLimit=0;
        foreach(var line in receipt.Lineas)
        {
            var net=ZeusInventoryVat.Net(line);
            var vat=line.IvaDeclarado??ZeusInventoryVat.Round(net*line.IvaPct/100);
            if(!ZeusInventoryVat.Matches(net,line.IvaPct,vat))
                throw new ArgumentException("El IVA declarado de un producto difiere del redondeo de su tarifa.");
            roundingLimit+=ZeusInventoryVat.RoundingLimit(net,line.IvaPct,vat);
            gross+=net+vat;
        }
        if(receipt.AjusteAlPeso!=0&&receipt.Fletes.Any()&&
            (!receipt.Fletes.Any(line=>line.IvaDeclarado>0)||receipt.Lineas.Where(line=>line.IvaPct>0).Select(line=>line.IvaPct).Distinct().Count()!=1))
            throw new ArgumentException("El ajuste al IVA del flete requiere una sola tarifa gravada en la factura.");
        if(gross+receipt.AjusteAlPeso!=receipt.TotalComprobante||Math.Abs(receipt.AjusteAlPeso)>roundingLimit
            ||ZeusInventoryVat.Round(receipt.AjusteAlPeso,2)!=receipt.AjusteAlPeso)
            throw new ArgumentException("Los productos del XML nativo deben cuadrar con el total de la factura guardada.");
    }

    private static SqlCommand Command(SqlConnection connection,SqlTransaction tx,string sql)
        => new(sql,connection,tx){CommandTimeout=90};

    private static SqlCommand Procedure(SqlConnection connection,SqlTransaction tx,string name,string xml)
    {
        var cmd=Command(connection,tx,name);
        cmd.CommandType=CommandType.StoredProcedure;
        cmd.Parameters.Add("@XML",SqlDbType.VarChar,-1).Value=xml;
        return cmd;
    }

    private static void AddDocumentKey(SqlCommand command,ZeusInventoryReceiptSnapshot receipt,string? marker=null)
    {
        command.Parameters.Add("@Supplier",SqlDbType.VarChar,50).Value=receipt.Proveedor;
        command.Parameters.Add("@Invoice",SqlDbType.VarChar,50).Value=receipt.Factura;
        if(marker is not null) command.Parameters.Add("@Marker",SqlDbType.VarChar,50).Value=marker;
    }

    private static string? Text(SqlDataReader reader,int index)=>reader.IsDBNull(index)?null:Convert.ToString(reader.GetValue(index),CultureInfo.InvariantCulture)?.Trim();
    private static bool Same(string? left,string? right)=>string.Equals(left,right,StringComparison.OrdinalIgnoreCase);
    private static bool ValidSeriesPair(string? pair)=>pair is {Length: >18 and <=100}&&pair[17]==' '
        &&pair[..17].All(char.IsAsciiLetterOrDigit)&&pair[18..].All(ch=>char.IsAsciiLetterOrDigit(ch)||ch=='-');
    private static string Date(DateOnly date)=>date.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture)+"T00:00:00";
    private static string LedgerPrefix(string database)=>"["+database.Replace("]","]]",StringComparison.Ordinal)+"].dbo.";
}
