/* Existencias actuales de Nexo por bodega y proveedor de origen. */
(() => {
  const root=document.querySelector('#inventoryConsolidatedModule'),nav=document.querySelector('#inventoryConsolidatedNav'),form=document.querySelector('#inventoryConsolidatedForm');
  if(!root||!nav||!form)return;
  const get=id=>document.querySelector('#inventoryConsolidated'+id),status=get('Status'),excel=get('Excel'),print=get('Print');
  async function lookupWarehouse(id,query,signal){
    const catalog=await loadWarehouseCatalog(id,signal);
    const rows=availableWarehouseRows(catalog);
    if(!rows.length)throw new Error(warehouseCatalogMessage(catalog,true));
    const terms=foldSupplierSearch(query).split(/\s+/);
    const matching=rows.filter(row=>terms.every(term=>foldSupplierSearch(`${row.codigo} ${row.nombre}`).includes(term)));
    return {items:matching.map(row=>({valor:row.bodegaId,codigo:row.codigo,nombre:row.nombre}))};
  }
  const lookups=window.createAccountingReportLookups(form,{bodega:lookupWarehouse}),lookupKeys=['bodega','marca','proveedor'],keys=[...lookupKeys,'tipo','q'];
  const quantity=value=>new Intl.NumberFormat('es-CO',{maximumFractionDigits:6}).format(value);
  const money=value=>new Intl.NumberFormat('es-CO',{minimumFractionDigits:2,maximumFractionDigits:2}).format(value);
  const esc=value=>String(value??'').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
  const types={MOTO:'Motos',ELECTRO:'Electrodomésticos',REPUESTO:'Repuestos',OTRO:'Otros',SIN_CLASIFICAR:'Sin clasificar'};
  const companyId=()=>String(state.erpSession?.company?.id||'');
  let report=null,company=null,loadedFilters=null,version=0,exportVersion=0,controller=null,timer=null,busy=false,exporting=false,stale=true,suppressReset=false;
  const parameters=()=>new URLSearchParams(keys.map(key=>[key,String(lookups.value(key)).trim()]));
  const selectionsReady=()=>lookupKeys.every(key=>!form.elements[key].value.trim()||lookups.selected(key));
  function message(text,error=false){status.textContent=text;status.dataset.error=String(error);}
  function buttons(){const disabled=busy||exporting||stale||!report||companyId()!==company;excel.disabled=disabled;print.disabled=disabled;get('Previous').disabled=disabled||report.pagina<=1;get('Next').disabled=disabled||report.pagina>=report.totalPaginas;get('Detail').setAttribute('aria-busy',String(busy));}
  function invalidate(){clearTimeout(timer);controller?.abort();version++;stale=true;busy=false;buttons();}
  function changed(){if(!selectionsReady()){invalidate();return;}if(!stale&&report&&parameters().toString()===loadedFilters)return;invalidate();timer=setTimeout(()=>load(1),300);}
  function qualityText(data){const q=data.calidad,parts=[];if(q.sinTipo)parts.push(`${quantity(q.sinTipo)} referencias sin tipo de inventario`);if(q.sinMarca)parts.push(`${quantity(q.sinMarca)} sin marca`);return [parts.length?`En las bodegas seleccionadas hay ${parts.join(' y ')}. Completa estos datos en Artículos y servicios.`:'',q.origenPorRevisar?`${quantity(q.origenPorRevisar)} saldos requieren revisar su origen; se muestran completos sin atribuirlos a un proveedor.`:''].filter(Boolean).join(' ');}
  function render(data){
    root.querySelectorAll('[data-consolidated-total]').forEach(node=>node.textContent=(node.dataset.consolidatedTotal==='valor'?money:quantity)(data.resumen[node.dataset.consolidatedTotal]));
    get('Warehouses').innerHTML=data.bodegas.length?data.bodegas.map(row=>`<tr><td><strong>${esc(row.codigo)}</strong> · ${esc(row.nombre)}</td><td class="number">${quantity(row.referencias)}</td><td class="number">${quantity(row.existencia)}</td><td class="number">${money(row.valor)}</td></tr>`).join(''):'<tr><td colspan="4" class="cash-report-empty">No hay existencias para estos filtros.</td></tr>';
    get('Rows').innerHTML=data.filas.length?data.filas.map(row=>`<tr><td>${esc(row.bodegaCodigo)}<small>${esc(row.bodega)}</small></td><td>${esc(row.referencia)}</td><td>${esc(row.marca)}<small>${esc(types[row.tipoInventario]||row.tipoInventario)}</small></td><td>${esc(row.producto)}</td><td${row.estadoOrigen==='POR_REVISAR'?' class="inventory-origin-warning"':''}>${esc(row.proveedor)}<small>${esc(row.proveedorNit)}</small></td><td class="number">${quantity(row.existencia)}</td><td class="number">${money(row.valor)}</td></tr>`).join(''):'<tr><td colspan="7" class="cash-report-empty">No hay existencias para estos filtros.</td></tr>';
    const note=qualityText(data);get('Quality').hidden=!note;get('Quality').querySelector('p').textContent=note;get('Classify').hidden=!hasPermission('MAESTROS.ARTICULO.ADMINISTRAR');
    get('Count').textContent=`${quantity(data.resumen.filas)} registros · Un registro por bodega, artículo y proveedor`;
    get('Page').textContent=`Página ${data.pagina} de ${data.totalPaginas} · ${data.tamanoPagina} registros por página`;
    message(`Nexo · Existencias actuales · Actualizado ${new Date(data.generadoEnUtc).toLocaleTimeString('es-CO',{timeZone:'America/Bogota',hour:'2-digit',minute:'2-digit'})}`);
  }
  async function load(page=1,manual=false){
    invalidate();const current=version,id=companyId();if(!id)return;
    if(!selectionsReady()){if(manual)message('Selecciona una coincidencia de bodega, marca o proveedor, o limpia ese campo.',true);return;}
    company=id;controller=new AbortController();busy=true;buttons();message('Consultando existencias en Nexo…');const query=parameters(),requestFilters=query.toString();query.set('pagina',page);
    try{const data=await apiRequest(`/api/v1/companies/${id}/inventory/consolidated?${query}`,{cache:'no-store',signal:controller.signal});if(current!==version||companyId()!==id)return;report=data;loadedFilters=requestFilters;stale=false;render(data);}
    catch(error){if(current===version&&error.name!=='AbortError')message(error.message,true);}
    finally{if(current===version){busy=false;buttons();}}
  }
  form.addEventListener('submit',event=>{event.preventDefault();lookups.closeAll();void load(1,true);});form.addEventListener('change',changed);
  form.addEventListener('input',event=>{if(lookupKeys.includes(event.target.name)){invalidate();if(!event.target.value.trim())changed();}else changed();});
  form.addEventListener('reset',()=>{if(suppressReset)return;invalidate();lookups.reset();timer=setTimeout(()=>load(1),0);});
  get('Previous').addEventListener('click',()=>load(report.pagina-1));get('Next').addEventListener('click',()=>load(report.pagina+1));
  get('Classify').addEventListener('click',()=>document.querySelector('.master-link[data-master-view="articles"]')?.click());
  function reset(){
    invalidate();exportVersion++;report=null;company=null;loadedFilters=null;exporting=false;suppressReset=true;form.reset();suppressReset=false;lookups.reset();root.querySelectorAll('[data-consolidated-total]').forEach(node=>node.textContent='—');
    get('Warehouses').innerHTML='<tr><td colspan="4" class="cash-report-empty">Los saldos aparecerán al consultar.</td></tr>';get('Rows').innerHTML='<tr><td colspan="7" class="cash-report-empty">Las existencias aparecerán al consultar.</td></tr>';
    get('Quality').hidden=true;get('Count').textContent='Un registro por bodega, artículo y proveedor.';get('Page').textContent='Sin consulta';message('Consulta las existencias actuales de Nexo.');buttons();
  }
  function show(){
    if(!hasPermission('INVENTARIO.CONSOLIDADO.CONSULTAR'))return;hideWorkspaces();root.hidden=false;nav.classList.add('active');document.querySelector('.breadcrumb span').textContent='Informes';elements.breadcrumbCurrent.textContent='Inventario consolidado';
    if(company!==companyId())reset();void load(report?.pagina||1);
  }
  nav.addEventListener('click',show);window.closeInventoryConsolidatedLookups=lookups.closeAll;
  window.resetInventoryConsolidated=()=>{if(company===companyId()&&report){invalidate();if(!root.hidden)void load(1);}else reset();};
  function context(){return {name:state.erpSession?.company?.name||document.querySelector('#companyName').textContent,nit:state.erpSession?.company?.nit||document.querySelector('#companyNit')?.textContent||'',filters:`Bodega: ${form.elements.bodega.value||'Todas'} · Tipo: ${form.elements.tipo.selectedOptions[0].textContent} · Marca: ${form.elements.marca.value||'Todas'} · Proveedor: ${form.elements.proveedor.value||'Todos'} · Búsqueda: ${form.elements.q.value||'Todas'}`};}
  function exportModel(data,scope){
    const columns=[['Código bodega','text',16],['Bodega','text',26],['Referencia','text',24],['Tipo de inventario','text',23],['Marca','text',24],['Producto','text',48],['NIT proveedor','text',22],['Proveedor de origen','text',40],['Estado del origen','text',24],['Existencia','quantity',20,true],['Valor inventario COP','money',26,true]].map(([label,type,width,total=false])=>({label,type,width,total}));
    return {view:'inventory-consolidated',title:'Inventario consolidado por bodega',sheetName:'Inventario por bodega',company:{name:scope.name,nit:scope.nit,currency:'COP'},generatedAt:data.generadoEnUtc,columns,
      rows:data.filas.map(r=>[r.bodegaCodigo,r.bodega,r.referencia,types[r.tipoInventario]||r.tipoInventario,r.marca,r.producto,r.proveedorNit,r.proveedor,r.estadoOrigen,r.existencia,r.valor]),totals:{9:data.resumen.existencia,10:data.resumen.valor},contextRows:[
        'INVENTARIO CONSOLIDADO POR BODEGA · NEXO',scope.name,`NIT ${scope.nit} · Valores en COP · Existencias actuales`,scope.filters,
        `${quantity(data.resumen.referencias)} referencias · ${quantity(data.resumen.bodegas)} bodegas · ${quantity(data.resumen.existencia)} unidades · Valor ${money(data.resumen.valor)}`,
        'Valoración actual de Nexo; distribución por proveedor según unidades remanentes de cada origen.',qualityText(data)||'Clasificación, marcas y orígenes completos para esta consulta.',
        `Generado ${new Date(data.generadoEnUtc).toLocaleString('es-CO',{timeZone:'America/Bogota'})}`]};
  }
  function printHtml(data,scope){
    return `<!doctype html><html lang="es"><head><meta charset="utf-8"><title>Inventario consolidado · ${esc(scope.name)}</title><style>@page{size:letter landscape;margin:10mm}body{font:10px Arial,sans-serif;color:#193e32}h1{font-size:21px;margin:7px 0}h2{font-size:13px;margin:16px 0 7px}p{margin:5px 0;overflow-wrap:anywhere}table{width:100%;border-collapse:collapse;margin-top:8px}th,td{padding:5px;border-bottom:1px solid #dce5df;text-align:left;vertical-align:top;overflow-wrap:anywhere}th{background:#e9f2ed}thead{display:table-header-group}tr{break-inside:avoid}.number{text-align:right;white-space:nowrap}small{display:block;color:#61766a;margin-top:2px}.summary{display:flex;gap:28px;margin:14px 0}.summary strong{display:block;font-size:15px;margin-top:5px}</style></head><body><p>${esc(scope.name)} · NIT ${esc(scope.nit)}</p><h1>Inventario consolidado por bodega</h1><p>Existencias actuales · Fuente: Nexo · Valores en COP</p><p>${esc(scope.filters)}</p><div class="summary">${[['Referencias','referencias'],['Bodegas','bodegas'],['Unidades','existencia'],['Valor inventario','valor']].map(([label,key])=>`<div>${label}<strong>${(key==='valor'?money:quantity)(data.resumen[key])}</strong></div>`).join('')}</div><p>${esc(qualityText(data))}</p><h2>Resumen por bodega</h2><table><thead><tr><th>Bodega</th><th class="number">Referencias</th><th class="number">Existencia</th><th class="number">Valor inventario</th></tr></thead><tbody>${data.bodegas.map(r=>`<tr><td>${esc(r.codigo)} · ${esc(r.nombre)}</td><td class="number">${quantity(r.referencias)}</td><td class="number">${quantity(r.existencia)}</td><td class="number">${money(r.valor)}</td></tr>`).join('')}</tbody></table><h2>Detalle de existencias · ${quantity(data.resumen.filas)} registros</h2><table><thead><tr><th>Bodega</th><th>Referencia</th><th>Marca / tipo</th><th>Producto</th><th>Proveedor de origen</th><th class="number">Existencia</th><th class="number">Valor inventario</th></tr></thead><tbody>${data.filas.map(r=>`<tr><td>${esc(r.bodegaCodigo)} · ${esc(r.bodega)}</td><td>${esc(r.referencia)}</td><td>${esc(r.marca)}<small>${esc(types[r.tipoInventario]||r.tipoInventario)}</small></td><td>${esc(r.producto)}</td><td>${esc(r.proveedor)}<small>${esc(r.proveedorNit)}</small></td><td class="number">${quantity(r.existencia)}</td><td class="number">${money(r.valor)}</td></tr>`).join('')||'<tr><td colspan="7">Sin existencias para estos filtros.</td></tr>'}</tbody><tfoot><tr><th colspan="5">TOTAL</th><th class="number">${quantity(data.resumen.existencia)}</th><th class="number">${money(data.resumen.valor)}</th></tr></tfoot></table><p>Valoración actual de Nexo. El valor por proveedor se distribuye según las unidades que quedan de cada origen.</p><p>Generado ${esc(new Date(data.generadoEnUtc).toLocaleString('es-CO',{timeZone:'America/Bogota'}))} · Nexo ERP</p></body></html>`;
  }
  async function exportAll(kind){
    if(!report||stale||busy||exporting||companyId()!==company)return;
    const current=version,exportRequest=++exportVersion,id=companyId(),scope=context(),query=parameters();query.set('exportar','true');exporting=true;buttons();message('Preparando todas las existencias de la consulta…');
    try{const data=await apiRequest(`/api/v1/companies/${id}/inventory/consolidated?${query}`,{cache:'no-store'});if(current!==version||companyId()!==id)return;
      if(kind==='excel')download('inventario-consolidado-nexo.xlsx',window.kardexExcel.workbook(exportModel(data,scope)),'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet');
      else{const frame=document.createElement('iframe');frame.title='Impresión de inventario consolidado';frame.style.cssText='position:fixed;width:1px;height:1px;right:0;bottom:0;border:0';frame.onload=()=>{frame.contentWindow.addEventListener('afterprint',()=>frame.remove(),{once:true});frame.contentWindow.focus();frame.contentWindow.print();setTimeout(()=>frame.remove(),90000);};frame.srcdoc=printHtml(data,scope);document.body.append(frame);}
      message('Reporte completo preparado con los filtros seleccionados.');
    }catch(error){if(current===version)message(error.message,true);}finally{if(exportRequest===exportVersion){exporting=false;buttons();}}
  }
  excel.addEventListener('click',()=>exportAll('excel'));print.addEventListener('click',()=>exportAll('print'));window.inventoryConsolidatedFormats={exportModel,printHtml};
})();
