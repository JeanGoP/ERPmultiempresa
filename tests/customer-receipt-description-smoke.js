const assert=require('node:assert/strict');
const fs=require('node:fs');
const path=require('node:path');
const vm=require('node:vm');

const source=fs.readFileSync(path.join(__dirname,'../public/customer-documents.js'),'utf8');
const helpers=source.slice(source.indexOf('  const productItems='),source.indexOf('  const portfolioOptions='));
const receipt=source.slice(source.indexOf('  function syncReceiptConcept()'),source.indexOf('  function renderAllocations()'));
assert.ok(helpers.startsWith('  const productItems='));
assert.ok(receipt.startsWith('  function syncReceiptConcept()'));

const form={elements:{concepto:{value:''},tipo:{value:'CARTERA'}}};
const moto={id:7,numero:'FV-7',cuotaId:101,numeroCuota:1,tipoCuota:'ORDINARIA',vence:'2026-11-03',saldo:500000,
  claseCartera:'MOTO',articulos:[{nombre:'MOTOCICLETA PRUEBA',cantidad:1,unidades:[{chasis:'CH-123',vin:'VIN-789'}]}]};
const next={...moto,cuotaId:102,numeroCuota:2,tipoCuota:'EXTRA',vence:'2026-12-03'};
const context={mode:'receipt',automaticReceiptConcept:'',applications:[{facturaVentaId:7,facturaVentaCuotaId:101,valor:500000}],zeusApplications:[],
  options:{facturas:[moto,next]},$:()=>form,esc:value=>String(value??''),money:value=>String(value),amount:value=>String(value),portfolioLabel:value=>value};
vm.createContext(context);
vm.runInContext(helpers+receipt,context);
context.syncReceiptConcept();
assert.match(form.elements.concepto.value,/cuota 1 \(2026-11-03\) factura FV-7/);
assert.match(form.elements.concepto.value,/MOTOCICLETA PRUEBA.*Chasis CH-123/);
assert.ok(form.elements.concepto.value.length<=300);
const motoRow=context.receiptDueRow(moto,0,()=>null,new Set(['7:101']));
assert.match(motoRow,/Chasis CH-123 · VIN VIN-789/);
assert.doesNotMatch(motoRow,/Ver productos \(1\)/);
assert.doesNotMatch(motoRow,/data-product-list="0" hidden/);

context.applications.push({facturaVentaId:7,facturaVentaCuotaId:102,valor:500000});
context.syncReceiptConcept();
assert.match(form.elements.concepto.value,/cuota 1.*cuota extra 2/s);
assert.match(form.elements.concepto.value,/2026-12-03/);
form.elements.concepto.value='Descripción pactada con el cliente';
context.syncReceiptConcept();
assert.equal(form.elements.concepto.value,'Descripción pactada con el cliente');
form.elements.concepto.value='';context.applications=[];
context.zeusApplications=[{facturaVentaId:0,valor:100,obligacionZeus:{numero:'0000000086',vencimiento:'2026/09/05'}}];
context.syncReceiptConcept();assert.match(form.elements.concepto.value,/factura histórica 0000000086/);

const electro={id:8,numero:'FV-8',cuotaId:201,numeroCuota:1,tipoCuota:'ORDINARIA',vence:'2026-11-20',saldo:800000,
  claseCartera:'OTROS',articulos:[{nombre:'Nevera',cantidad:1,unidades:[]},{nombre:'Lavadora',cantidad:1,unidades:[]}]};
const electroRow=context.receiptDueRow(electro,1,()=>null,new Set(['8:201']));
assert.match(electroRow,/Ver productos \(2\)/);
assert.match(electroRow,/Nevera/);
assert.match(electroRow,/Lavadora/);
const first={...electro,id:9,cuotaId:301,vence:'2026-10-01',fecha:'2026-09-01',zeusEstado:'CONTABILIZADO',saldo:100};
const later={...moto,id:10,cuotaId:401,vence:'2026-11-01',fecha:'2026-09-01',zeusEstado:'CONTABILIZADO',saldo:100};
let order=context.receiptEligibility([later,first],[],true,'2026-10-26');
assert.deepEqual([...order.eligible],['9:301']);
order=context.receiptEligibility([later,first],[{facturaVentaId:9,facturaVentaCuotaId:301,valor:100}],true,'2026-10-26');
assert.deepEqual([...order.eligible],['9:301','10:401']);
order=context.receiptEligibility([later,first],[],false,'2026-10-26');
assert.deepEqual([...order.eligible],['9:301','10:401']);
order=context.receiptEligibility([later,first],[{facturaVentaId:10,facturaVentaCuotaId:401,valor:100}],true,'2026-10-26');
assert.equal(order.applications.length,0);
order=context.receiptEligibility([later,first],[],true,'2026-08-31');
assert.equal(order.eligible.size,0);
const totalsSource=source.slice(source.indexOf('  function lateInterestSuggestion()'),source.indexOf('  async function submitReceipt('));
const totalForm={elements:{tipo:{value:'CARTERA'},fechaContable:{value:'2026-10-26'},interesMora:{value:'0',dataset:{edited:'yes'}},ingresoRetencionMoto:{value:'0'},descuentoProntoPago:{value:'20'},total:{value:''}}};
const nodes={'[data-document]':totalForm,'[data-late-rate]':{},'[data-late-suggested]':{},'[data-summary]':{}};
const totalsContext={mode:'receipt',applications:[{facturaVentaId:9,facturaVentaCuotaId:301,valor:200}],zeusApplications:[],options:{moraMensualPct:0,facturas:[]},$:selector=>nodes[selector],money:value=>String(value),amount:value=>String(value),parseAmount:value=>Number(String(value||'0').replaceAll('.','').replace(',','.'))};
vm.createContext(totalsContext);vm.runInContext(totalsSource,totalsContext);
totalsContext.summary();assert.equal(totalForm.elements.total.value,'180');assert.match(nodes['[data-summary]'].textContent,/Descuento 20/);
totalForm.elements.interesMora.value='5';totalForm.elements.ingresoRetencionMoto.value='10';totalsContext.summary();assert.equal(totalForm.elements.total.value,'195');
totalForm.elements.tipo.value='NORMAL';totalForm.elements.total.value='975000';totalForm.elements.retencionClienteValor={value:'25000'};totalForm.elements.cuentaRetencionCliente={required:false};nodes['[data-normal-withholding-summary]']={};
totalsContext.summary();assert.equal(totalForm.elements.cuentaRetencionCliente.required,true);assert.match(nodes['[data-normal-withholding-summary]'].textContent,/Pago registrado: 1000000/);
console.log('Recibos de caja: descripción, artículos, chasis/VIN y ambos modos de orden de cobro correctos.');
