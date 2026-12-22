/* Integración por empresa. Ninguna configuración ni comprobante se guarda en localStorage. */
function zeusSupplierSyncText(supplier){
  const labels={EN_COLA:'En cola',ENVIANDO:'Enviando',PENDIENTE:'Pendiente de envío',INCIERTO:'Requiere verificación contable',CREADO:'Registrado en contabilidad',EXISTENTE:'Ya figura en contabilidad'};
  const detail=globalThis.accountingDisplayText?.(supplier.zeusMensaje)??supplier.zeusMensaje;
  return supplier.zeusEstado?`${labels[supplier.zeusEstado]||supplier.zeusEstado}${detail?' · '+detail:''}`:'Sin envío registrado';
}
function zeusSupplierSendButton(supplier){
  const button=document.createElement('button');button.type='button';button.className='button secondary';button.textContent='Enviar a contabilidad';button.disabled=supplier.active===false;
  button.addEventListener('click',async()=>{
    button.disabled=true;const company=String(state.erpSession?.company?.id);const base=`/api/v1/companies/${company}/zeus/suppliers/${supplier.id}`;
    let dialog;
    try{
      const preview=await apiRequest(`${base}/preview`);
      if(company!==String(state.erpSession?.company?.id))return;
      dialog=document.createElement('dialog');dialog.className='zeus-supplier-dialog';

      dialog.innerHTML=`<form><h2>Enviar proveedor a contabilidad</h2><p><strong>${zeusEscape(preview.nombre)}</strong> · ${zeusEscape(preview.codigo)}</p><p>Destino: <strong>${zeusEscape(preview.baseDatos)}</strong><br>División política: ${zeusEscape(preview.divisionPolitica||'Pendiente: corregir país y ciudad en el ERP')}</p><p>${preview.proveedorExiste?'El tercero y el proveedor ya están registrados.':preview.terceroExiste?'El tercero ya existe. Solo se creará el proveedor.':'Se crearán el tercero y el proveedor con la misma identificación.'}</p>${preview.proveedorExiste?'':`<p>Asignación automática: zona <strong>GN</strong> · segmento <strong>OTROS</strong> · categoría fiscal <strong>OTROS</strong>.</p>${!preview.terceroExiste&&preview.tipoPersona==='N'?'<p>Confirma los nombres y apellidos de la persona natural.</p><div class="zeus-grid"><label>Nombres<input name="nombre1" maxlength="60" required></label><label>Apellidos<input name="apellido1" maxlength="60" required></label></div>':''}${!preview.terceroExiste&&!preview.tipoPersona?'<p>Falta confirmar el tipo de persona. Cierra y usa Editar proveedor.</p>':''}<p>La cuenta por pagar se toma de la configuración contable de esta empresa.</p>`}<p>No se contabilizarán facturas ni se modificarán proveedores existentes.</p><p role="status" class="zeus-notice" hidden></p><div class="zeus-form-end"><button type="button" data-close class="button secondary">Cerrar</button>${preview.proveedorExiste?'<button type="submit" class="button primary">Actualizar estado en ERP</button>':`<button type="submit" class="button primary" ${!preview.terceroExiste&&!preview.tipoPersona?'disabled':''}>Confirmar envío a contabilidad</button>`}</div></form>`;
      document.body.append(dialog);dialog.addEventListener('close',()=>dialog.remove());dialog.querySelector('[data-close]').addEventListener('click',()=>dialog.close());
      dialog.querySelector('form').addEventListener('submit',async event=>{
        event.preventDefault();if(company!==String(state.erpSession?.company?.id)){dialog.close();return;}
        const submit=dialog.querySelector('[type="submit"]');if(submit.disabled)return;submit.disabled=true;
        const notice=dialog.querySelector('[role="status"]');notice.hidden=false;notice.textContent='Enviando y verificando el registro contable…';
        const payload={...Object.fromEntries(new FormData(event.currentTarget)),huella:preview.huella};
        try{
          const result=await apiRequest(`${base}/send`,{method:'POST',body:JSON.stringify(payload)});
          if(company!==String(state.erpSession?.company?.id)){dialog.close();return;}
          supplier.zeusEstado=result.estado==='RECHAZADO'?'PENDIENTE':result.estado;supplier.zeusMensaje=result.mensaje;if(state.masterView==='suppliers')renderMasterView();
          notice.textContent=zeusSupplierSyncText({zeusEstado:result.estado,zeusMensaje:result.mensaje});notice.classList.toggle('error',!['CREADO','EXISTENTE'].includes(result.estado));
          if(result.estado==='RECHAZADO')submit.disabled=false;
        }catch(error){notice.textContent=`${error.message} Cierra y consulta de nuevo antes de repetir; el servidor pudo haber recibido la solicitud.`;notice.classList.add('error');}
      });
      dialog.showModal();
    }catch(error){if(company===String(state.erpSession?.company?.id))showMasterNotice(error.message,true);if(dialog)dialog.remove();}
    finally{button.disabled=supplier.active===false;}
  });return button;
}
const zeusConcepts={INVENTARIO:'Inventario',PROVEEDOR:'Cuenta por pagar · proveedor',IVA:'IVA',OTRO_IMPUESTO:'Otro impuesto',RETEFUENTE:'Retención en la fuente',RETEIVA:'Retención de IVA',RETEICA:'Retención de ICA',CUENTA_POR_COBRAR:'Cuenta por cobrar (futuro)',GASTO:'Gasto (futuro)',FLETE:'Flete',ANTICIPO:'Anticipo (futuro)',DESCUENTO:'Descuento (futuro)',DESCUENTO_PRONTO_PAGO:'Descuento por pronto pago',REDONDEO:'Redondeo (futuro)'};
const zeusStates={SIN_ENVIO:'Sin envío necesario',SIN_PREPARAR:'Sin preparar',REQUIERE_REVISION:'Por revisar',POR_APROBAR:'Por aprobar',PENDIENTE:'En cola',ENVIANDO:'Enviando',CONTABILIZADO:'Contabilizado',RECHAZADO:'Rechazado',INCIERTO:'Por conciliar',CANCELADO:'Descartado'};
const zeusUI={epoch:0,company:null,tab:'jobs',version:0,settings:null,sourceWarehouses:[],collectionPolicy:null,jobs:[],receipts:[],offset:0,receipt:null,preview:null,dirty:false,busy:false,status:null,articleQuery:'',articlePage:1};
const zeusPanel=document.createElement('section');zeusPanel.id='zeusModule';zeusPanel.className='zeus-workspace';zeusPanel.hidden=true;elements.purchaseModule.before(zeusPanel);
function zeusEscape(value){return String(value??'').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));}
function zeusNormalize(row){return Object.fromEntries(Object.entries(row).map(([key,value])=>[key[0].toLowerCase()+key.slice(1),value]));}
function zeusMoney(value){return new Intl.NumberFormat('es-CO',{style:'currency',currency:'COP',maximumFractionDigits:2}).format(Number(value)||0);}
function zeusAdmin(){return hasPermission('SEGURIDAD.PERMISOS.ADMINISTRAR');}
function zeusTrackTransfers(){return zeusAdmin()||['INVENTARIO.TRASLADO.DESPACHAR','INVENTARIO.TRASLADO.RECIBIR'].some(hasPermission);}
function zeusTrackArticles(){return zeusAdmin()||['MAESTROS.ARTICULO.ADMINISTRAR','COMPRAS.DOCUMENTO.CREAR','COMPRAS.RECEPCION.CONTABILIZAR'].some(hasPermission);}
function zeusPosting(){return hasPermission('INVENTARIO.AJUSTE.REVERSAR')||zeusTrackTransfers()||['COMPRAS.RECEPCION.CONTABILIZAR','TESORERIA.EGRESO.CONTABILIZAR','VENTAS.FACTURA.CONTABILIZAR','TESORERIA.RECIBO.CONTABILIZAR'].some(hasPermission);}
function zeusScope(){return {epoch:zeusUI.epoch,company:String(state.erpSession?.company?.id),base:`/api/v1/companies/${state.erpSession?.company?.id}/zeus`};}
function zeusCurrent(s){return s.epoch===zeusUI.epoch&&s.company===String(state.erpSession?.company?.id);}
function closeZeus(){zeusPanel.hidden=true;$('#zeusNav').classList.remove('active');}
function resetZeus(){closeZeus();zeusUI.epoch++;Object.assign(zeusUI,{company:null,settings:null,sourceWarehouses:[],collectionPolicy:null,version:0,jobs:[],receipts:[],receipt:null,preview:null,dirty:false,busy:false,status:null,offset:0,articleQuery:'',articlePage:1});zeusPanel.inert=false;zeusPanel.removeAttribute('aria-busy');zeusPanel.replaceChildren();}
function zeusNotice(message,error=false){const box=$('#zeusNotice');if(box){box.textContent=globalThis.accountingDisplayText?.(message)??message;box.hidden=!message;box.classList.toggle('error',error);}}
async function zeusRun(action){
  if(zeusUI.busy)return;const scope=zeusScope();zeusUI.busy=true;zeusPanel.setAttribute('aria-busy','true');
  zeusPanel.inert=true;
  try {await action(scope);}catch(error){if(zeusCurrent(scope))zeusNotice(error.message,true);}
  finally{if(zeusCurrent(scope)){zeusUI.busy=false;zeusPanel.inert=false;zeusPanel.removeAttribute('aria-busy');}}
}
function zeusBadge(status){return `<span class="zeus-badge ${['CONTABILIZADO'].includes(status)?'good':['INCIERTO','RECHAZADO'].includes(status)?'warning':''}">${zeusEscape(zeusStates[status]||status)}</span>`;}
function zeusShell(){
  const name=state.erpSession.company.name;
  zeusPanel.innerHTML=`<header class="zeus-heading"><div><p class="eyebrow">CONTABILIDAD · INTEGRACIÓN</p><h1>Integración contable</h1><p>Consulta los envíos de <strong>${zeusEscape(name)}</strong>.</p></div><button class="button secondary" data-zeus="refresh" type="button">Actualizar</button></header>
    <div id="zeusMode" class="zeus-mode" role="status" ${zeusUI.tab==='articles'?'hidden':''}>Consultando estado de la integración…</div>
    <nav class="zeus-tabs" aria-label="Integraciones">${zeusPosting()?'<button type="button" data-zeus-tab="jobs">Seguimiento</button><button type="button" data-zeus-tab="prepare">Envíos pendientes</button>':''}${zeusTrackArticles()?'<button type="button" data-zeus-tab="articles">Envíos de artículos</button>':''}${zeusAdmin()?'<button type="button" data-zeus-tab="settings">Configuración de empresa</button>':''}</nav>
    <p id="zeusNotice" class="zeus-notice" role="status" hidden></p><div id="zeusContent"></div>`;
}
function zeusMode(){
  const s=zeusUI.status;if(!s)return;
  $('#zeusMode').textContent=!s.configurado?'Sin configurar · Completa las cuentas y la conexión de esta empresa.':!s.habilitado?'Envíos desactivados para esta empresa · Puedes revisar su configuración.':!s.despachadorActivo?'Despachador del servidor apagado · Los comprobantes quedan en cola.':'Envíos habilitados · Consulta cada comprobante en Seguimiento.';
}
async function showZeus(){
  if(!zeusAdmin()&&!zeusPosting()&&!zeusTrackArticles())return;
  if(zeusUI.busy)return;
  if(zeusUI.company!==String(state.erpSession.company.id))resetZeus();
  zeusUI.company=String(state.erpSession.company.id);zeusUI.tab=zeusPosting()?'jobs':'articles';
  hideWorkspaces();zeusPanel.hidden=false;document.querySelectorAll('.erp-nav button.active').forEach(b=>b.classList.remove('active'));$('#zeusNav').classList.add('active');
  document.querySelector('.breadcrumb span').textContent='Contabilidad';elements.breadcrumbCurrent.textContent='Integración contable';zeusShell();
  await zeusRun(async scope=>{if(zeusUI.tab!=='articles')await zeusLoadStatus(scope);if(zeusCurrent(scope))await zeusLoadTab(scope);});
}
async function zeusLoadStatus(scope){const result=await apiRequest(`${scope.base}/status`);if(zeusCurrent(scope)){zeusUI.status=result;zeusMode();}}
async function zeusLoadTab(scope){
  if(!zeusCurrent(scope))return;
  zeusNotice('');
  const mode=$('#zeusMode');
  if(mode)mode.hidden=zeusUI.tab==='articles';
  document.querySelectorAll('[data-zeus-tab]').forEach(b=>{b.classList.toggle('active',b.dataset.zeusTab===zeusUI.tab);b.setAttribute('aria-current',b.dataset.zeusTab===zeusUI.tab?'page':'false');});
  $('#zeusContent').innerHTML='<p class="zeus-empty">Cargando información de la empresa…</p>';
  if(zeusUI.tab==='settings'){
    let saved,warehouses;
    try{
      if(!state.apiContext)await loadApiCompanyContext();
      if(!zeusCurrent(scope))return;
      if(!state.apiContext)throw new Error('No se pudieron cargar los maestros de la empresa. Actualiza antes de configurar la integración contable.');
      if(state.apiContext.warehouseCatalog?.syncError)throw new Error(state.apiContext.warehouseCatalog.syncError);
      [saved,warehouses]=await Promise.all([
        apiRequest(`${scope.base}/configuration`,{cache:'no-store'}).catch(error=>{if(error.status!==404)throw error;}),
        apiRequest(scope.base.replace(/\/zeus$/,'')+'/master-data/branches',{cache:'no-store'})
      ]);
    }finally{
      if(zeusCurrent(scope))$('#zeusContent').replaceChildren();
    }
    if(!zeusCurrent(scope))return;
    if(!Array.isArray(warehouses)||warehouses.some(w=>!(w.bodegaId>0)))
      throw new Error('No se pudo confirmar el catálogo de bodegas. Revisa la versión de la API y actualiza la configuración.');
    zeusUI.sourceWarehouses=warehouses;
    zeusUI.version=saved?.version||0;zeusUI.settings=saved?.configuracion||{habilitado:false,servidorEsperado:'',baseEsperada:'',fuente:'',serie:'',unidadNegocio:'',usuarioZeus:'',tipoFactura:'',cuentas:[],proveedores:[]};zeusUI.collectionPolicy={ordenCobroCartera:saved?.ordenCobroCartera||'POR_FACTURA',moraMensualPct:saved?.moraMensualPct??0};zeusUI.dirty=false;zeusRenderSettings();
    await Promise.all([zeusAutoLoadSupplierChart(scope),zeusAutoLoadAdvanceChart(scope),zeusAutoLoadRetentionChart(scope)]);
    if(typeof loadZeusCashAccounts==='function'&&zeusAdmin())await loadZeusCashAccounts(scope);
  }else if(zeusUI.tab==='articles'){
    $('#zeusContent').innerHTML=`<section class="zeus-card" aria-labelledby="zeusArticlesTitle">
      <h2 id="zeusArticlesTitle">Envíos de artículos a inventario</h2>
      <form class="zeus-toolbar" id="zeusArticleSearchForm" role="search">
        <label>Buscar por código, artículo o documento<input type="search" name="q" maxlength="100" value="${zeusEscape(zeusUI.articleQuery)}"></label>
        <button type="submit" class="button primary">Buscar</button>
      </form>
      <div class="zeus-scroll" id="zeusArticlePostings"></div>
      <div class="zeus-pagination">
        <button type="button" class="button secondary" data-zeus="articles-previous" disabled>Anterior</button>
        <span id="zeusArticlesPage" role="status"></span>
        <button type="button" class="button secondary" data-zeus="articles-next" disabled>Siguiente</button>
      </div>
    </section>`;
    await zeusLoadArticlePostings(scope);
  }else{
    $('#zeusContent').innerHTML=`<div class="zeus-kpis" id="zeusKpis"></div><section class="zeus-card"><div class="zeus-toolbar"><label>Estado<select id="zeusState"><option value="">${zeusUI.tab==='prepare'?'Todos los pendientes':'Todos los estados'}</option>${Object.entries(zeusStates).filter(([k])=>zeusUI.tab!=='prepare'||!['CONTABILIZADO','CANCELADO'].includes(k)).map(([k,v])=>`<option value="${k}">${v}</option>`).join('')}</select></label><p>Entradas, traslados, egresos, recibos, facturas y notas de cartera · Hasta 100 documentos por página. Concilia los movimientos que estén por verificar.</p></div><div id="zeusJobs" class="zeus-scroll"></div><div class="zeus-pagination"><button type="button" class="button secondary" data-zeus="previous">Anterior</button><span id="zeusPage"></span><button type="button" class="button secondary" data-zeus="next">Siguiente</button></div></section>`;
    zeusUI.offset=0;await zeusLoadJobs(scope);
  }
}
async function zeusLoadJobs(scope){
  const filter=$('#zeusState').value;const rows=await apiRequest(`${scope.base}/jobs?offset=${zeusUI.offset}&estado=${encodeURIComponent(filter)}&pendientes=${zeusUI.tab==='prepare'}`);
  if(!zeusCurrent(scope))return;zeusUI.jobs=rows.map(zeusNormalize);
  $('#zeusKpis').innerHTML=[['Por revisar',['SIN_PREPARAR','REQUIERE_REVISION','POR_APROBAR','RECHAZADO']],['En proceso',['PENDIENTE','ENVIANDO']],['Contabilizados',['CONTABILIZADO']],['Por conciliar',['INCIERTO']]].map(([title,statuses])=>`<article><span>${title}</span><strong>${zeusUI.jobs.filter(j=>statuses.includes(j.estado)).length}</strong><small>En esta página</small></article>`).join('');
  $('#zeusJobs').innerHTML=zeusUI.jobs.length?`<table><thead><tr><th>Documento / detalle</th><th>Fecha contable</th><th>Valor</th><th>Estado</th><th>Comprobante contable</th><th>Detalle / acción</th></tr></thead><tbody>${zeusUI.jobs.map(j=>`<tr><td><small>${({EGRESO:'Comprobante de egreso',FACTURA_VENTA:'Factura de venta',RECIBO_CAJA:'Recibo de caja',NOTA_CARTERA:'Nota de cartera',TRASLADO:'Traslado entre bodegas',REVERSO_ENTRADA:'Reversión de entrada'})[j.tipoDocumento]||'Entrada de mercancía'}</small><strong>${zeusEscape(j.factura||'Entrada '+j.recepcionMercanciaId)}</strong><small>${zeusEscape(j.proveedor)}</small></td><td>${zeusEscape(String(j.fechaContable||'').slice(0,10))}</td><td class="zeus-money">${zeusMoney(j.total)}</td><td>${zeusBadge(j.estado)}<small>${j.intentos} intento(s)</small></td><td>${zeusEscape([j.fuente,j.documento].filter(Boolean).join(' · ')||'—')}</td><td><span class="zeus-error-detail">${zeusEscape(globalThis.accountingDisplayText?.(j.error)??j.error??'')}</span>${zeusJobActions(j)}</td></tr>`).join('')}</tbody></table>`:'<div class="zeus-empty"><h3>No hay documentos con este filtro</h3></div>';
  $('#zeusPage').textContent=`Página ${Math.floor(zeusUI.offset/100)+1} · ${rows.length} envíos`;
  $('[data-zeus="previous"]').disabled=zeusUI.offset===0;$('[data-zeus="next"]').disabled=rows.length<100;
}
const zeusArticleStates={
  EN_PROCESO:'Pendiente de confirmar',
  CONFIRMADO:'Registrado',
  YA_EXISTIA:'Ya existía',
  REQUIERE_REVISION:'Por revisar'
};
async function zeusLoadArticlePostings(scope,page=zeusUI.articlePage){
  const results=$('#zeusArticlePostings');
  const pageLabel=$('#zeusArticlesPage');
  const previous=$('[data-zeus="articles-previous"]');
  const next=$('[data-zeus="articles-next"]');
  const current=()=>zeusCurrent(scope)&&zeusUI.tab==='articles'&&!zeusPanel.hidden;
  if(!current())return;
  zeusUI.articlePage=page;
  zeusNotice('');
  previous.disabled=true;
  next.disabled=true;
  pageLabel.textContent='Consultando envíos…';
  results.innerHTML='';
  const query=new URLSearchParams({q:zeusUI.articleQuery,page});
  try{
    const data=await apiRequest(`${scope.base}/inventory-article-postings?${query}`,{cache:'no-store'});
    if(!current())return;
    const formatter=new Intl.DateTimeFormat('es-CO',{timeZone:state.erpSession?.company?.zonaHoraria||'America/Bogota',dateStyle:'short',timeStyle:'short'});
    const rows=data.items.map(item=>{
      const label=Object.hasOwn(zeusArticleStates,item.estado)?zeusArticleStates[item.estado]:'Sin estado';
      const tone=item.estado==='REQUIERE_REVISION'?'warning':['CONFIRMADO','YA_EXISTIA'].includes(item.estado)?'good':'';
      const origin=item.origen==='MAESTROS'?'Maestros':item.origen==='ENTRADA_XML'?'Entrada automática':'—';
      const detail=String(item.detalle??'').replace(/\bZeus(?:\s+Inventario)?\b/gi,'Inventario');
      const date=item.fechaUtc?new Date(item.fechaUtc):null;
      const displayedDate=date&&!Number.isNaN(date.getTime())?formatter.format(date):'—';
      return `<tr><td><strong>${zeusEscape(item.codigo)}</strong><small>${zeusEscape(item.descripcion)}</small></td><td>${zeusEscape(item.presentacion||'—')}</td><td>${origin}${item.referencia?`<small>${zeusEscape(item.referencia)}</small>`:''}</td><td><span class="zeus-badge ${tone}">${label}</span></td><td><span class="zeus-error-detail">${zeusEscape(detail||'—')}</span></td><td>${zeusEscape(displayedDate)}</td></tr>`;
    });
    results.innerHTML=rows.length?`<table aria-label="Envíos de artículos"><thead><tr><th scope="col">Artículo</th><th scope="col">Presentación</th><th scope="col">Origen</th><th scope="col">Estado</th><th scope="col">Detalle</th><th scope="col">Fecha</th></tr></thead><tbody>${rows.join('')}</tbody></table>`
      :'<p class="zeus-empty">No hay envíos de artículos para esta consulta.</p>';
    zeusUI.articlePage=data.pagina;
    pageLabel.textContent=`Página ${data.pagina} · ${rows.length} ${rows.length===1?'envío':'envíos'}`;
    previous.disabled=data.pagina<=1;
    next.disabled=!data.hayMas;
  }catch(error){
    if(!current())return;
    pageLabel.textContent='';
    results.innerHTML='<p class="zeus-empty">No se pudieron consultar los envíos de artículos.</p>';
    zeusNotice(error.message,true);
  }
}
function zeusJobActions(j){
  const payment=j.tipoDocumento==='EGRESO',id=Number(j.origenId||j.recepcionMercanciaId);
  if(j.tipoDocumento==='REVERSO_ENTRADA'){
    if(!hasPermission('INVENTARIO.AJUSTE.REVERSAR'))return '';
    return j.estado==='INCIERTO'?`<button type="button" class="button secondary" data-zeus-purchase-reversal="${id}" data-reversal-action="reconcile">Conciliar sin reenviar</button>`:j.estado==='RECHAZADO'?`<button type="button" class="button secondary" data-zeus-purchase-reversal="${id}" data-reversal-action="retry">Reintentar contabilización</button>`:'';
  }
  if(j.tipoDocumento==='TRASLADO'){
    if(j.estado==='INCIERTO'&&zeusAdmin())return `<button type="button" class="button secondary" data-zeus-transfer="${id}" data-transfer-action="reconcile">Conciliar comprobante</button>`;
    return ['REQUIERE_REVISION','RECHAZADO'].includes(j.estado)&&zeusTrackTransfers()?`<button type="button" class="button secondary" data-zeus-transfer="${id}" data-transfer-action="retry">Reintentar contabilización</button>`:'';
  }
  if(j.tipoDocumento==='FACTURA_VENTA'||j.tipoDocumento==='RECIBO_CAJA'||j.tipoDocumento==='NOTA_CARTERA'){
    const invoice=j.tipoDocumento==='FACTURA_VENTA',note=j.tipoDocumento==='NOTA_CARTERA',scope=note?'portfolio-notes':invoice?'sales-invoices':'cash-receipts',permission=note||invoice?'VENTAS.FACTURA.CONTABILIZAR':'TESORERIA.RECIBO.CONTABILIZAR';
    if(note&&j.estado==='POR_APROBAR'&&zeusAdmin())return `<button type="button" class="button secondary" data-zeus-customer="${scope}" data-customer-id="${id}" data-customer-action="approve">Aprobar nota</button>`;
    if(j.estado==='INCIERTO'&&zeusAdmin())return `<button type="button" class="button secondary" data-zeus-customer="${scope}" data-customer-id="${id}" data-customer-action="reconcile">Conciliar sin reenviar</button>`;
    return j.estado==='RECHAZADO'&&hasPermission(permission)?`<button type="button" class="button secondary" data-zeus-customer="${scope}" data-customer-id="${id}" data-customer-action="retry">Reintentar contabilización</button>`:'';
  }
  if(j.estado==='INCIERTO'&&zeusAdmin())return payment?`<button type="button" class="button secondary" data-zeus-payment="${id}" data-payment-action="reconcile">Conciliar sin reenviar</button>`:`<button type="button" class="button secondary" data-zeus-reconcile="${Number(j.zeusEnvioId)}">Conciliar sin reenviar</button>`;
  if(payment)return j.estado==='RECHAZADO'&&hasPermission('TESORERIA.EGRESO.CONTABILIZAR')?`<button type="button" class="button secondary" data-zeus-payment="${id}" data-payment-action="retry">Reintentar contabilización</button>`:'';
  return ['SIN_PREPARAR','REQUIERE_REVISION','RECHAZADO'].includes(j.estado)&&hasPermission('COMPRAS.RECEPCION.CONTABILIZAR')?`<button type="button" class="button secondary" data-zeus-send-receipt="${id}">Reintentar envío de la entrada</button>`:'';
}
function zeusField(label,name,value='',type='text',max=20){return `<label>${label}<input name="${name}" type="${type}" value="${zeusEscape(value)}" ${type==='text'?`maxlength="${max}"`:''} required></label>`;}
function zeusOptions(rows,value,label,selected,empty='Predeterminado'){return `<option value="">${empty}</option>`+rows.map(row=>`<option value="${zeusEscape(row[value])}" ${String(row[value])===String(selected)?'selected':''}>${zeusEscape(label(row))}</option>`).join('');}
function zeusRenderSettings(){
  const s=zeusUI.settings;
  $('#zeusContent').innerHTML=`<form id="zeusSettingsForm"><section class="zeus-card"><h2>1. Fuentes contables y medios de pago</h2><p>Conexión: ${zeusEscape(s.baseEsperada||'Pendiente de configurar en Seguridad → Empresas')}${s.baseEsperada?' · '+zeusEscape(s.servidorEsperado):''}</p>${typeof zeusSourcesSection==='function'?zeusSourcesSection(s):''}<div id="zeusCashAccounts"></div></section>
    ${zeusGeneralSupplierSection(s)}${zeusMotorcycleRetentionAccountSection(s)}${zeusRetentionSection(s)}
    <section class="zeus-card"><h2>4. Política de recaudo</h2><div class="zeus-grid"><label>Orden de cobro de créditos múltiples<select name="ordenCobroCartera"><option value="POR_FACTURA" ${zeusUI.collectionPolicy?.ordenCobroCartera==='MAS_VENCIDA'?'':'selected'}>Permitir cualquier factura; cuotas en orden</option><option value="MAS_VENCIDA" ${zeusUI.collectionPolicy?.ordenCobroCartera==='MAS_VENCIDA'?'selected':''}>Exigir la cuota más vencida del cliente</option></select></label><label>Interés de mora mensual %<input name="moraMensualPct" type="number" min="0" max="100" step="0.0001" required value="${zeusEscape(zeusUI.collectionPolicy?.moraMensualPct??0)}"></label></div></section>
    <section class="zeus-card zeus-save"><label class="zeus-toggle"><input name="habilitado" type="checkbox" ${s.habilitado?'checked':''}><span><strong>Activar los envíos automáticos</strong><small>Activa después de revisar las cuentas y probar la conexión. El despachador debe estar habilitado en el servidor.</small></span></label><button type="submit" class="button primary">Guardar configuración de empresa</button></section></form>`;
  if(typeof zeusSyncEntrySourceMode==='function')zeusSyncEntrySourceMode();
}
function zeusReadSettings(){
  const form=$('#zeusSettingsForm'),s={habilitado:form.elements.habilitado.checked};
  ['servidorEsperado','baseEsperada','usuarioZeus'].forEach(k=>s[k]=zeusUI.settings[k]??'');
  ['fuente','serie','unidadNegocio','tipoFactura'].forEach(k=>s[k]=zeusUI.settings[k]??'');
  s.cuentas=zeusUI.settings.cuentas.filter(rule=>rule.concepto!=='PROVEEDOR'&&!['ANTICIPO','ANTICIPO_SOAT','ANTICIPO_MATRICULA','INTERES_MORA','INGRESO_RETENCION_MOTO','DESCUENTO_PRONTO_PAGO'].includes(rule.concepto)&&!zeusRetentionConcepts[rule.concepto]).map(rule=>({...rule}));
  s.cuentas.push(...zeusReadGeneralSupplier(form,zeusUI.settings),...zeusReadGeneralAdvance(form,zeusUI.settings),...zeusReadRetentions(zeusUI.settings));
  s.fuentesAutomaticas=typeof zeusReadSources==='function'?zeusReadSources(zeusUI.settings):zeusUI.settings.fuentesAutomaticas??null;
  s.fuenteEntradaGeneral=typeof zeusReadGeneralEntry==='function'?zeusReadGeneralEntry(zeusUI.settings):zeusUI.settings.fuenteEntradaGeneral??null;
  s.proveedores=zeusUI.settings.proveedores.map(supplier=>({...supplier}));return s;
}
function zeusSameGeneralEntry(current,requested){
  return ['fuente','serie','unidadNegocio','tipoFactura'].every(key=>current?.[key]===requested?.[key]);
}
async function zeusFindReceipts(scope,query){const rows=await apiRequest(`${scope.base}/receipts?q=${encodeURIComponent(query)}`);if(!zeusCurrent(scope))return;zeusUI.receipts=rows.map(zeusNormalize);$('#zeusReceipts').innerHTML=rows.length?`<table><thead><tr><th>Factura / proveedor</th><th>Fecha contable</th><th>Total</th><th>Estado contable</th><th></th></tr></thead><tbody>${zeusUI.receipts.map(r=>`<tr><td><strong>${zeusEscape(r.factura)}</strong><small>${zeusEscape(r.proveedor)}</small></td><td>${zeusEscape(String(r.fechaContable).slice(0,10))}</td><td class="zeus-money">${zeusMoney(r.total)} <small>${zeusEscape(r.moneda)}</small></td><td>${zeusBadge(r.estadoZeus)}</td><td><button type="button" class="button secondary" data-zeus-receipt="${r.recepcionId}" ${['PENDIENTE','ENVIANDO','INCIERTO','CONTABILIZADO'].includes(r.estadoZeus)?'disabled':''}>Revisar</button></td></tr>`).join('')}</tbody></table>`:'<p class="zeus-empty">No hay entradas contabilizadas con esa búsqueda.</p>';}
function zeusTaxRow(retention=false){const concepts=retention?['RETEFUENTE','RETEIVA','RETEICA']:['IVA','OTRO_IMPUESTO'];return `<div class="zeus-tax zeus-grid"><label>Concepto<select name="concepto" required><option value="">Seleccionar…</option>${concepts.map(c=>`<option value="${c}">${zeusConcepts[c]}</option>`).join('')}</select></label><label>Tarifa %<input name="tarifa" required type="number" min="0.0001" max="100" step="0.0001"></label><label>Base COP<input name="base" required type="number" min="0.01" step="0.01"></label><label>Valor COP<input name="valor" required type="number" min="0.01" step="0.01"></label>${retention?'':`<label>Bodega (solo IVA)<select name="bodegaId">${zeusOptions(state.apiContext?.warehouses||[],'bodegaId',w=>`${w.codigo} · ${w.nombre}`,null,'Automática si la cuenta es única')}</select></label>`}<button type="button" class="zeus-remove" data-zeus-remove="tax">Quitar</button></div>`;}
function zeusPrepare(id){
  const r=zeusUI.receipts.find(x=>x.recepcionId===id);if(!r)return;zeusUI.receipt=r;zeusUI.preview=null;
  $('#zeusPreparation').innerHTML=`<section class="zeus-card"><h2>Envío pendiente · ${zeusEscape(r.factura)}</h2><p>Reintenta el envío con los datos guardados de esta entrada.</p><button type="button" class="button primary" data-zeus="automatic">Enviar entrada</button></section>`;
}
function zeusTaxesPayload(){const read=id=>[...$(id).children].map(row=>({concepto:row.querySelector('[name="concepto"]').value,tarifa:Number(row.querySelector('[name="tarifa"]').value),base:Number(row.querySelector('[name="base"]').value),valor:Number(row.querySelector('[name="valor"]').value),bodegaId:Number(row.querySelector('[name="bodegaId"]')?.value)||null}));return {impuestos:read('#zeusTaxes'),retenciones:read('#zeusWithholdings')};}
function zeusInvalidatePreview(){zeusUI.preview=null;if($('#zeusPreview'))$('#zeusPreview').replaceChildren();}
function zeusRenderPreview(result,payload){
  zeusUI.preview={...result,payload,receiptId:zeusUI.receipt.recepcionId};
  $('#zeusPreview').innerHTML=`<div class="zeus-review"><h3>Comprobante propuesto</h3><p>Revisa las cuentas antes de aprobar. Al contabilizar se validarán los períodos, los permisos y los maestros.</p><div class="zeus-scroll"><table><thead><tr><th>Concepto</th><th>Cuenta / bodega</th><th>Base</th><th>Tarifa</th><th>Débito</th><th>Crédito</th></tr></thead><tbody>${result.comprobante.movimientos.map(m=>`<tr><td>${zeusEscape(zeusConcepts[m.regla.concepto]||m.regla.concepto)}</td><td>${zeusEscape(m.regla.cuenta)}${m.bodegaId?`<small>Bodega ${zeusEscape((state.apiContext?.warehouses||[]).find(w=>w.bodegaId===m.bodegaId)?.codigo||m.bodegaId)}</small>`:''}</td><td>${m.base?zeusMoney(Math.abs(m.base)):'—'}</td><td>${m.tarifa?zeusEscape(m.tarifa)+'%':'—'}</td><td class="zeus-money">${m.valor>0?zeusMoney(m.valor):'—'}</td><td class="zeus-money">${m.valor<0?zeusMoney(-m.valor):'—'}</td></tr>`).join('')}</tbody><tfoot><tr><th colspan="4">Totales</th><th class="zeus-money">${zeusMoney(result.debito)}</th><th class="zeus-money">${zeusMoney(result.credito)}</th></tr></tfoot></table></div><p>Destino: <strong>${zeusEscape(result.comprobante.configuracion.baseEsperada)}</strong> · Fuente ${zeusEscape(result.comprobante.configuracion.fuente)} · BU ${zeusEscape(result.comprobante.configuracion.unidadNegocio)} · Fecha contable ${zeusEscape(String(result.comprobante.origen.fechaContable).slice(0,10))}</p><label class="zeus-toggle"><input id="zeusReviewed" type="checkbox"><span>Revisé las cuentas, el proveedor y los importes de este comprobante.</span></label><button type="button" class="button primary" data-zeus="approve" ${!result.comprobante.configuracion.habilitado?'disabled':''}>Aprobar y poner en cola</button>${!result.comprobante.configuracion.habilitado?'<p>Activa las aprobaciones de la empresa desde Configuración antes de continuar.</p>':''}</div>`;
}
$('#zeusNav').addEventListener('click',()=>void showZeus());
document.querySelector('.erp-nav').addEventListener('click',event=>{if(event.target.closest('button')&&!event.target.closest('#zeusNav'))closeZeus();},true);
zeusPanel.addEventListener('input',event=>{zeusRetentionInput(event);if(event.target.closest('#zeusSettingsForm'))zeusUI.dirty=true;if(event.target.closest('#zeusPreviewForm'))zeusInvalidatePreview();});
zeusPanel.addEventListener('change',event=>{
  if(event.target.id==='zeusState'){zeusUI.offset=0;void zeusRun(zeusLoadJobs);}
  if(event.target.closest('#zeusSettingsForm'))zeusUI.dirty=true;
  if(event.target.id==='zeusUseGeneralEntry'&&typeof zeusSyncEntrySourceMode==='function')zeusSyncEntrySourceMode();
  if(event.target.closest('#zeusPreviewForm'))zeusInvalidatePreview();
});
zeusPanel.addEventListener('submit',event=>{
  event.preventDefault();const form=event.target;if(!form.reportValidity())return;
  void zeusRun(async scope=>{
    if(form.id==='zeusSettingsForm'){
      const value=zeusReadSettings(),saveCash=$('#zeusCashAccounts')?.prepareSave?.();
      await apiRequest(`${scope.base}/configuration`,{method:'PUT',body:JSON.stringify({version:zeusUI.version,configuracion:value,ordenCobroCartera:form.elements.ordenCobroCartera.value,moraMensualPct:Number(form.elements.moraMensualPct.value)})});
      if(!zeusCurrent(scope))return;zeusUI.version++;
      if(!zeusSameGeneralEntry(zeusUI.settings.fuenteEntradaGeneral,value.fuenteEntradaGeneral)){
        const saved=await apiRequest(`${scope.base}/configuration`,{cache:'no-store'});
        if(!zeusCurrent(scope))return;
        if(!zeusSameGeneralEntry(saved?.configuracion?.fuenteEntradaGeneral,value.fuenteEntradaGeneral))
          throw new Error('No se confirmó la fuente general de entrada. Comprueba la versión de la API y vuelve a consultar la configuración.');
      }
      try{if(saveCash)await saveCash();}catch(error){throw new Error('Se guardó la configuración general, pero quedan cambios de caja/banco pendientes: '+error.message);}
      if(!zeusCurrent(scope))return;zeusUI.dirty=false;await zeusLoadStatus(scope);if(!zeusCurrent(scope))return;await zeusLoadTab(scope);if(zeusCurrent(scope))zeusNotice('Configuración de empresa guardada.');
    }
    else if(form.id==='zeusSearchForm'){await zeusFindReceipts(scope,new FormData(form).get('q'));}
    else if(form.id==='zeusArticleSearchForm'){
      zeusUI.articleQuery=form.elements.q.value.trim();
      await zeusLoadArticlePostings(scope,1);
    }
    else if(form.id==='zeusPreviewForm'){const payload=zeusTaxesPayload();zeusInvalidatePreview();const result=await apiRequest(`${scope.base}/receipts/${zeusUI.receipt.recepcionId}/preview`,{method:'POST',body:JSON.stringify(payload)});if(zeusCurrent(scope)){zeusRenderPreview(result,payload);zeusNotice('Comprobante generado para revisión. Aún no está enviado.');}}
  });
});
zeusPanel.addEventListener('click',event=>{
  const button=event.target.closest('button');if(!button||button.disabled||zeusUI.busy)return;
  if(button.dataset.zeusRemove){button.closest(button.dataset.zeusRemove==='rule'?'.zeus-rule':button.dataset.zeusRemove==='supplier'?'.zeus-supplier':'.zeus-tax').remove();zeusUI.dirty=true;zeusInvalidatePreview();return;}
  if(button.dataset.zeusReceipt){zeusPrepare(Number(button.dataset.zeusReceipt));return;}
  if(zeusRetentionClick(button))return;
  if(typeof zeusSourceClick==='function'&&zeusSourceClick(button))return;
  const action=button.dataset.zeus;
  if(action==='add-tax'||action==='add-withholding'){ $(action==='add-tax'?'#zeusTaxes':'#zeusWithholdings').insertAdjacentHTML('beforeend',zeusTaxRow(action==='add-withholding'));zeusInvalidatePreview();return; }
  if((button.dataset.zeusTab||action==='refresh')&&zeusUI.dirty&&!confirm('Hay cambios de configuración sin guardar. ¿Descartarlos?'))return;
  void zeusRun(async scope=>{
    if(button.dataset.zeusTab){zeusUI.dirty=false;zeusUI.tab=button.dataset.zeusTab;await zeusLoadTab(scope);}
    else if(action==='refresh'){zeusUI.dirty=false;if(zeusUI.tab!=='articles')await zeusLoadStatus(scope);if(zeusCurrent(scope))await zeusLoadTab(scope);}
    else if(action==='check'){if(zeusUI.dirty)throw new Error('Guarda los cambios antes de comprobar la conexión.');const result=await apiRequest(`${scope.base}/connection/check`,{method:'POST'});if(zeusCurrent(scope))zeusNotice(result.contratoDisponible?`Conexión correcta a ${result.baseDatos}. Esto no es una prueba de contabilización.`:'Conecta con SQL, pero faltan objetos para la integración contable.',!result.contratoDisponible);}
    else if(action==='previous'||action==='next'){zeusUI.offset=Math.max(0,zeusUI.offset+(action==='next'?100:-100));await zeusLoadJobs(scope);}
    else if(action==='articles-previous'||action==='articles-next'){
      const page=Math.max(1,zeusUI.articlePage+(action==='articles-next'?1:-1));
      await zeusLoadArticlePostings(scope,page);
    }
    else if(button.dataset.zeusPurchaseReversal){
      const reversalAction=button.dataset.reversalAction;
      if(!['retry','reconcile'].includes(reversalAction))return;
      const result=await apiRequest(`/api/v1/companies/${scope.company}/supplier-documents/${Number(button.dataset.zeusPurchaseReversal)}/reversal/${reversalAction}`,{method:'POST',body:'{}'});
      if(!zeusCurrent(scope))return;
      await zeusLoadJobs(scope);
      if(zeusCurrent(scope))zeusNotice(result.zeus?.mensaje||'Consulta de la reversión completada.',!['PENDIENTE','ENVIANDO','CONTABILIZADO'].includes(result.zeus?.estado));
    }
    else if(button.dataset.zeusTransfer){
      const transferAction=button.dataset.transferAction;
      if(!['retry','reconcile'].includes(transferAction)||!confirm(transferAction==='retry'?'¿Reintentar la contabilización de este traslado?':'¿Consultar el comprobante contable de este traslado?'))return;
      const result=await apiRequest(`${scope.base}/transfers/${Number(button.dataset.zeusTransfer)}/${transferAction}`,{method:'POST'});
      if(!zeusCurrent(scope))return;
      await zeusLoadJobs(scope);
      if(zeusCurrent(scope))zeusNotice(result.error||result.mensaje||'Comprobante contable del traslado conciliado.',!['PENDIENTE','ENVIANDO','CONTABILIZADO'].includes(result.estado));
    }
    else if(button.dataset.zeusPayment){
      const action=button.dataset.paymentAction;
      if(!['retry','reconcile'].includes(action)||!confirm(action==='retry'?'¿Reintentar la contabilización de este egreso? No se repetirá el pago ERP.':'¿Consultar el resultado contable del egreso sin reenviarlo?'))return;
      const result=await apiRequest(`/api/v1/companies/${scope.company}/disbursements/${Number(button.dataset.zeusPayment)}/${action}`,{method:'POST'});
      if(!zeusCurrent(scope))return;await zeusLoadJobs(scope);if(zeusCurrent(scope))zeusNotice(result?.error|| (action==='retry'?'Egreso en cola para volver a contabilizar.':'Consulta de conciliación completada.'),!!result?.error);
    }
    else if(button.dataset.zeusCustomer){
      const action=button.dataset.customerAction;
      if(!['approve','retry','reconcile'].includes(action)||!confirm(action==='approve'?'¿Aprobar esta nota de cartera para enviarla a contabilidad? Debes ser un usuario distinto de quien la preparó.':action==='retry'?'¿Reintentar la contabilización? El documento ERP no se duplicará.':'¿Conciliar sin reenviar?'))return;
      const result=await apiRequest(`/api/v1/companies/${scope.company}/${button.dataset.zeusCustomer}/${Number(button.dataset.customerId)}/${action}`,{method:'POST'});
      if(!zeusCurrent(scope))return;await zeusLoadJobs(scope);if(zeusCurrent(scope))zeusNotice(result?.error||'Seguimiento actualizado.',!!result?.error);
    }
    else if(button.dataset.zeusSendReceipt){
      if(!confirm('¿Enviar esta entrada a contabilidad sin volver a contabilizarla en el ERP?'))return;
      const result=await apiRequest(`${scope.base}/receipts/${Number(button.dataset.zeusSendReceipt)}/send-automatic`,{method:'POST'});
      if(!zeusCurrent(scope))return;await zeusLoadJobs(scope);if(zeusCurrent(scope))zeusNotice(result.mensaje,!['PENDIENTE','ENVIANDO','CONTABILIZADO'].includes(result.estado));
    }
    else if(button.dataset.zeusReconcile){const result=await apiRequest(`${scope.base}/jobs/${button.dataset.zeusReconcile}/reconcile`,{method:'POST'});if(!zeusCurrent(scope))return;await zeusLoadJobs(scope);if(zeusCurrent(scope))zeusNotice(result.estado==='CONTABILIZADO'?'Comprobante encontrado y conciliado. No se realizó otro envío.':result.error||'Requiere revisión contable.',result.estado!=='CONTABILIZADO');}
    else if(action==='automatic'){
      if(!zeusUI.receipt||!confirm('Se enviará a contabilidad esta entrada ya contabilizada en el ERP. No se volverá a ingresar mercancía. ¿Continuar?'))return;
      const result=await apiRequest(`${scope.base}/receipts/${zeusUI.receipt.recepcionId}/send-automatic`,{method:'POST'});
      if(!zeusCurrent(scope))return;zeusUI.tab='jobs';await zeusLoadTab(scope);if(zeusCurrent(scope))zeusNotice(result.mensaje,!['PENDIENTE','ENVIANDO','CONTABILIZADO'].includes(result.estado));
    }
    else if(action==='approve'){
      const preview=zeusUI.preview;if(!preview||!$('#zeusReviewed')?.checked)throw new Error('Confirma que revisaste el comprobante antes de aprobar.');
      await apiRequest(`${scope.base}/receipts/${preview.receiptId}/approve`,{method:'POST',body:JSON.stringify({...preview.payload,huella:preview.huella})});if(!zeusCurrent(scope))return;zeusInvalidatePreview();zeusUI.tab='jobs';await zeusLoadTab(scope);if(zeusCurrent(scope))zeusNotice('Aprobación registrada. El comprobante queda en cola hasta que se confirme su contabilización.');
    }
  });
});
