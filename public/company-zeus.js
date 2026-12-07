/* Las credenciales solo viven en este formulario; nunca en storage ni en el listado. */
function companyZeusFields(form,record,token){
  const section=document.createElement('fieldset');section.className='company-zeus-fields wide';
  const legend=document.createElement('legend');legend.textContent='Conexiones SQL';section.append(legend);
  const enableLabel=document.createElement('label'),enable=document.createElement('input');enable.type='checkbox';enableLabel.append(enable,document.createTextNode(' Configurar conexiones'));section.append(enableLabel);
  const grid=document.createElement('div');grid.className='company-zeus-grid';section.append(grid);
  const inputs={};
  for(const [key,label,max,type] of [['servidor','Servidor SQL',150,'text'],['usuarioSql','Usuario SQL de conexión',128,'text'],['baseDatos','Base de datos contable',128,'text'],['baseDatosInventario','Base de datos de inventario (opcional)',128,'text'],['password','Contraseña SQL',1024,'password'],['usuarioContable','Usuario contable',20,'text']]){
    const wrap=document.createElement('label'),caption=document.createElement('span'),input=document.createElement('input');caption.textContent=label;input.type=type;input.maxLength=max;input.autocomplete=type==='password'?'new-password':'off';wrap.append(caption,input);grid.append(wrap);inputs[key]=input;
  }
  const help=document.createElement('p');help.textContent='Ambas bases usan el mismo servidor y las mismas credenciales SQL.';section.append(help);
  const trustLabel=document.createElement('label'),trust=document.createElement('input');trust.type='checkbox';trustLabel.append(trust,document.createTextNode(' Confiar en el certificado SQL del servidor'));grid.append(trustLabel);
  const actions=document.createElement('div');actions.className='saved-detail-actions';
  const testButton=label=>{const button=document.createElement('button');button.type='button';button.className='button secondary';button.textContent=label;actions.append(button);return button;};
  const testAccounting=testButton('Probar contabilidad'),testInventory=testButton('Probar inventario');
  const message=document.createElement('p');message.className='wide';message.setAttribute('role','status');section.append(actions,message);form.append(section);
  let loaded=!record,configured=false,dirty=false,version=0,versionConfiguracion=0,testing=false;
  const current=()=>token===apiToken()&&state.erpSession?.superAdmin&&form.isConnected;
  function update(){
    grid.hidden=help.hidden=actions.hidden=!enable.checked;
    const controlsDisabled=!enable.checked||!loaded||testing;
    enable.disabled=!loaded||configured||testing;
    for(const [key,input] of Object.entries(inputs)){
      input.disabled=controlsDisabled;input.required=enable.checked&&key!=='password'&&key!=='baseDatosInventario';
    }
    trust.disabled=testAccounting.disabled=controlsDisabled;
    testInventory.disabled=controlsDisabled||!inputs.baseDatosInventario.value.trim();
  }
  enable.onchange=()=>{dirty=true;update();};section.addEventListener('input',()=>{dirty=true;message.textContent='';update();});update();
  function payload(){return {servidor:inputs.servidor.value.trim(),baseDatos:inputs.baseDatos.value.trim(),baseDatosInventario:inputs.baseDatosInventario.value.trim(),usuarioSql:inputs.usuarioSql.value.trim(),password:inputs.password.value||null,usuarioContable:inputs.usuarioContable.value.trim(),confiarCertificado:trust.checked,version,versionConfiguracion};}
  async function testConnection(inventory){
    if((inventory?testInventory:testAccounting).disabled||!current())return;
    const data=payload();
    testing=true;update();message.textContent=inventory?'Comprobando conexión de inventario…':'Comprobando conexión contable…';
    try{
      const result=await apiRequest(`/api/v1/admin/companies/${record?.id||0}/zeus-connection/test${inventory?'?destino=inventario':''}`,{method:'POST',body:JSON.stringify(data)});
      if(!current())return;
      if(inventory){
        if(!result.conectado||result.baseDatos?.toLowerCase()!==data.baseDatosInventario.toLowerCase()){
          message.textContent='No se pudo confirmar la conexión a la base de inventario indicada.';
        }else{
          const catalogStatus=result.catalogoDisponible
            ?`Conexión de inventario correcta a ${result.baseDatos}. Acceso de lectura a Articulo confirmado.`
            :`Conexión correcta a ${result.baseDatos}. Revisa que exista Articulo y que el usuario SQL tenga permiso de lectura.`;
          const receiptStatus=result.entradaMercanciaDisponible===true
            ?' Permiso de ejecución del procedimiento de entrada de mercancía confirmado.'
            :result.entradaMercanciaDisponible===false
              ?' Para registrar entradas, revisa que exista el procedimiento de entrada de mercancía y que el usuario SQL tenga permiso para ejecutarlo.'
              :'';
          const articleStatus=result.altaArticuloDisponible===true
            ?' Permiso de ejecución del procedimiento de alta de artículos confirmado.'
            :result.altaArticuloDisponible===false
              ?' Para crear artículos, revisa que exista el procedimiento de alta y que el usuario SQL tenga permiso para ejecutarlo.'
              :'';
          message.textContent=catalogStatus+receiptStatus+articleStatus;
        }
      }else{
        message.textContent=result.contratoDisponible?`Conexión contable correcta a ${result.baseDatos}. No se contabilizó nada.`:`Conecta a ${result.baseDatos}, pero faltan objetos o permisos para la integración contable.`;
      }
    }
    catch(e){if(current())message.textContent=e.message;}finally{testing=false;if(current())update();}
  }
  testAccounting.onclick=()=>testConnection(false);
  testInventory.onclick=()=>testConnection(true);
  if(record){
    message.textContent='Consultando la configuración de conexiones…';
    apiRequest(`/api/v1/admin/companies/${record.id}/zeus-connection`).then(data=>{
      if(!current())return;
      for(const key of ['servidor','baseDatos','baseDatosInventario','usuarioSql','usuarioContable'])inputs[key].value=data[key]||'';
      trust.checked=data.confiarCertificado;version=data.version;versionConfiguracion=data.versionConfiguracion;
      configured=enable.checked=data.origen!=='SIN_CONFIGURAR';loaded=true;
      inputs.password.placeholder=data.tienePassword?'Vacía para conservar la contraseña':'';
      message.textContent=data.origen==='SERVIDOR'?'Conexión actual del servidor. Al guardar cambios se administrará desde aquí.':data.origen==='PENDIENTE_CREDENCIALES'?'Servidor, base y usuarios preparados. Escribe la contraseña SQL, prueba la conexión y guarda para activarla.':'';update();
    }).catch(e=>{if(current())message.textContent=e.message;});
  }
  return {read(){if(testing)throw new Error('Espera a que termine la prueba de conexión.');if(!enable.checked||!dirty)return null;if(!loaded)throw new Error('La configuración de conexiones todavía no está disponible.');return payload();},clear(){inputs.password.value='';}};
}
