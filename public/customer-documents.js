/* Facturas y recibos definitivos con seguimiento contable. */
(() => {
  const esc=value=>String(value??'').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
  const money=value=>new Intl.NumberFormat('es-CO',{style:'currency',currency:'COP',minimumFractionDigits:2,maximumFractionDigits:2}).format(value||0);
  const amount=value=>value==null||value===''||!Number.isFinite(Number(value))?'':new Intl.NumberFormat('es-CO',{maximumFractionDigits:2}).format(Number(value));
  const parseAmount=value=>{const text=String(value??'').trim().replace(/\s/g,'');if(!text)return 0;return Number(text.includes(',')?text.replace(/\./g,'').replace(',','.'):text.match(/\.\d{1,2}$/)?text:text.replace(/\./g,''));};
  const today=()=>new Date().toLocaleDateString('sv-SE',{timeZone:'America/Bogota'});
  const dialog=document.createElement('dialog');dialog.className='erp-dialog egreso-dialog customer-documents-dialog';document.body.append(dialog);
  const serialDialog=document.createElement('dialog');serialDialog.className='erp-dialog customer-serial-dialog';document.body.append(serialDialog);
  const catalogDialog=document.createElement('dialog');catalogDialog.className='erp-dialog customer-catalog-dialog';document.body.append(catalogDialog);
  const catalogSearch=window.customerCatalogSearch;
  const $=selector=>dialog.querySelector(selector);
  let mode='',view='create',company=0,shellMode='',shellCompany=0,token=0,busy=false,dirty=false,options=null,accounts=[],withholdingAccounts=[],dimensions=null,dimensionsError='',search='',receiptFilter='',next=null,refinancingSearch='',portfolioTypes=[];
  let operation='',client=null,lines=[],conceptLines=[],applications=[],zeusApplications=[],advances=[],foreignAdvances=[],extraInstallments=[],automaticReceiptConcept='',receiptVisibleRows=8,zeusSearch='',articleIndex=[],clientIndex=[];
  let invoiceFormToken=0,invoiceCatalogRequest=null,refreshClientSuggestions=null,refreshArticlePicker=null,refreshSerialPicker=null;
  let invoiceSetup=null;
  const endpoint=()=>`/api/v1/companies/${company}/${mode==='receipt'?'cash-receipts':'sales-invoices'}`;
  const current=t=>t===token&&dialog.open&&String(company)===String(state.erpSession?.company?.id);
  const notice=(message,error=false)=>{const area=$('[data-message]');if(area){area.textContent=message;area.classList.toggle('error',error);}};
  const clientLabel=c=>c?`${c.nombre} · ${c.identificacion}`:'';
  const portfolioLabel=value=>portfolioTypes.find(x=>x.codigo===value)?.nombre||value||'Sin clasificar';
  const productItems=invoice=>Array.isArray(invoice.articulos)?invoice.articulos.filter(Boolean).map(x=>typeof x==='string'?{nombre:x,cantidad:1,unidades:[]}:x):[];
  const productNames=invoice=>productItems(invoice).map(x=>x.nombre).filter(Boolean);
  const productIdentifiers=product=>Array.isArray(product.unidades)?product.unidades.flatMap(unit=>{
    const identifiers=[unit.chasis&&`Chasis ${unit.chasis}`,unit.vin&&`VIN ${unit.vin}`].filter(Boolean);
    return identifiers.length?identifiers:unit.serial?[`Serial ${unit.serial}`]:[];
  }):[];
  const shortText=(value,max)=>max<2?'':value.length>max?value.slice(0,max-1).trimEnd()+'…':value;
  const productForConcept=product=>{
    const identities=(product.unidades||[]).map(unit=>unit.chasis?`Chasis ${unit.chasis}`:unit.vin?`VIN ${unit.vin}`:unit.serial?`Serial ${unit.serial}`:'').filter(Boolean);
    return shortText(product.nombre||'',48)+(identities.length?` (${identities.join(', ')})`:'');
  };
  const productSummary=(names,max=76)=>{
    const each=names.length>2?28:55;
    const joined=names.map(name=>name.length>each?name.slice(0,each-1).trimEnd()+'…':name).join(', ');
    return joined.length>max?joined.slice(0,max-1).trimEnd()+'…':joined;
  };
  const portfolioOptions=(selected='',activeOnly=false)=>portfolioTypes.filter(x=>!activeOnly||x.activo||x.codigo===selected).map(x=>`<option value="${esc(x.codigo)}" ${x.codigo===selected?'selected':''}>${esc(x.nombre)}${x.activo?'':' · inactivo'}</option>`).join('');
  const loadPortfolioTypes=()=>apiRequest(`/api/v1/companies/${company}/master-data/portfolio-types`);
  function close(force=false){if(!force&&mode==='invoice'&&view!=='create'&&view!=='approvals'&&hasPermission('VENTAS.FACTURA.CONTABILIZAR')){void create();return;}if(!force&&(busy||dirty&&!confirm('¿Salir sin contabilizar el documento?')))return;token++;dirty=false;if(serialDialog.open)serialDialog.close();if(catalogDialog.open)catalogDialog.close();dialog.close();mode='';company=0;shellMode='';}
  window.resetCustomerDocuments=()=>close(true);
  dialog.addEventListener('cancel',event=>{event.preventDefault();close();});
  function shell(){
    if($('[data-content]')&&shellMode===mode&&shellCompany===company)return;
    const title=mode==='invoice'?'Facturas de venta':mode==='refinancing'?'Refinanciación de cartera':'Recibos de caja';
    dialog.innerHTML=`<div class="dialog-heading"><div><span class="dialog-kicker">${mode==='receipt'?'TESORERÍA':'VENTAS'} · ${esc(state.erpSession?.company?.name||'Empresa')}</span><h2>${title}</h2></div><button class="dialog-close" type="button" data-close aria-label="Cerrar">×</button></div>
      <form class="customer-document-search" data-search-form><label class="customer-search-query">Buscar documentos guardados<input name="buscar" maxlength="100" placeholder="Número, cliente, identificación o comprobante contable" value="${esc(search)}"></label>${mode==='receipt'?`<label class="customer-search-filter">Tipo<select name="tipo"><option value="" ${receiptFilter===''?'selected':''}>Todos</option><option value="ANTICIPO" ${receiptFilter==='ANTICIPO'?'selected':''}>Anticipos</option><option value="CARTERA" ${receiptFilter==='CARTERA'?'selected':''}>Recaudos de cartera</option><option value="NORMAL" ${receiptFilter==='NORMAL'?'selected':''}>Otros recibos</option></select></label>`:''}<button class="button secondary" type="submit">Buscar</button>${mode==='invoice'?'<button type="button" class="button secondary" data-approvals>Autorizaciones</button>':''}<button type="button" class="button primary" data-new>Nuevo</button></form>
      <div class="customer-create-nav" data-create-nav hidden><button type="button" class="button secondary" data-view-list>← Ver documentos guardados</button>${mode==='invoice'?'<button type="button" class="button secondary" data-approvals>Autorizaciones</button>':''}</div>
      <p data-message role="status" aria-live="polite"></p><div data-content></div>`;
    shellMode=mode;shellCompany=company;
    $('[data-close]').onclick=()=>close();
    $('[data-new]').onclick=()=>{if(!busy&&(!dirty||confirm('¿Descartar los datos sin contabilizar?')))void create();};
    $('[data-view-list]').onclick=()=>{if(!busy&&(!dirty||confirm('¿Salir sin contabilizar el documento?')))void listing();};
    dialog.querySelectorAll('[data-approvals]').forEach(button=>button.onclick=()=>{if(!busy&&(!dirty||confirm('¿Salir sin guardar los datos de esta factura?')))void approvalListing();});
    $('[data-search-form]').onsubmit=event=>{event.preventDefault();if(busy||dirty&&!confirm('¿Descartar el documento sin contabilizar?'))return;search=event.target.elements.buscar.value.trim();if(mode==='receipt')receiptFilter=event.target.elements.tipo.value;void listing();};
  }
  async function approvalListing(){
    const t=++token;view='approvals';dirty=false;shell();$('[data-search-form]').hidden=true;$('[data-create-nav]').hidden=true;notice('Consultando autorizaciones…');
    if(!$('[data-content]').firstElementChild)$('[data-content]').innerHTML='<p>Consultando solicitudes…</p>';
    try{
      const result=await apiRequest(`/api/v1/companies/${company}/sales-price-approvals`);if(!current(t))return;
      $('[data-content]').innerHTML=`<div class="customer-list-heading"><strong>Autorizaciones de precio y descuento</strong>${hasPermission('VENTAS.FACTURA.CONTABILIZAR')?'<button type="button" class="button secondary" data-back-create>← Volver a facturación</button>':''}</div><p class="egreso-help">La aprobación corresponde a los valores exactos solicitados. Solo quien la solicitó puede emitir la factura; si cambia el costo o la política, debe hacer otra solicitud.</p><div class="table-wrap"><table><thead><tr><th>Solicitud / factura</th><th>Excepción</th><th>Motivo</th><th>Estado</th><th>Acción</th></tr></thead><tbody>${result.items.map(x=>`<tr><td>#${x.id} · ${esc(x.numero)}<small>${esc(x.cliente)} · ${money(x.totalEstimado)}<br>${esc(x.cuotas)} cuota(s), primer vencimiento ${esc(x.primerVencimiento)} · solicitó usuario ${esc(x.solicitadoPor)}</small></td><td>${(x.excepciones||[]).map(e=>`<div>${e.tipo==='BAJO_COSTO'?'Bajo costo':'Descuento fuera de política'} · ${esc(e.articulo||e.articuloId)}<br><small>Precio ${money(e.precio)} · mínimo ${money(e.umbral)}</small></div>`).join('')}</td><td>${esc(x.motivo)}</td><td>${esc(x.estado)}${x.respuesta?`<small>${esc(x.respuesta)}</small>`:''}</td><td>${x.estado==='PENDIENTE'&&x.puedeResolver?`<button type="button" class="button secondary" data-approve="${x.id}">Aprobar</button> <button type="button" class="button secondary" data-reject="${x.id}">Rechazar</button>`:''}${x.estado==='APROBADA'&&x.propia?`<button type="button" class="button primary" data-issue="${x.id}">Emitir factura</button>`:''}${x.facturaId&&hasPermission('VENTAS.FACTURA.CONTABILIZAR')?`<button type="button" class="button secondary" data-issued="${x.facturaId}">Ver factura</button>`:''}</td></tr>`).join('')||'<tr><td colspan="5">No hay solicitudes de autorización.</td></tr>'}</tbody></table></div>`;
      $('[data-back-create]')?.addEventListener('click',()=>void create());notice('');
      dialog.querySelectorAll('[data-issued]').forEach(button=>button.onclick=()=>void viewInvoice(Number(button.dataset.issued),null));
      for(const action of ['approve','reject','issue'])dialog.querySelectorAll(`[data-${action}]`).forEach(button=>button.onclick=async()=>{
        if(busy)return;const id=Number(button.dataset[action]);let response='';
        if(action==='approve'){if(!confirm(`¿Aprobar la solicitud #${id} con los precios exactos mostrados?`))return;response=prompt('Observación de la aprobación (opcional):','')||'';}
        if(action==='reject'){response=prompt('Motivo del rechazo:','')?.trim()||'';if(!response)return;}
        if(action==='issue'&&!confirm(`¿Emitir la factura aprobada en la solicitud #${id}? Se verificarán de nuevo inventario, costo y descuento.`))return;
        busy=true;button.disabled=true;
        try{
          const result=await apiRequest(`/api/v1/companies/${company}/sales-price-approvals/${id}/${action}`,{method:'POST',...(action==='issue'?{}:{body:JSON.stringify({respuesta:response})})});
          await approvalListing();notice(action==='issue'?`Factura ${result.id} registrada en Nexo. Consulta el estado contable.`:`Solicitud ${action==='approve'?'aprobada':'rechazada'}.`);
          if(action==='issue')await printSavedInvoice(result.id);
        }catch(error){if(current(t))notice(error.message,true);}finally{busy=false;if(button.isConnected)button.disabled=false;}
      });
    }catch(error){if(current(t))notice(error.message,true);}
  }
  async function listing(before=null){
    const t=++token;view='list';dirty=false;shell();$('[data-search-form]').hidden=false;$('[data-create-nav]').hidden=true;$('[data-search-form]').elements.buscar.value=search;if(mode==='receipt')$('[data-search-form]').elements.tipo.value=receiptFilter;
    if(!$('[data-content]').firstElementChild)$('[data-content]').innerHTML='<p>Consultando documentos…</p>';
    notice('Consultando documentos…');
    try{
      const [response,types]=await Promise.all([apiRequest(endpoint()+`?q=${encodeURIComponent(search)}${before?`&antes=${before}`:''}${mode==='receipt'&&receiptFilter?`&tipo=${encodeURIComponent(receiptFilter)}`:''}`),loadPortfolioTypes()]);
      if(!current(t))return;portfolioTypes=types;next=response.siguiente;
      $('[data-content]').innerHTML=`<div class="customer-list-heading"><strong>Documentos guardados</strong><button type="button" class="button secondary" data-return-create>← Volver a ${mode==='invoice'?'facturación':'recibos'}</button></div><div class="table-wrap"><table><thead><tr><th>Documento</th><th>Fecha</th><th>Cliente</th><th>Total</th><th>Saldo / tipo</th><th>Estado contable</th></tr></thead><tbody>${response.items.map(row=>`<tr><td>${mode==='invoice'?`<button type="button" class="customer-document-link" data-view-invoice="${row.id}" aria-label="Ver factura ${esc(row.numero)}">${esc(row.numero)}</button><br><button type="button" class="button secondary" data-print-saved="${row.id}" aria-label="Imprimir comprobante ${esc(row.numero)}">Imprimir</button>`:esc(row.numero||'RC-'+row.id)}</td><td>${esc(row.fecha)}</td><td>${esc(row.cliente)}</td><td>${money(row.total)}</td><td>${mode==='invoice'?money(row.saldo)+' · anticipo '+money(row.anticipo)+'<br><small>'+esc(portfolioLabel(row.claseCartera))+'</small>':esc(row.tipo)+(row.tipo==='ANTICIPO'?` · disponible ${money(row.saldoAnticipo)}`:'')+(row.concepto?`<br><small>${esc(row.concepto.replace(/^Abono factura Zeus\b/i,'Abono factura histórica'))}</small>`:'')}</td><td>${esc(row.zeusEstado)} ${esc([row.fuente,row.documento].filter(Boolean).join(' · '))}<br><small>${esc(accountingDisplayText(row.error||''))}</small>${row.zeusEstado==='RECHAZADO'?(mode==='invoice'?`<button type="button" class="button secondary" data-cost-center="${row.id}">Corregir centro de costo</button>`:'')+`<button type="button" class="button secondary" data-retry="${row.id}">Reintentar contabilización</button>`:''}${row.zeusEstado==='INCIERTO'&&hasPermission('SEGURIDAD.PERMISOS.ADMINISTRAR')?`<button type="button" class="button secondary" data-reconcile="${row.id}">Conciliar</button>`:''}</td></tr>`).join('')||'<tr><td colspan="6">No se encontraron documentos.</td></tr>'}</tbody></table></div>
        <div class="egreso-toolbar"><button type="button" class="button secondary" data-first>Primera página</button><button type="button" class="button secondary" data-next ${next?'':'disabled'}>Siguientes</button></div>`;
      notice('');$('[data-return-create]').onclick=()=>void create();$('[data-first]').onclick=()=>listing();$('[data-next]').onclick=()=>listing(next);
      if(mode==='receipt'){
        const rows=Array.from($('[data-content] tbody').rows);
        response.items.forEach((item,index)=>{
          const row=rows[index];if(!row)return;
          if(item.tipo==='ANTICIPO'&&item.conceptos?.length){
            const breakdown=document.createElement('small');
            const names={ANTICIPO:'Compra',SOAT:'SOAT',MATRICULA:'Matrícula',IMPUESTOS:'Impuestos',TRASLADOS:'Traslados',CENTRALES:'Consultas centrales de riesgo',OTROS:'Otros'};
            breakdown.textContent=item.conceptos.map(x=>`${x.codigo==='LIBRE'?`${x.cuentaZeus} · ${accounts.find(a=>a.codigo===x.cuentaZeus)?.nombre||'Cuenta contable'}`:names[x.codigo]||x.codigo}: ${money(x.valor)}`).join(' · ');
            row.cells[4].append(document.createElement('br'),breakdown);
          }
          if(item.tipo==='CARTERA'&&item.moraValor>0){
            const late=document.createElement('small');
            late.textContent=`Interés de mora: ${money(item.moraValor)} · tasa mensual ${item.moraTasaPct} % · sugerido ${money(item.moraCalculada)}`;
            row.cells[4].append(document.createElement('br'),late);
          }
          if(item.tipo==='CARTERA'&&item.ingresoRetencionMoto>0){
            const income=document.createElement('small');
            income.textContent=`Otros ingresos: ${money(item.ingresoRetencionMoto)}`;
            row.cells[4].append(document.createElement('br'),income);
          }
          if(item.tipo==='CARTERA'&&item.descuentoProntoPago>0){
            const discount=document.createElement('small');
            discount.textContent=`Descuento por pronto pago: ${money(item.descuentoProntoPago)}`;
            row.cells[4].append(document.createElement('br'),discount);
          }
          if(item.tipo==='NORMAL'&&item.retencionClienteValor>0){
            const withholding=document.createElement('small');
            withholding.textContent=`Retención del cliente: ${money(item.retencionClienteValor)} · cuenta ${item.cuentaRetencionCliente}`;
            row.cells[4].append(document.createElement('br'),withholding);
          }
          const cell=row.cells[row.cells.length-1];
          if(item.reversionEstado){
            const detail=document.createElement('small');
            detail.textContent=`Reversión: ${item.reversionEstado}${item.reversionFuente&&item.reversionDocumento?` · ${item.reversionFuente} · ${item.reversionDocumento}`:''}${item.reversionMotivo?` · ${item.reversionMotivo}`:''}${item.reversionError?` · ${item.reversionError}`:''}`;
            cell.append(document.createElement('br'),detail);
          }
          const action=item.zeusEstado==='CONTABILIZADO'&&!item.reversionEstado?'reverse':item.reversionEstado==='RECHAZADO'?'reverse/retry':item.reversionEstado==='INCIERTO'&&hasPermission('SEGURIDAD.PERMISOS.ADMINISTRAR')?'reverse/reconcile':null;
          if(!action)return;
          const button=document.createElement('button');button.type='button';button.className='button secondary';
          button.textContent=action==='reverse'?'Revertir recibo':action==='reverse/retry'?'Reintentar reversión':'Conciliar reversión';
          cell.append(button);
          button.onclick=async()=>{
            if(busy)return;
            let body;
            if(action==='reverse'){
              const motivo=prompt(`Motivo para revertir RC-${item.id}:`,'')?.trim();if(!motivo)return;
              const fechaContable=prompt('Fecha contable de la reversión (AAAA-MM-DD):',today())?.trim();if(!fechaContable)return;
              if(!confirm(`Se enviará a contabilizar un comprobante compensatorio para RC-${item.id}. ¿Continuar?`))return;
              body=JSON.stringify({fechaContable,motivo});
            }
            busy=true;button.disabled=true;
            try{await apiRequest(endpoint()+`/${item.id}/${action}`,{method:'POST',...(body?{body}:{})});await listing(before);notice(action==='reverse'?'Reversión en proceso. Consulta aquí el estado contable.':'Solicitud enviada. Consulta aquí el estado contable.');}
            catch(error){notice(error.message,true);}
            finally{busy=false;if(button.isConnected)button.disabled=false;}
          };
        });
      }
      dialog.querySelectorAll('[data-view-invoice]').forEach(button=>button.onclick=()=>void viewInvoice(Number(button.dataset.viewInvoice),before));
      dialog.querySelectorAll('[data-print-saved]').forEach(button=>button.onclick=async()=>{if(busy)return;button.disabled=true;try{await printSavedInvoice(Number(button.dataset.printSaved));}finally{if(button.isConnected)button.disabled=false;}});
      for(const action of ['retry','reconcile'])dialog.querySelectorAll(`[data-${action}]`).forEach(button=>button.onclick=async()=>{
        if(busy)return;busy=true;button.disabled=true;
        try{const result=await apiRequest(endpoint()+`/${button.dataset[action]}/${action}`,{method:'POST'});await listing(before);if(result?.error)notice(result.error,true);}
        catch(error){if(current(t))notice(error.message,true);}finally{busy=false;}
      });
      dialog.querySelectorAll('[data-cost-center]').forEach(button=>button.onclick=()=>void correctCostCenter(Number(button.dataset.costCenter),before,t));
    }catch(error){if(current(t))notice(error.message,true);}
  }
  async function viewInvoice(id,before){
    const t=++token;view='detail';notice('Cargando factura…');
    try{
      const [data,notes,payments,types]=await Promise.all([apiRequest(endpoint()+`/${id}`),apiRequest(endpoint()+`/${id}/refinancings`),apiRequest(endpoint()+`/${id}/refinancing-payments`),loadPortfolioTypes()]);if(!current(t))return;portfolioTypes=types;
      const h=data.header;
      const bodyConcepts=data.conceptos.filter(x=>x.mostrarEnCuerpo??x.ubicacionFormato!=='TOTALES');
      const table=(headers,rows,empty)=>`<div class="table-wrap"><table><thead><tr>${headers.map(x=>`<th>${x}</th>`).join('')}</tr></thead><tbody>${rows||`<tr><td colspan="${headers.length}">${empty}</td></tr>`}</tbody></table></div>`;
      $('[data-content]').innerHTML=`<div class="customer-list-heading"><strong>Factura ${esc(h.numero)}</strong><div><button type="button" class="button secondary" data-print-invoice>Imprimir comprobante</button> <button type="button" class="button secondary" data-back-results>← Volver a resultados</button></div></div>
        <div class="customer-invoice-detail-grid"><div><small>Cliente</small><strong>${esc(h.cliente)}</strong><span>${esc(h.identificacion)}</span></div><div><small>Sucursal</small><strong>${esc(h.sucursalCodigo+' · '+h.sucursal)}</strong></div><div><small>Cartera / fecha</small><strong>${esc(portfolioLabel(h.claseCartera))}</strong><span>${esc(h.fecha)}</span></div><div><small>Estado contable</small><strong>${esc(h.zeusEstado)}</strong><span>${esc([h.fuente,h.documento].filter(Boolean).join(' · '))}</span></div></div>
        <form class="customer-reclassify" data-reclassify><label>Clasificar esta factura<select name="claseCartera" required><option value="">Selecciona…</option>${portfolioOptions(h.claseCartera,true)}</select></label><button type="submit" class="button secondary">Guardar clasificación</button><small>No cambia valores ni movimientos contables.</small></form>
        ${h.observacion?`<p class="customer-invoice-observation"><strong>Observación:</strong> ${esc(h.observacion)}</p>`:''}
        ${h.error?`<p class="error">${esc(accountingDisplayText(h.error))}</p>`:''}
        <h3>Artículos</h3>${table(['Artículo','Bodega','Cantidad','Precio con IVA','IVA','Total'],data.articulos.map(x=>`<tr><td>${esc(x.codigo+' · '+x.descripcion)}</td><td>${esc(x.bodegaCodigo+' · '+x.bodega)}</td><td>${esc(x.cantidad)}</td><td>${money(x.precio)}</td><td>${esc(x.ivaTarifa)} %</td><td>${money(x.base+x.iva)}</td></tr>`).join(''),'Sin artículos.')}
        ${bodyConcepts.length?`<h3>Conceptos</h3>${table(['Concepto','Cuenta contable','Centro de costo','Valor'],bodyConcepts.map(x=>`<tr><td>${esc(x.codigo+' · '+x.nombre)}</td><td>${esc(x.cuenta)}</td><td>${esc(x.centroCosto||'—')}</td><td>${money(x.valor)}</td></tr>`).join(''),'')}`:''}
        <h3>Anticipos aplicados</h3>${table(['Recibo','Fecha','Titular original','Concepto','Valor aplicado'],data.anticipos.map(x=>`<tr><td>RC-${esc(x.reciboId)}</td><td>${esc(x.fecha)}</td><td>${esc(x.titular)}<small>${esc(x.identificacion)}</small></td><td>${esc(x.concepto)}</td><td>${money(x.valor)}</td></tr>`).join(''),'Sin anticipos aplicados.')}
        <h3>Plan de cuotas</h3><p class="egreso-help">Primer vencimiento: ${esc(h.primerVencimiento)} · ${esc(h.cuotas)} cuota(s) · ${h.frecuencia==='PERSONALIZADA'?'Fechas pactadas en nota de cartera':h.frecuencia==='CADA_30_DIAS'?'Cada 30 días':'Mismo día de cada mes'}</p>
        ${table(['Cuota','Tipo','Vencimiento','Valor','Saldo'],data.cuotas.map(x=>`<tr><td>${esc(x.numero)}</td><td>${x.tipo==='EXTRA'?'Extra':'Ordinaria'}</td><td>${esc(x.vence)}</td><td>${money(x.valor)}</td><td>${money(x.saldo)}</td></tr>`).join(''),'La cuota inicial cubrió toda la factura.')}
        <div class="customer-invoice-totals"><span>Total contable ${money(h.total)}</span><span>Anticipos ${money(h.anticipo)}</span><strong>Saldo ${money(h.saldo)}</strong></div>
        <section class="customer-refinancing"><div class="customer-list-heading"><strong>Notas de cartera y refinanciaciones</strong><small>Para crear una nota, abre el menú Refinanciación de cartera.</small></div>
          ${payments.items.length?`<h4>Abonos extraordinarios de refinanciación</h4>${table(['Recibo','Fecha','Valor','Estado contable'],payments.items.map(x=>`<tr><td>RC-${esc(x.id)}</td><td>${esc(x.fecha)}</td><td>${money(x.valor)}</td><td>${esc(x.zeusEstado)} · ${esc([x.fuente,x.documento].filter(Boolean).join(' · '))}${x.error?`<small>${esc(accountingDisplayText(x.error))}</small>`:''}</td></tr>`).join(''),'')}`:''}
          ${notes.items.length?table(['Fecha / plan','Saldo anterior','Nuevo saldo','Incremento','Estado contable','Acción'],notes.items.map(n=>`<tr><td>${esc(n.fecha)}<small>${esc(n.motivo)}</small><details><summary>Comparar cuotas</summary><strong>Anteriores</strong>${(n.planAnterior||[]).map(x=>`<small>${esc(x.vencimiento)} · ${money(x.saldo)}</small>`).join('')}<strong>Nuevas</strong>${(n.planNuevo||[]).map(x=>`<small>${esc(x.vencimiento)} · ${money(x.valor)}</small>`).join('')}</details></td><td>${money(n.saldoAnterior)}</td><td>${money(n.nuevoSaldo)}</td><td>${money(n.incremento)}${n.cuentaIngreso?`<small>Ingreso ${esc(n.cuentaIngreso)}${n.centroCosto?` · CC ${esc(n.centroCosto)}`:''}</small>`:''}</td><td>${esc(n.zeusEstado)}<small>${esc([n.fuente,n.documento].filter(Boolean).join(' · '))}</small><small>${esc(accountingDisplayText(n.error||''))}</small></td><td>${n.zeusEstado==='RECHAZADO'?`<button type="button" class="button secondary" data-note-retry="${n.id}">Reintentar</button>`:''}${(n.zeusEstado==='PENDIENTE'&&n.intentos===0||['POR_APROBAR','RECHAZADO'].includes(n.zeusEstado))?` <button type="button" class="button secondary" data-note-cancel="${n.id}">Descartar</button>`:''}${n.zeusEstado==='INCIERTO'&&hasPermission('SEGURIDAD.PERMISOS.ADMINISTRAR')?`<button type="button" class="button secondary" data-note-reconcile="${n.id}">Conciliar</button>`:''}</td></tr>`).join(''),'Sin notas.'):''}
          <div data-refinancing-form></div></section>`;
      $('[data-back-results]').onclick=()=>void listing(before);
      $('[data-print-invoice]').onclick=()=>{try{window.salesInvoicePrint.print(data,state.erpSession.company);}catch(error){notice(error.message,true);}};
      notice('');
      $('[data-reclassify]').onsubmit=async event=>{event.preventDefault();const button=event.target.querySelector('button');button.disabled=true;
        try{await apiRequest(endpoint()+`/${id}/portfolio-class`,{method:'PUT',body:JSON.stringify({claseCartera:event.target.elements.claseCartera.value})});if(current(t)){await viewInvoice(id,before);notice('Clasificación guardada.');}}
        catch(error){if(current(t))notice(error.message,true);}finally{if(button.isConnected)button.disabled=false;}
      };
      $('[data-new-refinancing]')?.addEventListener('click',()=>void openRefinancing(id,before,t,data));
      for(const action of ['retry','cancel','reconcile'])dialog.querySelectorAll(`[data-note-${action}]`).forEach(button=>button.onclick=async()=>{
        if(busy)return;
        if(action==='cancel'&&!confirm('¿Descartar esta nota sin enviar o rechazada? La cartera original permanecerá intacta.'))return;
        busy=true;button.disabled=true;
        try{
          const noteId=Number(button.dataset['note'+action[0].toUpperCase()+action.slice(1)]);
          const url=action==='cancel'?endpoint()+`/${id}/refinancings/${noteId}/cancel`:`/api/v1/companies/${company}/portfolio-notes/${noteId}/${action}`;
          await apiRequest(url,{method:'POST'});await viewInvoice(id,before);
        }catch(error){notice(error.message,true);}finally{busy=false;}
      });
    }catch(error){if(current(t))notice(error.message,true);}
  }
  async function refinancingHome(){
    const t=++token;view='refinancing-home';dirty=false;shell();$('[data-search-form]').hidden=true;$('[data-create-nav]').hidden=true;$('[data-content]').removeAttribute('aria-busy');
    $('[data-content]').innerHTML=`<section class="customer-refinancing-home"><p class="egreso-help">Busca al cliente para consultar su saldo total y las cuotas pendientes. Después elige la factura cuyo saldo vas a refinanciar.</p><label>Cliente por nombre o identificación<input data-refinancing-search type="search" maxlength="100" autocomplete="off" placeholder="Escribe al menos dos caracteres…" value="${esc(refinancingSearch)}"></label><div data-refinancing-customers></div></section>`;
    const input=$('[data-refinancing-search]'),results=$('[data-refinancing-customers]');let sequence=0,timer=null;
    const find=async()=>{
      const currentQuery=input.value.trim(),request=++sequence;refinancingSearch=currentQuery;
      if(currentQuery.length<2){results.innerHTML='';notice('');return;}
      notice('Buscando clientes con saldo…');
      try{
        const response=await apiRequest(`/api/v1/companies/${company}/portfolio-refinancing/customers?q=${encodeURIComponent(currentQuery)}`);
        if(!current(t)||request!==sequence)return;
        results.innerHTML=`<div class="table-wrap"><table><thead><tr><th>Cliente</th><th>Identificación</th><th>Saldo pendiente</th><th>Facturas</th><th></th></tr></thead><tbody>${response.items.map(x=>`<tr><td>${esc(x.nombre)}</td><td>${esc(x.identificacion)}</td><td>${money(x.saldo)}</td><td>${x.facturas}</td><td><button type="button" class="button secondary" data-refinancing-client="${x.id}">Ver cartera</button></td></tr>`).join('')||'<tr><td colspan="5">No hay clientes con saldo para esta búsqueda.</td></tr>'}</tbody></table></div>`;
        results.querySelectorAll('[data-refinancing-client]').forEach(button=>button.onclick=()=>void refinancingCustomer(Number(button.dataset.refinancingClient)));
        notice('');
      }catch(error){if(current(t)&&request===sequence)notice(error.message,true);}
    };
    input.oninput=()=>{clearTimeout(timer);timer=setTimeout(()=>void find(),250);};
    if(refinancingSearch)void find();else input.focus();
  }
  async function refinancingCustomer(customerId){
    const t=++token;view='refinancing-customer';notice('Consultando cartera del cliente…');
    $('[data-content]').setAttribute('aria-busy','true');
    try{
      const result=await apiRequest(`/api/v1/companies/${company}/portfolio-refinancing/customers/${customerId}`);if(!current(t))return;
      const invoices=new Map();for(const due of result.cuotas){if(!invoices.has(due.facturaId))invoices.set(due.facturaId,due);}
      $('[data-content]').innerHTML=`<div class="customer-list-heading"><button type="button" class="button secondary" data-back-customers>← Buscar otro cliente</button></div><div class="customer-refinancing-balance"><small>Saldo pendiente del cliente</small><strong>${money(result.saldo)}</strong><span>${esc(result.identificacion)} · ${esc(result.nombre)}</span><small>${invoices.size} factura(s) · ${result.cuotas.length} cuota(s) abiertas</small></div><h3>Facturas con saldo</h3><div class="table-wrap"><table><thead><tr><th>Factura</th><th>Saldo</th><th>Estado</th><th></th></tr></thead><tbody>${[...invoices.values()].map(x=>`<tr><td>${esc(x.factura)}</td><td>${money(x.saldoFactura)}</td><td>${esc(x.zeusEstado)}${x.refinanciacionEstado!=='LIBRE'?` · ${esc(x.refinanciacionEstado)}`:''}</td><td><button type="button" class="button secondary" data-refinancing-invoice="${x.facturaId}">Ver cuotas y refinanciar</button></td></tr>`).join('')||'<tr><td colspan="4">No hay facturas con cuotas abiertas.</td></tr>'}</tbody></table></div><h3>Cuotas pendientes del cliente</h3><div class="table-wrap customer-refinancing-dues"><table><thead><tr><th>Factura</th><th>Cuota</th><th>Vencimiento</th><th>Saldo</th></tr></thead><tbody>${result.cuotas.map(x=>`<tr><td>${esc(x.factura)}</td><td>${x.numeroCuota}${x.tipo==='EXTRA'?' · extra':''}</td><td>${esc(x.vencimiento)}</td><td>${money(x.saldo)}</td></tr>`).join('')||'<tr><td colspan="4">Sin cuotas pendientes.</td></tr>'}</tbody></table></div>`;
      $('[data-back-customers]').onclick=()=>void refinancingHome();
      dialog.querySelectorAll('[data-refinancing-invoice]').forEach(button=>button.onclick=()=>void refinancingInvoice(Number(button.dataset.refinancingInvoice),customerId));
      notice('');
    }catch(error){if(current(t))notice(error.message,true);}finally{if(current(t))$('[data-content]')?.removeAttribute('aria-busy');}
  }
  async function refinancingInvoice(id,customerId){
    const t=++token;view='refinancing-detail';notice('Consultando saldo de la factura…');
    $('[data-content]').setAttribute('aria-busy','true');
    try{
      const [data,notes,payments]=await Promise.all([apiRequest(endpoint()+`/${id}`),apiRequest(endpoint()+`/${id}/refinancings`),apiRequest(endpoint()+`/${id}/refinancing-payments`)]);if(!current(t))return;
      if(Number(data.header.clienteId)!==customerId){notice('La factura no corresponde al cliente seleccionado.',true);return;}
      const h=data.header;
      $('[data-content]').innerHTML=`<div class="customer-list-heading"><button type="button" class="button secondary" data-back-customer>← Saldo del cliente</button></div><div class="customer-refinancing-balance"><small>Saldo pendiente de esta factura</small><strong>${money(h.saldo)}</strong><span>${esc(h.cliente)} · ${esc(h.numero)}</span><small>Estado contable: ${esc(h.zeusEstado)} · ${esc([h.fuente,h.documento].filter(Boolean).join(' · '))}</small></div><h3>Cuotas pendientes</h3><div class="table-wrap"><table><thead><tr><th>Cuota</th><th>Vencimiento</th><th>Saldo</th></tr></thead><tbody>${data.cuotas.filter(x=>x.saldo>0).map(x=>`<tr><td>${x.numero}${x.tipo==='EXTRA'?' · extra':''}</td><td>${esc(x.vence)}</td><td>${money(x.saldo)}</td></tr>`).join('')||'<tr><td colspan="3">No hay cuotas con saldo.</td></tr>'}</tbody></table></div>${payments.items.length?`<h3>Abonos extraordinarios</h3><div class="table-wrap"><table><thead><tr><th>Recibo</th><th>Valor</th><th>Estado contable</th></tr></thead><tbody>${payments.items.map(x=>`<tr><td>RC-${x.id}</td><td>${money(x.valor)}</td><td>${esc(x.zeusEstado)}${x.error?`<small>${esc(accountingDisplayText(x.error))}</small>`:''}</td></tr>`).join('')}</tbody></table></div>`:''}<div class="customer-list-heading"><h3>Notas de cartera</h3>${h.zeusEstado==='CONTABILIZADO'&&h.saldo>0&&(!notes.items.length||['CONTABILIZADO','CANCELADO'].includes(notes.items[0].zeusEstado))?'<button type="button" class="button primary" data-new-refinancing>Refinanciar este saldo</button>':''}</div><div class="table-wrap"><table><thead><tr><th>Fecha</th><th>Saldo anterior</th><th>Nuevo saldo</th><th>Estado contable</th><th></th></tr></thead><tbody>${notes.items.map(n=>`<tr><td>${esc(n.fecha)}<small>${esc(n.motivo)}</small></td><td>${money(n.saldoAnterior)}</td><td>${money(n.nuevoSaldo)}</td><td>${esc(n.zeusEstado)}${n.error?`<small>${esc(accountingDisplayText(n.error))}</small>`:''}</td><td>${n.zeusEstado==='RECHAZADO'?`<button type="button" class="button secondary" data-note-retry="${n.id}">Reintentar</button>`:''}${(n.zeusEstado==='PENDIENTE'&&n.intentos===0||['POR_APROBAR','RECHAZADO'].includes(n.zeusEstado))?`<button type="button" class="button secondary" data-note-cancel="${n.id}">Descartar</button>`:''}${n.zeusEstado==='INCIERTO'&&hasPermission('SEGURIDAD.PERMISOS.ADMINISTRAR')?`<button type="button" class="button secondary" data-note-reconcile="${n.id}">Conciliar</button>`:''}</td></tr>`).join('')||'<tr><td colspan="5">Sin notas de cartera.</td></tr>'}</tbody></table></div><div data-refinancing-form></div>`;
      $('[data-back-customer]').onclick=()=>void refinancingCustomer(customerId);
      $('[data-new-refinancing]')?.addEventListener('click',()=>void openRefinancing(id,customerId,t,data));
      for(const action of ['retry','cancel','reconcile'])dialog.querySelectorAll(`[data-note-${action}]`).forEach(button=>button.onclick=async()=>{
        if(busy)return;if(action==='cancel'&&!confirm('¿Descartar esta nota que aún no está contabilizada?'))return;
        busy=true;button.disabled=true;
        try{const noteId=Number(button.dataset['note'+action[0].toUpperCase()+action.slice(1)]);const url=action==='cancel'?endpoint()+`/${id}/refinancings/${noteId}/cancel`:`/api/v1/companies/${company}/portfolio-notes/${noteId}/${action}`;await apiRequest(url,{method:'POST'});await refinancingInvoice(id,customerId);}
        catch(error){notice(error.message,true);}finally{busy=false;}
      });notice('');
    }catch(error){if(current(t))notice(error.message,true);}finally{if(current(t))$('[data-content]')?.removeAttribute('aria-busy');}
  }
  async function openRefinancing(id,before,t,data,saved=null){
    notice('Consultando cuentas contables…');
    try{
      const [options,cashOptions,payments]=await Promise.all([apiRequest(endpoint()+'/refinancing-options'),apiRequest(`/api/v1/companies/${company}/cash-receipts/options?clienteId=${data.header.clienteId}`).catch(()=>null),apiRequest(endpoint()+`/${id}/refinancing-payments`)]);if(!current(t))return;
      const old=data.cuotas.filter(x=>Number(x.saldo)>0),first=old[0];
      if(!first){notice('La factura no tiene cuotas abiertas para refinanciar.',true);return;}
      const host=$('[data-refinancing-form]');
      const nextMonth=date=>{const [year,month,day]=date.split('-').map(Number);const last=new Date(Date.UTC(year,month+1,0)).getUTCDate();return new Date(Date.UTC(year,month,Math.min(day,last))).toISOString().slice(0,10);};
      const firstDue=old.find(x=>x.vence>=today())?.vence||nextMonth(today());
      host.innerHTML=`<form data-refinance><h3>Nueva nota de cartera</h3><p class="egreso-help">Indica la nueva cuota, cuándo vence la primera y cuántas cuotas tendrá. Las demás vencerán el mismo día de cada mes. La cartera actual sigue vigente hasta que se confirme la contabilización de la nota.</p>
        <div class="egreso-grid"><label>Fecha contable<input type="date" name="fechaContable" value="${today()}" required></label><label class="egreso-wide">Motivo<input name="motivo" maxlength="300" placeholder="Motivo de la refinanciación" required></label></div>
        <div class="customer-refinance-fields"><label>Valor de la nueva cuota<input type="number" name="valorCuota" min="0.01" step="0.01" placeholder="Escribe el valor acordado" required></label><label>Primer vencimiento<input type="date" name="primerVencimiento" value="${firstDue}" required></label><label>Número de cuotas<input type="number" name="numeroCuotas" min="1" max="120" step="1" value="${old.length}" required></label></div>
        <p data-refinance-total role="status"></p><section class="customer-refinance-payment" data-extra-payment hidden><strong>Abono extraordinario antes de refinanciar</strong><p>La diferencia se registra como recibo de caja contra esta factura, incluso si sus cuotas aún no vencen. Una vez contabilizado el abono, se solicita la nota por el saldo restante.</p><div class="customer-refinance-fields"><label>Valor que entrega el cliente<input name="valorAbono" type="number" step="0.01" min="0.01" readonly></label><label>Medio de pago<select name="medioPago"><option value="">Selecciona…</option>${['TRANSFERENCIA','EFECTIVO','CHEQUE'].map(x=>`<option value="${x}">${x}</option>`).join('')}</select></label><label data-payment-reference>Referencia / cheque<input name="referenciaPago" maxlength="20"></label></div><small data-payment-account></small><div class="egreso-toolbar"><button type="button" class="button secondary" data-register-payment>Registrar abono extraordinario</button><button type="button" class="button secondary" data-check-payment hidden>Consultar contabilización</button></div></section><details class="customer-refinance-preview"><summary>Ver vencimientos generados</summary><div class="table-wrap"><table><thead><tr><th>Cuota</th><th>Vencimiento</th><th>Valor</th></tr></thead><tbody data-new-dues></tbody></table></div></details>
        <div class="customer-refinance-counterpart" data-counterpart hidden><strong data-counterpart-value></strong><label>Cuenta contable de la contrapartida<select name="cuentaIngresoZeus"><option value="">Selecciona cuenta de ingreso…</option>${options.cuentas.map(x=>`<option value="${esc(x.codigo)}">${esc(x.codigo+' · '+x.nombre)}</option>`).join('')}</select></label><label data-counterpart-center hidden>Centro de costo requerido<select name="centroCostoZeus"><option value="">Selecciona centro…</option>${options.centrosCosto.map(x=>`<option value="${esc(x.codigo)}">${esc(x.codigo+' · '+x.nombre)}</option>`).join('')}</select></label></div>
        <div class="egreso-toolbar"><button type="submit" class="button primary">Guardar y enviar a contabilidad</button><button type="button" class="button secondary" data-cancel-refinance>Cancelar</button></div></form>`;
      const form=host.querySelector('form'),body=form.querySelector('[data-new-dues]');
      const requiredCenters=new Set(options.cuentasRequierenCentroCosto||[]);
      if(saved){for(const [key,value] of Object.entries(saved))if(form.elements[key])form.elements[key].value=value;}
      let pendingReceipt=payments.items[0]&&payments.items[0].zeusEstado!=='CONTABILIZADO'?payments.items[0].id:null;
      if(pendingReceipt){form.querySelector('[data-check-payment]').hidden=false;form.querySelector('[data-register-payment]').disabled=true;notice(`RC-${pendingReceipt} aún está pendiente de contabilización antes de preparar la nota.`);}
      if(options.centrosCosto.some(x=>x.codigo===data.header.centroCosto))form.elements.centroCostoZeus.value=data.header.centroCosto;
      const buildDues=()=>{
        const amount=Number(form.elements.valorCuota.value),count=Number(form.elements.numeroCuotas.value),first=form.elements.primerVencimiento.value;
        if(!first||!Number.isInteger(count)||count<1||count>120||!Number.isFinite(amount)||amount<=0||Math.abs(Math.round(amount*100)-amount*100)>0.000001||first<form.elements.fechaContable.value)return [];
        const [year,month,day]=first.split('-').map(Number);
        return Array.from({length:count},(_,index)=>{const target=month-1+index,last=new Date(Date.UTC(year,target+1,0)).getUTCDate();return {vencimiento:new Date(Date.UTC(year,target,Math.min(day,last))).toISOString().slice(0,10),valor:amount,tipo:'ORDINARIA'};});
      };
      const updateTotal=()=>{
        const cash=form.elements.medioPago.value==='EFECTIVO';
        form.querySelector('[data-payment-reference]').hidden=cash||!form.elements.medioPago.value;
        if(cash)form.elements.referenciaPago.value='';
        const dues=buildDues(),cents=dues.reduce((sum,x)=>sum+Math.round(x.valor*100),0),delta=cents-Math.round(Number(data.header.saldo)*100);
        form.querySelector('[data-refinance-total]').textContent=dues.length?`Saldo actual ${money(data.header.saldo)} · Nuevo saldo ${money(cents/100)} · ${delta<0?'Abono extraordinario necesario':'Incremento'} ${money(Math.abs(delta)/100)}`:'Completa una cuota válida, entre 1 y 120 vencimientos y una fecha inicial no anterior a la fecha contable.';
        body.innerHTML=dues.map((due,index)=>`<tr><td>${index+1}</td><td>${esc(due.vencimiento)}</td><td>${money(due.valor)}</td></tr>`).join('');
        form.querySelector('[data-extra-payment]').hidden=delta>=0||!dues.length;
        form.elements.valorAbono.value=delta<0?String(-delta/100):'';
        const paymentAccount=(cashOptions?.cuentas||[]).find(x=>Number(x.sucursalId)===Number(data.header.sucursalId)&&x.medioPago===form.elements.medioPago.value);
        form.querySelector('[data-payment-account]').textContent=delta<0?(paymentAccount?`Cuenta de entrada: ${paymentAccount.cuenta} · ${paymentAccount.nombre}`:'Selecciona un medio con caja/banco configurado para esta sucursal.'):'';
        form.querySelector('[data-counterpart]').hidden=delta<=0||!dues.length;
        form.querySelector('[data-counterpart-value]').textContent=`Contrapartida calculada automáticamente: ${money(delta/100)}`;
        form.querySelector('[data-counterpart-center]').hidden=delta<=0||!requiredCenters.has(form.elements.cuentaIngresoZeus.value);
      };
      form.elements.valorCuota.oninput=updateTotal;form.elements.numeroCuotas.oninput=updateTotal;
      form.elements.primerVencimiento.onchange=updateTotal;form.elements.fechaContable.onchange=updateTotal;
      form.elements.medioPago.onchange=updateTotal;
      form.elements.cuentaIngresoZeus.onchange=updateTotal;updateTotal();
      form.querySelector('[data-register-payment]').onclick=async()=>{
        if(busy||pendingReceipt)return;
        const dues=buildDues(),amount=Math.round(Number(data.header.saldo)*100)-dues.reduce((sum,x)=>sum+Math.round(x.valor*100),0);
        if(!dues.length||amount<=0||amount>=Math.round(Number(data.header.saldo)*100)){notice('El abono debe dejar un saldo positivo y un plan válido.',true);return;}
        if(!form.elements.motivo.value.trim()){notice('Escribe el motivo de la refinanciación antes de registrar el abono.',true);form.elements.motivo.focus();return;}
        if(!hasPermission('TESORERIA.RECIBO.CONTABILIZAR')){notice('Para registrar el abono se requiere permiso de recibos de caja.',true);return;}
        if(form.elements.medioPago.value!=='EFECTIVO'&&!form.elements.referenciaPago.value.trim()){notice('Escribe la referencia de la transferencia o el número de cheque.',true);return;}
        if(!(cashOptions?.cuentas||[]).some(x=>Number(x.sucursalId)===Number(data.header.sucursalId)&&x.medioPago===form.elements.medioPago.value)){notice('Configura caja/banco de la sucursal para el medio de pago seleccionado.',true);return;}
        if(!confirm(`¿Registrar ${money(amount/100)} como pago extraordinario de esta factura? El recibo de caja se enviará a contabilizar antes de crear la nota.`))return;
        busy=true;const button=form.querySelector('[data-register-payment]');button.disabled=true;
        try{
          const result=await apiRequest(endpoint()+`/${id}/refinancing-payment`,{method:'POST',body:JSON.stringify({operacionGuid:crypto.randomUUID(),fechaContable:form.elements.fechaContable.value,medioPago:form.elements.medioPago.value,referencia:form.elements.referenciaPago.value,concepto:`Abono extraordinario para refinanciación de factura ${data.header.numero}: ${form.elements.motivo.value.trim()||'reprogramación de cartera'}`.slice(0,300),valor:amount/100})});
          pendingReceipt=result.id;form.querySelector('[data-check-payment]').hidden=false;
          notice(`Recibo RC-${result.id} registrado. Consulta su estado contable para preparar la nueva nota.`);
        }catch(error){notice(error.message,true);button.disabled=false;}finally{busy=false;}
      };
      form.querySelector('[data-check-payment]').onclick=async()=>{
        if(busy||!pendingReceipt)return;busy=true;
        try{
          const result=await apiRequest(`/api/v1/companies/${company}/cash-receipts?q=${pendingReceipt}`);
          const receipt=result.items.find(x=>x.id===pendingReceipt);
          if(receipt?.zeusEstado!=='CONTABILIZADO'){notice(`RC-${pendingReceipt}: ${receipt?.zeusEstado||'sin estado'}${receipt?.error?' · '+accountingDisplayText(receipt.error):''}. Revisa Recibos de caja o intenta de nuevo más tarde.`,receipt?.zeusEstado==='RECHAZADO');return;}
          const fresh=await apiRequest(endpoint()+`/${id}`);
          const values=Object.fromEntries(['fechaContable','motivo','valorCuota','primerVencimiento','numeroCuotas','cuentaIngresoZeus','centroCostoZeus'].map(key=>[key,form.elements[key].value]));
          await openRefinancing(id,before,t,fresh,values);
          notice(`RC-${pendingReceipt} contabilizado. Ya puedes solicitar la nota para el saldo restante.`);
        }catch(error){notice(error.message,true);}finally{busy=false;}
      };
      form.querySelector('[data-cancel-refinance]').onclick=()=>{host.innerHTML='';notice('');};
      form.onsubmit=async event=>{
        event.preventDefault();if(busy)return;
        const dues=buildDues();
        const delta=dues.reduce((sum,x)=>sum+Math.round(x.valor*100),0)-Math.round(Number(data.header.saldo)*100);
        if(!dues.length){notice('El nuevo plan debe tener entre 1 y 120 cuotas mensuales válidas.',true);return;}
        if(delta<0){notice('Registra el abono extraordinario y espera a que se contabilice antes de solicitar la nota por el saldo restante.',true);return;}
        if(delta>0&&!form.elements.cuentaIngresoZeus.value){notice('Selecciona la cuenta de ingreso para el incremento.',true);return;}
        if(delta>0&&requiredCenters.has(form.elements.cuentaIngresoZeus.value)&&!form.elements.centroCostoZeus.value){notice('La cuenta elegida exige un centro de costo.',true);return;}
        busy=true;form.querySelector('[type="submit"]').disabled=true;
        try{await apiRequest(endpoint()+`/${id}/refinancings`,{method:'POST',body:JSON.stringify({operacionGuid:crypto.randomUUID(),fechaContable:form.elements.fechaContable.value,motivo:form.elements.motivo.value,cuotas:dues,cuentaIngresoZeus:delta>0?form.elements.cuentaIngresoZeus.value:null,centroCostoZeus:delta>0&&requiredCenters.has(form.elements.cuentaIngresoZeus.value)?form.elements.centroCostoZeus.value||null:null})});await refinancingInvoice(id,before);notice('Nota guardada. Pendiente de contabilización.');}
        catch(error){notice(error.message,true);form.querySelector('[type="submit"]').disabled=false;}finally{busy=false;}
      };if(!pendingReceipt)notice('');
    }catch(error){if(current(t))notice(error.message,true);}
  }
  async function correctCostCenter(id,before,t){
    notice('Consultando los movimientos rechazados…');
    try{
      const result=await apiRequest(endpoint()+`/${id}/cost-centers`);if(!current(t))return;
      if(!result.faltantes.length){notice('No hay centros de costo obligatorios sin completar en este comprobante. Revisa el detalle del rechazo.',true);return;}
      $('[data-content]').innerHTML=`<form data-correction><fieldset><h3>Corregir centro de costo · Factura ${id}</h3><p>Se aplicará el centro elegido únicamente a los movimientos que requieren centro de costo y quedaron sin asignar. No cambia valores ni inventario del ERP.</p>
        <div class="table-wrap"><table><thead><tr><th>Movimiento</th><th>Cuenta contable</th></tr></thead><tbody>${result.faltantes.map(x=>`<tr><td>${esc(x.concepto)}</td><td>${esc(x.cuenta)}</td></tr>`).join('')}</tbody></table></div>
        <div class="egreso-grid"><label>Centro de costo<select name="centroCosto" required><option value="">Selecciona centro…</option>${result.centrosCosto.map(x=>`<option value="${esc(x.codigo)}">${esc(x.codigo+' · '+x.nombre)}</option>`).join('')}</select></label></div>
        <div class="egreso-toolbar"><button type="submit" class="button primary">Guardar y reintentar contabilización</button><button type="button" class="button secondary" data-back>Volver</button></div></fieldset></form>`;
      $('[data-back]').onclick=()=>listing(before);
      $('[data-correction]').onsubmit=async event=>{
        event.preventDefault();if(busy)return;busy=true;const button=event.target.querySelector('[type="submit"]');button.disabled=true;
        try{
          await apiRequest(endpoint()+`/${id}/cost-centers`,{method:'POST',body:JSON.stringify({centroCosto:event.target.elements.centroCosto.value})});
          await apiRequest(endpoint()+`/${id}/retry`,{method:'POST'});await listing(before);
          notice(`Factura ${id}: centro de costo guardado y contabilización reactivada.`);
        }catch(error){if(current(t))notice(error.message,true);}finally{busy=false;if(button.isConnected)button.disabled=false;}
      };notice('');
    }catch(error){if(current(t))notice(error.message,true);}
  }
  async function open(selected,showList=false,approvalsOnly=false){
    const permission=selected==='invoice'?'VENTAS.FACTURA.CONTABILIZAR':'TESORERIA.RECIBO.CONTABILIZAR';
    if(!state.erpSession?.api||!(hasPermission(permission)||approvalsOnly&&selected==='invoice'&&hasPermission('SEGURIDAD.PERMISOS.ADMINISTRAR'))){showError('Requiere conexión al ERP y el permiso correspondiente.');return;}
    if(dialog.open)return;mode=selected;company=state.erpSession.company.id;search='';receiptFilter=showList&&selected==='receipt'?'ANTICIPO':'';const opening=approvalsOnly?approvalListing():showList?listing():create();dialog.showModal();await opening;
  }
  document.querySelector('#cashReceiptsNav').addEventListener('click',()=>void open('receipt'));
  document.querySelector('#customerAdvancesNav').addEventListener('click',()=>void open('receipt',true));
  document.querySelector('#salesInvoicesNav').addEventListener('click',()=>void open('invoice'));
  document.querySelector('#salesRefinancingNav').addEventListener('click',()=>{
    if(!state.erpSession?.api||!hasPermission('VENTAS.FACTURA.CONTABILIZAR')){showError('Requiere acceso a ventas y conexión al ERP.');return;}
    if(dialog.open)return;mode='refinancing';company=state.erpSession.company.id;refinancingSearch='';void refinancingHome();dialog.showModal();$('[data-refinancing-search]')?.focus();
  });
  document.querySelector('#salesApprovalsNav').addEventListener('click',()=>void open('invoice',false,true));
  window.openSavedSalesInvoice=async id=>{
    if(!state.erpSession?.api||!hasPermission('VENTAS.FACTURA.CONTABILIZAR'))return;
    if(dialog.open)return;mode='invoice';company=state.erpSession.company.id;search='';receiptFilter='';shell();dialog.showModal();await viewInvoice(id,null);
  };
  async function invoiceOptions(lightweight=false) {
    const path=endpoint()+'/options',companyId=company;
    let result,catalog;
    if(lightweight){
      result=await apiRequest(path+'?incluirInventario=false&incluirClientes=false',{cache:'no-store'});
      if(result.busquedaArticulos===true)return {...result,warehouseMessage:result.bodegas?.length?'':'Vincula una bodega activa a una sucursal desde Maestros → Bodegas.'};
      catalog=await loadWarehouseCatalog(companyId);
    }else{
      [result,catalog]=await Promise.all([apiRequest(path,{cache:'no-store'}),loadWarehouseCatalog(companyId)]);
    }
    const warehouses=new Map(availableWarehouseRows(catalog).map(row=>[row.bodegaId,row]));
    return {
      ...result,
      bodegas:(result.bodegas||[]).filter(row=>warehouses.has(row.id)).map(row=>{
        const warehouse=warehouses.get(row.id);
        return {...row,codigo:warehouse.codigo,nombre:warehouse.nombre};
      }),
      articulos:(result.articulos||[]).filter(row=>warehouses.has(row.bodegaId)).map(row=>{
        const warehouse=warehouses.get(row.bodegaId);
        return {...row,bodegaCodigo:warehouse.codigo,bodega:warehouse.nombre};
      }),
      seriales:(result.seriales||[]).filter(row=>warehouses.has(row.bodegaId)),
      warehouseMessage:warehouses.size?'':warehouseCatalogMessage(catalog,true)
    };
  }
  async function create(){
    const t=++token;view='create';operation=crypto.randomUUID();client=null;lines=[];conceptLines=[];applications=[];zeusApplications=[];advances=[];foreignAdvances=[];extraInstallments=[];receiptVisibleRows=8;zeusSearch='';dimensions=null;dimensionsError='';dirty=false;shell();$('[data-search-form]').hidden=true;$('[data-create-nav]').hidden=false;notice('Cargando catálogos…');
    if(mode==='invoice'){
      options={sucursales:[],clientes:[],conceptos:[],bodegas:[],articulos:[],seriales:[],anticipos:[]};
      portfolioTypes=[];articleIndex=[];
      invoiceSetup=Object.fromEntries(Object.keys(invoiceSetupParts).map(key=>[key,{state:'pending'}]));
      invoiceForm();notice('');
      for(const key of Object.keys(invoiceSetupParts))void loadInvoiceSetup(t,key);
      return;
    }
    try{
      const [opts,chart,withholdingChart,types]=await Promise.all([apiRequest(endpoint()+'/options',{cache:'no-store'}),apiRequest(endpoint()+'/accounts'),apiRequest(endpoint()+'/withholding-accounts'),loadPortfolioTypes()]);
      if(!current(t))return;
      options=opts;accounts=chart;withholdingAccounts=withholdingChart;portfolioTypes=types;
      receiptForm();notice('');
    }catch(error){if(current(t))notice(error.message,true);}
  }
  const invoiceSetupParts={
    options:{label:'los datos de facturación',load:()=>invoiceOptions(true),apply:applyInvoiceOptions},
    portfolio:{label:'los tipos de cartera',load:loadPortfolioTypes,apply:applyInvoicePortfolio},
    dimensions:{label:'los centros de costo',load:()=>apiRequest(endpoint()+'/accounting-dimensions').catch(error=>({error:error.message})),apply:result=>{dimensions=result;dimensionsError='';}}
  };
  function updateInvoiceSetup(){
    const area=$('[data-invoice-setup]');
    const pending=Object.values(invoiceSetup).some(part=>part.state==='pending'||part.state==='loading');
    const failures=Object.entries(invoiceSetup).filter(([,part])=>part.state==='error');
    area.hidden=!pending&&!failures.length;
    area.innerHTML=(pending?'<p>Consultando datos de facturación…</p>':'')+failures.map(([key,part])=>
      `<p class="error">No se pudieron consultar ${invoiceSetupParts[key].label}. ${esc(part.error)} <button type="button" class="button secondary" data-retry-invoice-setup="${key}" ${key==='dimensions'?'data-retry-dimensions':''}>Reintentar</button></p>`).join('');
    for(const button of area.querySelectorAll('[data-retry-invoice-setup]'))button.onclick=()=>void loadInvoiceSetup(token,button.dataset.retryInvoiceSetup);
    $('[data-document] button[type="submit"]').disabled=busy||pending||Boolean(failures.length);
  }
  async function loadInvoiceSetup(t,key){
    const part=invoiceSetup[key];
    if(part.state==='loading'||part.state==='ready')return;
    const isCurrent=()=>current(t)&&view==='create'&&mode==='invoice';
    const source=invoiceSetupParts[key];
    part.state='loading';updateInvoiceSetup();
    try{
      const result=await source.load();
      if(!isCurrent())return;
      if(!result||result.error)throw new Error(result?.error||'El servidor no devolvió los datos.');
      part.state='ready';source.apply(result);
    }catch(error){
      if(!isCurrent())return;
      part.state='error';part.error=error.message;
      if(key==='dimensions')dimensionsError=error.message;
    }
    updateInvoiceSetup();
  }
  function applyInvoiceOptions(result){
    options=result;
    articleIndex=options.busquedaArticulos?[]:catalogSearch.indexArticles(options.articulos,options.seriales);
    const branch=$('[data-document]').elements.sucursalId;
    branch.replaceChildren(new Option('Selecciona…',''),...options.sucursales.map(x=>new Option(`${x.codigo} · ${x.nombre}`,x.id)));
    branch.disabled=false;
    setClientOptions();refreshClientSuggestions?.(true);
    updateInvoiceCatalogRows();
    notice(options.warehouseMessage||'',Boolean(options.warehouseMessage));
  }
  function applyInvoicePortfolio(result){
    portfolioTypes=result;
    const portfolio=$('[data-document]').elements.claseCartera;
    portfolio.innerHTML=`<option value="">Selecciona…</option>${portfolioOptions('',true)}`;
    portfolio.disabled=false;
  }
  function clientField(){return `<div class="egreso-wide customer-client-field"><label for="customerDocumentClient">Cliente</label><div class="customer-client-combobox"><input id="customerDocumentClient" data-client type="search" placeholder="Escribe nombre o identificación…" autocomplete="off" role="combobox" aria-autocomplete="list" aria-expanded="false" aria-controls="customerClientResults" required><div id="customerClientResults" data-client-results role="listbox" hidden></div></div><input name="clienteId" type="hidden"></div>${mode==='receipt'?'<div class="customer-zeus-client-lookup"><button type="button" class="button secondary" data-find-zeus-clients>Buscar cliente en el histórico contable</button><div data-zeus-client-results></div></div>':''}<small class="egreso-help" data-client-hint></small>`;}
  function setClientOptions(){
    clientIndex=catalogSearch.indexClients(options.clientes);
  }
  function wireClient(){
    setClientOptions();let timer,sequence=0,activeIndex=-1,loading=false,visible=[];
    let invoiceMatches=[],invoiceQuery='',invoiceSearchController;
    const input=$('[data-client]'),results=$('[data-client-results]');
    function hideSuggestions(){results.hidden=true;input.setAttribute('aria-expanded','false');input.removeAttribute('aria-activedescendant');activeIndex=-1;visible=[];}
    function activateSuggestion(index){
      const buttons=[...results.querySelectorAll('[data-client-option]')];if(!buttons.length)return;
      activeIndex=(index+buttons.length)%buttons.length;
      buttons.forEach((button,position)=>button.setAttribute('aria-selected',String(position===activeIndex)));
      input.setAttribute('aria-activedescendant',buttons[activeIndex].id);
      buttons[activeIndex].scrollIntoView({block:'nearest'});
    }
    function renderClientSuggestions(preserveSelection=false){
      const term=input.value.trim();
      if(term.length<2||client&&input.value===clientLabel(client)){hideSuggestions();return;}
      const activeCustomer=preserveSelection?visible[activeIndex]?.id:null;
      const invoiceRemote=mode==='invoice'&&options.busquedaClientes;
      const optionsLoading=mode==='invoice'&&invoiceSetup.options.state!=='ready';
      visible=invoiceRemote?invoiceMatches:catalogSearch.findClients(clientIndex,term).items;activeIndex=-1;
      results.hidden=false;input.setAttribute('aria-expanded','true');input.removeAttribute('aria-activedescendant');
      results.innerHTML=visible.map((candidate,index)=>`<button id="customerClientOption${index}" type="button" role="option" aria-selected="false" data-client-option="${index}"><strong>${esc(candidate.nombre)}</strong><small>${esc(candidate.identificacion)}</small></button>`).join('')||`<p>${loading?'Buscando clientes…':optionsLoading?'El catálogo de clientes aún no está disponible.':'No hay clientes con ese dato.'}</p>`;
      results.querySelectorAll('[data-client-option]').forEach(button=>button.onclick=()=>void chooseClient(visible[Number(button.dataset.clientOption)]));
      if(activeCustomer!=null){
        const index=visible.findIndex(candidate=>candidate.id===activeCustomer);
        if(index>=0)activateSuggestion(index);
      }
    }
    async function chooseClient(selected){
      if(!selected)return;
      const changed=client?.id!==selected.id;
      client=selected;input.value=clientLabel(selected);input.setCustomValidity('');$('[name="clienteId"]').value=selected.id;
      clearTimeout(timer);invoiceSearchController?.abort();sequence++;loading=false;hideSuggestions();dirty=true;
      if(changed)await refreshClient();
    }
    results.onpointerdown=event=>event.preventDefault();
    input.onfocus=()=>{
      const term=input.value.trim();
      if(mode==='invoice'&&options.busquedaClientes&&term.length>=2&&term!==invoiceQuery&&!client)input.oninput();
      else renderClientSuggestions();
    };
    input.onblur=()=>setTimeout(()=>{if(!results.contains(document.activeElement))hideSuggestions();},120);
    input.onkeydown=event=>{
      if(event.key==='Escape'&&!results.hidden){event.preventDefault();event.stopPropagation();hideSuggestions();return;}
      if(results.hidden)return;
      if(event.key==='ArrowDown'&&visible.length){event.preventDefault();activateSuggestion(activeIndex+1);}
      else if(event.key==='ArrowUp'&&visible.length){event.preventDefault();activateSuggestion(activeIndex<0?visible.length-1:activeIndex-1);}
      else if(event.key==='Enter'&&visible.length){event.preventDefault();void chooseClient(visible[activeIndex<0?0:activeIndex]);}
    };
    const findZeus=$('[data-find-zeus-clients]');if(findZeus)findZeus.onclick=async()=>{
      const term=input.value.trim();if(term.length<3){$('[data-client-hint]').textContent='Escribe al menos tres letras o números.';return;}
      const t=token;findZeus.disabled=true;$('[data-client-hint]').textContent='Consultando el histórico de clientes…';
      try{
        const result=await apiRequest(endpoint()+'/zeus-clients?q='+encodeURIComponent(term));if(!current(t))return;
        const area=$('[data-zeus-client-results]');area.innerHTML=result.items.map(x=>`<button type="button" class="button secondary" data-link-zeus-client="${esc(x.identificacion)}">${esc(x.identificacion+' · '+x.nombre)}</button>`).join('')||'<small>Sin coincidencias en el histórico.</small>';
        area.querySelectorAll('[data-link-zeus-client]').forEach(button=>button.onclick=async()=>{
          button.disabled=true;try{
            const linked=await apiRequest(endpoint()+'/zeus-clients/link',{method:'POST',body:JSON.stringify({identificacion:button.dataset.linkZeusClient})});if(!current(t))return;
            const catalog=await apiRequest(endpoint()+`/options?clienteId=${linked.id}`);if(!current(t))return;
            options.clientes=catalog.clientes;setClientOptions();const selected=options.clientes.find(x=>x.id===linked.id);
            if(!selected)throw new Error('El cliente vinculado no aparece en el catálogo de Nexo.');
            area.replaceChildren();await chooseClient(selected);
          }catch(error){if(current(t))notice(error.message,true);}finally{if(button.isConnected)button.disabled=false;}
        });
        $('[data-client-hint]').textContent='Selecciona un cliente para vincularlo con Nexo.';
      }catch(error){if(current(t))$('[data-client-hint]').textContent=error.message;}
      finally{if(findZeus.isConnected)findZeus.disabled=false;}
    };
    input.oninput=()=>{
      clearTimeout(timer);const t=token,request=++sequence,term=input.value.trim();loading=false;
      invoiceSearchController?.abort();invoiceMatches=[];invoiceQuery='';
      if(client&&input.value!==clientLabel(client)){client=null;$('[name="clienteId"]').value='';applications=[];zeusApplications=[];advances=[];renderAllocations();}
      input.setCustomValidity(client?'':'Selecciona un cliente de los resultados.');
      const invoiceRemote=mode==='invoice'&&options.busquedaClientes&&term.length>=2&&!client;
      if(invoiceRemote){
        invoiceQuery=term;loading=true;
        $('[data-client-hint]').textContent='';renderClientSuggestions();
        const controller=new AbortController();invoiceSearchController=controller;
        timer=setTimeout(async()=>{
          if(!current(t)||controller.signal.aborted)return;
          try{
            const result=await apiRequest(endpoint()+'/customer-search?q='+encodeURIComponent(term),{cache:'no-store',signal:controller.signal});
            if(!current(t)||request!==sequence||controller.signal.aborted)return;
            invoiceMatches=result.items;loading=false;
            if(document.activeElement===input)renderClientSuggestions();
          }catch(error){
            if(!current(t)||request!==sequence||controller.signal.aborted)return;
            loading=false;invoiceQuery='';
            hideSuggestions();$('[data-client-hint]').textContent=error.message;
          }
        },250);
        return;
      }
      renderClientSuggestions();if(mode==='invoice'||term.length<2)return;
      loading=true;if(!visible.length)renderClientSuggestions();
      timer=setTimeout(async()=>{
        try{const result=await apiRequest(endpoint()+'/options?q='+encodeURIComponent(term),{cache:'no-store'});if(!current(t)||request!==sequence||input.value!==term)return;options.clientes=result.clientes;setClientOptions();loading=false;renderClientSuggestions();}
        catch(error){if(current(t)&&request===sequence){loading=false;renderClientSuggestions();$('[data-client-hint]').textContent=error.message;}}
      },250);
    };
    refreshClientSuggestions=(catalogLoaded=false)=>{
      if(client&&input.value===clientLabel(client)){
        const updated=options.clientes.find(candidate=>candidate.id===client.id);
        if(updated){client=updated;const label=clientLabel(updated);if(input.value!==label)input.value=label;}
      }
      if(catalogLoaded&&options.busquedaClientes&&document.activeElement===input&&!client)input.oninput();
      else if(!results.hidden)renderClientSuggestions(true);
    };
  }
  async function refreshClient(){
    if(!client)return;const t=token,selected=client.id;
    const invoice=mode==='invoice';
    try{const [result,historic]=await Promise.all([apiRequest(endpoint()+`/${invoice?'advances':'options'}?clienteId=${selected}`),invoice?{items:[]}:apiRequest(endpoint()+`/zeus-obligations?clienteId=${selected}`).catch(error=>({items:[],error:error.message}))]);if(!current(t)||client?.id!==selected)return;
      if(invoice){foreignAdvances=[];options.anticipos=result.items;$('[data-advance-owner-query]').value='';$('[data-advance-owner-results]').hidden=true;}else{options.facturas=result.facturas;options.anticipos=result.anticipos;options.ordenCobroCartera=result.ordenCobroCartera;options.moraMensualPct=result.moraMensualPct;}
      options.historicas=historic.items;applications=[];zeusApplications=[];advances=[];receiptVisibleRows=8;zeusSearch='';renderAllocations();$('[data-client-hint]').textContent=historic.error?'No se pudo consultar la cartera histórica: '+historic.error:'';
    }catch(error){if(current(t))notice('No se pudieron consultar saldos del cliente: '+error.message,true);}
  }
  function receiptForm(){
    automaticReceiptConcept='';
    $('[data-content]').innerHTML=`<form class="customer-receipt-form" data-document><fieldset>
      <section class="customer-receipt-card"><h3>Datos del recibo</h3><div class="customer-receipt-fields">
        <label>Sucursal<select name="sucursalId" required><option value="">Selecciona…</option>${options.sucursales.map(x=>`<option value="${x.id}">${esc(x.codigo+' · '+x.nombre)}</option>`).join('')}</select></label>
        <label>Fecha contable<input name="fechaContable" type="date" value="${today()}" required></label>
        <label>Tipo de recibo<select name="tipo"><option value="ANTICIPO">Anticipo de cliente</option><option value="CARTERA">Recaudo de cartera</option><option value="NORMAL">Recibo normal</option></select></label>
        <label>Medio de pago<select name="medioPago"><option>TRANSFERENCIA</option><option>EFECTIVO</option><option>CHEQUE</option></select></label>
        ${clientField()}<label data-reference-wrap>Referencia / cheque<input name="referencia" maxlength="20"></label>
        <p class="customer-receipt-account" data-account-hint></p>
        <label class="customer-receipt-description">Descripción del recibo<input name="concepto" maxlength="300" required></label>
        <label class="customer-receipt-description" data-contra-wrap hidden>Cuenta de contrapartida<select name="cuentaContrapartida"><option value="">Selecciona cuenta…</option>${accounts.map(a=>`<option value="${esc(a.codigo)}">${esc(a.codigo+' · '+a.nombre)}</option>`).join('')}</select></label>
      </div></section>
      <section class="customer-receipt-card" data-advance-concepts hidden></section>
      <section class="customer-receipt-card" data-normal-withholding hidden><h3>Retención practicada por el cliente</h3>
        <div class="customer-receipt-charge-grid"><div><label>Valor retenido<input name="retencionClienteValor" data-money type="text" inputmode="decimal" value="0"></label></div>
        <div><label>Cuenta de retención<select name="cuentaRetencionCliente"><option value="">Selecciona cuenta…</option>${withholdingAccounts.map(a=>`<option value="${esc(a.codigo)}">${esc(a.codigo+' · '+a.nombre)}</option>`).join('')}</select></label></div></div>
        <small data-normal-withholding-summary></small></section>
      <section class="customer-receipt-card customer-receipt-portfolio" data-portfolio-section hidden>
        <div class="customer-receipt-section-heading"><div><h3>Cuotas pendientes</h3><p class="egreso-help">Selecciona la cuota y ajusta el abono si corresponde.</p></div><label class="customer-portfolio-filter" data-portfolio-filter-wrap>Tipo de cartera<select name="claseCarteraFiltro"><option value="">Todas las facturas</option>${portfolioOptions()}</select></label></div>
        <div data-allocations></div>
        <label data-zeus-search-wrap hidden>Buscar factura en el histórico contable<input data-zeus-search placeholder="Número, cuenta o vencimiento"></label><div data-zeus-allocations></div>
      </section>
      <section class="customer-receipt-card customer-receipt-charges" data-late-interest hidden>
        <h3>Ajustes del recaudo</h3><div class="customer-receipt-charge-grid">
          <div><label>Interés de mora<input name="interesMora" data-money type="text" inputmode="decimal" value="0"></label><small>Tasa mensual <span data-late-rate></span> % · Sugerido: <b data-late-suggested></b></small></div>
          <div><label>Otros ingresos<input name="ingresoRetencionMoto" data-money type="text" inputmode="decimal" value="0"></label><small>Ingreso adicional; no reduce la cartera.</small></div>
          <div><label>Descuento por pronto pago<input name="descuentoProntoPago" data-money type="text" inputmode="decimal" value="0"></label><small>Reduce el valor recibido y cancela el mismo valor de cartera.</small></div>
        </div>
      </section>
      <div class="customer-receipt-footer"><div class="customer-receipt-total"><label>Valor total a recibir<input name="total" data-money type="text" inputmode="decimal" required></label><small data-summary></small></div><button class="button primary" type="submit">Contabilizar recibo</button></div>
    </fieldset></form>`;
    wireClient();const f=$('[data-document]');f.addEventListener('input',event=>{if(event.target.matches('[data-money]'))window.customerMoneyInput.apply(event.target);dirty=true;summary();});
    f.addEventListener('keydown',event=>{if(event.target.matches('[data-money]'))window.customerMoneyInput.erase(event.target,event);});
    f.addEventListener('focusout',event=>{if(event.target.matches('[data-money]')&&event.target.value.trim())event.target.value=amount(parseAmount(event.target.value));});
    f.elements.tipo.onchange=()=>{applications=[];zeusApplications=[];receiptVisibleRows=8;f.elements.total.value='';f.elements.interesMora.value='0';f.elements.interesMora.dataset.edited='';f.elements.ingresoRetencionMoto.value='0';f.elements.descuentoProntoPago.value='0';f.elements.retencionClienteValor.value='0';f.elements.cuentaRetencionCliente.value='';renderAllocations();};
    f.elements.interesMora.oninput=()=>{f.elements.interesMora.dataset.edited='yes';dirty=true;summary();};
    f.elements.claseCarteraFiltro.onchange=()=>{receiptVisibleRows=8;renderAllocations();};
    $('[data-zeus-search]').oninput=e=>{zeusSearch=e.target.value.trim().toLowerCase();renderZeusAllocations();};
    f.elements.sucursalId.onchange=accountHint;f.elements.medioPago.onchange=()=>{accountHint();syncReceiptReference();};
    f.elements.fechaContable.onchange=()=>{applications=[];zeusApplications=[];renderAllocations();dirty=true;};
    f.onsubmit=submitReceipt;renderAllocations();accountHint();syncReceiptReference();
  }
  function syncReceiptReference(){
    const f=$('[data-document]');if(!f||mode!=='receipt')return;
    const cash=f.elements.medioPago.value==='EFECTIVO';
    $('[data-reference-wrap]').hidden=cash;
    f.elements.referencia.required=!cash;
    if(cash)f.elements.referencia.value='';
  }
  function accountHint(){
    const f=$('[data-document]');if(!f||mode!=='receipt')return;
    const account=options.cuentas.find(x=>String(x.sucursalId)===f.elements.sucursalId.value&&x.medioPago===f.elements.medioPago.value);
    const hint=$('[data-account-hint]');
    hint.textContent=account?`Se recibirá en ${account.cuenta} · ${account.nombre}`:f.elements.sucursalId.value?'Falta configurar caja/banco para esta sucursal y medio de pago.':'La cuenta de caja/banco se mostrará al elegir sucursal.';
    hint.classList.toggle('missing',!account&&Boolean(f.elements.sucursalId.value));
  }
  function syncReceiptConcept(){
    const f=$('[data-document]');if(!f||mode!=='receipt')return;
    const field=f.elements.concepto;
    if(field.value.trim()&&field.value!==automaticReceiptConcept)return;
    const chosen=applications.map(a=>(options.facturas||[]).find(x=>x.id===a.facturaVentaId&&(x.cuotaId??null)===(a.facturaVentaCuotaId??null))).filter(Boolean)
      .sort((a,b)=>a.vence.localeCompare(b.vence)||a.id-b.id||(a.numeroCuota||0)-(b.numeroCuota||0));
    const quotas=chosen.slice(0,4).map(x=>`${x.tipoCuota==='EXTRA'?'cuota extra':'cuota'} ${x.numeroCuota||1} (${x.vence}) factura ${x.numero}`);
    const prefix=`Abono ${quotas.join('; ')}${chosen.length>4?`; y ${chosen.length-4} cuota(s) más`:''}`;
    const articles=[...new Set([...new Map(chosen.map(x=>[x.id,x])).values()].flatMap(x=>productItems(x).map(productForConcept)))];
    const room=300-prefix.length-2;
    automaticReceiptConcept=f.elements.tipo.value==='CARTERA'&&zeusApplications.length
      ?shortText('Abono factura histórica '+zeusApplications.slice(0,4).map(x=>x.obligacionZeus.numero+' ('+x.obligacionZeus.vencimiento+')').join('; '),300)
      :f.elements.tipo.value==='CARTERA'&&chosen.length
        ?shortText(prefix,300)+(articles.length&&room>2?': '+shortText(articles.join(', '),room):''):'';
    field.value=automaticReceiptConcept;
  }
  function receiptDueRow(invoice,index,selected,eligible){
    const products=productItems(invoice),identifiers=products.length===1?productIdentifiers(products[0]):[];
    return `<tr><td><input type="checkbox" data-pick="${index}" ${selected(invoice)?'checked':''} ${eligible.has(`${invoice.id}:${invoice.cuotaId??''}`)?'':'disabled'}></td>
      <td><strong>${esc(invoice.numero)}${invoice.numeroCuota?' · cuota '+invoice.numeroCuota:''}${invoice.tipoCuota==='EXTRA'?' extra':''}</strong>
      <small>${esc(invoice.vence)} · ${esc(portfolioLabel(invoice.claseCartera))}</small>
      <small class="customer-receipt-products">${esc(products.length?productSummary(productNames(invoice)):'Sin artículos registrados')}</small>
      ${identifiers.length?`<small class="customer-receipt-identifiers">${esc(identifiers.join(' · '))}</small>`:''}
      ${products.length>1?`<button type="button" class="customer-products-toggle" data-products="${index}" aria-expanded="false">Ver productos (${products.length})</button>
      <div class="customer-products-list" data-product-list="${index}" hidden>${products.map(product=>`<div><strong>${esc(product.nombre)}</strong><small>${esc(product.cantidad)} unidad(es)</small>${productIdentifiers(product).length?`<small>${esc(productIdentifiers(product).join(' · '))}</small>`:''}</div>`).join('')}</div>`:''}</td>
      <td>${money(invoice.saldo)}</td><td><input data-money type="text" inputmode="decimal" data-amount="${index}" value="${amount(selected(invoice)?.valor||invoice.saldo)}" ${selected(invoice)?'':'disabled'}></td></tr>`;
  }
  function receiptEligibility(facturas,selectedApplications,globalOrder,receiptDate){
    const all=facturas.filter(x=>x.zeusEstado==='CONTABILIZADO'&&x.fecha<=receiptDate)
      .sort((a,b)=>(globalOrder?0:a.id-b.id)||a.vence.localeCompare(b.vence)||a.id-b.id||(a.numeroCuota||0)-(b.numeroCuota||0)||(a.cuotaId||0)-(b.cuotaId||0));
    const key=x=>`${x.id}:${x.cuotaId??''}`,available=new Set(all.map(key));
    let kept=selectedApplications.filter(x=>available.has(`${x.facturaVentaId}:${x.facturaVentaCuotaId??''}`));
    const blocked=new Map(),eligible=new Set();let globallyBlocked=false;
    for(const due of all){
      const priorOpen=globalOrder?globallyBlocked:(blocked.get(due.id)||false);
      if(!priorOpen)eligible.add(key(due));
      if(priorOpen)kept=kept.filter(x=>!(x.facturaVentaId===due.id&&(x.facturaVentaCuotaId??null)===(due.cuotaId??null)));
      const payment=kept.find(x=>x.facturaVentaId===due.id&&(x.facturaVentaCuotaId??null)===(due.cuotaId??null));
      const incomplete=priorOpen||!payment||Math.round(payment.valor*100)<Math.round(due.saldo*100);
      if(globalOrder)globallyBlocked=incomplete;else blocked.set(due.id,incomplete);
    }
    return {applications:kept,eligible};
  }
  function renderAllocations(){
    const area=$('[data-allocations]');if(!area)return;
    if(mode==='invoice'){renderAdvances();return;}
    const f=$('[data-document]'),kind=f.elements.tipo.value;
    $('[data-normal-withholding]').hidden=kind!=='NORMAL';
    f.elements.cuentaRetencionCliente.required=kind==='NORMAL'&&parseAmount(f.elements.retencionClienteValor.value)>0;
    $('[data-late-interest]').hidden=kind!=='CARTERA';
    $('[data-portfolio-section]').hidden=kind!=='CARTERA';
    $('[data-contra-wrap]').hidden=kind!=='NORMAL';f.elements.cuentaContrapartida.required=kind==='NORMAL';
    f.elements.total.readOnly=kind!=='NORMAL';
    const conceptArea=$('[data-advance-concepts]');conceptArea.hidden=kind!=='ANTICIPO';
    conceptArea.querySelectorAll('[data-free-account], [data-free-value]').forEach(field=>field.disabled=kind!=='ANTICIPO');
    if(kind==='ANTICIPO'&&!conceptArea.firstElementChild){
      conceptArea.innerHTML='<h3>Destino del dinero recibido</h3><div class="customer-advance-fixed">'+[['ANTICIPO','Anticipo para compra'],['SOAT','SOAT'],['MATRICULA','Matrícula']].map(([code,label])=>`<label>${label}<input data-money type="text" inputmode="decimal" data-advance-concept="${code}"></label>`).join('')+'</div><div class="customer-extra-destinations"><div class="customer-extra-destinations-heading"><h3>Otros destinos</h3><button type="button" class="button secondary" data-add-advance-account>+ Agregar cuenta</button></div><div class="customer-free-account-head" aria-hidden="true"><span>Cuenta contable</span><span>Valor</span></div><div data-advance-account-rows></div></div>';
      const addAccountRow=()=>{
        const row=document.createElement('div');row.className='customer-free-account-row';
        row.innerHTML='<div class="customer-free-account-picker"><input data-free-account-query type="search" aria-label="Buscar cuenta contable" role="combobox" aria-autocomplete="list" aria-expanded="false" placeholder="Buscar por código o nombre…" autocomplete="off"><input data-free-account type="hidden"><div class="customer-free-account-results" data-free-account-results role="listbox" hidden></div></div><input data-free-value data-money aria-label="Valor" placeholder="Valor" type="text" inputmode="decimal"><button type="button" class="button secondary" data-remove-free-account aria-label="Quitar cuenta">Quitar</button>';
        wireFreeAccountSearch(row);
        row.querySelector('[data-remove-free-account]').onclick=()=>{row.remove();dirty=true;summary();};
        conceptArea.querySelector('[data-advance-account-rows]').append(row);
      };
      conceptArea.querySelector('[data-add-advance-account]').onclick=()=>{addAccountRow();dirty=true;};
      addAccountRow();
    }
    if(kind!=='CARTERA'){area.replaceChildren();$('[data-zeus-allocations]').replaceChildren();syncReceiptConcept();summary();return;}
    const selected=x=>applications.find(a=>a.facturaVentaId===x.id&&(a.facturaVentaCuotaId??null)===(x.cuotaId??null));
    const globalOrder=options.ordenCobroCartera==='MAS_VENCIDA';
    const order=receiptEligibility(options.facturas||[],applications,globalOrder,f.elements.fechaContable.value);
    applications=order.applications;const eligible=order.eligible;
    if(!applications.length&&!zeusApplications.length)f.elements.descuentoProntoPago.value='0';
    const shown=(options.facturas||[]).filter(x=>!f.elements.claseCarteraFiltro.value||x.claseCartera===f.elements.claseCarteraFiltro.value);
    const visible=shown.slice(0,receiptVisibleRows);
    const remaining=shown.length-receiptVisibleRows;
    area.innerHTML=`<p class="customer-receipt-order">${globalOrder?'Paga primero la cuota más antigua del cliente.':'Paga primero las cuotas anteriores de cada factura.'} La primera cuota permitida puede pagarse antes del vencimiento.</p><div class="table-wrap customer-receipt-dues"><table><thead><tr><th>Aplicar</th><th>Factura / cuota y artículos</th><th>Saldo</th><th>Abono</th></tr></thead><tbody>${visible.map((x,i)=>receiptDueRow(x,i,selected,eligible)).join('')||'<tr><td colspan="4">No hay cuotas pendientes en esta categoría.</td></tr>'}</tbody></table></div>${remaining>0?`<button type="button" class="button secondary customer-receipt-more" data-show-more>Mostrar ${Math.min(8,remaining)} más · ${remaining} ${remaining===1?'restante':'restantes'}</button>`:''}`;
    area.querySelector('[data-show-more]')?.addEventListener('click',()=>{receiptVisibleRows+=8;renderAllocations();});
    area.querySelectorAll('[data-products]').forEach(button=>button.onclick=()=>{
      const list=area.querySelector(`[data-product-list="${button.dataset.products}"]`);list.hidden=!list.hidden;
      button.setAttribute('aria-expanded',String(!list.hidden));button.textContent=list.hidden?`Ver productos (${list.childElementCount})`:'Cerrar productos';
    });
    area.querySelectorAll('[data-pick]').forEach(box=>box.onchange=()=>{
      const invoice=shown[Number(box.dataset.pick)];
      applications=applications.filter(a=>!(a.facturaVentaId===invoice.id&&(a.facturaVentaCuotaId??null)===(invoice.cuotaId??null)));
      if(box.checked){zeusApplications=[];applications.push({facturaVentaId:invoice.id,facturaVentaCuotaId:invoice.cuotaId??null,valor:invoice.saldo});}
      renderAllocations();dirty=true;
    });
    area.querySelectorAll('[data-amount]').forEach(input=>input.oninput=()=>{
      const invoice=shown[Number(input.dataset.amount)],item=selected(invoice);if(item)item.valor=parseAmount(input.value);
      summary();dirty=true;
    });area.querySelectorAll('[data-amount]').forEach(input=>input.onchange=()=>renderAllocations());renderZeusAllocations();syncReceiptConcept();summary();
  }
  function wireFreeAccountSearch(row){
    const input=row.querySelector('[data-free-account-query]'),code=row.querySelector('[data-free-account]'),results=row.querySelector('[data-free-account-results]');
    const normalize=text=>String(text??'').normalize('NFD').replace(/[\u0300-\u036f]/g,'').toLowerCase();
    let visible=[],active=0;
    const hide=()=>{results.hidden=true;input.setAttribute('aria-expanded','false');};
    const choose=item=>{code.value=item.codigo;input.value=`${item.codigo} · ${item.nombre}`;hide();dirty=true;summary();};
    const show=()=>{
      const term=normalize(input.value.trim());
      visible=(term?accounts.filter(a=>normalize(`${a.codigo} ${a.nombre}`).includes(term)):accounts).slice(0,8);
      active=0;results.innerHTML=visible.map((a,i)=>`<button type="button" role="option" data-account-index="${i}"><strong>${esc(a.codigo)}</strong><span>${esc(a.nombre)}</span></button>`).join('')||'<small>No se encontraron cuentas.</small>';
      results.hidden=false;input.setAttribute('aria-expanded','true');
      results.querySelectorAll('[data-account-index]').forEach(button=>button.onclick=()=>choose(visible[Number(button.dataset.accountIndex)]));
    };
    input.onfocus=show;
    input.oninput=()=>{code.value='';show();};
    input.onkeydown=event=>{
      if(event.key==='Escape'){hide();return;}
      if(event.key==='ArrowDown'||event.key==='ArrowUp'){event.preventDefault();active=(active+(event.key==='ArrowDown'?1:-1)+visible.length)%Math.max(visible.length,1);results.querySelectorAll('[data-account-index]').forEach((button,i)=>button.setAttribute('aria-selected',String(i===active)));}
      if(event.key==='Enter'&&!results.hidden&&visible.length){event.preventDefault();choose(visible[active]);}
    };
    input.onblur=()=>setTimeout(hide,120);
  }
  function renderZeusAllocations(){
    const area=$('[data-zeus-allocations]');if(!area)return;
    const items=options.historicas||[],key=x=>JSON.stringify(x),selected=x=>zeusApplications.find(a=>key(a.obligacionZeus)===key(x.clave));
    $('[data-zeus-search-wrap]').hidden=!items.length;
    if(!items.length){area.innerHTML='';return;}
    const filtered=items.map((item,index)=>({item,index})).filter(({item})=>!zeusSearch||[item.clave.numero,item.clave.tipo,item.clave.cuenta,item.clave.vencimiento].some(value=>value.toLowerCase().includes(zeusSearch)));
    const shown=filtered.slice(0,80);
    area.innerHTML=`<h3>Cuotas del histórico contable</h3><small>${filtered.length} cuota(s) · mostrando ${shown.length}. Escribe para acotar la búsqueda.</small><div class="table-wrap customer-receipt-dues"><table><thead><tr><th>Aplicar</th><th>Factura / vencimiento</th><th>Cuenta</th><th>Saldo</th><th>Abono</th></tr></thead><tbody>${shown.map(({item:x,index:i})=>`<tr><td><input type="checkbox" data-zeus-pick="${i}" ${selected(x)?'checked':''} ${applications.length?'disabled':''}></td><td>${esc(x.clave.tipo+' '+x.clave.numero)}<small>${esc(x.clave.vencimiento)}</small></td><td>${esc(x.clave.cuenta)}</td><td>${money(x.saldo)}</td><td><input data-money type="text" inputmode="decimal" data-zeus-amount="${i}" value="${amount(selected(x)?.valor||x.saldo)}" ${selected(x)?'':'disabled'}></td></tr>`).join('')}</tbody></table></div>`;
    area.querySelectorAll('[data-zeus-pick]').forEach(box=>box.onchange=()=>{
      const item=items[Number(box.dataset.zeusPick)];zeusApplications=zeusApplications.filter(x=>key(x.obligacionZeus)!==key(item.clave));
      if(box.checked)zeusApplications.push({facturaVentaId:0,facturaVentaCuotaId:null,obligacionZeus:item.clave,valor:item.saldo});
      renderAllocations();dirty=true;
    });
    area.querySelectorAll('[data-zeus-amount]').forEach(input=>input.oninput=()=>{
      const item=items[Number(input.dataset.zeusAmount)],app=selected(item);if(app)app.valor=parseAmount(input.value);
      syncReceiptConcept();summary();dirty=true;
    });
  }
  function lateInterestSuggestion(){
    const f=$('[data-document]');if(!f||f.elements.tipo.value!=='CARTERA')return 0;
    const date=f.elements.fechaContable.value,rate=Number(options.moraMensualPct||0);
    if(!date||!rate)return 0;
    const day=Date.parse(date+'T00:00:00Z');
    const cents=applications.reduce((sum,item)=>{
      const due=(options.facturas||[]).find(x=>x.id===item.facturaVentaId&&(x.cuotaId??null)===(item.facturaVentaCuotaId??null));
      if(!due||!due.vence)return sum;
      const days=Math.max(0,Math.round((day-Date.parse(due.vence+'T00:00:00Z'))/86400000));
      return sum+Number(item.valor||0)*rate*days/3000;
    },0)+zeusApplications.reduce((sum,item)=>{
      const due=item.obligacionZeus?.vencimiento?.replaceAll('/','-');if(!due)return sum;
      const days=Math.max(0,Math.round((day-Date.parse(due+'T00:00:00Z'))/86400000));
      return sum+Number(item.valor||0)*rate*days/3000;
    },0);
    return Math.round((cents+Number.EPSILON)*100)/100;
  }
  function summary(){
    const f=$('[data-document]');if(!f)return;
    if(mode==='receipt'){
      if(f.elements.tipo.value==='CARTERA'){
        const suggested=lateInterestSuggestion(),interest=f.elements.interesMora;
        $('[data-late-rate]').textContent=String(options.moraMensualPct||0);
        $('[data-late-suggested]').textContent=money(suggested);
        if(interest.dataset.edited!=='yes')interest.value=amount(suggested);
        f.elements.total.value=amount(([...applications,...zeusApplications].reduce((s,x)=>s+Math.round(Number(x.valor||0)*100),0)+Math.round(parseAmount(interest.value)*100)+Math.round(parseAmount(f.elements.ingresoRetencionMoto.value)*100)-Math.round(parseAmount(f.elements.descuentoProntoPago.value)*100))/100);
      }
      if(f.elements.tipo.value==='ANTICIPO')f.elements.total.value=amount(Math.round([...$('[data-advance-concepts]').querySelectorAll('[data-advance-concept], [data-free-value]')].reduce((s,x)=>s+Math.round(parseAmount(x.value)*100),0))/100);
      if(f.elements.tipo.value==='NORMAL'){
        const retained=parseAmount(f.elements.retencionClienteValor.value),received=parseAmount(f.elements.total.value);
        f.elements.cuentaRetencionCliente.required=retained>0;
        $('[data-normal-withholding-summary]').textContent=retained>0?`Pago registrado: ${money(received+retained)} · Recibido: ${money(received)} · Retenido: ${money(retained)}`:'';
      }
      $('[data-summary]').textContent=f.elements.tipo.value==='CARTERA'
        ?`Cuotas ${money([...applications,...zeusApplications].reduce((s,x)=>s+Number(x.valor||0),0))} · Mora ${money(parseAmount(f.elements.interesMora.value))} · Otros ingresos ${money(parseAmount(f.elements.ingresoRetencionMoto.value))} · Descuento ${money(parseAmount(f.elements.descuentoProntoPago.value))}`
        :`Total recibido: ${money(parseAmount(f.elements.total.value))}`;
    }else invoiceSummary();
  }
  async function submitReceipt(event){
    event.preventDefault();if(busy)return;const f=event.target;
    if(!client){notice('Selecciona un cliente de los resultados.',true);return;}
    const kind=f.elements.tipo.value,total=parseAmount(f.elements.total.value);
    const freeRows=kind==='ANTICIPO'?[...$('[data-advance-account-rows]').querySelectorAll('.customer-free-account-row')].map(row=>({codigo:'LIBRE',cuentaZeus:row.querySelector('[data-free-account]').value,valor:parseAmount(row.querySelector('[data-free-value]').value),busqueda:row.querySelector('[data-free-account-query]').value})):[];
    if(freeRows.some(x=>(x.busqueda||x.valor)&&(!x.cuentaZeus||!Number.isFinite(x.valor)||x.valor<=0))){notice('Selecciona una cuenta de los resultados y escribe un valor positivo en cada destino adicional.',true);return;}
    const conceptos=kind==='ANTICIPO'?[...$('[data-advance-concepts]').querySelectorAll('[data-advance-concept]')].map(x=>({codigo:x.dataset.advanceConcept,valor:parseAmount(x.value)})).filter(x=>x.valor>0).concat(freeRows.filter(x=>x.cuentaZeus).map(({codigo,cuentaZeus,valor})=>({codigo,cuentaZeus,valor}))):[];
    if(kind==='ANTICIPO'&&(!conceptos.length||Math.round(conceptos.reduce((sum,x)=>sum+x.valor,0)*100)!==Math.round(total*100))){notice('Indica al menos un destino y comprueba que los valores sumen el total recibido.',true);return;}
    const interesMora=kind==='CARTERA'?parseAmount(f.elements.interesMora.value):0;
    const ingresoRetencionMoto=kind==='CARTERA'?parseAmount(f.elements.ingresoRetencionMoto.value):0;
    const descuentoProntoPago=kind==='CARTERA'?parseAmount(f.elements.descuentoProntoPago.value):0;
    const retencionClienteValor=kind==='NORMAL'?parseAmount(f.elements.retencionClienteValor.value):0;
    const cuentaRetencionCliente=kind==='NORMAL'&&retencionClienteValor>0?f.elements.cuentaRetencionCliente.value:null;
    const cuotas=[...applications,...zeusApplications].reduce((s,a)=>s+Number(a.valor||0),0);
    if(kind==='CARTERA'&&(!applications.length&&!zeusApplications.length||applications.length&&zeusApplications.length||!Number.isFinite(interesMora)||interesMora<0||!Number.isFinite(ingresoRetencionMoto)||ingresoRetencionMoto<0||!Number.isFinite(descuentoProntoPago)||descuentoProntoPago<0||descuentoProntoPago>=cuotas||Math.round((cuotas+interesMora+ingresoRetencionMoto-descuentoProntoPago)*100)!==Math.round(total*100))){notice('Revisa las cuotas y el descuento: el valor recibido debe ser igual a cuotas más cargos menos descuento. Cobra las cuotas del histórico contable en un recibo separado.',true);return;}
    if(kind==='NORMAL'&&(!Number.isFinite(retencionClienteValor)||retencionClienteValor<0||retencionClienteValor>0&&!cuentaRetencionCliente)){notice('Selecciona la cuenta contable para la retención del cliente.',true);return;}
    if(!options.cuentas.some(x=>String(x.sucursalId)===f.elements.sucursalId.value&&x.medioPago===f.elements.medioPago.value)){notice('Configura la caja o el banco de esta sucursal.',true);return;}
    const body={operacionGuid:operation,sucursalId:Number(f.elements.sucursalId.value),clienteId:client.id,fechaContable:f.elements.fechaContable.value,tipo:kind,medioPago:f.elements.medioPago.value,referencia:f.elements.referencia.value,concepto:f.elements.concepto.value,total,interesMora,ingresoRetencionMoto,descuentoProntoPago,retencionClienteValor,cuentaRetencionCliente,cuentaContrapartida:kind==='NORMAL'?f.elements.cuentaContrapartida.value:null,aplicaciones:kind==='CARTERA'?[...applications,...zeusApplications]:[],conceptos:kind==='ANTICIPO'?conceptos:null};
    await send(body,'Recibo');
  }
  function invoiceForm(){
    $('[data-content]').innerHTML=`<div class="workflow-notice" data-invoice-setup role="status"></div><form data-document><fieldset><h3>Nueva factura de venta</h3><p class="egreso-help">Precio unitario con IVA incluido. Esta referencia ERP no reemplaza la facturación electrónica.</p><div class="egreso-grid">
      <label>Sucursal<select name="sucursalId" required disabled><option value="">Cargando sucursales…</option></select></label>
      <label>Referencia ERP<input name="numero" maxlength="15" value="FV-${Date.now().toString(36).toUpperCase()}" required></label>
      <label>Fecha contable<input name="fechaContable" type="date" value="${today()}" required></label>
      ${clientField()}</div>
      <div class="customer-invoice-meta"><label>Tipo de cartera<select name="claseCartera" required disabled><option value="">Cargando tipos de cartera…</option></select></label><label>Observación de la venta o garantía<textarea name="observacion" maxlength="1000" rows="2" placeholder="Información que conviene conservar con la factura"></textarea></label></div>
      <div class="egreso-grid"><label data-concept-warehouse hidden>Bodega para cuenta de clientes<select name="bodegaCarteraId"><option value="">Selecciona bodega…</option></select></label></div>
      <div class="egreso-toolbar"><h3>Artículos y conceptos</h3><button type="button" class="button secondary" data-add-line>Agregar artículo</button><button type="button" class="button secondary" data-add-concept>Agregar concepto</button></div>
      <div class="table-wrap customer-sale-lines"><table><thead><tr><th>Artículo / bodega</th><th>Cant.</th><th>Precio con IVA</th><th>Descuento %</th><th>IVA</th><th>Seriales</th><th>Acción</th></tr></thead><tbody data-lines></tbody></table></div>
      <div class="table-wrap"><table><thead><tr><th>Concepto de venta</th><th>Cuenta de ingreso</th><th>Valor</th><th></th></tr></thead><tbody data-concept-lines></tbody></table></div>
      <div class="customer-profit-preview" data-profit-preview></div>
      <div class="customer-advance-source"><label for="customerAdvanceOwner">Anticipo a nombre de otra persona</label><input id="customerAdvanceOwner" data-advance-owner-query type="search" maxlength="100" autocomplete="off" placeholder="Busca por nombre, identificación o RC…" aria-controls="customerAdvanceOwnerResults"><div id="customerAdvanceOwnerResults" class="customer-advance-source-results" data-advance-owner-results hidden></div><small data-advance-owner-status role="status" aria-live="polite"></small></div>
      <div data-allocations></div><div class="customer-invoice-settings"><p class="egreso-help" data-general-center-hint>El centro de costo se toma de la bodega de la venta.</p>
      <section class="customer-installment-settings"><div class="customer-extra-heading"><strong>Cuotas extraordinarias</strong><button type="button" class="button secondary" data-add-extra>+ Agregar cuota extra</button></div><div data-extra-rows></div><h3 class="customer-regular-heading">Plan de cuotas</h3><div class="customer-installment-fields"><label>Primer vencimiento<input name="vencimiento" type="date" value="${today()}" required></label><label>Número de cuotas ordinarias<input name="cuotas" type="number" min="1" max="120" step="1" value="1" required></label><label>Vencimiento de las siguientes cuotas<select name="frecuenciaCuotas" required><option value="DIA_FIJO_MES">Mismo día de cada mes</option><option value="CADA_30_DIAS">Cada 30 días</option></select></label></div><small>Mensual: conserva el día del primer vencimiento. También puedes elegir cada 30 días.</small></section></div>
      <div data-installments></div>
       <div class="egreso-toolbar"><strong data-summary></strong><button class="button primary" type="submit" disabled>Emitir factura o solicitar autorización</button></div></fieldset></form>`;
    wireClient();wireAdvanceSource();const f=$('[data-document]');f.oninput=()=>{dirty=true;summary();};
    f.addEventListener('input',event=>{if(event.target.matches('[data-money]'))window.customerMoneyInput.apply(event.target);});
    f.addEventListener('keydown',event=>{if(event.target.matches('[data-money]'))window.customerMoneyInput.erase(event.target,event);});
    f.addEventListener('focusout',event=>{if(event.target.matches('[data-money]'))event.target.value=amount(parseAmount(event.target.value));});
    f.elements.frecuenciaCuotas.onchange=()=>{dirty=true;summary();};f.elements.vencimiento.onchange=()=>{dirty=true;summary();};
    f.elements.sucursalId.onchange=()=>{
      lines=[];
      if(options.busquedaArticulos){options.articulos=[];options.seriales=[];}
      f.elements.bodegaCarteraId.value='';addLine();
    };
    f.elements.bodegaCarteraId.onchange=()=>{updateGeneralCenterHint();dirty=true;};
    $('[data-add-line]').onclick=()=>addLine();$('[data-add-concept]').onclick=addConcept;
    $('[data-add-extra]').onclick=()=>{extraInstallments.push({vencimiento:'',valor:0});renderExtraInstallments();dirty=true;};
    f.onsubmit=submitInvoice;addLine(false);renderConcepts();renderAllocations();renderExtraInstallments();
    invoiceFormToken=token;
  }
  function renderExtraInstallments(){
    const area=$('[data-extra-rows]');if(!area)return;
    area.innerHTML=extraInstallments.map((x,i)=>`<div class="customer-extra-row" data-extra="${i}"><label>Vencimiento<input data-extra-date type="date" value="${esc(x.vencimiento)}" required></label><label>Valor<input data-extra-amount data-money type="text" inputmode="decimal" value="${x.valor?amount(x.valor):''}" required></label><button type="button" class="button secondary" data-remove-extra>Quitar</button></div>`).join('');
    area.querySelectorAll('[data-extra]').forEach(row=>{const x=extraInstallments[Number(row.dataset.extra)];
      row.querySelector('[data-extra-date]').onchange=event=>{x.vencimiento=event.target.value;dirty=true;summary();};
      row.querySelector('[data-extra-amount]').oninput=event=>{x.valor=parseAmount(event.target.value);dirty=true;summary();};
      row.querySelector('[data-remove-extra]').onclick=()=>{extraInstallments.splice(Number(row.dataset.extra),1);renderExtraInstallments();dirty=true;};
    });summary();
  }
  function articleChoices(){
    const branch=$('[data-document]')?.elements.sucursalId.value;
    return (options.articulos||[]).filter(a=>String(a.sucursalId)===branch);
  }
  const articlePairKey=(article,warehouse)=>`${article}|${warehouse}`;
  function selectedInvoiceArticlePairs(){
    const pairs=new Map();
    for(const {articuloId,bodegaId} of lines){
      if(articuloId&&bodegaId)pairs.set(articlePairKey(articuloId,bodegaId),{articuloId,bodegaId});
    }
    return [...pairs.values()];
  }
  function refreshInvoiceCatalog(force=false){
    const t=token;
    if(!current(t)||invoiceFormToken!==t||invoiceSetup.options.state!=='ready')return Promise.resolve(false);
    const remote=options.busquedaArticulos===true;
    const currentBranch=()=>$('[data-document]').elements.sucursalId.value;
    const branch=currentBranch(),pairs=remote?selectedInvoiceArticlePairs():[];
    const signature=remote?`${branch}/${JSON.stringify(pairs)}`:'';
    if(!force&&invoiceCatalogRequest?.token===t&&invoiceCatalogRequest.signature===signature&&invoiceCatalogRequest.pending)return invoiceCatalogRequest.promise;
    if(remote&&!pairs.length&&!force)return Promise.resolve(true);
    const request={token:t,signature,pending:true};
    invoiceCatalogRequest=request;
    const refreshed=remote?Promise.all([
      pairs.length?apiRequest(endpoint()+`/article-details?sucursalId=${branch}`,{method:'POST',body:JSON.stringify(pairs)}):{articulos:[],seriales:[]},
      force?invoiceOptions(true):null
    ]).then(([details,setup])=>({...setup,...details})):invoiceOptions();
    request.promise=refreshed.then(fresh=>{
      if(!current(t))return false;
      if(invoiceCatalogRequest!==request)return invoiceCatalogRequest.signature===signature?invoiceCatalogRequest.promise:false;
      if(remote&&`${currentBranch()}/${JSON.stringify(selectedInvoiceArticlePairs())}`!==signature)return false;
      options.articulos=fresh.articulos;
      options.seriales=fresh.seriales;
      if(fresh.bodegas){options.bodegas=fresh.bodegas;options.warehouseMessage=fresh.warehouseMessage;}
      if(fresh.maxDescuentoVentaPct!=null)options.maxDescuentoVentaPct=fresh.maxDescuentoVentaPct;
      if(!remote)articleIndex=catalogSearch.indexArticles(fresh.articulos,fresh.seriales);
      const customersChanged=!options.busquedaClientes&&!fresh.busquedaClientes&&fresh.clientes&&(options.clientes.length!==fresh.clientes.length||options.clientes.some((customer,index)=>{
        const latest=fresh.clientes[index];
        return customer.id!==latest.id||customer.nombre!==latest.nombre||customer.identificacion!==latest.identificacion||customer.zeusEstado!==latest.zeusEstado;
      }));
      if(customersChanged){
        options.clientes=fresh.clientes;
        setClientOptions();
        refreshClientSuggestions?.();
      }
      updateInvoiceCatalogRows();
      if(catalogDialog.open&&(!remote||force))refreshArticlePicker?.();
      if(serialDialog.open)refreshSerialPicker?.();
      return true;
    }).catch(error=>{
      if(!current(t))return false;
      if(invoiceCatalogRequest!==request)return invoiceCatalogRequest.signature===signature?invoiceCatalogRequest.promise:false;
      throw error;
    }).finally(()=>{request.pending=false;});
    return request.promise;
  }
  function refreshOpenInvoice(companyId,force=false){
    if(document.hidden||busy||String(companyId)!==String(company))return;
    void refreshInvoiceCatalog(force).catch(()=>{});
  }
  const catalogChannel=typeof BroadcastChannel==='function'?new BroadcastChannel('nexo-sales-catalog'):null;
  catalogChannel?.addEventListener('message',event=>refreshOpenInvoice(event.data,true));
  window.notifySaleCatalogChange=companyId=>{
    refreshOpenInvoice(companyId,true);
    catalogChannel?.postMessage(companyId);
  };
  window.addEventListener('focus',()=>refreshOpenInvoice(company));
  document.addEventListener('visibilitychange',()=>refreshOpenInvoice(company));

  function addLine(markDirty=true){lines.push({articuloId:0,bodegaId:0,cantidad:1,precioBaseConIva:0,descuentoPorcentaje:0,precioUnitarioConIva:0,unidadesSerializadas:[]});renderLines();if(markDirty)dirty=true;}
  function updateLinePrice(line){line.precioUnitarioConIva=Math.round(Number(line.precioBaseConIva||0)*(1-Number(line.descuentoPorcentaje||0)/100)*100)/100;}
  function updateInvoiceWarehouseOptions(){
    const f=$('[data-document]');
    $('[data-concept-warehouse]').hidden=lines.length>0;
    const warehouses=(options.bodegas||[]).filter(x=>String(x.sucursalId)===f.elements.sucursalId.value);
    const select=f.elements.bodegaCarteraId;
    select.title=options.warehouseMessage||'';
    const choices=[['','Selecciona bodega…'],...warehouses.map(x=>[String(x.id),`${x.codigo} · ${x.nombre}`])];
    if(select.options.length!==choices.length||choices.some(([value,text],index)=>select.options[index].value!==value||select.options[index].text!==text)){
      const previous=select.value;
      select.replaceChildren(...choices.map(([value,text])=>new Option(text,value)));
      select.value=choices.some(([value])=>value===previous)?previous:'';
    }
    select.required=lines.length===0;
  }
  function updateInvoiceCatalogRows(){
    updateInvoiceWarehouseOptions();
    const choices=articleChoices();
    const replaceText=(element,text)=>{if(element.textContent!==text)element.textContent=text;};
    $('[data-lines]').querySelectorAll('[data-line]').forEach(row=>{
      const index=Number(row.dataset.line),line=lines[index];
      const item=choices.find(a=>a.id===line.articuloId&&a.bodegaId===line.bodegaId);
      replaceText(row.querySelector('[data-article-name]'),item?`${item.codigo} · ${item.descripcion}`:line.articuloId?'Artículo ya no disponible':'Sin artículo seleccionado');
      replaceText(row.querySelector('[data-article-stock]'),item?`${item.bodegaCodigo} · ${item.bodega} · Disponible ${item.existencia}`:'Busca por nombre, código, chasis, motor o VIN');
      const iva=row.querySelector('.customer-vat-cell');
      replaceText(iva,item?.iva==null?'—':`${item.iva} %`);
      iva.title=item?.iva==null?'IVA pendiente de clasificar':'';
      const serialCell=row.querySelector('[data-serial-cell]');
      const serialButton=serialCell.querySelector('[data-choose-serial]');
      if(Boolean(item?.serial)!==Boolean(serialButton)){
        serialCell.innerHTML=serialCellContent(line,item);
        serialCell.querySelector('[data-choose-serial]')?.addEventListener('click',()=>void openSerialPicker(index));
      }
    });
    updateGeneralCenterHint();renderInvoiceProfitPreview();
  }
  function serialCellContent(line,item){
    return item?.serial?`<button type="button" class="button secondary customer-serial-trigger" data-choose-serial>Buscar seriales</button><small class="customer-serial-count">${line.unidadesSerializadas.length} de ${esc(line.cantidad)} seleccionada(s)</small>`:'—';
  }
  function renderLines(){
    const area=$('[data-lines]');if(!area)return;const choices=articleChoices();
    updateInvoiceWarehouseOptions();
    area.innerHTML=lines.map((line,index)=>{
      const item=choices.find(a=>a.id===line.articuloId&&a.bodegaId===line.bodegaId);
      return `<tr data-line="${index}"><td><div class="customer-article-choice"><span><strong data-article-name>${item?esc(item.codigo+' · '+item.descripcion):'Sin artículo seleccionado'}</strong><small data-article-stock>${item?esc(item.bodegaCodigo+' · '+item.bodega+' · Disponible '+item.existencia):'Busca por nombre, código, chasis, motor o VIN'}</small></span><button type="button" class="button secondary" data-find-article>${item?'Cambiar':'Buscar'}</button></div></td>
        <td><input data-qty type="number" min="0.000001" step="0.000001" value="${esc(line.cantidad)}" required></td>
        <td><input data-base-price data-money type="text" inputmode="decimal" value="${line.precioBaseConIva?amount(line.precioBaseConIva):''}" aria-label="Precio con IVA" required></td>
        <td><input data-discount type="number" min="0" max="100" step="0.01" value="${esc(line.descuentoPorcentaje||0)}" aria-label="Descuento porcentual"></td>
        <td class="customer-vat-cell" ${item?.iva==null?'title="IVA pendiente de clasificar"':''}>${item?.iva==null?'—':esc(item.iva+' %')}</td>
        <td data-serial-cell>${serialCellContent(line,item)}</td>
        <td class="customer-remove-cell"><button type="button" class="button secondary" data-remove aria-label="Quitar artículo">Quitar</button></td></tr>`;
    }).join('');
    area.querySelectorAll('[data-line]').forEach(row=>{
      const line=lines[Number(row.dataset.line)];
      row.querySelector('[data-find-article]').onclick=()=>openCatalogPicker('article',Number(row.dataset.line));
      row.querySelector('[data-qty]').oninput=event=>{line.cantidad=Number(event.target.value);summary();dirty=true;};
      const refreshPrice=()=>{updateLinePrice(line);summary();dirty=true;};
      row.querySelector('[data-base-price]').oninput=event=>{line.precioBaseConIva=parseAmount(event.target.value);refreshPrice();};
      row.querySelector('[data-discount]').oninput=event=>{line.descuentoPorcentaje=Number(event.target.value);refreshPrice();};
      row.querySelector('[data-choose-serial]')?.addEventListener('click',()=>void openSerialPicker(Number(row.dataset.line)));
      row.querySelector('[data-remove]').onclick=()=>{lines.splice(Number(row.dataset.line),1);renderLines();dirty=true;};
    });updateGeneralCenterHint();summary();
  }
  function openCatalogPicker(kind,index){
    if(invoiceSetup.options.state!=='ready'){notice('Espera a que se carguen los datos de facturación.',true);return;}
    const articleMode=kind==='article';
    const remote=articleMode&&options.busquedaArticulos===true,t=token;
    const branch=$('[data-document]')?.elements.sucursalId.value;
    if(articleMode&&!branch){notice('Selecciona primero la sucursal de la factura.',true);return;}
    const title=articleMode?'Buscar artículo':'Buscar concepto';
    const help=remote?'Busca por nombre, código, presentación, código de barras, chasis, VIN o motor.':articleMode?'Busca por nombre, código, chasis, VIN o motor.':'Busca el concepto por nombre o código.';
    catalogDialog.innerHTML=`<div class="customer-catalog-heading"><div><span class="dialog-kicker">FACTURA DE VENTA</span><h2 id="customerCatalogTitle">${title}</h2><p>${help}</p></div><button type="button" class="dialog-close" data-close-catalog aria-label="Cerrar">×</button></div><label class="customer-catalog-search">${articleMode?'Artículo, chasis, motor o VIN':'Concepto de venta'}<input type="search" data-catalog-query autocomplete="off" placeholder="Escribe para buscar…" aria-controls="customerCatalogResults"></label><p class="customer-catalog-count" data-catalog-count role="status"></p><div id="customerCatalogResults" class="customer-catalog-results"></div>`;
    const input=catalogDialog.querySelector('[data-catalog-query]');
    const results=catalogDialog.querySelector('.customer-catalog-results');
    const count=catalogDialog.querySelector('[data-catalog-count]');
    let refreshing=articleMode&&!remote,catalogError='',remoteResults=null,lookupTimer,lookupController;
    const pickerIsOpen=()=>current(t)&&catalogDialog.open&&input.isConnected;
    const statusLabels={
      BODEGA_SIN_SUCURSAL:'Bodega sin sucursal asignada',
      OTRA_SUCURSAL:'Disponible en otra sucursal',
      SIN_BODEGA:'Sin bodega habilitada para la venta',
      SIN_EXISTENCIAS:'Sin existencias disponibles'
    };
    function renderResults(){
      if(refreshing){count.textContent=remote?'Buscando artículos…':'Actualizando existencias…';results.innerHTML='';return;}
      if(catalogError){count.textContent='No se pudo consultar el catálogo.';results.innerHTML=`<p class="customer-catalog-empty">${esc(catalogError)}</p><button type="button" class="button secondary" data-retry-catalog>Reintentar</button>`;results.querySelector('[data-retry-catalog]').onclick=remote?searchRemote:()=>void loadArticles();return;}
      const query=input.value.trim();
      if(!query){count.textContent='';results.innerHTML='<p class="customer-catalog-empty">Escribe para encontrar el artículo o concepto. No necesitas recorrer un listado.</p>';return;}
      const found=remote?remoteResults:articleMode?catalogSearch.findArticles(articleIndex,branch,query):catalogSearch.findConcepts(options.conceptos,query);
      if(!found)return;
      count.textContent=remote?`${found.items.length} resultado(s)${found.hasMore?' · Refina la búsqueda para ver más coincidencias.':''}`:`${found.total} resultado(s)${found.total>found.items.length?` · Mostrando los primeros ${found.items.length}`:''}`;
      results.innerHTML=found.items.map((entry,position)=>{
        if(!articleMode)return `<button type="button" class="customer-catalog-result" data-result="${position}"><span><strong>${esc(entry.codigo+' · '+entry.nombre)}</strong><small>Cuenta contable ${esc(entry.cuentaIngresoZeus)}</small></span><span aria-hidden="true">→</span></button>`;
        const article=entry.article;
        const status=statusLabels[article.disponibilidad]||(remote&&!article.bodegaId?statusLabels.SIN_BODEGA:article.inventario&&Number(article.existencia)<=0?'Agotado':'');
        const reserved=entry.exactSerialId&&lines.some((other,lineIndex)=>lineIndex!==index&&other.unidadesSerializadas.includes(entry.exactSerialId));
        const identifiers=(entry.matches||[]).slice(0,2).map(serial=>`${serial.type} ${serial.value}`).join(' · ');
        const label=[article.codigo,article.descripcion,article.presentacion].filter(Boolean).join(' · ');
        const stock=status||(article.inventario?`Disponible ${article.existencia}`:'Sin control de existencias');
        const detail=[article.bodegaCodigo,article.bodega,stock].filter(Boolean).join(' · ');
        return `<button type="button" class="customer-catalog-result" data-result="${position}" ${status||reserved?'disabled':''}><span><strong>${esc(label)}</strong><small>${esc(detail)}</small>${identifiers?`<small class="customer-catalog-serial">${esc(identifiers)}</small>`:''}</span><span aria-hidden="true">${reserved?'Ya agregado':status?'':'→'}</span></button>`;
      }).join('')||'<p class="customer-catalog-empty">No se encontraron coincidencias. Prueba con otra parte del nombre, código o serial.</p>';
      results.querySelectorAll('[data-result]').forEach(button=>button.onclick=()=>{
        const chosen=found.items[Number(button.dataset.result)];
        if(articleMode){
          const line=lines[index],article=chosen.article;
          if(!line)return;
          line.articuloId=article.id;line.bodegaId=article.bodegaId;line.precioBaseConIva=Number(article.precioListaConIva||0);line.descuentoPorcentaje=0;
          if(chosen.exactSerialId&&article.serial){line.cantidad=1;line.unidadesSerializadas=[chosen.exactSerialId];}
          else line.unidadesSerializadas=[];
          if(remote){
            const keys=new Set(selectedInvoiceArticlePairs().map(pair=>articlePairKey(pair.articuloId,pair.bodegaId)));
            const selected=articlePairKey(article.id,article.bodegaId);
            options.articulos=options.articulos.filter(item=>keys.has(articlePairKey(item.id,item.bodegaId))&&articlePairKey(item.id,item.bodegaId)!==selected);
            options.articulos.push(article);
            options.seriales=options.seriales.filter(serial=>keys.has(articlePairKey(serial.articuloId,serial.bodegaId)));
          }
          updateLinePrice(line);renderLines();
        }else{
          const line=conceptLines[index];if(!line)return;
          line.conceptoVentaId=chosen.id;renderConcepts();
        }
        dirty=true;catalogDialog.close();
      });
    }
    catalogDialog.querySelector('[data-close-catalog]').onclick=()=>catalogDialog.close();
    input.oninput=remote?searchRemote:renderResults;
    input.onkeydown=event=>{if(event.key==='Enter'&&!event.isComposing){event.preventDefault();results.querySelector('[data-result]:not(:disabled)')?.click();}};
    function searchRemote(){
      clearTimeout(lookupTimer);lookupController?.abort();
      const query=input.value.trim();
      refreshing=Boolean(query);catalogError='';remoteResults=null;renderResults();
      if(!refreshing)return;
      const controller=new AbortController();lookupController=controller;
      const params=new URLSearchParams({sucursalId:branch,q:query});
      lookupTimer=setTimeout(async()=>{
        if(!pickerIsOpen()||controller.signal.aborted)return;
        try{
          const result=await apiRequest(endpoint()+`/article-search?${params}`,{cache:'no-store',signal:controller.signal});
          if(pickerIsOpen()&&!controller.signal.aborted){remoteResults=result;refreshing=false;renderResults();}
        }catch(error){
          if(pickerIsOpen()&&!controller.signal.aborted){catalogError=error.message;refreshing=false;renderResults();}
        }
      },200);
    }
    const loadArticles=async()=>{
      refreshing=true;catalogError='';renderResults();
      try{await refreshInvoiceCatalog();}
      catch(error){if(pickerIsOpen()){refreshing=false;catalogError=error.message;renderResults();}}
    };
    refreshArticlePicker=articleMode?()=>{
      if(!pickerIsOpen())return;
      if(remote)searchRemote();
      else{refreshing=false;catalogError='';renderResults();}
    }:null;
    renderResults();catalogDialog.showModal();input.focus();
    if(remote)catalogDialog.addEventListener('close',()=>{clearTimeout(lookupTimer);lookupController?.abort();},{once:true});
    else if(articleMode)void loadArticles();
  }
  function availableArticleSerials(line){
    const units=new Map();
    for(const serial of options.seriales||[]){
      if(serial.articuloId!==line.articuloId||serial.bodegaId!==line.bodegaId)continue;
      if(!units.has(serial.id))units.set(serial.id,{id:serial.id,identifiers:[]});
      if(serial.tipo&&serial.valor)units.get(serial.id).identifiers.push(`${serial.tipo}: ${serial.valor}`);
    }
    return units;
  }
  async function openSerialPicker(index){
    const t=token,selectedLine=lines[index];
    try{if(!await refreshInvoiceCatalog())return;}
    catch(error){if(current(t))notice(`No se pudieron consultar los seriales disponibles. ${error.message}`,true);return;}
    if(lines[index]!==selectedLine||serialDialog.open||catalogDialog.open)return;
    const line=lines[index],article=articleChoices().find(x=>x.id===line.articuloId&&x.bodegaId===line.bodegaId);
    if(!article){notice('Selecciona primero el artículo y la bodega.',true);return;}
    let available=[...availableArticleSerials(line).values()];
    const chosen=new Set(line.unidadesSerializadas.filter(id=>available.some(unit=>unit.id===id)));
    const reserved=new Set(lines.flatMap((other,i)=>i===index?[]:other.unidadesSerializadas));
    const required=Number(line.cantidad);
    if(!Number.isInteger(required)||required<1){notice('Para artículos serializados, escribe primero una cantidad entera mayor que cero.',true);return;}
    serialDialog.innerHTML=`<div class="customer-serial-heading"><div><span class="dialog-kicker">UNIDADES DISPONIBLES</span><h2>${esc(article.descripcion)}</h2><small>${esc(article.bodegaCodigo)} · ${esc(article.codigo)}</small></div><button type="button" class="dialog-close" data-close-serial aria-label="Cerrar">×</button></div>
      <label class="customer-serial-search">Buscar por chasis, motor, VIN o código<input data-serial-search type="search" autocomplete="off" placeholder="Escribe parte del serial…"></label>
      <div class="customer-serial-status" data-serial-status role="status"></div><div class="customer-serial-options" data-serial-options></div>
      <div class="customer-serial-actions"><button type="button" class="button secondary" data-cancel-serial>Cancelar</button><button type="button" class="button primary" data-save-serial>Usar unidades seleccionadas</button></div>`;
    const status=serialDialog.querySelector('[data-serial-status]'),list=serialDialog.querySelector('[data-serial-options]');
    function renderOptions(){
      const term=serialDialog.querySelector('[data-serial-search]').value.trim().toLocaleLowerCase('es-CO');
      const shown=available.filter(unit=>!term||unit.identifiers.some(value=>value.toLocaleLowerCase('es-CO').includes(term))||String(unit.id).includes(term));
      status.textContent=`${chosen.size} de ${required} unidad(es) seleccionada(s) · ${shown.length} resultado(s)`;
      list.innerHTML=shown.map(unit=>`<label class="customer-serial-option"><input type="checkbox" data-unit-id="${unit.id}" ${chosen.has(unit.id)?'checked':''} ${reserved.has(unit.id)?'disabled':''}><span><strong>Unidad ${unit.id}</strong><small>${esc(unit.identifiers.join(' · '))}</small>${reserved.has(unit.id)?'<small>Ya asignada en otra línea</small>':''}</span></label>`).join('')||'<p class="egreso-help">No se encontraron unidades con ese dato.</p>';
      list.querySelectorAll('[data-unit-id]').forEach(box=>box.onchange=()=>{
        const id=Number(box.dataset.unitId);
        if(box.checked&&chosen.size>=required){box.checked=false;status.textContent=`Solo puedes elegir ${required} unidad(es).`;return;}
        if(box.checked)chosen.add(id);else chosen.delete(id);
        status.textContent=`${chosen.size} de ${required} unidad(es) seleccionada(s) · ${shown.length} resultado(s)`;
      });
    }
    serialDialog.querySelector('[data-serial-search]').oninput=renderOptions;
    serialDialog.querySelector('[data-close-serial]').onclick=()=>serialDialog.close();
    serialDialog.querySelector('[data-cancel-serial]').onclick=()=>serialDialog.close();
    serialDialog.querySelector('[data-save-serial]').onclick=()=>{
      if(chosen.size!==required){status.textContent=`Selecciona exactamente ${required} unidad(es) para continuar.`;return;}
      line.unidadesSerializadas=[...chosen];serialDialog.close();renderLines();dirty=true;
    };
    refreshSerialPicker=()=>{
      const fresh=[...availableArticleSerials(line).values()];
      if(JSON.stringify(fresh)===JSON.stringify(available))return;
      available=fresh;
      for(const id of chosen)if(!available.some(unit=>unit.id===id))chosen.delete(id);
      renderOptions();
    };
    renderOptions();serialDialog.showModal();serialDialog.querySelector('[data-serial-search]').focus();
  }
  function updateGeneralCenterHint(){
    const hint=$('[data-general-center-hint]');if(!hint)return;
    const selected=lines.length?lines.map(x=>(options.bodegas||[]).find(b=>b.id===x.bodegaId)).filter(Boolean):[(options.bodegas||[]).find(b=>b.id===Number($('[name="bodegaCarteraId"]')?.value))].filter(Boolean);
    const centers=[...new Set(selected.map(x=>x.centroCosto||''))];
    hint.textContent=centers.length>1?'Las bodegas elegidas tienen centros de costo distintos. Usa bodegas del mismo centro para esta factura.':centers.length?`Centro de costo automático de la bodega: ${centers[0]||'sin configurar'}.`:'El centro de costo se toma de la bodega de la venta.';
  }
  function addConcept(){conceptLines.push({conceptoVentaId:0,valor:0,centroCosto:''});renderConcepts();dirty=true;}
  function renderConcepts(){
    const area=$('[data-concept-lines]');if(!area)return;
    area.innerHTML=conceptLines.map((line,index)=>{const selected=(options.conceptos||[]).find(x=>x.id===line.conceptoVentaId);
      return `<tr data-concept-line="${index}"><td><div class="customer-article-choice"><span><strong>${selected?esc(selected.codigo+' · '+selected.nombre):'Sin concepto seleccionado'}</strong></span><button type="button" class="button secondary" data-find-concept>${selected?'Cambiar':'Buscar'}</button></div></td><td>${esc(selected?.cuentaIngresoZeus||'—')}</td><td><input data-concept-value data-money type="text" inputmode="decimal" value="${line.valor?amount(line.valor):''}" required></td><td><button type="button" class="button secondary" data-remove-concept>Quitar</button></td></tr>`;
    }).join('');
    area.querySelectorAll('[data-concept-line]').forEach(row=>{const line=conceptLines[Number(row.dataset.conceptLine)];
      row.querySelector('[data-find-concept]').onclick=()=>openCatalogPicker('concept',Number(row.dataset.conceptLine));
      row.querySelector('[data-concept-value]').oninput=event=>{line.valor=parseAmount(event.target.value);summary();dirty=true;};
      row.querySelector('[data-remove-concept]').onclick=()=>{conceptLines.splice(Number(row.dataset.conceptLine),1);renderConcepts();dirty=true;};
    });summary();
  }
  function wireAdvanceSource(){
    const input=$('[data-advance-owner-query]'),results=$('[data-advance-owner-results]'),status=$('[data-advance-owner-status]');
    let sequence=0,timer;
    const hide=()=>{results.hidden=true;results.replaceChildren();};
    input.oninput=()=>{
      clearTimeout(timer);const request=++sequence,t=token,term=input.value.trim();hide();
      if(term.length<2){status.textContent='Escribe al menos dos letras, números o el número del recibo (por ejemplo, RC-14).';return;}
      status.textContent='Buscando titulares con anticipos disponibles…';
      timer=setTimeout(async()=>{
        try{
          const found=await apiRequest(endpoint()+`/advance-owners?q=${encodeURIComponent(term)}`,{cache:'no-store'});
          if(!current(t)||view!=='create'||request!==sequence||input.value.trim()!==term)return;
          const owners=found.items.filter(x=>x.id!==client?.id);
          status.textContent=owners.length?`${owners.length} titular(es) encontrado(s). Elige uno para ver sus recibos y su estado.`:'No se encontraron anticipos de esa persona en Nexo. Aquí aparecen los anticipos registrados en Nexo.';
          results.hidden=!owners.length;
          results.innerHTML=owners.map(x=>`<button type="button" data-owner="${x.id}"><strong>${esc(x.nombre)}</strong><small>${esc(x.identificacion)} · ${x.recibos} recibo(s) · saldo ${money(x.saldo)} · ${x.recibosDisponibles} aplicable(s)</small><span>Ver recibos</span></button>`).join('');
          results.querySelectorAll('[data-owner]').forEach(button=>button.onclick=()=>void chooseOwner(owners.find(x=>x.id===Number(button.dataset.owner))));
        }catch(error){if(current(t)&&request===sequence)status.textContent=`No se pudo buscar anticipos: ${error.message}`;}
      },250);
    };
    async function chooseOwner(owner){
      if(!owner)return;
      if(!client){status.textContent='Selecciona primero el cliente de la factura.';return;}
      clearTimeout(timer);const request=++sequence,t=token,target=client.id;hide();input.value='';status.textContent=`Consultando anticipos de ${owner.nombre}…`;
      try{
        const result=await apiRequest(endpoint()+`/advances?clienteId=${owner.id}`,{cache:'no-store'});
        if(!current(t)||view!=='create'||client?.id!==target||request!==sequence)return;
        const available=new Set(result.items.filter(x=>x.disponible).map(x=>x.id));
        advances=advances.filter(x=>!options.anticipos.some(a=>a.id===x.reciboCajaId&&a.titularId===owner.id)||available.has(x.reciboCajaId));
        foreignAdvances=foreignAdvances.filter(x=>x.titularId!==owner.id).concat(result.items.map(x=>({...x,titularId:owner.id})));
        options.anticipos=options.anticipos.filter(x=>x.titularId!==owner.id).concat(foreignAdvances.filter(x=>x.titularId===owner.id));
        const usable=result.items.filter(x=>x.disponible).length;
        status.textContent=result.items.length?`${result.items.length} recibo(s) de ${owner.nombre}; ${usable} aplicable(s). Revisa el estado en la tabla inferior.`:`${owner.nombre} no tiene anticipos registrados en Nexo.`;
        renderAdvances();
      }catch(error){if(current(t)&&request===sequence)status.textContent=`No se pudieron consultar los anticipos de ${owner.nombre}: ${error.message}`;}
    }
    input.onkeydown=event=>{if(event.key==='Escape'&&!results.hidden){event.preventDefault();event.stopPropagation();hide();}else if(event.key==='Enter'&&!results.hidden){event.preventDefault();results.querySelector('[data-owner]')?.click();}};
  }
  function renderAdvances(){
    const area=$('[data-allocations]');if(!area)return;
    area.classList.add('customer-advance-list');
    const advancesWithoutDetails=(options.anticipos||[]).some(x=>!x.concepto||!x.fecha||!x.zeusEstado);
    area.innerHTML=`<h3>Cuota inicial / anticipos disponibles</h3><p class="egreso-help">Aplica en bloque hasta cubrir la factura o elige recibos individuales. Puedes ajustar cada importe.</p>${advancesWithoutDetails?'<p class="egreso-help">El servidor aún no entrega fecha, concepto o estado de algunos anticipos. Actualiza el backend para verlos.</p>':''}<div class="egreso-toolbar"><button type="button" class="button secondary" data-apply-advances>Aplicar anticipos disponibles</button><button type="button" class="button secondary" data-clear-advances ${advances.length?'':'disabled'}>Quitar selección</button></div><div class="table-wrap"><table><thead><tr><th>Aplicar</th><th>Recibo / fecha</th><th>Titular / concepto</th><th>Saldo / estado</th><th>Valor a descontar</th></tr></thead><tbody>${(options.anticipos||[]).map(x=>`<tr><td><input type="checkbox" data-pick-advance="${x.id}" ${advances.some(a=>a.reciboCajaId===x.id)?'checked':''} ${x.disponible===false||x.saldo<=0||x.zeusEstado&&x.zeusEstado!=='CONTABILIZADO'?'disabled':''}></td><td>RC-${x.id}<br><small>${esc(x.fecha||'—')}</small></td><td>${esc(x.titular||client?.nombre||'—')}<br><small>${esc(x.concepto||'—')} · ${esc(x.destinos||'Anticipo para compra')}</small></td><td>${money(x.saldo)}<br><small>${x.disponible===false?(x.saldo<=0?(x.destinos&&!x.destinos.includes('ANTICIPO')?'Sin anticipo para compra':'Agotado'):esc(x.zeusEstado==='CONTABILIZADO'?'Revertido':x.zeusEstado)):'Disponible'}</small></td><td><input data-advance-value="${x.id}" data-money type="text" inputmode="decimal" value="${amount(advances.find(a=>a.reciboCajaId===x.id)?.valor||x.saldo)}" ${advances.some(a=>a.reciboCajaId===x.id)?'':'disabled'}></td></tr>`).join('')||'<tr><td colspan="5">No hay anticipos disponibles. Busca otro titular o registra un recibo de caja.</td></tr>'}</tbody></table></div><strong data-advance-summary></strong>`;
    area.querySelector('[data-apply-advances]').onclick=()=>{
      let remaining=lines.reduce((sum,x)=>sum+Math.round(x.cantidad*x.precioUnitarioConIva*100),0)
        +conceptLines.reduce((sum,x)=>sum+Math.round(x.valor*100),0);
      if(remaining<=0){notice('Agrega primero los artículos o conceptos y sus valores para calcular cuánto anticipo aplicar.',true);return;}
      advances=[];
      for(const x of [...(options.anticipos||[])].sort((a,b)=>String(a.fecha||'').localeCompare(String(b.fecha||''))||a.id-b.id)){
        if(remaining<=0)break;
        if(x.disponible===false||x.saldo<=0||x.zeusEstado&&x.zeusEstado!=='CONTABILIZADO')continue;
        const cents=Math.min(Math.round(x.saldo*100),remaining);
        if(cents>0){advances.push({reciboCajaId:x.id,valor:cents/100});remaining-=cents;}
      }
      renderAdvances();dirty=true;notice(advances.length?'Anticipos aplicados hasta el valor de la factura. Puedes ajustar cada importe antes de guardar.':'No hay anticipos disponibles para aplicar.');
    };
    area.querySelector('[data-clear-advances]').onclick=()=>{advances=[];renderAdvances();dirty=true;notice('Selección de anticipos retirada.');};
    area.querySelectorAll('[data-pick-advance]').forEach(box=>box.onchange=()=>{const id=Number(box.dataset.pickAdvance),advance=options.anticipos.find(x=>x.id===id);advances=advances.filter(x=>x.reciboCajaId!==id);if(box.checked)advances.push({reciboCajaId:id,valor:advance.saldo});renderAdvances();dirty=true;});
    area.querySelectorAll('[data-advance-value]').forEach(input=>input.oninput=()=>{const x=advances.find(a=>a.reciboCajaId===Number(input.dataset.advanceValue));if(x)x.valor=parseAmount(input.value);summary();dirty=true;});summary();
  }
  function renderInvoiceProfitPreview(){
    const preview=$('[data-profit-preview]');if(!preview)return;
    const priced=lines.filter(x=>x.articuloId&&x.bodegaId&&x.cantidad>0&&x.precioUnitarioConIva>0);
    const inventoryLines=priced.map(x=>({line:x,item:(options.articulos||[]).find(a=>a.id===x.articuloId&&a.bodegaId===x.bodegaId)})).filter(x=>x.item?.inventario);
    const unknownCost=inventoryLines.some(x=>x.item.costoPromedio==null||x.item.iva==null);
    const netRevenue=inventoryLines.reduce((sum,x)=>sum+(x.item.iva==null?0:Math.round(x.line.cantidad*x.line.precioUnitarioConIva/(1+x.item.iva/100)*100)/100),0);
    const estimatedCost=inventoryLines.reduce((sum,x)=>sum+x.line.cantidad*(x.item.costoPromedio||0),0);
    const margin=netRevenue-estimatedCost;
    const content=inventoryLines.length?`<strong>Rentabilidad estimada de artículos inventariables</strong><span>Venta sin IVA: ${unknownCost?'pendiente':money(netRevenue)} · Margen: ${unknownCost?'no calculable':money(margin)}</span><small>Es una estimación: el costo definitivo se registra al emitir la factura y puede diferir para unidades serializadas.</small>`:'';
    if(preview.innerHTML!==content)preview.innerHTML=content;
  }
  function invoiceSummary(){
    const f=$('[data-document]');if(!f)return;
    const goods=Math.round(lines.reduce((s,x)=>s+Math.round(x.cantidad*x.precioUnitarioConIva*100),0))/100;
    renderInvoiceProfitPreview();
    const concepts=Math.round(conceptLines.reduce((s,x)=>s+Math.round(x.valor*100),0))/100;
    const advance=Math.round(advances.reduce((s,x)=>s+Math.round(x.valor*100),0))/100;
    const total=goods+concepts,balance=Math.round((total-advance)*100)/100,terms=Number(f.elements.cuotas.value);
    const cents=Math.round(balance*100),extraCents=extraInstallments.reduce((sum,x)=>sum+Math.round(x.valor*100),0),regularCents=cents-extraCents,calendar=$('[data-installments]');
    $('[data-summary]').textContent=`Artículos ${money(goods)} + conceptos ${money(concepts)} = total ${money(total)} · Cuota inicial ${money(advance)} · Saldo a financiar ${money(balance)}`;
    const advanceSummary=$('[data-advance-summary]');if(advanceSummary)advanceSummary.textContent=`${advances.length} anticipo(s) seleccionado(s) · Total a aplicar: ${money(advance)}`;
    if(!Number.isInteger(terms)||terms<1||terms>120||terms+extraInstallments.length>120||!f.elements.vencimiento.value||cents<0){calendar.innerHTML='<p class="egreso-help">Completa el primer vencimiento y el número de cuotas para ver el calendario.</p>';return;}
    if(cents===0){calendar.innerHTML='<p class="egreso-help">No queda saldo de cartera: la cuota inicial cubre toda la factura.</p>';return;}
    if(regularCents<terms||extraInstallments.some(x=>!x.vencimiento||x.valor<=0||x.vencimiento<f.elements.fechaContable.value)||new Set(extraInstallments.map(x=>x.vencimiento)).size!==extraInstallments.length){calendar.innerHTML='<p class="egreso-help">Revisa las cuotas extras: fecha válida y distinta, valor positivo y saldo suficiente para las cuotas ordinarias.</p>';return;}
    const regular=Math.floor(regularCents/terms),frequency=f.elements.frecuenciaCuotas.value;
    const dateAt=index=>{
      const [year,month,day]=f.elements.vencimiento.value.split('-').map(Number);
      let date;
      if(frequency==='CADA_30_DIAS')date=new Date(Date.UTC(year,month-1,day+30*index));
      else{const targetMonth=month-1+index,lastDay=new Date(Date.UTC(year,targetMonth+1,0)).getUTCDate();date=new Date(Date.UTC(year,targetMonth,Math.min(day,lastDay)));}
      return date.toISOString().slice(0,10);
    };
    const schedule=Array.from({length:terms},(_,i)=>({tipo:'Ordinaria',vence:dateAt(i),valor:(i===terms-1?regularCents-regular*(terms-1):regular)/100}))
      .concat(extraInstallments.map(x=>({tipo:'Extra',vence:x.vencimiento,valor:x.valor})))
      .sort((a,b)=>a.vence.localeCompare(b.vence)||(a.tipo==='Ordinaria'?-1:1));
    calendar.innerHTML=`<h3>Calendario de cartera · ${schedule.length} cuota(s)</h3><div class="table-wrap"><table><thead><tr><th>Cuota</th><th>Tipo</th><th>Vencimiento</th><th>Valor en cuenta 13</th></tr></thead><tbody>${schedule.map((x,i)=>`<tr><td>${i+1}</td><td>${x.tipo}</td><td>${x.vence}</td><td>${money(x.valor)}</td></tr>`).join('')}</tbody></table></div>`;
  }
  async function submitInvoice(event){
    event.preventDefault();if(busy)return;const f=event.target;
    if(dimensionsError||!dimensions){notice('Consulta los centros de costo antes de emitir la factura o solicitar autorización.',true);return;}
    if(invoiceSetup.options.state!=='ready'||invoiceSetup.portfolio.state!=='ready'){notice('Carga los datos de facturación y los tipos de cartera antes de emitir.',true);return;}
    if(!client){notice('Selecciona un cliente de los resultados.',true);return;}
    const t=token,submit=f.querySelector('[type="submit"]');
    busy=true;submit.disabled=true;
    try{if(!await refreshInvoiceCatalog(options.busquedaArticulos===true))return;}
    catch(error){if(current(t))notice(`No se pudieron verificar las existencias y el IVA. ${error.message}`,true);return;}
    finally{busy=false;if(submit.isConnected)submit.disabled=false;}
    if(!client){notice('Selecciona un cliente de los resultados.',true);return;}
    if(lines.some(x=>!x.articuloId||!x.bodegaId||x.cantidad<=0||x.precioBaseConIva<=0||x.descuentoPorcentaje<0||x.descuentoPorcentaje>=100||x.precioUnitarioConIva<=0)){notice('Completa artículos, cantidades, precio con IVA y descuento válido.',true);return;}
    if(!lines.length&&!conceptLines.length){notice('Agrega al menos un artículo o un concepto.',true);return;}
    const priceIssues=[];
    for(const line of lines){const a=options.articulos.find(x=>x.id===line.articuloId&&x.bodegaId===line.bodegaId);
      if(a?.iva==null||a.inventario&&line.cantidad>a.existencia){notice('Revisa el IVA y las existencias del artículo antes de emitir.',true);return;}
      if(a.serial){
        const serials=availableArticleSerials(line);
        if(line.unidadesSerializadas.length!==line.cantidad||line.unidadesSerializadas.some(id=>!serials.has(id))){notice('Revisa los seriales seleccionados. Consulta las unidades disponibles.',true);return;}
      }
      if(a.precioListaConIva&&line.precioUnitarioConIva<Math.round(a.precioListaConIva*(1-options.maxDescuentoVentaPct/100)*100)/100)priceIssues.push(`${a.codigo}: descuento superior a ${options.maxDescuentoVentaPct} %`);
      if(line.descuentoPorcentaje>options.maxDescuentoVentaPct&&!priceIssues.some(issue=>issue.startsWith(`${a.codigo}: descuento`)))priceIssues.push(`${a.codigo}: descuento ${line.descuentoPorcentaje} % superior al permitido`);
      if(a.inventario&&a.costoPromedio>0&&line.precioUnitarioConIva<Math.round(a.costoPromedio*(1+a.iva/100)*100)/100)priceIssues.push(`${a.codigo}: precio bajo costo`);}
    if(conceptLines.some(x=>!x.conceptoVentaId||!Number.isFinite(x.valor)||x.valor<=0)){notice('Completa los conceptos y sus valores.',true);return;}
    const selectedWarehouses=lines.length?lines.map(x=>options.bodegas.find(b=>b.id===x.bodegaId)).filter(Boolean):[options.bodegas.find(b=>b.id===Number(f.elements.bodegaCarteraId.value))].filter(Boolean);
    const centers=[...new Set(selectedWarehouses.map(x=>x.centroCosto||''))];
    if(centers.length>1){notice('Las bodegas de esta factura deben compartir centro de costo.',true);return;}
    const required=dimensions?.cuentasRequierenCentroCosto||[];
    if(!centers[0]&&(selectedWarehouses.some(x=>required.includes(x.cuentaIngreso))||conceptLines.some(x=>required.includes(options.conceptos.find(c=>c.id===x.conceptoVentaId)?.cuentaIngresoZeus)))){notice('Configura el centro de costo de la bodega antes de facturar.',true);return;}
    const totalCents=lines.reduce((s,x)=>s+Math.round(x.cantidad*x.precioUnitarioConIva*100),0)+conceptLines.reduce((s,x)=>s+Math.round(x.valor*100),0);
    if(advances.some(x=>!Number.isFinite(x.valor)||x.valor<=0||Math.abs(x.valor*100-Math.round(x.valor*100))>1e-6||x.valor>(options.anticipos.find(a=>a.id===x.reciboCajaId)?.saldo||0))){notice('Revisa los valores de los anticipos seleccionados.',true);return;}
    const financedCents=totalCents-advances.reduce((s,x)=>s+Math.round(x.valor*100),0);
    if(financedCents<0){notice('La cuota inicial no puede superar el total de la factura.',true);return;}
    const extraCents=extraInstallments.reduce((s,x)=>s+Math.round(x.valor*100),0);
    if(financedCents>0&&financedCents-extraCents<Number(f.elements.cuotas.value)){notice('Las cuotas extras deben dejar al menos $0,01 para cada cuota ordinaria.',true);return;}
    const body={operacionGuid:operation,numero:f.elements.numero.value,clienteId:client.id,sucursalId:Number(f.elements.sucursalId.value),fechaContable:f.elements.fechaContable.value,vencimiento:f.elements.vencimiento.value,lineas:lines,conceptos:conceptLines,cuotas:Number(f.elements.cuotas.value),frecuenciaCuotas:f.elements.frecuenciaCuotas.value,anticipos:advances,bodegaCarteraId:lines.length?null:Number(f.elements.bodegaCarteraId.value),centroCostoIngreso:null,claseCartera:f.elements.claseCartera.value,observacion:f.elements.observacion.value.trim()||null,cuotasExtras:extraInstallments};
    if(priceIssues.length){
      const reason=`Autorización de venta: ${priceIssues.join('; ')}`.slice(0,500);
      busy=true;const submit=f.querySelector('[type="submit"]');submit.disabled=true;notice('Guardando solicitud de autorización…');
      try{const result=await apiRequest(`/api/v1/companies/${company}/sales-price-approvals`,{method:'POST',body:JSON.stringify({factura:body,motivo:reason})});dirty=false;await approvalListing();notice(`Solicitud #${result.id} pendiente. Otro usuario autorizado debe aprobarla; aún no se emitió ni contabilizó la factura.`);}
      catch(error){notice(error.message,true);}finally{busy=false;if(submit.isConnected)submit.disabled=false;}
      return;
    }
    await send(body,'Factura');
  }
  async function printSavedInvoice(id){
    if(!id)return;
    try{
      const data=await apiRequest(`/api/v1/companies/${company}/sales-invoices/${id}`);
      window.salesInvoicePrint.print(data,state.erpSession.company);
    }catch(error){notice(`No se pudo abrir la impresión: ${error.message}. La factura permanece guardada; puedes intentar de nuevo desde documentos guardados.`,true);}
  }
  async function send(body,title){
    busy=true;const submit=$('[data-document] button[type="submit"]');submit.disabled=true;notice('Contabilizando en ERP…');
    try{const result=await apiRequest(endpoint(),{method:'POST',body:JSON.stringify(body)});dirty=false;await listing();notice(`${title} ${result.numero||result.id} registrado en Nexo. Estado contable: ${result.zeusEstado||'PENDIENTE'}. Consulta el seguimiento para confirmar el comprobante.`);if(mode==='invoice')await printSavedInvoice(result.id);}
    catch(error){notice(error.message,true);}
    finally{busy=false;if(submit.isConnected)submit.disabled=false;}
  }
})();
