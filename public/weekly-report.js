/* Reporte semanal con datos operativos, contables y declarados. */
(() => {
  const esc=value=>String(value??'').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
  const numeric=value=>typeof value==='number'&&Number.isFinite(value);
  const amount=value=>numeric(value)?new Intl.NumberFormat('es-CO',{minimumFractionDigits:2,maximumFractionDigits:2}).format(value):'Pendiente';
  const quantity=value=>numeric(value)?new Intl.NumberFormat('es-CO',{maximumFractionDigits:6}).format(value):'Pendiente';
  const percentage=value=>numeric(value)?`${new Intl.NumberFormat('es-CO',{maximumFractionDigits:2}).format(value)} %`:'—';
  const date=value=>/^\d{4}-\d{2}-\d{2}/.test(String(value))?String(value).slice(0,10).split('-').reverse().join('/'):'';
  const sum=values=>values.length?values.reduce((total,value)=>total+value,0):null;
  const ratio=(value,base)=>numeric(value)&&numeric(base)&&base!==0?value/base*100:null;
  const samePoint=(a,b)=>String(a??'')===String(b??'');
  const groups={MOTO:'Motos',ELECTRO:'Electrodomésticos',REPUESTO:'Repuestos',OTRO:'Otros',SIN_CLASIFICAR:'Sin clasificar'};
  const targets={VENTAS_MOTO_UNIDADES:['Ventas de motos','quantity'],VENTAS_ELECTRO_CON_IVA:['Ventas de electro con IVA','money'],RECAUDO_MOTO:['Recaudo de motos','money'],RECAUDO_ELECTRO:['Recaudo de electro','money'],POSVENTA_TOTAL:['Posventa y garantías','money']};
  const captures={REPUESTOS_SIN_IVA:['Repuestos sin IVA','money'],ACEITES_SIN_IVA:['Aceites sin IVA','money'],MANO_OBRA:['Mano de obra','money'],GARANTIAS:['Garantías (SIGA)','money'],CARGUEROS_3W:['Cargueros 3W vendidos','quantity'],TUK_TUK:['Tuk Tuk vendidos','quantity'],MOTOS_BRILLA:['Motos por Brilla','quantity'],MOTOS_PROGRESER:['Motos por Progreser','quantity'],MOTOS_CREDICONTADO:['Motos por Credicontado','quantity']};
  const captureMoney=['REPUESTOS_SIN_IVA','ACEITES_SIN_IVA','MANO_OBRA','GARANTIAS'];
  const reportMessage=value=>window.accountingDisplayText?.(value)??value;
  const reportWarnings=data=>(data.advertencias||[]).map(reportMessage);
  const sourceFor=indicator=>indicator==='PAGOS_PROVEEDOR'?'ZEUS_PROVEEDORES':['CAJA','BANCOS'].includes(indicator)?'ZEUS_TESORERIA':['RECAUDO','CARTERA_INICIAL'].includes(indicator)?'ZEUS_CARTERA':'NEXO';
  const sourceNames={NEXO:'Inventario y ventas · Nexo',ZEUS_PROVEEDORES:'Proveedores · Contabilidad',ZEUS_TESORERIA:'Caja y bancos · Contabilidad',ZEUS_CARTERA:'Cartera y recaudo · Contabilidad',POSVENTA:'Posventa · captura',SIGA:'Garantías · captura'};
  const pointName=(data,id)=>id==null?'Sin punto asignado':(data.puntos||[]).find(p=>samePoint(p.id,id))?.nombre||`Punto ${id}`;
  const pointCode=(data,id)=>(data.puntos||[]).find(p=>samePoint(p.id,id))?.codigo||'';
  const pointLabel=(data,id)=>id==null?'Sin punto asignado':[pointCode(data,id),pointName(data,id)].filter(Boolean).join(' · ');
  const weekLabel=week=>`Sem. ${week.numero}`;
  const weekRange=week=>`${date(week.desde)} – ${date(week.hasta)}`;
  function available(data,indicator){const entry=(data.fuentes||[]).find(s=>String(s.origen).toUpperCase()===sourceFor(indicator));return entry?entry.disponible===true:(data.filas||[]).some(r=>r.indicador===indicator);}
  function value(data,indicator,group,week,point,dimension){
    const rows=(data.filas||[]).filter(r=>r.indicador===indicator&&(group==null||r.grupo===group)&&(week==null?Number(r.semana)>0:Number(r.semana)===Number(week))&&(point===undefined||samePoint(r.puntoId,point))&&(dimension===undefined||String(r.dimension??'')===String(dimension??'')));
    if(rows.some(r=>!numeric(r.valor)))return null;
    const values=rows.map(r=>r.valor).filter(numeric);
    if(!rows.length&&['RECAUDO','CARTERA_INICIAL'].includes(indicator)&&group&&group!=='SIN_CLASIFICAR'&&!(data.cuentasCartera||[]).some(mapping=>mapping.grupo===group)&&(data.filas||[]).some(r=>r.indicador===indicator&&r.grupo==='SIN_CLASIFICAR'))return null;
    return values.length?sum(values):available(data,indicator)?0:null;
  }
  function declared(data,kind,indicator,week,point){
    const rows=(data[kind]||[]).filter(r=>r.indicador===indicator&&Number(r.semana)===Number(week)&&(point===undefined||samePoint(r.puntoId,point)));
    return sum(rows.map(r=>r.valor).filter(numeric));
  }
  const derivedDeclared=(data,indicator,week,point)=>{
    const values=captureMoney.map(key=>declared(data,'capturas',key,week,point));
    return values.every(numeric)?sum(values):null;
  };
  const weeklyDeclared=(data,indicator,point)=>{
    const values=(data.semanas||[]).map(w=>declared(data,'capturas',indicator,w.numero,point));
    return values.length&&values.every(numeric)?sum(values):null;
  };
  function metricActual(data,indicator,week=0,point){
    if(indicator==='POSVENTA_TOTAL'){
      if(week===0){const cutoff=derivedDeclared(data,indicator,0,point);if(numeric(cutoff))return cutoff;const weekly=(data.semanas||[]).map(w=>derivedDeclared(data,indicator,w.numero,point));return weekly.length&&weekly.every(numeric)?sum(weekly):null;}
      return derivedDeclared(data,indicator,week,point);
    }
    const [field,group]=indicator==='VENTAS_MOTO_UNIDADES'?['VENTAS_UNIDADES','MOTO']:indicator==='VENTAS_ELECTRO_CON_IVA'?['VENTAS_CON_IVA','ELECTRO']:['RECAUDO',indicator==='RECAUDO_MOTO'?'MOTO':'ELECTRO'];
    return value(data,field,group,week===0?null:week,point);
  }
  function totalGoal(data,indicator,week=0){
    const companyGoal=declared(data,'metas',indicator,week,null);if(numeric(companyGoal))return companyGoal;
    const points=data.puntos||[];if(!points.length)return null;
    let unassigned;
    if(indicator==='POSVENTA_TOTAL')unassigned=(data.capturas||[]).some(r=>captureMoney.includes(r.indicador)&&r.puntoId==null&&(week===0?Number(r.semana)>=0:Number(r.semana)===week)&&(r.valor==null||r.valor!==0));
    else{const [field,group]=indicator==='VENTAS_MOTO_UNIDADES'?['VENTAS_UNIDADES','MOTO']:indicator==='VENTAS_ELECTRO_CON_IVA'?['VENTAS_CON_IVA','ELECTRO']:['RECAUDO',indicator==='RECAUDO_MOTO'?'MOTO':'ELECTRO'];unassigned=(data.filas||[]).some(r=>r.indicador===field&&r.grupo===group&&r.puntoId==null&&(week===0?Number(r.semana)>0:Number(r.semana)===week)&&(r.valor==null||r.valor!==0));}
    if(unassigned)return null;
    const goals=points.map(p=>declared(data,'metas',indicator,week,p.id));return goals.every(numeric)?sum(goals):null;
  }
  const column=(label,type='text',width=22)=>({label,type,width});
  function table(headers,rows,{total,empty='No hay registros para este corte.'}={}){
    const cell=(input,type)=>`<td${type==='text'?'':' class="number"'}>${type==='money'?amount(input):type==='quantity'?quantity(input):type==='percent'?percentage(input):type==='date'?date(input)||'Pendiente':esc(input??'—')}</td>`;
    const tr=row=>`<tr>${headers.map((h,i)=>cell(row[i],h.type)).join('')}</tr>`;
    return `<div class="weekly-table"><table><thead><tr>${headers.map(h=>`<th${h.type==='text'?'':' class="number"'}>${esc(h.label)}</th>`).join('')}</tr></thead><tbody>${rows.length?rows.map(tr).join(''):`<tr><td colspan="${headers.length}" class="weekly-empty">${esc(empty)}</td></tr>`}</tbody>${total?`<tfoot>${tr(total)}</tfoot>`:''}</table></div>`;
  }
  function pointsFor(data,indicator,group){
    const points=(data.puntos||[]).map(p=>p.id);
    if((data.filas||[]).some(r=>r.indicador===indicator&&(group==null||r.grupo===group)&&r.puntoId==null))points.push(null);
    return points;
  }
  function providerModel(data){
    const weeks=data.semanas||[],providers=new Map();
    for(const p of data.proveedores||[])providers.set(String(p.clave??p.nit??p.codigo),{...p,clave:p.clave??p.nit??p.codigo});
    for(const r of data.filas||[])if(r.indicador==='PAGOS_PROVEEDOR'&&!providers.has(String(r.dimension)))providers.set(String(r.dimension),{clave:r.dimension,nit:String(r.dimension||'').startsWith('P:')?'':r.dimension,nombre:r.grupo,...(available(data,'PAGOS_PROVEEDOR')?{saldo:0,vencido:0,saldoSinVencimiento:0}:{} )});
    const columns=[column('NIT / código','text',20),column('Proveedor','text',34),column('Grupo','text',22),...weeks.map(w=>column(`${weekLabel(w)} · ${date(w.desde)}–${date(w.hasta)}`,'money',25)),column('Pagos del mes al corte','money',25),column('Saldo pendiente','money',24),column('Saldo vencido','money',23),column('Próximo vencimiento','date',23),column('Valor próximo a vencer','money',25),column('Saldo sin vencimiento','money',25)];
    const rows=[...providers.values()].sort((a,b)=>String(a.nombre).localeCompare(String(b.nombre),'es')).map(p=>[p.nit||p.codigo||p.clave,p.nombre,groups[p.grupo]||p.grupo||'Sin clasificar',...weeks.map(w=>value(data,'PAGOS_PROVEEDOR',null,w.numero,undefined,p.clave)),value(data,'PAGOS_PROVEEDOR',null,null,undefined,p.clave),p.saldo??null,p.vencido??null,p.vencimiento||null,p.porVencer??null,p.saldoSinVencimiento??null]);
    const providerSum=key=>{const entries=[...providers.values()].map(p=>p[key]);return entries.every(numeric)?sum(entries):null;};
    const total=['','TOTAL','',...weeks.map(w=>value(data,'PAGOS_PROVEEDOR',null,w.numero)),value(data,'PAGOS_PROVEEDOR',null,null),providerSum('saldo'),providerSum('vencido'),null,null,providerSum('saldoSinVencimiento')];
    return {key:'Proveedores',title:'Pagos y obligaciones de proveedores',source:'Contabilidad · Importes en moneda local de la empresa',columns,rows,total};
  }
  function treasuryModel(data){
    const weeks=data.semanas||[],rows=[];
    for(const indicator of ['CAJA','BANCOS']){
      const entries=(data.filas||[]).filter(r=>r.indicador===indicator),accounts=[...new Set(entries.map(r=>String(r.dimension??'')))];
      if(!accounts.length)rows.push([indicator==='CAJA'?'Caja':'Bancos','Todas las cuentas',...weeks.map(w=>value(data,indicator,null,w.numero)),value(data,indicator,null,0)]);
      for(const account of accounts)rows.push([indicator==='CAJA'?'Caja':'Bancos',[account,entries.find(r=>String(r.dimension??'')===account)?.grupo].filter(Boolean).join(' · '),...weeks.map(w=>value(data,indicator,null,w.numero,undefined,account)),value(data,indicator,null,0,undefined,account)]);
    }
    return {key:'Tesorería',title:'Caja y bancos',source:'Contabilidad · Saldos al cierre individual de cada semana',columns:[column('Tipo'),column('Cuenta','text',38),...weeks.map(w=>column(`${weekLabel(w)} · cierre ${date(w.hasta)}`,'money',25)),column('Saldo al corte','money',25)],rows};
  }
  function portfolioModel(data){
    const weeks=data.semanas||[],columns=[column('Tipo de cartera'),column('Punto de venta','text',34),column('Cartera al iniciar el mes','money',27),...weeks.map(w=>column(`${weekLabel(w)} · recaudo`,'money',23)),column('Recaudo al corte','money',23),column('Recuperación de cartera %','percent',26),column('Participación del recaudo %','percent',27),column('Meta mensual','money',24),column('Cumplimiento meta %','percent',24)],rows=[];
    for(const group of ['MOTO','ELECTRO','OTRO','SIN_CLASIFICAR']){
      const ids=pointsFor(data,'RECAUDO',group);
      if((data.filas||[]).some(r=>r.indicador==='CARTERA_INICIAL'&&r.grupo===group&&r.puntoId==null)&&!ids.includes(null))ids.push(null);
      const overall=value(data,'RECAUDO',group,null),target=group==='MOTO'?'RECAUDO_MOTO':group==='ELECTRO'?'RECAUDO_ELECTRO':null;
      for(const point of ids){const start=value(data,'CARTERA_INICIAL',group,0,point),collected=value(data,'RECAUDO',group,null,point),goal=target&&point!=null?declared(data,'metas',target,0,point):null;rows.push([groups[group],pointLabel(data,point),start,...weeks.map(w=>value(data,'RECAUDO',group,w.numero,point)),collected,ratio(collected,start),ratio(collected,overall),goal,ratio(collected,goal)]);}
      const start=value(data,'CARTERA_INICIAL',group,0),goal=target?totalGoal(data,target):null;
      rows.push([groups[group],'TOTAL DEL TIPO',start,...weeks.map(w=>value(data,'RECAUDO',group,w.numero)),overall,ratio(overall,start),numeric(overall)&&overall!==0?100:null,goal,ratio(overall,goal)]);
    }
    return {key:'Cartera',title:'Cartera inicial y recaudo',source:'Contabilidad · Capital aplicado a cartera según el alcance indicado en las observaciones',columns,rows};
  }
  function salesModel(data,group){
    const columns=[column('Punto de venta','text',33),column('Compra unidades','quantity',23),column('Compras sin IVA','money',24),column('Venta unidades','quantity',22),column('Ventas sin IVA','money',24),column('Ventas con IVA','money',24),column('Venta contado sin IVA','money',25),column('Venta crédito sin IVA','money',25),column('Existencia al corte','quantity',23),column('Costo inventario al corte','money',28)];
    const row=point=>[point===undefined?'TOTAL':pointLabel(data,point),value(data,'COMPRAS_UNIDADES',group,null,point),value(data,'COMPRAS_SIN_IVA',group,null,point),value(data,'VENTAS_UNIDADES',group,null,point),value(data,'VENTAS_SIN_IVA',group,null,point),value(data,'VENTAS_CON_IVA',group,null,point),value(data,'VENTAS_SIN_IVA',group,null,point,'CONTADO'),value(data,'VENTAS_SIN_IVA',group,null,point,'CREDITO'),value(data,'INVENTARIO_UNIDADES',group,0,point),value(data,'INVENTARIO_COSTO',group,0,point)];
    const ids=pointsFor(data,'VENTAS_UNIDADES',group);
    if((data.filas||[]).some(r=>r.origen==='NEXO'&&r.grupo===group&&r.puntoId==null)&&!ids.includes(null))ids.push(null);
    return {key:group==='MOTO'?'Motos':'Electro',title:`Compras, ventas e inventario de ${groups[group].toLowerCase()}`,source:'Nexo · Unidades base e importes de artículos; devoluciones y reversos separados',columns,rows:ids.map(row),total:row(undefined)};
  }
  function salesWeekly(data,group,indicator){
    const type=indicator.endsWith('UNIDADES')?'quantity':'money',target=group==='MOTO'&&indicator==='VENTAS_UNIDADES'?'VENTAS_MOTO_UNIDADES':group==='ELECTRO'&&indicator==='VENTAS_CON_IVA'?'VENTAS_ELECTRO_CON_IVA':null;
    const columns=[column('Punto de venta','text',33),...(data.semanas||[]).map(w=>column(`${weekLabel(w)} · ${date(w.desde)}–${date(w.hasta)}`,type,25)),column('Acumulado al corte',type,25),column('Meta mensual',type,23),column('Cumplimiento %','percent',23)];
    const row=point=>{const total=value(data,indicator,group,null,point),goal=target&&point!==null?(point===undefined?totalGoal(data,target):declared(data,'metas',target,0,point)):null;return [point===undefined?'TOTAL':pointLabel(data,point),...(data.semanas||[]).map(w=>value(data,indicator,group,w.numero,point)),total,goal,ratio(total,goal)];};
    return {columns,rows:pointsFor(data,indicator,group).map(row),total:row(undefined)};
  }
  function adjustmentsModel(data){
    const columns=[column('Tipo de inventario'),column('Movimiento','text',34),...(data.semanas||[]).map(w=>column(weekLabel(w),'quantity')),column('Total unidades','quantity')],rows=[];
    const indicators=[['DEVOLUCIONES_VENTA_UNIDADES','Devoluciones de ventas'],['DEVOLUCIONES_COMPRA_UNIDADES','Devoluciones de compras'],['REVERSOS_COMPRA_UNIDADES','Reversos de compras']];if((data.filas||[]).some(r=>r.indicador==='REVERSOS_VENTA_UNIDADES'))indicators.push(['REVERSOS_VENTA_UNIDADES','Reversos de ventas']);
    for(const group of ['MOTO','ELECTRO','REPUESTO','OTRO','SIN_CLASIFICAR'])for(const [indicator,label] of indicators)rows.push([groups[group],label,...(data.semanas||[]).map(w=>value(data,indicator,group,w.numero)),value(data,indicator,group,null)]);
    return {key:'Ajustes',title:'Devoluciones y reversos',source:'Nexo · Se informan por separado del movimiento comercial',columns,rows};
  }
  function declaredModel(data,unit='money'){
    const keys=Object.keys(captures).filter(key=>captures[key][1]===unit),columns=[column('Concepto','text',30),column('Punto / alcance','text',31),...(data.semanas||[]).map(w=>column(weekLabel(w),unit,23)),column('Suma de semanas completas',unit,29),column('Declarado al corte',unit,26)];
    const rows=[];
    for(const indicator of keys){const entries=(data.capturas||[]).filter(r=>r.indicador===indicator),ids=entries.length?[...new Map(entries.map(r=>[String(r.puntoId??''),r.puntoId??null])).values()]:[null];
      for(const point of ids)rows.push([captures[indicator][0],point==null?'Empresa consolidada':pointLabel(data,point),...(data.semanas||[]).map(w=>declared(data,'capturas',indicator,w.numero,point)),weeklyDeclared(data,indicator,point),declared(data,'capturas',indicator,0,point)]);
    }
    if(unit==='money'){const atCut=captureMoney.map(key=>declared(data,'capturas',key,0)),weekly=(data.semanas||[]).map(w=>derivedDeclared(data,'POSVENTA_TOTAL',w.numero));rows.push(['TOTAL DECLARADO','Empresa consolidada',...weekly,weekly.length&&weekly.every(numeric)?sum(weekly):null,atCut.every(numeric)?sum(atCut):null]);}
    return {key:unit==='money'?'Posventa y garantías':'Ventas declaradas',title:unit==='money'?'Posventa y garantías (SIGA)':'Cargueros, Tuk Tuk y financieras',source:'Captura declarada · El total al corte se informa separado de las semanas. Vacío significa pendiente.',columns,rows};
  }
  function goalsModel(data){
    const columns=[column('Indicador','text',33),column('Punto / alcance','text',31),column('Período','text',28),column('Unidad','text',16),column('Meta','quantity',23),column('Avance','quantity',23),column('Cumplimiento %','percent',23)],rows=[];
    for(const goal of data.metas||[]){const item=targets[goal.indicador];if(!item)continue;const scope=goal.puntoId==null?undefined:goal.puntoId,week=(data.semanas||[]).find(w=>w.numero===goal.semana),visible=Number(goal.semana)===0||Boolean(week),actual=visible?metricActual(data,goal.indicador,Number(goal.semana),scope):null;
      rows.push([item[0],goal.puntoId==null?'Empresa consolidada':pointLabel(data,goal.puntoId),Number(goal.semana)===0?'Mes acumulado al corte':week?`${weekLabel(week)} · ${weekRange(week)}`:`Sem. ${goal.semana} · después del corte`,item[1]==='money'?data.moneda||'Moneda local':'Unidades',goal.valor,actual,ratio(actual,goal.valor)]);
    }
    return {key:'Metas',title:'Metas y cumplimiento',source:'Metas registradas por mes y semana; no se prorratean automáticamente',columns,rows};
  }
  function otherInventoryModel(data){
    const columns=[column('Tipo de inventario','text',25),...salesModel(data,'MOTO').columns],rows=[];
    for(const group of ['REPUESTO','OTRO','SIN_CLASIFICAR']){const model=salesModel(data,group);rows.push(...model.rows.map(row=>[groups[group],...row]),[groups[group],...model.total]);}
    return {key:'Otros inventarios',title:'Repuestos, otros y artículos sin clasificar',source:'Nexo · Operación e inventario al corte; no sustituye las capturas externas de posventa',columns,rows};
  }
  function weeklyFamilyModel(data,group){
    const weeks=data.semanas||[],columns=[column('Punto / alcance','text',33),column('Indicador','text',30),column('Unidad','text',15),...weeks.map(w=>column(`${weekLabel(w)} · ${date(w.desde)}–${date(w.hasta)}`,'quantity',26)),column('Acumulado al corte','quantity',25)],rows=[];
    const indicators=[['COMPRAS_UNIDADES','Unidades compradas','Unidades'],['COMPRAS_SIN_IVA','Compras sin IVA',data.moneda],['VENTAS_UNIDADES','Unidades vendidas','Unidades'],['VENTAS_SIN_IVA','Ventas sin IVA',data.moneda],['VENTAS_CON_IVA','Ventas con IVA',data.moneda],['VENTAS_SIN_IVA','Ventas contado sin IVA',data.moneda,'CONTADO'],['VENTAS_SIN_IVA','Ventas crédito sin IVA',data.moneda,'CREDITO']];
    for(const point of [...pointsFor(data,'VENTAS_UNIDADES',group),undefined])for(const [indicator,label,unit,dimension] of indicators)rows.push([point===undefined?'TOTAL':pointLabel(data,point),label,unit||'Moneda local',...weeks.map(w=>value(data,indicator,group,w.numero,point,dimension)),value(data,indicator,group,null,point,dimension)]);
    return {key:group==='MOTO'?'Semanal motos':'Semanal electro',title:`Detalle semanal de ${groups[group].toLowerCase()}`,source:'Nexo · Unidades e importes según la columna Unidad; filas TOTAL calculadas por indicador',columns,rows};
  }
  function models(data){return [providerModel(data),treasuryModel(data),portfolioModel(data),salesModel(data,'MOTO'),salesModel(data,'ELECTRO'),adjustmentsModel(data),declaredModel(data),declaredModel(data,'quantity'),goalsModel(data),otherInventoryModel(data)];}
  const outputModels=data=>[...models(data),weeklyFamilyModel(data,'MOTO'),weeklyFamilyModel(data,'ELECTRO')];
  function exportModels(data,scope){return outputModels(data).map(model=>({view:'weekly-report',title:model.title,sheetName:model.key,company:{name:scope.name,nit:scope.nit,currency:data.moneda||'Moneda local'},generatedAt:data.generadoEnUtc||scope.generatedAt||new Date().toISOString(),columns:model.columns.map(c=>({...c,type:c.type==='percent'?'quantity':c.type})),rows:[...model.rows,...(model.total?[model.total]:[])],contextRows:[`REPORTE SEMANAL · ${model.title.toUpperCase()}`,scope.name,`NIT ${scope.nit} · ${data.moneda||'Moneda local'} · Importes completos, sin división por miles`,`Mes ${data.mes} · Corte ${date(data.corte)} · ${data.domingos?'Incluye domingos':'Lunes a sábado; domingos excluidos'}`,model.source,'Pendiente o celda vacía: dato no disponible. Cero: valor confirmado. No sumar saldos entre semanas.',reportWarnings(data).join(' · ')||'Los valores de cada fuente conservan su alcance; captura declarada separada.',`Generado ${new Date(data.generadoEnUtc||scope.generatedAt||Date.now()).toLocaleString('es-CO',{timeZone:'America/Bogota'})}`]}));}
  async function workbook(data,scope){
    // El generador común produce ZIP sin compresión. Se reutilizan sus hojas y estilos para un único archivo.
    const all=[];for(const model of exportModels(data,scope)){const blob=window.kardexExcel.workbook(model),bytes=new Uint8Array(await blob.arrayBuffer()),view=new DataView(bytes.buffer),decoder=new TextDecoder(),files={};let at=0;
      while(at+30<=bytes.length&&view.getUint32(at,true)===0x04034b50){const method=view.getUint16(at+8,true),size=view.getUint32(at+18,true),nameSize=view.getUint16(at+26,true),extra=view.getUint16(at+28,true),start=at+30+nameSize+extra;if(method!==0||start+size>bytes.length)throw new Error('No se pudo combinar el formato Excel del reporte.');files[decoder.decode(bytes.slice(at+30,at+30+nameSize))]=decoder.decode(bytes.slice(start,start+size));at=start+size;}all.push({model,files});
    }
    const files={...all[0].files},rel='http://schemas.openxmlformats.org/package/2006/relationships',sheets=all.map((item,i)=>`<sheet name="${esc(item.model.sheetName)}" sheetId="${i+1}" r:id="rId${i+1}"/>`).join('');
    files['xl/workbook.xml']=files['xl/workbook.xml'].replace(/<sheets>[\s\S]*?<\/sheets>/,`<sheets>${sheets}</sheets>`).replace(/<definedNames>[\s\S]*?<\/definedNames>/,`<definedNames>${all.map((item,i)=>{const dimension=/dimension ref="([^"]+)"/.exec(item.files['xl/worksheets/sheet1.xml'])?.[1]||'A1:A9',range=dimension.split(':').map(x=>x.replace(/([A-Z]+)(\d+)/,'$$$1$$$2')).join(':');return `<definedName name="_xlnm.Print_Titles" localSheetId="${i}">'${esc(item.model.sheetName)}'!$1:$9</definedName><definedName name="_xlnm.Print_Area" localSheetId="${i}">'${esc(item.model.sheetName)}'!${range}</definedName>`;}).join('')}</definedNames>`);
    files['xl/_rels/workbook.xml.rels']=`<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="${rel}">${all.map((_,i)=>`<Relationship Id="rId${i+1}" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet${i+1}.xml"/>`).join('')}<Relationship Id="rId${all.length+1}" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/></Relationships>`;
    files['[Content_Types].xml']=files['[Content_Types].xml'].replace('</Types>',`${all.slice(1).map((_,i)=>`<Override PartName="/xl/worksheets/sheet${i+2}.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>`).join('')}</Types>`);
    all.forEach((item,i)=>{files[`xl/worksheets/sheet${i+1}.xml`]=item.files['xl/worksheets/sheet1.xml'];});
    return paymentReportZip(files);
  }
  function printHtml(data,scope){return `<!doctype html><html lang="es"><head><meta charset="utf-8"><title>Reporte semanal · ${esc(scope.name)}</title><style>@page{size:legal landscape;margin:10mm}body{font:9px Arial,sans-serif;color:#183c30}h1{font-size:23px;margin:8px 0}h2{font-size:14px;margin:18px 0 5px}p{margin:6px 0;line-height:1.45}table{border-collapse:collapse;width:100%;font-size:8px}th,td{padding:5px 6px;border-bottom:1px solid #dce6df;text-align:left;overflow-wrap:anywhere}th{background:#eaf3ed}thead{display:table-header-group}tr{break-inside:avoid}tfoot{background:#edf5ef;font-weight:bold;display:table-row-group}.number{text-align:right;white-space:nowrap}th.number{white-space:normal}.weekly-print-section{break-before:page}.weekly-print-section:first-of-type{break-before:auto}.weekly-source{color:#62756a}.weekly-table{margin-top:10px}.weekly-empty{text-align:center;padding:15px}</style></head><body><p>${esc(scope.name)} · NIT ${esc(scope.nit)}</p><h1>Reporte semanal de gestión</h1><p>Mes ${esc(data.mes)} · Corte ${date(data.corte)} · ${esc(data.moneda||'Moneda local')} · Importes completos, sin división por miles · ${data.domingos?'Incluye domingos':'Lunes a sábado; domingos excluidos'}</p><p>${esc(reportWarnings(data).join(' · '))}</p>${outputModels(data).map(model=>`<section class="weekly-print-section"><h2>${esc(model.title)}</h2><p class="weekly-source">${esc(model.source)}</p>${table(model.columns,model.rows,{total:model.total})}</section>`).join('')}<p>Pendiente: información no disponible. Cero: valor confirmado. Capturas al corte y semanas se presentan separadas.</p><p>Generado ${esc(new Date(data.generadoEnUtc||scope.generatedAt||Date.now()).toLocaleString('es-CO',{timeZone:'America/Bogota'}))} · Nexo ERP</p></body></html>`;}
  window.weeklyReportFormats={value,declared,metricActual,totalGoal,salesWeekly,models,exportModels,workbook,printHtml};

  const root=document.querySelector('#weeklyReportModule'),nav=document.querySelector('#weeklyReportNav');if(!root||!nav)return;
  root.classList.add('weekly-report');
  root.innerHTML=`<header class="weekly-heading"><div><p class="eyebrow">INFORMES · GESTIÓN</p><h1>Reporte semanal</h1><p>Una lectura del mes, con el detalle de cada semana.</p></div><div class="weekly-actions"><button type="button" class="button secondary" id="weeklyReportEdit">Metas y datos complementarios</button><button type="button" class="button secondary" id="weeklyReportExcel" disabled>Descargar Excel</button><button type="button" class="button secondary" id="weeklyReportPrint" disabled>Imprimir</button></div></header>
    <form id="weeklyReportForm" class="weekly-filters"><label>Mes<input type="month" name="mes" required min="2000-01" max="2100-12"></label><label>Corte del reporte<input type="date" name="corte" required></label><label class="weekly-checkbox"><input type="checkbox" name="domingos">Incluir domingos</label><button class="button primary" type="submit">Consultar</button><span id="weeklyReportCurrency">Importes completos · Sin división por miles</span></form>
    <p id="weeklyReportStatus" class="weekly-status" role="status" aria-live="polite">Selecciona un mes para consultar.</p><div id="weeklyReportNotices" class="weekly-notices" hidden></div>
    <section id="weeklyReportEditor" class="weekly-editor" aria-label="Metas y datos complementarios" hidden><header class="weekly-section-heading"><div><h2>Metas y datos complementarios</h2><p id="weeklyReportEditScope"></p></div><button type="button" class="button secondary" id="weeklyReportCloseEditor">Cerrar</button></header><p class="weekly-editor-help">Deja vacío un dato pendiente. Escribe 0 para confirmar un valor en cero. Las metas semanales se registran por separado de la meta mensual.</p><form id="weeklyReportConfiguration"><div class="weekly-editor-tabs" role="tablist" aria-label="Datos del reporte"><button type="button" role="tab" aria-selected="true" aria-controls="weeklyReportGoalsEditor" data-editor-tab="goals">Metas</button><button type="button" role="tab" aria-selected="false" aria-controls="weeklyReportCapturesEditor" data-editor-tab="captures">Datos declarados</button><button type="button" role="tab" aria-selected="false" aria-controls="weeklyReportMappingsEditor" data-editor-tab="mappings">Correspondencias contables</button></div>
      <section id="weeklyReportGoalsEditor" role="tabpanel"><div class="weekly-subheading"><h3>Metas del mes y de cada semana</h3><button type="button" class="button secondary" data-add-config="metas">+ Agregar meta</button></div><div class="weekly-table"><table class="weekly-config-table"><thead><tr><th>Indicador</th><th>Punto / alcance</th><th>Período</th><th class="number">Meta</th><th></th></tr></thead><tbody id="weeklyReportGoalRows"></tbody></table></div></section>
      <section id="weeklyReportCapturesEditor" role="tabpanel" hidden><div class="weekly-subheading"><div><h3>Posventa, garantías y unidades declaradas</h3><p>Capturas para este corte. El importe al corte y el detalle por semanas se conservan por separado.</p></div><button type="button" class="button secondary" data-add-config="capturas">+ Agregar dato</button></div><div class="weekly-table"><table class="weekly-config-table"><thead><tr><th>Concepto</th><th>Punto / alcance</th><th>Período</th><th class="number">Valor</th><th></th></tr></thead><tbody id="weeklyReportCaptureRows"></tbody></table></div></section>
      <section id="weeklyReportMappingsEditor" role="tabpanel" hidden><p class="weekly-editor-help">Estas correspondencias son de la empresa. Permiten agrupar los datos contables de este reporte.</p><div class="weekly-mapping-grid">${[['centros','Centros de costo y puntos','Centro de costo','Punto de venta'],['cuentasCartera','Cuentas y tipo de cartera','Cuenta o prefijo','Tipo de cartera'],['gruposProveedor','Grupos de proveedores','NIT del proveedor','Grupo']].map(([kind,title,left,right])=>`<div><div class="weekly-subheading"><h3>${title}</h3><button type="button" class="button secondary" data-add-mapping="${kind}" aria-label="Agregar ${title.toLowerCase()}">+</button></div><div class="weekly-table"><table><thead><tr><th>${left}</th><th>${right}</th><th></th></tr></thead><tbody data-mapping-rows="${kind}"></tbody></table></div></div>`).join('')}</div></section>
      <footer class="weekly-editor-footer"><p id="weeklyReportSaveStatus" role="status" aria-live="polite">Sin cambios pendientes.</p><button type="button" class="button secondary" id="weeklyReportDiscard">Descartar cambios</button><button type="submit" class="button primary" id="weeklyReportSave">Guardar datos</button></footer></form></section>
    <div id="weeklyReportSources" class="weekly-sources"></div><div id="weeklyReportCards" class="weekly-cards"><article><span>Ventas de artículos con IVA</span><strong data-weekly-card="sales">—</strong><small>Nexo · Acumulado del mes</small></article><article><span>Recaudo de cartera</span><strong data-weekly-card="collection">—</strong><small>Capital aplicado</small></article><article><span>Pagos a proveedores</span><strong data-weekly-card="payments">—</strong><small>Mes al corte</small></article><article><span>Saldo en caja y bancos</span><strong data-weekly-card="treasury">—</strong><small>Saldo al corte</small></article></div>
    <nav class="weekly-jumps" aria-label="Secciones del reporte">${[['Providers','Proveedores'],['Treasury','Caja y bancos'],['Portfolio','Cartera'],['Motos','Motos'],['Electro','Electrodomésticos'],['External','Posventa y garantías'],['Goals','Metas']].map(([id,label])=>`<a href="#weeklyReport${id}">${label}</a>`).join('')}</nav>
    <div id="weeklyReportContent" aria-busy="false">${[['Providers','Proveedores','Pagos del mes y obligaciones al corte'],['Treasury','Caja y bancos','Saldos al cierre, sin sumarlos entre semanas'],['Portfolio','Cartera y recaudo','Cartera al iniciar el mes, recuperación y participación'],['Motos','Motos','Compras, ventas e inventario'],['Electro','Electrodomésticos','Compras, ventas e inventario'],['Adjustments','Devoluciones y reversos','Movimientos separados de las ventas y compras'],['External','Posventa y garantías (SIGA)','Información declarada para el corte'],['Declared','Cargueros, Tuk Tuk y financieras','Unidades declaradas, separadas de los movimientos automáticos'],['Goals','Metas y cumplimiento','Avance del mes y de cada semana registrada'],['Others','Otros inventarios','Repuestos, otros y artículos sin clasificación confirmada']].map(([id,title,note])=>`<section class="weekly-section" id="weeklyReport${id}"><header class="weekly-section-heading"><div><h2>${title}</h2><p>${note}</p></div>${['Motos','Electro'].includes(id)?`<label class="weekly-view-label">Detalle semanal<select data-sales-weekly="${id==='Motos'?'MOTO':'ELECTRO'}"><option value="VENTAS_UNIDADES"${id==='Motos'?' selected':''}>Unidades vendidas</option><option value="VENTAS_CON_IVA"${id==='Electro'?' selected':''}>Ventas con IVA</option><option value="VENTAS_SIN_IVA">Ventas sin IVA</option><option value="COMPRAS_UNIDADES">Unidades compradas</option><option value="COMPRAS_SIN_IVA">Compras sin IVA</option></select></label>`:''}</header>${['Motos','Electro'].includes(id)?`<div data-weekly-sales="${id==='Motos'?'MOTO':'ELECTRO'}"></div><h3 class="weekly-overview-title">Resumen por punto de venta</h3>`:''}<div data-weekly-section="${id}" class="weekly-section-results"><p class="weekly-placeholder">Los resultados aparecerán al consultar.</p></div></section>`).join('')}</div>`;
  const get=id=>document.querySelector('#weeklyReport'+id),form=get('Form'),editor=get('Editor'),config=get('Configuration');
  const companyId=()=>String(state.erpSession?.company?.id||'');
  const accountingSources=['ZEUS_PROVEEDORES','ZEUS_TESORERIA','ZEUS_CARTERA'];
  const mappingFields=['centros','cuentasCartera','gruposProveedor'];
  let report=null,nexoReport=null,company=null,version=0,controller=null,timer=null,busy=false,stale=true,saving=false,exporting=false,dirty=false,editorScope=null,loadedFilters=null;
  const params=()=>new URLSearchParams({mes:form.elements.mes.value,corte:form.elements.corte.value,domingos:String(form.elements.domingos.checked)});
  function message(text,error=false){get('Status').textContent=text;get('Status').dataset.error=String(error);}
  function saveMessage(text,error=false){get('SaveStatus').textContent=text;get('SaveStatus').dataset.error=String(error);}
  function buttons(){const off=busy||stale||!report||company!==companyId()||saving||exporting;get('Excel').disabled=off||dirty;get('Print').disabled=off||dirty;get('Edit').disabled=off;get('Edit').hidden=!hasPermission('INFORMES.SEMANAL.EDITAR');get('Save').disabled=off||!dirty;get('Content').setAttribute('aria-busy',String(busy));form.querySelectorAll('input,button').forEach(node=>node.disabled=saving||dirty);config.querySelectorAll('input,select,button').forEach(node=>{if(node!==get('Save'))node.disabled=saving||busy||stale;});}
  function invalidate(){clearTimeout(timer);controller?.abort();version++;busy=false;stale=true;buttons();}
  function dates(changedMonth=false){const month=form.elements.mes.value;if(!/^\d{4}-\d{2}$/.test(month))return;const [year,m]=month.split('-').map(Number),last=new Date(Date.UTC(year,m,0)).toISOString().slice(0,10),first=month+'-01',today=new Date().toLocaleDateString('sv-SE',{timeZone:'America/Bogota'}),maximum=last<today?last:today;form.elements.mes.max=today.slice(0,7);form.elements.corte.min=first;form.elements.corte.max=maximum;if(changedMonth||form.elements.corte.value<first||form.elements.corte.value>maximum)form.elements.corte.value=first>maximum?'':maximum;}
  function changed(event){if(dirty||saving)return;if(event?.target.name==='mes')dates(true);invalidate();timer=setTimeout(()=>load(false),250);}
  function showModel(id,model){get(id).querySelector('[data-weekly-section]').innerHTML=table(model.columns,model.rows,{total:model.total});}
  function render(data,{waitingZeus=false,financeOnly=false}={}){
    const cards={sales:value(data,'VENTAS_CON_IVA',null,null),collection:value(data,'RECAUDO',null,null),payments:value(data,'PAGOS_PROVEEDOR',null,null),treasury:(()=>{const values=['CAJA','BANCOS'].map(k=>value(data,k,null,0));return values.every(numeric)?sum(values):null;})()};root.querySelectorAll('[data-weekly-card]').forEach(node=>node.textContent=waitingZeus&&node.dataset.weeklyCard!=='sales'?'Consultando…':amount(cards[node.dataset.weeklyCard]));get('Currency').textContent=`${data.moneda||'Moneda local'} · Importes completos, sin división por miles`;
    get('Sources').innerHTML=(data.fuentes||[]).map(source=>{const hasCapture=(source.origen==='POSVENTA'||source.origen==='SIGA')&&(data.capturas||[]).some(row=>(source.origen==='SIGA'?row.indicador==='GARANTIAS':['REPUESTOS_SIN_IVA','ACEITES_SIN_IVA','MANO_OBRA'].includes(row.indicador))&&numeric(row.valor));const label=waitingZeus&&accountingSources.includes(source.origen)?'Consultando…':hasCapture?'Declarado':source.disponible?'Disponible':'Pendiente';return `<span class="weekly-source ${source.disponible||hasCapture?'is-ready':'is-pending'}" title="${esc(reportMessage(source.mensaje||''))}"><i aria-hidden="true"></i>${esc(sourceNames[source.origen]||source.origen)}<strong>${label}</strong></span>`;}).join('');
    const pendingCenters=[...new Set((data.filas||[]).filter(r=>['RECAUDO','CARTERA_INICIAL'].includes(r.indicador)&&r.puntoId==null&&r.dimension).map(r=>r.dimension))];
    const warnings=[...reportWarnings(data),...(data.fuentes||[]).filter(s=>!s.disponible&&s.mensaje).map(s=>reportMessage(s.mensaje)),...(pendingCenters.length?[`Centros de costo sin correspondencia con un punto de venta: ${pendingCenters.join(', ')}. Revisa Correspondencias contables en Metas y datos complementarios.`]:[])];get('Notices').hidden=!warnings.length;get('Notices').innerHTML=warnings.length?`<details><summary>${warnings.length===1?'Una observación sobre los datos':`${warnings.length} observaciones sobre los datos`}</summary><ul>${[...new Set(warnings)].map(note=>`<li>${esc(note)}</li>`).join('')}</ul></details>`:'';
    const financeSections=[['Providers',providerModel],['Treasury',treasuryModel],['Portfolio',portfolioModel]];
    for(const [id,build] of financeSections){
      if(waitingZeus)get(id).querySelector('[data-weekly-section]').innerHTML='<p class="weekly-placeholder">Consultando datos contables…</p>';
      else showModel(id,build(data));
    }
    showModel('Goals',goalsModel(data));
    if(!financeOnly){
      showModel('Motos',salesModel(data,'MOTO'));
      showModel('Electro',salesModel(data,'ELECTRO'));
      showModel('Adjustments',adjustmentsModel(data));
      showModel('External',declaredModel(data));
      showModel('Declared',declaredModel(data,'quantity'));
      showModel('Others',otherInventoryModel(data));
      root.querySelectorAll('[data-sales-weekly]').forEach(select=>{const model=salesWeekly(data,select.dataset.salesWeekly,select.value);root.querySelector(`[data-weekly-sales="${select.dataset.salesWeekly}"]`).innerHTML=table(model.columns,model.rows,{total:model.total});});
    }
    const monthName=new Date(data.mes+'-01T12:00:00Z').toLocaleDateString('es-CO',{month:'long',year:'numeric'});
    const hasAccounting=(data.fuentes||[]).some(source=>accountingSources.includes(source.origen)&&source.disponible);
    const status=waitingZeus?'Datos de Nexo disponibles. Consultando la contabilidad…':hasAccounting?`Actualizado ${new Date().toLocaleTimeString('es-CO',{timeZone:'America/Bogota',hour:'2-digit',minute:'2-digit'})}`:'Datos de Nexo disponibles. Revisa las observaciones contables.';
    message(`${monthName} · Corte ${date(data.corte)} · ${(data.semanas||[]).length} semanas · ${status}`);
  }

  function combineReport(base,finance,financeError=''){
    const isAccounting=row=>accountingSources.includes(row.origen);
    const sources=finance?.fuentes?.filter(isAccounting)||accountingSources.map(origen=>({origen,disponible:false,mensaje:financeError}));
    return {
      ...base,...finance,
      filas:[...(base.filas||[]).filter(row=>!isAccounting(row)),...(finance?.filas||[]).filter(isAccounting)],
      fuentes:[...(base.fuentes||[]).filter(source=>!isAccounting(source)),...sources],
      proveedores:finance?.proveedores||[],
      advertencias:[...new Set([...(base.advertencias||[]),...(finance?.advertencias||[])])]
    };
  }

  function requestPart(id,filters,source,signal){
    return apiRequest(`/api/v1/companies/${id}/weekly-report?${filters}&fuente=${source}`,{cache:'no-store',signal});
  }

  async function load(manual=false,operationSnapshot=null){
    if(dirty||saving)return;
    invalidate();
    const id=companyId(),current=version;
    if(!id||!(manual?form.reportValidity():form.checkValidity()))return;
    company=id;
    busy=true;
    controller=new AbortController();
    const signal=controller.signal,filters=params().toString();
    const currentRequest=()=>current===version&&companyId()===id&&params().toString()===filters;
    buttons();
    message('Consultando las fuentes del reporte semanal…');

    const financeRequest=requestPart(id,filters,'zeus',signal).then(data=>({data}),error=>({error}));
    try{
      const operations=operationSnapshot||await requestPart(id,filters,'nexo',signal);
      if(!currentRequest())return;
      nexoReport=operations;
      report=combineReport(operations,null);
      loadedFilters=filters;
      stale=false;
      render(report,{waitingZeus:true});
      const finance=await financeRequest;
      if(!currentRequest())return;
      report=combineReport(operations,finance.data,finance.error?'No se pudieron cargar los datos contables. Pulsa Consultar para intentarlo de nuevo.':'');
      loadedFilters=filters;
      stale=false;
      render(report,{financeOnly:report.version===operations.version});
      if(!editor.hidden)openEditor();
    }catch(error){
      if(currentRequest()&&error.name!=='AbortError'){
        controller.abort();
        stale=true;
        message(error.message,true);
      }
    }finally{
      if(current===version){busy=false;buttons();}
    }
  }
  const options=(items,selected)=>items.map(([value,label])=>`<option value="${esc(value)}"${String(value)===String(selected??'')?' selected':''}>${esc(label)}</option>`).join('');
  const pointOptions=selected=>options([['','Empresa consolidada'],...(report?.puntos||[]).map(p=>[p.id,[p.codigo,p.nombre].filter(Boolean).join(' · ')])],selected);
  function configRow(kind,row={}){
    const catalog=kind==='metas'?targets:captures,label=catalog[row.indicador]?.[0]||'',body=kind==='metas'?get('GoalRows'):get('CaptureRows'),tr=document.createElement('tr');tr.dataset.configKind=kind;
    const weeks=kind==='metas'?Array.from({length:report.semanasDelMes||6},(_,i)=>[i+1,`Semana ${i+1}`]):(report.semanas||[]).map(w=>[w.numero,`${weekLabel(w)} · ${date(w.desde)}–${date(w.hasta)}`]);if(row.semana>0&&!weeks.some(([key])=>Number(key)===Number(row.semana)))weeks.push([row.semana,`Semana ${row.semana}`]);
    tr.innerHTML=`<td><select data-field="indicador" aria-label="Indicador">${options(Object.entries(catalog).map(([key,item])=>[key,item[0]]),row.indicador||Object.keys(catalog)[0])}</select></td><td><select data-field="puntoId" aria-label="Punto o alcance">${pointOptions(row.puntoId)}</select></td><td><select data-field="semana" aria-label="Período">${options([[0,kind==='metas'?'Mes completo':'Acumulado al corte'],...weeks],row.semana??0)}</select></td><td><input type="text" inputmode="decimal" autocomplete="off" data-field="valor" data-weekly-money aria-label="${esc(kind==='metas'?'Meta':'Valor')} ${esc(label)}" placeholder="Pendiente" value="${numeric(row.valor)?amount(row.valor):''}"></td><td><button type="button" class="weekly-remove" data-remove-config aria-label="Quitar ${kind==='metas'?'meta':'dato'}">Quitar</button></td>`;body.append(tr);return tr;
  }
  function mappingRow(kind,row={}){const tr=document.createElement('tr');tr.dataset.mappingKind=kind;const key=kind==='centros'?'codigo':kind==='cuentasCartera'?'prefijo':'nit';tr.innerHTML=`<td><input type="text" data-field="${key}" maxlength="${kind==='gruposProveedor'?25:16}" aria-label="${kind==='centros'?'Centro de costo':kind==='cuentasCartera'?'Cuenta o prefijo':'NIT del proveedor'}" value="${esc(row[key]||'')}"></td><td><select data-field="${kind==='centros'?'puntoId':'grupo'}" aria-label="${kind==='centros'?'Punto de venta':'Grupo'}">${kind==='centros'?options([['','Selecciona un punto'],...(report.puntos||[]).map(p=>[p.id,[p.codigo,p.nombre].join(' · ')])],row.puntoId):options([['','Selecciona un grupo'],...Object.entries(groups)],row.grupo)}</select></td><td><button type="button" class="weekly-remove" data-remove-config aria-label="Quitar correspondencia">Quitar</button></td>`;config.querySelector(`[data-mapping-rows="${kind}"]`).append(tr);return tr;}
  function openEditor(){if(!report||stale||!hasPermission('INFORMES.SEMANAL.EDITAR'))return;editor.hidden=false;if(dirty)return;get('EditScope').textContent=`${report.mes} · Corte ${date(report.corte)} · ${report.domingos?'Con domingos':'Lunes a sábado'} · ${report.moneda||'Moneda local'}`;get('GoalRows').replaceChildren();get('CaptureRows').replaceChildren();for(const kind of ['centros','cuentasCartera','gruposProveedor'])config.querySelector(`[data-mapping-rows="${kind}"]`).replaceChildren();for(const row of report.metas||[])configRow('metas',row);for(const row of report.capturas||[])configRow('capturas',row);if(!(report.capturas||[]).length)for(const key of captureMoney)configRow('capturas',{indicador:key,semana:0});for(const kind of ['centros','cuentasCartera','gruposProveedor'])for(const row of report[kind]||[])mappingRow(kind,row);editorScope={company:companyId(),mes:report.mes,corte:report.corte,domingos:report.domingos,version:report.version};saveMessage('Sin cambios pendientes.');buttons();}
  function markDirty(){dirty=true;saveMessage('Hay cambios sin guardar. Guarda o descarta antes de cambiar el período.');buttons();}
  function configuration(){
    const result={...editorScope};delete result.company;result.metas=[];result.capturas=[];for(const kind of ['centros','cuentasCartera','gruposProveedor'])result[kind]=[];
    for(const row of config.querySelectorAll('[data-config-kind]')){const getField=name=>row.querySelector(`[data-field="${name}"]`).value,raw=getField('valor').trim();if(!raw)continue;const valor=Number(raw.replace(/\./g,'').replace(',','.'));if(!Number.isFinite(valor)||valor<0)throw new Error('Los valores deben ser números iguales o mayores a cero.');const indicador=getField('indicador'),kind=row.dataset.configKind,type=(kind==='metas'?targets:captures)[indicador]?.[1];if(type==='quantity'&&!Number.isInteger(valor))throw new Error('Las metas y capturas de unidades deben ser números enteros.');result[kind].push({indicador,puntoId:getField('puntoId')?Number(getField('puntoId')):null,semana:Number(getField('semana')),valor});}
    for(const kind of ['metas','capturas']){const keys=new Set();for(const row of result[kind]){const key=[row.indicador,row.puntoId,row.semana].join('|');if(keys.has(key))throw new Error('Hay filas repetidas para el mismo indicador, punto y período.');keys.add(key);}const scopes=new Map();for(const row of result[kind]){const key=[row.indicador,row.semana].join('|'),scope=row.puntoId==null?'EMPRESA':'PUNTOS';if(scopes.has(key)&&scopes.get(key)!==scope)throw new Error('Para un indicador y período escoge empresa consolidada o puntos de venta.');scopes.set(key,scope);}}
    for(const row of config.querySelectorAll('[data-mapping-kind]')){const kind=row.dataset.mappingKind,fields=[...row.querySelectorAll('[data-field]')],entry=Object.fromEntries(fields.map(field=>[field.dataset.field,field.value.trim()]));if(Object.values(entry).every(v=>!v))continue;if(Object.values(entry).some(v=>!v))throw new Error('Completa las correspondencias contables o quita las filas incompletas.');if(kind==='centros')entry.puntoId=Number(entry.puntoId);result[kind].push(entry);}
    return result;
  }
  async function save(event){
    event.preventDefault();
    if(!dirty||busy||saving||!report||company!==companyId()||stale||!hasPermission('INFORMES.SEMANAL.EDITAR'))return;
    if(params().toString()!==loadedFilters||editorScope?.company!==companyId()||editorScope?.version!==report.version||editorScope?.mes!==report.mes||editorScope?.corte!==report.corte||editorScope?.domingos!==report.domingos){
      saveMessage('El reporte cambió. Descarta estos cambios y consulta el corte de nuevo antes de guardar.',true);
      return;
    }
    let body;
    try{body=configuration();}catch(error){saveMessage(error.message,true);return;}
    const id=companyId(),current=version,filters=loadedFilters;
    const mappingsChanged=mappingFields.some(field=>JSON.stringify(body[field])!==JSON.stringify(report[field]||[]));
    saving=true;
    buttons();
    saveMessage('Guardando metas y datos complementarios…');
    try{
      const result=await apiRequest(`/api/v1/companies/${id}/weekly-report/configuration`,{method:'PUT',body:JSON.stringify(body)});
      if(companyId()!==id||current!==version)return;
      const saved={...body,version:result.version};
      dirty=false;
      saving=false;
      nexoReport={...nexoReport,...saved};
      if(mappingsChanged){
        await load(false,nexoReport);
      }else{
        report={...report,...saved};
        render(report);
        if(!editor.hidden)openEditor();
        buttons();
      }
      if(companyId()===id&&params().toString()===filters&&!dirty)saveMessage('Datos guardados.');
    }catch(error){
      if(companyId()===id&&current===version)saveMessage(error.message,true);
    }finally{
      if(current===version){saving=false;buttons();}
    }
  }
  form.addEventListener('change',changed);form.addEventListener('submit',event=>{event.preventDefault();void load(true);});config.addEventListener('submit',save);config.addEventListener('input',event=>{if(event.target.matches('[data-weekly-money]'))window.customerMoneyInput?.apply(event.target);markDirty();});config.addEventListener('change',markDirty);config.addEventListener('keydown',event=>{if(event.target.matches('[data-weekly-money]'))window.customerMoneyInput?.erase(event.target,event);});
  root.addEventListener('change',event=>{if(event.target.matches('[data-sales-weekly]')&&report&&!stale){const group=event.target.dataset.salesWeekly,model=salesWeekly(report,group,event.target.value);root.querySelector(`[data-weekly-sales="${group}"]`).innerHTML=table(model.columns,model.rows,{total:model.total});}});
  config.addEventListener('click',event=>{const add=event.target.closest('[data-add-config]'),mapping=event.target.closest('[data-add-mapping]'),remove=event.target.closest('[data-remove-config]'),tab=event.target.closest('[data-editor-tab]');if(add){const row=configRow(add.dataset.addConfig);row.querySelector('select').focus();markDirty();}if(mapping){const row=mappingRow(mapping.dataset.addMapping);row.querySelector('input').focus();markDirty();}if(remove){remove.closest('tr').remove();markDirty();}if(tab){config.querySelectorAll('[data-editor-tab]').forEach(node=>node.setAttribute('aria-selected',String(node===tab)));for(const [key,id] of [['goals','GoalsEditor'],['captures','CapturesEditor'],['mappings','MappingsEditor']])get(id).hidden=key!==tab.dataset.editorTab;}});
  get('Edit').addEventListener('click',()=>{openEditor();editor.scrollIntoView({block:'start',behavior:'smooth'});});get('CloseEditor').addEventListener('click',()=>{editor.hidden=true;if(dirty)message('Hay datos sin guardar. Abre “Metas y datos complementarios” para guardar o descartar.');});get('Discard').addEventListener('click',()=>{dirty=false;openEditor();buttons();});
  function reset(){invalidate();report=null;nexoReport=null;company=null;saving=false;exporting=false;dirty=false;editorScope=null;loadedFilters=null;editor.hidden=true;form.reset();const today=new Date().toLocaleDateString('sv-SE',{timeZone:'America/Bogota'});form.elements.mes.value=today.slice(0,7);form.elements.corte.value=today;dates();root.querySelectorAll('[data-weekly-card]').forEach(node=>node.textContent='—');root.querySelectorAll('[data-weekly-section]').forEach(node=>node.innerHTML='<p class="weekly-placeholder">Los resultados aparecerán al consultar.</p>');root.querySelectorAll('[data-weekly-sales]').forEach(node=>node.replaceChildren());get('Sources').replaceChildren();get('Notices').hidden=true;get('Currency').textContent='Importes completos · Sin división por miles';message('Selecciona un mes para consultar.');buttons();}
  function show(){if(!hasPermission('INFORMES.SEMANAL.CONSULTAR'))return;hideWorkspaces();root.hidden=false;nav.classList.add('active');document.querySelector('.breadcrumb span').textContent='Informes';elements.breadcrumbCurrent.textContent='Reporte semanal';if(company!==companyId())reset();if(!report||stale)void load(false);else buttons();}
  nav.addEventListener('click',show);window.resetWeeklyReport=()=>{if(company!==companyId())reset();else if(!dirty){invalidate();if(!root.hidden)void load(false);}};window.closeWeeklyReportLookups=()=>{};
  function context(){return {name:state.erpSession?.company?.name||document.querySelector('#companyName')?.textContent||'',nit:state.erpSession?.company?.nit||document.querySelector('#companyNit')?.textContent||'',generatedAt:new Date().toISOString()};}
  async function exportReport(kind){if(!report||stale||busy||exporting||saving||company!==companyId())return;const id=companyId(),current=version,data=report,scope=context();exporting=true;buttons();message('Preparando el reporte completo…');try{if(kind==='excel'){const blob=await workbook(data,scope);if(current!==version||id!==companyId())return;download(`reporte-semanal-${data.mes}-corte-${data.corte}.xlsx`,blob,'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet');}else{const frame=document.createElement('iframe');frame.title='Impresión del reporte semanal';frame.style.cssText='position:fixed;width:1px;height:1px;right:0;bottom:0;border:0';frame.onload=()=>{frame.contentWindow.addEventListener('afterprint',()=>frame.remove(),{once:true});frame.contentWindow.focus();frame.contentWindow.print();setTimeout(()=>frame.remove(),90000);};frame.srcdoc=printHtml(data,scope);document.body.append(frame);}if(current===version)message('Reporte completo preparado con los datos guardados del corte.');}catch(error){if(current===version)message(error.message,true);}finally{if(id===companyId()){exporting=false;buttons();}}}
  get('Excel').addEventListener('click',()=>exportReport('excel'));get('Print').addEventListener('click',()=>exportReport('print'));reset();
})();
