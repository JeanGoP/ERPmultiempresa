const fs=require('node:fs'),vm=require('node:vm'),assert=require('node:assert/strict');
class Node{constructor(tag){this.tag=tag;this.children=[];this.events={};this.value='';this.checked=false;this.isConnected=true;}append(...items){this.children.push(...items);}setAttribute(){}addEventListener(name,fn){this.events[name]=fn;}}
let token='one',calls=[],reply;
const context=vm.createContext({document:{createElement:t=>new Node(t),createTextNode:t=>t},state:{erpSession:{superAdmin:true}},apiToken:()=>token,apiRequest:(path,options)=>{calls.push({path,options});return new Promise(r=>reply=r);}});
vm.runInContext(fs.readFileSync('public/company-zeus.js','utf8'),context);
function fields(record){
  const form=new Node('form'),helper=context.companyZeusFields(form,record,token),section=form.children[0];
  const [,enableLabel,grid,,actions,message]=section.children;
  const inputs=Object.fromEntries(grid.children.slice(0,6).map(({children:[caption,input]})=>[caption.textContent,input]));
  return {form,helper,section,enable:enableLabel.children[0],inputs,testAccounting:actions.children[0],testInventory:actions.children[1],message};
}
const inventoryLabel='Base de datos de inventario (opcional)';
(async()=>{
  const fresh=fields(null);assert.equal(fresh.helper.read(),null);
  fresh.enable.checked=true;fresh.enable.onchange();
  const values={'Servidor SQL':'sql-server','Base de datos contable':'CONTABILIDAD_TEST','Usuario SQL de conexión':'login-sql','Contraseña SQL':'secret-not-persisted','Usuario contable':'usuario-contable'};
  for(const [label,value] of Object.entries(values))fresh.inputs[label].value=value;
  assert.equal(fresh.testInventory.disabled,true);assert.equal(fresh.inputs[inventoryLabel].required,false);
  const payload=fresh.helper.read();assert.equal(payload.usuarioSql,'login-sql');assert.equal(payload.usuarioContable,'usuario-contable');assert.equal(payload.password,'secret-not-persisted');assert.equal(payload.baseDatosInventario,'');
  const accounting=fresh.testAccounting.onclick();assert.match(calls.at(-1).path,/\/0\/zeus-connection\/test$/);reply({contratoDisponible:true,baseDatos:'CONTABILIDAD_TEST'});await accounting;
  fresh.inputs[inventoryLabel].value='  INVENTARIO_TEST  ';fresh.section.events.input();
  assert.equal(fresh.testInventory.disabled,false);
  const inventory=fresh.testInventory.onclick();assert.match(calls.at(-1).path,/\/0\/zeus-connection\/test\?destino=inventario$/);
  const inventoryPayload=JSON.parse(calls.at(-1).options.body);
  assert.equal(inventoryPayload.baseDatosInventario,'INVENTARIO_TEST');assert.equal(inventoryPayload.baseDatos,'CONTABILIDAD_TEST');
  assert.equal(fresh.testAccounting.disabled,true);assert.throws(()=>fresh.helper.read(),/termine la prueba/);
  reply({conectado:true,baseDatos:'INVENTARIO_TEST',catalogoDisponible:true,entradaMercanciaDisponible:true,altaArticuloDisponible:true});await inventory;
  assert.match(fresh.message.textContent,/Conexión de inventario correcta a INVENTARIO_TEST.*Acceso de lectura a Articulo confirmado/);
  assert.match(fresh.message.textContent,/Permiso de ejecución del procedimiento de entrada de mercancía confirmado/);
  assert.match(fresh.message.textContent,/Permiso de ejecución del procedimiento de alta de artículos confirmado/);
  fresh.helper.clear();assert.equal(fresh.inputs['Contraseña SQL'].value,'');
  const edit=fields({id:3});reply({servidor:'host',baseDatos:'base',baseDatosInventario:'stock',usuarioSql:'sql',usuarioContable:'contable',tienePassword:true,version:2,versionConfiguracion:7,origen:'MAESTRO'});await Promise.resolve();
  assert.equal(edit.inputs['Contraseña SQL'].value,'');assert.equal(edit.inputs[inventoryLabel].value,'stock');assert.equal(edit.helper.read(),null);
  const savedInventory=edit.testInventory.onclick();assert.equal(JSON.parse(calls.at(-1).options.body).password,null);
  reply({conectado:true,baseDatos:'base'});await savedInventory;
  assert.match(edit.message.textContent,/No se pudo confirmar/);
  const missingProcedure=edit.testInventory.onclick();reply({conectado:true,baseDatos:'stock',catalogoDisponible:true,entradaMercanciaDisponible:false,altaArticuloDisponible:false});await missingProcedure;
  assert.match(edit.message.textContent,/Acceso de lectura a Articulo confirmado.*permiso para ejecutarlo/);
  assert.match(edit.message.textContent,/Para crear artículos, revisa que exista el procedimiento de alta/);
  edit.inputs[inventoryLabel].value='';edit.section.events.input();const changed=edit.helper.read();
  assert.equal(edit.testInventory.disabled,true);assert.equal(changed.baseDatosInventario,'');assert.equal(changed.password,null);assert.equal(changed.version,2);assert.equal(changed.versionConfiguracion,7);
  const stale=fields({id:4});token='two';reply({servidor:'DO_NOT_SHOW',baseDatosInventario:'DO_NOT_SHOW',origen:'MAESTRO'});await Promise.resolve();
  assert.equal(stale.inputs['Servidor SQL'].value,'');assert.equal(stale.inputs[inventoryLabel].value,'');
  const ui=fs.readFileSync('public/zeus.js','utf8');assert.doesNotMatch(ui,/zeusField\('Servidor SQL'|zeusField\('Base contable de Zeus'|zeusField\('Usuario de Zeus'/);
  console.log('Conexiones SQL: bases separadas, inventario opcional, pruebas independientes y contraseña protegida verificadas.');
})().catch(e=>{console.error(e);process.exitCode=1;});
