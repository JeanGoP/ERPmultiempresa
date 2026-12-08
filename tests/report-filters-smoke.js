const assert=require('node:assert/strict');
const fs=require('node:fs');
const vm=require('node:vm');

const dates={desde:'2026-12-01',hasta:'2026-12-07'};
const reports=[
  ['cash-report','cashReport',dates,['cuenta','centro'],{cuenta:'110501',centro:'__SIN_CENTRO__'}],
  ['bank-report','bankReport',dates,['banco','cuenta','centro'],{banco:'001',cuenta:'0000123'}],
  ['portfolio-collection-report','collectionsReport',dates,['cuenta','tercero','centro','fuente','movimiento','q'],{tercero:'001234',movimiento:'ABONO'},{terceroExacto:'true'}],
  ['inventory-consolidated','inventoryConsolidated',{},['bodega','marca','proveedor','tipo','q'],{bodega:'11',marca:'-1',proveedor:'-2'}],
  ['commercial-statistics','commercialStatistics',{...dates,modalidad:'CONTADO'},['sucursal','tipo','marca','q'],{sucursal:'6',marca:'12'}],
  ['sales-profitability-report','salesProfitability',{...dates,modalidad:'CONTADO',vista:'TODAS',margenMinimo:'10'},['sucursal','q'],{sucursal:'-1',margenMinimo:'0'}]
];
const emptyReport={
  ...dates,pagina:1,totalPaginas:1,tamanoPagina:50,generadoEnUtc:'2026-12-07T15:00:00Z',
  resumen:{movimientos:0,lineasSinDescuento:0,filas:0},calidad:{},cuentas:[],
  movimientos:[],fuentes:[],aplicaciones:[],bodegas:[],puntosVenta:[],filas:[]
};
const nextTick=()=>new Promise(resolve=>setImmediate(resolve));

async function verifyReport([file,prefix,defaults,optional,filters,flags={}]) {
  const nodes=new Map(),requests=[];
  const values={...defaults,...Object.fromEntries(optional.map(key=>[key,'']))};
  const chosen={};
  function select(key){
    if(!nodes.has(key))nodes.set(key,{
      listeners:{},dataset:{},addEventListener(name,callback){this.listeners[name]=callback;},
      querySelector:select,querySelectorAll:()=>[],setAttribute(){}
    });
    return nodes.get(key);
  }
  const form=select(`#${prefix}Form`);
  form.elements=Object.fromEntries(Object.keys(values).map(key=>[key,{
    get value(){return values[key];},
    selectedOptions:[{textContent:'Filtro de informe'}]
  }]));
  form.reportValidity=()=>true;
  const context={
    document:{querySelector:select},Date,Intl,URLSearchParams,AbortController,clearTimeout,
    state:{erpSession:{company:{id:3,name:'Nexo',nit:'123'}}},
    window:{},hasPermission:()=>true,
    apiRequest:path=>{
      const params=new URL(path,'https://nexo.test').searchParams;
      requests.push(Object.fromEntries(params));
      return params.has('exportar')?new Promise(()=>{}):Promise.resolve(emptyReport);
    }
  };
  vm.runInNewContext(fs.readFileSync('public/accounting-report-lookups.js','utf8'),context);
  context.window.createAccountingReportLookups=()=>({
    closeAll(){},selected:key=>Object.hasOwn(chosen,key),value:key=>chosen[key]??values[key]
  });
  vm.runInNewContext(fs.readFileSync(`public/${file}.js`,'utf8'),context);
  const submit=()=>form.listeners.submit({preventDefault(){}});
  submit();
  await nextTick();
  assert.deepEqual(requests[0],{...defaults,pagina:'1'},file);
  assert.equal(select(`#${prefix}Status`).dataset.error,'false',file);
  Object.assign(values,filters);
  Object.assign(chosen,filters);
  const expected={...defaults,...filters,...flags};
  submit();
  await nextTick();
  assert.deepEqual(requests[1],{...expected,pagina:'1'},file);
  select(`#${prefix}Excel`).listeners.click();
  assert.deepEqual(requests[2],{...expected,exportar:'true'},file);
}

Promise.all(reports.map(verifyReport)).then(()=>{
  console.log('Filtros de informes: envío sin vacíos al consultar y exportar, con códigos y valores explícitos conservados.');
}).catch(error=>{console.error(error);process.exitCode=1;});
