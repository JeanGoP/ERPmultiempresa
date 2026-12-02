using Microsoft.Data.SqlClient;
using NexoERP.Api.Inventory;
using NexoERP.Api.Security;

namespace NexoERP.Api.Accounting;

public sealed record WeeklyReportSource(string Origen, bool Disponible, string Mensaje);
public sealed record WeeklyReportRow(string Indicador, string? Grupo, string? Dimension, long? PuntoId, int Semana, decimal? Valor, string Origen);
public sealed record WeeklyReportSupplier(string Clave, string Codigo, string Nit, string Nombre, string Grupo, decimal Saldo,
    decimal Vencido, DateOnly? Vencimiento, decimal? PorVencer, decimal SaldoSinVencimiento);
public sealed record WeeklyReportResult(string Mes, DateOnly Corte, bool Domingos, string Moneda, WeeklyReportWeek[] Semanas, int SemanasDelMes,
    WeeklyReportPoint[] Puntos, WeeklyReportSource[] Fuentes, WeeklyReportRow[] Filas, WeeklyReportSupplier[] Proveedores,
    WeeklyReportValue[] Metas, WeeklyReportValue[] Capturas, long Version, WeeklyReportCenter[] Centros,
    WeeklyReportAccount[] CuentasCartera, WeeklyReportSupplierGroup[] GruposProveedor, string[] Advertencias, DateTime GeneradoEnUtc);
public enum WeeklyReportPart { Complete, Nexo, Zeus }

public sealed class WeeklyManagementReport(WeeklyReportConfiguration configuration, WeeklyNexoReport nexo, WeeklyZeusReport zeus,
    ILogger<WeeklyManagementReport> logger)
{
    public const string ReadPermission = "INFORMES.SEMANAL.CONSULTAR";
    public const string EditPermission = "INFORMES.SEMANAL.EDITAR";

    private const string NexoSource = "NEXO";
    private const string SupplierSource = "ZEUS_PROVEEDORES";
    private const string TreasurySource = "ZEUS_TESORERIA";
    private const string PortfolioSource = "ZEUS_CARTERA";
    private const string Unclassified = "SIN_CLASIFICAR";

    public Task<WeeklyReportResult> GetAsync(long company, WeeklyReportPeriod period, CancellationToken ct) =>
        GetAsync(company, period, WeeklyReportPart.Complete, ct);

    public async Task<WeeklyReportResult> GetAsync(long company, WeeklyReportPeriod period, WeeklyReportPart part, CancellationToken ct)
    {
        var weeks = period.Semanas;
        var settingsTask = configuration.GetAsync(company, period, ct);
        var nexoTask = part == WeeklyReportPart.Zeus
            ? Task.FromResult<WeeklyNexoResult?>(null)
            : ReadNexoAsync(company, period, ct);
        var zeusTask = part == WeeklyReportPart.Nexo
            ? Task.FromResult<(WeeklyZeusResult? Result, string Message)>((null, ""))
            : ReadZeusAsync(company, period, ct);
        await Task.WhenAll(settingsTask, nexoTask, zeusTask);

        var settings = await settingsTask;
        var operations = await nexoTask;
        var (accounting, connectionMessage) = await zeusTask;
        var points = settings.Puntos.Select(point => point.Id).ToHashSet();
        var weekByDate = weeks.SelectMany(week => Enumerable.Range(week.Desde.DayNumber, week.Hasta.DayNumber - week.Desde.DayNumber + 1)
            .Select(day => (Date: DateOnly.FromDayNumber(day), Week: week.Numero))).ToDictionary(day => day.Date, day => day.Week);
        var rows = operations is null ? new List<WeeklyReportRow>() : ReadOperations(operations, points, weekByDate);
        var suppliers = new List<WeeklyReportSupplier>();
        var sources = new List<WeeklyReportSource>();
        var notes = new List<string>();
        if (operations is not null)
        {
            sources.Add(new(NexoSource, true, "Compras, ventas de artículos e inventario a partir de los movimientos registrados en Nexo."));
            sources.Add(new("POSVENTA", false, "Los datos de repuestos, aceites y mano de obra se completan con el consolidado de Posventa."));
            sources.Add(new("SIGA", false, "La cifra de Garantías (SIGA) se registra cuando esté disponible para el corte."));
            notes.AddRange(operations.Advertencias);
        }
        if (!period.Domingos)
            notes.Add("Las columnas semanales cubren lunes a sábado. Los saldos al corte incluyen todos los movimientos contabilizados hasta esa fecha.");

        if (accounting is not null)
        {
            AddAccounting(accounting, settings.Mapeos, points, weeks, weekByDate, rows, suppliers, sources, notes);
        }
        else if (part != WeeklyReportPart.Nexo)
        {
            sources.Add(new(SupplierSource, false, connectionMessage));
            sources.Add(new(TreasurySource, false, connectionMessage));
            sources.Add(new(PortfolioSource, false, connectionMessage));
        }

        var groupedRows = rows.GroupBy(row => (row.Indicador, row.Grupo, row.Dimension, row.PuntoId, row.Semana, row.Origen))
            .Select(group => new WeeklyReportRow(group.Key.Indicador, group.Key.Grupo, group.Key.Dimension, group.Key.PuntoId,
                group.Key.Semana, group.Any(row => row.Valor is null) ? null : group.Sum(row => row.Valor), group.Key.Origen))
            .OrderBy(row => row.Indicador, StringComparer.Ordinal).ThenBy(row => row.Grupo, StringComparer.Ordinal)
            .ThenBy(row => row.PuntoId).ThenBy(row => row.Semana).ThenBy(row => row.Dimension, StringComparer.Ordinal).ToArray();
        return new(period.Mes, period.Corte, period.Domingos, settings.Moneda, weeks, period.SemanasDelMes, settings.Puntos, [.. sources], groupedRows,
            [.. suppliers], settings.Metas, settings.Capturas, settings.Version, settings.Mapeos.Centros, settings.Mapeos.CuentasCartera,
            settings.Mapeos.GruposProveedor, [.. notes.Distinct()], DateTime.UtcNow);
    }

    private async Task<WeeklyNexoResult?> ReadNexoAsync(long company, WeeklyReportPeriod period, CancellationToken ct) =>
        await nexo.GetAsync(company, period.Inicio, period.Corte, [period.Corte], ct);

    private async Task<(WeeklyZeusResult? Result, string Message)> ReadZeusAsync(long company, WeeklyReportPeriod period, CancellationToken ct)
    {
        try
        {
            return (await zeus.GetAsync(company, period.Inicio, period.Corte, ct), "");
        }
        catch (ArgumentException error)
        {
            return (null, error.Message);
        }
        catch (Exception error) when (error is SqlException or InvalidOperationException)
        {
            logger.LogWarning("Consulta semanal de Zeus no disponible para empresa {EmpresaId}: {Tipo}.", company, error.GetType().Name);
            return (null, "La conexión contable de esta empresa no está disponible. Verifica la conexión y vuelve a consultar.");
        }
    }

    private static List<WeeklyReportRow> ReadOperations(WeeklyNexoResult result, HashSet<long> points, Dictionary<DateOnly, int> weeks)
    {
        var output = new List<WeeklyReportRow>();
        foreach (var row in result.Filas)
        {
            if (!weeks.TryGetValue(row.Fecha, out var week)) continue;
            long? point = points.Contains(row.SucursalId) ? row.SucursalId : null;
            var mode = row.Modalidad is "CONTADO" or "CREDITO" ? row.Modalidad : null;
            switch (row.Tipo)
            {
                case "COMPRA":
                    output.Add(new("COMPRAS_UNIDADES", row.Categoria, mode, point, week, row.Unidades, NexoSource));
                    output.Add(new("COMPRAS_SIN_IVA", row.Categoria, mode, point, week, row.ValorSinIva, NexoSource));
                    break;
                case "VENTA":
                    output.Add(new("VENTAS_UNIDADES", row.Categoria, mode, point, week, row.Unidades, NexoSource));
                    output.Add(new("VENTAS_SIN_IVA", row.Categoria, mode, point, week, row.ValorSinIva, NexoSource));
                    output.Add(new("VENTAS_CON_IVA", row.Categoria, mode, point, week, row.ValorConIva, NexoSource));
                    break;
                case "DEVOLUCION_VENTA":
                case "REVERSION_DEVOLUCION_VENTA":
                    output.Add(new("DEVOLUCIONES_VENTA_UNIDADES", row.Categoria, mode, point, week,
                        row.Tipo == "DEVOLUCION_VENTA" ? row.Unidades : -row.Unidades, NexoSource));
                    break;
                case "DEVOLUCION_COMPRA":
                case "REVERSION_DEVOLUCION_COMPRA":
                    output.Add(new("DEVOLUCIONES_COMPRA_UNIDADES", row.Categoria, mode, point, week,
                        row.Tipo == "DEVOLUCION_COMPRA" ? row.Unidades : -row.Unidades, NexoSource));
                    break;
                case "REVERSION_COMPRA":
                    output.Add(new("REVERSOS_COMPRA_UNIDADES", row.Categoria, mode, point, week, row.Unidades, NexoSource));
                    break;
                case "REVERSION_VENTA":
                    output.Add(new("REVERSOS_VENTA_UNIDADES", row.Categoria, mode, point, week, row.Unidades, NexoSource));
                    break;
            }
        }
        foreach (var stock in result.Inventario)
        {
            long? point = points.Contains(stock.SucursalId) ? stock.SucursalId : null;
            output.Add(new("INVENTARIO_UNIDADES", stock.Categoria, null, point, 0, stock.Unidades, NexoSource));
            output.Add(new("INVENTARIO_COSTO", stock.Categoria, null, point, 0, stock.ValorCosto, NexoSource));
        }
        return output;
    }

    private static void AddAccounting(WeeklyZeusResult accounting, WeeklyReportMappings mappings, HashSet<long> points,
        WeeklyReportWeek[] weeks, Dictionary<DateOnly, int> weekByDate, List<WeeklyReportRow> rows,
        List<WeeklyReportSupplier> suppliers, List<WeeklyReportSource> sources, List<string> notes)
    {
        sources.Add(new(SupplierSource, true, "Pagos aplicados a obligaciones de proveedores y saldos al corte en el sistema contable."));
        sources.Add(new(TreasurySource, true, "Saldos contables de caja y bancos."));
        sources.Add(new(PortfolioSource, true, "Cartera inicial y recaudos de capital identificados en el sistema contable."));
        notes.AddRange(accounting.Limitaciones);
        if (accounting.Calidad.FechasInvalidas > 0)
            notes.Add($"Revisa {accounting.Calidad.FechasInvalidas} movimientos contables con fecha inválida.");
        if (accounting.Calidad.PagosSinProveedor > 0)
            notes.Add($"Revisa {accounting.Calidad.PagosSinProveedor} movimientos de pago sin NIT de proveedor.");
        var bySupplier = mappings.GruposProveedor.ToDictionary(row => row.Nit, row => row.Grupo, StringComparer.OrdinalIgnoreCase);
        foreach (var payment in accounting.PagosProveedor)
        {
            if (weekByDate.TryGetValue(payment.Fecha, out var week))
                rows.Add(new("PAGOS_PROVEEDOR", payment.Proveedor, SupplierKey(payment.Nit, payment.ProveedorCodigo), null, week, payment.Neto, SupplierSource));
        }
        foreach (var supplier in accounting.ObligacionesProveedor)
            suppliers.Add(new(SupplierKey(supplier.Nit, supplier.ProveedorCodigo), supplier.ProveedorCodigo, supplier.Nit, supplier.Proveedor,
                bySupplier.GetValueOrDefault(supplier.Nit, Unclassified), supplier.Saldo, supplier.Vencido,
                supplier.ProximoVencimiento, supplier.PorVencer, supplier.SaldoSinVencimiento));

        var movementsByAccount = accounting.LiquidezMovimientos.ToLookup(row => (row.Tipo, row.Cuenta));
        foreach (var account in accounting.Liquidez)
        {
            var indicator = account.Tipo is "BANCO" or "BANCOS" ? "BANCOS" : "CAJA";
            var movements = movementsByAccount[(account.Tipo, account.Cuenta)];
            rows.Add(new(indicator, account.Nombre, account.Cuenta, null, 0, account.SaldoFinal, TreasurySource));
            foreach (var week in weeks)
                rows.Add(new(indicator, account.Nombre, account.Cuenta, null, week.Numero,
                    account.SaldoInicial + movements.Where(row => row.Fecha <= week.Hasta).Sum(row => row.Neto), TreasurySource));
        }

        var centers = mappings.Centros.Where(row => points.Contains(row.PuntoId))
            .ToDictionary(row => row.Codigo, row => row.PuntoId, StringComparer.OrdinalIgnoreCase);
        var accounts = mappings.CuentasCartera.OrderByDescending(row => row.Prefijo.Length).ToArray();
        string GroupFor(string account) => accounts.FirstOrDefault(row => account.StartsWith(row.Prefijo, StringComparison.Ordinal))?.Grupo ?? Unclassified;
        long? PointFor(string center) => centers.TryGetValue(center, out var point) ? point : null;
        foreach (var collection in accounting.Recaudos)
        {
            if (!weekByDate.TryGetValue(collection.Fecha, out var week)) continue;
            rows.Add(new("RECAUDO", GroupFor(collection.Cuenta), collection.Centro,
                collection.CentroAtribuible ? PointFor(collection.Centro) : null, week, collection.Neto, PortfolioSource));
        }
        foreach (var opening in accounting.Cartera)
            rows.Add(new("CARTERA_INICIAL", GroupFor(opening.Cuenta), opening.Centro,
                opening.CentroAtribuible ? PointFor(opening.Centro) : null, 0, opening.SaldoInicial, PortfolioSource));

        if (rows.Any(row => row.Indicador is "RECAUDO" or "CARTERA_INICIAL" && (row.PuntoId is null || row.Grupo == Unclassified)))
            notes.Add("Hay cifras de cartera pendientes de asignar a un punto de venta o a una familia. Las correspondencias se configuran por empresa.");
        var accountsWithoutGroup = accounting.Recaudos.Select(row => row.Cuenta).Concat(accounting.Cartera.Select(row => row.Cuenta))
            .Where(account => GroupFor(account) == Unclassified).Distinct().Order(StringComparer.Ordinal).Take(15).ToArray();
        if (accountsWithoutGroup.Length > 0)
            notes.Add($"Cuentas de cartera sin grupo (hasta 15): {string.Join(", ", accountsWithoutGroup)}.");
        var centersWithoutPoint = accounting.Recaudos.Where(row => row.CentroAtribuible).Select(row => row.Centro)
            .Concat(accounting.Cartera.Where(row => row.CentroAtribuible).Select(row => row.Centro))
            .Where(center => PointFor(center) is null).Distinct().Order(StringComparer.Ordinal).Take(15).ToArray();
        if (centersWithoutPoint.Length > 0)
            notes.Add($"Hasta 15 centros de costo sin punto de venta · {string.Join(", ", centersWithoutPoint)}.");
    }

    private static string SupplierKey(string nit, string code) => string.IsNullOrWhiteSpace(nit) ? $"P:{code}" : nit;
}

public static class WeeklyManagementReportModule
{
    public static void MapWeeklyManagementReport(this WebApplication app)
    {
        const string path = "/api/v1/companies/{empresaId:long}/weekly-report";
        app.MapGet(path, async (long empresaId, string? mes, DateOnly? corte, bool? domingos, string? fuente,
            WeeklyManagementReport reports, CancellationToken ct) =>
        {
            try
            {
                var period = WeeklyReportPeriod.Parse(mes, corte, domingos ?? false, Today());
                var part = fuente switch
                {
                    null => WeeklyReportPart.Complete,
                    "nexo" => WeeklyReportPart.Nexo,
                    "zeus" => WeeklyReportPart.Zeus,
                    _ => throw new ArgumentException("Selecciona una fuente válida para el reporte semanal.")
                };
                return Results.Ok(await reports.GetAsync(empresaId, period, part, ct));
            }
            catch (ArgumentException error) { return Results.BadRequest(new { error = error.Message }); }
            catch (SqlException) { return Results.Json(new { error = "No se pudo consultar el reporte semanal en Nexo." }, statusCode: 502); }
        }).RequireErpPermission(WeeklyManagementReport.ReadPermission);

        app.MapPut(path + "/configuration", async (long empresaId, WeeklyReportConfigurationInput input,
            HttpContext context, WeeklyReportConfiguration configuration, CancellationToken ct) =>
        {
            try
            {
                var period = WeeklyReportPeriod.Parse(input.Mes, input.Corte, input.Domingos, Today());
                var version = await configuration.SaveAsync(empresaId, Convert.ToInt64(context.Items["UsuarioId"]), period, input, ct);
                return Results.Ok(new { version });
            }
            catch (ArgumentException error) { return Results.BadRequest(new { error = error.Message }); }
            catch (WeeklyReportConflictException error) { return Results.Conflict(new { error = error.Message }); }
            catch (SqlException) { return Results.Json(new { error = "No se pudieron guardar los datos del reporte semanal." }, statusCode: 502); }
        }).RequireErpPermission(WeeklyManagementReport.EditPermission);
    }

    private static DateOnly Today() => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTime.UtcNow, "SA Pacific Standard Time"));
}
