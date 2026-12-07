namespace NexoERP.Api.Zeus;

internal sealed record ZeusInventoryReceiptLine(int Numero, string Codigo, string Nombre, string Bodega,
    string? Lote, string? Ubicacion, decimal Cantidad, decimal PrecioUnitario, decimal DescuentoPct, decimal IvaPct,
    bool RequiereSerial, bool RequiereLote, IReadOnlyList<string>? Series=null, string? PresentacionNueva=null);

internal sealed record ZeusInventoryReceiptSnapshot(string Servidor, string BaseInventario, string BaseContable,
    string Fuente, string Serie, string Usuario, string UnidadNegocio, string TipoFactura, string Moneda,
    string Proveedor, string Factura, string Referencia, DateOnly FechaContable, DateOnly FechaFactura, DateOnly Vencimiento,
    decimal TotalComprobante, string? PlantillaArticulo, IReadOnlyList<ZeusInventoryReceiptLine> Lineas);

internal sealed record ZeusInventoryReceiptResult(string Estado, string? Fuente, string? Documento,
    decimal? Consecutivo, string? Error);

internal sealed record ZeusReceiptJob(long Id, long Company, Guid Key, ZeusSnapshot? Accounting, ZeusInventoryReceiptSnapshot? Inventory);
