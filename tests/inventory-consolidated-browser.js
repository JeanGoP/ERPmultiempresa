const assert=require('node:assert/strict'),fs=require('node:fs'),path=require('node:path');
const {chromium}=require('playwright');
(async()=>{
  const base=path.resolve(__dirname,'..'),output=path.join(base,'tmp','inventory-consolidated-qa');fs.mkdirSync(output,{recursive:true});
  const browser=await chromium.launch({headless:true,channel:'chrome'});
  try{
    const page=await browser.newPage({viewport:{width:1440,height:1000}});
    await page.setContent(fs.readFileSync(path.join(base,'public/index.html'),'utf8').replace(/<script[\s\S]*?<\/script>/g,'').replace(/<link[^>]*>/g,''));
    for(const file of ['styles.css','navigation.css','accounting-reports.css','cash-report.css','inventory-consolidated.css'])await page.addStyleTag({path:path.join(base,'public',file)});
    await page.addScriptTag({path:path.join(base,'public/app.js')});
    await page.evaluate(()=>{
      state.runtimeMode='api';state.erpSession={api:true,superAdmin:true,company:{id:3,name:'MOTOCENTRO SA',nit:'900060537-4'}};
      state.apiContext={masterData:{articles:[],brands:[{id:7,nombre:'SUZUKI',activa:true}],units:[{id:1,code:'UND',name:'Unidad'}],warehouses:[],branches:[],mappings:[],clients:[],suppliers:[]}};
      document.querySelector('#companyName').textContent='MOTOCENTRO SA';document.querySelector('#companyNit').textContent='900060537-4';document.querySelector('#loginView').hidden=true;document.querySelector('#erpShell').hidden=false;
      window.calls=[];window.pending=[];window.slow=false;window.downloads=0;
      const all=Array.from({length:61},(_,i)=>({bodegaId:i<30?11:12,bodegaCodigo:i<30?'01':'03',bodega:i<30?'MONTELÍBANO':'CAUCASIA',articuloId:i+1,referencia:String(i+1).padStart(7,'0'),tipoInventario:i<20?'MOTO':i<40?'ELECTRO':'SIN_CLASIFICAR',marca:i<40?'SUZUKI':'Sin marca',producto:i<20?'MOTOCICLETA DR150':i<40?'NEVERA DE PRUEBA':'Artículo por clasificar',proveedorId:123,proveedorNit:'00123456',proveedor:'Proveedor de prueba',estadoOrigen:'IDENTIFICADO',existencia:2,valor:10000000.12}));
      apiRequest=async url=>{
        calls.push(url);const params=new URL(url,'http://test').searchParams;
        if(url.endsWith('/inventory/warehouse-catalog'))return {estado:'DISPONIBLE',items:[
          {bodegaId:11,sucursalId:1,codigo:'01',nombre:'MONTELÍBANO',activa:true},
          {bodegaId:12,sucursalId:2,codigo:'03',nombre:'CAUCASIA',activa:true},
          {bodegaId:null,codigo:'10',nombre:'MONTELÍBANO SIN VÍNCULO',activa:true},
          {bodegaId:13,sucursalId:1,codigo:'11',nombre:'MONTELÍBANO INACTIVA',activa:false},
          {bodegaId:14,codigo:'12',nombre:'MONTELÍBANO SIN SUCURSAL',activa:true}
        ]};
        if(url.includes('/lookups/')){const kind=url.split('/lookups/')[1].split('?')[0];return {items:kind==='marca'?[{valor:'7',codigo:'',nombre:'SUZUKI'}]:[{valor:'123',codigo:'00123456',nombre:'Proveedor de prueba'}]};}
        if(url.includes('/master-data/articles'))return [];
        const rows=all.filter(r=>(!params.get('bodega')||r.bodegaId===Number(params.get('bodega')))&&(!params.get('tipo')||r.tipoInventario===params.get('tipo'))&&(!params.get('marca')||r.marca==='SUZUKI')&&(!params.get('q')||r.producto.toLowerCase().includes(params.get('q').toLowerCase())));
        const bodegas=[11,12].map(id=>{const rr=rows.filter(r=>r.bodegaId===id);return {bodegaId:id,codigo:id===11?'01':'03',nombre:id===11?'MONTELÍBANO':'CAUCASIA',existencia:rr.length*2,valor:rr.reduce((n,r)=>n+r.valor,0),referencias:rr.length};}).filter(r=>r.referencias);
        const pagina=Number(params.get('pagina')||1),data={generadoEnUtc:'2026-12-01T17:00:00Z',resumen:{referencias:rows.length,bodegas:bodegas.length,existencia:rows.length*2,valor:rows.reduce((n,r)=>n+r.valor,0),filas:rows.length},calidad:{sinTipo:21,sinMarca:21,origenPorRevisar:0},bodegas,filas:params.has('exportar')?rows:rows.slice((pagina-1)*50,pagina*50),pagina,tamanoPagina:50,totalPaginas:Math.max(1,Math.ceil(rows.length/50))};
        if(slow)return new Promise(resolve=>pending.push(()=>resolve(data)));return data;
      };
      download=(name,blob)=>{window.saved={name,blob};downloads++;};window.kardexExcel={workbook:model=>(window.savedModel=model,new Blob(['excel']))};
    });
    for(const file of ['accounting-report-lookups.js','inventory-consolidated.js'])await page.addScriptTag({path:path.join(base,'public',file)});
    await page.evaluate(()=>document.querySelector('#inventoryConsolidatedNav').click());await page.waitForFunction(()=>!document.querySelector('#inventoryConsolidatedExcel').disabled);
    assert.equal(await page.locator('#inventoryConsolidatedRows tr').count(),50);assert.equal(await page.locator('#inventoryConsolidatedWarehouses tr').count(),2);
    await page.click('#inventoryConsolidatedNext');await page.waitForFunction(()=>document.querySelector('#inventoryConsolidatedPage').textContent.includes('Página 2'));assert.equal(await page.locator('#inventoryConsolidatedRows tr').count(),11);
    await page.click('#inventoryConsolidatedExcel');await page.waitForFunction(()=>window.savedModel);assert.equal(await page.evaluate(()=>savedModel.rows.length),61);
    await page.evaluate(()=>{const create=document.createElement.bind(document);document.createElement=(name,...args)=>{const node=create(name,...args);if(name==='iframe')node.addEventListener('load',()=>{node.contentWindow.print=()=>{window.printedRows=node.contentDocument.querySelector('table:last-of-type tbody').children.length;};},{once:true});return node;};});
    await page.click('#inventoryConsolidatedPrint');await page.waitForFunction(()=>window.printedRows===61);await page.evaluate(()=>document.querySelector('iframe[title="Impresión de inventario consolidado"]').remove());
    const warehouse=page.locator('#inventoryConsolidatedWarehouseSearch');await warehouse.fill('montelibano');assert.equal(await page.locator('#inventoryConsolidatedExcel').isDisabled(),true);
    await page.waitForFunction(()=>document.querySelectorAll('#inventoryConsolidatedWarehouseResults [role="option"]').length===1);await warehouse.press('ArrowDown');await warehouse.press('Enter');await page.waitForFunction(()=>!document.querySelector('#inventoryConsolidatedExcel').disabled);
    assert.equal(await page.locator('#inventoryConsolidatedRows tr').count(),30);assert.equal(await page.evaluate(()=>calls.at(-1).includes('bodega=11')),true);
    await page.selectOption('#inventoryConsolidatedForm select[name="tipo"]','MOTO');await page.waitForFunction(()=>document.querySelector('#inventoryConsolidatedRows').children.length===20);
    const supplier=page.locator('#inventoryConsolidatedSupplierSearch');await supplier.fill('proveedor');await page.waitForFunction(()=>document.querySelectorAll('#inventoryConsolidatedSupplierResults [role="option"]').length===1);await page.locator('#inventoryConsolidatedSupplierResults [role="option"]').click();await page.waitForFunction(()=>!document.querySelector('#inventoryConsolidatedExcel').disabled);
    await page.click('#inventoryConsolidatedExcel');await page.waitForFunction(()=>savedModel.rows.length===20);assert.equal(await page.evaluate(()=>calls.at(-1).includes('proveedor=123')),true);assert.match(await page.evaluate(()=>savedModel.contextRows[3]),/00123456/);
    // No sustituir la tabla ni filtrar con el texto de un selector sin una coincidencia elegida.
    await page.evaluate(()=>{window.retained=document.querySelector('#inventoryConsolidatedRows tr');window.reportCalls=calls.filter(u=>u.includes('/consolidated?')).length;});await warehouse.fill('inexistente');await page.waitForTimeout(400);
    assert.equal(await page.evaluate(()=>retained===document.querySelector('#inventoryConsolidatedRows tr')),true);assert.equal(await page.evaluate(()=>calls.filter(u=>u.includes('/consolidated?')).length===reportCalls),true);
    await page.click('#inventoryConsolidatedForm button[type="reset"]');await page.waitForFunction(()=>!document.querySelector('#inventoryConsolidatedExcel').disabled);assert.equal(await warehouse.inputValue(),'');assert.equal(await supplier.inputValue(),'');
    const search=page.locator('#inventoryConsolidatedForm input[name="q"]');await page.evaluate(()=>window.slow=true);await search.fill('moto');await page.waitForFunction(()=>pending.length===1);await search.fill('nevera');await page.waitForFunction(()=>pending.length===2);await page.evaluate(()=>pending[1]());await page.waitForFunction(()=>!document.querySelector('#inventoryConsolidatedExcel').disabled);await page.evaluate(()=>pending[0]());assert.match(await page.locator('#inventoryConsolidatedRows').textContent(),/NEVERA/);assert.doesNotMatch(await page.locator('#inventoryConsolidatedRows').textContent(),/DR150/);
    // Una exportación que termina después de cambiar filtros queda descartada.
    await page.click('#inventoryConsolidatedExcel');await page.waitForFunction(()=>pending.length===3);await search.fill('moto');await page.waitForFunction(()=>pending.length===4);await page.evaluate(()=>{pending[2]();pending[3]();window.slow=false;});await page.waitForFunction(()=>!document.querySelector('#inventoryConsolidatedExcel').disabled);assert.equal(await page.evaluate(()=>downloads),2);
    await page.evaluate(()=>{document.querySelector('#inventoryConsolidatedForm input[name="q"]').blur();window.scrollTo({top:0,behavior:'instant'});});await page.screenshot({path:path.join(output,'desktop.png'),fullPage:true});
    assert.equal(await page.evaluate(()=>{const wrap=document.querySelector('#inventoryConsolidatedDetail .cash-report-table');return wrap.scrollWidth<=wrap.clientWidth;}),true,'Todas las columnas deben verse en escritorio');
    await page.setViewportSize({width:390,height:844});await page.waitForFunction(()=>getComputedStyle(document.querySelector('.sidebar')).visibility==='hidden');assert.equal(await page.evaluate(()=>document.querySelector('#inventoryConsolidatedModule').getBoundingClientRect().right<=innerWidth),true);await page.screenshot({path:path.join(output,'mobile.png'),fullPage:true});
    await page.evaluate(()=>{state.masterView='articles';openMasterForm({id:5,code:'DR150',description:'MOTO',type:'INVENTARIO',unitId:1,inventory:true,serial:true,inventoryFamily:'MOTO',brandId:7});});
    assert.equal(await page.locator('#masterRecordForm [name="inventoryFamily"]').inputValue(),'MOTO');assert.equal(await page.locator('#masterRecordForm [name="brandId"]').inputValue(),'7');await page.evaluate(()=>document.querySelector('#masterRecordDialog').close());
    await page.evaluate(()=>{state.erpSession.company={id:26};window.resetInventoryConsolidated();});assert.equal(await search.inputValue(),'');assert.equal(await page.locator('#inventoryConsolidatedExcel').isDisabled(),true);assert.doesNotMatch(await page.locator('#inventoryConsolidatedRows').textContent(),/DR150/);assert.equal(await page.evaluate(()=>calls.some(u=>u.includes('/accounting-reports/')||u.includes('/zeus/'))),false);
    console.log('Consolidado navegador: filtros dinámicos de Nexo por ID, páginas, impresión/Excel completos, sin parpadeo, respuestas obsoletas descartadas, empresa y campos del maestro correctos.');
  }finally{await browser.close();}
})().catch(error=>{console.error(error);process.exitCode=1;});
