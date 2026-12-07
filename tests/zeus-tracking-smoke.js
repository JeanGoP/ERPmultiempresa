const fs=require('node:fs'),vm=require('node:vm'),assert=require('node:assert/strict');
const source=fs.readFileSync('public/zeus.js','utf8');
const ctx=vm.createContext({zeusAdmin:()=>true,hasPermission:()=>true});
vm.runInContext(source.slice(source.indexOf('function zeusTrackTransfers('),source.indexOf('function zeusScope(')),ctx);
vm.runInContext(source.slice(source.indexOf('function zeusJobActions('),source.indexOf('function zeusField(')),ctx);
const job={tipoDocumento:'EGRESO',origenId:7,estado:'RECHAZADO'};
assert.match(ctx.zeusJobActions(job),/data-zeus-payment="7".*data-payment-action="retry"/);
assert.match(ctx.zeusJobActions({...job,estado:'INCIERTO'}),/data-payment-action="reconcile"/);
for(const estado of ['PENDIENTE','ENVIANDO','CONTABILIZADO'])assert.equal(ctx.zeusJobActions({...job,estado}),'');
assert.match(ctx.zeusJobActions({tipoDocumento:'ENTRADA_MERCANCIA',origenId:7,estado:'SIN_PREPARAR'}),/data-zeus-send-receipt="7"/);
assert.match(ctx.zeusJobActions({tipoDocumento:'ENTRADA_MERCANCIA',origenId:7,zeusEnvioId:19,estado:'INCIERTO'}),/data-zeus-reconcile="19"/);
const transfer={tipoDocumento:'TRASLADO',origenId:31,estado:'REQUIERE_REVISION'};
assert.match(ctx.zeusJobActions(transfer),/data-zeus-transfer="31".*data-transfer-action="retry"/);
assert.match(ctx.zeusJobActions({...transfer,estado:'INCIERTO'}),/data-transfer-action="reconcile"/);
for(const estado of ['PENDIENTE','ENVIANDO','CONTABILIZADO'])assert.equal(ctx.zeusJobActions({...transfer,estado}),'');
ctx.hasPermission=()=>false;assert.equal(ctx.zeusJobActions(job),'');
ctx.zeusAdmin=()=>false;assert.equal(ctx.zeusJobActions({...job,estado:'INCIERTO'}),'');
assert.equal(ctx.zeusJobActions(transfer),'');
ctx.hasPermission=code=>code==='INVENTARIO.TRASLADO.RECIBIR';
assert.match(ctx.zeusJobActions({...transfer,estado:'RECHAZADO'}),/data-transfer-action="retry"/);
assert.equal(ctx.zeusJobActions({...transfer,estado:'INCIERTO'}),'');
assert.match(source,/pendientes=\$\{zeusUI.tab==='prepare'\}/);
assert.doesNotMatch(source,/else if\(zeusUI.tab==='prepare'\)/,'Pendientes usa seguimiento común filtrado en servidor');
assert.match(source,/data-zeus-tab="articles">Envíos de artículos/);
assert.match(source,/maxlength="100".*zeusUI\.articleQuery/);
assert.match(source,/await zeusLoadArticlePostings\(scope,1\)/);
assert.equal(ctx.zeusTrackArticles(),false);
ctx.hasPermission=code=>code==='COMPRAS.DOCUMENTO.CREAR';
assert.equal(ctx.zeusTrackArticles(),true);

const results={innerHTML:''},pageLabel={},previous={},next={};
const nodes={'#zeusArticlePostings':results,'#zeusArticlesPage':pageLabel,'[data-zeus="articles-previous"]':previous,'[data-zeus="articles-next"]':next};
const notices=[],requests=[];
let company='3',response;
Object.assign(ctx,{
  URLSearchParams,
  zeusUI:{tab:'articles',articleQuery:'R&5',articlePage:1},
  zeusPanel:{hidden:false},
  state:{erpSession:{company:{zonaHoraria:'America/Bogota'}}},
  $:selector=>nodes[selector],
  zeusCurrent:scope=>company===scope.company,
  zeusNotice:(message,error=false)=>notices.push({message,error}),
  apiRequest:(path,options)=>{requests.push([path,options.cache]);return response;}
});
vm.runInContext(source.slice(source.indexOf('function zeusEscape('),source.indexOf('function zeusNormalize(')),ctx);
vm.runInContext(source.slice(source.indexOf('const zeusArticleStates='),source.indexOf('function zeusJobActions(')),ctx);
(async()=>{
  const scope={company,base:'/api/v1/companies/3/zeus'};
  const item={codigo:'R&5',descripcion:'<Artefacto>',presentacion:'UNIDAD',origen:'ENTRADA_XML',referencia:'FV123',estado:'CONFIRMADO',detalle:'Existe en Zeus Inventario',fechaUtc:'2026-12-07T18:05:00Z'};
  response={items:[item],pagina:1,hayMas:true};
  await ctx.zeusLoadArticlePostings(scope);
  assert.deepEqual(requests[0],['/api/v1/companies/3/zeus/inventory-article-postings?q=R%265&page=1','no-store']);
  assert.match(results.innerHTML,/R&amp;5.*&lt;Artefacto&gt;.*Entrada automática.*FV123.*Registrado.*Existe en Inventario/);
  assert.equal(pageLabel.textContent,'Página 1 · 1 envío');
  assert.equal(previous.disabled,true);
  assert.equal(next.disabled,false);
  response={items:['EN_PROCESO','YA_EXISTIA','REQUIERE_REVISION'].map(estado=>({...item,origen:'MAESTROS',estado})),pagina:2,hayMas:false};
  await ctx.zeusLoadArticlePostings(scope,2);
  assert.match(results.innerHTML,/Maestros.*Pendiente de confirmar.*Ya existía.*Por revisar/);
  assert.equal(pageLabel.textContent,'Página 2 · 3 envíos');
  assert.equal(previous.disabled,false);
  assert.equal(next.disabled,true);
  response={items:[],pagina:1,hayMas:false};await ctx.zeusLoadArticlePostings(scope,1);
  assert.match(results.innerHTML,/No hay envíos/);
  response=Promise.reject(new Error('No disponible'));await ctx.zeusLoadArticlePostings(scope,1);
  assert.match(results.innerHTML,/No se pudieron consultar/);
  assert.deepEqual(notices.at(-1),{message:'No disponible',error:true});
  let resolve;response=new Promise(done=>{resolve=done;});
  const request=ctx.zeusLoadArticlePostings(scope,1);
  company='4';results.innerHTML='Vista de otra empresa';resolve({items:[item],pagina:1,hayMas:false});await request;
  assert.equal(results.innerHTML,'Vista de otra empresa');
  console.log('OK: seguimiento contable y de artículos, permisos, estados, búsqueda y paginación.');
})().catch(error=>{console.error(error);process.exitCode=1;});
