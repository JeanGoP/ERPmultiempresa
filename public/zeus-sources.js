/* Fuente general de entradas y fuentes por sucursal para los demás movimientos. */
let zeusSourceBranches=null;
const zeusEntryMovement='ENTRADA_MERCANCIA';
const zeusSourceMovements={ENTRADA_MERCANCIA:'Entrada de mercancía',FACTURACION:'Facturación',RECIBO_CAJA:'Recibo de caja',EGRESO:'Comprobante de egreso',NOTA_CARTERA:'Nota de cartera',TRASLADO:'Traslado entre bodegas'};
function zeusBranchOptions(id,name=''){
  const active=(zeusSourceBranches||[]).filter(b=>b.activa);
  const selected=active.find(b=>id?b.id===Number(id):b.nombre.trim().toLocaleLowerCase()===name.trim().toLocaleLowerCase());
  return '<option value="">'+(zeusSourceBranches===null?'Cargando sucursales…':active.length?'Selecciona sucursal…':'Crea una sucursal en Datos maestros → Sucursales')+'</option>'+active.map(b=>'<option value="'+b.id+'" '+(b===selected?'selected':'')+'>'+zeusEscape(b.codigo)+' · '+zeusEscape(b.nombre)+'</option>').join('')+(!selected&&(id||name)?'<option value="" selected disabled>'+zeusEscape(name||'Sucursal guardada')+' · pendiente de validar</option>':'');
}
function zeusSourceRow(rule={},general=false){
  const saved=zeusUI.settings||{};
  const documentFields='<label>Unidad de negocio<input name="sourceUnit" maxlength="20" required value="'+zeusEscape(rule.unidadNegocio??saved.unidadNegocio??'')+'"></label><label>Tipo de documento<input name="sourceDocument" maxlength="10" required value="'+zeusEscape(rule.tipoFactura??saved.tipoFactura??'')+'"></label>';
  const movementOptions=(general&&!rule.movimiento?'<option value="">Selecciona movimiento…</option>':'')+
    Object.entries(zeusSourceMovements).map(([id,label])=>
      '<option value="'+id+'" '+(rule.movimiento===id?'selected':'')+(general&&id===zeusEntryMovement&&rule.movimiento!==id?' hidden disabled':'')+'>'+label+'</option>').join('');
  return '<div class="zeus-source-rule zeus-grid"><label>Sucursal / punto<select name="sourceBranch" required data-branch-id="'+zeusEscape(rule.sucursalId||'')+'" data-branch-name="'+zeusEscape(rule.sucursal||'')+'">'+zeusBranchOptions(rule.sucursalId,rule.sucursal||'')+'</select></label><label>Movimiento<select name="sourceMovement" required>'+movementOptions+'</select></label><label>Fuente<input name="sourceCode" maxlength="2" minlength="2" required value="'+zeusEscape(rule.fuente||'')+'"></label><label>Serie<input name="sourceSeries" maxlength="2" pattern="[0-9]{2}" required value="'+zeusEscape(rule.serie||'00')+'"></label>'+documentFields+'<button type="button" class="button secondary" data-source-action="remove">Quitar</button></div>';
}
function zeusGeneralEntrySection(value){
  const entry=value??{};
  return `<div class="zeus-sources"><h3>Fuente general de entrada de mercancía</h3>
    <label class="zeus-toggle"><input type="checkbox" id="zeusUseGeneralEntry" aria-controls="zeusGeneralEntry" ${value?'checked':''}>Usar una sola fuente para todas las bodegas</label>
    <fieldset id="zeusGeneralEntry" class="zeus-entry-source" aria-label="Fuente general de entrada de mercancía" ${value?'':'hidden disabled'}>
      <div class="zeus-grid">
        <label>Fuente<input name="entrySourceCode" maxlength="2" pattern="[A-Za-z0-9]{2}" required value="${zeusEscape(entry.fuente??'')}"></label>
        <label>Serie<input name="entrySourceSeries" maxlength="2" pattern="[0-9]{2}" required value="${zeusEscape(entry.serie??'')}"></label>
        <label>Unidad de negocio<input name="entrySourceUnit" maxlength="20" required value="${zeusEscape(entry.unidadNegocio??'')}"></label>
        <label>Tipo de documento<input name="entrySourceDocument" maxlength="10" required value="${zeusEscape(entry.tipoFactura??'')}"></label>
      </div>
    </fieldset></div>`;
}
function zeusSourcesSection(settings){
  zeusSourceBranches=null;
  const unique=(settings.fuentesAutomaticas||[]).filter((r,i,all)=>all.findIndex(x=>(x.sucursalId||x.sucursal)===(r.sucursalId||r.sucursal)&&x.movimiento===r.movimiento&&x.fuente===r.fuente&&x.serie===r.serie&&x.unidadNegocio===r.unidadNegocio&&x.tipoFactura===r.tipoFactura)===i);
  const general=Boolean(settings.fuenteEntradaGeneral);
  const legacy=!unique.some(r=>r.movimiento===zeusEntryMovement)&&settings.fuente?'<details class="zeus-legacy" id="zeusLegacySource" '+(general?'hidden':'')+'><summary>Configuración anterior conservada</summary><p>'+zeusEscape([settings.fuente,settings.serie,settings.unidadNegocio,settings.tipoFactura].filter(Boolean).join(' · '))+'</p></details>':'';
  return zeusGeneralEntrySection(settings.fuenteEntradaGeneral)+'<div class="zeus-sources"><h3>Fuentes por sucursal</h3>'+legacy+'<div id="zeusSourceRules">'+unique.map(rule=>zeusSourceRow(rule,general)).join('')+'</div><button type="button" class="button secondary" data-source-action="add">+ Agregar fuente</button><p id="zeusSourceStatus" role="status"></p></div>';
}
function zeusSyncEntrySourceMode(){
  const general=$('#zeusUseGeneralEntry')?.checked;
  const fields=$('#zeusGeneralEntry');
  if(!fields)return;
  fields.hidden=fields.disabled=!general;
  const legacy=$('#zeusLegacySource');
  if(legacy)legacy.hidden=general;
  document.querySelectorAll('#zeusSourceRules .zeus-source-rule').forEach(row=>{
    const movement=row.querySelector('[name=sourceMovement]');
    row.hidden=general&&movement.value===zeusEntryMovement;
    row.querySelectorAll('input,select,button').forEach(field=>{field.disabled=row.hidden;});
    const entryOption=movement.querySelector('option[value="'+zeusEntryMovement+'"]');
    entryOption.hidden=entryOption.disabled=general&&!row.hidden;
  });
}
function zeusReadGeneralEntry(settings){
  const enabled=$('#zeusUseGeneralEntry');
  if(!enabled)return settings.fuenteEntradaGeneral??null;
  if(!enabled.checked)return null;
  const fields=$('#zeusGeneralEntry');
  const value=name=>fields.querySelector('[name='+name+']').value.trim();
  const fuente=value('entrySourceCode'),serie=value('entrySourceSeries');
  const unidadNegocio=value('entrySourceUnit'),tipoFactura=value('entrySourceDocument');
  if(!/^[A-Za-z0-9]{2}$/.test(fuente)||!/^\d{2}$/.test(serie)||!unidadNegocio||!tipoFactura)
    throw new Error('Completa la fuente de dos caracteres, la serie de dos dígitos, la unidad de negocio y el tipo de documento de la entrada.');
  return {fuente,serie,unidadNegocio,tipoFactura};
}
async function zeusLoadSourceBranches(scope){
  try{
    const branches=await apiRequest(scope.base.replace(/\/zeus$/,'')+'/master-data/branches');if(!zeusCurrent(scope)||!$('#zeusSourceRules'))return;
    zeusSourceBranches=branches;
    document.querySelectorAll('#zeusSourceRules [name=sourceBranch]').forEach(select=>{select.innerHTML=zeusBranchOptions(select.value||select.dataset.branchId,select.dataset.branchName||'');});
  }catch(error){if(zeusCurrent(scope)&&$('#zeusSourceStatus'))$('#zeusSourceStatus').textContent='No se pudieron consultar sucursales: '+error.message;}
}
function zeusReadSources(settings){
  if(!$('#zeusSourceRules'))return settings.fuentesAutomaticas??null;
  const assignments=new Set();
  const general=$('#zeusUseGeneralEntry')?.checked;
  const sources=general?(settings.fuentesAutomaticas??[]).filter(rule=>rule.movimiento===zeusEntryMovement):[];
  for(const row of document.querySelectorAll('#zeusSourceRules .zeus-source-rule')){
    const value=name=>row.querySelector('[name='+name+']').value.trim();
    const movimiento=value('sourceMovement');
    if(general&&movimiento===zeusEntryMovement)continue;
    const branch=(zeusSourceBranches||[]).find(b=>b.id===Number(value('sourceBranch'))&&b.activa);
    if(!branch)throw new Error('Selecciona una sucursal activa del catálogo de esta empresa.');
    const key=branch.id+':'+movimiento;
    if(assignments.has(key))throw new Error('Solo puede haber una fuente por sucursal y movimiento.');assignments.add(key);
    sources.push({sucursalId:branch.id,sucursal:branch.nombre,movimiento,fuente:value('sourceCode'),serie:value('sourceSeries'),unidadNegocio:value('sourceUnit'),tipoFactura:value('sourceDocument'),usuarios:[]});
  }
  return sources;
}
function zeusSourceClick(button){
  if(!button.dataset.sourceAction)return false;
  if(button.dataset.sourceAction==='add')$('#zeusSourceRules').insertAdjacentHTML('beforeend',zeusSourceRow({fuente:zeusUI.settings?.fuente||'',serie:zeusUI.settings?.serie||''},$('#zeusUseGeneralEntry')?.checked));else button.closest('.zeus-source-rule').remove();
  zeusUI.dirty=true;return true;
}
