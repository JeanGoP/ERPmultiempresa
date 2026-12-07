namespace NexoERP.Api.Zeus;

internal static class ZeusInventoryVat
{
    internal static decimal Round(decimal amount,int decimals=4)=>decimal.Round(amount,decimals,MidpointRounding.AwayFromZero);

    internal static bool Matches(decimal net,decimal rate,decimal tax)
    {
        var exact=net*rate/100;
        return tax>=0&&(tax==Round(exact)||tax==Round(exact,2)||tax==Round(exact,0));
    }

    internal static decimal RoundingLimit(decimal net,decimal rate,decimal tax)
    {
        var exact=net*rate/100;
        if(tax==Round(exact))return 0;
        if(tax==Round(exact,0))return 0.5m;
        return tax==Round(exact,2)?0.005m:0;
    }

    internal static decimal Net(ZeusInventoryReceiptLine line)
    {
        var gross=line.Cantidad*line.PrecioUnitario;
        return Round(gross)-Round(gross*line.DescuentoPct/100);
    }
}
