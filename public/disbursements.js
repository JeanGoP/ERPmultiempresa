/* Egresos definitivos con seguimiento contable. */
(() => {
  const esc=value=>String(value??'').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
  const dialog=document.createElement('dialog');dialog.id='disbursementDialog';dialog.className='erp-dialog egreso-dialog';
  dialog.setAttribute('aria-label','Comprobantes de egreso');document.body.append(dialog);
  const expensePicker=document.createElement('dialog');expensePicker.className='erp-dialog customer-catalog-dialog';
  expensePicker.setAttribute('aria-labelledby','egresoExpensePickerTitle');document.body.append(expensePicker);
  let generation=0,company=null,shellCompany=null,current=null,options=null,dirty=false,busy=false,next=null,accounts=[];
  let expenseCatalog=null;
  let beneficiaryTimer=null,beneficiaryRequest=0;
  let searchTerm='',historicTerm='';
  const beneficiaryLabel=x=>x?`${x.identificacion} · ${x.nombre}`:'';
  const $e=s=>dialog.querySelector(s);
  const url=()=>`/api/v1/companies/${company}/disbursements`;
  const valid=token=>token===generation&&dialog.open&&String(company)===String(state.erpSession?.company?.id);
  const money=(n,c)=>new Intl.NumberFormat('es-CO',{style:'currency',currency:c||'COP',minimumFractionDigits:2,maximumFractionDigits:2}).format(n||0);
  const notice=(text,error=false)=>{const e=$e('[data-notice]');if(e){e.textContent=text;e.classList.toggle('error',error);}};
  function close(force=false){if(!force&&(busy||dirty&&!confirm('¿Descartar los datos sin contabilizar?')))return;generation++;dirty=false;if(expensePicker.open)expensePicker.close();dialog.close();current=null;company=null;shellCompany=null;expenseCatalog=null;}
  window.resetEgresos=()=>close(true);
  dialog.addEventListener('cancel',e=>{e.preventDefault();close();});
  function shell(){
    if($e('[data-content]')&&shellCompany===company)return;
    dialog.innerHTML=`<div class="dialog-heading"><div><span class="dialog-kicker">TESORERÍA · ${esc(state.erpSession?.company?.name||'Empresa activa')}</span><h2>Comprobantes de egreso</h2></div><button type="button" class="dialog-close" data-close aria-label="Cerrar">×</button></div>
      <form data-find-form class="egreso-toolbar"><label>Buscar egresos guardados<input data-find maxlength="120" placeholder="CE, proveedor, identificación o comprobante contable" value="${esc(searchTerm)}" required></label><button class="button secondary">Buscar</button><button type="button" class="button secondary" data-create>Nuevo egreso</button></form><p data-notice role="status" aria-live="polite"></p><div data-content></div>`;
    shellCompany=company;
    $e('[data-close]').onclick=()=>close();
    $e('[data-find-form]').onsubmit=e=>{e.preventDefault();if(busy||dirty&&!confirm('¿Descartar los datos sin contabilizar para buscar?'))return;searchTerm=$e('[data-find]').value.trim();void listing();};
    $e('[data-create]').onclick=()=>{if(!busy&&(!dirty||confirm('¿Descartar los datos sin contabilizar?')))void edit();};
  }
  async function listing(before=null){
    const sameList=Boolean($e('[data-results-list]'));
    const token=++generation;current=null;dirty=false;if(!sameList)shell();notice('Consultando egresos…');
    if(!searchTerm){$e('[data-content]').innerHTML='<div data-results-list></div>';notice('Busca por comprobante, proveedor o identificación.');return;}
    try{
      const data=await apiRequest(url()+'?q='+encodeURIComponent(searchTerm)+(before?'&antes='+before:''));if(!valid(token))return;
      next=data.siguiente;
      $e('[data-content]').innerHTML=`<div data-results-list><div class="egreso-toolbar"><button type="button" class="button primary" data-new>Nuevo egreso</button><button type="button" class="button secondary" data-refresh>Actualizar</button></div>
        <div class="table-wrap"><table><thead><tr><th>Comprobante</th><th>Fecha contable</th><th>Beneficiario</th><th>Total</th><th>Estado contable</th><th>Detalle / acción</th></tr></thead><tbody>${data.items.map(x=>`<tr><td>CE-${x.id}</td><td>${esc(x.fecha)}</td><td>${esc(x.beneficiario)}</td><td>${esc(money(x.total,x.moneda))}</td><td>Registrado en Nexo<br>Contabilidad: ${esc(x.zeusEstado)} ${esc(x.fuente||'')} ${esc(x.documento||'')}</td><td>${esc(accountingDisplayText(x.error||''))}<button type="button" class="button secondary" data-open="${x.id}">Ver</button>${x.zeusEstado==='RECHAZADO'?`<button class="button secondary" data-retry="${x.id}">Reintentar contabilización</button>`:''}${x.zeusEstado==='INCIERTO'&&hasPermission('SEGURIDAD.PERMISOS.ADMINISTRAR')?`<button class="button secondary" data-reconcile="${x.id}">Conciliar comprobante</button>`:''}</td></tr>`).join('')||'<tr><td colspan="6">No hay egresos contabilizados.</td></tr>'}</tbody></table></div>
        <div class="egreso-toolbar"><button type="button" class="button secondary" data-first>Primera página</button><button type="button" class="button secondary" data-next ${next?'':'disabled'}>Siguientes</button></div></div>`;
      notice('');$e('[data-new]').onclick=()=>edit();$e('[data-refresh]').onclick=()=>listing(before);$e('[data-first]').onclick=()=>listing();$e('[data-next]').onclick=()=>listing(next);
      dialog.querySelectorAll('[data-open]').forEach(b=>b.onclick=()=>view(Number(b.dataset.open)));
      for(const action of ['retry','reconcile'])dialog.querySelectorAll(`[data-${action}]`).forEach(b=>b.onclick=async()=>{if(busy)return;busy=true;b.disabled=true;try{const result=await apiRequest(url()+`/${b.dataset[action]}/${action}`,{method:'POST'});if(valid(token)){await listing(before);if(result?.error)notice(accountingDisplayText(result.error),true);}}catch(e){if(valid(token))notice(e.message,true);}finally{busy=false;if(valid(token))b.disabled=false;}});
    }catch(e){if(valid(token))notice(e.message,true);}
  }
  window.openEgresos=async()=>{
    if(!state.erpSession?.api||!hasPermission('TESORERIA.EGRESO.CONTABILIZAR')){showError('Requiere conexión al ERP y permiso para contabilizar egresos.');return;}
    if(dialog.open)return;
    company=state.erpSession.company.id;searchTerm='';const opening=edit();dialog.showModal();await opening;
  };
  document.querySelector('#disbursementsNav').addEventListener('click',window.openEgresos);
  function blank(){return {operacionGuid:crypto.randomUUID(),version:0,sucursalId:'',terceroId:'',fechaContable:new Date().toLocaleDateString('sv-SE',{timeZone:'America/Bogota'}),moneda:'COP',medioPago:'TRANSFERENCIA',bancoCaja:'',cuentaSalida:'',referencia:'',concepto:'',lineas:[]};}
  async function edit(id=null){
    const token=++generation;shell();notice('Cargando…');
    try{
      const data=await (id?apiRequest(url()+'/'+id):{datos:blank()});if(!valid(token))return;
      current={id,datos:data.datos};historicTerm='';expenseCatalog=null;
      const result=await apiRequest(url()+'/options'+(current.datos.terceroId?'?terceroId='+current.datos.terceroId:''));if(!valid(token))return;
      options=result;accounts=[];dirty=false;form();
      notice(options.sucursales.length?'':'No hay bodegas disponibles. Revisa las bodegas de Zeus en Inventario → Bodegas.',!options.sucursales.length);
      const configured=await apiRequest(url()+'/accounts');if(!valid(token))return;accounts=configured;accountHint();
      if(current.datos.terceroId){
        const historic=await apiRequest(url()+'/zeus-obligations?terceroId='+encodeURIComponent(current.datos.terceroId));
        if(!valid(token))return;options.historicas=historic.items;renderLines();
      }
    }catch(e){if(valid(token))notice(e.message,true);}
  }
  function form(){
    const d=current.datos;
    const input=(name,label,max,required=false,type='text')=>`<label>${label}<input name="${name}" type="${type}" value="${esc(d[name])}" maxlength="${max}" ${required?'required':''}></label>`;
    $e('[data-content]').innerHTML=`<form data-form><fieldset><div class="egreso-toolbar"><h3>Nuevo egreso</h3></div>
      <div class="egreso-document-reader"><label>Leer soporte para preparar el egreso<input type="file" name="soporte" accept="application/pdf,image/png,image/jpeg"></label><button type="button" class="button secondary" data-read-document>Leer PDF o foto</button><p class="egreso-help">Solo propone datos; revisa proveedor, factura, cuenta y valor. El soporte no se almacena ni se contabiliza por sí solo.</p><div data-read-result role="status" aria-live="polite"></div></div>
      <div class="egreso-grid"><label>Bodega / punto de venta<select name="sucursalId" required><option value="">Selecciona…</option>${options.sucursales.map(x=>`<option value="${x.id}">${esc(x.codigo+' · '+x.nombre)}</option>`).join('')}</select></label>
      ${input('fechaContable','Fecha contable',10,true,'date')}${input('moneda','Moneda',3,true)}
      <label>Medio de pago<select name="medioPago"><option>TRANSFERENCIA</option><option>EFECTIVO</option><option>CHEQUE</option></select></label>
      <label class="egreso-wide">Beneficiario<input data-beneficiary list="egresoBeneficiarios" placeholder="Buscar por nombre o identificación…" autocomplete="off" required aria-describedby="egresoBeneficiaryStatus"><input type="hidden" name="terceroId"><datalist id="egresoBeneficiarios"></datalist></label>
      <span data-payment-reference>${input('referencia','Referencia del pago / cheque',20)}</span><p data-account class="egreso-help"></p>
      <label class="egreso-wide">Concepto<input name="concepto" value="${esc(d.concepto)}" maxlength="300" required></label></div>
      <p data-options-note id="egresoBeneficiaryStatus" class="egreso-help" role="status" aria-live="polite"></p>
      <button type="button" class="button secondary" data-find-zeus-suppliers>Buscar proveedor en el histórico contable</button><div data-zeus-supplier-results></div>
      <h3>Facturas pendientes del proveedor</h3><div class="table-wrap" data-pending></div>
      <h3>Obligaciones del histórico contable</h3><label>Buscar factura histórica<input data-zeus-filter placeholder="Número, tipo o vencimiento" value="${esc(historicTerm)}"></label><div class="table-wrap" data-zeus-pending></div>
      <div class="egreso-toolbar"><h3>Facturas y gastos</h3><button type="button" class="button secondary" data-invoice>Agregar factura</button><button type="button" class="button secondary" data-expense>Agregar gasto ocasional</button></div>
      <div data-expense-catalog-status role="status" aria-live="polite" hidden></div>
      <div class="table-wrap"><table><thead><tr><th>Tipo / factura</th><th>Concepto</th><th>Cuenta de gasto</th><th>Abono / valor</th><th></th></tr></thead><tbody data-lines></tbody></table></div>
      <p class="egreso-help">La cuenta de proveedor se toma de cada obligación. Los gastos directos no incluyen desglose de IVA ni retención: causa primero esas compras y selecciónalas como factura.</p>
      <div class="egreso-toolbar"><strong data-total></strong><button type="submit" class="button primary">Contabilizar egreso</button><button type="button" class="button secondary" data-back>Volver</button></div>
      </fieldset></form>`;
    for(const name of ['sucursalId','terceroId','medioPago'])$e(`[name="${name}"]`).value=d[name];
    current.beneficiario=options.beneficiarios.find(x=>String(x.id)===String(d.terceroId));
    $e('[data-beneficiary]').value=beneficiaryLabel(current.beneficiario);beneficiaryOptions();
    $e('[data-form]').addEventListener('input',()=>{dirty=true;});
    $e('[data-read-document]').onclick=()=>void readDocument();
    $e('[data-beneficiary]').oninput=beneficiaryInput;
    $e('[data-beneficiary]').onkeydown=e=>{if(e.key==='Enter'){e.preventDefault();beneficiaryInput();}};
    $e('[data-zeus-filter]').oninput=e=>{historicTerm=e.target.value.trim().toLowerCase();renderHistoricalPending();};
    $e('[data-find-zeus-suppliers]').onclick=async()=>{
      const term=$e('[data-beneficiary]').value.trim();if(term.length<3){notice('Escribe al menos tres letras o números para buscar en el histórico.',true);return;}
      const token=generation,button=$e('[data-find-zeus-suppliers]');button.disabled=true;notice('Consultando el histórico de proveedores…');
      try{
        const data=await apiRequest(url()+'/zeus-suppliers?q='+encodeURIComponent(term));if(!valid(token))return;
        const area=$e('[data-zeus-supplier-results]');area.innerHTML=data.items.map(x=>`<button type="button" class="button secondary" data-link-zeus-supplier="${esc(x.identificacion)}">${esc(x.identificacion+' · '+x.nombre)}</button>`).join('')||'<small>Sin coincidencias en el histórico.</small>';
        area.querySelectorAll('[data-link-zeus-supplier]').forEach(item=>item.onclick=async()=>{
          item.disabled=true;try{
            const linked=await apiRequest(url()+'/zeus-suppliers/link',{method:'POST',body:JSON.stringify({identificacion:item.dataset.linkZeusSupplier})});if(!valid(token))return;
            const catalog=await apiRequest(url()+'/options?terceroId='+linked.id);if(!valid(token))return;
            const selected=catalog.beneficiarios.find(x=>x.id===linked.id);if(!selected)throw new Error('El proveedor vinculado no aparece en el catálogo de Nexo.');
            options.beneficiarios=catalog.beneficiarios;beneficiaryOptions();$e('[data-beneficiary]').value=beneficiaryLabel(selected);$e('[data-beneficiary]').setCustomValidity('');
            area.replaceChildren();await changeSupplier(selected);
          }catch(error){if(valid(token))notice(error.message,true);}finally{if(item.isConnected)item.disabled=false;}
        });notice('Selecciona el proveedor para vincularlo con Nexo.');
      }catch(error){if(valid(token))notice(error.message,true);}finally{if(button.isConnected)button.disabled=false;}
    };
    for(const name of ['sucursalId','medioPago'])$e(`[name="${name}"]`).onchange=()=>{capture();accountHint();paymentReference();};
    $e('[name="moneda"]').readOnly=true;
    $e('[name="moneda"]').onchange=()=>{capture();renderLines();};
    $e('[data-invoice]').onclick=()=>{capture();if(!d.terceroId){notice('Selecciona primero un beneficiario.',true);return;}d.lineas.push({tipo:'FACTURA',documentoPorPagarId:null,cuenta:'',concepto:'',valor:0});dirty=true;renderLines();};
    $e('[data-expense]').onclick=()=>{capture();d.lineas.push({tipo:'GASTO',documentoPorPagarId:null,cuenta:'',concepto:'',valor:0});dirty=true;renderLines();};
    $e('[data-back]').onclick=()=>{if(!dirty||confirm('¿Salir sin guardar los cambios?'))void listing();};
    $e('[data-form]').onsubmit=save;renderLines();accountHint();paymentReference();
  }
  async function readDocument(){
    const file=$e('[name="soporte"]')?.files?.[0];if(!file){notice('Selecciona un PDF o una imagen.',true);return;}
    if(file.size>10*1024*1024){notice('El archivo no puede superar 10 MB.',true);return;}
    const token=generation,button=$e('[data-read-document]');button.disabled=true;notice('Leyendo el soporte localmente…');
    try{
      const body=new FormData();body.append('archivo',file);
      const response=await fetch(`/erp-api${url()}/read-document`,{method:'POST',headers:{Authorization:`Bearer ${apiToken()}`,Accept:'application/json'},body});
      const result=await response.json().catch(()=>null);
      if(!response.ok)throw new Error(result?.error||result?.title||`No se pudo leer el soporte (${response.status}).`);
      if(!valid(token))return;
      const preview=$e('[data-read-result]');
      const amounts=Array.isArray(result.importes)?result.importes:[];
      preview.innerHTML=`<div class="egreso-read-preview"><strong>${esc(result.metodo)} · revisa antes de contabilizar</strong><p>Posible beneficiario: ${esc(result.proveedorSugerido||'No identificado')} · Identificación: ${esc(result.identificacionSugerida||'No identificada')}</p><p>Posible factura: ${esc(result.facturaSugerida||'No identificada')} · Fecha del soporte: ${esc(result.fechaSugerida||'No identificada')}</p><div class="egreso-read-amounts"><strong>Importes encontrados · selecciona el valor del pago</strong>${amounts.length?amounts.map((x,i)=>`<label><input type="radio" name="importeLeido" value="${esc(x.valor)}" ${result.totalSugeridoNumero===x.valor?'checked':''}><span>${esc(x.concepto)}</span><b>${esc(money(x.valor,'COP'))}</b></label>`).join(''):'<p>No se detectaron importes. Revisa el texto o diligencia el valor manualmente.</p>'}</div><p class="egreso-help">${esc(result.advertencia||'Los importes son sugerencias; compara cada uno con el soporte.')}</p><details><summary>Ver texto extraído</summary><pre>${esc(result.texto)}</pre></details><button type="button" class="button secondary" data-apply-read>Usar datos revisados</button></div>`;
      preview.querySelector('[data-apply-read]').onclick=async()=>{
        const apply=preview.querySelector('[data-apply-read]');apply.disabled=true;
        try{
        if(result.identificacionSugerida){
          const candidates=await apiRequest(url()+'/options?q='+encodeURIComponent(result.identificacionSugerida));
          if(!valid(token))return;
          const exact=candidates.beneficiarios.filter(x=>String(x.identificacion).replace(/\D/g,'')===result.identificacionSugerida);
          if(exact.length===1){options.beneficiarios=candidates.beneficiarios;$e('[data-beneficiary]').value=beneficiaryLabel(exact[0]);await changeSupplier(exact[0]);if(!valid(token))return;}
        }
        const concept=(result.facturaSugerida?`Pago factura ${result.facturaSugerida}`:result.proveedorSugerido?`Pago a ${result.proveedorSugerido}`:'Pago según soporte').slice(0,300);
        $e('[name="concepto"]').value=concept;
        const amount=Number(preview.querySelector('[name="importeLeido"]:checked')?.value||0);
        capture();
        const invoices=options.facturas.filter(x=>String(x.numero).trim().toUpperCase()===String(result.facturaSugerida).trim().toUpperCase());
        if(invoices.length===1&&Number.isFinite(amount)&&amount>0&&amount<=invoices[0].saldo){current.datos.lineas.push({tipo:'FACTURA',documentoPorPagarId:invoices[0].id,cuenta:'',concepto:concept.slice(0,200),valor:Math.round(amount*100)/100});notice('Se encontró la factura pendiente. Confirma el abono, beneficiario y cuenta de salida.');}
        else if(invoices.length===1&&amount>invoices[0].saldo)notice('El importe elegido supera el saldo de la factura. Revisa el soporte y registra el abono manualmente.',true);
        else if(Number.isFinite(amount)&&amount>0&&amount<=1e12){current.datos.lineas.push({tipo:'GASTO',documentoPorPagarId:null,cuenta:'',concepto:concept.slice(0,200),valor:Math.round(amount*100)/100});notice('No se identificó una factura pendiente inequívoca. Confirma si es gasto o pago de cartera y escoge la cuenta contable.');}
        else notice('Selecciona un importe legible del soporte o registra el valor manualmente. No se asumirá el saldo completo de una factura.');
        renderLines();dirty=true;
        }catch(error){if(valid(token))notice(error.message,true);}finally{if(apply.isConnected)apply.disabled=false;}
      };
      notice('Lectura terminada. Revisa el texto y aplica solo los datos correctos.');
    }catch(error){if(valid(token))notice(error.message,true);}finally{if(button.isConnected)button.disabled=false;}
  }
  function capture(){
    const f=$e('[data-form]');if(!f)return;const data=new FormData(f);
    for(const name of ['sucursalId','terceroId','fechaContable','moneda','medioPago','referencia','concepto'])current.datos[name]=data.get(name);
    current.datos.moneda=String(current.datos.moneda).trim().toUpperCase();
  }
  function renderLines(){
    const d=current.datos;
    $e('[data-pending]').innerHTML=`<table><thead><tr><th>Pagar</th><th>Factura</th><th>Vencimiento</th><th>Valor original</th><th>Saldo pendiente</th></tr></thead><tbody>${options.facturas.filter(x=>x.moneda.trim()===d.moneda).map(x=>`<tr><td><input type="checkbox" data-pick="${x.id}" aria-label="Pagar factura ${esc(x.numero)}" ${d.lineas.some(l=>l.documentoPorPagarId===x.id)?'checked':''}></td><td>${esc(x.numero)}</td><td>${esc(x.vence)}</td><td>${money(x.original,x.moneda)}</td><td>${money(x.saldo,x.moneda)}</td></tr>`).join('')||'<tr><td colspan="5">Selecciona un proveedor con facturas pendientes.</td></tr>'}</tbody></table>`;
    const historic=options.historicas||[];renderHistoricalPending();
    dialog.querySelectorAll('[data-pick]').forEach(box=>box.onchange=()=>{const inv=options.facturas.find(x=>x.id===Number(box.dataset.pick));d.lineas=d.lineas.filter(l=>l.documentoPorPagarId!==inv.id);if(box.checked)d.lineas.push({tipo:'FACTURA',documentoPorPagarId:inv.id,cuenta:'',concepto:'Abono factura '+inv.numero,valor:Math.floor(inv.saldo*100+1e-6)/100});dirty=true;renderLines();});
    $e('[data-lines]').innerHTML=d.lineas.map((l,i)=>`<tr data-row="${i}"><td>${l.tipo==='FACTURA'?`<select data-factura required aria-label="Factura"><option value="">Selecciona factura…</option>${options.facturas.filter(x=>x.moneda.trim()===d.moneda).map(x=>`<option value="${x.id}" ${Number(l.documentoPorPagarId)===x.id?'selected':''}>${esc(x.numero+' · Saldo '+money(x.saldo,x.moneda))}</option>`).join('')}${l.documentoPorPagarId&&!options.facturas.some(x=>x.id===Number(l.documentoPorPagarId)&&x.moneda.trim()===d.moneda)?`<option value="${l.documentoPorPagarId}" selected>Obligación ${l.documentoPorPagarId}: revisar saldo / moneda</option>`:''}</select>`:l.tipo==='FACTURA_ZEUS'?esc('Histórico · '+l.obligacionZeus.numero+' · '+l.obligacionZeus.vencimiento):'Gasto ocasional'}</td>
      <td><input data-concepto aria-label="Concepto de línea" maxlength="200" required value="${esc(l.concepto)}"></td>${l.tipo==='GASTO'?`<td data-expense-account="${i}"></td>`:'<td>De la obligación</td>'}
      <td><input data-valor aria-label="Abono o valor" type="number" step="0.01" min="0.01" max="${l.tipo==='FACTURA_ZEUS'?(historic.find(x=>JSON.stringify(x.clave)===JSON.stringify(l.obligacionZeus))?.saldo||0):1000000000000}" required value="${esc(l.valor)}"></td><td><button class="button secondary" type="button" data-remove aria-label="Quitar línea">Quitar</button></td></tr>
      ${l.tipo==='GASTO'?`<tr data-expense-distribution-row hidden><td colspan="5" data-expense-distribution="${i}"></td></tr>`:''}`).join('');
    dialog.querySelectorAll('[data-row]').forEach(row=>{
      const i=Number(row.dataset.row),l=d.lineas[i];
      row.querySelector('[data-factura]')?.addEventListener('change',e=>{const inv=options.facturas.find(x=>x.id===Number(e.target.value));l.documentoPorPagarId=inv?.id??null;l.concepto=inv?'Abono factura '+inv.numero:'';l.valor=inv?Math.floor(inv.saldo*100+1e-6)/100:0;dirty=true;renderLines();});
      row.querySelector('[data-concepto]').oninput=e=>{l.concepto=e.target.value;};
      row.querySelector('[data-valor]').oninput=e=>{l.valor=Number(e.target.value);updateExpensePreview(i);total();};
      row.querySelector('[data-remove]').onclick=()=>{d.lineas.splice(i,1);dirty=true;renderLines();};
    });
    if(d.lineas.some(line=>line.tipo==='GASTO')&&!expenseCatalog)void loadExpenseCatalog();
    else renderExpenseControls();
    total();
  }
  async function loadExpenseCatalog(){
    const token=generation, request={status:'loading'};
    expenseCatalog=request;
    renderExpenseControls();
    try{
      const result=await apiRequest(url()+'/expense-catalog',{cache:'no-store'});
      if(!valid(token)||expenseCatalog!==request)return;
      if(!Array.isArray(result?.cuentas)||!Array.isArray(result.centrosCosto))throw new Error('La respuesta del catálogo contable no es válida.');
      expenseCatalog={status:'ready',cuentas:result.cuentas,centrosCosto:result.centrosCosto};
    }catch(error){
      if(!valid(token)||expenseCatalog!==request)return;
      expenseCatalog=error.status===404?{status:'legacy'}:{status:'error',error:error.message};
    }
    renderExpenseControls();
  }
  function openExpensePicker(kind, items, choose){
    const account=kind==='cuenta';
    const label=account?'cuenta de Zeus':'centro de costo';
    expensePicker.innerHTML=`<div class="customer-catalog-heading"><h2 id="egresoExpensePickerTitle">Seleccionar ${label}</h2><button type="button" class="dialog-close" data-close-expense-picker aria-label="Cerrar">×</button></div>
      <label class="customer-catalog-search">Buscar ${label}<input type="search" placeholder="Código o nombre" autocomplete="off"></label><p class="egreso-help" data-expense-result-count role="status"></p><div class="customer-catalog-results" data-expense-picker-results></div>`;
    const input=expensePicker.querySelector('input'), results=expensePicker.querySelector('[data-expense-picker-results]');
    const fold=value=>String(value??'').normalize('NFD').replace(/[\u0300-\u036f]/g,'').toLocaleLowerCase('es-CO').trim();
    const indexed=items.map(item=>({item,code:fold(item.codigo),text:fold(item.codigo+' '+item.nombre)}));
    function showResults(){
      const query=fold(input.value),words=query.split(/\s+/).filter(Boolean);
      const matching=indexed.filter(row=>words.every(word=>row.text.includes(word)));
      if(query)matching.sort((a,b)=>Number(b.code===query)-Number(a.code===query)||Number(b.code.startsWith(query))-Number(a.code.startsWith(query)));
      const shown=matching.slice(0,24);
      expensePicker.querySelector('[data-expense-result-count]').textContent=matching.length>shown.length?'Escribe más para acotar la búsqueda.':'';
      results.innerHTML=shown.map(({item},i)=>`<button type="button" class="customer-catalog-result" data-expense-result="${i}"><span><strong>${esc(item.codigo+' · '+item.nombre)}</strong>${item.requiereCentroCosto?'<small>Requiere centro de costo</small>':''}</span></button>`).join('')||'<p>No se encontraron coincidencias.</p>';
      results.querySelectorAll('[data-expense-result]').forEach(button=>button.onclick=()=>{
        expensePicker.close();choose(shown[Number(button.dataset.expenseResult)].item);
      });
    }
    expensePicker.querySelector('[data-close-expense-picker]').onclick=()=>expensePicker.close();
    input.oninput=showResults;
    input.onkeydown=event=>{if(event.key==='Enter'&&!event.isComposing){event.preventDefault();results.querySelector('[data-expense-result]')?.click();}};
    showResults();expensePicker.showModal();input.focus();
  }
  function percentUnits(value){
    const scaled=Number(value)*100, rounded=Math.round(scaled);
    return rounded>0&&rounded<=10000&&Math.abs(scaled-rounded)<0.0000001?rounded:0;
  }
  function expenseShares(value, allocations){
    const units=allocations.map(row=>percentUnits(row.porcentaje));
    const assigned=units.reduce((a,b)=>a+b,0);
    if(!Number.isFinite(value)||value<=0||value>1e12||assigned!==10000||units.includes(0))return {assigned,amounts:[]};
    const totalCents=BigInt(Math.round(value*100));
    const parts=units.map((unit,index)=>{
      const fraction=totalCents*BigInt(unit);
      return {index,cents:fraction/10000n,remainder:Number(fraction%10000n)};
    });
    const left=totalCents-parts.reduce((sum,item)=>sum+item.cents,0n);
    const byRemainder=[...parts].sort((a,b)=>b.remainder-a.remainder||a.index-b.index);
    for(let i=0;i<Number(left);i++)byRemainder[i].cents++;
    return {assigned,amounts:parts.map(part=>Number(part.cents)/100)};
  }
  function updateExpensePreview(index){
    const area=$e(`[data-expense-distribution="${index}"]`);
    const summary=area?.querySelector('[data-expense-percentage-total]');
    if(!summary)return;
    const line=current.datos.lineas[index];
    const {assigned,amounts}=expenseShares(line.valor,line.centrosCosto);
    const percentage=(assigned/100).toLocaleString('es-CO',{maximumFractionDigits:2});
    summary.textContent=`Distribuido ${percentage} % de 100 %${amounts.includes(0)?' · Cada centro debe recibir al menos un centavo.':''}`;
    area.querySelectorAll('[data-expense-share]').forEach((cell,i)=>{
      cell.textContent=amounts.length?money(amounts[i],current.datos.moneda):'—';
    });
  }
  function renderExpenseControls(){
    const status=$e('[data-expense-catalog-status]');
    if(!status)return;
    const expenseCells=dialog.querySelectorAll('[data-expense-account]');
    status.hidden=!expenseCells.length||expenseCatalog?.status==='ready';
    status.innerHTML=expenseCatalog?.status==='error'
      ?`<p class="error">No se pudo consultar el catálogo de Zeus. ${esc(expenseCatalog.error)} <button type="button" class="button secondary" data-retry-expense-catalog>Reintentar</button></p>`
      :expenseCatalog?.status==='legacy'
        ?'<p class="egreso-help">La selección de cuentas y centros desde Zeus requiere la API actualizada.</p>'
        :'<p class="egreso-help">Consultando cuentas y centros de costo de Zeus…</p>';
    status.querySelector('[data-retry-expense-catalog]')?.addEventListener('click',()=>void loadExpenseCatalog());
    for(const cell of expenseCells){
      const index=Number(cell.dataset.expenseAccount),line=current.datos.lineas[index];
      const area=$e(`[data-expense-distribution="${index}"]`);
      area.parentElement.hidden=expenseCatalog?.status!=='ready';
      if(expenseCatalog?.status==='legacy'){
        cell.innerHTML=`<input data-cuenta aria-label="Cuenta del gasto" maxlength="16" required value="${esc(line.cuenta)}">`;
        cell.querySelector('[data-cuenta]').oninput=event=>{line.cuenta=event.target.value;};
        continue;
      }
      if(expenseCatalog?.status!=='ready'){cell.textContent='—';continue;}
      const account=expenseCatalog.cuentas.find(item=>item.codigo===line.cuenta);
      cell.innerHTML=`<div class="egreso-expense-account"><strong>${esc(account?account.codigo+' · '+account.nombre:line.cuenta||'Sin cuenta seleccionada')}</strong><button type="button" class="button secondary" data-pick-expense-account>${account?'Cambiar cuenta':'Buscar cuenta de Zeus'}</button></div>`;
      cell.querySelector('[data-pick-expense-account]').onclick=()=>openExpensePicker('cuenta',expenseCatalog.cuentas,chosen=>{
        line.cuenta=chosen.codigo;dirty=true;renderExpenseControls();
        cell.querySelector('[data-pick-expense-account]').focus();
      });
      const allocations=line.centrosCosto??=[];
      const available=expenseCatalog.centrosCosto.filter(item=>!allocations.some(row=>row.codigo===item.codigo));
      area.innerHTML=`<div class="egreso-expense-allocations"><div class="egreso-expense-allocations-heading"><div><strong>Centros de costo del gasto</strong>${account?.requiereCentroCosto?'<small class="egreso-help">La cuenta exige un centro de costo.</small>':''}</div>
        <button type="button" class="button secondary" data-add-expense-center ${available.length?'':'disabled'}>Agregar centro de costo</button></div>
        ${allocations.map((allocation,i)=>{
          const center=expenseCatalog.centrosCosto.find(item=>item.codigo===allocation.codigo);
          const centerLabel=center?center.codigo+' · '+center.nombre:allocation.codigo;
          return `<div class="egreso-expense-share-row" data-expense-share-row="${i}"><strong>${esc(centerLabel)}</strong><label>Porcentaje<input type="number" inputmode="decimal" min="0.01" max="100" step="0.01" data-expense-percentage aria-label="Porcentaje para ${esc(centerLabel)}" required value="${esc(allocation.porcentaje)}"></label><span class="egreso-expense-share-value"><small>Valor asignado</small><span data-expense-share>—</span></span><button type="button" class="button secondary" data-remove-expense-center aria-label="Quitar centro ${esc(centerLabel)}">Quitar</button></div>`;
        }).join('')}${allocations.length?'<small class="egreso-help" data-expense-percentage-total role="status"></small>':''}</div>`;
      area.querySelector('[data-add-expense-center]').onclick=()=>openExpensePicker('centro',available,chosen=>{
        const remaining=10000-allocations.reduce((sum,row)=>sum+percentUnits(row.porcentaje),0);
        allocations.push({codigo:chosen.codigo,porcentaje:remaining>0?remaining/100:null});
        dirty=true;renderExpenseControls();
        area.querySelector(`[data-expense-share-row="${allocations.length-1}"] [data-expense-percentage]`).focus();
      });
      area.querySelectorAll('[data-expense-share-row]').forEach(row=>{
        const i=Number(row.dataset.expenseShareRow);
        row.querySelector('[data-expense-percentage]').oninput=event=>{
          allocations[i].porcentaje=event.target.value===''?null:Number(event.target.value);
          updateExpensePreview(index);
        };
        row.querySelector('[data-remove-expense-center]').onclick=()=>{
          allocations.splice(i,1);dirty=true;renderExpenseControls();area.querySelector('[data-add-expense-center]').focus();
        };
      });
      updateExpensePreview(index);
    }
  }
  function validateExpense(line){
    const allocations=line.centrosCosto||[];
    if(expenseCatalog?.status==='legacy'&&!allocations.length)return '';
    if(expenseCatalog?.status!=='ready')return 'Carga las cuentas y centros de costo de Zeus antes de contabilizar el gasto.';
    const account=expenseCatalog.cuentas.find(item=>item.codigo===line.cuenta);
    if(!account)return 'Selecciona la cuenta de Zeus para cada gasto.';
    if(!allocations.length)return account.requiereCentroCosto?'La cuenta '+account.codigo+' requiere un centro de costo.':'';
    if(allocations.some(row=>!expenseCatalog.centrosCosto.some(center=>center.codigo===row.codigo)))return 'Revisa los centros de costo del gasto.';
    if(new Set(allocations.map(row=>row.codigo)).size!==allocations.length)return 'Cada centro de costo debe aparecer una sola vez por gasto.';
    const {assigned,amounts}=expenseShares(line.valor,allocations);
    if(assigned!==10000||!amounts.length)return 'Asigna porcentajes mayores que cero, con hasta dos decimales y un total de 100 %.';
    return amounts.includes(0)?'Cada centro de costo debe recibir al menos un centavo.':'';
  }
  function renderHistoricalPending(){
    const area=$e('[data-zeus-pending]');if(!area||!current)return;
    const historic=options.historicas||[],d=current.datos;
    const filtered=historic.map((item,index)=>({item,index})).filter(({item})=>!historicTerm||[item.clave.numero,item.clave.tipo,item.clave.vencimiento,item.clave.cuenta].some(value=>value.toLowerCase().includes(historicTerm)));
    const shown=filtered.slice(0,80);
    area.innerHTML=historic.length?`<small>${filtered.length} cuota(s) · mostrando ${shown.length}. Escribe para acotar la búsqueda.</small><table><thead><tr><th>Pagar</th><th>Factura histórica</th><th>Vencimiento</th><th>Cuenta</th><th>Saldo</th></tr></thead><tbody>${shown.map(({item:x,index:i})=>`<tr><td><input type="checkbox" data-zeus-pick="${i}" aria-label="Pagar factura histórica ${esc(x.clave.numero)}" ${d.lineas.some(l=>l.tipo==='FACTURA_ZEUS'&&JSON.stringify(l.obligacionZeus)===JSON.stringify(x.clave))?'checked':''}></td><td>${esc(x.clave.tipo+' '+x.clave.numero)}</td><td>${esc(x.clave.vencimiento)}</td><td>${esc(x.clave.cuenta)}</td><td>${money(x.saldo,'COP')}</td></tr>`).join('')}</tbody></table>`:'<p>Sin obligaciones históricas abiertas para este beneficiario.</p>';
    area.querySelectorAll('[data-zeus-pick]').forEach(box=>box.onchange=()=>{const item=historic[Number(box.dataset.zeusPick)];d.lineas=d.lineas.filter(l=>!(l.tipo==='FACTURA_ZEUS'&&JSON.stringify(l.obligacionZeus)===JSON.stringify(item.clave)));if(box.checked)d.lineas.push({tipo:'FACTURA_ZEUS',documentoPorPagarId:null,obligacionZeus:item.clave,cuenta:'',concepto:'Abono factura '+item.clave.numero,valor:item.saldo});dirty=true;renderLines();});
  }
  function total(){const d=current.datos;try{$e('[data-total]').textContent='Total a pagar: '+money(d.lineas.reduce((s,l)=>s+Math.round(l.valor*100),0)/100,d.moneda);}catch{$e('[data-total]').textContent='Revisa la moneda';}}
  function beneficiaryOptions(){
    $e('#egresoBeneficiarios').innerHTML=options.beneficiarios.map(x=>`<option value="${esc(beneficiaryLabel(x))}"></option>`).join('');
  }
  function beneficiaryInput(){
    clearTimeout(beneficiaryTimer);const request=++beneficiaryRequest;
    if(busy)return;
    const input=$e('[data-beneficiary]'),term=input.value;
    const selected=[current.beneficiario,...options.beneficiarios].find(x=>x&&beneficiaryLabel(x)===term);
    input.setCustomValidity(selected?'':'Selecciona un beneficiario de los resultados.');
    if(selected){void changeSupplier(selected);return;}
    const token=generation;
    $e('[data-options-note]').textContent='Buscando beneficiarios…';
    beneficiaryTimer=setTimeout(async()=>{
      if(!valid(token)||request!==beneficiaryRequest)return;
      try{
        const data=await apiRequest(url()+'/options?q='+encodeURIComponent(term.trim().slice(0,120)));
        if(!valid(token)||request!==beneficiaryRequest||$e('[data-beneficiary]')?.value!==term)return;
        options.beneficiarios=data.beneficiarios;beneficiaryOptions();
        $e('[data-options-note]').textContent=data.masBeneficiarios?'Escribe más letras o números para afinar la búsqueda.':data.beneficiarios.length?'Selecciona el beneficiario en los resultados.':'No se encontraron beneficiarios.';
      }catch(e){if(valid(token)&&request===beneficiaryRequest)$e('[data-options-note]').textContent='No se pudo buscar: '+e.message;}
    },250);
  }
  async function changeSupplier(selected){
    if(String(current.datos.terceroId)===String(selected.id)){$e('[data-options-note]').textContent='';return;}
    const restore=()=>{$e('[data-beneficiary]').value=beneficiaryLabel(current.beneficiario);$e('[data-beneficiary]').setCustomValidity('');};
    if(current.datos.lineas.some(l=>l.tipo==='FACTURA')&&!confirm('Al cambiar beneficiario se quitarán las facturas seleccionadas. ¿Continuar?')){restore();return;}
    capture();const token=generation;busy=true;$e('fieldset').disabled=true;
    try{
      const data=await apiRequest(url()+'/options?terceroId='+encodeURIComponent(selected.id));if(!valid(token))return;
      current.beneficiario=selected;current.datos.terceroId=String(selected.id);$e('[name="terceroId"]').value=selected.id;
      current.datos.lineas=current.datos.lineas.filter(l=>l.tipo==='GASTO');dirty=true;
      options.facturas=data.facturas;options.historicas=[];renderLines();$e('[data-options-note]').textContent='Consultando también la cartera histórica…';notice('');
      const historic=await apiRequest(url()+'/zeus-obligations?terceroId='+encodeURIComponent(selected.id));if(!valid(token))return;
      options.historicas=historic.items;renderLines();$e('[data-options-note]').textContent='';
    }catch(e){if(valid(token)){restore();notice('No se pudieron cargar las facturas: '+e.message,true);}}
    finally{busy=false;if(valid(token)&&$e('fieldset'))$e('fieldset').disabled=false;}
  }
  async function save(event){
    event.preventDefault();if(busy)return;capture();
    if(!current.beneficiario||$e('[data-beneficiary]').value!==beneficiaryLabel(current.beneficiario)){notice('Selecciona un beneficiario de los resultados.',true);return;}
    if(!current.datos.lineas.length){notice('Agrega al menos una factura o gasto.',true);return;}
    for(const line of current.datos.lineas){
      if(line.tipo!=='GASTO')continue;
      const error=validateExpense(line);
      if(error){notice(error,true);return;}
    }
    if(!confirm('Se contabilizará el egreso y se descontarán los abonos de la cartera. ¿Continuar?'))return;
    const token=++generation;const target=url()+(current.id?'/'+current.id:'');
    const body={...current.datos,sucursalId:Number(current.datos.sucursalId),terceroId:Number(current.datos.terceroId)};
    busy=true;$e('fieldset').disabled=true;notice('Validando y contabilizando egreso…');
    try{
      const result=await apiRequest(target,{method:current.id?'PUT':'POST',body:JSON.stringify(body)});if(!valid(token))return;
      dirty=false;searchTerm='CE-'+result.id;await listing();notice('Egreso CE-'+result.id+' registrado en Nexo. Consulta aquí el estado contable. No vuelvas a registrar este pago.');
    }catch(e){if(valid(token))notice(e.message,true);}
    finally{busy=false;if(valid(token)&&$e('fieldset'))$e('fieldset').disabled=false;}
  }
  function accountHint(){const a=accounts.find(x=>x.sucursalId===Number(current?.datos.sucursalId)&&x.medioPago===current?.datos.medioPago);if($e('[data-account]'))$e('[data-account]').textContent=a?`Salida: ${a.cuenta} · ${a.nombre}`:'Falta configurar caja/banco de esta bodega y medio de pago.';}
  function paymentReference(){const field=$e('[name="referencia"]'),cash=$e('[name="medioPago"]')?.value==='EFECTIVO';if(!field)return;$e('[data-payment-reference]').hidden=cash;field.required=!cash;if(cash){field.value='';current.datos.referencia='';}}
  async function view(id){
    const token=++generation;shell();
    try{
      const {datos,asiento}=await apiRequest(url()+'/'+id);if(!valid(token))return;
      $e('[data-content]').innerHTML=`<h3>CE-${id} · Contabilizado</h3><p>${esc(datos.concepto)} · ${esc(datos.fechaContable)} · ${money(asiento.origen.total)}</p>
        <div class="table-wrap"><table><thead><tr><th>Cuenta</th><th>Concepto</th><th>Centro de costo</th><th>Débito</th><th>Crédito</th></tr></thead>
        <tbody>${asiento.movimientos.map(m=>`<tr><td>${esc(m.regla.cuenta)}</td><td>${esc(m.regla.concepto)}</td><td>${esc(m.regla.centroCosto||'—')}</td><td>${m.valor>0?money(m.valor):''}</td><td>${m.valor<0?money(-m.valor):''}</td></tr>`).join('')}</tbody></table></div>
        <h3>Aplicaciones a facturas</h3><p>${asiento.egreso.facturas.map(f=>esc(f.numero)+' · '+money(f.valor)).join('<br>')||'Sin aplicaciones de cartera'}</p><button class="button secondary" data-back>Volver</button>`;
      $e('[data-back]').onclick=()=>listing();
    }catch(e){if(valid(token))notice(e.message,true);}
  }
  window.loadZeusCashAccounts=configure;
  async function configure(scope){
    const root=document.querySelector('#zeusCashAccounts');if(!root||!zeusCurrent(scope))return;
    const company=state.erpSession.company.id;
    const url=()=>`/api/v1/companies/${company}/disbursements`;
    const $e=s=>root.querySelector(s),valid=()=>zeusCurrent(scope)&&root.isConnected&&String(company)===String(state.erpSession?.company?.id);
    const token=0;
    root.innerHTML='<p data-notice role="status"></p><div data-content></div>';
    const notice=(text)=>{if(valid())$e('[data-notice]').textContent=text;};
    notice('Consultando cuentas contables y medios de pago…');
    try{const [{opts,saved},chart]=await Promise.all([apiRequest(url()+'/cash-configuration'),apiRequest(url()+'/cash-chart')]);if(!valid(token))return;
      if(!opts.sucursales.length){notice('No hay bodegas disponibles. Revisa las bodegas de Zeus en Inventario → Bodegas.');return;}
      $e('[data-content]').innerHTML=`<fieldset><h3>Caja / banco por bodega</h3><div class="egreso-grid"><label>Bodega / punto de venta<select name="branch">${opts.sucursales.map(x=>`<option value="${x.id}">${esc(x.codigo+' · '+x.nombre)}</option>`).join('')}</select></label><label>Medio de pago<select name="method"><option>TRANSFERENCIA</option><option>EFECTIVO</option><option>CHEQUE</option></select></label><label class="egreso-wide">Cuenta contable<select name="account"><option value="">Selecciona…</option>${chart.cuentas.map(x=>`<option value="${esc(x.codigo)}">${esc(x.codigo+' · '+x.nombre)}</option>`).join('')}</select></label><label class="egreso-wide">Medio de pago contable<select name="currency"><option value="">Selecciona…</option>${chart.medios.map(x=>`<option value="${esc(x.codigo)}">${esc(x.codigo+' · '+x.nombre)}</option>`).join('')}</select></label></div></fieldset>`;
      const selected=()=>saved.find(x=>x.sucursalId===Number($e('[name="branch"]').value)&&x.medioPago===$e('[name="method"]').value);
      const changes=new Map(),key=()=>`${$e('[name="branch"]').value}:${$e('[name="method"]').value}`;
      const fill=()=>{const s=changes.get(key())||selected();$e('[name="account"]').value=s?.cuenta||'';$e('[name="currency"]').value=s?.monedaZeus||'';};
      const stage=()=>changes.set(key(),{sucursalId:Number($e('[name="branch"]').value),medioPago:$e('[name="method"]').value,cuenta:$e('[name="account"]').value,monedaZeus:$e('[name="currency"]').value,version:selected()?.version||0});
      $e('[name="branch"]').onchange=fill;$e('[name="method"]').onchange=fill;
      $e('[name="account"]').onchange=stage;$e('[name="currency"]').onchange=stage;fill();
      root.prepareSave=()=>{
        if(!valid())throw new Error('Actualiza la configuración de la empresa.');
        const pending=[...changes.entries()];
        for(const [,body] of pending)if(!body.sucursalId||!chart.cuentas.some(x=>x.codigo===body.cuenta)||!chart.medios.some(x=>x.codigo===body.monedaZeus))throw new Error('Completa la cuenta y el medio de pago contable de cada bodega modificada.');
        return async()=>{
          for(const [id,body] of pending){
            if(!valid())throw new Error('Cambió la empresa o la pantalla.');
            await apiRequest(url()+'/accounts',{method:'PUT',body:JSON.stringify(body)});
            if(!valid())return;
            const previous=saved.find(x=>x.sucursalId===body.sucursalId&&x.medioPago===body.medioPago);
            if(previous)Object.assign(previous,body,{version:body.version+1});else saved.push({...body,version:1});
            changes.delete(id);
          }
        };
      };notice('');
    }catch(e){if(valid(token))notice(e.message,true);}
  }
})();
