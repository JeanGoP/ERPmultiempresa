/* Caja se consulta exclusivamente en el libro de Zeus; no se suman recibos locales. */
(() => {
  const root=document.querySelector('#cashReportModule'),nav=document.querySelector('#cashReportNav'),form=document.querySelector('#cashReportForm');
  if(!root||!nav||!form)return;
  const get=id=>document.querySelector('#cashReport'+id),status=get('Status'),excel=get('Excel'),print=get('Print');
  const money=value=>new Intl.NumberFormat('es-CO',{minimumFractionDigits:2,maximumFractionDigits:2}).format(value);
  const esc=value=>String(value??'').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
  const day=value=>/^\d{4}-\d{2}-\d{2}/.test(String(value))?String(value).slice(0,10).split('-').reverse().join('/'):String(value||'');
  let report=null,company=null,version=0,optionsVersion=0,exportVersion=0,controller=null,timer=null,busy=false,exporting=false,stale=true;
  const companyId=()=>String(state.erpSession?.company?.id||'');
  const parameters=()=>new URLSearchParams(['desde','hasta','cuenta','centro'].map(key=>[key,form.elements[key].value]));
  function buttons(){
    const invalid=busy||exporting||stale||!report||companyId()!==company;
    excel.disabled=invalid;print.disabled=invalid;
    get('Previous').disabled=invalid||report.pagina<=1;get('Next').disabled=invalid||report.pagina>=report.totalPaginas;
    get('Detail').setAttribute('aria-busy',String(busy));
  }
  function message(text,error=false){status.textContent=text;status.dataset.error=String(error);}
  function render(data){
    root.querySelectorAll('[data-cash-total]').forEach(node=>node.textContent=money(data.resumen[node.dataset.cashTotal]));
    get('Accounts').innerHTML=data.cuentas.length?data.cuentas.map(row=>`<tr><td><button type="button" class="cash-report-account" data-account="${esc(row.cuenta)}">${esc(row.cuenta)}<small>${esc(row.nombre)}</small></button></td>${['saldoInicial','ingresos','egresos','saldoFinal'].map(key=>`<td class="number">${money(row[key])}</td>`).join('')}</tr>`).join(''):'<tr><td colspan="5" class="cash-report-empty">No hay saldos ni movimientos para estos filtros.</td></tr>';
    get('Rows').innerHTML=data.movimientos.length?data.movimientos.map(row=>`<tr><td>${day(row.fecha)}</td><td>${esc(row.fuente)} · ${esc(row.documento)}<small>${esc(row.nombreFuente)}</small></td><td>${esc(row.cuenta)}<small>${esc(row.nombreCuenta)}</small></td><td>${esc(row.tercero||row.nit||'Sin tercero')}<small>${esc(row.descripcion)}</small>${row.referencia?`<small>Ref. ${esc(row.referencia)}</small>`:''}</td><td>${esc(row.centroCosto||'Sin centro')}<small>${esc(row.unidadNegocio)}</small></td><td class="number">${money(row.ingreso)}</td><td class="number">${money(row.egreso)}</td><td class="number">${money(row.saldo)}</td></tr>`).join(''):'<tr><td colspan="8" class="cash-report-empty">No hay movimientos en el período seleccionado.</td></tr>';
    get('Count').textContent=`${data.resumen.movimientos.toLocaleString('es-CO')} movimientos · Saldo acumulado por cuenta de caja`;
    get('Page').textContent=`Página ${data.pagina} de ${data.totalPaginas} · ${data.tamanoPagina} movimientos por página`;
    message(`Zeus · ${day(data.desde)} al ${day(data.hasta)} · Actualizado ${new Date(data.generadoEnUtc).toLocaleTimeString('es-CO',{timeZone:'America/Bogota',hour:'2-digit',minute:'2-digit'})}`);
  }
  async function load(page=1){
    clearTimeout(timer);controller?.abort();const current=++version,id=companyId();
    stale=true;busy=false;buttons();
    if(!id||!form.reportValidity())return;
    controller=new AbortController();busy=true;buttons();message('Consultando movimientos y saldos en Zeus…');
    const query=parameters();query.set('pagina',page);
    try{
      const data=await apiRequest(`/api/v1/companies/${id}/cash-report?${query}`,{cache:'no-store',signal:controller.signal});
      if(current!==version||companyId()!==id)return;
      report=data;company=id;stale=false;render(data);
    }catch(error){if(current===version&&error.name!=='AbortError')message(error.message,true);}
    finally{if(current===version){busy=false;buttons();}}
  }
  function changed(){controller?.abort();version++;stale=true;busy=false;buttons();clearTimeout(timer);timer=setTimeout(()=>load(1),250);}
  form.addEventListener('change',changed);form.addEventListener('submit',event=>{event.preventDefault();void load(1);});
  get('Previous').addEventListener('click',()=>load(report.pagina-1));get('Next').addEventListener('click',()=>load(report.pagina+1));
  get('Accounts').addEventListener('click',event=>{const button=event.target.closest('[data-account]');if(button){form.elements.cuenta.value=button.dataset.account;changed();}});
  function reset(){
    version++;optionsVersion++;exportVersion++;controller?.abort();clearTimeout(timer);report=null;company=null;busy=false;exporting=false;stale=true;
    form.reset();form.elements.cuenta.replaceChildren(new Option('Todas las cajas',''));form.elements.centro.replaceChildren(new Option('Todos los centros',''),new Option('Sin centro de costo','__SIN_CENTRO__'));
    root.querySelectorAll('[data-cash-total]').forEach(node=>node.textContent='—');
    get('Accounts').innerHTML='<tr><td colspan="5" class="cash-report-empty">Los saldos aparecerán al consultar.</td></tr>';
    get('Rows').innerHTML='<tr><td colspan="8" class="cash-report-empty">Los movimientos aparecerán al consultar.</td></tr>';
    get('Count').textContent='Detalle contable de las cuentas de caja (1105).';get('Page').textContent='Sin consulta';message('Selecciona un período para consultar.');buttons();
  }
  async function show(){
    if(!hasPermission('CONTABILIDAD.INFORMES.CONSULTAR'))return;
    hideWorkspaces();root.hidden=false;document.querySelectorAll('.nav-subitem.active').forEach(node=>node.classList.remove('active'));nav.classList.add('active');
    document.querySelector('.breadcrumb span').textContent='Informes';elements.breadcrumbCurrent.textContent='Reporte de Caja';
    const id=companyId();if(company===id&&report){buttons();return;}
    reset();company=id;
    const today=new Date().toLocaleDateString('sv-SE',{timeZone:'America/Bogota'});form.elements.hasta.value=today;form.elements.desde.value=today.slice(0,8)+'01';
    const current=++version,optionsRequest=optionsVersion;message('Cargando cuentas de caja de Zeus…');
    try{
      const options=await apiRequest(`/api/v1/companies/${id}/cash-report/options`,{cache:'no-store'});
      if(optionsRequest!==optionsVersion||companyId()!==id)return;
      for(const row of options.cuentas)form.elements.cuenta.add(new Option(`${row.codigo} · ${row.nombre}`,row.codigo));
      for(const row of options.centros)form.elements.centro.add(new Option(`${row.codigo} · ${row.nombre}`,row.codigo));
      if(current===version)await load(1);
    }catch(error){if(current===version)message(error.message,true);}
  }
  nav.addEventListener('click',show);window.resetCashReport=reset;
  function context(data){return {name:state.erpSession?.company?.name||document.querySelector('#companyName').textContent,nit:state.erpSession?.company?.nit||document.querySelector('#companyNit')?.textContent||'',cash:form.elements.cuenta.selectedOptions[0].textContent,center:form.elements.centro.selectedOptions[0].textContent};}
  function exportModel(data,scope){
    const columns=[['Fecha','date',14],['Tipo','text',20],['Fuente','text',12],['Documento','text',18],['Cuenta','text',18],['Nombre cuenta','text',30],['NIT','text',20],['Tercero','text',35],['Descripción','text',42],['Referencia','text',24],['Centro de costo','text',20],['Unidad de negocio','text',22],['Usuario Zeus','text',20],['Ingreso','money',23,true],['Egreso','money',23,true],['Saldo de caja','money',23]].map(([label,type,width,total=false])=>({label,type,width,total}));
    const rows=[];
    for(const account of data.cuentas){
      rows.push([data.desde,'SALDO INICIAL','','',account.cuenta,account.nombre,'','','','','','','',0,0,account.saldoInicial]);
      for(const row of data.movimientos.filter(row=>row.cuenta===account.cuenta))rows.push([row.fecha,'MOVIMIENTO',row.fuente,row.documento,row.cuenta,row.nombreCuenta,row.nit,row.tercero,row.descripcion,row.referencia,row.centroCosto,row.unidadNegocio,row.usuario,row.ingreso,row.egreso,row.saldo]);
      rows.push([data.hasta,'SALDO FINAL','','',account.cuenta,account.nombre,'','','','','','','',0,0,account.saldoFinal]);
    }
    const summary=data.resumen;
    return {view:'cash',title:'Reporte de Caja · Zeus',sheetName:'Caja',company:{name:scope.name,nit:scope.nit,currency:'local de Zeus'},generatedAt:data.generadoEnUtc,columns,rows,totals:{13:summary.ingresos,14:summary.egresos},contextRows:['REPORTE DE CAJA · ZEUS',scope.name,`NIT ${scope.nit} · Valores en moneda local de Zeus`,`Desde ${data.desde} · Hasta ${data.hasta}`,`Caja: ${scope.cash} · Centro: ${scope.center}`,`Inicial: ${money(summary.saldoInicial)} · Ingresos: ${money(summary.ingresos)} · Egresos: ${money(summary.egresos)} · Final: ${money(summary.saldoFinal)}`,`${summary.movimientos} movimientos · Incluye saldos por cuenta y todo el detalle filtrado`,`Generado ${new Date(data.generadoEnUtc).toLocaleString('es-CO',{timeZone:'America/Bogota'})}`]};
  }
  function printHtml(data,scope){
    const headers=['Fecha','Documento','Cuenta','Tercero / concepto','Centro / unidad','Ingreso','Egreso','Saldo de caja'];
    return `<!doctype html><html lang="es"><head><meta charset="utf-8"><title>Reporte de Caja · ${esc(scope.name)}</title><style>@page{size:letter landscape;margin:10mm}body{font:10px Arial,sans-serif;color:#173d31}h1{font-size:21px;margin:6px 0}h2{font-size:12px;margin:17px 0 7px}p{margin:5px 0}table{border-collapse:collapse;width:100%;margin-top:8px}th,td{padding:5px;border-bottom:1px solid #dce5df;text-align:left;vertical-align:top;overflow-wrap:anywhere}th{background:#eaf2ee}thead{display:table-header-group}tr{break-inside:avoid}.number{text-align:right;white-space:nowrap}small{display:block;color:#63766c;margin-top:2px}.summary{display:flex;gap:25px;margin:15px 0}.summary strong{display:block;font-size:15px;margin-top:4px}</style></head><body><p>${esc(scope.name)} · NIT ${esc(scope.nit)}</p><h1>Reporte de Caja</h1><p>${day(data.desde)} al ${day(data.hasta)} · ${esc(scope.cash)} · ${esc(scope.center)}</p><p>Fuente: Zeus · Moneda local · Generado ${esc(new Date(data.generadoEnUtc).toLocaleString('es-CO',{timeZone:'America/Bogota'}))}</p><div class="summary">${[['Saldo inicial','saldoInicial'],['Ingresos','ingresos'],['Egresos','egresos'],['Saldo final','saldoFinal']].map(([label,key])=>`<div>${label}<strong>${money(data.resumen[key])}</strong></div>`).join('')}</div><h2>Saldos por caja</h2><table><thead><tr><th>Cuenta</th><th>Nombre</th><th>Saldo inicial</th><th>Ingresos</th><th>Egresos</th><th>Saldo final</th></tr></thead><tbody>${data.cuentas.map(row=>`<tr><td>${esc(row.cuenta)}</td><td>${esc(row.nombre)}</td>${['saldoInicial','ingresos','egresos','saldoFinal'].map(key=>`<td class="number">${money(row[key])}</td>`).join('')}</tr>`).join('')}</tbody></table><h2>${data.resumen.movimientos} movimientos de caja</h2><table><thead><tr>${headers.map(x=>`<th>${x}</th>`).join('')}</tr></thead><tbody>${data.movimientos.map(row=>`<tr><td>${day(row.fecha)}</td><td>${esc(row.fuente)} · ${esc(row.documento)}</td><td>${esc(row.cuenta)}</td><td>${esc(row.tercero||row.nit)}<small>${esc(row.descripcion)}</small>${row.referencia?`<small>Ref. ${esc(row.referencia)}</small>`:''}</td><td>${esc(row.centroCosto||'Sin centro')}<small>${esc(row.unidadNegocio)}</small></td>${['ingreso','egreso','saldo'].map(key=>`<td class="number">${money(row[key])}</td>`).join('')}</tr>`).join('')||'<tr><td colspan="8">Sin movimientos en el período.</td></tr>'}</tbody></table></body></html>`;
  }
  async function exportAll(kind){
    if(!report||stale||busy||exporting||companyId()!==company)return;
    const current=version,exportRequest=++exportVersion,id=companyId(),scope=context(report),query=parameters();query.set('exportar','true');exporting=true;buttons();message('Preparando todos los movimientos de la consulta…');
    try{
      const data=await apiRequest(`/api/v1/companies/${id}/cash-report?${query}`,{cache:'no-store'});
      if(current!==version||companyId()!==id)return;
      if(kind==='excel')download(`caja-zeus-${data.desde}-${data.hasta}.xlsx`,window.kardexExcel.workbook(exportModel(data,scope)),'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet');
      else{
        const frame=document.createElement('iframe');frame.title='Impresión de Caja';frame.style.cssText='position:fixed;width:1px;height:1px;right:0;bottom:0;border:0';
        frame.onload=()=>{frame.contentWindow.addEventListener('afterprint',()=>frame.remove(),{once:true});frame.contentWindow.focus();frame.contentWindow.print();setTimeout(()=>frame.remove(),90000);};
        frame.srcdoc=printHtml(data,scope);document.body.append(frame);
      }
      message('Reporte completo preparado con los filtros seleccionados.');
    }catch(error){if(current===version)message(error.message,true);}
    finally{if(exportRequest===exportVersion){exporting=false;buttons();}}
  }
  excel.addEventListener('click',()=>exportAll('excel'));print.addEventListener('click',()=>exportAll('print'));
  window.cashReportFormats={exportModel,printHtml};
})();
