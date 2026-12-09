using NexoERP.Api.Zeus;

namespace NexoERP.Api.Treasury;

internal static class DisbursementExpense
{
    internal static decimal[] Distribute(decimal amount,DisbursementCostAllocation[] allocations)
    {
        var totalCents=amount*100m;
        var shares=allocations.Select(x=>totalCents*x.Porcentaje/100m).ToArray();
        var cents=shares.Select(decimal.Floor).ToArray();
        var remaining=(int)(totalCents-cents.Sum());
        // Assign the remaining cents by descending fraction, keeping input order for ties.
        foreach(var index in Enumerable.Range(0,shares.Length).OrderByDescending(i=>shares[i]-cents[i]).ThenBy(i=>i).Take(remaining))
            cents[index]++;
        if(cents.Any(value=>value==0))
            throw new ArgumentException("El valor del gasto debe permitir asignar al menos un centavo a cada centro de costo.");
        return cents.Select(value=>value/100m).ToArray();
    }

    internal static IEnumerable<ZeusMovement> Movements(DisbursementLine line)
    {
        if(line.CentrosCosto is not { Length:>0 } allocations)
            return [new(new ZeusAccount("GASTO",line.Cuenta),line.Valor)];
        var amounts=Distribute(line.Valor,allocations);
        return allocations.Select((allocation,index)=>
            new ZeusMovement(new ZeusAccount("GASTO",line.Cuenta,CentroCosto:allocation.Codigo),amounts[index]));
    }
}
