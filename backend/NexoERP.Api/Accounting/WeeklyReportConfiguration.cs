using System.Data;
using System.Globalization;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using NexoERP.Api.Data;

namespace NexoERP.Api.Accounting;

public sealed record WeeklyReportWeek(int Numero, DateOnly Desde, DateOnly Hasta);
public sealed record WeeklyReportPoint(long Id, string Codigo, string Nombre);
public sealed record WeeklyReportValue(string Indicador, long? PuntoId, int Semana, decimal Valor);
public sealed record WeeklyReportCenter(string Codigo, long PuntoId);
public sealed record WeeklyReportAccount(string Prefijo, string Grupo);
public sealed record WeeklyReportSupplierGroup(string Nit, string Grupo);
public sealed record WeeklyReportMappings(WeeklyReportCenter[] Centros, WeeklyReportAccount[] CuentasCartera, WeeklyReportSupplierGroup[] GruposProveedor)
{
    public static WeeklyReportMappings Empty { get; } = new([], [], []);
}
public sealed record WeeklyReportConfigurationInput(string Mes, DateOnly Corte, bool Domingos, long Version,
    WeeklyReportValue[] Metas, WeeklyReportValue[] Capturas, WeeklyReportCenter[]? Centros,
    WeeklyReportAccount[]? CuentasCartera, WeeklyReportSupplierGroup[]? GruposProveedor);
public sealed record WeeklyReportSettings(string Moneda, WeeklyReportPoint[] Puntos, long Version, WeeklyReportMappings Mapeos,
    WeeklyReportValue[] Metas, WeeklyReportValue[] Capturas);

public sealed record WeeklyReportPeriod(DateOnly Inicio, DateOnly Corte, bool Domingos)
{
    public string Mes => Inicio.ToString("yyyy-MM", CultureInfo.InvariantCulture);
    public DateOnly FinMes => Inicio.AddMonths(1).AddDays(-1);
    public WeeklyReportWeek[] Semanas => BuildWeeks(Inicio, Corte, Domingos);
    public int SemanasDelMes => BuildWeeks(Inicio, FinMes, Domingos).Length;

    public static WeeklyReportPeriod Parse(string? month, DateOnly? cutoff, bool sundays, DateOnly today)
    {
        var first = new DateOnly(today.Year, today.Month, 1);
        if (month is not null && (!DateOnly.TryParseExact(month + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out first) || first.Year < 2000 || first > today))
            throw new ArgumentException("Selecciona un mes válido hasta el mes actual.");

        var last = first.AddMonths(1).AddDays(-1);
        var latest = last < today ? last : today;
        var end = cutoff ?? latest;
        if (end < first || end > latest) throw new ArgumentException("Selecciona un corte dentro del mes consultado y hasta hoy.");
        return new(first, end, sundays);
    }

    internal static WeeklyReportWeek[] BuildWeeks(DateOnly first, DateOnly cutoff, bool sundays)
    {
        var monday = first.AddDays(-(((int)first.DayOfWeek + 6) % 7));
        var weeks = new List<WeeklyReportWeek>();
        for (; monday <= cutoff; monday = monday.AddDays(7))
        {
            var start = monday < first ? first : monday;
            var weekEnd = monday.AddDays(sundays ? 6 : 5);
            var end = weekEnd > cutoff ? cutoff : weekEnd;
            if (start <= end) weeks.Add(new(weeks.Count + 1, start, end));
        }
        return [.. weeks];
    }
}

public sealed class WeeklyReportConflictException() : Exception("Los datos del reporte cambiaron. Vuelve a consultarlo antes de guardar.");

public sealed class WeeklyReportConfiguration(TenantConnectionFactory connections)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly HashSet<string> GoalIndicators = ["VENTAS_MOTO_UNIDADES", "VENTAS_ELECTRO_CON_IVA", "RECAUDO_MOTO", "RECAUDO_ELECTRO", "POSVENTA_TOTAL"];
    private static readonly HashSet<string> CaptureIndicators = ["REPUESTOS_SIN_IVA", "ACEITES_SIN_IVA", "MANO_OBRA", "GARANTIAS",
        "CARGUEROS_3W", "TUK_TUK", "MOTOS_BRILLA", "MOTOS_PROGRESER", "MOTOS_CREDICONTADO"];
    private static readonly HashSet<string> UnitIndicators = ["VENTAS_MOTO_UNIDADES", "CARGUEROS_3W", "TUK_TUK",
        "MOTOS_BRILLA", "MOTOS_PROGRESER", "MOTOS_CREDICONTADO"];
    private static readonly HashSet<string> Groups = ["MOTO", "ELECTRO", "OTRO"];

    // La consulta y el guardado ven las mismas bodegas. Una referencia anterior sigue disponible
    // si pertenece al período consultado o está guardada en la correspondencia de centros.
    private const string PointsSql = """
        WITH Referencias AS (
            SELECT centro.PuntoId
            FROM core.InformeSemanalEmpresa e
            CROSS APPLY OPENJSON(e.Correspondencias, '$.centros') WITH (PuntoId bigint '$.puntoId') centro
            WHERE e.EmpresaId=@EmpresaId
            UNION ALL
            SELECT valor.PuntoId
            FROM core.InformeSemanalPeriodo r
            CROSS APPLY OPENJSON(r.Valores) WITH (PuntoId bigint '$.puntoId') valor
            WHERE r.EmpresaId=@EmpresaId AND r.Domingos=@Domingos
              AND ((r.Tipo='M' AND r.Fecha=@Mes) OR (r.Tipo='C' AND r.Fecha=@Corte))
            UNION ALL
            SELECT b.SucursalId FROM inv.Bodega b
            WHERE b.EmpresaId=@EmpresaId AND EXISTS (
                SELECT 1 FROM inv.MovimientoInventario m
                WHERE m.EmpresaId=@EmpresaId AND m.BodegaId=b.BodegaId AND m.FechaContable<=@Corte)
            UNION ALL
            SELECT SucursalId FROM ven.FacturaVenta WHERE EmpresaId=@EmpresaId AND FechaContable BETWEEN @Mes AND @Corte
            UNION ALL
            SELECT SucursalId FROM inv.RecepcionMercancia WHERE EmpresaId=@EmpresaId AND FechaContable BETWEEN @Mes AND @Corte
        )
        SELECT s.SucursalId, COALESCE(p.Codigo,s.Codigo) Codigo,
            CASE WHEN p.Activa=1 THEN p.Nombre ELSE CONCAT(COALESCE(p.Nombre,s.Nombre),N' (histórico)') END Nombre
        FROM core.Sucursal s LEFT JOIN inv.vPuntoVentaBodega p ON p.EmpresaId=@EmpresaId AND p.SucursalId=s.SucursalId
        WHERE s.EmpresaId=@EmpresaId AND (p.Activa=1 OR s.SucursalId IN (SELECT PuntoId FROM Referencias))
        ORDER BY Codigo, s.SucursalId;
        """;

    public async Task<WeeklyReportSettings> GetAsync(long company, WeeklyReportPeriod period, CancellationToken ct)
    {
        await using var connection = await connections.OpenAsync(company, false, ct);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT RTRIM(e.MonedaFuncional), ISNULL(c.Version, CONVERT(bigint, 0)), c.Correspondencias, m.Valores, x.Valores
            FROM core.Empresa e
            LEFT JOIN core.InformeSemanalEmpresa c ON c.EmpresaId = e.EmpresaId
            LEFT JOIN core.InformeSemanalPeriodo m ON m.EmpresaId = e.EmpresaId AND m.Tipo = 'M' AND m.Fecha = @Mes AND m.Domingos = @Domingos
            LEFT JOIN core.InformeSemanalPeriodo x ON x.EmpresaId = e.EmpresaId AND x.Tipo = 'C' AND x.Fecha = @Corte AND x.Domingos = @Domingos
            WHERE e.EmpresaId = @EmpresaId;
            """ + PointsSql;
        AddScope(command, company, period);
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) throw new ArgumentException("No se encontró la empresa del reporte.");
        var currency = reader.GetString(0);
        var revision = reader.GetInt64(1);
        var mappings = ReadJson(reader, 2, WeeklyReportMappings.Empty);
        var goals = ReadJson<WeeklyReportValue[]>(reader, 3, []);
        var captures = ReadJson<WeeklyReportValue[]>(reader, 4, []);
        await reader.NextResultAsync(ct);
        var points = new List<WeeklyReportPoint>();
        while (await reader.ReadAsync(ct)) points.Add(new(reader.GetInt64(0), reader.GetString(1).Trim(), reader.GetString(2).Trim()));
        return new(currency, [.. points], revision, mappings, goals, captures);
    }

    public async Task<long> SaveAsync(long company, long user, WeeklyReportPeriod period, WeeklyReportConfigurationInput input, CancellationToken ct)
    {
        await using var connection = await connections.OpenAsync(company, false, ct);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        AddScope(command, company, period);
        command.CommandText = """
            SELECT Version, Correspondencias FROM core.InformeSemanalEmpresa WITH (UPDLOCK, HOLDLOCK) WHERE EmpresaId = @EmpresaId;
            """ + PointsSql;
        long revision = 0;
        var mappings = WeeklyReportMappings.Empty;
        var allowedPoints = new HashSet<long>();
        await using (var reader = await command.ExecuteReaderAsync(ct))
        {
            if (await reader.ReadAsync(ct))
            {
                revision = reader.GetInt64(0);
                mappings = ReadJson(reader, 1, WeeklyReportMappings.Empty);
            }
            await reader.NextResultAsync(ct);
            while (await reader.ReadAsync(ct)) allowedPoints.Add(reader.GetInt64(0));
        }
        if (revision != input.Version) throw new WeeklyReportConflictException();
        ValidateValues(input.Metas, GoalIndicators, period.SemanasDelMes, allowedPoints, "metas");
        ValidateValues(input.Capturas, CaptureIndicators, period.Semanas.Length, allowedPoints, "capturas");
        mappings = NormalizeMappings(new(input.Centros ?? mappings.Centros, input.CuentasCartera ?? mappings.CuentasCartera,
            input.GruposProveedor ?? mappings.GruposProveedor), allowedPoints);

        command.Parameters.Add("@Version", SqlDbType.BigInt).Value = revision + 1;
        command.Parameters.Add("@UsuarioId", SqlDbType.BigInt).Value = user;
        command.Parameters.Add("@Correspondencias", SqlDbType.NVarChar, -1).Value = JsonSerializer.Serialize(mappings, JsonOptions);
        command.Parameters.Add("@Metas", SqlDbType.NVarChar, -1).Value = JsonSerializer.Serialize(input.Metas, JsonOptions);
        command.Parameters.Add("@Capturas", SqlDbType.NVarChar, -1).Value = JsonSerializer.Serialize(input.Capturas, JsonOptions);
        command.CommandText = """
            UPDATE core.InformeSemanalEmpresa SET Version = @Version, Correspondencias = @Correspondencias,
                ActualizadoPor = @UsuarioId, ActualizadoEnUtc = SYSUTCDATETIME() WHERE EmpresaId = @EmpresaId;
            IF @@ROWCOUNT = 0 INSERT core.InformeSemanalEmpresa (EmpresaId, Version, Correspondencias, ActualizadoPor)
                VALUES (@EmpresaId, @Version, @Correspondencias, @UsuarioId);

            UPDATE core.InformeSemanalPeriodo SET Valores = @Metas, ActualizadoPor = @UsuarioId, ActualizadoEnUtc = SYSUTCDATETIME()
            WHERE EmpresaId = @EmpresaId AND Tipo = 'M' AND Fecha = @Mes AND Domingos = @Domingos;
            IF @@ROWCOUNT = 0 INSERT core.InformeSemanalPeriodo (EmpresaId, Tipo, Fecha, Domingos, Valores, ActualizadoPor)
                VALUES (@EmpresaId, 'M', @Mes, @Domingos, @Metas, @UsuarioId);

            UPDATE core.InformeSemanalPeriodo SET Valores = @Capturas, ActualizadoPor = @UsuarioId, ActualizadoEnUtc = SYSUTCDATETIME()
            WHERE EmpresaId = @EmpresaId AND Tipo = 'C' AND Fecha = @Corte AND Domingos = @Domingos;
            IF @@ROWCOUNT = 0 INSERT core.InformeSemanalPeriodo (EmpresaId, Tipo, Fecha, Domingos, Valores, ActualizadoPor)
                VALUES (@EmpresaId, 'C', @Corte, @Domingos, @Capturas, @UsuarioId);
            """;
        await command.ExecuteNonQueryAsync(ct);
        await transaction.CommitAsync(ct);
        return revision + 1;
    }

    internal static void ValidateValues(WeeklyReportValue[]? values, HashSet<string> indicators, int lastWeek, HashSet<long> points, string label)
    {
        if (values is null || values.Length > 2000) throw new ArgumentException($"Revisa la cantidad de {label} del reporte.");
        var keys = new HashSet<(string, long?, int)>();
        foreach (var value in values)
        {
            if (value is null || !indicators.Contains(value.Indicador) || value.Semana < 0 || value.Semana > lastWeek
                || value.PuntoId is long point && !points.Contains(point) || value.Valor is < 0 or > 1_000_000_000_000_000m
                || decimal.Round(value.Valor, UnitIndicators.Contains(value.Indicador) ? 0 : 2) != value.Valor
                || !keys.Add((value.Indicador, value.PuntoId, value.Semana)))
                throw new ArgumentException($"Verifica indicador, bodega, semana, importe y duplicados en las {label}.");
        }
        if (values.GroupBy(value => (value.Indicador, value.Semana)).Any(group => group.Any(value => value.PuntoId is null) && group.Any(value => value.PuntoId is not null)))
            throw new ArgumentException($"Usa valores por bodega o un total de empresa por cada indicador y semana en las {label}.");
    }

    private static WeeklyReportMappings NormalizeMappings(WeeklyReportMappings mappings, HashSet<long> points)
    {
        if (mappings.Centros.Length > 500 || mappings.CuentasCartera.Length > 500 || mappings.GruposProveedor.Length > 500)
            throw new ArgumentException("Revisa la cantidad de correspondencias del reporte.");
        var centers = mappings.Centros.Select(row => new WeeklyReportCenter(Normalize(row?.Codigo, 32), row?.PuntoId ?? 0)).ToArray();
        var accounts = mappings.CuentasCartera.Select(row => new WeeklyReportAccount(Normalize(row?.Prefijo, 20), Normalize(row?.Grupo, 12))).ToArray();
        var suppliers = mappings.GruposProveedor.Select(row => new WeeklyReportSupplierGroup(Normalize(row?.Nit, 32), Normalize(row?.Grupo, 12))).ToArray();
        if (centers.Any(row => !points.Contains(row.PuntoId)) || accounts.Any(row => !row.Prefijo.StartsWith("13", StringComparison.Ordinal)
            || !row.Prefijo.All(char.IsAsciiDigit) || !Groups.Contains(row.Grupo)) || suppliers.Any(row => !Groups.Contains(row.Grupo))
            || HasDuplicates(centers.Select(row => row.Codigo)) || HasDuplicates(accounts.Select(row => row.Prefijo)) || HasDuplicates(suppliers.Select(row => row.Nit)))
            throw new ArgumentException("Revisa bodegas, prefijos de cuentas de cartera, grupos y códigos repetidos.");
        return new(centers, accounts, suppliers);
    }

    private static string Normalize(string? raw, int maxLength)
    {
        var code = (raw ?? "").Trim().ToUpperInvariant();
        if (code.Length == 0 || code.Length > maxLength || code.Any(char.IsControl))
            throw new ArgumentException("Ingresa códigos válidos para las correspondencias del sistema contable.");
        return code;
    }

    private static bool HasDuplicates(IEnumerable<string> codes) => codes.GroupBy(code => code, StringComparer.OrdinalIgnoreCase).Any(group => group.Count() > 1);
    private static T ReadJson<T>(SqlDataReader reader, int ordinal, T fallback) =>
        reader.IsDBNull(ordinal) ? fallback : JsonSerializer.Deserialize<T>(reader.GetString(ordinal), JsonOptions) ?? fallback;

    private static void AddScope(SqlCommand command, long company, WeeklyReportPeriod period)
    {
        command.Parameters.Add("@EmpresaId", SqlDbType.BigInt).Value = company;
        command.Parameters.Add("@Mes", SqlDbType.Date).Value = period.Inicio;
        command.Parameters.Add("@Corte", SqlDbType.Date).Value = period.Corte;
        command.Parameters.Add("@Domingos", SqlDbType.Bit).Value = period.Domingos;
    }
}
