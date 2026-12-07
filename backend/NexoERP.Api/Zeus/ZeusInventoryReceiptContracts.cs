namespace NexoERP.Api.Zeus;

internal sealed record ZeusInventoryReceiptLine(int Numero, string Codigo, string Nombre, string Bodega,
    string? Lote, string? Ubicacion, decimal Cantidad, decimal PrecioUnitario, decimal DescuentoPct, decimal IvaPct,
    bool RequiereSerial, bool RequiereLote, IReadOnlyList<string>? Series=null, string? PresentacionNueva=null,
    decimal? IvaDeclarado=null, string? ConceptoFlete=null);

internal sealed record ZeusInventoryReceiptSnapshot(string Servidor, string BaseInventario, string BaseContable,
    string Fuente, string Serie, string Usuario, string UnidadNegocio, string TipoFactura, string Moneda,
    string Proveedor, string Factura, string Referencia, DateOnly FechaContable, DateOnly FechaFactura, DateOnly Vencimiento,
    decimal TotalComprobante, string? PlantillaArticulo, IReadOnlyList<ZeusInventoryReceiptLine> Lineas,
    decimal AjusteAlPeso=0)
{
    internal IEnumerable<ZeusInventoryReceiptLine> Productos => Lineas.Where(line=>line.ConceptoFlete is null);
    internal IEnumerable<ZeusInventoryReceiptLine> Fletes => Lineas.Where(line=>line.ConceptoFlete is not null);
    // Zeus posts freight VAT through a concept, which can carry the documented invoice rounding difference.
    internal decimal IvaFletes => Fletes.Sum(line=>line.IvaDeclarado??0)+AjusteAlPeso;
}

internal sealed record ZeusInventoryReceiptResult(string Estado, string? Fuente, string? Documento,
    decimal? Consecutivo, string? Error);

internal sealed record ZeusReceiptJob(long Id, long Company, Guid Key, ZeusSnapshot? Accounting, ZeusInventoryReceiptSnapshot? Inventory);
