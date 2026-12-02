const assert=require('node:assert/strict');
const fs=require('node:fs');
const vm=require('node:vm');
const {DOMParser}=require('@xmldom/xmldom');
const node={addEventListener(){}};
const context={window:{},document:{querySelector:()=>node},Date,Intl,paymentReportZip:files=>files};
vm.runInNewContext(fs.readFileSync('public/cash-report.js','utf8'),context);
vm.runInNewContext(fs.readFileSync('public/kardex-excel.js','utf8'),context);
const movement={fecha:'2026-11-01',fuente:'09',documento:'0000000012',cuenta:'110505001',nombreCuenta:'Caja <principal>',
  nit:'001234',tercero:'=Persona & compañía',descripcion:'<script>alert(1)</script>',referencia:'R-1',centroCosto:'01',unidadNegocio:'Local',usuario:'CAJERO',ingreso:200,egreso:0,saldo:1200};
const data={desde:'2026-11-01',hasta:'2026-11-30',generadoEnUtc:'2026-11-26T15:00:00Z',
  resumen:{saldoInicial:1000,ingresos:200,egresos:0,saldoFinal:1200,movimientos:1},
  cuentas:[{cuenta:'110505001',nombre:'Caja <principal>',saldoInicial:1000,ingresos:200,egresos:0,saldoFinal:1200}],movimientos:[movement]};
const scope={name:'EMPRESA & ASOCIADOS',nit:'900123456-7',cash:'110505001 · Caja <principal>',center:'01 · Principal'};
const model=context.window.cashReportFormats.exportModel(data,scope);
assert.equal(model.rows.length,3);
assert.equal(model.rows[0][1],'SALDO INICIAL');assert.equal(model.rows[0][15],1000);
assert.equal(model.rows[1][3],'0000000012');assert.equal(model.rows[1][6],'001234');
assert.equal(model.rows[2][1],'SALDO FINAL');assert.equal(model.rows[2][15],1200);
const files=context.window.kardexExcel.workbook(model);
const xml=files['xl/worksheets/sheet1.xml'];
const document=new DOMParser().parseFromString(xml,'application/xml');
const cell=reference=>Array.from(document.getElementsByTagName('c')).find(node=>node.getAttribute('r')===reference);
assert.equal(cell('D11').getAttribute('t'),'inlineStr');assert.equal(cell('D11').textContent,'0000000012');
assert.equal(cell('G11').textContent,'001234');assert.equal(cell('P10').textContent,'1000');assert.equal(cell('P12').textContent,'1200');
assert.equal(cell('N13').getElementsByTagName('v')[0].textContent,'200');
assert.equal(cell('P13').getElementsByTagName('f').length,0,'No sumar saldos acumulados');
assert.equal(cell('H11').getElementsByTagName('f').length,0,'Nombre de tercero no debe convertirse en fórmula');
assert.doesNotMatch(xml,/Todas las bodegas/);assert.match(xml,/NEXO ERP/);assert.doesNotMatch(xml,/zeus/i);
assert.match(xml,/Caja &lt;principal&gt;/);assert.match(xml,/&lt;script&gt;/);
const html=context.window.cashReportFormats.printHtml(data,scope);
assert.match(html,/1 movimientos de caja/);assert.match(html,/0000000012/);assert.match(html,/1\.200,00/);
assert.doesNotMatch(html,/<script>|zeus/i);assert.match(html,/&lt;script&gt;/);
const empty=context.window.cashReportFormats.exportModel({...data,movimientos:[],resumen:{...data.resumen,movimientos:0}},scope);
assert.equal(empty.rows.length,2,'Un período sin movimientos debe conservar su saldo');
assert.doesNotThrow(()=>context.window.kardexExcel.workbook(empty));
const all={...data,movimientos:Array.from({length:61},(_,i)=>({...movement,documento:String(i).padStart(10,'0')})),resumen:{...data.resumen,movimientos:61}};
assert.equal(context.window.cashReportFormats.exportModel(all,scope).rows.length,63,'Exportar todo el resultado, no sólo una página');
console.log('Caja: Excel numérico, saldos, documentos, seguridad de texto e impresión completa correctos.');
