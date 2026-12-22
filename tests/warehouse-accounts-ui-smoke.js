const assert=require('node:assert/strict'),fs=require('node:fs'),vm=require('node:vm');
let dialog,calls=[],response={versionEmpresa:4,servidor:'SQL',baseDatos:'EMPRESA',configuracion:{version:0},cuentas:[{codigo:'1435',nombre:'Inventario <prueba>'}],cuentasClientes:[{codigo:'13050501',nombre:'Clientes nacionales'}],centrosCosto:[{codigo:'CC01',nombre:'Principal'}]};
function element(){return {disabled:false,events:{},classList:{add(){},remove(){}},addEventListener(n,f){this.events[n]=f;},remove(){this.removed=true;}};}
const context=vm.createContext({state:{erpSession:{company:{id:3,name:'Empresa'}}},zeusUI:{epoch:0},zeusEscape:v=>String(v??'').replaceAll('<','&lt;'),showMasterNotice(){},
  apiRequest:async(url,options)=>{calls.push({url,options});return response;},document:{body:{append(){}},createElement(tag){const e=element();if(tag==='dialog'){
    dialog=e;e.parts={'[data-close]':element(),'form':element(),'[type="submit"]':element(),'[role="status"]':element()};e.querySelector=k=>e.parts[k];e.showModal=()=>{};e.close=()=>e.remove();
  }return e;}}});
vm.runInContext(fs.readFileSync('public/warehouse-accounts.js','utf8'),context);
const fields=['inventario','ivaCompras','ivaVentas','ivaDevolucionVentas','ingreso','costoVenta','devolucionVenta'];
const form={reportValidity:()=>true,elements:{...Object.fromEntries(fields.map(k=>[k,{value:'1435'}])),carteraClientes:{value:'13050501'},centroCosto:{value:'CC01'}}};
const submit=()=>dialog.parts.form.events.submit({preventDefault(){},currentTarget:form});
async function verifyWarehouseSync(){
 const app=fs.readFileSync('public/app.js','utf8');
 for(const file of ['public/index.html','public/navigation.js'])assert.doesNotMatch(fs.readFileSync(file,'utf8'),/data-master-view="branches"/);
 assert.doesNotMatch(app,/masterEditingBranchId|master-data\/branches|name="sucursalId"|addMasterField\('Sucursal/);
 const requests=[],inventory='MAESTROS.INVENTARIO.ADMINISTRAR',security='SEGURIDAD.PERMISOS.ADMINISTRAR';
 const state={apiContext:null,erpSession:{company:{id:9}}};
 const catalog={estado:'DISPONIBLE',items:[
   {codigo:'01',nombre:'Principal',activa:true,bodegaId:10,sucursalId:20},
   {codigo:'02',nombre:'Cerrada',activa:false,bodegaId:11,sucursalId:21}
 ]};
 let oldApi=false;
 const ctx=vm.createContext({state,permissionCode:p=>p.codigo,apiRequest:async (url,options)=>{
   requests.push([url,options.method]);
   if(oldApi&&options.method==='POST')throw Object.assign(new Error('Sin API'),{status:404});
   return catalog;
 }});
 vm.runInContext(app.slice(app.indexOf('const warehouseSyncPermissions='),app.indexOf('async function refreshWarehouseCatalog')),ctx);
 const load=(session,code)=>ctx.companyWarehouseCatalog(session,[{codigo:code}]);
 const first=load(state.erpSession,inventory),second=load(state.erpSession,inventory);
 assert.equal(first,second,'Aperturas simultáneas comparten la sincronización');
 const synced=await first;
 assert.deepEqual(requests,[['/api/v1/companies/9/inventory/warehouse-catalog/sync','POST']]);
 ctx.setWarehouseCatalog(state.apiContext={},synced);
 assert.deepEqual(Array.from(state.apiContext.warehouses,w=>w.bodegaId),[10]);
 await load(state.erpSession,inventory);
 assert.deepEqual(requests.at(-1),['/api/v1/companies/9/inventory/warehouse-catalog','GET'],'Recargar maestros no repite la sincronización');
 state.apiContext=null;
 await load({company:{id:8}},security);
 await load({company:{id:7},superAdmin:true});
 await load({company:{id:6}},'VENTAS.FACTURA.CONTABILIZAR');
 assert.deepEqual(requests.slice(-3),[
   ['/api/v1/companies/8/inventory/warehouse-catalog/sync','POST'],
   ['/api/v1/companies/7/inventory/warehouse-catalog/sync','POST'],
   ['/api/v1/companies/6/inventory/warehouse-catalog','GET']
 ]);
 oldApi=true;
 const pending=await load({company:{id:5}},inventory);
 assert.match(pending.syncError,/Actualiza la API/);
 assert.equal(requests.at(-1)[1],'GET','Una API anterior mantiene disponible la consulta');
}
(async()=>{
 await verifyWarehouseSync();
 const button=context.warehouseAccountsButton({id:7,code:'01',name:'Principal'});await button.events.click();
 assert.equal(calls.length,1);assert.equal(calls[0].options,undefined);assert.match(calls[0].url,/companies\/3\/zeus\/warehouses\/7\/accounts$/);
 for(const key of fields)assert.ok(dialog.innerHTML.includes(`name="${key}"`));
 assert.match(dialog.innerHTML,/Inventario &lt;prueba>/);assert.match(dialog.innerHTML,/EMPRESA/);
 assert.match(dialog.innerHTML,/name="carteraClientes"/);assert.match(dialog.innerHTML,/13050501/);
 assert.match(dialog.innerHTML,/name="centroCosto"/);assert.match(dialog.innerHTML,/CC01/);
 form.elements.inventario.value='999';await submit();assert.equal(calls.length,1,'Rechaza cuentas fuera del catálogo');
 form.elements.inventario.value='1435';form.elements.carteraClientes.value='13059999';await submit();assert.equal(calls.length,1,'Rechaza cuentas de cliente fuera del catálogo');
 form.elements.carteraClientes.value='13050501';await submit();assert.equal(calls[1].options.method,'PUT');
 const payload=JSON.parse(calls[1].options.body);assert.equal(payload.versionEmpresa,4);assert.equal(payload.version,0);assert.equal(Object.keys(payload.cuentas).length,9);assert.equal(payload.cuentas.carteraClientes,'13050501');assert.equal(payload.cuentas.centroCosto,'CC01');
 await submit();assert.equal(calls.length,2,'No guarda dos veces con la misma versión');
 await button.events.click();context.state.erpSession.company.id=24;const before=calls.length;await submit();assert.equal(calls.length,before,'No guarda si cambia la empresa');
 context.state.erpSession.company.id=3;response.configuracion={version:2,servidor:'OTRO',baseDatos:'OTRA',cuentas:{inventario:'1435'}};
 await button.events.click();assert.match(dialog.innerHTML,/Cambió la conexión contable/);assert.doesNotMatch(dialog.innerHTML,/value="1435"[^>]*><\/label>/,'Destino distinto no preselecciona cuentas');
 console.log('Bodegas UI: siete cuentas, consulta sin escritura, validación, versión, aislamiento y cambio de destino correctos.');
})().catch(e=>{console.error(e);process.exitCode=1;});
