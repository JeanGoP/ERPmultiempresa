/* Datos sintéticos exclusivos para verificar el reporte semanal. */
module.exports=function weeklyFixture(overrides={}){
  const filas=[];
  const put=(indicador,grupo,semana,valor,puntoId=11,dimension=null,origen='NEXO')=>filas.push({indicador,grupo,semana,valor,puntoId,dimension,origen});
  for(const [group,multiplier] of [['MOTO',1],['ELECTRO',2]])for(const [week,m] of [[1,1],[2,2]]){
    put('VENTAS_UNIDADES',group,week,m*multiplier,11,'CONTADO');put('VENTAS_UNIDADES',group,week,m*multiplier,12,'CREDITO');
    put('VENTAS_SIN_IVA',group,week,1000*m*multiplier,11,'CONTADO');put('VENTAS_SIN_IVA',group,week,2000*m*multiplier,12,'CREDITO');
    put('VENTAS_CON_IVA',group,week,1190*m*multiplier,11,'CONTADO');put('VENTAS_CON_IVA',group,week,2380*m*multiplier,12,'CREDITO');
    put('COMPRAS_UNIDADES',group,week,5*m*multiplier);put('COMPRAS_SIN_IVA',group,week,500*m*multiplier);
    put('DEVOLUCIONES_VENTA_UNIDADES',group,week,m);put('REVERSOS_VENTA_UNIDADES',group,week,0);
    put('RECAUDO',group,week,100*m*multiplier,11,'0101','ZEUS_CARTERA');put('RECAUDO',group,week,200*m*multiplier,12,'0102','ZEUS_CARTERA');
  }
  for(const group of ['MOTO','ELECTRO']){put('INVENTARIO_UNIDADES',group,0,9);put('INVENTARIO_COSTO',group,0,50000);put('CARTERA_INICIAL',group,0,10000,11,'0101','ZEUS_CARTERA');put('CARTERA_INICIAL',group,0,20000,12,'0102','ZEUS_CARTERA');}
  put('VENTAS_UNIDADES','SIN_CLASIFICAR',1,3,null);put('INVENTARIO_UNIDADES','SIN_CLASIFICAR',0,7,null);put('INVENTARIO_COSTO','SIN_CLASIFICAR',0,777,null);
  put('CAJA','CAJA PRINCIPAL',1,12500,null,'110505001','ZEUS_TESORERIA');put('CAJA','CAJA PRINCIPAL',2,9000,null,'110505001','ZEUS_TESORERIA');put('CAJA','CAJA PRINCIPAL',0,9000,null,'110505001','ZEUS_TESORERIA');
  put('BANCOS','BANCO DE PRUEBA',1,55000,null,'111005001','ZEUS_TESORERIA');put('BANCOS','BANCO DE PRUEBA',2,65000,null,'111005001','ZEUS_TESORERIA');put('BANCOS','BANCO DE PRUEBA',0,65000,null,'111005001','ZEUS_TESORERIA');
  put('PAGOS_PROVEEDOR','Proveedor <img src=x>',1,234.56,null,'P:000123','ZEUS_PROVEEDORES');put('PAGOS_PROVEEDOR','Proveedor <img src=x>',2,100,null,'P:000123','ZEUS_PROVEEDORES');
  return {mes:'2026-09',corte:'2026-09-12',domingos:false,moneda:'COP',semanas:[{numero:1,desde:'2026-09-01',hasta:'2026-09-05'},{numero:2,desde:'2026-09-07',hasta:'2026-09-12'}],puntos:[{id:11,codigo:'01',nombre:'PUNTO NORTE'},{id:12,codigo:'02',nombre:'PUNTO SUR'}],fuentes:['NEXO','ZEUS_PROVEEDORES','ZEUS_TESORERIA','ZEUS_CARTERA'].map(origen=>({origen,disponible:true,mensaje:''})).concat([{origen:'POSVENTA',disponible:false,mensaje:'Pendiente integración de posventa'},{origen:'SIGA',disponible:false,mensaje:'Pendiente integración de garantías'}]),filas,proveedores:[{clave:'P:000123',codigo:'000123',nit:'',nombre:'Proveedor <img src=x>',grupo:'MOTO',saldo:1500,vencido:100,vencimiento:'2026-09-18',porVencer:400,saldoSinVencimiento:25}],metas:[{indicador:'VENTAS_MOTO_UNIDADES',puntoId:null,semana:0,valor:10},{indicador:'VENTAS_ELECTRO_CON_IVA',puntoId:11,semana:0,valor:10000},{indicador:'RECAUDO_MOTO',puntoId:11,semana:1,valor:500},{indicador:'VENTAS_MOTO_UNIDADES',puntoId:null,semana:5,valor:9}],capturas:[{indicador:'REPUESTOS_SIN_IVA',puntoId:null,semana:0,valor:1000},{indicador:'ACEITES_SIN_IVA',puntoId:null,semana:0,valor:200},{indicador:'MANO_OBRA',puntoId:null,semana:0,valor:300},{indicador:'GARANTIAS',puntoId:null,semana:0,valor:0},{indicador:'REPUESTOS_SIN_IVA',puntoId:null,semana:1,valor:400},{indicador:'REPUESTOS_SIN_IVA',puntoId:null,semana:2,valor:600}],centros:[{codigo:'0101',puntoId:11}],cuentasCartera:[{prefijo:'1305',grupo:'MOTO'}],gruposProveedor:[],advertencias:['Domingos excluidos del movimiento semanal.'],version:4,...overrides};
};
