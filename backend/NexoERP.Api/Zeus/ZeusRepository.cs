using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Globalization;
using NexoERP.Api.MasterData;
using NexoERP.Api.Purchasing;
using NexoERP.Api.Sales;
using Microsoft.Data.SqlClient;
using NexoERP.Api.Data;

namespace NexoERP.Api.Zeus;

public sealed partial class ZeusRepository(TenantConnectionFactory connections)
{
    private sealed class CanonicalDecimal : JsonConverter<decimal>
    {
        public override decimal Read(ref Utf8JsonReader reader,Type type,JsonSerializerOptions options)=>reader.GetDecimal();
        public override void Write(Utf8JsonWriter writer,decimal value,JsonSerializerOptions options)
            =>writer.WriteRawValue(value.ToString("G29",CultureInfo.InvariantCulture));
    }
    private static readonly JsonSerializerOptions SnapshotOptions=new() { Converters={new CanonicalDecimal()} };
    private static string SerializeSnapshot(ZeusSnapshot snapshot)=>JsonSerializer.Serialize(snapshot,SnapshotOptions);
    internal static SqlCommand Command(SqlConnection c, string sql, long company, SqlTransaction? tx=null)
    {
        var q=c.CreateCommand(); q.Transaction=tx; q.CommandText=sql;
        q.Parameters.Add("@E",SqlDbType.BigInt).Value=company;
        return q;
    }
    internal static void Add(SqlCommand q,string name,object value)=>q.Parameters.AddWithValue(name,value);
    public async Task<ZeusSettingsRequest?> SettingsAsync(long company,CancellationToken ct)
    {
        await using var c=await connections.OpenAsync(company,false,ct);
        await using var q=Command(c,"SELECT z.Version,z.Configuracion,e.OrdenCobroCartera,e.MoraMensualPct FROM core.ZeusConfiguracion z JOIN core.Empresa e ON e.EmpresaId=z.EmpresaId WHERE z.EmpresaId=@E",company);
        await using var r=await q.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct)?new(r.GetInt32(0),JsonSerializer.Deserialize<ZeusSettings>(r.GetString(1))!,r.GetString(2),r.GetDecimal(3)):null;
    }
    public async Task SaveSettingsAsync(long company,long user,ZeusSettingsRequest input,CancellationToken ct)
    {
        if(input.Configuracion is null) throw new ArgumentException("Falta la configuración.");
        var template=input.Configuracion.PlantillaArticuloInventario;
        var presentation=input.Configuracion.PresentacionPlantillaArticuloInventario;
        var replaceArticleTemplate=template is not null||presentation is not null;
        template=template?.Trim();
        presentation=presentation?.Trim();
        if(template is {Length:>50}||template?.Any(char.IsControl)==true)
            throw new ArgumentException("Ingresa un código de artículo modelo válido de inventario.");
        if(presentation is {Length:>150}||presentation?.Any(char.IsControl)==true)
            throw new ArgumentException("Ingresa una presentación válida para el artículo modelo de inventario.");
        if(!string.IsNullOrEmpty(presentation)&&string.IsNullOrEmpty(template))
            throw new ArgumentException("Ingresa el código del artículo modelo para configurar su presentación.");
        var settings=input.Configuracion with{SucursalOperacion=null};
        ZeusRouting.Validate(settings.FuentesAutomaticas);
        if(input.OrdenCobroCartera is not null&&input.OrdenCobroCartera is not(CustomerPaymentPolicy.PerInvoice or CustomerPaymentPolicy.OldestAcrossInvoices))
            throw new ArgumentException("Selecciona un orden de cobro válido para la empresa.");
        if(input.MoraMensualPct is <0 or >100||input.MoraMensualPct.HasValue&&decimal.Round(input.MoraMensualPct.Value,4)!=input.MoraMensualPct.Value)
            throw new ArgumentException("La tasa mensual de mora debe estar entre 0 y 100 %, con máximo cuatro decimales.");
        await using var c=await connections.OpenAsync(company,false,ct);
        await using var tx=(SqlTransaction)await c.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        await using(var configLock=Command(c,"SELECT Configuracion FROM core.ZeusConfiguracion WITH(UPDLOCK,HOLDLOCK) WHERE EmpresaId=@E",company,tx))
        {
            var current=await configLock.ExecuteScalarAsync(ct) as string;
            var saved=current is null?null:JsonSerializer.Deserialize<ZeusSettings>(current);
            if(settings.FuentesAutomaticas is not null || saved?.FuentesAutomaticas is not null)
            {
                var points=await BranchCatalogRepository.ReadAsync(c,tx,company,ct);
                settings=settings with{FuentesAutomaticas=BranchCatalogRepository.MergeRoutes(points,
                    settings.FuentesAutomaticas??[],saved?.FuentesAutomaticas??[])};
            }
            ZeusJournal.Validate(settings);
            if(!replaceArticleTemplate&&saved is not null)
            {
                template=saved?.PlantillaArticuloInventario;
                presentation=saved?.PresentacionPlantillaArticuloInventario;
            }
        }
        input=input with{Configuracion=settings with
        {
            PlantillaArticuloInventario=string.IsNullOrEmpty(template)?null:template,
            PresentacionPlantillaArticuloInventario=string.IsNullOrEmpty(presentation)?null:presentation
        }};
        foreach(var assigned in (input.Configuracion.FuentesAutomaticas??[]).SelectMany(r=>r.Usuarios).Distinct())
        {
            await using var member=Command(c,"SELECT COUNT(*) FROM seg.Usuario u WHERE u.UsuarioId=@A AND u.Activo=1 AND (u.EsSuperAdministrador=1 OR EXISTS(SELECT 1 FROM seg.UsuarioEmpresaRol ur WHERE ur.EmpresaId=@E AND ur.UsuarioId=u.UsuarioId AND ur.Activo=1))",company,tx);
            Add(member,"@A",assigned);
            if(Convert.ToInt32(await member.ExecuteScalarAsync(ct))==0)throw new ArgumentException("Una fuente está asignada a un usuario inactivo o ajeno a la empresa.");
        }
        await using var q=Command(c,"""
            IF EXISTS(SELECT 1 FROM core.ZeusEnvio WITH(UPDLOCK,HOLDLOCK) WHERE EmpresaId=@E AND Estado IN('PENDIENTE','ENVIANDO','INCIERTO'))
                THROW 51701,'Hay envios pendientes o inciertos; resuelvelos antes de cambiar la configuracion.',1;
            DECLARE @VersionActual int;
            SELECT @VersionActual=Version FROM core.ZeusConfiguracion WITH(UPDLOCK,HOLDLOCK) WHERE EmpresaId=@E;
            IF ISNULL(@VersionActual,0)<>@V THROW 51702,'La configuracion cambio; vuelve a consultarla.',1;
            IF @VersionActual IS NULL
                INSERT core.ZeusConfiguracion(EmpresaId,Configuracion,ActualizadoPor) VALUES(@E,@J,@U);
            ELSE UPDATE core.ZeusConfiguracion SET Configuracion=@J,Version=Version+1,ActualizadoPor=@U,ActualizadoEnUtc=SYSUTCDATETIME() WHERE EmpresaId=@E;
            INSERT audit.Evento(EmpresaId,UsuarioId,Operacion,Entidad,EntidadId,ValoresPosteriores,AplicacionOrigen)
            VALUES(@E,@U,'ZEUS_CONFIGURAR','core.ZeusConfiguracion',CONVERT(nvarchar(100),@E),@J,'ZEUS');
            """,company,tx);
        Add(q,"@V",input.Version); Add(q,"@U",user); Add(q,"@J",JsonSerializer.Serialize(input.Configuracion));
        await q.ExecuteNonQueryAsync(ct);
        if(input.OrdenCobroCartera is not null||input.MoraMensualPct.HasValue)
        {
            await using var policy=Command(c,"""
                UPDATE core.Empresa SET OrdenCobroCartera=COALESCE(@Orden,OrdenCobroCartera),
                    MoraMensualPct=COALESCE(@Mora,MoraMensualPct) WHERE EmpresaId=@E;
                IF @@ROWCOUNT<>1 THROW 51703,'La empresa no existe para configurar el recaudo.',1;
                INSERT audit.Evento(EmpresaId,UsuarioId,Operacion,Entidad,EntidadId,ValoresPosteriores,AplicacionOrigen)
                VALUES(@E,@U,'POLITICA_RECAUDO','core.Empresa',CONVERT(nvarchar(100),@E),@Json,'ERP');
                """,company,tx);
            policy.Parameters.Add("@Orden",SqlDbType.VarChar,24).Value=(object?)input.OrdenCobroCartera??DBNull.Value;
            policy.Parameters.Add(new SqlParameter("@Mora",SqlDbType.Decimal){Precision=7,Scale=4,Value=(object?)input.MoraMensualPct??DBNull.Value});
            Add(policy,"@U",user);Add(policy,"@Json",JsonSerializer.Serialize(new{input.OrdenCobroCartera,input.MoraMensualPct}));
            await policy.ExecuteNonQueryAsync(ct);
        }
        await tx.CommitAsync(ct);
    }
    private static async Task<ZeusSnapshot> BuildAsync(SqlConnection c,SqlTransaction tx,long company,long receipt,ZeusPreviewRequest input,CancellationToken ct,long user=0)
    {
        await using var q=Command(c,"SELECT Configuracion FROM core.ZeusConfiguracion WITH(HOLDLOCK) WHERE EmpresaId=@E",company,tx);
        var json=await q.ExecuteScalarAsync(ct) as string ?? throw new ArgumentException("Configura primero la integración de esta empresa.");
        var settings=JsonSerializer.Deserialize<ZeusSettings>(json)!;
        await using(var frozen=Command(c,"SELECT Snapshot FROM core.ZeusEnvio WITH(HOLDLOCK) WHERE EmpresaId=@E AND RecepcionMercanciaId=@Receipt",company,tx))
        {
            Add(frozen,"@Receipt",receipt);
            var saved=await frozen.ExecuteScalarAsync(ct) as string;
            if(saved is not null)
            {
                var previous=JsonSerializer.Deserialize<ZeusSnapshot>(saved)!.Configuracion;
                if(previous.ServidorEsperado!=settings.ServidorEsperado||previous.BaseEsperada!=settings.BaseEsperada)
                    throw new ArgumentException("El destino contable del documento cambió. Requiere conciliación antes de reenviar.");
                settings=settings with{Fuente=previous.Fuente,Serie=previous.Serie,SucursalOperacion=previous.SucursalOperacion,UnidadNegocio=previous.UnidadNegocio,TipoFactura=previous.TipoFactura,FuenteEntradaGeneral=null};
            }
            else if(settings.FuenteEntradaGeneral is not null)
            {
                settings=ZeusRouting.Resolve(settings,null,ZeusRouting.PurchaseEntryMovement);
            }
            else if((settings.FuentesAutomaticas??[]).Any(r=>r.Movimiento==ZeusRouting.PurchaseEntryMovement))
            {
                var branch=await ReceiptBranch.ResolveAsync(c,tx,company,receipt,ct)
                    ?? throw new ArgumentException("Configura la fuente general de entradas para contabilizar una entrada con varias bodegas.");
                settings=ZeusRouting.Resolve(settings,branch.Id,ZeusRouting.PurchaseEntryMovement,branch.Name) with{SucursalOperacion=branch.Name};
            }
        }
        q.CommandText="""
            SELECT r.TerceroId,d.NumeroDocumento,r.FechaContable,d.FechaDocumento,COALESCE(d.FechaVencimiento,d.FechaDocumento),
                d.TotalPagar,d.ImpuestoTotal,d.Moneda,d.CargoTotal,d.DocumentoProveedorId,t.DivisionPoliticaZeus,t.NumeroIdentificacion,t.RazonSocial,d.XmlOriginal
            FROM inv.RecepcionMercancia r WITH(HOLDLOCK)
            JOIN comp.DocumentoProveedor d WITH(HOLDLOCK) ON d.EmpresaId=r.EmpresaId AND d.DocumentoProveedorId=r.DocumentoProveedorId
            JOIN ter.Tercero t WITH(HOLDLOCK) ON t.EmpresaId=r.EmpresaId AND t.TerceroId=r.TerceroId
            WHERE r.EmpresaId=@E AND r.RecepcionMercanciaId=@R AND r.Estado='CONTABILIZADA' AND d.Estado='CONTABILIZADO';
            """;
        Add(q,"@R",receipt);
        long supplier,document; string invoice,supplierName; string? division,originalXml; DateTime date,issued,due; decimal total,taxes;
        await using(var r=await q.ExecuteReaderAsync(ct))
        {
            if(!await r.ReadAsync(ct)) throw new ArgumentException("La entrada y la factura deben estar contabilizadas en esta empresa.");
            supplier=r.GetInt64(0);invoice=r.GetString(1);date=r.GetDateTime(2);issued=r.GetDateTime(3);due=r.GetDateTime(4);
            total=r.GetDecimal(5);taxes=r.GetDecimal(6);document=r.GetInt64(9);
            division=r.IsDBNull(10)?null:r.GetString(10);
            supplierName=r.GetString(12);
            originalXml=r.IsDBNull(13)?null:r.GetString(13);
            if(!settings.Proveedores.Any(p=>p.ProveedorId==supplier))
            {
                var identification=r.GetString(11);
                if(string.IsNullOrWhiteSpace(identification)||identification.Length>10||identification.Any(c=>!char.IsAsciiLetterOrDigit(c)))
                    throw new ArgumentException("La identificación del proveedor admite hasta 10 caracteres sin espacios, puntos ni guiones.");
                settings=settings with{Proveedores=[..settings.Proveedores,new(supplier,identification,identification)]};
            }
            if(r.GetString(7).Trim()!="COP" || r.GetDecimal(8)!=0)
                throw new ArgumentException("Esta versión exige COP y facturas sin cargos globales; se requiere distribución contable explícita para otros casos.");
        }
        q.CommandText="SELECT COUNT(*) FROM core.ZeusBodegaCuenta WITH(HOLDLOCK) WHERE EmpresaId=@E";
        var byWarehouse=Convert.ToInt32(await q.ExecuteScalarAsync(ct))>0;
        q.CommandText="""
            SELECT l.ArticuloId,l.TotalNeto,l.Retencion,l.Clasificacion,l.Cargo,
              (SELECT COUNT(*) FROM inv.RecepcionMercanciaLinea rl WHERE rl.EmpresaId=l.EmpresaId AND rl.RecepcionMercanciaId=@R AND rl.DocumentoProveedorLineaId=l.DocumentoProveedorLineaId),
              l.SubtotalBruto,l.Descuento,l.NumeroLinea,l.Descripcion,l.Impuesto
            FROM comp.DocumentoProveedorLinea l WITH(HOLDLOCK) WHERE l.EmpresaId=@E AND l.DocumentoProveedorId=@D ORDER BY l.NumeroLinea;
            """;
        Add(q,"@D",document);
        var lines=new List<ZeusSourceLine>();
        var goodsLineNumbers=new List<int>();
        var taxLines=new Dictionary<int,(decimal Net,decimal Vat,long? Warehouse)>();
        decimal withholding=0,freight=0;
        await using(var r=await q.ExecuteReaderAsync(ct))
        {
            while(await r.ReadAsync(ct))
            {
                var classification=r.GetString(3);
                var net=r.GetDecimal(1);
                var number=r.GetInt32(8);
                var isFreight=classification=="COSTO_ADQUISICION"&&r.IsDBNull(0)&&r.GetInt32(5)==0
                    &&IsAccountingFreight(r.GetString(9));
                if(!isFreight&&(r.IsDBNull(0)||classification!="INVENTARIO"||r.GetInt32(5)!=1))
                    throw new ArgumentException("El comprobante admite mercancía y flete identificado. Otros cargos requieren su distribución contable.");
                // TotalNeto ya contiene el cargo de línea: nunca sumarlo otra vez.
                if(r.GetDecimal(4)<0 || (net!=r.GetDecimal(6)-r.GetDecimal(7)+r.GetDecimal(4)
                    &&!ZeusLineRounding.Matches(originalXml,number,net,r.GetDecimal(6),r.GetDecimal(7),r.GetDecimal(4))))
                    throw new ArgumentException($"El neto de la línea {number} no coincide con subtotal menos descuento más cargo ni con un redondeo verificable del XML. No se cambian los importes guardados.");
                if(isFreight)
                {
                    if(net<=0||net!=ZeusTaxRounding.Money(net))
                        throw new ArgumentException("El flete debe tener un valor positivo con máximo dos decimales.");
                    freight+=net;
                }
                else
                {
                    lines.Add(new(r.GetInt64(0),net));
                    goodsLineNumbers.Add(number);
                }
                if(!taxLines.TryAdd(number,(net,r.GetDecimal(10),null)))
                    throw new ArgumentException("El documento repite un número de línea.");
                withholding+=r.GetDecimal(2);
            }
        }
        if(lines.Count==0 || taxLines.Count>1000) throw new ArgumentException("La entrada debe tener entre 1 y 1000 líneas y al menos una de mercancía.");
        if(byWarehouse)
        {
            q.CommandText="""
                SELECT COALESCE(rl.BodegaId,r.BodegaId),z.Configuracion,z.Servidor,z.BaseDatos
                FROM comp.DocumentoProveedorLinea l WITH(HOLDLOCK)
                JOIN inv.RecepcionMercanciaLinea rl WITH(HOLDLOCK) ON rl.EmpresaId=l.EmpresaId AND rl.DocumentoProveedorLineaId=l.DocumentoProveedorLineaId AND rl.RecepcionMercanciaId=@R
                JOIN inv.RecepcionMercancia r WITH(HOLDLOCK) ON r.EmpresaId=rl.EmpresaId AND r.RecepcionMercanciaId=rl.RecepcionMercanciaId
                LEFT JOIN core.ZeusBodegaCuenta z WITH(HOLDLOCK) ON z.EmpresaId=rl.EmpresaId AND z.BodegaId=COALESCE(rl.BodegaId,r.BodegaId)
                WHERE l.EmpresaId=@E AND l.DocumentoProveedorId=@D ORDER BY l.NumeroLinea;
                """;
            await using var r=await q.ExecuteReaderAsync(ct);int index=0;
            while(await r.ReadAsync(ct))
            {
                if(r.IsDBNull(1))throw new ArgumentException($"Configura las cuentas de la bodega {r.GetInt64(0)} antes de preparar el comprobante.");
                if(!string.Equals(r.GetString(2),settings.ServidorEsperado,StringComparison.OrdinalIgnoreCase)||!string.Equals(r.GetString(3),settings.BaseEsperada,StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("El destino contable cambió. Revisa y guarda nuevamente las cuentas de las bodegas.");
                var accounts=JsonSerializer.Deserialize<ZeusWarehouseAccounts>(r.GetString(1))!;
                var warehouse=r.GetInt64(0);
                lines[index]=lines[index] with{BodegaId=warehouse,CuentaInventario=accounts.Inventario,CuentaIvaCompras=accounts.IvaCompras};
                var number=goodsLineNumbers[index++];
                var line=taxLines[number];
                taxLines[number]=(line.Net,line.Vat,warehouse);
            }
            if(index!=lines.Count)throw new ArgumentException("La distribución de bodegas no coincide con la entrada.");
        }
        if(freight>0&&!string.IsNullOrWhiteSpace(originalXml))
            input=ZeusXmlTaxes.ParseFreightReceipt(originalXml,taxLines,taxes,withholding);
        return ZeusJournal.Build(settings,new(receipt,supplier,invoice,date,issued,due,total,taxes,withholding,lines.ToArray(),division,supplierName,freight),input);
    }
    private static bool IsAccountingFreight(string description)
    {
        var text=description.Trim();
        return text.StartsWith("Flete",StringComparison.OrdinalIgnoreCase)
            ||text.Equals("Manejo de Transporte",StringComparison.OrdinalIgnoreCase)
            ||text.StartsWith("Transporte de mercanc",StringComparison.OrdinalIgnoreCase)
            ||text.StartsWith("Acarreo",StringComparison.OrdinalIgnoreCase);
    }
    public static string Fingerprint(ZeusSnapshot snapshot)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(SerializeSnapshot(snapshot))));
    public async Task<object> PreviewAsync(long company,long receipt,ZeusPreviewRequest input,CancellationToken ct,long user=0)
    {
        await using var c=await connections.OpenAsync(company,false,ct);
        await using var tx=(SqlTransaction)await c.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        await EnsureLegacyReceiptAsync(c,tx,company,receipt,ct);
        var result=await BuildAsync(c,tx,company,receipt,input,ct,user);
        await tx.CommitAsync(ct);
        return new { huella=Fingerprint(result),comprobante=result,debito=result.Movimientos.Where(l=>l.Valor>0).Sum(l=>l.Valor),credito=-result.Movimientos.Where(l=>l.Valor<0).Sum(l=>l.Valor),validadoEnZeus=false };
    }
    public async Task<long> ApproveAsync(long company,long receipt,long user,ZeusApproveRequest input,CancellationToken ct)
    {
        await using var c=await connections.OpenAsync(company,false,ct);
        await using var tx=(SqlTransaction)await c.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        await EnsureLegacyReceiptAsync(c,tx,company,receipt,ct);
        var snapshot=await BuildAsync(c,tx,company,receipt,new(input.Impuestos,input.Retenciones),ct,user);
        if(!snapshot.Configuracion.Habilitado) throw new ArgumentException("El envío al sistema contable está desactivado para esta empresa.");
        if(input.Huella!=Fingerprint(snapshot)) throw new ArgumentException("La vista previa cambió; revísala y aprueba su nueva huella.");
        await using var q=Command(c,"""
            DECLARE @Id bigint,@Estado varchar(25),@Anterior nvarchar(max);
            SELECT @Id=ZeusEnvioId,@Estado=Estado,@Anterior=Snapshot FROM core.ZeusEnvio WITH(UPDLOCK,HOLDLOCK) WHERE EmpresaId=@E AND RecepcionMercanciaId=@R;
            IF @Estado IN('PENDIENTE','ENVIANDO','CONTABILIZADO')
            BEGIN
                IF @Anterior<>@J THROW 51703,'La entrada ya tiene un envio con otro comprobante.',1;
                SELECT @Id; RETURN;
            END;
            IF @Estado='INCIERTO' THROW 51704,'El resultado del envío está pendiente de confirmar. Concilia el comprobante antes de reenviar.',1;
            IF @Id IS NULL
            BEGIN
                INSERT core.ZeusEnvio(EmpresaId,RecepcionMercanciaId) VALUES(@E,@R);
                SET @Id=SCOPE_IDENTITY();
            END;
            UPDATE core.ZeusEnvio SET Estado='PENDIENTE',Snapshot=@J,AprobadoPor=@U,Error=NULL,ActualizadoEnUtc=SYSUTCDATETIME() WHERE EmpresaId=@E AND ZeusEnvioId=@Id;
            INSERT audit.Evento(EmpresaId,UsuarioId,Operacion,Entidad,EntidadId,ValoresPosteriores,AplicacionOrigen)
            VALUES(@E,@U,'ZEUS_APROBAR','core.ZeusEnvio',CONVERT(nvarchar(100),@Id),@J,'ZEUS');
            SELECT @Id;
            """,company,tx);
        Add(q,"@R",receipt);Add(q,"@J",SerializeSnapshot(snapshot));Add(q,"@U",user);
        var id=Convert.ToInt64(await q.ExecuteScalarAsync(ct));await tx.CommitAsync(ct);return id;
    }
    public async Task<object> ListAsync(long company,string? state,int offset,CancellationToken ct,bool pendingOnly=false,bool receipts=true,bool payments=true,bool sales=false,bool cash=false,bool transfers=false)
    {
        await using var c=await connections.OpenAsync(company,false,ct);
        var transferJobs = transfers ? """
            UNION ALL
            SELECT 'TRASLADO',t.TrasladoId,NULL,NULL,j.Clave,j.Estado,j.Intentos,j.Fuente,j.Documento,j.Error,j.CreadoEnUtc,j.ActualizadoEnUtc,
                   t.Numero,CONCAT(o.Nombre,N' → ',d.Nombre),t.FechaContableRecepcion,COALESCE(costo.Total,0)
            FROM core.ZeusTrasladoEnvio j
            JOIN inv.Traslado t ON t.EmpresaId=j.EmpresaId AND t.TrasladoId=j.TrasladoId
            JOIN inv.Bodega o ON o.EmpresaId=t.EmpresaId AND o.BodegaId=t.BodegaOrigenId
            JOIN inv.Bodega d ON d.EmpresaId=t.EmpresaId AND d.BodegaId=t.BodegaDestinoId
            OUTER APPLY (
                SELECT SUM(m.ValorMovimiento) AS Total FROM inv.MovimientoInventario m
                WHERE m.EmpresaId=t.EmpresaId AND m.TipoDocumentoOrigen='TRASLADO' AND m.DocumentoOrigenId=t.TrasladoId
                  AND m.TipoMovimiento='TRASLADO_ENTRADA'
            ) costo
            WHERE j.EmpresaId=@E
            """ : "";
        await using var q=Command(c,$"""
            WITH Envio AS (
            SELECT 'ENTRADA_MERCANCIA' TipoDocumento,r.RecepcionMercanciaId OrigenId,e.ZeusEnvioId,r.RecepcionMercanciaId,e.Clave,COALESCE(e.Estado,'SIN_PREPARAR') Estado,COALESCE(e.Intentos,0) Intentos,e.Fuente,e.Documento,e.Error,e.CreadoEnUtc,e.ActualizadoEnUtc,
                   d.NumeroDocumento Factura,t.RazonSocial Proveedor,r.FechaContable,d.TotalPagar Total
            FROM inv.RecepcionMercancia r
            LEFT JOIN core.ZeusEnvio e ON r.EmpresaId=e.EmpresaId AND r.RecepcionMercanciaId=e.RecepcionMercanciaId
            LEFT JOIN comp.DocumentoProveedor d ON d.EmpresaId=r.EmpresaId AND d.DocumentoProveedorId=r.DocumentoProveedorId
            LEFT JOIN ter.Tercero t ON t.EmpresaId=r.EmpresaId AND t.TerceroId=r.TerceroId
            WHERE r.EmpresaId=@E AND @Receipts=1 AND r.Estado='CONTABILIZADA' AND d.Estado='CONTABILIZADO'
            UNION ALL
            SELECT 'REVERSO_ENTRADA',v.DocumentoProveedorId,NULL,v.RecepcionMercanciaId,v.OperacionGuid,v.ZeusEstado,v.ZeusIntentos,
                   v.ZeusFuente,v.ZeusDocumento,v.ZeusError,v.CreadoEnUtc,v.ZeusActualizadoEnUtc,
                   CONCAT('Reversión ',d.NumeroDocumento),t.RazonSocial,v.FechaContable,d.TotalPagar
            FROM inv.ReversionEntradaMercancia v
            JOIN comp.DocumentoProveedor d ON d.EmpresaId=v.EmpresaId AND d.DocumentoProveedorId=v.DocumentoProveedorId
            JOIN ter.Tercero t ON t.EmpresaId=d.EmpresaId AND t.TerceroId=d.TerceroId
            WHERE v.EmpresaId=@E AND @Receipts=1
            UNION ALL
            SELECT 'EGRESO',e.EgresoId,NULL,NULL,e.OperacionGuid,e.ZeusEstado,e.Intentos,e.ZeusFuente,e.ZeusDocumento,e.ZeusError,e.CreadoEnUtc,e.ActualizadoEnUtc,
                   CONCAT('CE-',e.EgresoId),t.RazonSocial,e.FechaContable,e.Total
            FROM cxp.Egreso e JOIN ter.Tercero t ON t.EmpresaId=e.EmpresaId AND t.TerceroId=e.TerceroId
            WHERE e.EmpresaId=@E AND @Payments=1
            UNION ALL
            SELECT 'FACTURA_VENTA',f.FacturaVentaId,NULL,NULL,f.OperacionGuid,f.ZeusEstado,f.ZeusIntentos,f.ZeusFuente,f.ZeusDocumento,f.ZeusError,f.CreadoEnUtc,f.ZeusActualizadoEnUtc,
                   f.Numero,t.RazonSocial,f.FechaContable,f.Total
            FROM ven.FacturaVenta f JOIN ter.Tercero t ON t.EmpresaId=f.EmpresaId AND t.TerceroId=f.ClienteId
            WHERE f.EmpresaId=@E AND @Sales=1
            UNION ALL
            SELECT 'RECIBO_CAJA',r.ReciboCajaId,NULL,NULL,r.OperacionGuid,r.ZeusEstado,r.ZeusIntentos,r.ZeusFuente,r.ZeusDocumento,r.ZeusError,r.CreadoEnUtc,r.ZeusActualizadoEnUtc,
                   CONCAT('RC-',r.ReciboCajaId),t.RazonSocial,r.FechaContable,r.Total
            FROM cxc.ReciboCaja r JOIN ter.Tercero t ON t.EmpresaId=r.EmpresaId AND t.TerceroId=r.ClienteId
            WHERE r.EmpresaId=@E AND @Cash=1
            UNION ALL
            SELECT 'REVERSO_RECIBO',r.ReciboCajaId,NULL,NULL,r.ReversionGuid,r.ReversionEstado,r.ReversionIntentos,r.ReversionFuente,r.ReversionDocumento,r.ReversionError,r.CreadoEnUtc,r.ReversionActualizadoEnUtc,
                   CONCAT('Reversión RC-',r.ReciboCajaId),t.RazonSocial,r.ReversionFecha,r.Total
            FROM cxc.ReciboCaja r JOIN ter.Tercero t ON t.EmpresaId=r.EmpresaId AND t.TerceroId=r.ClienteId
            WHERE r.EmpresaId=@E AND @Cash=1 AND r.ReversionEstado IS NOT NULL
            UNION ALL
            SELECT 'NOTA_CARTERA',n.RefinanciacionCarteraId,NULL,NULL,n.OperacionGuid,n.ZeusEstado,n.ZeusIntentos,n.ZeusFuente,n.ZeusDocumento,n.ZeusError,n.CreadoEnUtc,n.ZeusActualizadoEnUtc,
                   CONCAT(f.Numero,' · NC-',n.RefinanciacionCarteraId),t.RazonSocial,n.FechaContable,n.NuevoSaldo
            FROM ven.RefinanciacionCartera n
            JOIN ven.FacturaVenta f ON f.EmpresaId=n.EmpresaId AND f.FacturaVentaId=n.FacturaVentaId
            JOIN ter.Tercero t ON t.EmpresaId=f.EmpresaId AND t.TerceroId=f.ClienteId
            WHERE n.EmpresaId=@E AND @Sales=1
            {transferJobs})
            SELECT * FROM Envio WHERE (@S IS NULL OR Estado=@S) AND (@Pending=0 OR Estado NOT IN('CONTABILIZADO','CANCELADO','REVERTIDO','SIN_ENVIO'))
            ORDER BY FechaContable DESC,TipoDocumento,OrigenId DESC OFFSET @O ROWS FETCH NEXT 100 ROWS ONLY;
            """,company);
        Add(q,"@S",string.IsNullOrWhiteSpace(state)?DBNull.Value:state);Add(q,"@O",Math.Max(0,offset));
        Add(q,"@Pending",pendingOnly);Add(q,"@Receipts",receipts);Add(q,"@Payments",payments);Add(q,"@Sales",sales);Add(q,"@Cash",cash);
        var rows=new List<Dictionary<string,object?>>(); await using var r=await q.ExecuteReaderAsync(ct);
        while(await r.ReadAsync(ct)) { var row=new Dictionary<string,object?>(); for(int i=0;i<r.FieldCount;i++) row[r.GetName(i)]=r.IsDBNull(i)?null:r.GetValue(i);rows.Add(row); }
        return rows;
    }
    public async Task<object> ReceiptsAsync(long company,string? search,CancellationToken ct)
    {
        if(search?.Length>100) throw new ArgumentException("La búsqueda admite hasta 100 caracteres.");
        await using var c=await connections.OpenAsync(company,false,ct);
        await using var q=Command(c,"""
            SELECT TOP(100) r.RecepcionMercanciaId RecepcionId,d.NumeroDocumento Factura,t.RazonSocial Proveedor,
                r.FechaContable,d.FechaDocumento FechaFactura,d.TotalPagar Total,d.ImpuestoTotal Impuestos,d.Moneda,
                COALESCE((SELECT SUM(l.Retencion) FROM comp.DocumentoProveedorLinea l WHERE l.EmpresaId=d.EmpresaId AND l.DocumentoProveedorId=d.DocumentoProveedorId),0) Retenciones,
                COALESCE(e.Estado,'SIN_PREPARAR') EstadoZeus
            FROM inv.RecepcionMercancia r
            JOIN comp.DocumentoProveedor d ON d.EmpresaId=r.EmpresaId AND d.DocumentoProveedorId=r.DocumentoProveedorId
            JOIN ter.Tercero t ON t.EmpresaId=r.EmpresaId AND t.TerceroId=r.TerceroId
            LEFT JOIN core.ZeusEnvio e ON e.EmpresaId=r.EmpresaId AND e.RecepcionMercanciaId=r.RecepcionMercanciaId
            WHERE r.EmpresaId=@E AND r.Estado='CONTABILIZADA' AND d.Estado='CONTABILIZADO'
                AND COALESCE(e.Estado,'SIN_PREPARAR')<>'CONTABILIZADO'
                AND (@Q IS NULL OR d.NumeroDocumento LIKE '%'+@Q+'%' OR t.RazonSocial LIKE '%'+@Q+'%')
            ORDER BY r.RecepcionMercanciaId DESC;
            """,company);
        Add(q,"@Q",(object?)search??DBNull.Value);
        var rows=new List<Dictionary<string,object?>>();await using var r=await q.ExecuteReaderAsync(ct);
        while(await r.ReadAsync(ct)){var row=new Dictionary<string,object?>();for(int i=0;i<r.FieldCount;i++)row[r.GetName(i)]=r.IsDBNull(i)?null:r.GetValue(i);rows.Add(row);}return rows;
    }
    private static async Task EnsureLegacyReceiptAsync(SqlConnection connection,SqlTransaction transaction,long company,long receipt,CancellationToken ct)
    {
        await using var command=Command(connection,"""
            SELECT COUNT(*)
            FROM core.ZeusEnvio e WITH(UPDLOCK,HOLDLOCK)
            WHERE e.EmpresaId=@E AND e.RecepcionMercanciaId=@R AND e.InventarioNativo=1;
            """,company,transaction);
        Add(command,"@R",receipt);
        if(Convert.ToInt32(await command.ExecuteScalarAsync(ct))>0)
            throw new ArgumentException("Esta entrada tiene un envío de inventario anterior. Consulta su estado en Seguimiento.");
    }

    internal async Task<ZeusReceiptJob?> ClaimAsync(CancellationToken ct)
    {
        await using var c=await connections.OpenAsync(null,true,ct);
        await using var q=c.CreateCommand();q.CommandText="""
            SET TRANSACTION ISOLATION LEVEL READ COMMITTED;
            UPDATE core.ZeusEnvio SET Estado='INCIERTO',Error=N'El proceso fue interrumpido. Conciliar antes de reenviar.',ActualizadoEnUtc=SYSUTCDATETIME()
            WHERE Estado='ENVIANDO' AND ActualizadoEnUtc<DATEADD(minute,-15,SYSUTCDATETIME());
            ;WITH nextJob AS(SELECT TOP(1) * FROM core.ZeusEnvio WITH(UPDLOCK,READPAST,READCOMMITTEDLOCK)
                          WHERE Estado='PENDIENTE' AND InventarioNativo=0 ORDER BY ZeusEnvioId)
            UPDATE nextJob SET Estado='ENVIANDO',Intentos=Intentos+1,ActualizadoEnUtc=SYSUTCDATETIME()
            OUTPUT inserted.ZeusEnvioId,inserted.EmpresaId,inserted.Clave,inserted.Snapshot,inserted.SnapshotInventario;
            """;
        await using var r=await q.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct)?ReadReceiptJob(r):null;
    }

    private static ZeusReceiptJob ReadReceiptJob(SqlDataReader reader)=>new(reader.GetInt64(0),reader.GetInt64(1),reader.GetGuid(2),
        reader.IsDBNull(3)?null:JsonSerializer.Deserialize<ZeusSnapshot>(reader.GetString(3)),
        reader.IsDBNull(4)?null:JsonSerializer.Deserialize<ZeusInventoryReceiptSnapshot>(reader.GetString(4)));

    internal async Task FinishAsync(long company,long id,string state,string? source,string? document,string? error,CancellationToken ct,decimal? inventoryNumber=null)
    {
        await using var c=await connections.OpenAsync(company,false,ct);
        await using var q=Command(c,"""
            SET XACT_ABORT ON; BEGIN TRANSACTION;
            UPDATE core.ZeusEnvio SET Estado=@S,Fuente=@F,Documento=@D,Error=@Error,ConsecutivoInventario=@Inventario,ActualizadoEnUtc=SYSUTCDATETIME()
            WHERE EmpresaId=@E AND ZeusEnvioId=@Id AND Estado IN('ENVIANDO','INCIERTO');
            IF @@ROWCOUNT=1
                INSERT audit.Evento(EmpresaId,Operacion,Entidad,EntidadId,ValoresPosteriores,AplicacionOrigen)
                VALUES(@E,'ZEUS_RESULTADO','core.ZeusEnvio',CONVERT(nvarchar(100),@Id),
                    (SELECT @S estado,@F fuente,@D documento,@Inventario consecutivoInventario,@Error error FOR JSON PATH,WITHOUT_ARRAY_WRAPPER),'ZEUS');
            COMMIT;
            """,company);
        Add(q,"@Id",id);Add(q,"@S",state);Add(q,"@F",(object?)source??DBNull.Value);Add(q,"@D",(object?)document??DBNull.Value);Add(q,"@Error",(object?)error??DBNull.Value);
        var inventory=q.Parameters.Add("@Inventario",SqlDbType.Decimal);
        inventory.Precision=18;inventory.Scale=0;inventory.Value=(object?)inventoryNumber??DBNull.Value;
        await q.ExecuteNonQueryAsync(ct);
    }
    internal async Task<bool> EligibleAsync(long company,ZeusSnapshot expected,CancellationToken ct)
    {
        await using var c=await connections.OpenAsync(company,false,ct);
        await using var tx=(SqlTransaction)await c.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        var taxes=expected.Movimientos.Where(m=>m.Regla.Concepto is "IVA" or "OTRO_IMPUESTO")
            .Select(m=>new ZeusTax(m.Regla.Concepto,m.Tarifa,Math.Abs(m.Base),Math.Abs(m.Valor),m.BodegaId)).ToArray();
        var withholdings=expected.Movimientos.Where(m=>m.Regla.Concepto is "RETEFUENTE" or "RETEIVA" or "RETEICA")
            .Select(m=>new ZeusTax(m.Regla.Concepto,m.Tarifa,Math.Abs(m.Base),Math.Abs(m.Valor))).ToArray();
        try
        {
            var current=await BuildAsync(c,tx,company,expected.Origen.RecepcionId,new(taxes,withholdings),ct);
            // Las aprobaciones anteriores no incluian nombre: conservar su huella y contrato.
            if(expected.Origen.ProveedorNombre is null)current=current with{Origen=current.Origen with{ProveedorNombre=null}};
            await tx.CommitAsync(ct);return Fingerprint(current)==Fingerprint(expected);
        }
        catch(ArgumentException) { return false; }
    }
    internal async Task<ZeusReceiptJob> UncertainAsync(long company,long id,CancellationToken ct)
    {
        await using var c=await connections.OpenAsync(company,false,ct);
        await using var q=Command(c,"SELECT ZeusEnvioId,EmpresaId,Clave,Snapshot,SnapshotInventario FROM core.ZeusEnvio WHERE EmpresaId=@E AND ZeusEnvioId=@Id AND Estado='INCIERTO'",company);
        Add(q,"@Id",id);await using var r=await q.ExecuteReaderAsync(ct);
        if(!await r.ReadAsync(ct)) throw new ArgumentException("No existe un envío incierto con ese identificador en esta empresa.");
        return ReadReceiptJob(r);
    }
}
