using System.Xml.Linq;
using NexoERP.Api.Zeus;

internal static class NativeInventoryReceiptTransportTests
{
    internal static void Run(Action<bool,string> check)
    {
        var key=Guid.Parse("9d9d00a3-8e2c-41f9-a5de-59404adf615c");
        var line=new ZeusInventoryReceiptLine(1,"0000123","REF & ACCESORIO","015",null,null,2m,100.25m,0,19,false,false);
        var receipt=new ZeusInventoryReceiptSnapshot("servidor","Inventario","Contabilidad","12","00","oper",
            "Local","FA","COP","900000001","E123","ENT-E123",new DateOnly(2026,12,7),new DateOnly(2026,12,6),
            new DateOnly(2027,1,6),238.595m,"PLANTILLA",[line]);
        var article=new ZeusInventoryReceiptTransport.Article("UND","MOTOS","A","P");
        var marker=ZeusInventoryReceiptTransport.Marker(key);
        var xml=XElement.Parse(ZeusInventoryReceiptTransport.EntryXml(receipt,marker,"EFE","00",new Dictionary<string,ZeusInventoryReceiptTransport.Article>
            {{line.Codigo,article}}));
        var header=xml.Element("Cabecera")!;
        var product=xml.Element("Productos")!;
        check((string?)xml.Element("Op")=="I"&&(string?)header.Element("FacturaProveedor")=="E123"
            &&(string?)header.Element("Fecha")=="2026-12-07T00:00:00"&&(string?)header.Element("FechaFactura")=="2026-12-06T00:00:00"
            &&(string?)header.Element("Vencimiento")=="2027-01-06T00:00:00"&&(int?)header.Element("DiasCredito")==31
            &&(string?)header.Element("DatoExterno2")==marker&&marker.Length<=50
            &&(string?)header.Element("Moneda")=="EFE"&&(int?)header.Element("TasaCambio")==1,
            "La entrada usa el XML nativo, la moneda local y una referencia estable");
        check((string?)product.Element("CodigoArticulo")=="0000123"&&(string?)product.Element("CodigoBodega")=="015"
            &&(string?)product.Element("Presentacion")=="UND"&&(decimal?)product.Element("PrecioUnidad")==100.25m
            &&(string?)product.Element("Detalle")=="REF & ACCESORIO"&&(int?)product.Element("CodigoClasificacion")==0
            &&(string?)product.Element("CodigoLote")=="0"&&(string?)product.Element("CodigoUbicacion")=="",
            "La entrada conserva los códigos, la bodega y los importes sin formato local");
        var create=XElement.Parse(ZeusInventoryReceiptTransport.ArticleXml(line,article));
        check((string?)create.Element("Op")=="I"&&(string?)create.Element("Codigo")=="0000123"
            &&(string?)create.Element("Presentacion")=="UND"&&(string?)create.Element("Grupo")=="MOTOS"
            &&(string?)create.Element("Valorizacion")=="P"&&(string?)create.Element("Nombre")=="REF & ACCESORIO"
            &&(decimal?)create.Element("PorcentajeIva")==19m,
            "El alta crea la referencia nueva con los controles de la plantilla");
        ZeusInventoryReceiptTransport.Validate(key,receipt);
        var serialLine=line with{RequiereSerial=true,PresentacionNueva="MOD 2027 NEGRO",
            Series=["ABC12345678901234 MOTOR123456","DEF12345678901234 MOTOR-1234567"]};
        var serialReceipt=receipt with{Lineas=[serialLine]};
        var serialArticle=article with{Presentacion=serialLine.PresentacionNueva!,ExigeSerie=true};
        ZeusInventoryReceiptTransport.Validate(key,serialReceipt);
        var serialXml=XElement.Parse(ZeusInventoryReceiptTransport.EntryXml(serialReceipt,marker,"EFE","00",
            new Dictionary<string,ZeusInventoryReceiptTransport.Article>{{line.Codigo,serialArticle}}));
        var serialCreate=XElement.Parse(ZeusInventoryReceiptTransport.ArticleXml(serialLine,serialArticle));
        check((string?)serialXml.Element("Productos")?.Element("Serial")=="ABC12345678901234 MOTOR123456,DEF12345678901234 MOTOR-1234567"
            &&(string?)serialCreate.Element("Presentacion")=="MOD 2027 NEGRO"&&(int?)serialCreate.Element("ExigeSerie")==1,
            "Las motos usan un par chasis y motor por unidad y conservan la presentación al dar de alta");
        foreach(var invalid in new[]
        {
            receipt with { Lineas=[line with {RequiereSerial=true}] },
            receipt with { Lineas=[serialLine with {Series=["ABC12345678901234 MOTOR123456","ABC12345678901234 MOTOR123456"]}] },
            receipt with { Lineas=[serialLine with {Series=["ABC12345678901234 MOTOR123456","DEF12345678901234 MOTOR_1234567"]}] },
            receipt with { Lineas=[line with {RequiereLote=true}] },
            receipt with { Lineas=[line with {Cantidad=0.0000001m}] },
            receipt with { Moneda="USD" },
            receipt with { TotalComprobante=238.59m },
        })
        {
            try
            {
                ZeusInventoryReceiptTransport.Validate(key,invalid);
                throw new Exception("La entrada aceptó un dato que no se puede representar con el contrato disponible.");
            }
            catch(ArgumentException)
            {
                check(true,"El validador bloquea entradas no representables por el contrato nativo");
            }
        }
    }
}
