const assert=require('node:assert/strict');
const fs=require('node:fs'),vm=require('node:vm');
const {DOMParser}=require('@xmldom/xmldom');
const node={addEventListener(){}};
const context={
  window:{createAccountingReportLookups:(_form,sources)=>{context.catalogSources=sources;return {closeAll(){}};}},
  document:{querySelector:()=>node},Date,Intl,paymentReportZip:files=>files
};
vm.runInNewContext(fs.readFileSync('public/inventory-consolidated.js','utf8'),context);
vm.runInNewContext(fs.readFileSync('public/kardex-excel.js','utf8'),context);
const row={bodegaId:1,bodegaCodigo:'01',bodega:'MONTELÍBANO',articuloId:1,referencia:'000123',tipoInventario:'MOTO',marca:'SUZUKI',producto:'=Moto <img src=x>',proveedorId:10,proveedorNit:'00123456',proveedor:'Proveedor & Compañía',estadoOrigen:'IDENTIFICADO',existencia:2.5,valor:15000000.12};
const data={generadoEnUtc:'2026-12-01T17:00:00Z',resumen:{referencias:1,bodegas:1,existencia:2.5,valor:row.valor,filas:1},calidad:{sinTipo:2,sinMarca:3,origenPorRevisar:1},bodegas:[{bodegaId:1,codigo:'01',nombre:'MONTELÍBANO',existencia:2.5,valor:row.valor,referencias:1}],filas:[row]};
const scope={name:'MOTOCENTRO & ASOCIADOS',nit:'900060537-4',filters:'Bodega: 01 · Tipo: Motos · Marca: SUZUKI · Proveedor: 00123456'};
const {exportModel,printHtml}=context.window.inventoryConsolidatedFormats;
const model=exportModel(data,scope),files=context.window.kardexExcel.workbook(model),xml=files['xl/worksheets/sheet1.xml'];
const doc=new DOMParser().parseFromString(xml,'application/xml'),cell=id=>Array.from(doc.getElementsByTagName('c')).find(n=>n.getAttribute('r')===id);
assert.equal(cell('A10').getAttribute('t'),'inlineStr');assert.equal(cell('A10').textContent,'01');assert.equal(cell('C10').textContent,'000123');assert.equal(cell('G10').textContent,'00123456');
assert.equal(cell('F10').getElementsByTagName('f').length,0);assert.equal(cell('J10').getElementsByTagName('v')[0].textContent,'2.5');assert.equal(cell('K11').getElementsByTagName('v')[0].textContent,String(row.valor));
assert.match(xml,/sin tipo de inventario/);assert.match(xml,/Valoración actual/);assert.match(xml,/SUZUKI/);
const html=printHtml(data,scope);assert.match(html,/15\.000\.000,12/);assert.match(html,/Resumen por bodega/);assert.match(html,/sin marca/);assert.doesNotMatch(html,/<img |<script>/);assert.match(html,/Proveedor &amp; Compañía/);
const all={...data,filas:Array.from({length:61},()=>row)};assert.equal(exportModel(all,scope).rows.length,61);assert.equal((printHtml(all,scope).match(/000123/g)||[]).length,61);
assert.doesNotThrow(()=>context.window.kardexExcel.workbook(exportModel({...data,filas:[]},scope)));

async function verifyWarehouseCatalog(){
  const app=fs.readFileSync('public/app.js','utf8');
  const sales=fs.readFileSync('public/customer-documents.js','utf8');
  vm.runInNewContext(app.slice(app.indexOf('async function loadWarehouseCatalog'),app.indexOf('async function refreshWarehouseCatalog')),context);
  vm.runInNewContext(app.slice(app.indexOf('function foldSupplierSearch'),app.indexOf('function manualSupplierNit')),context);
  vm.runInNewContext(sales.slice(sales.indexOf('async function invoiceOptions'),sales.indexOf('async function create()')),context);
  context.company=3;
  context.endpoint=()=>'/sales-invoices';
  const warehouseRows=[
    {bodegaId:11,sucursalId:1,codigo:'01',nombre:'MONTELÍBANO',activa:true},
    {bodegaId:null,codigo:'02',nombre:'MONTELÍBANO SIN VÍNCULO',activa:true},
    {bodegaId:13,sucursalId:1,codigo:'03',nombre:'MONTELÍBANO INACTIVA',activa:false},
    {bodegaId:14,codigo:'04',nombre:'MONTELÍBANO SIN SUCURSAL',activa:true}
  ];
  const saleOptions={
    bodegas:[{id:11,codigo:'L',nombre:'LOCAL',centroCosto:'0101'},{id:13},{id:14}],
    articulos:[{id:31,bodegaId:11,bodega:'LOCAL'},{id:32,bodegaId:14}],
    seriales:[{id:51,bodegaId:11},{id:52,bodegaId:13}]
  };
  context.apiRequest=async url=>url.endsWith('/options')?saleOptions:{estado:'DISPONIBLE',items:warehouseRows};
  const matches=await context.catalogSources.bodega(3,'montelibano');
  assert.equal(matches.items.length,1);
  assert.equal(matches.items[0].valor,11);
  const invoice=await context.invoiceOptions();
  assert.equal(invoice.bodegas.length,1);
  assert.equal(invoice.bodegas[0].nombre,'MONTELÍBANO');
  assert.equal(invoice.bodegas[0].centroCosto,'0101');
  assert.equal(invoice.articulos.length,1);
  assert.equal(invoice.articulos[0].bodega,'MONTELÍBANO');
  assert.equal(invoice.seriales.length,1);

  context.apiRequest=async url=>{
    if(url.endsWith('/options'))return saleOptions;
    throw new Error('Conexión interrumpida');
  };
  assert.equal((await context.invoiceOptions()).bodegas.length,0);
  await assert.rejects(()=>context.catalogSources.bodega(3,'montelibano'),/Revisa la conexión/);
}

verifyWarehouseCatalog().then(()=>{
  console.log('Inventario consolidado: impresión, Excel, filtros y catálogo exclusivo de bodegas con vínculo activo en inventario conectado.');
}).catch(error=>{console.error(error);process.exitCode=1;});
