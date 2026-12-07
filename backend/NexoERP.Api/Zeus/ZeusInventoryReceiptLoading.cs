using System.Data;
using System.Globalization;
using System.Text.Json;
using Microsoft.Data.SqlClient;

namespace NexoERP.Api.Zeus;

public sealed partial class ZeusRepository
{
    private sealed record InventoryReceiptHeader(string Server, string InventoryDatabase, string AccountingDatabase,
        string SupplierId, long SupplierNexoId, string Invoice, string Reference, DateOnly PostedOn, DateOnly IssuedOn,
        DateOnly DueOn, string PaymentTerms, int CreditDays, string Currency, decimal Total, decimal Tax, decimal Charges,
        string? Xml, long BranchId, string BranchName, string Settings, string DocumentType, bool ActiveBranch, int GoodsLines);

    private sealed record InventoryReceiptSourceLine(int Number, string Classification, string? Code, string? Name,
        string? Warehouse, bool RequiresSerial, bool RequiresLot, bool TracksLocation, decimal OrderedQuantity,
        decimal? ReceivedQuantity, decimal? BaseQuantity, decimal? UnitFactor, decimal Price, decimal Subtotal, decimal Discount,
        decimal Tax, decimal Charge, decimal Withholding, decimal Net, decimal? CapitalizedCost, long? ReceiptLineId,
        string Description);

    private sealed record InventoryReceiptUnit(string? Chassis, string? Vin, string? Engine, string? Model, string? Color);

    internal static async Task<ZeusInventoryReceiptSnapshot> BuildInventoryReceiptAsync(SqlConnection connection,
        SqlTransaction transaction, long company, long receipt, CancellationToken ct)
    {
        await using var command = Command(connection, """
            SELECT z.Servidor,z.BaseDatosInventario,z.BaseDatos,t.NumeroIdentificacion,r.TerceroId,d.NumeroDocumento,r.Numero,
                   r.FechaContable,d.FechaDocumento,COALESCE(d.FechaVencimiento,d.FechaDocumento),d.CondicionPago,d.DiasCredito,
                   d.Moneda,d.TotalPagar,d.ImpuestoTotal,d.CargoTotal,d.XmlOriginal,r.SucursalId,s.Nombre,zc.Configuracion,
                   d.TipoDocumento,s.Activa,
                   (SELECT COUNT(*) FROM inv.RecepcionMercanciaLinea l WITH(HOLDLOCK)
                    WHERE l.EmpresaId=r.EmpresaId AND l.RecepcionMercanciaId=r.RecepcionMercanciaId)
            FROM inv.RecepcionMercancia r WITH(HOLDLOCK)
            JOIN comp.DocumentoProveedor d WITH(HOLDLOCK)
              ON d.EmpresaId=r.EmpresaId AND d.DocumentoProveedorId=r.DocumentoProveedorId
            JOIN ter.Tercero t WITH(HOLDLOCK) ON t.EmpresaId=r.EmpresaId AND t.TerceroId=r.TerceroId
            JOIN core.ZeusConexion z WITH(HOLDLOCK) ON z.EmpresaId=r.EmpresaId AND z.BaseDatosInventario IS NOT NULL
            JOIN core.ZeusConfiguracion zc WITH(HOLDLOCK) ON zc.EmpresaId=r.EmpresaId
            JOIN core.Sucursal s WITH(HOLDLOCK) ON s.EmpresaId=r.EmpresaId AND s.SucursalId=r.SucursalId
            WHERE r.EmpresaId=@E AND r.RecepcionMercanciaId=@R AND r.Estado='CONTABILIZADA' AND d.Estado='CONTABILIZADO';
            """, company, transaction);
        Add(command, "@R", receipt);

        InventoryReceiptHeader header;
        await using (var reader = await command.ExecuteReaderAsync(ct))
        {
            if (!await reader.ReadAsync(ct))
                throw new ArgumentException("La compra requiere una entrada registrada, una sucursal contable y las conexiones de inventario y contabilidad configuradas.");

            header = new(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetInt64(4),
                reader.GetString(5), reader.GetString(6), DateOnly.FromDateTime(reader.GetDateTime(7)),
                DateOnly.FromDateTime(reader.GetDateTime(8)), DateOnly.FromDateTime(reader.GetDateTime(9)),
                reader.GetString(10), reader.GetInt32(11), reader.GetString(12), reader.GetDecimal(13), reader.GetDecimal(14),
                reader.GetDecimal(15), reader.IsDBNull(16) ? null : reader.GetString(16), reader.GetInt64(17), reader.GetString(18),
                reader.GetString(19), reader.GetString(20), reader.GetBoolean(21), reader.GetInt32(22));
        }

        if (!header.ActiveBranch)
            throw new ArgumentException("Activa la sucursal contable de la entrada antes de confirmar el envío.");
        if (header.DocumentType != "FACTURA" || header.Currency.Trim() != "COP" || header.Charges != 0 || header.Total <= 0)
            throw new ArgumentException("El registro automático en inventario requiere una factura de compra en COP con total positivo y sin cargos globales.");
        if (header.CreditDays != header.DueOn.DayNumber - header.IssuedOn.DayNumber ||
            header.PaymentTerms is not ("CONTADO" or "CREDITO") || (header.PaymentTerms == "CONTADO") != (header.CreditDays == 0))
            throw new ArgumentException("Revisa la fecha de vencimiento y los días de crédito de la factura de compra.");

        var settings = JsonSerializer.Deserialize<ZeusSettings>(header.Settings)
            ?? throw new ArgumentException("Configura la integración contable de esta empresa.");
        if (!settings.Habilitado)
            throw new ArgumentException("Habilita la integración de esta empresa antes de enviar la entrada.");
        if (!string.Equals(header.Server, settings.ServidorEsperado, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(header.AccountingDatabase, settings.BaseEsperada, StringComparison.OrdinalIgnoreCase)
            || string.Equals(header.InventoryDatabase, header.AccountingDatabase, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("El destino contable y la base de inventario deben coincidir con la configuración actual de la empresa.");

        settings = ZeusRouting.Resolve(settings, header.BranchId, "ENTRADA_MERCANCIA", header.BranchName);
        var source = InventoryReceiptText(settings.Fuente, 2, "fuente de la entrada");
        var series = InventoryReceiptText(settings.Serie, 2, "serie de la entrada");
        if (source.Length != 2 || !source.All(char.IsAsciiLetterOrDigit) || series.Length != 2 || !series.All(char.IsAsciiDigit))
            throw new ArgumentException("Configura una fuente de dos caracteres y una serie de dos dígitos para la entrada de mercancía.");
        var supplier = settings.Proveedores.SingleOrDefault(item => item.ProveedorId == header.SupplierNexoId)?.CodigoProveedor
            ?? header.SupplierId;
        supplier = InventoryReceiptText(supplier, 10, "identificador del proveedor");
        var invoice = InventoryReceiptText(header.Invoice, 15, "número de factura");

        command.CommandText = """
            SELECT d.NumeroLinea,d.Clasificacion,a.Codigo,a.Descripcion,b.CodigoInventarioExterno,
                   CONVERT(bit,COALESCE(a.ManejaSerial,0)),CONVERT(bit,CASE WHEN a.ManejaLote=1 OR a.RequiereVencimiento=1 OR l.LoteId IS NOT NULL THEN 1 ELSE 0 END),
                   CONVERT(bit,CASE WHEN l.UbicacionId IS NOT NULL OR b.UsaUbicaciones=1 THEN 1 ELSE 0 END),
                   d.Cantidad,l.CantidadDocumento,l.CantidadBase,l.FactorAUnidadBase,d.PrecioUnitario,d.SubtotalBruto,d.Descuento,d.Impuesto,d.Cargo,
                   d.Retencion,d.TotalNeto,l.CostoTotalCapitalizable,l.RecepcionMercanciaLineaId,d.Descripcion
            FROM inv.RecepcionMercancia r WITH(HOLDLOCK)
            JOIN comp.DocumentoProveedorLinea d WITH(HOLDLOCK)
              ON d.EmpresaId=r.EmpresaId AND d.DocumentoProveedorId=r.DocumentoProveedorId
            LEFT JOIN inv.RecepcionMercanciaLinea l WITH(HOLDLOCK)
              ON l.EmpresaId=r.EmpresaId AND l.RecepcionMercanciaId=r.RecepcionMercanciaId AND l.DocumentoProveedorLineaId=d.DocumentoProveedorLineaId
            LEFT JOIN inv.Articulo a WITH(HOLDLOCK) ON a.EmpresaId=l.EmpresaId AND a.ArticuloId=l.ArticuloId
              AND a.ArticuloId=d.ArticuloId AND a.Activo=1 AND a.ManejaInventario=1
            LEFT JOIN inv.Bodega b WITH(HOLDLOCK) ON b.EmpresaId=r.EmpresaId AND b.BodegaId=COALESCE(l.BodegaId,r.BodegaId)
              AND b.Activa=1 AND b.EsTransito=0 AND b.ServidorInventarioExterno=@Servidor AND b.BaseInventarioExterno=@Inventario
              AND EXISTS(SELECT 1 FROM core.Sucursal s WITH(HOLDLOCK)
                WHERE s.EmpresaId=b.EmpresaId AND s.SucursalId=b.SucursalId AND s.Activa=1)
            WHERE r.EmpresaId=@E AND r.RecepcionMercanciaId=@R
            ORDER BY d.NumeroLinea;

            SELECT l.RecepcionMercanciaLineaId,u.Chasis,u.Vin,u.Motor,u.Modelo,u.Color
            FROM inv.RecepcionMercanciaLinea l WITH(HOLDLOCK)
            JOIN inv.RecepcionMercanciaUnidad u WITH(HOLDLOCK)
              ON u.EmpresaId=l.EmpresaId AND u.RecepcionMercanciaLineaId=l.RecepcionMercanciaLineaId
            WHERE l.EmpresaId=@E AND l.RecepcionMercanciaId=@R
            ORDER BY l.RecepcionMercanciaLineaId,u.NumeroUnidad;
            """;
        command.Parameters.Add("@Servidor", SqlDbType.NVarChar, 150).Value = header.Server;
        command.Parameters.Add("@Inventario", SqlDbType.NVarChar, 128).Value = header.InventoryDatabase;
        var sourceLines = new List<InventoryReceiptSourceLine>();
        var units = new Dictionary<long, List<InventoryReceiptUnit>>();
        await using (var reader = await command.ExecuteReaderAsync(ct))
        {
            while (await reader.ReadAsync(ct))
            {
                sourceLines.Add(new(reader.GetInt32(0), reader.GetString(1), ReadOptionalText(reader, 2), ReadOptionalText(reader, 3),
                    ReadOptionalText(reader, 4), reader.GetBoolean(5), reader.GetBoolean(6), reader.GetBoolean(7), reader.GetDecimal(8),
                    ReadOptionalDecimal(reader, 9), ReadOptionalDecimal(reader, 10), ReadOptionalDecimal(reader, 11), reader.GetDecimal(12),
                    reader.GetDecimal(13), reader.GetDecimal(14), reader.GetDecimal(15), reader.GetDecimal(16), reader.GetDecimal(17),
                    reader.GetDecimal(18), ReadOptionalDecimal(reader, 19), reader.IsDBNull(20) ? null : reader.GetInt64(20),
                    reader.GetString(21)));
                if (sourceLines.Count > 1000)
                    throw new ArgumentException("La entrada supera las 1.000 líneas admitidas por el registro automático.");
            }

            if (!await reader.NextResultAsync(ct))
                throw new InvalidOperationException("No fue posible consultar las unidades guardadas de la recepción.");
            while (await reader.ReadAsync(ct))
            {
                var lineId = reader.GetInt64(0);
                if (!units.TryGetValue(lineId, out var lineUnits))
                {
                    lineUnits = [];
                    units.Add(lineId, lineUnits);
                }
                lineUnits.Add(new(ReadOptionalText(reader, 1), ReadOptionalText(reader, 2), ReadOptionalText(reader, 3),
                    ReadOptionalText(reader, 4), ReadOptionalText(reader, 5)));
            }
        }

        if (sourceLines.Count(line=>line.ReceiptLineId.HasValue) != header.GoodsLines ||
            sourceLines.GroupBy(line => line.Number).Any(lines => lines.Count() != 1))
            throw new ArgumentException("La distribución de la entrada debe tener una sola recepción por línea de factura.");
        if (sourceLines.Any(line => line.Charge != 0 || line.Withholding != 0))
            throw new ArgumentException("Las compras con cargos o retenciones requieren enviar sus conceptos fiscales a inventario.");

        var (lineTaxes,headerTaxes) = ReadInventoryReceiptTaxes(header.Xml, sourceLines);
        var chassis = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var lines = sourceLines.Select(line => BuildInventoryReceiptLine(line, lineTaxes,
            line.ReceiptLineId is long id ? units.GetValueOrDefault(id) ?? [] : [], chassis,settings.ConceptoFleteInventario)).ToArray();
        if(!lines.Any(line=>line.ConceptoFlete is null))
            throw new ArgumentException("La entrada debe contener al menos una línea de mercancía.");
        if (sourceLines.Sum(line => line.Net) + header.Tax != header.Total)
            throw new ArgumentException("Las líneas de mercancía y su IVA deben cuadrar exactamente con el total de la factura.");
        var adjustment = ReadInventoryVatAdjustment(header.Tax,lines,lineTaxes,headerTaxes);

        return new(header.Server, header.InventoryDatabase, header.AccountingDatabase, source, series,
            InventoryReceiptText(settings.UsuarioZeus, 50, "usuario de inventario"),
            InventoryReceiptText(settings.UnidadNegocio, 25, "unidad de negocio"),
            InventoryReceiptText(settings.TipoFactura, 3, "tipo de factura"), header.Currency.Trim(), supplier, invoice, header.Reference,
            header.PostedOn, header.IssuedOn, header.DueOn, header.Total, settings.PlantillaArticuloInventario, lines,adjustment);
    }

    private static ZeusInventoryReceiptLine BuildInventoryReceiptLine(InventoryReceiptSourceLine line,
        IReadOnlyList<ZeusTax> xmlTaxes, IReadOnlyList<InventoryReceiptUnit> units, HashSet<string> chassis,string? freightConcept)
    {
        // The historical receipt classified this supplier description as an inventory item.
        var freight=(line.Classification is "COSTO_ADQUISICION" or "INVENTARIO") && IsInventoryFreight(line.Description);
        if(freight)
            freightConcept=InventoryReceiptText(freightConcept,30,"el código del concepto de flete en Integraciones");
        else if(line.Classification!="INVENTARIO")
            throw new ArgumentException($"La línea {line.Number} requiere un concepto de compra homologado en inventario.");

        if ((!freight && line.TracksLocation) || line.RequiresLot)
            throw new ArgumentException($"La línea {line.Number} requiere una distribución de lotes o ubicaciones compatible con el sistema de inventario.");
        if (!freight && line.Warehouse is null)
            throw new ArgumentException($"Vincula la bodega de la línea {line.Number} con una bodega activa de la base de inventario actual.");
        if ((!freight && (line.ReceivedQuantity != line.OrderedQuantity || line.BaseQuantity is not > 0 ||
            line.UnitFactor is not > 0 || line.CapitalizedCost != line.Net)) ||
            (freight && (line.RequiresSerial || units.Count>0 || line.OrderedQuantity<=0 || decimal.Round(line.Price,2)!=line.Price)))
            throw new ArgumentException($"La línea {line.Number} no concilia en cantidad o costo entre la factura y la recepción.");

        var quantity = freight ? line.OrderedQuantity : line.BaseQuantity!.Value;
        var (series, presentation) = BuildInventoryMotorcycleSeries(line.Number, line.RequiresSerial, quantity, units, chassis);
        var unitPrice = freight ? line.Price : decimal.Round(line.Price / line.UnitFactor!.Value, 6, MidpointRounding.AwayFromZero);
        if (quantity >= 1_000_000_000_000m || unitPrice is <= 0 or >= 1_000_000_000_000m ||
            InventoryMoney(quantity * unitPrice) != line.Subtotal ||
            line.Subtotal <= line.Discount || line.Subtotal - line.Discount != line.Net)
            throw new ArgumentException($"La línea {line.Number} no se puede reproducir en inventario con su cantidad y precio guardados.");

        var discount = decimal.Round(line.Discount * 100 / line.Subtotal, 6, MidpointRounding.AwayFromZero);
        if (InventoryMoney(quantity * unitPrice * discount / 100) != line.Discount)
            throw new ArgumentException($"El descuento de la línea {line.Number} no se puede reproducir con la precisión de inventario.");

        var detailTaxes = xmlTaxes.Where(tax => tax.BodegaId == line.Number).ToArray();
        var candidates = (detailTaxes.Length>0?detailTaxes:xmlTaxes.Where(tax=>tax.BodegaId is null))
            .Select(tax=>tax.Tarifa).Distinct().ToArray();
        var rate = line.Tax==0&&detailTaxes.Length==0 ? 0
            : candidates.Length==1 ? candidates[0]
            : xmlTaxes.Count==0 ? ResolveInventoryManualTax(line.Number,line.Net,line.Tax)
            : throw new ArgumentException($"El XML no asocia una tarifa de IVA única a la línea {line.Number}.");
        var documented = detailTaxes.Length>0&&detailTaxes.Sum(tax=>tax.Base)==line.Net&&detailTaxes.Sum(tax=>tax.Valor)==line.Tax;
        if (rate is < 0 or > 100 || decimal.Round(rate, 6) != rate ||
            (InventoryMoney(line.Net*rate/100)!=line.Tax&&(!documented||!ZeusInventoryVat.Matches(line.Net,rate,line.Tax))))
            throw new ArgumentException($"El IVA de la línea {line.Number} no coincide con la base, la tarifa y el redondeo del XML guardado.");

        if(freight)
            return new(line.Number,freightConcept!,InventoryReceiptText(line.Description,200,$"descripción de la línea {line.Number}"),
                "",null,null,quantity,unitPrice,discount,rate,false,false,IvaDeclarado:line.Tax,ConceptoFlete:freightConcept);
        return new(line.Number, InventoryReceiptText(line.Code, 50, $"código de la línea {line.Number}"),
            InventoryReceiptText(line.Name, 100, $"nombre del artículo de la línea {line.Number}"),
            InventoryReceiptText(line.Warehouse, 30, $"bodega de la línea {line.Number}"), null, null, quantity, unitPrice,
            discount, rate, line.RequiresSerial, false, series, presentation,line.Tax);
    }

    private static bool IsInventoryFreight(string description)
    {
        var text=description.Trim();
        return text.Equals("Manejo de Transporte",StringComparison.OrdinalIgnoreCase) ||
            text.Equals("Flete",StringComparison.OrdinalIgnoreCase) ||
            text.Equals("Fletes",StringComparison.OrdinalIgnoreCase);
    }

    private static (IReadOnlyList<string>? Series, string? Presentation) BuildInventoryMotorcycleSeries(int line, bool requiresSerial,
        decimal quantity, IReadOnlyList<InventoryReceiptUnit> units, HashSet<string> usedChassis)
    {
        if (!requiresSerial && units.Count == 0) return (null, null);
        if (!requiresSerial || units.Count != quantity)
            throw new ArgumentException($"Revisa los seriales de la línea {line}. Debe haber un chasis y un motor por cada unidad de un artículo seriado.");

        var series = new List<string>(units.Count);
        var missingProfile = false;
        string? presentation = null;
        foreach (var unit in units)
        {
            var chassis = unit.Chassis?.Trim();
            var vin = unit.Vin?.Trim();
            if (!string.IsNullOrEmpty(chassis) && !string.IsNullOrEmpty(vin)
                && !string.Equals(chassis, vin, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException($"El chasis y el VIN de una unidad en la línea {line} son distintos. Revisa los seriales guardados.");
            var identifier = string.IsNullOrEmpty(chassis) ? vin : chassis;
            var engine = unit.Engine?.Trim();
            if (identifier is not { Length: 17 } || !identifier.All(char.IsAsciiLetterOrDigit)
                || string.IsNullOrEmpty(engine) || !engine.All(ch => char.IsAsciiLetterOrDigit(ch) || ch == '-')
                || !engine.Any(char.IsAsciiLetterOrDigit))
                throw new ArgumentException($"Los seriales de la línea {line} deben tener un chasis o VIN de 17 caracteres y un motor válido por unidad.");
            if (!usedChassis.Add(identifier))
                throw new ArgumentException($"El chasis o VIN {identifier} aparece más de una vez en los seriales de la recepción.");
            series.Add($"{identifier} {engine}");

            var model = unit.Model?.Trim();
            var color = unit.Color?.Trim();
            if (model is not { Length: 4 } || !model.All(char.IsAsciiDigit) || string.IsNullOrEmpty(color) || color.Any(char.IsControl))
            {
                missingProfile = true;
                continue;
            }
            var candidate = $"MOD {model} {color}";
            if (presentation is not null && !string.Equals(presentation, candidate, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException($"La línea {line} mezcla motos de distinto modelo o color. Distribuye las unidades por presentación antes de enviar.");
            presentation ??= candidate;
        }

        return (series, missingProfile ? null : presentation);
    }

    private static (ZeusTax[] Details,ZeusTax[] Header) ReadInventoryReceiptTaxes(string? xml, IReadOnlyList<InventoryReceiptSourceLine> lines)
    {
        if (string.IsNullOrWhiteSpace(xml)) return ([],[]);
        var lineKeys = lines.ToDictionary(line => line.Number.ToString(CultureInfo.InvariantCulture), line => (long?)line.Number);
        var taxes = ZeusXmlTaxes.ParseWithHeaderTaxes(xml,lineKeys,out var header).Impuestos;
        if (taxes.Concat(header).Any(tax => tax.Concepto != "IVA"))
            throw new ArgumentException("La factura contiene impuestos adicionales al IVA que requieren una homologación fiscal de inventario.");
        return (taxes,header);
    }

    internal static decimal ReadInventoryVatAdjustment(decimal invoiceTax,IReadOnlyList<ZeusInventoryReceiptLine> lines,
        IReadOnlyList<ZeusTax> itemTaxes,IReadOnlyList<ZeusTax> headerTaxes)
    {
        var adjustment=invoiceTax-lines.Sum(line=>line.IvaDeclarado??0);
        if(adjustment==0)return 0;
        var taxable=lines.Where(line=>line.IvaPct>0).ToArray();
        const string message="El IVA declarado en las líneas y en el total de la factura excede el ajuste al peso verificable con el XML.";
        if(headerTaxes.Count==0||headerTaxes.Sum(tax=>tax.Valor)!=invoiceTax||ZeusInventoryVat.Round(adjustment,2)!=adjustment
            ||!taxable.Select(line=>line.IvaPct).ToHashSet().SetEquals(headerTaxes.Where(tax=>tax.Tarifa>0).Select(tax=>tax.Tarifa))
            ||headerTaxes.Any(tax=>!ZeusInventoryVat.Matches(tax.Base,tax.Tarifa,tax.Valor)))
            throw new ArgumentException(message);
        foreach(var group in taxable.GroupBy(line=>line.IvaPct))
        {
            var byRate=headerTaxes.Where(tax=>tax.Tarifa==group.Key).Sum(tax=>tax.Valor);
            decimal limit=0;
            foreach(var line in group)
            {
                var net=ZeusInventoryVat.Net(line);
                var vat=line.IvaDeclarado??0;
                var detail=itemTaxes.Where(tax=>tax.BodegaId==line.Numero&&tax.Tarifa==line.IvaPct).ToArray();
                if(detail.Length==0||detail.Sum(tax=>tax.Base)!=net||detail.Sum(tax=>tax.Valor)!=vat||!ZeusInventoryVat.Matches(net,line.IvaPct,vat))
                    throw new ArgumentException(message);
                limit+=ZeusInventoryVat.RoundingLimit(net,line.IvaPct,vat);
            }
            if(Math.Abs(byRate-group.Sum(line=>line.IvaDeclarado??0))>limit)
                throw new ArgumentException(message);
        }
        return adjustment;
    }

    private static decimal ResolveInventoryManualTax(int line, decimal basis, decimal tax)
    {
        var rate = decimal.Round(tax * 100 / basis, 2, MidpointRounding.AwayFromZero);
        if (basis * rate / 100 == tax) return rate;
        throw new ArgumentException($"La línea manual {line} requiere una tarifa de IVA verificable a partir del importe guardado.");
    }

    private static decimal InventoryMoney(decimal amount) => decimal.Round(amount, 4, MidpointRounding.AwayFromZero);
    private static decimal? ReadOptionalDecimal(SqlDataReader reader, int index) => reader.IsDBNull(index) ? null : reader.GetDecimal(index);
    private static string? ReadOptionalText(SqlDataReader reader, int index) => reader.IsDBNull(index) ? null : reader.GetString(index);

    private static string InventoryReceiptText(string? value, int length, string field)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text) || text.Length > length || text.Any(char.IsControl))
            throw new ArgumentException($"Revisa {field}. El sistema de inventario admite hasta {length} caracteres.");
        return text;
    }
}
