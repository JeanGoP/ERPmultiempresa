/* Saldos bancarios del libro contable, en moneda local. */
(() => {
  const root=document.querySelector('#bankReportModule'),nav=document.querySelector('#bankReportNav'),form=document.querySelector('#bankReportForm');
  if(!root||!nav||!form)return;
  const get=id=>document.querySelector('#bankReport'+id),status=get('Status'),excel=get('Excel'),print=get('Print');
  const lookups=window.createAccountingReportLookups(form),keys=['desde','hasta','banco','cuenta','centro'];
  const money=value=>new Intl.NumberFormat('es-CO',{minimumFractionDigits:2,maximumFractionDigits:2}).format(value);
  const number=value=>new Intl.NumberFormat('es-CO',{maximumFractionDigits:0}).format(value);
  const esc=value=>String(value??'').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
  const day=value=>/^\d{4}-\d{2}-\d{2}/.test(String(value))?String(value).slice(0,10).split('-').reverse().join('/'):'—';
  const companyId=()=>String(state.erpSession?.company?.id||'');
  let report=null,company=null,loadedFilters=null,version=0,exportVersion=0,controller=null,timer=null,busy=false,exporting=false,stale=true;
  const parameters=()=>new URLSearchParams(keys.map(key=>[key,String(lookups.value(key)).trim()]));
  function message(text,error=false){status.textContent=text;status.dataset.error=String(error);}
  function buttons(){const disabled=busy||exporting||stale||!report||companyId()!==company;excel.disabled=disabled;print.disabled=disabled;get('Previous').disabled=disabled||report.pagina<=1;get('Next').disabled=disabled||report.pagina>=report.totalPaginas;get('Detail').setAttribute('aria-busy',String(busy));}
  function invalidate(){clearTimeout(timer);controller?.abort();version++;stale=true;busy=false;buttons();}
  function changed(){if(!stale&&report&&parameters().toString()===loadedFilters)return;invalidate();timer=setTimeout(()=>load(1),300);}
  function render(data){
    root.querySelectorAll('[data-bank-total]').forEach(node=>node.textContent=money(data.resumen[node.dataset.bankTotal]));
    get('Accounts').innerHTML=data.cuentas.length?data.cuentas.map(row=>`<tr><td>${esc(row.banco||row.bancoCodigo||'Sin banco asociado')}<small>${esc(row.cuentaBancaria||'Sin número registrado')}</small></td><td><button type="button" class="cash-report-account" data-bank-account="${esc(row.cuenta)}">${esc(row.cuenta)}<small>${esc(row.nombre)}</small></button></td>${['saldoInicial','ingresos','egresos','saldoFinal'].map(key=>`<td class="number">${money(row[key])}</td>`).join('')}</tr>`).join(''):'<tr><td colspan="6" class="cash-report-empty">No hay saldos ni movimientos para estos filtros.</td></tr>';
    get('Rows').innerHTML=data.movimientos.length?data.movimientos.map(row=>`<tr><td>${day(row.fecha)}</td><td class="bank-report-document">${esc(row.fuente)} · ${esc(row.documento)}<small>${esc(row.nombreFuente)}</small><small>${esc(row.periodo)}</small></td><td>${esc(row.banco||row.bancoCodigo||'Sin banco asociado')}<small>${esc(row.cuentaBancaria)}</small><small>${esc(row.cuenta)} · ${esc(row.nombreCuenta)}</small></td><td>${esc(row.tercero||row.nit||'Sin tercero')}<small>${esc(row.descripcion)}</small>${row.referencia?`<small>Ref. ${esc(row.referencia)}</small>`:''}${row.soporte?`<small>Cheque / soporte: ${esc(row.soporte)}</small>`:''}${row.centroCosto?`<small>${esc(row.centroCosto)} · ${esc(row.nombreCentro)}</small>`:''}</td>${['ingreso','egreso','saldo'].map(key=>`<td class="number">${money(row[key])}</td>`).join('')}</tr>`).join(''):'<tr><td colspan="7" class="cash-report-empty">No hay movimientos en el período seleccionado.</td></tr>';
    get('Count').textContent=`${number(data.resumen.movimientos)} movimientos · Saldo por cuenta para los filtros seleccionados`;
    get('Page').textContent=`Página ${data.pagina} de ${data.totalPaginas} · ${data.tamanoPagina} movimientos por página`;
    message(`Contabilidad · ${day(data.desde)} al ${day(data.hasta)} · Actualizado ${new Date(data.generadoEnUtc).toLocaleTimeString('es-CO',{timeZone:'America/Bogota',hour:'2-digit',minute:'2-digit'})}`);
  }
  async function load(page=1,manual=false){
    invalidate();const current=version,id=companyId();if(!id||!(manual?form.reportValidity():form.checkValidity()))return;
    company=id;controller=new AbortController();busy=true;buttons();message('Consultando saldos y movimientos bancarios…');
    const query=parameters(),requestFilters=query.toString();query.set('pagina',page);
    try{const data=await apiRequest(`/api/v1/companies/${id}/bank-report?${query}`,{cache:'no-store',signal:controller.signal});if(current!==version||companyId()!==id)return;report=data;loadedFilters=requestFilters;stale=false;render(data);}
    catch(error){if(current===version&&error.name!=='AbortError')message(error.message,true);}
    finally{if(current===version){busy=false;buttons();}}
  }
  form.addEventListener('submit',event=>{event.preventDefault();lookups.closeAll();void load(1,true);});form.addEventListener('change',changed);
  form.addEventListener('input',event=>{if(['banco','cuenta','centro'].includes(event.target.name)){invalidate();if(!event.target.value.trim())timer=setTimeout(()=>load(1),300);}else changed();});
  get('Previous').addEventListener('click',()=>load(report.pagina-1));get('Next').addEventListener('click',()=>load(report.pagina+1));
  get('Accounts').addEventListener('click',event=>{const button=event.target.closest('[data-bank-account]');if(button){form.elements.cuenta.value=button.dataset.bankAccount;form.elements.cuenta.removeAttribute('title');changed();}});
  function reset(){
    invalidate();exportVersion++;report=null;company=null;loadedFilters=null;exporting=false;form.reset();lookups.reset();root.querySelectorAll('[data-bank-total]').forEach(node=>node.textContent='—');
    get('Accounts').innerHTML='<tr><td colspan="6" class="cash-report-empty">Los saldos aparecerán al consultar.</td></tr>';get('Rows').innerHTML='<tr><td colspan="7" class="cash-report-empty">Los movimientos aparecerán al consultar.</td></tr>';
    get('Count').textContent='Saldo por cuenta para los filtros seleccionados.';get('Page').textContent='Sin consulta';message('Selecciona un período para consultar.');buttons();
  }
  function show(){
    if(!hasPermission('CONTABILIDAD.INFORMES.CONSULTAR'))return;hideWorkspaces();root.hidden=false;document.querySelectorAll('.nav-subitem.active').forEach(node=>node.classList.remove('active'));nav.classList.add('active');
    document.querySelector('.breadcrumb span').textContent='Informes';elements.breadcrumbCurrent.textContent='Reporte de Bancos';const id=companyId();if(company===id&&report){buttons();return;}
    reset();company=id;const today=new Date().toLocaleDateString('sv-SE',{timeZone:'America/Bogota'});form.elements.hasta.value=today;form.elements.desde.value=today.slice(0,8)+'01';void load(1);
  }
  nav.addEventListener('click',show);window.resetBankReport=reset;window.closeBankReportLookups=lookups.closeAll;
  function context(){return {name:state.erpSession?.company?.name||document.querySelector('#companyName').textContent,nit:state.erpSession?.company?.nit||document.querySelector('#companyNit')?.textContent||'',filters:`Banco: ${form.elements.banco.value||'Todos'} · Cuenta: ${form.elements.cuenta.value||'Todas'} · Centro: ${form.elements.centro.value||'Todos'}`};}
  function exportModel(data,scope){
    const columns=[['Fecha','date',14],['Tipo','text',20],['Período','text',12],['Fuente','text',12],['Documento','text',19],['Línea contable','quantity',14],['Cuenta contable','text',20],['Nombre cuenta','text',34],['Código banco','text',15],['Banco','text',28],['Cuenta bancaria','text',24],['NIT','text',21],['Tercero','text',35],['Centro de costo','text',19],['Nombre centro','text',28],['Descripción','text',42],['Referencia','text',25],['Cheque / soporte','text',30],['Código de conciliación','text',25],['Unidad de negocio','text',24],['Usuario contable','text',20],['Entradas','money',24,true],['Salidas','money',24,true],['Saldo de cuenta','money',24]].map(([label,type,width,total=false])=>({label,type,width,total}));
    const rows=[],balanceRow=(account,type,date,value)=>{const row=new Array(columns.length).fill('');row[0]=date;row[1]=type;row[6]=account.cuenta;row[7]=account.nombre;row[8]=account.bancoCodigo;row[9]=account.banco;row[10]=account.cuentaBancaria;row[21]=0;row[22]=0;row[23]=value;return row;};
    for(const account of data.cuentas){rows.push(balanceRow(account,'SALDO INICIAL',data.desde,account.saldoInicial));for(const row of data.movimientos.filter(row=>row.cuenta===account.cuenta))rows.push([row.fecha,'MOVIMIENTO',row.periodo,row.fuente,row.documento,row.consecutivo,row.cuenta,row.nombreCuenta,row.bancoCodigo,row.banco,row.cuentaBancaria,row.nit,row.tercero,row.centroCosto,row.nombreCentro,row.descripcion,row.referencia,row.soporte,row.conciliacion,row.unidadNegocio,row.usuario,row.ingreso,row.egreso,row.saldo]);rows.push(balanceRow(account,'SALDO FINAL',data.hasta,account.saldoFinal));}
    const summary=data.resumen;
    return {view:'banks',title:'Reporte de Bancos · Nexo ERP',sheetName:'Bancos',company:{name:scope.name,nit:scope.nit,currency:'Moneda local'},generatedAt:data.generadoEnUtc,columns,rows,totals:{21:summary.ingresos,22:summary.egresos},contextRows:[
      'REPORTE DE BANCOS · NEXO ERP',scope.name,`NIT ${scope.nit} · Valores en moneda local de la empresa`,`Desde ${data.desde} · Hasta ${data.hasta}`,scope.filters,
      `Inicial ${money(summary.saldoInicial)} · Entradas ${money(summary.ingresos)} · Salidas ${money(summary.egresos)} · Final ${money(summary.saldoFinal)}`,
      `${number(summary.movimientos)} movimientos · Incluye saldos por cuenta y traslados entre bancos`,
      `Generado ${new Date(data.generadoEnUtc).toLocaleString('es-CO',{timeZone:'America/Bogota'})}`]};
  }
  function printHtml(data,scope){
    return `<!doctype html><html lang="es"><head><meta charset="utf-8"><title>Reporte de Bancos · ${esc(scope.name)}</title><style>@page{size:letter landscape;margin:10mm}body{font:10px Arial,sans-serif;color:#193e32}h1{font-size:21px;margin:7px 0}h2{font-size:12px;margin:16px 0 7px}p{margin:5px 0;overflow-wrap:anywhere}table{width:100%;border-collapse:collapse;margin-top:8px}th,td{padding:5px;border-bottom:1px solid #dce5df;text-align:left;vertical-align:top;overflow-wrap:anywhere}th{background:#e9f2ed}thead{display:table-header-group}tr{break-inside:avoid}.number{text-align:right;white-space:nowrap}small{display:block;color:#61766a;margin-top:2px}.summary{display:flex;gap:28px;margin:14px 0}.summary strong{display:block;font-size:15px;margin-top:5px}</style></head><body><p>${esc(scope.name)} · NIT ${esc(scope.nit)}</p><h1>Reporte de Bancos</h1><p>${day(data.desde)} al ${day(data.hasta)} · Moneda local</p><p>${esc(scope.filters)}</p><div class="summary">${[['Saldo inicial','saldoInicial'],['Entradas','ingresos'],['Salidas','egresos'],['Saldo final','saldoFinal']].map(([label,key])=>`<div>${label}<strong>${money(data.resumen[key])}</strong></div>`).join('')}</div><h2>Saldos por cuenta bancaria</h2><table><thead><tr><th>Banco / cuenta bancaria</th><th>Cuenta contable</th><th class="number">Saldo inicial</th><th class="number">Entradas</th><th class="number">Salidas</th><th class="number">Saldo final</th></tr></thead><tbody>${data.cuentas.map(row=>`<tr><td>${esc(row.banco||row.bancoCodigo||'Sin banco asociado')}<small>${esc(row.cuentaBancaria)}</small></td><td>${esc(row.cuenta)}<small>${esc(row.nombre)}</small></td>${['saldoInicial','ingresos','egresos','saldoFinal'].map(key=>`<td class="number">${money(row[key])}</td>`).join('')}</tr>`).join('')}</tbody></table><h2>${number(data.resumen.movimientos)} movimientos bancarios</h2><table><thead><tr><th>Fecha</th><th>Documento contable</th><th>Banco / cuenta</th><th>Tercero / concepto / referencia</th><th class="number">Entrada</th><th class="number">Salida</th><th class="number">Saldo de cuenta</th></tr></thead><tbody>${data.movimientos.map(row=>`<tr><td>${day(row.fecha)}</td><td>${esc(row.fuente)} · ${esc(row.documento)}<small>${esc(row.periodo)}</small></td><td>${esc(row.banco||row.bancoCodigo||'Sin banco asociado')}<small>${esc(row.cuentaBancaria)}</small><small>${esc(row.cuenta)}</small></td><td>${esc(row.tercero||row.nit||'Sin tercero')}<small>${esc(row.descripcion)}</small>${row.referencia?`<small>Ref. ${esc(row.referencia)}</small>`:''}${row.soporte?`<small>Cheque / soporte: ${esc(row.soporte)}</small>`:''}<small>${esc(row.centroCosto)} ${esc(row.nombreCentro)}</small></td>${['ingreso','egreso','saldo'].map(key=>`<td class="number">${money(row[key])}</td>`).join('')}</tr>`).join('')||'<tr><td colspan="7">Sin movimientos para estos filtros.</td></tr>'}</tbody><tfoot><tr><th colspan="4">TOTAL DEL PERÍODO</th><th class="number">${money(data.resumen.ingresos)}</th><th class="number">${money(data.resumen.egresos)}</th><th></th></tr></tfoot></table><p>Movimientos del libro contable. Incluye traslados registrados entre cuentas bancarias.</p><p>Generado ${esc(new Date(data.generadoEnUtc).toLocaleString('es-CO',{timeZone:'America/Bogota'}))} · Nexo ERP</p></body></html>`;
  }
  async function exportAll(kind){
    if(!report||stale||busy||exporting||companyId()!==company)return;
    const current=version,exportRequest=++exportVersion,id=companyId(),scope=context(),query=parameters();query.set('exportar','true');exporting=true;buttons();message('Preparando todos los movimientos de la consulta…');
    try{const data=await apiRequest(`/api/v1/companies/${id}/bank-report?${query}`,{cache:'no-store'});if(current!==version||companyId()!==id)return;
      if(kind==='excel')download(`reporte-bancos-${data.desde}-${data.hasta}.xlsx`,window.kardexExcel.workbook(exportModel(data,scope)),'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet');
      else{const frame=document.createElement('iframe');frame.title='Impresión de Bancos';frame.style.cssText='position:fixed;width:1px;height:1px;right:0;bottom:0;border:0';frame.onload=()=>{frame.contentWindow.addEventListener('afterprint',()=>frame.remove(),{once:true});frame.contentWindow.focus();frame.contentWindow.print();setTimeout(()=>frame.remove(),90000);};frame.srcdoc=printHtml(data,scope);document.body.append(frame);}
      message('Reporte completo preparado con los filtros seleccionados.');
    }catch(error){if(current===version)message(error.message,true);}finally{if(exportRequest===exportVersion){exporting=false;buttons();}}
  }
  excel.addEventListener('click',()=>exportAll('excel'));print.addEventListener('click',()=>exportAll('print'));window.bankReportFormats={exportModel,printHtml};
})();
