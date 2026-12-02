/* El reporte consulta aplicaciones de comprobantes de ingreso contabilizados. */
(() => {
  const root=document.querySelector('#collectionsReportModule'),nav=document.querySelector('#collectionsReportNav'),form=document.querySelector('#collectionsReportForm');
  if(!root||!nav||!form)return;
  const get=id=>document.querySelector('#collectionsReport'+id),status=get('Status'),excel=get('Excel'),print=get('Print');
  const lookups=window.createAccountingReportLookups(form),keys=['desde','hasta','cuenta','tercero','centro','fuente','movimiento','q'];
  const number=value=>new Intl.NumberFormat('es-CO',{maximumFractionDigits:0}).format(value);
  const money=value=>new Intl.NumberFormat('es-CO',{minimumFractionDigits:2,maximumFractionDigits:2}).format(value);
  const esc=value=>String(value??'').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
  const day=value=>/^\d{4}-\d{2}-\d{2}/.test(String(value))?String(value).slice(0,10).split('-').reverse().join('/'):'—';
  const companyId=()=>String(state.erpSession?.company?.id||'');
  let report=null,company=null,loadedFilters=null,version=0,exportVersion=0,controller=null,timer=null,busy=false,exporting=false,stale=true;
  function parameters(){const query=new URLSearchParams(keys.map(key=>[key,String(lookups.value(key)).trim()]));if(lookups.selected('tercero'))query.set('terceroExacto','true');return query;}
  function message(text,error=false){status.textContent=text;status.dataset.error=String(error);}
  function buttons(){
    const disabled=busy||exporting||stale||!report||companyId()!==company;
    excel.disabled=disabled;print.disabled=disabled;get('Previous').disabled=disabled||report.pagina<=1;get('Next').disabled=disabled||report.pagina>=report.totalPaginas;
    get('Detail').setAttribute('aria-busy',String(busy));
  }
  function invalidate(){clearTimeout(timer);controller?.abort();version++;stale=true;busy=false;buttons();}
  function changed(){if(!stale&&report&&parameters().toString()===loadedFilters)return;invalidate();timer=setTimeout(()=>load(1),300);}
  function render(data){
    root.querySelectorAll('[data-collection-total]').forEach(node=>{const key=node.dataset.collectionTotal;node.textContent=key==='comprobantes'?number(data.resumen[key]):money(data.resumen[key]);});
    get('Sources').innerHTML=data.fuentes.length?data.fuentes.map(row=>`<tr><td><button type="button" class="cash-report-account" data-collection-source="${esc(row.fuente)}">${esc(row.fuente)}<small>${esc(row.nombre)}</small></button></td><td class="number">${number(row.comprobantes)}</td>${['abonos','debitos','neto'].map(key=>`<td class="number">${money(row[key])}</td>`).join('')}</tr>`).join(''):'<tr><td colspan="5" class="cash-report-empty">No hay aplicaciones para estos filtros.</td></tr>';
    get('Rows').innerHTML=data.aplicaciones.length?data.aplicaciones.map(row=>`<tr><td>${day(row.fecha)}</td><td class="collection-document">${esc(row.fuente)} · ${esc(row.comprobante)}<small>${esc(row.nombreFuente)}</small><small>${esc(row.periodo)}</small></td><td>${esc(row.cliente||'Sin tercero')}<small>${esc(row.nit)}</small></td><td>${esc(row.tipoFactura)} ${esc(row.factura||'Sin referencia')}<small>Vence ${day(row.vencimiento)}</small>${row.referencia?`<small>Ref. ${esc(row.referencia)}</small>`:''}</td><td>${esc(row.cuenta)}<small>${esc(row.centroCosto||'Sin centro')} ${esc(row.nombreCentro)}</small><small>${esc(row.unidadNegocio)}</small></td><td class="number">${money(row.abono)}</td><td class="number ${row.debito?'collection-debit':''}">${money(row.debito)}</td><td class="number">${money(row.neto)}</td></tr>`).join(''):'<tr><td colspan="8" class="cash-report-empty">No hay aplicaciones en el período seleccionado.</td></tr>';
    get('Count').textContent=`${number(data.resumen.aplicaciones)} aplicaciones · ${number(data.resumen.clientes)} clientes · ${number(data.resumen.comprobantes)} comprobantes`;
    get('Page').textContent=`Página ${data.pagina} de ${data.totalPaginas} · ${data.tamanoPagina} aplicaciones por página`;
    message(`Contabilidad · ${day(data.desde)} al ${day(data.hasta)} · Actualizado ${new Date(data.generadoEnUtc).toLocaleTimeString('es-CO',{timeZone:'America/Bogota',hour:'2-digit',minute:'2-digit'})}`);
  }
  async function load(page=1,manual=false){
    invalidate();const current=version,id=companyId();
    if(!id||!(manual?form.reportValidity():form.checkValidity()))return;
    company=id;controller=new AbortController();busy=true;buttons();message('Consultando recaudo de cartera…');
    const query=parameters(),requestFilters=query.toString();query.set('pagina',page);
    try{
      const data=await apiRequest(`/api/v1/companies/${id}/collections-report?${query}`,{cache:'no-store',signal:controller.signal});
      if(current!==version||companyId()!==id)return;
      report=data;loadedFilters=requestFilters;stale=false;render(data);
    }catch(error){if(current===version&&error.name!=='AbortError')message(error.message,true);}
    finally{if(current===version){busy=false;buttons();}}
  }
  form.addEventListener('submit',event=>{event.preventDefault();lookups.closeAll();void load(1,true);});
  form.addEventListener('change',changed);
  form.addEventListener('input',event=>{
    if(['cuenta','tercero','centro','fuente'].includes(event.target.name)){
      invalidate();if(!event.target.value.trim())timer=setTimeout(()=>load(1),300);
    }else changed();
  });
  get('Previous').addEventListener('click',()=>load(report.pagina-1));get('Next').addEventListener('click',()=>load(report.pagina+1));
  get('Sources').addEventListener('click',event=>{const source=event.target.closest('[data-collection-source]');if(source){form.elements.fuente.value=source.dataset.collectionSource;form.elements.fuente.removeAttribute('title');changed();}});
  function reset(){
    invalidate();exportVersion++;report=null;company=null;loadedFilters=null;exporting=false;form.reset();lookups.reset();
    root.querySelectorAll('[data-collection-total]').forEach(node=>node.textContent='—');
    get('Sources').innerHTML='<tr><td colspan="5" class="cash-report-empty">El resumen aparecerá al consultar.</td></tr>';
    get('Rows').innerHTML='<tr><td colspan="8" class="cash-report-empty">Las aplicaciones aparecerán al consultar.</td></tr>';
    get('Page').textContent='Sin consulta';get('Count').textContent='Por cliente, factura y vencimiento.';message('Selecciona un período para consultar.');buttons();
  }
  function show(){
    if(!hasPermission('CONTABILIDAD.INFORMES.CONSULTAR'))return;
    hideWorkspaces();root.hidden=false;document.querySelectorAll('.nav-subitem.active').forEach(node=>node.classList.remove('active'));nav.classList.add('active');
    document.querySelector('.breadcrumb span').textContent='Informes';elements.breadcrumbCurrent.textContent='Recaudo de cartera';
    const id=companyId();if(company===id&&report){buttons();return;}
    reset();company=id;const today=new Date().toLocaleDateString('sv-SE',{timeZone:'America/Bogota'});
    form.elements.hasta.value=today;form.elements.desde.value=today.slice(0,8)+'01';void load(1);
  }
  nav.addEventListener('click',show);window.resetCollectionsReport=reset;window.closeCollectionsReportLookups=lookups.closeAll;
  function context(){return {name:state.erpSession?.company?.name||document.querySelector('#companyName').textContent,nit:state.erpSession?.company?.nit||document.querySelector('#companyNit')?.textContent||'',
    filters:`Cliente: ${form.elements.tercero.value||'Todos'} · Cuenta: ${form.elements.cuenta.value||'Todas'} · Centro: ${form.elements.centro.value||'Todos'} · Fuente: ${form.elements.fuente.value||'Todas'} · ${form.elements.movimiento.selectedOptions[0].textContent} · Búsqueda: ${form.elements.q.value||'Sin filtro'}`};}
  function exportModel(data,scope){
    const columns=[['Fecha','date',14],['Período','text',12],['Fuente','text',12],['Nombre fuente','text',30],['Comprobante','text',20],['Línea contable','quantity',14],['NIT','text',21],['Cliente','text',36],['Código cliente','text',18],['Tipo factura','text',14],['Factura','text',22],['Vencimiento','text',16],['Referencia','text',24],['Cuenta','text',19],['Nombre cuenta','text',35],['Centro de costo','text',18],['Nombre centro','text',30],['Unidad de negocio','text',23],['Usuario contable','text',20],['Descripción','text',42],['Abono a cartera','money',24,true],['Débito de cartera','money',24,true],['Neto aplicado','money',24,true]].map(([label,type,width,total=false])=>({label,type,width,total}));
    const rows=data.aplicaciones.map(row=>[row.fecha,row.periodo,row.fuente,row.nombreFuente,row.comprobante,row.consecutivo,row.nit,row.cliente,row.codigoCliente,row.tipoFactura,row.factura,row.vencimiento,row.referencia,row.cuenta,row.nombreCuenta,row.centroCosto,row.nombreCentro,row.unidadNegocio,row.usuario,row.descripcion,row.abono,row.debito,row.neto]);
    const summary=data.resumen;
    return {view:'collections',title:'Recaudo de cartera · Nexo ERP',sheetName:'Recaudo de cartera',company:{name:scope.name,nit:scope.nit,currency:'Moneda local'},generatedAt:data.generadoEnUtc,columns,rows,totals:{20:summary.abonos,21:summary.debitos,22:summary.neto},contextRows:[
      'RECAUDO DE CARTERA · NEXO ERP',scope.name,`NIT ${scope.nit} · Moneda local de la empresa · ${data.desde} al ${data.hasta}`,scope.filters,
      'Aplicaciones de comprobantes de ingreso a cartera. El neto no representa únicamente efectivo recibido.',
      `Abonos ${money(summary.abonos)} · Débitos ${money(summary.debitos)} · Neto aplicado ${money(summary.neto)}`,
      `${number(summary.aplicaciones)} aplicaciones · ${number(summary.comprobantes)} comprobantes · ${number(summary.clientes)} clientes`,
      `Generado ${new Date(data.generadoEnUtc).toLocaleString('es-CO',{timeZone:'America/Bogota'})}`]};
  }
  function printHtml(data,scope){
    const summary=data.resumen;
    return `<!doctype html><html lang="es"><head><meta charset="utf-8"><title>Recaudo de cartera · ${esc(scope.name)}</title><style>@page{size:letter landscape;margin:10mm}body{font:10px Arial,sans-serif;color:#193e32}h1{font-size:21px;margin:7px 0}h2{font-size:12px;margin:16px 0 7px}p{margin:5px 0;overflow-wrap:anywhere}table{width:100%;border-collapse:collapse;margin:8px 0}th,td{padding:5px;border-bottom:1px solid #dce5df;text-align:left;vertical-align:top;overflow-wrap:anywhere}th{background:#e9f2ed}thead{display:table-header-group}tr{break-inside:avoid}.number{text-align:right;white-space:nowrap}small{display:block;color:#61766a;margin-top:2px}.summary{display:flex;gap:28px;margin:14px 0}.summary strong{display:block;font-size:15px;margin-top:5px}</style></head><body><p>${esc(scope.name)} · NIT ${esc(scope.nit)}</p><h1>Recaudo de cartera</h1><p>${day(data.desde)} al ${day(data.hasta)} · Moneda local</p><p>${esc(scope.filters)}</p><p>Aplicaciones de comprobantes de ingreso a cartera. El neto no representa únicamente efectivo recibido.</p><div class="summary">${[['Abonos a cartera',money(summary.abonos)],['Débitos / reversos',money(summary.debitos)],['Neto aplicado',money(summary.neto)],['Comprobantes',number(summary.comprobantes)]].map(([label,value])=>`<div>${label}<strong>${value}</strong></div>`).join('')}</div><h2>Recaudo por fuente</h2><table><thead><tr><th>Fuente</th><th>Nombre</th><th class="number">Comprobantes</th><th class="number">Abonos</th><th class="number">Débitos</th><th class="number">Neto</th></tr></thead><tbody>${data.fuentes.map(row=>`<tr><td>${esc(row.fuente)}</td><td>${esc(row.nombre)}</td><td class="number">${number(row.comprobantes)}</td>${['abonos','debitos','neto'].map(key=>`<td class="number">${money(row[key])}</td>`).join('')}</tr>`).join('')}</tbody></table><h2>${number(summary.aplicaciones)} aplicaciones · ${number(summary.clientes)} clientes</h2><table><thead><tr><th>Fecha</th><th>Comprobante</th><th>Cliente</th><th>Factura / vencimiento</th><th>Cuenta / centro</th><th class="number">Abono</th><th class="number">Débito</th><th class="number">Neto</th></tr></thead><tbody>${data.aplicaciones.map(row=>`<tr><td>${day(row.fecha)}</td><td>${esc(row.fuente)} · ${esc(row.comprobante)}<small>${esc(row.periodo)}</small></td><td>${esc(row.cliente)}<small>${esc(row.nit)}</small></td><td>${esc(row.tipoFactura)} ${esc(row.factura||'Sin referencia')}<small>${day(row.vencimiento)}</small><small>${esc(row.referencia)}</small></td><td>${esc(row.cuenta)}<small>${esc(row.centroCosto)} ${esc(row.nombreCentro)}</small></td>${['abono','debito','neto'].map(key=>`<td class="number">${money(row[key])}</td>`).join('')}</tr>`).join('')||'<tr><td colspan="8">Sin aplicaciones para estos filtros.</td></tr>'}</tbody><tfoot><tr><th colspan="5">TOTAL</th>${['abonos','debitos','neto'].map(key=>`<th class="number">${money(summary[key])}</th>`).join('')}</tr></tfoot></table><p>Generado ${esc(new Date(data.generadoEnUtc).toLocaleString('es-CO',{timeZone:'America/Bogota'}))} · Nexo ERP</p></body></html>`;
  }
  async function exportAll(kind){
    if(!report||stale||busy||exporting||companyId()!==company)return;
    const current=version,exportRequest=++exportVersion,id=companyId(),scope=context(),query=parameters();query.set('exportar','true');exporting=true;buttons();message('Preparando todas las aplicaciones de la consulta…');
    try{
      const data=await apiRequest(`/api/v1/companies/${id}/collections-report?${query}`,{cache:'no-store'});
      if(current!==version||companyId()!==id)return;
      if(kind==='excel')download(`recaudo-cartera-${data.desde}-${data.hasta}.xlsx`,window.kardexExcel.workbook(exportModel(data,scope)),'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet');
      else{
        const frame=document.createElement('iframe');frame.title='Impresión de recaudo de cartera';frame.style.cssText='position:fixed;width:1px;height:1px;right:0;bottom:0;border:0';
        frame.onload=()=>{frame.contentWindow.addEventListener('afterprint',()=>frame.remove(),{once:true});frame.contentWindow.focus();frame.contentWindow.print();setTimeout(()=>frame.remove(),90000);};frame.srcdoc=printHtml(data,scope);document.body.append(frame);
      }
      message('Reporte completo preparado con los filtros seleccionados.');
    }catch(error){if(current===version)message(error.message,true);}
    finally{if(exportRequest===exportVersion){exporting=false;buttons();}}
  }
  excel.addEventListener('click',()=>exportAll('excel'));print.addEventListener('click',()=>exportAll('print'));
  window.portfolioCollectionFormats={exportModel,printHtml};
})();
