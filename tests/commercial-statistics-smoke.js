const assert=require('node:assert/strict'),fs=require('node:fs'),vm=require('node:vm');
const {DOMParser}=require('@xmldom/xmldom'),node={addEventListener(){}};
const c={window:{createAccountingReportLookups:()=>({closeAll(){}})},document:{querySelector:()=>node},Date,Intl,paymentReportZip:files=>files};
vm.runInNewContext(fs.readFileSync('public/commercial-statistics.js','utf8'),c);vm.runInNewContext(fs.readFileSync('public/kardex-excel.js','utf8'),c);
const valores={unidadesCompra:20,compras:1000,unidadesVenta:3,ventas:390,costoVentas:180,unidadesDevolucion:2,utilidad:210,precioCompraSinIva:50,precioVentaSinIva:130,margen:53.8462,rentabilidad:116.6667};
const row={sucursalId:11,sucursalCodigo:'01',sucursal:'MONTELÍBANO',articuloId:1,referencia:'000123',producto:'=Moto <img src=x>',marca:'SUZUKI',tipoInventario:'MOTO',unidad:'UND',modalidad:'CREDITO',valores};
const data={desde:'2026-11-01',hasta:'2026-11-30',moneda:'COP',generadoEnUtc:'2026-12-01T17:00:00Z',resumen:valores,calidad:{ventasCostoCero:1,comprasNoIncluidas:0,devolucionesSinFactura:0,sinPuntoVenta:0},puntosVenta:[{sucursalId:11,codigo:'01',nombre:'MONTELÍBANO',valores,ventasContado:0,ventasCredito:390}],modalidades:[],filas:[row],totalFilas:1};
const scope={name:'MOTOCENTRO & ASOCIADOS',nit:'900060537-4',filters:'Punto: 01 · Modalidad: Crédito'};
const {exportModel,printHtml}=c.window.commercialStatisticsFormats,model=exportModel(data,scope),files=c.window.kardexExcel.workbook(model);
const xml=files['xl/worksheets/sheet1.xml'],doc=new DOMParser().parseFromString(xml,'application/xml'),cell=id=>Array.from(doc.getElementsByTagName('c')).find(n=>n.getAttribute('r')===id);
assert.equal(cell('A10').getAttribute('t'),'inlineStr');assert.equal(cell('C10').textContent,'000123');assert.equal(cell('D10').getElementsByTagName('f').length,0);
assert.equal(cell('N11').getElementsByTagName('v')[0].textContent,'390','Las devoluciones no netean ventas');assert.equal(cell('O11').getElementsByTagName('v')[0].textContent,'180');assert.equal(cell('P11').getElementsByTagName('v')[0].textContent,'210');assert.equal(cell('S11').getElementsByTagName('v')[0].textContent,'2');
assert.equal(cell('Q11').getElementsByTagName('f').length,0,'No sumar porcentajes de margen');assert.match(xml,/53,85 %/);assert.match(xml,/promedio ponderados|promedio|ponderados/);
const html=printHtml(data,scope);assert.match(html,/390,00/);assert.match(html,/53,85 %/);assert.match(html,/costo registrado en cero/);assert.doesNotMatch(html,/<img |<script>/);assert.match(html,/no descuentan ventas ni costo/);
const full={...data,filas:Array.from({length:61},()=>row),totalFilas:61};assert.equal(exportModel(full,scope).rows.length,61);assert.equal((printHtml(full,scope).match(/000123/g)||[]).length,61);
assert.doesNotThrow(()=>c.window.kardexExcel.workbook(exportModel({...data,filas:[]},scope)));
console.log('Estadístico: Excel numérico, ponderación, devoluciones separadas, totales sin sumar márgenes e impresión segura de todas las filas.');

async function checkReportFilters(){
  const nodes=new Map(),requests=[];
  const values={desde:'2026-12-01',hasta:'2026-12-07',sucursal:'',modalidad:'CONTADO',tipo:'',marca:'',q:''};
  const selected={};
  const select=key=>{
    if(!nodes.has(key))nodes.set(key,{
      listeners:{},dataset:{},addEventListener(name,callback){this.listeners[name]=callback;},
      querySelectorAll:()=>[],setAttribute(){}
    });
    return nodes.get(key);
  };
  const form=select('#commercialStatisticsForm');
  form.elements=Object.fromEntries(Object.keys(values).map(key=>[key,{get value(){return values[key];}}]));
  form.reportValidity=()=>true;
  vm.runInNewContext(fs.readFileSync('public/commercial-statistics.js','utf8'),{
    document:{querySelector:select},Date,Intl,URLSearchParams,AbortController,clearTimeout,
    state:{erpSession:{company:{id:3}}},
    window:{createAccountingReportLookups:()=>({closeAll(){},selected:key=>Boolean(selected[key]),value:key=>selected[key]??values[key]})},
    apiRequest:async path=>{requests.push(new URL(path,'https://nexo.test').searchParams);return {...data,pagina:1,totalPaginas:1};}
  });
  const submit=()=>form.listeners.submit({preventDefault(){}});
  submit();
  assert.deepEqual(Object.fromEntries(requests[0]),{desde:values.desde,hasta:values.hasta,modalidad:'CONTADO',pagina:'1'});
  Object.assign(values,{sucursal:'01 · Montelíbano',marca:'SUZUKI'});
  Object.assign(selected,{sucursal:'6',marca:'12'});
  submit();
  assert.equal(requests[1].get('sucursal'),'6');
  assert.equal(requests[1].get('marca'),'12');
  await Promise.resolve();
  assert.equal(select('#commercialStatisticsStatus').dataset.error,'false');
  console.log('Estadístico: Contado omite filtros vacíos y conserva los identificadores seleccionados.');
}
checkReportFilters().catch(error=>{console.error(error);process.exitCode=1;});
