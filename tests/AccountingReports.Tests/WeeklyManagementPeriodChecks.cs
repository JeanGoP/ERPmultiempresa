using NexoERP.Api.Accounting;

static class WeeklyManagementPeriodChecks
{
    public static void Run()
    {
        var today = new DateOnly(2026, 12, 1);
        var example = WeeklyReportPeriod.Parse("2026-09", null, false, today);
        var boundaries = example.Semanas.Select(week => (week.Desde.Day, week.Hasta.Day)).ToArray();
        Check(boundaries.SequenceEqual([(1, 5), (7, 12), (14, 19), (21, 26), (28, 30)]), "El calendario debe reproducir el corte del acta.");

        var partial = WeeklyReportPeriod.Parse("2026-09", new DateOnly(2026, 9, 9), false, today);
        Check(partial.Semanas.Last().Hasta.Day == 9 && partial.SemanasDelMes == 5, "Se conservan las metas futuras del mes.");
        var sunday = WeeklyReportPeriod.Parse("2026-11", new DateOnly(2026, 11, 1), false, today);
        Check(sunday.Semanas.Length == 0 && (sunday with { Domingos = true }).Semanas.Length == 1, "Un domingo se incluye sólo con el calendario correspondiente.");
        Check(WeeklyReportPeriod.Parse(null, null, false, today).Corte == today, "La consulta inicial usa la fecha local.");
        ExpectArgument(() => WeeklyReportPeriod.Parse("2026-12", today.AddDays(1), false, today));
        ExpectArgument(() => WeeklyReportPeriod.Parse("2027-01", null, true, today));
        ExpectArgument(() => WeeklyReportPeriod.Parse("2026-09", new DateOnly(2026, 8, 31), false, today));
        Console.WriteLine("Calendario semanal: acta de referencia, domingos, límites de corte y semanas incompletas correctos.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void ExpectArgument(Action action)
    {
        try { action(); }
        catch (ArgumentException) { return; }
        throw new InvalidOperationException("Se aceptó un período inválido.");
    }
}
