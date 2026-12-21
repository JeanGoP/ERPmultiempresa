const MAX_FILE_SIZE = 25 * 1024 * 1024;
const state = { document: null, containerDocument: null, invoice: null, json: null, fields: [], headers: [], details: [], fileName: '', registrationMode: 'xml', manualLineSequence: 0, erpSession: null, pendingEmail: '', pendingName: '', pendingSuperAdmin: false, runtimeMode: 'api', masterView: 'suppliers', masterEditingArticleId: null, masterEditingSupplierId: null, inventoryView: 'stock', inventoryData: [], warehouseReceipts: [], warehouseReceiptDetail: null, warehouseIssues: [], warehouseIssuesDemoInitialized: false, advancedView: 'landed', advancedData: [], securityView: 'users', securityData: null, securityEditingUserId: null, securityEditingRoleId: null, securityPasswordUserId: null, apiContext: null, accessInitialized: false, purchaseWorkflow: null, manualWorkflow: null, manualDraft: null, savedPurchaseDocuments: [], savedPurchaseDetail: null, accountsPayable: null };
const $ = (selector) => document.querySelector(selector);
const elements = {
  fileInput: $('#fileInput'), dropZone: $('#dropZone'), browseButton: $('#browseButton'),
  xmlInput: $('#xmlInput'), analyzeButton: $('#analyzeButton'), exampleButton: $('#exampleButton'),
  inputStatus: $('#inputStatus'), results: $('#results'), errorBox: $('#errorBox'),
  documentTitle: $('#documentTitle'),
  invoicePanel: $('#invoicePanel'), xmlWorkspace: $('#xmlWorkspace'), manualWorkspace: $('#manualWorkspace'),
  manualForm: $('#manualForm'), manualLines: $('#manualLines'), manualGrandTotal: $('#manualGrandTotal'),
  manualResult: $('#manualResult'), manualWarehouse: $('#manualWarehouse'), warehouseField: $('#warehouseField'), manualPeriod:$('#manualPeriod'), manualPeriodField:$('#manualPeriodField'),
  manualPaymentCondition:$('#manualPaymentCondition'),manualCreditDays:$('#manualCreditDays'),manualCreditDaysField:$('#manualCreditDaysField'),
  manualDraftButton:$('#manualDraftButton'),manualPostButton:$('#manualPostButton'),
  manualWorkspaceTitle: $('#manualWorkspaceTitle'), manualWorkspaceSubtitle: $('#manualWorkspaceSubtitle'),
  manualTypePill: $('#manualTypePill'), manualFormStatus: $('#manualFormStatus'),
  loginView: $('#loginView'), loginForm: $('#loginForm'), loginEmail: $('#loginEmail'), loginPassword: $('#loginPassword'), loginError: $('#loginError'),
  erpShell: $('#erpShell'), companyDialog: $('#companyDialog'), companySwitcher: $('#companySwitcher'), companyAvatar: $('#companyAvatar'), companyName: $('#companyName'), companyNit: $('#companyNit'),
  userAvatar: $('#userAvatar'), userName: $('#userName'), userEmail: $('#userEmail'), logoutButton: $('#logoutButton'),
  breadcrumbCurrent: $('#breadcrumbCurrent'), moduleHeadingTitle: $('#moduleHeadingTitle'), topbarDate: $('#topbarDate'),
  purchaseModule: $('#purchaseModule'), masterDataModule: $('#masterDataModule'), inventoryModule: $('#inventoryModule'), inventoryNav: $('#inventoryNav'), inventoryStats: $('#inventoryStats'), inventoryTable: $('#inventoryTable'), inventorySearch: $('#inventorySearch'), inventoryWarehouse: $('#inventoryWarehouse'), inventoryIssueType: $('#inventoryIssueType'), inventoryIssueTypeField: $('#inventoryIssueTypeField'), inventoryDateFrom: $('#inventoryDateFrom'), inventoryDateTo: $('#inventoryDateTo'), inventoryDateFromField: $('#inventoryDateFromField'), inventoryDateToField: $('#inventoryDateToField'), inventoryNotice: $('#inventoryNotice'), inventoryOperationPanel: $('#inventoryOperationPanel'), inventoryStatus: $('#inventoryStatus'),
  savedPurchasesModule:$('#savedPurchasesModule'),savedPurchasesNav:$('#savedPurchasesNav'),savedPurchasesStats:$('#savedPurchasesStats'),savedPurchasesStatus:$('#savedPurchasesStatus'),savedPurchasesSearch:$('#savedPurchasesSearch'),savedPurchasesState:$('#savedPurchasesState'),savedPurchasesTable:$('#savedPurchasesTable'),savedPurchasesNotice:$('#savedPurchasesNotice'),savedPurchaseDetail:$('#savedPurchaseDetail'),refreshSavedPurchases:$('#refreshSavedPurchases'),
  accountsPayableModule:$('#accountsPayableModule'),accountsPayableNav:$('#accountsPayableNav'),accountsPayableStats:$('#accountsPayableStats'),accountsPayableStatus:$('#accountsPayableStatus'),accountsPayableSearch:$('#accountsPayableSearch'),accountsPayableSupplier:$('#accountsPayableSupplier'),accountsPayableState:$('#accountsPayableState'),accountsPayableFrom:$('#accountsPayableFrom'),accountsPayableTo:$('#accountsPayableTo'),accountsPayableTable:$('#accountsPayableTable'),accountsPayableNotice:$('#accountsPayableNotice'),refreshAccountsPayable:$('#refreshAccountsPayable'),accountingReportsModule:$('#accountingReportsModule'),
  advancedControlsModule:$('#advancedControlsModule'),controlsNav:$('#controlsNav'),advancedStats:$('#advancedStats'),advancedTable:$('#advancedTable'),advancedAction:$('#advancedAction'),advancedNotice:$('#advancedNotice'),advancedAudit:$('#advancedAudit'),advancedStatus:$('#advancedStatus'),advancedViewKicker:$('#advancedViewKicker'),advancedViewTitle:$('#advancedViewTitle'),advancedViewSubtitle:$('#advancedViewSubtitle'),
  securityModule:$('#securityModule'),securityAdminNav:$('#securityAdminNav'),securityStats:$('#securityStats'),securityStatus:$('#securityStatus'),securityTable:$('#securityTable'),securityNotice:$('#securityNotice'),securityViewKicker:$('#securityViewKicker'),securityViewTitle:$('#securityViewTitle'),securityViewSubtitle:$('#securityViewSubtitle'),addSecurityRecord:$('#addSecurityRecord'),
  securityUserDialog:$('#securityUserDialog'),securityUserForm:$('#securityUserForm'),securityUserIdentity:$('#securityUserIdentity'),securityUserRoles:$('#securityUserRoles'),securityUserError:$('#securityUserError'),
  securityRoleDialog:$('#securityRoleDialog'),securityRoleForm:$('#securityRoleForm'),securityRolePermissions:$('#securityRolePermissions'),securityRoleError:$('#securityRoleError'),
  securityPasswordDialog:$('#securityPasswordDialog'),securityPasswordForm:$('#securityPasswordForm'),securityPasswordError:$('#securityPasswordError'),
  masterStats: $('#masterStats'), masterViewTitle: $('#masterViewTitle'), masterViewSubtitle: $('#masterViewSubtitle'),
  masterTable: $('#masterTable'), masterClientPager: $('#masterClientPager'), masterSearch: $('#masterSearch'), masterCount: $('#masterCount'), masterNotice: $('#masterNotice'), addMasterRecord: $('#addMasterRecord'), importMasterArticles: $('#importMasterArticles'),
  masterRecordDialog: $('#masterRecordDialog'), masterRecordForm: $('#masterRecordForm'), masterFormFields: $('#masterFormFields'), masterFormError: $('#masterFormError'), masterDialogTitle: $('#masterDialogTitle'), masterDialogSubtitle: $('#masterDialogSubtitle'),
  superAdminCompanyPanel:$('#superAdminCompanyPanel'),companyCreateForm:$('#companyCreateForm'),companyCreateError:$('#companyCreateError'),companiesAdminNav:$('#companiesAdminNav')
};

const ACCESS = {
  purchases: ['COMPRAS.DOCUMENTO.CREAR'],
  services: ['COMPRAS.SERVICIO.CAUSAR'],
  receiving: ['COMPRAS.RECEPCION.REVISAR', 'COMPRAS.RECEPCION.CONTABILIZAR'],
  inventoryOps: ['INVENTARIO.TRASLADO.DESPACHAR', 'INVENTARIO.TRASLADO.RECIBIR', 'COMPRAS.DEVOLUCION.CONTABILIZAR', 'INVENTARIO.CONTEO.INICIAR', 'INVENTARIO.CONTEO.CAPTURAR', 'INVENTARIO.CONTEO.APROBAR', 'INVENTARIO.CONTEO.APLICAR'],
  inventoryAdmin: ['INVENTARIO.PERIODO.CERRAR', 'INVENTARIO.PERIODO.REABRIR', 'INVENTARIO.NEGATIVO.AUTORIZAR', 'INVENTARIO.AJUSTE.REVERSAR'],
  costs: ['COSTOS.DISTRIBUCION.APROBAR', 'COSTOS.DISTRIBUCION.APLICAR', 'COSTOS.DETERIORO.REGISTRAR', 'INVENTARIO.PERIODO.CERRAR', 'INVENTARIO.PERIODO.REABRIR', 'INVENTARIO.NEGATIVO.AUTORIZAR', 'INVENTARIO.AJUSTE.REVERSAR'],
  masters: ['MAESTROS.PROVEEDOR.ADMINISTRAR', 'MAESTROS.ARTICULO.ADMINISTRAR', 'MAESTROS.INVENTARIO.ADMINISTRAR', 'COMPRAS.HOMOLOGACION.ADMINISTRAR', 'SEGURIDAD.PERMISOS.ADMINISTRAR'],
  security: ['SEGURIDAD.PERMISOS.ADMINISTRAR']
};

const uiStorage = { session: 'nexo.erpSession.v1', apiToken: 'nexo.apiToken.v1' };

function readStoredJson(key) {
  try { return JSON.parse(localStorage.getItem(key) || 'null'); }
  catch { return null; }
}

function displayNameFromEmail(email) {
  return String(email || 'usuario').split('@')[0].split(/[._-]+/).filter(Boolean).map((part) => part.charAt(0).toUpperCase() + part.slice(1)).join(' ') || 'Usuario';
}

function initials(value) {
  return String(value || 'US').split(/\s+/).filter(Boolean).slice(0, 2).map((part) => part.charAt(0).toUpperCase()).join('') || 'US';
}

function openErpDialog(dialog) {
  if (!dialog) return;
  if (typeof dialog.showModal === 'function') dialog.showModal();
  else dialog.setAttribute('open', '');
}

function closeErpDialog(dialog) {
  if (!dialog) return;
  if (typeof dialog.close === 'function' && dialog.open) dialog.close();
  else dialog.removeAttribute('open');
}

function apiToken() { return sessionStorage.getItem(uiStorage.apiToken) || ''; }

async function apiRequest(path, options = {}) {
  // All receipt posting entry points share the same warehouse confirmation.
  if(options.method==='POST'&&/\/receipts\/\d+\/post$/.test(path)){
    const body=JSON.parse(options.body||'{}');
    const distribution=await chooseReceiptWarehouses(path.replace(/\/post$/,'/distribution'));
    body.bodegas=distribution.bodegas;body.sucursalId=distribution.sucursalId;
    options={...options,body:JSON.stringify(body)};
  }
  const headers = { Accept: 'application/json', ...(options.body ? { 'Content-Type': 'application/json' } : {}), ...(options.headers || {}) };
  if (apiToken()) headers.Authorization = `Bearer ${apiToken()}`;
  const response = await fetch(`/erp-api${path}`, { ...options, headers });
  const payload = await response.json().catch(() => null);
  const validationMessage=payload?.errors?Object.values(payload.errors).flat()[0]:null;
  if (!response.ok) { const error=new Error(accountingDisplayText(payload?.error || validationMessage || payload?.detail || payload?.title || `La API respondió ${response.status}.`));error.status=response.status;throw error; }
  if(options.method==='POST'&&/\/receipts\/\d+\/post$/.test(path)&&payload?.zeus) receiptZeusNotice(path,payload.zeus);
  if (['POST', 'PUT', 'DELETE'].includes(options.method)) {
    const companyPath = path.match(/^\/api\/v1\/companies\/(\d+)\/([^?]+)/);
    const saleCatalogWrites = [
      /^master-data\/(?:(?:articles|clients)(?:\/\d+)?|price-list)$/,
      /^(?:sales-invoices|sales-price-approvals\/\d+\/issue|inventory\/entries|supplier-documents\/\d+\/reverse)$/,
      /^(?:receipts\/\d+\/(?:post|transfer)|transfers\/\d+\/(?:dispatch|receive|complete|reverse))$/,
      /^(?:(?:supplier|sales)-returns\/\d+\/post|(?:physical-counts|landed-cost-distributions)\/\d+\/apply|inventory\/movements\/\d+\/reverse)$/
    ];
    if (companyPath && saleCatalogWrites.some(pattern => pattern.test(companyPath[2]))) {
      window.notifySaleCatalogChange?.(companyPath[1]);
    }
  }
  return payload;
}

let receiptZeusNoticeVersion=0;
function receiptZeusNotice(path,status){
  const version=++receiptZeusNoticeVersion,company=state.erpSession?.company.id;
  let notice=document.querySelector('#receiptZeusStatus');
  if(!notice){notice=document.createElement('div');notice.id='receiptZeusStatus';notice.className='workflow-notice';notice.setAttribute('role','status');elements.errorBox.after(notice);}
  const render=s=>{notice.textContent=accountingDisplayText(s.mensaje);notice.hidden=false;notice.dataset.estado=s.estado;};render(status);
  const statusPath=path.replace('/receipts/','/zeus/receipts/').replace(/\/post$/,'/status');
  let attempts=0;
  const poll=async()=>{
    if(version!==receiptZeusNoticeVersion)return;
    if(company!==state.erpSession?.company.id){notice.hidden=true;return;}
    try{const next=await apiRequest(statusPath);if(version!==receiptZeusNoticeVersion||company!==state.erpSession?.company.id)return;render(next);if(['PENDIENTE','ENVIANDO'].includes(next.estado)&&++attempts<20)setTimeout(poll,3000);}
    catch{if(version!==receiptZeusNoticeVersion||company!==state.erpSession?.company.id)return;notice.textContent='Entrada registrada en Nexo. Consulta el estado contable en Seguimiento antes de repetir la entrada.';}
  };
  if(['PENDIENTE','ENVIANDO'].includes(status.estado))setTimeout(poll,2000);
}

function renderCompanyOptions(companies) {
  const container = $('#companyOptions'); container.replaceChildren();
  companies.forEach((company) => {
    const id = company.empresaId; const name = company.razonSocial; const nit = company.nit; const companyInitials = initials(name);
    const button = document.createElement('button'); button.type = 'button'; button.className = 'company-option';
    Object.assign(button.dataset, { companyId: id, companyName: name, companyNit: `NIT ${nit}`, companyInitials, api: 'true', currency: company.monedaFuncional || 'COP' });
    const avatar = document.createElement('span'); avatar.textContent = companyInitials;
    const description = document.createElement('strong'); description.textContent = name; const small = document.createElement('small'); small.textContent = `NIT ${nit}`; description.append(small);
    const arrow = document.createElement('i'); arrow.textContent = '→'; button.append(avatar, description, arrow); container.append(button);
  });
}

function configureSuperAdminCompanyPanel(enabled,hasCompanies=true) {
  elements.superAdminCompanyPanel.hidden=!enabled||hasCompanies;
  elements.companyCreateError.hidden=true;
  document.querySelector('.dialog-footnote').textContent=enabled
    ? 'El superadministrador puede crear empresas y trabajar en cualquiera de ellas sin una asignación empresa-rol.'
    : 'Solo aparecen las empresas autorizadas para el usuario.';
  let empty=$('#companyEmptyState');
  if(!hasCompanies&&enabled){
    if(!empty){empty=document.createElement('p');empty.id='companyEmptyState';empty.className='company-empty';elements.superAdminCompanyPanel.before(empty);}
    empty.textContent='No hay empresas creadas. Completa el formulario para registrar la primera compañía.';
  } else empty?.remove();
}

function renderErpSession() {
  const session = state.erpSession;
  if (!session?.company) return;
  elements.companyAvatar.textContent = session.company.initials;
  elements.companyName.textContent = session.company.name;
  elements.companyNit.textContent = session.company.nit;
  elements.userName.textContent = session.name;
  elements.userEmail.textContent = session.email;
  elements.userAvatar.textContent = initials(session.name);
  elements.companySwitcher.disabled=!session.superAdmin;
  elements.companySwitcher.setAttribute('aria-label',session.superAdmin?'Cambiar empresa':'Empresa asignada');
  document.querySelectorAll('.company-option').forEach((option) => option.classList.toggle('active', option.dataset.companyId === String(session.company.id)));
}

function permissionCode(permission) { return String(permission?.codigo || permission?.Codigo || permission || '').toUpperCase(); }
function permissionCodes() { return state.apiContext?.permissionCodes || new Set((state.apiContext?.permissions || []).map(permissionCode)); }
function hasPermission(code) {
  if (state.runtimeMode !== 'api' || !state.erpSession?.api) return true;
  if (state.erpSession?.superAdmin) return true;
  if (!state.apiContext) return false;
  return permissionCodes().has(String(code).toUpperCase());
}
function hasAnyPermission(codes) { return codes.some(hasPermission); }
function canUseZeusWorkspace() {
  return hasAnyPermission(['SEGURIDAD.PERMISOS.ADMINISTRAR','COMPRAS.RECEPCION.CONTABILIZAR',
    'COMPRAS.DOCUMENTO.CREAR','MAESTROS.ARTICULO.ADMINISTRAR',
    'TESORERIA.EGRESO.CONTABILIZAR','VENTAS.FACTURA.CONTABILIZAR','TESORERIA.RECIBO.CONTABILIZAR',
    'INVENTARIO.TRASLADO.DESPACHAR','INVENTARIO.TRASLADO.RECIBIR']);
}
function canPurchaseMode(mode) {
  if (mode === 'services') return hasPermission('COMPRAS.DOCUMENTO.CREAR') && hasPermission('COMPRAS.SERVICIO.CAUSAR');
  return hasPermission('COMPRAS.DOCUMENTO.CREAR');
}
function canUseReceiving() { return hasAnyPermission(ACCESS.receiving); }
function canUseWarehouseHistory() { return hasPermission('SEGURIDAD.PERMISOS.ADMINISTRAR'); }
function canUseInventoryReports() { return hasAnyPermission([...ACCESS.purchases, ...ACCESS.inventoryOps, ...ACCESS.inventoryAdmin, ...ACCESS.costs, ...ACCESS.masters]); }
function canUseInventoryArticleCatalog() {
  return Boolean(state.erpSession?.api) && hasAnyPermission(['MAESTROS.ARTICULO.ADMINISTRAR', 'MAESTROS.INVENTARIO.ADMINISTRAR']);
}
function canUseInventoryOperations() { return hasAnyPermission(ACCESS.inventoryOps) || hasPermission('INVENTARIO.AJUSTE.REVERSAR'); }
function canUseSavedPurchases() { return hasPermission('COMPRAS.DOCUMENTO.CREAR'); }
function canUseAccountsPayable() { return hasPermission('COMPRAS.DOCUMENTO.CREAR'); }
function isMasterViewAllowed(view) {
  if (view === 'price-list') return Boolean(state.erpSession?.api) && hasPermission('MAESTROS.ARTICULO.ADMINISTRAR');
  const required = { branches:'SEGURIDAD.PERMISOS.ADMINISTRAR', clients:'MAESTROS.CLIENTE.ADMINISTRAR', suppliers: 'MAESTROS.PROVEEDOR.ADMINISTRAR', articles: 'MAESTROS.ARTICULO.ADMINISTRAR', brands: 'MAESTROS.ARTICULO.ADMINISTRAR', units: 'MAESTROS.INVENTARIO.ADMINISTRAR', warehouses: 'MAESTROS.INVENTARIO.ADMINISTRAR', mappings: 'COMPRAS.HOMOLOGACION.ADMINISTRAR' }[view];
  return Boolean(required && hasPermission(required));
}
function isInventoryViewAllowed(view) {
  if (view === 'receiving') return canUseReceiving();
  if (view === 'receipt-history' || view === 'receipt-issues') return canUseWarehouseHistory();
  if (view === 'operations') return canUseInventoryOperations();
  return canUseInventoryReports();
}
function firstAllowedInventoryView() {
  return ['receiving', 'receipt-issues', 'receipt-history', 'stock', 'kardex', 'serials', 'expiry', 'operations'].find(isInventoryViewAllowed) || null;
}
function hideWorkspaces() {
  window.closeInventoryArticleCatalog?.();
  window.accountingReportLookups?.closeAll();
  window.closeCollectionsReportLookups?.();
  window.closeBankReportLookups?.();
  window.closeInventoryConsolidatedLookups?.();
  window.closeCommercialStatisticsLookups?.();
  window.closeSalesProfitabilityLookups?.();
  window.closeWeeklyReportLookups?.();
  document.querySelector('#weeklyReportModule').hidden = true;
  document.querySelector('#weeklyReportNav')?.classList.remove('active');
  document.querySelector('#salesProfitabilityModule').hidden = true;
  document.querySelector('#salesProfitabilityNav')?.classList.remove('active');
  document.querySelector('#commercialStatisticsModule').hidden = true;
  document.querySelector('#commercialStatisticsNav')?.classList.remove('active');
  document.querySelector('#inventoryConsolidatedModule').hidden = true;
  document.querySelector('#inventoryConsolidatedNav')?.classList.remove('active');
  window.closeZeus?.();
  document.querySelector('#cashReportModule').hidden = true;
  document.querySelector('#cashReportNav')?.classList.remove('active');
  document.querySelector('#bankReportModule').hidden = true;
  document.querySelector('#bankReportNav')?.classList.remove('active');
  document.querySelector('#collectionsReportModule').hidden = true;
  document.querySelector('#collectionsReportNav')?.classList.remove('active');
  document.querySelector('#accountingReportsNav')?.classList.remove('active');
  document.querySelector('#homeDashboardModule').hidden = true;
  document.querySelector('#homeNav')?.classList.remove('active');
  elements.purchaseModule.hidden = true;
  elements.masterDataModule.hidden = true;
  elements.savedPurchasesModule.hidden = true;
  elements.accountsPayableModule.hidden = true;
  elements.accountingReportsModule.hidden = true;
  elements.inventoryModule.hidden = true;
  elements.advancedControlsModule.hidden = true;
  elements.securityModule.hidden = true;
}
function showNoAccess() {
  hideWorkspaces();
  document.querySelector('.breadcrumb span').textContent = 'Acceso';
  elements.breadcrumbCurrent.textContent = 'Sin módulos asignados';
  elements.purchaseModule.hidden = false;
  elements.moduleHeadingTitle.textContent = 'Sin permisos asignados';
  elements.xmlWorkspace.hidden = true;
  elements.manualWorkspace.hidden = true;
  elements.results.hidden = true;
  elements.manualResult.hidden = true;
}
function isCurrentWorkspaceAllowed() {
  if (!document.querySelector('#homeDashboardModule').hidden) return true;
  if(document.querySelector('#zeusModule')?.hidden===false) return canUseZeusWorkspace();
  if (!elements.purchaseModule.hidden) return canPurchaseMode(state.registrationMode);
  if (!elements.savedPurchasesModule.hidden) return canUseSavedPurchases();
  if (!elements.accountsPayableModule.hidden) return canUseAccountsPayable();
  if (!elements.accountingReportsModule.hidden) return hasPermission('CONTABILIDAD.INFORMES.CONSULTAR');
  if (!document.querySelector('#cashReportModule').hidden) return hasPermission('CONTABILIDAD.INFORMES.CONSULTAR');
  if (!document.querySelector('#bankReportModule').hidden) return hasPermission('CONTABILIDAD.INFORMES.CONSULTAR');
  if (!document.querySelector('#inventoryConsolidatedModule').hidden) return hasPermission('INVENTARIO.CONSOLIDADO.CONSULTAR');
  if (document.querySelector('#inventoryArticleCatalogModule')?.hidden === false) return canUseInventoryArticleCatalog();
  if (!document.querySelector('#commercialStatisticsModule').hidden) return hasPermission('INFORMES.COMPRAS_VENTAS.CONSULTAR');
  if (!document.querySelector('#salesProfitabilityModule').hidden) return hasPermission('INFORMES.VENTAS.CONSULTAR');
  if (!document.querySelector('#weeklyReportModule').hidden) return hasPermission('INFORMES.SEMANAL.CONSULTAR');
  if (!document.querySelector('#collectionsReportModule').hidden) return hasPermission('CONTABILIDAD.INFORMES.CONSULTAR');
  if (!elements.inventoryModule.hidden) return isInventoryViewAllowed(state.inventoryView);
  if (!elements.masterDataModule.hidden) return isMasterViewAllowed(state.masterView);
  if (!elements.advancedControlsModule.hidden) return hasAnyPermission(ACCESS.costs);
  if (!elements.securityModule.hidden) return hasPermission('SEGURIDAD.PERMISOS.ADMINISTRAR');
  return false;
}
function routeToDefaultWorkspace(force = false) {
  if (!force && state.accessInitialized && isCurrentWorkspaceAllowed()) return;
  showHomeDashboard();
  state.accessInitialized = true;
}
function showHomeDashboard() {
  hideWorkspaces();
  document.querySelector('#homeDashboardModule').hidden = false;
  document.querySelector('#homeNav')?.classList.add('active');
  document.querySelectorAll('.erp-nav .nav-subitem.active').forEach(x=>x.classList.remove('active'));
  document.querySelector('.breadcrumb span').textContent = 'Inicio';
  elements.breadcrumbCurrent.textContent = 'Tablero';
  window.loadHomeDashboard?.(true);
  window.scrollTo({top:0,behavior:'smooth'});
}
window.showHomeDashboard = showHomeDashboard;
function applyAccessControls() {
  const canPurchases = hasPermission('COMPRAS.DOCUMENTO.CREAR');
  const canServices = hasPermission('COMPRAS.SERVICIO.CAUSAR');
  const canReceiving = canUseReceiving();
  const canInventory = canReceiving || canUseWarehouseHistory() || canUseInventoryReports() || canUseInventoryOperations();
  const canCosts = hasAnyPermission(ACCESS.costs);
  const canMasters = hasAnyPermission(ACCESS.masters) || hasPermission('MAESTROS.CONCEPTO_VENTA.ADMINISTRAR') || hasPermission('MAESTROS.TIPO_CARTERA.ADMINISTRAR');
  const canSecurity = hasPermission('SEGURIDAD.PERMISOS.ADMINISTRAR');
  const setVisible = (selectorOrElement, visible) => {
    const element = typeof selectorOrElement === 'string' ? document.querySelector(selectorOrElement) : selectorOrElement;
    if (element) element.hidden = !visible;
  };

  setVisible('[data-nav-group="purchases"]', canPurchases || canServices || isMasterViewAllowed('suppliers') || isMasterViewAllowed('mappings'));
  setVisible('[data-nav-group="sales"]', Boolean(state.erpSession?.api)&&(hasPermission('VENTAS.FACTURA.CONTABILIZAR')||canSecurity||isMasterViewAllowed('clients')||isMasterViewAllowed('price-list')||hasPermission('MAESTROS.CONCEPTO_VENTA.ADMINISTRAR')||hasPermission('MAESTROS.TIPO_CARTERA.ADMINISTRAR')));
  setVisible('[data-nav-group="treasury"]', Boolean(state.erpSession?.api)&&(hasPermission('TESORERIA.EGRESO.CONTABILIZAR')||hasPermission('TESORERIA.RECIBO.CONTABILIZAR')));
  setVisible('[data-nav-group="inventory"]', canInventory);
  setVisible('[data-nav-group="costs"]', canCosts);
  setVisible('[data-nav-group="masters"]', canMasters);
  setVisible('[data-nav-group="administration"]', canSecurity || Boolean(state.erpSession?.superAdmin));
  setVisible(elements.companiesAdminNav, Boolean(state.erpSession?.superAdmin));
  setVisible(elements.securityAdminNav, canSecurity);
  setVisible('#zeusNavGroup',canUseZeusWorkspace());
  setVisible('#salesInvoicesNav',hasPermission('VENTAS.FACTURA.CONTABILIZAR'));
  setVisible('#salesApprovalsNav',hasPermission('VENTAS.FACTURA.CONTABILIZAR')||canSecurity);
  setVisible('#salesReceivablesNav',hasPermission('VENTAS.FACTURA.CONTABILIZAR'));
  setVisible('#salesRefinancingNav',hasPermission('VENTAS.FACTURA.CONTABILIZAR'));
  setVisible('#cashReceiptsNav',hasPermission('TESORERIA.RECIBO.CONTABILIZAR'));
  setVisible('#disbursementsNav',hasPermission('TESORERIA.EGRESO.CONTABILIZAR'));
  setVisible('#customerAdvancesNav',hasPermission('TESORERIA.RECIBO.CONTABILIZAR'));
  setVisible('#salesConceptsNav',hasPermission('MAESTROS.CONCEPTO_VENTA.ADMINISTRAR'));
  setVisible('#portfolioTypesNav',hasPermission('MAESTROS.TIPO_CARTERA.ADMINISTRAR'));
  setVisible(elements.savedPurchasesNav, canUseSavedPurchases());
  setVisible(elements.accountsPayableNav, canUseAccountsPayable());
  setVisible($('#supplierPaymentReportNav'), canUseAccountsPayable());
  setVisible('#accountingReportsNav',hasPermission('CONTABILIDAD.INFORMES.CONSULTAR'));
  setVisible('#cashReportNav',hasPermission('CONTABILIDAD.INFORMES.CONSULTAR'));
  setVisible('#bankReportNav',hasPermission('CONTABILIDAD.INFORMES.CONSULTAR'));
  setVisible('#inventoryConsolidatedNav',hasPermission('INVENTARIO.CONSOLIDADO.CONSULTAR'));
  setVisible('#inventoryArticleCatalogNav',canUseInventoryArticleCatalog());
  setVisible('#commercialStatisticsNav',hasPermission('INFORMES.COMPRAS_VENTAS.CONSULTAR'));
  setVisible('#salesProfitabilityNav',hasPermission('INFORMES.VENTAS.CONSULTAR'));
  setVisible('#weeklyReportNav',hasPermission('INFORMES.SEMANAL.CONSULTAR'));
  setVisible('#collectionsReportNav',hasPermission('CONTABILIDAD.INFORMES.CONSULTAR'));
  setVisible(elements.inventoryNav, canInventory);
  if (elements.inventoryNav && !elements.inventoryNav.dataset.inventoryView) elements.inventoryNav.textContent = canReceiving && !canUseInventoryReports() && !canUseInventoryOperations() ? 'Recepción física' : 'Operación diaria';

  document.querySelectorAll('[data-registration-mode]').forEach((button) => {
    button.hidden = !canPurchaseMode(button.dataset.registrationMode);
  });
  document.querySelectorAll('[data-master-view]').forEach((button) => {
    button.hidden = !isMasterViewAllowed(button.dataset.masterView);
  });
  document.querySelectorAll('[data-inventory-view]').forEach((button) => {
    button.hidden = !isInventoryViewAllowed(button.dataset.inventoryView);
  });
}

function enterErp(session) {
  window.resetTaskNavigation?.();
  window.resetHomeDashboard?.();
  window.resetEgresos?.();
  window.resetCustomerDocuments?.();
  window.kardexDocuments?.close();
  window.kardexReports?.reset();
  window.resetSalesReceivables?.();
  window.resetZeus?.();
  state.securityData=null;state.securityEditingUserId=null;state.securityEditingRoleId=null;state.securityPasswordUserId=null;
  state.erpSession = session;
  state.accessInitialized = false;
  localStorage.setItem(uiStorage.session, JSON.stringify(session));
  renderErpSession();
  elements.loginView.hidden = true;
  elements.erpShell.hidden = false;
  hideWorkspaces();
  applyAccessControls();
  if(session.api&&apiToken()) void loadApiCompanyContext();
  else routeToDefaultWorkspace(true);
}

function leaveErp() {
  window.closeInventoryArticleCatalog?.();
  window.resetEgresos?.();
  window.resetCustomerDocuments?.();
  window.kardexDocuments?.close();
  window.kardexReports?.reset();
  window.resetSalesReceivables?.();
  window.resetZeus?.();
  state.securityData=null;
  localStorage.removeItem(uiStorage.session);
  sessionStorage.removeItem(uiStorage.apiToken);
  state.erpSession = null;
  state.apiContext = null;
  state.purchaseWorkflow = null;
  state.savedPurchaseDocuments = [];
  state.savedPurchaseDetail = null;
  state.accountsPayable = null;
  state.warehouseReceipts = [];
  state.warehouseReceiptDetail = null;
  state.pendingEmail = '';
  state.pendingSuperAdmin = false;
  closeErpDialog(elements.companyDialog);
  elements.erpShell.hidden = true;
  elements.loginView.hidden = false;
  elements.loginPassword.value = '';
  elements.loginError.hidden = true;
  elements.loginEmail.focus();
}

async function initializeErpUi() {
  elements.topbarDate.textContent = new Intl.DateTimeFormat('es-CO', { day: '2-digit', month: 'short', year: 'numeric' }).format(new Date()).replace(/\./g, '').toLocaleUpperCase('es-CO');
  state.runtimeMode = 'api';
  localStorage.removeItem('nexo.runtimeMode');
  localStorage.removeItem('nexo.masterData.v1');
  const savedSession = readStoredJson(uiStorage.session);
  if (savedSession?.email && savedSession?.company && savedSession.api && apiToken()) {
    elements.loginView.hidden=true;elements.erpShell.hidden=true;
    try {
      const identity=await apiRequest('/api/v1/auth/me');
      const companies=await apiRequest('/api/v1/companies');
      state.pendingEmail=savedSession.email;state.pendingName=savedSession.name;state.pendingSuperAdmin=identity.esSuperAdministrador;
      const company=companies.find(c=>String(c.empresaId)===String(identity.esSuperAdministrador?savedSession.company.id:identity.empresaId));
      renderCompanyOptions(companies);
      if(company){state.erpSession=null;selectCompany([...$('#companyOptions').children].find(x=>x.dataset.companyId===String(company.empresaId)));}
      else if(identity.esSuperAdministrador){elements.loginView.hidden=false;configureSuperAdminCompanyPanel(true,companies.length>0);openErpDialog(elements.companyDialog);}
      else throw new Error('No tienes una empresa activa asignada.');
    } catch(error){leaveErp();elements.loginError.textContent=error.message;elements.loginError.hidden=false;}
  }
  else { if(savedSession&&!savedSession.api)localStorage.removeItem(uiStorage.session);elements.loginView.hidden = false; elements.erpShell.hidden = true; }
}

function setupCollapsibleNavigation() {
  const groups=Array.from(document.querySelectorAll('.erp-nav details[data-nav-group]'));
  let changing=false;
  groups.forEach((group)=>group.addEventListener('toggle',()=>{
    if(changing||!group.open)return;
    changing=true;
    groups.forEach((other)=>{if(other!==group)other.open=false;});
    changing=false;
  }));
  document.querySelector('.erp-nav').addEventListener('click',(event)=>{
    const destination=event.target.closest('.nav-subitem:not(.muted)');
    if(!destination)return;
    const owner=destination.closest('details[data-nav-group]');
    if(owner&&!owner.open)owner.open=true;
  });
}

const masterViewConfig = {
  clients: ['Clientes', 'Crea clientes en Nexo o sincroniza los del catálogo contable. Los clientes nuevos se incorporan al catálogo al emitir su primera factura.', 'clientes'],
  suppliers: ['Proveedores', 'Terceros habilitados para compras.', 'proveedores'],
  articles: ['Artículos y servicios', 'Catálogo interno y controles de inventario.', 'artículos y servicios'],
  'price-list': ['Lista de precios', 'Consulta y actualiza el precio general con IVA de los artículos activos.', 'artículos'],
  brands: ['Marcas', 'Marcas de esta empresa. Las referencias del catálogo permiten reconocerlas al leer el XML.', 'marcas'],
  units: ['Unidades de medida', 'Unidades base, de compra y de venta.', 'unidades'],
  warehouses: ['Bodegas', 'Catálogo de la base de inventario conectada.', 'bodegas'],
  branches: ['Sucursales', 'Puntos o sucursales de esta empresa.', 'sucursales'],
  mappings: ['Homologación XML', 'Relación entre códigos del proveedor y artículos internos.', 'homologaciones'],
};

const pendingApiMasterData = {};
let clientPageRequestVersion=0;
let clientSearchTimer;
const clientPageState={page:1,total:0,size:25};
const articlePageState={page:1,size:20};
function pendingApiMasterDataFor(companyId) {
  const key=String(companyId||'sin-empresa');
  if(!pendingApiMasterData[key])pendingApiMasterData[key]={clients:[],suppliers:[],units:[],articles:[],brands:[],mappings:[]};
  return pendingApiMasterData[key];
}

function getCompanyMasterData() {
  const companyId=String(state.erpSession?.company?.id||'sin-empresa');
  return {database:null,companyId,data:state.apiContext?.masterData||pendingApiMasterDataFor(companyId),api:true};
}

function activeLabel(value) { return value ? 'Activo' : 'Inactivo'; }
function findById(rows,id) { return rows.find((row) => String(row.id) === String(id)); }
function foldSupplierSearch(value){return String(value??'').normalize('NFD').replace(/[\u0300-\u036f]/g,'').toLocaleLowerCase('es-CO');}
function manualSupplierNit(value){
  const text=String(value??'').trim().replace(/[.\s]/g,'');
  const match=/^([0-9]+)-[0-9]$/.exec(text);
  return (match?match[1]:text).replace(/[^0-9]/g,'');
}
function findManualSupplier(value){
  const nit=manualSupplierNit(value);
  if(!nit)return null;
  return (state.apiContext?.masterData?.suppliers||[]).find(x=>x.active!==false&&manualSupplierNit(x.identification)===nit)||null;
}
function findManualSupplierSuggestions(value,limit=8){
  const query=foldSupplierSearch(value).trim();
  if(query.length<2)return {items:[],total:0};
  const terms=query.split(/\s+/);
  const numeric=/^[\d.\s-]+$/.test(query)?manualSupplierNit(query):'';
  const matches=(state.apiContext?.masterData?.suppliers||[]).filter(x=>{
    if(x.active===false)return false;
    if(numeric)return manualSupplierNit(x.identification).includes(numeric);
    const text=foldSupplierSearch(`${x.name} ${x.commercialName||''} ${x.identification}`);
    return terms.every(term=>text.includes(term));
  });
  const rank=x=>numeric?(manualSupplierNit(x.identification)===numeric?0:manualSupplierNit(x.identification).startsWith(numeric)?1:2):(foldSupplierSearch(x.name).startsWith(query)?0:1);
  matches.sort((a,b)=>rank(a)-rank(b)||String(a.name).localeCompare(String(b.name),'es-CO'));
  return {items:matches.slice(0,limit),total:matches.length};
}
let manualSupplierAutoFilled=false;
let closeManualSupplierSearch=()=>{};
function syncManualSupplierFromNit(){
  closeManualSupplierSearch();
  const nit=$('#manualNit');const name=$('#manualSupplier');const status=$('#manualSupplierStatus');
  const supplier=findManualSupplier(nit.value);
  name.readOnly=false;
  if(supplier){name.value=supplier.name;manualSupplierAutoFilled=true;status.textContent=`Proveedor del maestro: ${supplier.name}`;status.classList.add('found');return supplier;}
  if(manualSupplierAutoFilled)name.value='';
  manualSupplierAutoFilled=false;status.classList.remove('found');
  status.textContent=manualSupplierNit(nit.value).length>=6?'NIT no encontrado en el maestro. Puedes escribir el proveedor manualmente.':'';
  return null;
}
function wireManualSupplierSearch(){
  const name=$('#manualSupplier'),nit=$('#manualNit'),status=$('#manualSupplierStatus');
  const pickers=[name,nit].map(input=>({input,results:document.getElementById(input.getAttribute('aria-controls')),items:[],active:-1}));
  function hide(picker){
    picker.results.hidden=true;picker.items=[];picker.active=-1;
    picker.input.setAttribute('aria-expanded','false');picker.input.removeAttribute('aria-activedescendant');
  }
  closeManualSupplierSearch=()=>pickers.forEach(hide);
  function choose(picker,index){
    const supplier=picker.items[index];if(!supplier)return;
    nit.value=`${supplier.identification}${supplier.verificationDigit?'-'+supplier.verificationDigit:''}`;
    syncManualSupplierFromNit();
  }
  function render(picker){
    closeManualSupplierSearch();
    if(picker.input.value.trim().length<2)return;
    const found=findManualSupplierSuggestions(picker.input.value);picker.items=found.items;
    const nodes=found.items.map((supplier,index)=>{
      const option=document.createElement('button');option.type='button';option.id=`${picker.results.id}Option${index}`;
      option.setAttribute('role','option');option.setAttribute('aria-selected','false');
      const title=document.createElement('strong');title.textContent=supplier.name;
      const detail=document.createElement('small');detail.textContent=`${supplier.identification}${supplier.verificationDigit?'-'+supplier.verificationDigit:''}${supplier.city?' · '+supplier.city:''}`;
      option.append(title,detail);option.addEventListener('click',()=>choose(picker,index));return option;
    });
    if(!nodes.length||found.total>found.items.length){
      const hint=document.createElement('p');hint.textContent=nodes.length?`${found.total} coincidencias. Sigue escribiendo para precisar.`:'No hay proveedores con ese dato.';nodes.push(hint);
    }
    picker.results.replaceChildren(...nodes);picker.results.hidden=false;picker.input.setAttribute('aria-expanded','true');
  }
  for(const picker of pickers){
    picker.input.addEventListener('input',()=>{
      if(picker.input===nit)syncManualSupplierFromNit();
      else{
        if(manualSupplierAutoFilled)nit.value='';
        manualSupplierAutoFilled=false;status.textContent='';status.classList.remove('found');
      }
      render(picker);
    });
    picker.input.addEventListener('focus',()=>render(picker));
    picker.input.addEventListener('blur',()=>setTimeout(()=>{if(document.activeElement!==picker.input&&!picker.results.contains(document.activeElement))hide(picker);},120));
    picker.results.addEventListener('pointerdown',event=>event.preventDefault());
    picker.input.addEventListener('keydown',event=>{
      if(event.key==='Escape'&&!picker.results.hidden){event.preventDefault();event.stopPropagation();hide(picker);return;}
      if(picker.results.hidden||!picker.items.length)return;
      if(event.key==='Enter'){event.preventDefault();choose(picker,picker.active<0?0:picker.active);return;}
      if(event.key!=='ArrowDown'&&event.key!=='ArrowUp')return;
      event.preventDefault();picker.active=event.key==='ArrowDown'?(picker.active+1)%picker.items.length:(picker.active<0?picker.items.length-1:(picker.active-1+picker.items.length)%picker.items.length);
      const buttons=picker.results.querySelectorAll('button');buttons.forEach((button,index)=>button.setAttribute('aria-selected',String(index===picker.active)));
      const option=buttons[picker.active];picker.input.setAttribute('aria-activedescendant',option.id);option.scrollIntoView({block:'nearest'});
    });
  }
  document.addEventListener('pointerdown',event=>{if(!event.target.closest('.manual-supplier-picker'))closeManualSupplierSearch();});
}
function apiClientToMaster(x){return {id:x.terceroId,identificationType:x.tipoIdentificacion,identification:x.numeroIdentificacion,verificationDigit:x.digitoVerificacion||'',name:x.razonSocial,commercialName:x.nombreComercial||'',taxResponsibility:x.codigoResponsabilidadFiscal||'',taxSchemeCode:x.regimenFiscalCodigo||'',taxSchemeName:x.regimenFiscalNombre||'',address:x.direccion||'',cityCode:x.ciudadCodigo||'',city:x.ciudad||'',departmentCode:x.departamentoCodigo||'',department:x.departamento||'',postalCode:x.codigoPostal||'',countryCode:x.paisCodigo||'',country:x.pais||'',contactName:x.contactoNombre||'',phone:x.telefono||'',email:x.correo||'',website:x.sitioWeb||'',personType:x.tipoPersona,firstName:x.nombre1||'',lastName:x.apellido1||'',seller:x.vendedorZeus||'',clientType:x.tipoClienteZeus||'',division:x.divisionPoliticaZeus||'',zeusEstado:x.zeusEstado,zeusMensaje:x.zeusMensaje,active:x.activo};}

function apiArticleToMaster(article) {
  return {
    id: article.articuloId, code: article.codigo, description: article.descripcion, brand: article.marca,
    type: article.tipo, unitId: article.unidadBaseId, inventory: article.manejaInventario,
    lot: article.manejaLote, serial: article.manejaSerial, expiry: article.requiereVencimiento,
    ivaVenta: article.porcentajeIvaVenta, precioListaConIva: article.precioListaConIva, active: article.activo, inventoryFamily:article.tipoInventario||'SIN_CLASIFICAR', brandId:article.marcaId||''
  };
}

function apiUnitToMaster(unit) {
  return {id:unit.unidadMedidaId,code:unit.codigo,name:unit.nombre,symbol:unit.simbolo,active:unit.activa};
}

let articleRefreshVersion = 0;
async function refreshArticleMaster({includeUnits=false}={}) {
  const context = state.apiContext;
  const company = state.erpSession?.company;
  if (!context || !company || !state.erpSession.api || state.runtimeMode !== 'api') return;
  const version = ++articleRefreshVersion;
  try {
    const base = `/api/v1/companies/${company.id}/master-data`;
    const [articles, units] = await Promise.all([
      apiRequest(`${base}/articles`, {cache:'no-store'}),
      includeUnits ? apiRequest(`${base}/units`, {cache:'no-store'}) : null
    ]);
    if (version !== articleRefreshVersion || context !== state.apiContext || company !== state.erpSession?.company) return;
    const current = articles.map(apiArticleToMaster);
    if (!units && JSON.stringify(context.masterData.articles) === JSON.stringify(current)) return;
    context.masterData.articles = current;
    if (units) context.masterData.units = units.map(apiUnitToMaster);
    if (state.masterView === 'articles' && !elements.masterDataModule.hidden) {
      renderMasterStats(context.masterData);
      renderArticleMasterPage();
    }
  } catch (error) {
    if (version === articleRefreshVersion && context === state.apiContext && company === state.erpSession?.company && state.masterView === 'articles' && !elements.masterDataModule.hidden) {
      showMasterNotice(`No fue posible actualizar los artículos. ${error.message}`, true);
    }
  }
}

let companyContextRequestVersion=0;

async function loadWarehouseCatalog(companyId, signal) {
  try {
    return await apiRequest(`/api/v1/companies/${companyId}/inventory/warehouse-catalog`, {cache:'no-store',signal});
  } catch {
    return {estado:'NO_DISPONIBLE',items:[]};
  }
}

function availableWarehouseRows(catalog) {
  return catalog?.estado==='DISPONIBLE'?(catalog.items||[]).filter(row=>row.activa&&Number(row.bodegaId)>0&&Number(row.sucursalId)>0):[];
}

function setWarehouseCatalog(context, catalog) {
  context.warehouseCatalog=catalog;
  context.warehouses=availableWarehouseRows(catalog);
}

function warehouseCatalogMessage(catalog, forSelection=false) {
  if(!catalog)return 'Cargando las bodegas del inventario conectado…';
  if(catalog.estado==='SIN_CONFIGURAR')return 'Configura la conexión a la base de inventario de esta empresa en Integraciones.';
  if(catalog.estado!=='DISPONIBLE')return 'No se pudieron consultar las bodegas. Revisa la conexión a la base de inventario en Integraciones.';
  if(!catalog.items?.length)return 'La base de inventario conectada no tiene bodegas.';
  if(forSelection&&!catalog.items.some(row=>row.activa))return 'La base de inventario conectada no tiene bodegas activas.';
  return forSelection?'Vincula una bodega activa a una sucursal desde Maestros → Bodegas.':'';
}

async function refreshWarehouseCatalog() {
  const context=state.apiContext,company=state.erpSession?.company;
  if(!context||!company)return false;
  const catalog=await loadWarehouseCatalog(company.id);
  if(context!==state.apiContext||company!==state.erpSession?.company)return false;
  setWarehouseCatalog(context,catalog);
  renderManualReferenceOptions();
  if(!elements.inventoryModule.hidden){populateInventoryWarehouses();void refreshInventory();}
  if(!elements.purchaseModule.hidden&&state.invoice)renderInvoice();
  if(state.masterView==='warehouses'&&!elements.masterDataModule.hidden)renderMasterView();
  return catalog.estado==='DISPONIBLE';
}

async function loadApiCompanyContext() {
  if(state.runtimeMode!=='api'||!state.erpSession?.company?.id||!apiToken()) return;
  clientPageRequestVersion++;
  window.resetAccountingReports?.();
  window.resetCashReport?.();
  window.resetBankReport?.();
  window.resetInventoryConsolidated?.();
  window.resetCommercialStatistics?.();
  window.resetSalesProfitability?.();
  window.resetWeeklyReport?.();
  window.resetCollectionsReport?.();
  const companyId=state.erpSession.company.id; const base=`/api/v1/companies/${companyId}`;
  const token=apiToken(),requestVersion=++companyContextRequestVersion;
  const current=()=>requestVersion===companyContextRequestVersion&&String(state.erpSession?.company?.id)===String(companyId)&&apiToken()===token;
  const clientQuery=state.masterView==='clients'?elements.masterSearch.value.trim():'';
  try {
    const [suppliers,units,articles,mappings,warehouseCatalog,periods,accountingPeriods,accounts,companies,permissions,brands,branches,clients]=await Promise.all([
      apiRequest(`${base}/master-data/suppliers`),apiRequest(`${base}/master-data/units`),apiRequest(`${base}/master-data/articles`, {cache:'no-store'}),
      apiRequest(`${base}/master-data/item-mappings`),loadWarehouseCatalog(companyId),apiRequest(`${base}/inventory-periods`),
      apiRequest(`${base}/accounting-periods`),apiRequest(`${base}/accounting-accounts`),apiRequest('/api/v1/companies'),apiRequest(`${base}/permissions`),
      apiRequest(`${base}/master-data/brands`).then(rows=>({rows,error:null})).catch(error=>({rows:[],error:error.message})),
      apiRequest(`${base}/master-data/branches`).then(rows=>({rows,error:null})).catch(error=>({rows:[],error:error.message})),
      apiRequest(`${base}/master-data/clients?pagina=1&q=${encodeURIComponent(clientQuery)}`).then(page=>({page,error:null})).catch(error=>({page:{items:[],total:0,pagina:1,tamano:25},error:error.message})),
    ]);
    if(!current())return;
    clientPageState.page=clients.page.pagina;clientPageState.total=clients.page.total;clientPageState.size=clients.page.tamano;
    renderCompanyOptions(companies);configureSuperAdminCompanyPanel(Boolean(state.erpSession?.superAdmin),companies.length>0);
    state.apiContext={ periods,accountingPeriods,accounts,permissions,permissionCodes:new Set(permissions.map(permissionCode)),masterData:{
      brands:brands.rows,brandsError:brands.error,
      branches:branches.rows,branchesError:branches.error,
      clients:clients.page.items.map(apiClientToMaster),clientsPage:clients.page,clientsError:clients.error,
      suppliers:suppliers.map(x=>({id:x.terceroId,identificationType:x.tipoIdentificacion,identification:x.numeroIdentificacion,verificationDigit:x.digitoVerificacion||'',name:x.razonSocial,commercialName:x.nombreComercial||'',taxResponsibility:x.codigoResponsabilidadFiscal||'',taxSchemeCode:x.regimenFiscalCodigo||'',taxSchemeName:x.regimenFiscalNombre||'',address:x.direccion||'',cityCode:x.ciudadCodigo||'',city:x.ciudad||'',departmentCode:x.departamentoCodigo||'',department:x.departamento||'',postalCode:x.codigoPostal||'',countryCode:x.paisCodigo||'',country:x.pais||'',contactName:x.contactoNombre||'',phone:x.telefono||'',email:x.correo||'',website:x.sitioWeb||'',xmlData:x.datosXmlJson||null,zeusEstado:x.zeusEstado,zeusMensaje:x.zeusMensaje,active:x.activo})),
      units:units.map(apiUnitToMaster),
      articles:articles.map(apiArticleToMaster),
      mappings:mappings.map(x=>({id:x.homologacionArticuloProveedorId,supplierId:x.terceroId,externalCode:x.codigoExterno,externalDescription:x.descripcionExterna||'',articleId:x.articuloId,unitId:null,factor:x.factorAUnidadBase,active:x.activa})),
    }};
    setWarehouseCatalog(state.apiContext,warehouseCatalog);
    applyAccessControls();
    const homeWasVisible = !document.querySelector('#homeDashboardModule').hidden;
    routeToDefaultWorkspace(false);
    if (homeWasVisible) window.loadHomeDashboard?.(true);
    renderManualReferenceOptions();
    elements.manualLines.querySelectorAll('[data-manual-line]').forEach(row=>{const classification=row.querySelector('[data-field="classification"]')?.value;const select=row.querySelector('[data-field="articleId"]');if(select)populateManualArticleOptions(select,classification,select.value);});
    if(!elements.masterDataModule.hidden) renderMasterView();
    if(!elements.manualWorkspace.hidden)syncManualSupplierFromNit();
    if(!elements.inventoryModule.hidden){populateInventoryWarehouses();void refreshInventory();}
    if(state.invoice){state.invoice.brandRecognition=null;renderInvoice();}
  } catch(error) { if(current())showError(`No fue posible cargar los datos de la empresa. ${error.message}`); }
}

async function ensureApiSupplier(invoice) {
  requireSupplierIdentity(invoice.supplier);
  const identification=invoice.supplier.identification; if(!identification) throw new Error('El XML no contiene la identificación del proveedor.');
  const source=invoice.supplier; const payload=supplierApiPayload({
    identificationType:source.identificationType||'NIT',identification,verificationDigit:source.verificationDigit||'',name:source.name||'Proveedor desde XML',commercialName:source.commercialName||'',taxResponsibility:source.taxResponsibility||'',taxSchemeCode:source.taxSchemeCode||'',taxSchemeName:source.taxSchemeName||'',address:source.address||'',cityCode:source.cityCode||'',city:source.city||'',departmentCode:source.departmentCode||'',department:source.department||'',postalCode:source.postalCode||'',countryCode:source.countryCode||'',country:source.country||'',contactName:source.contactName||'',phone:source.phone||'',email:source.email||'',website:source.website||'',xmlData:JSON.stringify(source.xmlFields||{})
  });
  const saved=await apiRequest(`/api/v1/companies/${state.erpSession.company.id}/master-data/suppliers/from-xml`,{method:'POST',body:JSON.stringify(payload)});
  const persisted=await apiRequest(`/api/v1/companies/${state.erpSession.company.id}/master-data/suppliers`);
  const supplier=persisted.find(x=>String(x.terceroId)===String(saved.id)&&x.numeroIdentificacion===identification);
  if(!supplier)throw new Error('La API respondió que guardó el proveedor, pero una lectura nueva de SQL Server no lo encontró.');
  if(state.apiContext)state.apiContext.masterData.suppliers=persisted.map(x=>({id:x.terceroId,identificationType:x.tipoIdentificacion,identification:x.numeroIdentificacion,verificationDigit:x.digitoVerificacion||'',name:x.razonSocial,commercialName:x.nombreComercial||'',taxResponsibility:x.codigoResponsabilidadFiscal||'',taxSchemeCode:x.regimenFiscalCodigo||'',taxSchemeName:x.regimenFiscalNombre||'',address:x.direccion||'',cityCode:x.ciudadCodigo||'',city:x.ciudad||'',departmentCode:x.departamentoCodigo||'',department:x.departamento||'',postalCode:x.codigoPostal||'',countryCode:x.paisCodigo||'',country:x.pais||'',contactName:x.contactoNombre||'',phone:x.telefono||'',email:x.correo||'',website:x.sitioWeb||'',xmlData:x.datosXmlJson||null,zeusEstado:x.zeusEstado,zeusMensaje:x.zeusMensaje,active:x.activo}));
  return state.apiContext?.masterData.suppliers.find(x=>String(x.id)===String(saved.id))||{id:supplier.terceroId,name:supplier.razonSocial,identification:supplier.numeroIdentificacion,zeusEstado:supplier.zeusEstado,zeusMensaje:supplier.zeusMensaje};
}

async function persistAnalyzedSupplier(invoice) {
  if(state.runtimeMode!=='api'||!state.erpSession?.api||!invoice?.supplier) return;
  try {
    const supplier=await ensureApiSupplier(invoice);
    if(!elements.masterDataModule.hidden&&state.masterView==='suppliers')renderMasterView();
    showSuccess(`Proveedor ${supplier.name} guardado en Nexo. Sincronización contable: ${zeusSupplierSyncText(supplier)}. Consulta el estado en Maestros → Proveedores.`);
  } catch(error) {
    showError(`El XML fue analizado, pero el proveedor no se guardó en la base de datos. ${error.message}`);
  }
}

function supplierApiPayload(supplier) {
  const empty=(value)=>String(value??'').trim()||null;
  return {tipoIdentificacion:supplier.identificationType||'NIT',numeroIdentificacion:String(supplier.identification||'').trim(),digitoVerificacion:empty(supplier.verificationDigit),razonSocial:String(supplier.name||'').trim(),nombreComercial:empty(supplier.commercialName),codigoResponsabilidadFiscal:empty(supplier.taxResponsibility),regimenFiscalCodigo:empty(supplier.taxSchemeCode),regimenFiscalNombre:empty(supplier.taxSchemeName),direccion:empty(supplier.address),ciudadCodigo:empty(supplier.cityCode),ciudad:empty(supplier.city),departamentoCodigo:empty(supplier.departmentCode),departamento:empty(supplier.department),codigoPostal:empty(supplier.postalCode),paisCodigo:empty(supplier.countryCode),pais:empty(supplier.country),contactoNombre:empty(supplier.contactName),telefono:empty(supplier.phone),correo:empty(supplier.email),sitioWeb:empty(supplier.website),datosXmlJson:empty(supplier.xmlData)};
}

function renderManualReferenceOptions() {
  if(!elements.manualWarehouse||!elements.manualPeriod) return;
  const currentWarehouse=elements.manualWarehouse.value; const currentPeriod=elements.manualPeriod.value;
  const warehouses=state.apiContext?.warehouses||[];
  elements.manualWarehouse.replaceChildren(new Option(warehouses.length?'Seleccionar bodega':'Sin bodegas disponibles',''));
  elements.manualWarehouse.title=warehouses.length?'':warehouseCatalogMessage(state.apiContext?.warehouseCatalog,true);
  warehouses.forEach(x=>elements.manualWarehouse.add(new Option(`${x.codigo} · ${x.nombre}`,x.bodegaId)));
  if([...elements.manualWarehouse.options].some(x=>x.value===currentWarehouse)) elements.manualWarehouse.value=currentWarehouse;
  elements.manualPeriod.replaceChildren(new Option('Seleccionar periodo',''));
  (state.apiContext?.periods||[]).forEach(x=>elements.manualPeriod.add(new Option(`${x.codigo} · ${x.estado}`,x.periodoInventarioId)));
  if([...elements.manualPeriod.options].some(x=>x.value===currentPeriod)) elements.manualPeriod.value=currentPeriod;
  elements.manualPeriodField.hidden=true; elements.manualPeriod.required=false;
}

function renderMasterStats(data) {
  const definitions = [
    ['clients', data.clientsPage?.total??(data.clients||[]).length, 'Clientes'], ['suppliers', data.suppliers.length, 'Proveedores'], ['articles', data.articles.length, 'Artículos'], ['units', data.units.length, 'Unidades'],
    ['warehouses', state.apiContext?.warehouseCatalog?.items?.length||0, 'Bodegas'], ['mappings', data.mappings.length, 'Homologaciones'],
  ];
  elements.masterStats.replaceChildren();
  definitions.filter(([view])=>isMasterViewAllowed(view)).forEach(([view,count,label]) => {
    const button=document.createElement('button'); button.type='button'; button.className=`master-stat${state.masterView===view?' active':''}`; button.dataset.masterView=view;
    const strong=document.createElement('strong'); strong.textContent=count; const span=document.createElement('span'); span.textContent=label; button.append(strong,span);
    button.addEventListener('click',()=>showMasterView(view)); elements.masterStats.append(button);
  });
}

function masterRows(view,data) {
  if(view==='suppliers') return { headers:['Identificación','Razón social','Tipo','Estado'], rows:data.suppliers.map(x=>[x.identification,x.name,x.identificationType,activeLabel(x.active)]) };
  if(view==='units') return { headers:['Código','Nombre','Símbolo','Estado'], rows:data.units.map(x=>[x.code,x.name,x.symbol,activeLabel(x.active)]) };
  if(view==='articles') return { headers:['Código','Descripción','Tipo','Unidad base','Conversión de compra','Controles','Estado'], rows:data.articles.map(x=>[x.code,x.description,x.type,findById(data.units,x.unitId)?.code||'—',x.purchaseUnitId?`1 ${findById(data.units,x.purchaseUnitId)?.code||''} = ${x.purchaseFactor||1} ${findById(data.units,x.unitId)?.code||''}`:'Unidad base',[x.inventory?'Inventario':'Sin inventario',x.serial?'Serial':'',x.lot?'Lote':'',x.expiry?'Vencimiento':''].filter(Boolean).join(' · '),activeLabel(x.active)]) };
  return { headers:['Proveedor','Código externo','Descripción externa','Artículo interno','Unidad','Factor'], rows:data.mappings.map(x=>[findById(data.suppliers,x.supplierId)?.name||'—',x.externalCode,x.externalDescription||'',`${findById(data.articles,x.articleId)?.code||'—'} · ${findById(data.articles,x.articleId)?.description||''}`,findById(data.units,x.unitId)?.code||'Base',x.factor]) };
}

function masterActionButton(label,action,id,danger=false) {
  const button=document.createElement('button'); button.type='button'; button.textContent=label; button.className=`master-row-action${danger?' danger':''}`;
  button.dataset.masterArticleAction=action; button.dataset.id=String(id); return button;
}

function renderArticleMasterTable(data,query) {
  const articles=data.articles.filter((article)=>{
    const unit=findById(data.units,article.unitId)?.code||'';
    return !query||[article.code,article.description,article.brand,article.type,unit,activeLabel(article.active)].join(' ').toLocaleLowerCase('es-CO').includes(query);
  });
  const pagination=paginateArticles(articles,articlePageState.page,articlePageState.size);
  articlePageState.page=pagination.page;
  const table=document.createElement('table'); table.className='article-master-grid'; const head=document.createElement('thead');
  head.innerHTML='<tr><th>Código</th><th>Descripción</th><th>Marca</th><th>Tipo</th><th>Unidad base</th><th>Controles</th><th>Estado</th><th>Acciones</th></tr>';
  const body=document.createElement('tbody');
  pagination.items.forEach((article)=>{
    const row=document.createElement('tr');
    const values=[article.code,article.description,article.brand||'Sin coincidencia confirmada',article.type,findById(data.units,article.unitId)?.code||'—',[article.inventory?'Inventario':'Sin inventario',article.serial?'Serial / motor / chasis':'',article.lot?'Lote':'',article.expiry?'Vencimiento':''].filter(Boolean).join(' · '),activeLabel(article.active)];
    values.forEach((value)=>{const cell=document.createElement('td');cell.textContent=value;cell.title=value;row.append(cell);});
    const actions=document.createElement('td');const actionGroup=document.createElement('div');actionGroup.className='article-row-actions';actionGroup.append(masterActionButton('Editar','edit',article.id),masterActionButton('Eliminar','delete',article.id,true));actions.append(actionGroup);
    row.append(actions);body.append(row);
  });
  if(!articles.length){const row=document.createElement('tr');const cell=document.createElement('td');cell.colSpan=8;cell.className='empty';cell.textContent='No hay artículos que coincidan con la búsqueda.';row.append(cell);body.append(row);}
  table.append(head,body); elements.masterTable.replaceChildren(table); return pagination;
}

function paginateArticles(items,page,size){
  const pages=Math.max(1,Math.ceil(items.length/size));
  const current=Math.min(Math.max(1,page),pages);
  const start=(current-1)*size;
  return {items:items.slice(start,start+size),page:current,pages,total:items.length,start:items.length?start+1:0,end:Math.min(start+size,items.length)};
}

function renderArticleMasterPage(data=getCompanyMasterData().data,query=elements.masterSearch.value.trim().toLocaleLowerCase('es-CO')){
  const result=renderArticleMasterTable(data,query);
  elements.masterCount.textContent=`${result.start}–${result.end} de ${result.total} artículos y servicios`;
  const pager=elements.masterClientPager;
  pager.hidden=result.total<=20;
  pager.replaceChildren();
  if(pager.hidden)return;
  const previous=document.createElement('button');previous.type='button';previous.className='button secondary';previous.textContent='Anterior';previous.disabled=result.page===1;
  previous.addEventListener('click',()=>{articlePageState.page--;renderArticleMasterPage();elements.masterTable.scrollIntoView({block:'start',behavior:'smooth'});});
  const label=document.createElement('span');label.textContent=`Página ${result.page} de ${result.pages}`;
  const next=document.createElement('button');next.type='button';next.className='button secondary';next.textContent='Siguiente';next.disabled=result.page===result.pages;
  next.addEventListener('click',()=>{articlePageState.page++;renderArticleMasterPage();elements.masterTable.scrollIntoView({block:'start',behavior:'smooth'});});
  const size=document.createElement('select');size.setAttribute('aria-label','Artículos por página');
  [20,50].forEach(value=>size.add(new Option(`${value} por página`,String(value))));size.value=String(articlePageState.size);
  size.addEventListener('change',()=>{articlePageState.size=Number(size.value);articlePageState.page=1;renderArticleMasterPage();});
  pager.replaceChildren(previous,label,next,size);
}

function renderSupplierMasterTable(data,query) {
  const needle=foldSupplierSearch(query);
  const suppliers=data.suppliers.filter((supplier)=>!needle||foldSupplierSearch([
    supplier.identification,supplier.name,supplier.commercialName,supplier.address,supplier.city,
    supplier.department,supplier.country,supplier.phone,supplier.email
  ].join(' ')).includes(needle));
  const table=document.createElement('table');const head=document.createElement('thead');head.innerHTML='<tr><th>Identificación</th><th>Proveedor</th><th>Ubicación</th><th>Contacto</th><th>Estado</th><th>Sincronización contable</th><th>Acciones</th></tr>';const body=document.createElement('tbody');
  suppliers.forEach((supplier)=>{
    const row=document.createElement('tr');const values=[`${supplier.identificationType} ${supplier.identification}${supplier.verificationDigit?`-${supplier.verificationDigit}`:''}`,[supplier.name,supplier.commercialName].filter(Boolean).join(' · '),[supplier.address,supplier.city,supplier.department,supplier.country].filter(Boolean).join(' · ')||'—',[supplier.contactName,supplier.phone,supplier.email].filter(Boolean).join(' · ')||'—',activeLabel(supplier.active),zeusSupplierSyncText(supplier)];
    values.forEach((value)=>{const cell=document.createElement('td');cell.textContent=value;row.append(cell);});
    const actions=document.createElement('td');actions.className='master-row-actions';const edit=masterActionButton('Editar','edit',supplier.id);delete edit.dataset.masterArticleAction;edit.dataset.masterSupplierAction='edit';const remove=masterActionButton('Eliminar','delete',supplier.id,true);delete remove.dataset.masterArticleAction;remove.dataset.masterSupplierAction='delete';actions.append(edit,remove);if(hasPermission('SEGURIDAD.PERMISOS.ADMINISTRAR'))actions.append(zeusSupplierSendButton(supplier));row.append(actions);body.append(row);
  });
  if(!suppliers.length){const row=document.createElement('tr');const cell=document.createElement('td');cell.colSpan=7;cell.className='empty';cell.textContent='No hay proveedores que coincidan con la búsqueda.';row.append(cell);body.append(row);}
  table.append(head,body);const refresh=document.createElement('button');refresh.type='button';refresh.className='button secondary';refresh.textContent='Actualizar estado de proveedores';refresh.addEventListener('click',async()=>{const company=state.erpSession?.company?.id;refresh.disabled=true;try{await loadApiCompanyContext();if(company===state.erpSession?.company?.id&&state.masterView==='suppliers')renderMasterView();}catch(error){showMasterNotice(error.message,true);}finally{refresh.disabled=false;}});elements.masterTable.replaceChildren(refresh,table);return suppliers.length;
}

let customerZeusSyncRunning=false;
async function loadClientMasterPage(page=1){
  const company=state.erpSession?.company?.id;
  if(!company||!state.apiContext)return;
  const version=++clientPageRequestVersion;
  const query=elements.masterSearch.value.trim();
  elements.masterCount.textContent='Buscando clientes…';
  try{
    const result=await apiRequest(`/api/v1/companies/${company}/master-data/clients?pagina=${page}&q=${encodeURIComponent(query)}`);
    if(version!==clientPageRequestVersion||String(state.erpSession?.company?.id)!==String(company))return;
    state.apiContext.masterData.clients=result.items.map(apiClientToMaster);
    state.apiContext.masterData.clientsPage=result;
    state.apiContext.masterData.clientsError=null;
    clientPageState.page=result.pagina;clientPageState.total=result.total;clientPageState.size=result.tamano;
    if(state.masterView==='clients'&&!elements.masterDataModule.hidden)renderMasterView();
  }catch(error){if(version===clientPageRequestVersion){showMasterNotice(`No se pudieron consultar los clientes: ${error.message}`,true);if(state.masterView==='clients'&&!elements.masterDataModule.hidden)renderMasterView();}}
}
function renderClientPager(){
  const pager=elements.masterClientPager;
  const {page,total,size}=clientPageState;
  const pages=Math.ceil(total/size);
  pager.hidden=pages<=1;
  if(pager.hidden){pager.replaceChildren();return;}
  const previous=document.createElement('button');previous.type='button';previous.className='button secondary';previous.textContent='Anterior';previous.disabled=page<=1;
  previous.addEventListener('click',()=>void loadClientMasterPage(page-1));
  const label=document.createElement('span');label.textContent=`Página ${page} de ${pages} · ${total} clientes`;
  const next=document.createElement('button');next.type='button';next.className='button secondary';next.textContent='Siguiente';next.disabled=page>=pages;
  next.addEventListener('click',()=>void loadClientMasterPage(page+1));
  pager.replaceChildren(previous,label,next);
}
function renderClientMasterTable(data) {
  const clients=data.clients||[];
  const table=buildDataTable(['Identificación','Cliente','Ciudad','Contacto','Sincronización contable','Acciones'],clients.map(x=>[
    `${x.identificationType} ${x.identification}`,x.name,x.city||'—',[x.phone,x.email].filter(Boolean).join(' · ')||'—',
    `${accountingDisplayText(x.zeusEstado||'PENDIENTE')}${x.zeusMensaje?` · ${accountingDisplayText(x.zeusMensaje)}`:''}`,'']));
  table.querySelectorAll('tbody tr').forEach((row,index)=>{
    const client=clients[index];if(!client)return;
    const edit=document.createElement('button');edit.type='button';edit.className='button secondary';edit.textContent='Editar';
    edit.addEventListener('click',()=>openMasterForm(client));row.lastElementChild.append(edit);
    if(['RECHAZADO','INCIERTO'].includes(client.zeusEstado)){
      const retry=document.createElement('button');retry.type='button';retry.className='button secondary';retry.textContent='Reintentar sincronización';
      retry.addEventListener('click',async()=>{retry.disabled=true;try{await apiRequest(`/api/v1/companies/${state.erpSession.company.id}/master-data/clients/${client.id}/zeus/retry`,{method:'POST'});await loadClientMasterPage(clientPageState.page);showMasterNotice('Se verificará el tercero en el catálogo contable. Actualiza el estado en unos segundos.');}catch(error){showMasterNotice(error.message,true);}finally{retry.disabled=false;}});
      row.lastElementChild.append(retry);
    }
  });
  const refresh=document.createElement('button');refresh.type='button';refresh.className='button secondary';refresh.textContent='Actualizar estado de clientes';
  refresh.addEventListener('click',async()=>{refresh.disabled=true;try{await loadClientMasterPage(clientPageState.page);}finally{refresh.disabled=false;}});
  const sync=document.createElement('button');sync.type='button';sync.className='button secondary';sync.textContent='Sincronizar clientes del catálogo contable';sync.disabled=customerZeusSyncRunning;
  sync.addEventListener('click',async()=>{
    if(customerZeusSyncRunning)return;
    customerZeusSyncRunning=true;
    const company=state.erpSession?.company?.id;sync.disabled=true;refresh.disabled=true;
    let cursor='',created=0,updated=0,skipped=0,processed=0,reviewComplete=false;
    try{
      let more=true;
      while(more){
        const page=await apiRequest(`/api/v1/companies/${company}/master-data/clients/sync-zeus?cursor=${encodeURIComponent(cursor)}`,{method:'POST'});
        if(String(state.erpSession?.company?.id)!==String(company))throw new Error('Cambió la empresa durante la sincronización.');
        created+=page.creados;updated+=page.actualizados;skipped+=page.omitidos;processed+=page.procesados;reviewComplete=page.revisionCompleta;
        if(page.hayMas&&(!page.cursor||page.cursor===cursor))throw new Error('No se pudo avanzar al siguiente lote de clientes.');
        cursor=page.cursor||cursor;more=page.hayMas;
        showMasterNotice(`Sincronizando clientes: ${processed} revisados, ${created} nuevos, ${updated} con cambios, ${skipped} omitidos…`);
      }
      await loadClientMasterPage(1);
      showMasterNotice(`Sincronización incremental: ${created} nuevos, ${updated} con cambios y ${skipped} omitidos de ${processed} revisados. ${reviewComplete?'La revisión de clientes existentes completó una vuelta.':'La revisión de clientes existentes continuará desde este punto en la próxima ejecución.'}`);
    }catch(error){showMasterNotice(`La sincronización se detuvo después de ${processed} clientes. ${error.message}`,true);}
    finally{
      if (created || updated) window.notifySaleCatalogChange?.(company);
      customerZeusSyncRunning=false;sync.disabled=false;refresh.disabled=false;
      if(state.masterView==='clients'&&!elements.masterDataModule.hidden)renderMasterView();
    }
  });
  elements.masterTable.replaceChildren(sync,refresh,table);return clients.length;
}

function showMasterNotice(message,isError=false) {
  elements.masterNotice.textContent=message; elements.masterNotice.classList.toggle('error',isError); elements.masterNotice.hidden=!message;
}

const masterArticleImports = new Set();

function updateMasterArticleImport() {
  const button = elements.importMasterArticles;
  const companyId = state.erpSession?.company?.id;
  const allowed = state.masterView === 'articles' && state.runtimeMode === 'api' && state.erpSession?.api
    && companyId && hasPermission('MAESTROS.ARTICULO.ADMINISTRAR');
  const importing = masterArticleImports.has(companyId);
  button.hidden = !allowed;
  button.disabled = !allowed || importing;
  button.textContent = importing ? 'Importando catálogo…' : 'Importar catálogo a Nexo';
}

async function importMasterArticles() {
  const button = elements.importMasterArticles;
  const companyId = state.erpSession?.company?.id;
  const token = apiToken();
  const visible = () => companyId === state.erpSession?.company?.id && token === apiToken()
    && state.masterView === 'articles' && !elements.masterDataModule.hidden;
  updateMasterArticleImport();
  if (!visible() || button.hidden || button.disabled) return;

  masterArticleImports.add(companyId);
  updateMasterArticleImport();
  showMasterNotice('Importando a Nexo todos los artículos del catálogo conectado…');
  try {
    const {total,creados,actualizados,vinculados} = await apiRequest(
      `/api/v1/companies/${companyId}/inventory/article-catalog/import`, {method:'POST'});
    window.notifySaleCatalogChange?.(companyId);
    if (companyId !== state.erpSession?.company?.id || token !== apiToken()) return;
    const number = new Intl.NumberFormat('es-CO');
    if (visible()) showMasterNotice(`Importación completa. ${number.format(total)} revisados, ${number.format(creados)} creados, ${number.format(actualizados)} actualizados y ${number.format(vinculados)} vinculados.`);
    await refreshArticleMaster({includeUnits:true});
  } catch (error) {
    if (visible()) showMasterNotice(error.message || 'No fue posible importar el catálogo a Nexo.', true);
  } finally {
    masterArticleImports.delete(companyId);
    if (visible()) updateMasterArticleImport();
  }
}

function renderMasterView() {
  updateMasterArticleImport();
  elements.masterTable.closest('.master-catalog').classList.toggle('article-master',state.masterView==='articles');
  const context=getCompanyMasterData(); const data=context.data; const config=masterViewConfig[state.masterView];
  elements.masterClientPager.hidden=!['clients','articles'].includes(state.masterView);
  elements.masterClientPager.setAttribute('aria-label',state.masterView==='articles'?'Páginas de artículos':'Páginas de clientes');
  elements.masterViewTitle.textContent=config[0]; elements.masterViewSubtitle.textContent=config[1]; elements.addMasterRecord.textContent=state.masterView==='mappings'?'＋ Nueva homologación':'＋ Nuevo registro';
  const priceList=state.masterView==='price-list';
  elements.addMasterRecord.hidden=priceList;
  elements.masterStats.hidden=priceList;
  elements.masterSearch.hidden=false;
  elements.masterSearch.placeholder='Buscar en este maestro…';
  elements.masterTable.closest('.master-catalog').classList.toggle('price-list-master',priceList);
  if(priceList){window.erpPriceList.render();return;}
  elements.addMasterRecord.disabled=(state.masterView==='brands'&&Boolean(data.brandsError))||(state.masterView==='branches'&&Boolean(data.branchesError));
  renderMasterStats(data);
  const query=elements.masterSearch.value.trim().toLocaleLowerCase('es-CO');
  if(state.masterView==='clients'){
    if(data.clientsError){elements.masterTable.replaceChildren(emptyMessage(`No se pudieron consultar los clientes: ${data.clientsError}`));elements.masterClientPager.hidden=true;elements.masterCount.textContent='Consulta no disponible';return;}
    renderClientMasterTable(data);renderClientPager();
    const start=data.clientsPage?.total?(data.clientsPage.pagina-1)*data.clientsPage.tamano+1:0;
    const end=start?start+(data.clients||[]).length-1:0;
    elements.masterCount.textContent=`${start}–${end} de ${data.clientsPage?.total??0} clientes`;return;
  }
  if(state.masterView==='suppliers'){const count=renderSupplierMasterTable(data,query);elements.masterCount.textContent=`${count} ${config[2]}`;return;}
  if(state.masterView==='branches'){
    if(data.branchesError){elements.masterTable.replaceChildren(emptyMessage(`No se pudo consultar el catálogo de sucursales: ${data.branchesError}`));elements.masterCount.textContent='Consulta no disponible';return;}
    const rows=(data.branches||[]).filter(x=>!query||`${x.codigo} ${x.nombre}`.toLocaleLowerCase('es-CO').includes(query));
    const table=buildDataTable(['Código','Sucursal','Estado','Acciones'],rows.map(x=>[x.codigo,x.nombre,activeLabel(x.activa),'']));
    table.querySelectorAll('tbody tr').forEach((row,index)=>{if(!rows[index])return;const button=document.createElement('button');button.type='button';button.className='button secondary';button.textContent='Editar';button.addEventListener('click',()=>openMasterForm(rows[index]));row.lastElementChild.append(button);});
    elements.masterTable.replaceChildren(table);elements.masterCount.textContent=`${rows.length} sucursales`;return;
  }
  if(state.masterView==='articles'){renderArticleMasterPage(data,query);return;}
  if(state.masterView==='warehouses'){
    elements.addMasterRecord.textContent='Actualizar catálogo';
    elements.addMasterRecord.disabled=!state.apiContext;
    const catalog=state.apiContext?.warehouseCatalog;
    const message=warehouseCatalogMessage(catalog);
    if(message){
      elements.masterTable.replaceChildren(emptyMessage(message));
      elements.masterCount.textContent=catalog?.estado==='DISPONIBLE'?'0 bodegas':'';
      return;
    }
    elements.masterViewSubtitle.textContent='El alta de bodegas se realiza en la base de inventario conectada. Vincúlalas a una sucursal para usarlas en Nexo.';
    const warehouses=catalog.items.filter(x=>!query||foldSupplierSearch(`${x.codigo} ${x.nombre}`).includes(foldSupplierSearch(query)));
    const table=buildDataTable(['Código','Nombre','Sucursal','Ubicaciones','Tránsito','Estado','Acciones'],warehouses.map(x=>[
      x.codigo,x.nombre,(data.branches||[]).find(b=>String(b.id)===String(x.sucursalId))?.nombre||'—',
      x.bodegaId?(x.usaUbicaciones?'Sí':'No'):'—',x.bodegaId?(x.esTransito?'Sí':'No'):'—',
      !x.activa?'Inactiva':!x.bodegaId?'Pendiente de vincular':!x.sucursalId?'Pendiente de sucursal':'Vinculada',''
    ]));
    table.querySelectorAll('tbody tr').forEach((row,index)=>{
      const warehouse=warehouses[index];
      if(!warehouse?.activa)return;
      const edit=document.createElement('button');
      edit.type='button';edit.className='button secondary';edit.textContent=!warehouse.bodegaId?'Vincular':warehouse.sucursalId?'Editar vínculo':'Asignar sucursal';
      edit.onclick=()=>openMasterForm(warehouse);
      row.lastElementChild.append(edit);
      if(warehouse.bodegaId&&hasPermission('SEGURIDAD.PERMISOS.ADMINISTRAR')){
        row.lastElementChild.append(warehouseAccountsButton({id:warehouse.bodegaId,code:warehouse.codigo,name:warehouse.nombre}));
      }
    });
    elements.masterTable.replaceChildren(table);elements.masterCount.textContent=`${warehouses.length} bodegas`;return;
  }
  if(state.masterView==='brands'){
    if(data.brandsError){elements.masterTable.replaceChildren(emptyMessage(`No se pudo cargar el catálogo de marcas. Si acabas de actualizar, publica el backend preparado. ${data.brandsError}`));elements.masterCount.textContent='Consulta no disponible';return;}
    const brands=(data.brands||[]).filter(x=>!query||`${x.nombre} ${activeLabel(x.activa)}`.toLocaleLowerCase('es-CO').includes(query));
    const table=buildDataTable(['Marca','Referencias para reconocimiento','Estado','Acciones'],brands.map(x=>[x.nombre,x.referencias,activeLabel(x.activa),'']));
    table.querySelectorAll('tbody tr').forEach((row,index)=>{const brand=brands[index];if(!brand)return;const button=document.createElement('button');button.type='button';button.className='button secondary';button.textContent='Editar';button.addEventListener('click',()=>openMasterForm(brand));row.lastElementChild.append(button);});
    elements.masterTable.replaceChildren(table);elements.masterCount.textContent=`${brands.length} marcas`;return;
  }
  const source=masterRows(state.masterView,data); const rows=query?source.rows.filter(row=>row.join(' ').toLocaleLowerCase('es-CO').includes(query)):source.rows;
  elements.masterTable.replaceChildren(buildDataTable(source.headers,rows)); elements.masterCount.textContent=`${rows.length} ${config[2]}`;
}

function showMasterView(view) {
  if (!isMasterViewAllowed(view)) { routeToDefaultWorkspace(true); return; }
  hideWorkspaces();
  state.masterView=view; state.masterEditingArticleId=null; state.masterEditingSupplierId=null; showMasterNotice(''); elements.purchaseModule.hidden=true; elements.masterDataModule.hidden=false;elements.savedPurchasesModule.hidden=true;elements.accountsPayableModule.hidden=true;elements.inventoryModule.hidden=true;elements.advancedControlsModule.hidden=true;elements.securityModule.hidden=true;elements.savedPurchasesNav.classList.remove('active');elements.accountsPayableNav.classList.remove('active');elements.inventoryNav.classList.remove('active');elements.controlsNav.classList.remove('active');elements.securityAdminNav.classList.remove('active');
  document.querySelector('.breadcrumb span').textContent='Maestros'; elements.breadcrumbCurrent.textContent=masterViewConfig[view][0];
  document.querySelectorAll('[data-registration-mode],[data-inventory-view]').forEach(x=>x.classList.remove('active'));
  document.querySelectorAll('[data-master-view]').forEach(x=>x.classList.toggle('active',x.dataset.masterView===view));
  elements.masterSearch.value='';
  renderMasterView();
  if(view==='price-list')void window.erpPriceList.open();
  if(view==='clients')void loadClientMasterPage(1);
  window.scrollTo({top:0,behavior:'smooth'});
  if (view === 'articles') {
    if (masterArticleImports.has(state.erpSession?.company?.id)) showMasterNotice('La importación del catálogo está en curso.');
    void refreshArticleMaster();
  }
}

function securityBase(){return `/api/v1/companies/${state.erpSession.company.id}/security`;}
function securityCheckbox(value,title,subtitle,checked=false,critical=false){
  const label=document.createElement('label');label.className='security-check-option';
  const input=document.createElement('input');input.type='checkbox';input.value=String(value);input.checked=checked;
  const copy=document.createElement('span');const strong=document.createElement('strong');strong.textContent=title;if(critical)strong.classList.add('permission-critical');
  const small=document.createElement('small');small.textContent=subtitle;copy.append(strong,small);label.append(input,copy);return label;
}
async function loadSecurityData(){
  if(state.runtimeMode!=='api'||!state.erpSession?.api)throw new Error('La administración de seguridad solo está disponible con la API ERP.');
  const company=state.erpSession.company.id,token=apiToken();
  const [users,roles,permissions]=await Promise.all([apiRequest(`${securityBase()}/users`),apiRequest(`${securityBase()}/roles`),apiRequest(`${securityBase()}/permissions`)]);
  if(company!==state.erpSession?.company?.id||token!==apiToken())throw new Error('Cambió la sesión o empresa durante la consulta. Actualiza la pantalla.');
  state.securityData={users,roles,permissions};return state.securityData;
}
function securityAction(label,action,id){const button=document.createElement('button');button.type='button';button.textContent=label;button.dataset.securityAction=action;button.dataset.id=String(id);return button;}
function renderSecurityStats(){
  const data=state.securityData;const values=[['Usuarios',data.users.length],['Accesos activos',data.users.filter(x=>x.accesoActivo&&x.activoGlobal).length],['Roles disponibles',data.roles.length],['Permisos configurados',data.permissions.length]];
  elements.securityStats.replaceChildren();values.forEach(([label,value])=>{const card=document.createElement('article');const strong=document.createElement('strong');strong.textContent=value;const span=document.createElement('span');span.textContent=label;card.append(strong,span);elements.securityStats.append(card);});
}
function renderSecurityUsers(){
  const table=document.createElement('table');const head=document.createElement('thead');head.innerHTML='<tr><th>Usuario</th><th>Estado</th><th>Roles en la empresa</th><th>Acciones</th></tr>';const body=document.createElement('tbody');
  state.securityData.users.forEach(user=>{const row=document.createElement('tr');const identity=document.createElement('td');identity.className='security-user-name';const strong=document.createElement('strong');strong.textContent=user.nombreCompleto;const small=document.createElement('small');small.textContent=user.correo;identity.append(strong,small);const status=document.createElement('td');const badge=document.createElement('span');const enabled=user.activoGlobal&&user.accesoActivo;badge.className=`security-badge${enabled?'':' inactive'}`;badge.textContent=enabled?'ACTIVO':'SIN ACCESO';status.append(badge);const roles=document.createElement('td');roles.className='security-role-list';user.roles.forEach(role=>{const tag=document.createElement('span');tag.textContent=role.nombre;roles.append(tag);});if(!user.roles.length)roles.textContent='Sin roles activos';const actions=document.createElement('td');actions.className='security-actions';actions.append(securityAction('Editar acceso','edit-user',user.usuarioId),securityAction('Contraseña','password',user.usuarioId));row.append(identity,status,roles,actions);body.append(row);});
  if(!state.securityData.users.length){const row=document.createElement('tr');const cell=document.createElement('td');cell.colSpan=4;cell.className='empty';cell.textContent='Aún no hay usuarios vinculados a esta empresa.';row.append(cell);body.append(row);}table.append(head,body);elements.securityTable.replaceChildren(table);
}
function renderSecurityRoles(){
  const permissionById=new Map(state.securityData.permissions.map(x=>[String(x.permisoId),x]));const table=document.createElement('table');const head=document.createElement('thead');head.innerHTML='<tr><th>Rol</th><th>Código</th><th>Permisos</th><th>Acciones</th></tr>';const body=document.createElement('tbody');
  state.securityData.roles.forEach(role=>{const row=document.createElement('tr');const name=document.createElement('td');name.textContent=role.nombre;const code=document.createElement('td');code.textContent=role.codigo;const permissions=document.createElement('td');permissions.textContent=role.permisoIds.length?`${role.permisoIds.length} · ${[...new Set(role.permisoIds.map(id=>permissionById.get(String(id))?.modulo).filter(Boolean).map(accountingDisplayText))].join(', ')}`:'Sin permisos';const actions=document.createElement('td');actions.className='security-actions';if(state.erpSession.superAdmin)actions.append(securityAction('Editar permisos','edit-role',role.rolId));else actions.textContent='Solo superadministrador';row.append(name,code,permissions,actions);body.append(row);});table.append(head,body);elements.securityTable.replaceChildren(table);
}
function renderSecurityView(){
  if(state.securityView==='companies'){renderCompanyMaster();return;}
  if(!state.securityData)return;const users=state.securityView==='users';elements.securityViewKicker.textContent=users?'ACCESO POR EMPRESA':'AUTORIZACIÓN POR ROL';elements.securityViewTitle.textContent=users?'Usuarios autorizados':'Roles y permisos';elements.securityViewSubtitle.textContent=users?'Cada usuario debe tener al menos un rol dentro de esta empresa.':'Los roles agrupan permisos operativos y se reutilizan al asignar usuarios.';elements.addSecurityRecord.textContent=users?'＋ Nuevo usuario':'＋ Nuevo rol';elements.addSecurityRecord.hidden=!users&&!state.erpSession.superAdmin;document.querySelectorAll('[data-security-view]').forEach(x=>x.classList.toggle('active',x.dataset.securityView===state.securityView));renderSecurityStats();users?renderSecurityUsers():renderSecurityRoles();elements.securityStatus.textContent=`${state.securityData.users.length} usuarios · ${state.securityData.roles.length} roles`;
}
async function refreshSecurity(){if(state.securityView==='companies'){await loadCompanyMaster();return;}const stateCard=elements.securityStatus.closest('.module-state');elements.securityStatus.textContent='Cargando seguridad…';elements.securityNotice.hidden=true;try{await loadSecurityData();stateCard?.classList.add('ready');renderSecurityView();}catch(error){stateCard?.classList.remove('ready');elements.securityTable.replaceChildren();elements.securityStatus.textContent='Acceso no disponible';elements.securityNotice.textContent=error.message;elements.securityNotice.hidden=false;}}
function showSecurityView(view='users'){
  if(view==='companies'&&!state.erpSession?.superAdmin)return;
  configureCompanyMasterWorkspace(view==='companies');
  if (!hasPermission('SEGURIDAD.PERMISOS.ADMINISTRAR')) { routeToDefaultWorkspace(true); return; }
  state.securityView=view;elements.purchaseModule.hidden=true;elements.masterDataModule.hidden=true;elements.savedPurchasesModule.hidden=true;elements.accountsPayableModule.hidden=true;elements.inventoryModule.hidden=true;elements.advancedControlsModule.hidden=true;elements.securityModule.hidden=false;elements.savedPurchasesNav.classList.remove('active');elements.accountsPayableNav.classList.remove('active');elements.inventoryNav.classList.remove('active');elements.controlsNav.classList.remove('active');elements.securityAdminNav.classList.add('active');document.querySelector('.breadcrumb span').textContent='Administración';elements.breadcrumbCurrent.textContent='Usuarios y permisos';document.querySelectorAll('[data-registration-mode],[data-master-view],[data-inventory-view]').forEach(x=>x.classList.remove('active'));elements.companiesAdminNav.classList.toggle('active',view==='companies');if(view==='companies'){renderCompanyMaster();void loadCompanyMaster();}else if(state.securityData)renderSecurityView();else void refreshSecurity();window.scrollTo({top:0,behavior:'smooth'});
}
function fillSecurityRoles(selected=[]){const chosen=new Set(selected.map(String));elements.securityUserRoles.replaceChildren();state.securityData.roles.forEach(role=>elements.securityUserRoles.append(securityCheckbox(role.rolId,role.nombre,role.codigo,chosen.has(String(role.rolId)))));}
async function openSecurityUser(user=null){
  state.securityEditingUserId=user?.usuarioId||null;elements.securityUserForm.reset();elements.securityUserError.hidden=true;elements.securityUserIdentity.hidden=Boolean(user);elements.securityUserIdentity.querySelectorAll('input').forEach(input=>input.disabled=Boolean(user));$('#securityUserDialogTitle').textContent=user?'Editar acceso':'Nuevo usuario';$('#securityUserDialogSubtitle').textContent=user?`${user.nombreCompleto} · ${user.correo}`:'Asigna su empresa y sus roles. Ingresará directamente a esa empresa.';elements.securityUserForm.elements.accesoActivo.checked=user?.accesoActivo??true;fillSecurityRoles(user?.roles.map(x=>x.rolId)||[]);
  const select=$('#securityUserCompany'),company=state.erpSession.company;
  select.replaceChildren(new Option(company.name,company.id));select.value=company.id;select.disabled=true;
  openErpDialog(elements.securityUserDialog);
  if(!user&&state.erpSession.superAdmin){try{const companies=await apiRequest('/api/v1/companies');if(!elements.securityUserDialog.open||state.securityEditingUserId||state.erpSession?.company?.id!==company.id)return;select.replaceChildren(...companies.map(c=>new Option(c.razonSocial,c.empresaId)));select.value=company.id;select.disabled=false;}catch(error){elements.securityUserError.textContent=error.message;elements.securityUserError.hidden=false;}}
}
function fillRolePermissions(selected=[]){
  const chosen=new Set(selected.map(String));elements.securityRolePermissions.replaceChildren();const groups=Object.groupBy?Object.groupBy(state.securityData.permissions,x=>x.modulo):state.securityData.permissions.reduce((all,x)=>{(all[x.modulo]??=[]).push(x);return all;},{});
  Object.entries(groups).forEach(([module,permissions])=>{const group=document.createElement('section');group.className='permission-group';const title=document.createElement('strong');title.textContent=accountingDisplayText(module);const grid=document.createElement('div');grid.className='permission-group-grid';permissions.forEach(permission=>grid.append(securityCheckbox(permission.permisoId,accountingDisplayText(permission.nombre),permission.codigo,chosen.has(String(permission.permisoId)),permission.esCritico)));group.append(title,grid);elements.securityRolePermissions.append(group);});
}
function openSecurityRole(role=null){state.securityEditingRoleId=role?.rolId||null;elements.securityRoleForm.reset();elements.securityRoleError.hidden=true;$('#securityRoleDialogTitle').textContent=role?'Editar rol':'Nuevo rol';elements.securityRoleForm.elements.codigo.value=role?.codigo||'';elements.securityRoleForm.elements.nombre.value=role?.nombre||'';fillRolePermissions(role?.permisoIds||[]);openErpDialog(elements.securityRoleDialog);}
async function saveSecurityUser(event){
  event.preventDefault();elements.securityUserError.hidden=true;const roleIds=[...elements.securityUserRoles.querySelectorAll('input:checked')].map(x=>Number(x.value));const edit=Boolean(state.securityEditingUserId);const data=new FormData(elements.securityUserForm);const payload=edit?{accesoActivo:elements.securityUserForm.elements.accesoActivo.checked,rolIds:roleIds}:{correo:String(data.get('correo')||'').trim(),nombreCompleto:String(data.get('nombreCompleto')||'').trim(),password:String(data.get('password')||''),accesoActivo:elements.securityUserForm.elements.accesoActivo.checked,rolIds:roleIds};
  const submit=elements.securityUserForm.querySelector('[type="submit"]');submit.disabled=true;
  try{if(!roleIds.length)throw new Error('Selecciona al menos un rol.');const target=edit?state.erpSession.company.id:$('#securityUserCompany').value;if(!target)throw new Error('Selecciona la empresa del usuario.');if(!state.erpSession.superAdmin&&String(target)!==String(state.erpSession.company.id))throw new Error('Solo puedes crear usuarios de tu empresa.');await apiRequest(`/api/v1/companies/${target}/security/users${edit?`/${state.securityEditingUserId}`:''}`,{method:edit?'PUT':'POST',body:JSON.stringify(payload)});const companyName=$('#securityUserCompany').selectedOptions[0].textContent;closeErpDialog(elements.securityUserDialog);await refreshSecurity();elements.securityNotice.textContent=`Usuario guardado en ${companyName}. Su empresa no se escoge al iniciar sesión.`;elements.securityNotice.hidden=false;}catch(error){elements.securityUserError.textContent=error.message;elements.securityUserError.hidden=false;}finally{submit.disabled=false;}
}
async function saveSecurityRole(event){event.preventDefault();elements.securityRoleError.hidden=true;const data=new FormData(elements.securityRoleForm);const permissionIds=[...elements.securityRolePermissions.querySelectorAll('input:checked')].map(x=>Number(x.value));const payload={codigo:String(data.get('codigo')||'').trim(),nombre:String(data.get('nombre')||'').trim(),permisoIds:permissionIds};try{const edit=Boolean(state.securityEditingRoleId);await apiRequest(`${securityBase()}/roles${edit?`/${state.securityEditingRoleId}`:''}`,{method:edit?'PUT':'POST',body:JSON.stringify(payload)});closeErpDialog(elements.securityRoleDialog);await refreshSecurity();}catch(error){elements.securityRoleError.textContent=error.message;elements.securityRoleError.hidden=false;}}
function openSecurityPassword(user){state.securityPasswordUserId=user.usuarioId;elements.securityPasswordForm.reset();elements.securityPasswordError.hidden=true;$('#securityPasswordDialogTitle').textContent=`Contraseña de ${user.nombreCompleto}`;openErpDialog(elements.securityPasswordDialog);}
async function saveSecurityPassword(event){event.preventDefault();elements.securityPasswordError.hidden=true;try{await apiRequest(`${securityBase()}/users/${state.securityPasswordUserId}/password`,{method:'PUT',body:JSON.stringify({password:new FormData(elements.securityPasswordForm).get('password')})});closeErpDialog(elements.securityPasswordDialog);elements.securityNotice.textContent='Contraseña actualizada. Las sesiones anteriores del usuario fueron cerradas.';elements.securityNotice.hidden=false;}catch(error){elements.securityPasswordError.textContent=error.message;elements.securityPasswordError.hidden=false;}}

function savedPurchaseEffectiveState(entry){
  if(entry.estado==='REVERTIDO'||entry.recepcionEstado==='REVERTIDA')return 'REVERTIDA';
  if(entry.estado==='RECHAZADO')return 'ANULADA';
  if(entry.recepcionEstado==='CONTABILIZADA')return 'CONTABILIZADA';
  if(entry.recepcionMercanciaId)return 'PENDIENTE DE CONTABILIZAR';
  return entry.estado==='VALIDADO'?'PREPARADA':entry.estado;
}
function renderSavedPurchaseStats(){
  const rows=state.savedPurchaseDocuments;const values=[['Documentos',rows.length],['Borradores',rows.filter(x=>savedPurchaseEffectiveState(x)==='BORRADOR').length],['Pendientes',rows.filter(x=>savedPurchaseEffectiveState(x)==='PENDIENTE DE CONTABILIZAR').length],['Contabilizados',rows.filter(x=>savedPurchaseEffectiveState(x)==='CONTABILIZADA').length]];
  elements.savedPurchasesStats.replaceChildren();values.forEach(([label,value])=>{const card=document.createElement('article');const strong=document.createElement('strong');strong.textContent=value;const span=document.createElement('span');span.textContent=label;card.append(strong,span);elements.savedPurchasesStats.append(card);});
}
function renderSavedPurchases(){
  const table=document.createElement('table');const head=document.createElement('thead');head.innerHTML='<tr><th>Documento</th><th>Proveedor</th><th>Fecha</th><th>Pago</th><th>Total</th><th>Seriales</th><th>Estado</th><th></th></tr>';const body=document.createElement('tbody');
  state.savedPurchaseDocuments.forEach(entry=>{const row=document.createElement('tr');const identity=document.createElement('td');identity.className='saved-document-identity';const strong=document.createElement('strong');strong.textContent=entry.numeroDocumento;const small=document.createElement('small');small.textContent=`${entry.tipoDocumento} · ${entry.fuente}`;identity.append(strong,small);const supplier=document.createElement('td');supplier.textContent=`${entry.proveedor} · ${entry.proveedorIdentificacion}`;const date=document.createElement('td');date.textContent=entry.fechaDocumento;const payment=document.createElement('td');payment.textContent=entry.condicionPago==='CREDITO'?'Crédito':'Contado';const total=document.createElement('td');total.textContent=manualCurrency(entry.totalPagar);const serials=document.createElement('td');serials.textContent=entry.unidadesSerializadas;const status=document.createElement('td');const badge=document.createElement('span');const effective=savedPurchaseEffectiveState(entry);badge.className=`saved-purchase-badge state-${effective.toLowerCase().replaceAll(' ','-')}`;badge.textContent=effective;status.append(badge);const action=document.createElement('td');const open=document.createElement('button');open.type='button';open.className='button secondary';open.dataset.savedPurchaseId=entry.documentoProveedorId;open.textContent='Abrir';action.append(open);row.append(identity,supplier,date,payment,total,serials,status,action);body.append(row);});
  if(!state.savedPurchaseDocuments.length){const row=document.createElement('tr');const cell=document.createElement('td');cell.colSpan=8;cell.className='empty';cell.textContent='No hay entradas guardadas con estos filtros.';row.append(cell);body.append(row);}table.append(head,body);elements.savedPurchasesTable.replaceChildren(table);renderSavedPurchaseStats();elements.savedPurchasesStatus.textContent=`${state.savedPurchaseDocuments.length} entradas consultadas`;
}
let savedPurchasesRefreshVersion=0;
async function refreshSavedPurchases(){
  const request=++savedPurchasesRefreshVersion;
  const companyId=state.erpSession?.company?.id;
  const current=()=>request===savedPurchasesRefreshVersion&&companyId===state.erpSession?.company?.id;
  elements.savedPurchasesStatus.textContent='Consultando entradas…';elements.savedPurchasesNotice.hidden=true;
  try{if(state.runtimeMode!=='api'||!state.erpSession?.api)throw new Error('Esta bandeja requiere el modo API ERP.');const params=new URLSearchParams();if(elements.savedPurchasesSearch.value.trim())params.set('q',elements.savedPurchasesSearch.value.trim());if(elements.savedPurchasesState.value)params.set('estado',elements.savedPurchasesState.value);const documents=await apiRequest(`/api/v1/companies/${companyId}/supplier-documents?${params}`);if(!current())return;state.savedPurchaseDocuments=documents;renderSavedPurchases();}
  catch(error){if(!current())return;elements.savedPurchasesStatus.textContent='No fue posible consultar';elements.savedPurchasesNotice.textContent=error.message;elements.savedPurchasesNotice.hidden=false;}
}
function savedPurchaseSerialRows(detail){return detail.lineas.flatMap(line=>line.seriales.map(serial=>[line.numeroLinea,line.codigoArticulo||line.codigoExterno||'—',line.descripcion,serial.numeroUnidad,serial.serial||'—',serial.motor||'—',serial.chasis||'—',serial.vin||'—',serial.color||'—',serial.modelo||'—']));}
let savedPurchaseDetailVersion=0;
async function openSavedPurchase(documentId){
  const request=++savedPurchaseDetailVersion,company=state.erpSession?.company?.id;
  const current=()=>request===savedPurchaseDetailVersion&&company===state.erpSession?.company?.id;
  elements.savedPurchaseDetail.hidden=false;elements.savedPurchaseDetail.replaceChildren(emptyMessage('Cargando el detalle y sus seriales…'));
  try{const detail=await apiRequest('/api/v1/companies/'+company+'/supplier-documents/'+documentId+'/detail',{cache:'no-store'});if(!current())return;state.savedPurchaseDetail=detail;renderSavedPurchaseDetail();elements.savedPurchaseDetail.scrollIntoView({behavior:'smooth',block:'start'});}catch(error){if(current())elements.savedPurchaseDetail.replaceChildren(emptyMessage(error.message));}
}
async function printSavedPurchaseEntry(documentId){
  try{
    const detail=await apiRequest(`/api/v1/companies/${state.erpSession.company.id}/supplier-documents/${documentId}/detail`);
    window.purchaseEntryPrint.print(detail,state.erpSession.company);
  }catch(error){showError(`La entrada permanece guardada, pero no se pudo abrir la impresión: ${error.message}. Puedes reimprimirla desde Entradas guardadas.`);}
}
function renderSavedPurchaseDetail(){
  const detail=state.savedPurchaseDetail;if(!detail)return;const entry=detail.documento;const inventoryLines=detail.lineas.filter(x=>x.clasificacion==='INVENTARIO');const serviceLines=detail.lineas.filter(x=>x.clasificacion==='SERVICIO_GASTO');const panel=elements.savedPurchaseDetail;panel.replaceChildren();
  const heading=document.createElement('div');heading.className='saved-detail-heading';const copy=document.createElement('div');const kicker=document.createElement('span');kicker.textContent='DETALLE DE LA ENTRADA';const title=document.createElement('h2');title.textContent=`${entry.tipoDocumento} ${entry.numeroDocumento}`;const subtitle=document.createElement('p');subtitle.textContent=`${entry.proveedor} · ${entry.proveedorIdentificacion} · ${manualCurrency(entry.totalPagar)}`;copy.append(kicker,title,subtitle);const close=document.createElement('button');close.type='button';close.className='button secondary';close.textContent='Cerrar detalle';close.addEventListener('click',()=>{panel.hidden=true;state.savedPurchaseDetail=null;});heading.append(copy);if(detail.lineas.some(x=>x.clasificacion==='INVENTARIO')){const print=document.createElement('button');print.type='button';print.className='button secondary';print.textContent='Imprimir entrada';print.addEventListener('click',()=>void printSavedPurchaseEntry(entry.documentoProveedorId));heading.append(print);}window.purchaseEntryReversal?.attach(heading,detail,async()=>{await Promise.all([refreshSavedPurchases(),loadApiCompanyContext()]);if(state.savedPurchaseDetail?.documento.documentoProveedorId===entry.documentoProveedorId)await openSavedPurchase(entry.documentoProveedorId);});heading.append(close);panel.append(heading);
  const status=document.createElement('div');status.className='workflow-status';status.innerHTML=`<span>Documento<strong>${entry.estado}</strong></span><span>Recepción<strong>${entry.recepcionEstado||'Sin preparar'}</strong></span>${serviceLines.length?`<span>Servicios<strong>${entry.causacionEstado||'Sin preparar'}</strong></span>`:''}<span>Pago<strong>${entry.condicionPago==='CREDITO'?`Crédito · ${entry.diasCredito} días`:'Contado'}</strong></span><span>Seriales<strong>${entry.unidadesSerializadas}</strong></span><span>XML<strong>${entry.xmlOriginalGuardado?'Guardado':'No aplica'}</strong></span>`;panel.append(status);
  panel.append(invoiceCard('Artículos y servicios',`${detail.lineas.length} líneas guardadas`,buildDataTable(['Línea','Artículo','Descripción','Clasificación','Cantidad','Unidad','Precio','Descuento','IVA','Retención','Total'],detail.lineas.map(x=>[x.numeroLinea,x.codigoArticulo||x.codigoExterno||'—',x.descripcion,x.clasificacion,x.cantidad,x.unidad||'—',manualCurrency(x.precioUnitario),manualCurrency(x.descuento),manualCurrency(x.impuesto),manualCurrency(x.retencion),manualCurrency(x.totalNeto)])),'saved-detail-lines'));
  const serialRows=savedPurchaseSerialRows(detail);panel.append(invoiceCard('Seriales de motos',serialRows.length?`${serialRows.length} unidades identificadas desde el borrador`:'Este documento no contiene unidades serializadas',serialRows.length?buildDataTable(['Línea','Artículo','Descripción','Moto #','Serial','Motor','Chasis','VIN','Color','Modelo'],serialRows):emptyMessage('No se guardaron seriales, motores, chasis o VIN.'),'serials-card saved-detail-serials'));
  if(entry.estado==='RECHAZADO'||entry.estado==='REVERTIDO'||['CONTABILIZADA','REVERTIDA'].includes(entry.recepcionEstado)){const complete=document.createElement('p');complete.className='saved-detail-result';complete.textContent=entry.estado==='REVERTIDO'||entry.recepcionEstado==='REVERTIDA'?'Entrada revertida. Se conservan el documento, los seriales y sus movimientos para consulta. Usa Ver reversión para revisar el contrasiento.':entry.estado==='RECHAZADO'?'Este borrador fue anulado y se conserva únicamente para auditoría.':`Entrada contabilizada${entry.recepcionNumero?` como ${entry.recepcionNumero}`:''}. Consulta sus bodegas actuales y antigüedad en Inventarios → Edad de artículos.`;panel.append(complete);if(entry.recepcionEstado==='CONTABILIZADA')appendInvoiceTransfer(panel,entry);return;}
  const actions=document.createElement('div');actions.className='saved-detail-actions';
  if(inventoryLines.length){
    const controls=document.createElement('div');controls.className='workflow-controls';const warehouse=document.createElement('select');warehouse.append(new Option('Selecciona bodega…',''));(state.apiContext?.warehouses||[]).forEach(x=>warehouse.add(new Option(`${x.codigo} · ${x.nombre}`,x.bodegaId)));const period=document.createElement('select');period.append(new Option('Selecciona periodo…',''));(state.apiContext?.periods||[]).forEach(x=>period.add(new Option(`${x.codigo} · ${x.estado}`,x.periodoInventarioId)));const date=document.createElement('input');date.type='date';date.value=accountingToday();const field=(text,input)=>{const label=document.createElement('label');label.className='workflow-field';const span=document.createElement('span');span.textContent=text;label.append(span,input);return label;};const invoiceDate=document.createElement('input');invoiceDate.type='date';invoiceDate.value=entry.fechaDocumento;invoiceDate.readOnly=true;const warehouseField=field('Bodega',warehouse);warehouseField.hidden=Boolean(entry.recepcionMercanciaId);controls.append(warehouseField,field('Fecha de factura',invoiceDate),field('Fecha contable',date));panel.append(controls);
    let prepareOnly=null;if(!entry.recepcionMercanciaId){prepareOnly=document.createElement('button');prepareOnly.type='button';prepareOnly.className='button secondary';prepareOnly.textContent='Preparar para recepción física';prepareOnly.disabled=!warehouse.value||!period.value;prepareOnly.addEventListener('click',async()=>{try{prepareOnly.disabled=true;prepareOnly.textContent='Preparando…';const prepared=await prepareSupplierDocumentForReceipt(entry.documentoProveedorId,{hasInventory:true,hasServices:serviceLines.length>0,bodegaId:warehouse.value,periodoInventarioId:period.value,fechaContable:date.value,numeroDocumento:entry.numeroDocumento});await Promise.all([refreshSavedPurchases(),loadApiCompanyContext()]);await openSavedPurchase(entry.documentoProveedorId);showSuccess(prepared.recepcionMercanciaId?'Borrador preparado para recepción física. El auxiliar ya puede verlo.':'Documento preparado.');}catch(error){showError(`No fue posible preparar la recepción. ${error.message}`);prepareOnly.disabled=false;prepareOnly.textContent='Preparar para recepción física';}});actions.append(prepareOnly);}
    const post=document.createElement('button');post.type='button';post.className='button primary large';post.textContent=entry.recepcionMercanciaId?'Contabilizar entrada':'Preparar y contabilizar entrada';post.disabled=!entry.recepcionMercanciaId&&(!warehouse.value||!period.value);const validate=()=>{const missing=!period.value||(!entry.recepcionMercanciaId&&!warehouse.value);post.disabled=missing;if(prepareOnly)prepareOnly.disabled=missing;};warehouse.addEventListener('change',validate);period.addEventListener('change',validate);
    bindReceiptAccountingDate(date,period,panel,validate);
    post.addEventListener('click',async()=>{if(!window.confirm(`Se afectarán las existencias y el Kardex con la factura ${entry.numeroDocumento}. Cuando todos sus procesos queden contabilizados también se generará la cuenta por pagar al proveedor. ¿Deseas continuar?`))return;try{if(!receiptPeriodForDate(date.value))throw new Error('Abre el período de la fecha contable antes de contabilizar.');post.disabled=true;post.textContent='Contabilizando…';let receiptId=entry.recepcionMercanciaId;if(!receiptId){const prepared=await prepareSupplierDocumentForReceipt(entry.documentoProveedorId,{hasInventory:true,hasServices:serviceLines.length>0,bodegaId:warehouse.value,periodoInventarioId:period.value,fechaContable:date.value,numeroDocumento:entry.numeroDocumento});receiptId=prepared.recepcionMercanciaId;}const posted=await apiRequest(`/api/v1/companies/${state.erpSession.company.id}/receipts/${receiptId}/post`,{method:'POST',body:JSON.stringify({fechaContable:date.value,correlationId:crypto.randomUUID?crypto.randomUUID():null})});await Promise.all([refreshSavedPurchases(),loadApiCompanyContext()]);await openSavedPurchase(entry.documentoProveedorId);showSuccess(accountingDisplayText(posted.zeus?.mensaje||'Entrada guardada en Nexo.'));await printSavedPurchaseEntry(entry.documentoProveedorId);}catch(error){showError(`No fue posible contabilizar la entrada. ${error.message}`);post.disabled=false;post.textContent=entry.recepcionMercanciaId?'Contabilizar entrada':'Preparar y contabilizar entrada';}});actions.append(post);
  }
  if(entry.estado==='BORRADOR'&&!entry.recepcionMercanciaId&&!entry.causacionServicioId){const reject=document.createElement('button');reject.type='button';reject.className='button danger';reject.textContent='Anular borrador';reject.addEventListener('click',async()=>{if(!window.confirm(`¿Anular el borrador ${entry.numeroDocumento}?`))return;try{reject.disabled=true;await apiRequest(`/api/v1/companies/${state.erpSession.company.id}/supplier-documents/${entry.documentoProveedorId}/reject`,{method:'POST',body:'{}'});await refreshSavedPurchases();await openSavedPurchase(entry.documentoProveedorId);}catch(error){showError(error.message);reject.disabled=false;}});actions.append(reject);}panel.append(actions);
  if(serviceLines.length){const note=document.createElement('p');note.className='workflow-notice';note.textContent='Las líneas de servicios se conservan en su causación y deben completar la asignación contable correspondiente.';panel.append(note);}
}
function showSavedPurchases(){
  if (!canUseSavedPurchases()) { routeToDefaultWorkspace(true); return; }
  elements.purchaseModule.hidden=true;elements.masterDataModule.hidden=true;elements.savedPurchasesModule.hidden=false;elements.accountsPayableModule.hidden=true;elements.inventoryModule.hidden=true;elements.advancedControlsModule.hidden=true;elements.securityModule.hidden=true;elements.accountsPayableNav.classList.remove('active');elements.inventoryNav.classList.remove('active');elements.controlsNav.classList.remove('active');elements.securityAdminNav.classList.remove('active');document.querySelector('.breadcrumb span').textContent='Compras';elements.breadcrumbCurrent.textContent='Entradas guardadas';document.querySelectorAll('[data-registration-mode],[data-master-view],[data-inventory-view]').forEach(x=>x.classList.remove('active'));elements.savedPurchasesNav.classList.add('active');elements.savedPurchaseDetail.hidden=true;if(!state.apiContext&&state.runtimeMode==='api'&&state.erpSession?.api)void loadApiCompanyContext();void refreshSavedPurchases();window.scrollTo({top:0,behavior:'smooth'});
}

function populateAccountsPayableSuppliers(){
  const selected=elements.accountsPayableSupplier.value;elements.accountsPayableSupplier.replaceChildren(new Option('Todos los proveedores',''));
  (state.apiContext?.masterData?.suppliers||[]).filter(x=>x.active!==false).sort((a,b)=>a.name.localeCompare(b.name,'es')).forEach(x=>elements.accountsPayableSupplier.add(new Option(`${x.name} · ${x.identification}`,x.id)));
  if([...elements.accountsPayableSupplier.options].some(x=>x.value===selected))elements.accountsPayableSupplier.value=selected;
}
function renderAccountsPayable(){ renderPayableDashboard(); }
let accountsPayableRequest=0;
async function refreshAccountsPayable(){
  const request=++accountsPayableRequest,companyId=state.erpSession?.company?.id;
  const isCurrent=()=>request===accountsPayableRequest&&String(state.erpSession?.company?.id)===String(companyId);
  elements.accountsPayableStatus.textContent='Consultando cartera…';elements.accountsPayableNotice.hidden=true;
  $('#openPaymentReport').disabled=true;
  try{if(state.runtimeMode!=='api'||!state.erpSession?.api)throw new Error('La cartera de proveedores requiere el modo API ERP.');const params=new URLSearchParams();if(elements.accountsPayableSupplier.value)params.set('terceroId',elements.accountsPayableSupplier.value);if(elements.accountsPayableSearch.value.trim())params.set('q',elements.accountsPayableSearch.value.trim());if(elements.accountsPayableState.value)params.set('estado',elements.accountsPayableState.value);if(elements.accountsPayableFrom.value)params.set('desde',elements.accountsPayableFrom.value);if(elements.accountsPayableTo.value)params.set('hasta',elements.accountsPayableTo.value);const data=await apiRequest(`/api/v1/companies/${companyId}/accounts-payable?${params}`);if(!isCurrent())return false;state.accountsPayable=data;renderAccountsPayable();return true;}
  catch(error){if(!isCurrent())return false;elements.accountsPayableStatus.textContent='No fue posible consultar';elements.accountsPayableNotice.textContent=error.message;elements.accountsPayableNotice.hidden=false;return false;}
  finally{if(isCurrent())$('#openPaymentReport').disabled=false;}
}
function showAccountsPayable(){
  if(!canUseAccountsPayable()){routeToDefaultWorkspace(true);return;}hideWorkspaces();elements.accountsPayableModule.hidden=false;elements.savedPurchasesNav.classList.remove('active');elements.accountsPayableNav.classList.add('active');elements.inventoryNav.classList.remove('active');elements.controlsNav.classList.remove('active');elements.securityAdminNav.classList.remove('active');document.querySelector('.breadcrumb span').textContent='Compras';elements.breadcrumbCurrent.textContent='Cuentas por pagar';document.querySelectorAll('[data-registration-mode],[data-master-view],[data-inventory-view]').forEach(x=>x.classList.remove('active'));populateAccountsPayableSuppliers();void refreshAccountsPayable();window.scrollTo({top:0,behavior:'smooth'});
}

const inventoryDemo={
  stock:[{bodega:'Bodega principal',ubicacion:'PISO-MOTOS',codigo:'357683',descripcion:'Motocicleta XR190L2.0',numeroLote:'—',fechaVencimiento:null,existencia:4,valorTotal:38779828,costoPromedio:9694957},{bodega:'Bodega principal',ubicacion:'REP-A1',codigo:'REP-MOTO',descripcion:'Repuesto de motocicleta',numeroLote:'LT-2608',fechaVencimiento:'2027-02-28',existencia:18,valorTotal:2240000,costoPromedio:124444.44}],
  kardex:[{fechaContable:'2026-08-16',tipoMovimiento:'COMPRA',numeroDocumento:'FV-98251',bodega:'Bodega principal',codigo:'357683',descripcion:'Motocicleta XR190L2.0',entrada:4,salida:0,costoUnitario:9694957,valorMovimiento:38779828,existenciaPosterior:4},{fechaContable:'2026-08-15',tipoMovimiento:'COMPRA',numeroDocumento:'FV-98170',bodega:'Bodega principal',codigo:'REP-MOTO',descripcion:'Repuesto de motocicleta',entrada:20,salida:0,costoUnitario:124444.44,valorMovimiento:2488888.8,existenciaPosterior:20}],
  serials:[{codigo:'357683',descripcion:'Motocicleta XR190L2.0',estado:'DISPONIBLE',bodega:'Bodega principal',serial:'XR190-000184',motor:'KD05E-9102841',chasis:'9FMKD0504TB001841',vin:'9FMKD0504TB001841',placa:'—'},{codigo:'357683',descripcion:'Motocicleta XR190L2.0',estado:'EN_TRANSITO',bodega:'Bodega tránsito',serial:'XR190-000185',motor:'KD05E-9102842',chasis:'9FMKD0506TB001842',vin:'9FMKD0506TB001842',placa:'—'}],
  expiry:[{bodega:'Bodega principal',codigo:'REP-MOTO',descripcion:'Repuesto de motocicleta',numeroLote:'LT-2608',fechaVencimiento:'2027-02-28',diasParaVencer:196,estado:'PRÓXIMO',existencia:18}],
};
const warehouseIssueDemo=[
  {recepcionMercanciaRevisionUnidadId:9001,recepcionMercanciaId:501,recepcionNumero:'REC-FV-98251',documentoProveedorId:301,tipoDocumento:'FACTURA',numeroDocumento:'FV-98251',proveedor:'Motos Andinas SAS',fechaDocumento:'2026-08-28',fechaContable:'2026-08-28',bodega:'Bodega principal',recepcionMercanciaUnidadId:7001,numeroLinea:1,codigoArticulo:'357683',descripcion:'Motocicleta XR190L 2.0',numeroUnidad:2,serial:'XR190-000185',motor:'KD05E-9102842',chasis:'9FMKD0506TB001842',vin:'9FMKD0506TB001842',color:'Rojo',modelo:'2027',estadoFisico:'RECIBIDA_NOVEDAD',observacion:'Golpe visible en el guardabarros delantero derecho.',revisadoPor:'Auxiliar de bodega',revisadoEnUtc:'2026-08-28T16:42:00Z'},
  {recepcionMercanciaRevisionUnidadId:9002,recepcionMercanciaId:502,recepcionNumero:'REC-FV-98263',documentoProveedorId:302,tipoDocumento:'FACTURA',numeroDocumento:'FV-98263',proveedor:'Distribuidora Nacional de Motos',fechaDocumento:'2026-08-30',fechaContable:'2026-08-30',bodega:'Bodega principal',recepcionMercanciaUnidadId:7002,numeroLinea:2,codigoArticulo:'MOT-NAVI',descripcion:'Motocicleta Navi',numeroUnidad:1,serial:'NAVI-008241',motor:'JK07E-208241',chasis:'9FMJK0702TB008241',vin:'9FMJK0702TB008241',color:'Negro',modelo:'2027',estadoFisico:'NO_RECIBIDA',observacion:'La unidad figura en la factura pero no llegó en el vehículo transportador.',revisadoPor:'Auxiliar de bodega',revisadoEnUtc:'2026-08-30T19:15:00Z'}
];
function inventoryRows(view,rows,unitId=null){
  if(view==='stock')return{
    headers:['Bodega','Ubicación','Artículo','Descripción','Lote','Vencimiento','Existencia','Costo promedio','Valor total'],
    rows:rows.map(x=>[x.bodega,x.ubicacion||'—',x.codigo,x.descripcion,x.numeroLote||'—',x.fechaVencimiento||'—',x.existencia,manualCurrency(x.costoPromedio),manualCurrency(x.valorTotal)])
  };
  if(view==='kardex'){
    if(unitId)return{
      headers:['Fecha','Movimiento','Documento','Bodega','Artículo','Descripción','Entrada','Salida','Costo unitario','Estado anterior','Estado posterior'],
      rows:rows.map(x=>{
        const unit=x.unidades?.find(item=>Number(item.unidadSerializadaId)===Number(unitId));
        return [x.fechaContable,x.tipoMovimiento,x.numeroDocumento,x.bodega,x.codigo,x.descripcion,
          unit&&Number(x.entrada)>0?1:0,unit&&Number(x.salida)>0?1:0,manualCurrency(x.costoUnitario),
          unit?.estadoAnterior||'—',unit?.estadoPosterior||'—'];
      })
    };
    return{
      headers:['Fecha','Movimiento','Documento','Bodega','Artículo','Descripción','Seriales / historial','Entrada','Salida','Costo unitario','Valor','Saldo'],
      rows:rows.map(x=>[x.fechaContable,x.tipoMovimiento,x.numeroDocumento,x.bodega,x.codigo,x.descripcion,'—',x.entrada,x.salida,manualCurrency(x.costoUnitario),manualCurrency(x.valorMovimiento),x.existenciaPosterior])
    };
  }
  if(view==='serials')return{
    headers:['Artículo','Descripción','Estado','Bodega actual','Serial','Motor','Chasis','VIN','Placa','Historial'],
    rows:rows.map(x=>[x.codigo,x.descripcion,x.estado,x.bodega||'—',x.serial||'—',x.motor||'—',x.chasis||'—',x.vin||'—',x.placa||'—',''])
  };
  return{
    headers:['Bodega','Artículo','Descripción','Lote','Fecha de vencimiento','Días','Estado','Existencia'],
    rows:rows.map(x=>[x.bodega,x.codigo,x.descripcion,x.numeroLote,x.fechaVencimiento,x.diasParaVencer,x.estado,x.existencia])
  };
}

let inventoryKardexUnit=null;
let inventorySearchTimer;
function selectedInventoryUnit(){
  return inventoryKardexUnit?.companyId===state.erpSession?.company?.id ? inventoryKardexUnit : null;
}
function inventoryUnitLabel(unit){
  return [['Chasis',unit.chasis],['VIN',unit.vin],['Serial',unit.serial],['Motor',unit.motor],['Placa',unit.placa]]
    .filter(([,value])=>value).map(([label,value])=>`${label} ${value}`).join(' · ')||`Unidad ${unit.unidadSerializadaId}`;
}
function openUnitKardex(unit,article){
  if(!unit.unidadSerializadaId||!isInventoryViewAllowed('kardex'))return;
  clearTimeout(inventorySearchTimer);
  inventoryKardexUnit={...unit,companyId:state.erpSession?.company?.id,codigo:article.codigo,descripcion:article.descripcion};
  elements.inventorySearch.value='';
  elements.inventoryWarehouse.value='';
  elements.inventoryDateFrom.value='';
  elements.inventoryDateTo.value='';
  showInventoryView('kardex');
  document.querySelector('#inventoryUnitFilter button')?.focus({preventScroll:true});
}
function renderInventoryUnitFilter(){
  const panel=document.querySelector('#inventoryUnitFilter');
  const unit=state.inventoryView==='kardex'&&selectedInventoryUnit();
  panel.hidden=!unit;
  if(!unit)return;
  if(panel.dataset.unitId===String(unit.unidadSerializadaId)&&panel.dataset.companyId===String(unit.companyId))return;
  panel.dataset.unitId=unit.unidadSerializadaId;
  panel.dataset.companyId=unit.companyId;
  const identity=document.createElement('div');
  const title=document.createElement('strong');title.textContent=inventoryUnitLabel(unit);
  const description=document.createElement('span');description.textContent=[unit.codigo,unit.descripcion].filter(Boolean).join(' · ');
  identity.append(title,description);
  const clear=document.createElement('button');clear.type='button';clear.className='button secondary';clear.textContent='Ver Kardex general';
  clear.addEventListener('click',()=>{
    inventoryKardexUnit=null;
    renderInventoryUnitFilter();
    void refreshInventory();
    elements.inventorySearch.focus({preventScroll:true});
  });
  panel.replaceChildren(identity,clear);
}
function buildInventoryTable(view,rows,unitId){
  const data=inventoryRows(view,rows,unitId);
  const table=buildDataTable(data.headers,data.rows);
  if(view==='kardex'&&typeof window!=='undefined')window.kardexDocuments?.attach(table,rows);
  if(view==='kardex'&&unitId)table.classList.add('inventory-unit-kardex-table');
  if(!rows.length||!['kardex','serials'].includes(view)||unitId)return table;
  const tableRows=table.tBodies[0].rows;
  rows.forEach((entry,index)=>{
    let units=view==='serials'?[entry]:entry.unidades||[];
    const query=elements.inventorySearch.value.trim().toLocaleLowerCase('es-CO');
    if(view==='kardex'&&query){
      const matching=units.filter(unit=>[unit.serial,unit.motor,unit.chasis,unit.vin,unit.placa]
        .filter(Boolean).join(' ').toLocaleLowerCase('es-CO').includes(query));
      if(matching.length)units=matching;
    }
    const cell=tableRows[index].cells[view==='serials'?9:6];
    if(!units.length)return;
    cell.className='inventory-unit-links';cell.replaceChildren();
    let container=cell;
    if(units.length>2){
      const details=document.createElement('details');
      const summary=document.createElement('summary');summary.textContent=`Ver vehículos (${units.length})`;
      details.append(summary);cell.append(details);container=details;
    }
    units.forEach(unit=>{
      const button=document.createElement('button');button.type='button';button.className='inventory-unit-history';
      if(view==='serials')button.textContent='Ver historial';
      else{
        const identity=document.createElement('strong');identity.textContent=inventoryUnitLabel(unit);
        const action=document.createElement('span');action.textContent='Ver historial';
        button.append(identity,action);
      }
      button.setAttribute('aria-label',`Ver historial de ${inventoryUnitLabel(unit)}`);
      button.addEventListener('click',()=>openUnitKardex(unit,entry));
      container.append(button);
    });
  });
  return table;
}
function renderInventoryStats(rows){const apiActive=state.runtimeMode==='api'&&state.erpSession?.api;const source=state.inventoryView==='stock'?rows:(!apiActive?inventoryDemo.stock:[]);const quantity=source.reduce((sum,x)=>sum+Number(x.existencia||0),0);const value=source.reduce((sum,x)=>sum+Number(x.valorTotal||0),0);const cards=[['Referencias',new Set(source.map(x=>x.codigo)).size],['Unidades disponibles',new Intl.NumberFormat('es-CO').format(quantity)],['Valor de inventario',manualCurrency(value)],['Registros en vista',rows.length]];elements.inventoryStats.replaceChildren();cards.forEach(([label,value])=>{const card=document.createElement('article');const strong=document.createElement('strong');strong.textContent=value;const span=document.createElement('span');span.textContent=label;card.append(strong,span);elements.inventoryStats.append(card);});}
function renderUnitKardexStats(rows,unitId){
  const linkedRows=rows.filter(row=>row.unidades?.some(unit=>Number(unit.unidadSerializadaId)===Number(unitId)));
  const cards=[
    ['Movimientos de esta unidad',linkedRows.length],
    ['Entradas',linkedRows.filter(row=>Number(row.entrada)>0).length],
    ['Salidas',linkedRows.filter(row=>Number(row.salida)>0).length],
    ['Bodegas en el historial',new Set(linkedRows.map(row=>row.bodegaId||row.bodega)).size]
  ];
  elements.inventoryStats.replaceChildren(...cards.map(([label,value])=>{
    const card=document.createElement('article');
    const strong=document.createElement('strong');strong.textContent=value;
    const span=document.createElement('span');span.textContent=label;
    card.append(strong,span);return card;
  }));
}
function populateInventoryWarehouses(){const current=elements.inventoryWarehouse.value;elements.inventoryWarehouse.replaceChildren(new Option('Todas las bodegas',''));const warehouses=state.apiContext?.warehouses||[];warehouses.forEach(x=>elements.inventoryWarehouse.add(new Option(`${x.codigo} · ${x.nombre}`,x.bodegaId)));elements.inventoryWarehouse.value=[...elements.inventoryWarehouse.options].some(x=>x.value===current)?current:'';}
function renderWarehouseReceiptStats(rows){const totals=rows.reduce((all,x)=>({units:all.units+x.unidadesSerializadas,reviewed:all.reviewed+x.revisadas,ok:all.ok+x.recibidasConforme,issues:all.issues+x.recibidasConNovedad+x.noRecibidas}),{units:0,reviewed:0,ok:0,issues:0});const cards=[['Recepciones pendientes',rows.length],['Motos en revisión',totals.units],['Checks guardados',totals.reviewed],['Con novedad / no recibidas',totals.issues]];elements.inventoryStats.replaceChildren();cards.forEach(([label,value])=>{const card=document.createElement('article');const strong=document.createElement('strong');strong.textContent=value;const span=document.createElement('span');span.textContent=label;card.append(strong,span);elements.inventoryStats.append(card);});}
function renderWarehouseReceipts(rows){const table=document.createElement('table');table.className='warehouse-receipts-table';const head=document.createElement('thead');head.innerHTML='<tr><th>Recepción</th><th>Documento</th><th>Proveedor</th><th>Bodega</th><th>Fecha</th><th>Motos</th><th>Revisión</th><th></th></tr>';const body=document.createElement('tbody');rows.forEach(entry=>{const row=document.createElement('tr');const receipt=document.createElement('td');receipt.className='saved-document-identity';const strong=document.createElement('strong');strong.textContent=entry.numero;const small=document.createElement('small');small.textContent=entry.estado;receipt.append(strong,small);const documentCell=document.createElement('td');documentCell.textContent=`${entry.tipoDocumento} ${entry.numeroDocumento}`;const supplier=document.createElement('td');supplier.textContent=entry.proveedor;const warehouse=document.createElement('td');warehouse.textContent=entry.bodega;const date=document.createElement('td');date.textContent=entry.fechaContable;const units=document.createElement('td');units.textContent=entry.unidadesSerializadas;const review=document.createElement('td');review.textContent=`${entry.revisadas}/${entry.unidadesSerializadas} · ${entry.recibidasConNovedad+entry.noRecibidas} novedad`;const action=document.createElement('td');const open=document.createElement('button');open.type='button';open.className='button secondary';open.dataset.warehouseReceiptId=entry.recepcionMercanciaId;open.textContent='Revisar';action.append(open);row.append(receipt,documentCell,supplier,warehouse,date,units,review,action);body.append(row);});if(!rows.length){const row=document.createElement('tr');const cell=document.createElement('td');cell.colSpan=8;cell.className='empty';cell.textContent='No hay recepciones pendientes para estos filtros.';row.append(cell);body.append(row);}table.append(head,body);elements.inventoryTable.replaceChildren(table);renderWarehouseReceiptStats(rows);elements.inventoryStatus.textContent=`${rows.length} recepción(es) pendiente(s)`;}
async function refreshWarehouseReceiving(request=++inventoryRefreshVersion){
  const companyId=state.erpSession?.company?.id;
  const reportContext=window.kardexReports?.capture();
  window.kardexReports?.loading(state.inventoryView);
  const current=()=>request===inventoryRefreshVersion&&state.inventoryView==='receiving'&&companyId===state.erpSession?.company?.id;
  elements.inventoryStatus.textContent='Consultando recepciones…';elements.inventoryNotice.hidden=true;
  try{if(!canUseReceiving())throw new Error('Tu usuario no tiene permiso para revisar recepciones físicas.');if(state.runtimeMode!=='api'||!state.erpSession?.api)throw new Error('La recepción física requiere el modo API ERP.');const params=new URLSearchParams();if(elements.inventoryWarehouse.value)params.set('bodegaId',elements.inventoryWarehouse.value);if(elements.inventorySearch.value.trim())params.set('q',elements.inventorySearch.value.trim());const receipts=await apiRequest(`/api/v1/companies/${companyId}/warehouse-receipts?${params}`);if(!current())return;state.warehouseReceipts=receipts;renderWarehouseReceipts(receipts);window.kardexReports?.loaded(receipts,reportContext);if(!state.warehouseReceiptDetail)elements.inventoryOperationPanel.replaceChildren(emptyMessage('Selecciona una recepción para revisar el historial físico de cada moto.'));}
  catch(error){if(!current())return;window.kardexReports?.failed();elements.inventoryNotice.textContent=error.message;elements.inventoryNotice.hidden=false;elements.inventoryStatus.textContent='No fue posible consultar';}
}
function renderWarehouseHistoryStats(rows){const totals=rows.reduce((all,x)=>({units:all.units+x.unidadesSerializadas,reviewed:all.reviewed+x.revisadas,posted:all.posted+(x.estado==='CONTABILIZADA'?1:0),issues:all.issues+x.recibidasConNovedad+x.noRecibidas}),{units:0,reviewed:0,posted:0,issues:0});const cards=[['Recepciones registradas',rows.length],['Contabilizadas',totals.posted],['Checks físicos',totals.reviewed],['Novedades / no recibidas',totals.issues]];elements.inventoryStats.replaceChildren();cards.forEach(([label,value])=>{const card=document.createElement('article');const strong=document.createElement('strong');strong.textContent=value;const span=document.createElement('span');span.textContent=label;card.append(strong,span);elements.inventoryStats.append(card);});}
function renderWarehouseReceiptHistory(rows){const table=document.createElement('table');table.className='warehouse-history-table';const head=document.createElement('thead');head.innerHTML='<tr><th>Recepción</th><th>Documento</th><th>Proveedor</th><th>Bodega</th><th>Fecha</th><th>Motos</th><th>Revisión física</th><th>Novedades</th><th></th></tr>';const body=document.createElement('tbody');rows.forEach(entry=>{const row=document.createElement('tr');const receipt=document.createElement('td');receipt.className='saved-document-identity';const strong=document.createElement('strong');strong.textContent=entry.numero;const small=document.createElement('small');small.textContent=entry.estado;receipt.append(strong,small);const documentCell=document.createElement('td');documentCell.textContent=`${entry.tipoDocumento} ${entry.numeroDocumento}`;const supplier=document.createElement('td');supplier.textContent=entry.proveedor;const warehouse=document.createElement('td');warehouse.textContent=entry.bodega;const date=document.createElement('td');date.textContent=entry.fechaContable;const units=document.createElement('td');units.textContent=entry.unidadesSerializadas;const review=document.createElement('td');review.textContent=`${entry.revisadas}/${entry.unidadesSerializadas} revisadas`;const issues=document.createElement('td');issues.textContent=`${entry.recibidasConNovedad} novedad · ${entry.noRecibidas} no recibida`;const action=document.createElement('td');const open=document.createElement('button');open.type='button';open.className='button secondary';open.dataset.warehouseHistoryId=entry.recepcionMercanciaId;open.textContent='Ver informe';action.append(open);row.append(receipt,documentCell,supplier,warehouse,date,units,review,issues,action);body.append(row);});if(!rows.length){const row=document.createElement('tr');const cell=document.createElement('td');cell.colSpan=9;cell.className='empty';cell.textContent='No hay recepciones registradas para estos filtros.';row.append(cell);body.append(row);}table.append(head,body);elements.inventoryTable.replaceChildren(table);renderWarehouseHistoryStats(rows);elements.inventoryStatus.textContent=`${rows.length} recepción(es) en historial`;}
async function refreshWarehouseReceiptHistory(request=++inventoryRefreshVersion){
  const companyId=state.erpSession?.company?.id;
  const reportContext=window.kardexReports?.capture();
  window.kardexReports?.loading(state.inventoryView);
  const current=()=>request===inventoryRefreshVersion&&state.inventoryView==='receipt-history'&&companyId===state.erpSession?.company?.id;
  elements.inventoryStatus.textContent='Consultando historial…';elements.inventoryNotice.hidden=true;
  try{if(!canUseWarehouseHistory())throw new Error('El historial de recepciones está disponible solo para administradores.');if(state.runtimeMode!=='api'||!state.erpSession?.api)throw new Error('El historial requiere el modo API ERP.');const params=new URLSearchParams();if(elements.inventoryWarehouse.value)params.set('bodegaId',elements.inventoryWarehouse.value);if(elements.inventorySearch.value.trim())params.set('q',elements.inventorySearch.value.trim());if(elements.inventoryDateFrom.value)params.set('desde',elements.inventoryDateFrom.value);if(elements.inventoryDateTo.value)params.set('hasta',elements.inventoryDateTo.value);const receipts=await apiRequest(`/api/v1/companies/${companyId}/warehouse-receipts-history?${params}`);if(!current())return;state.warehouseReceipts=receipts;renderWarehouseReceiptHistory(receipts);window.kardexReports?.loaded(receipts,reportContext);if(!state.warehouseReceiptDetail)elements.inventoryOperationPanel.replaceChildren(emptyMessage('Selecciona una recepción para ver el informe físico y sus novedades.'));}
  catch(error){if(!current())return;window.kardexReports?.failed();elements.inventoryNotice.textContent=error.message;elements.inventoryNotice.hidden=false;elements.inventoryStatus.textContent='No fue posible consultar';}
}
function warehouseIssueStatusLabel(status){return status==='NO_RECIBIDA'?'No recibida':'Recibida con novedad';}
function renderWarehouseIssueStats(rows){
  const invoices=new Set(rows.map(x=>x.documentoProveedorId));
  const received=rows.filter(x=>x.estadoFisico==='RECIBIDA_NOVEDAD').length;
  const missing=rows.filter(x=>x.estadoFisico==='NO_RECIBIDA').length;
  const cards=[['Facturas con pendientes',invoices.size],['Novedades pendientes',rows.length],['Recibidas con novedad',received],['No recibidas',missing]];
  elements.inventoryStats.replaceChildren();
  cards.forEach(([label,value])=>{const card=document.createElement('article');const strong=document.createElement('strong');strong.textContent=value;const span=document.createElement('span');span.textContent=label;card.append(strong,span);elements.inventoryStats.append(card);});
}
function issueIdentifierText(issue){return [issue.serial&&`Serial ${issue.serial}`,issue.motor&&`Motor ${issue.motor}`,issue.chasis&&`Chasis ${issue.chasis}`,issue.vin&&`VIN ${issue.vin}`].filter(Boolean).join(' · ')||'Sin identificadores';}
function renderWarehouseReceiptIssues(rows){
  renderWarehouseIssueStats(rows);elements.inventoryTable.replaceChildren();elements.inventoryOperationPanel.replaceChildren();elements.inventoryOperationPanel.hidden=false;
  elements.inventoryStatus.textContent=`${rows.length} novedad(es) pendiente(s)`;
  if(!rows.length){elements.inventoryOperationPanel.append(emptyMessage('No hay novedades pendientes para los filtros seleccionados.'));return;}
  const groups=new Map();rows.forEach(issue=>{const key=String(issue.documentoProveedorId);if(!groups.has(key))groups.set(key,[]);groups.get(key).push(issue);});
  const heading=document.createElement('div');heading.className='operation-heading';heading.innerHTML='<span>ADMINISTRACIÓN · BODEGA</span><h2>Bandeja de novedades pendientes</h2><p>Solo aparecen unidades recibidas con novedad o no recibidas. Al completar la gestión dejan esta bandeja y conservan su auditoría.</p>';elements.inventoryOperationPanel.append(heading);
  const list=document.createElement('div');list.className='warehouse-issue-groups';
  groups.forEach(issues=>{
    const first=issues[0];const card=document.createElement('article');card.className='warehouse-issue-card';
    const cardHead=document.createElement('header');cardHead.className='warehouse-issue-card-head';
    const title=document.createElement('div');const kicker=document.createElement('span');kicker.textContent=`${first.tipoDocumento} · ${first.recepcionNumero}`;const h3=document.createElement('h3');h3.textContent=first.numeroDocumento;const meta=document.createElement('p');meta.textContent=`${first.proveedor} · ${first.bodega} · ${first.fechaDocumento}`;title.append(kicker,h3,meta);
    const count=document.createElement('strong');count.textContent=`${issues.length} pendiente${issues.length===1?'':'s'}`;cardHead.append(title,count);card.append(cardHead);
    const unitList=document.createElement('div');unitList.className='warehouse-issue-list';
    issues.forEach(issue=>{
      const row=document.createElement('section');row.className='warehouse-issue-row';row.dataset.issueId=issue.recepcionMercanciaRevisionUnidadId;
      const detail=document.createElement('div');detail.className='warehouse-issue-detail';
      const status=document.createElement('span');status.className=`warehouse-issue-badge ${issue.estadoFisico==='NO_RECIBIDA'?'missing':'received'}`;status.textContent=warehouseIssueStatusLabel(issue.estadoFisico);
      const h4=document.createElement('h4');h4.textContent=`${issue.codigoArticulo} · ${issue.descripcion}`;
      const ids=document.createElement('p');ids.textContent=`Línea ${issue.numeroLinea} · Unidad ${issue.numeroUnidad} · ${issueIdentifierText(issue)}`;
      const note=document.createElement('blockquote');note.textContent=issue.observacion||'El auxiliar no registró una observación.';
      const reviewed=document.createElement('small');reviewed.textContent=`Reportada por ${issue.revisadoPor} · ${new Date(issue.revisadoEnUtc).toLocaleString('es-CO')}`;
      detail.append(status,h4,ids,note,reviewed);
      const form=document.createElement('form');form.className='warehouse-issue-form';
      const resultLabel=document.createElement('label');resultLabel.innerHTML='<span>Resultado de la gestión</span>';const result=document.createElement('select');result.required=true;result.append(new Option('Seleccionar…',''),new Option('Reclamo al proveedor','RECLAMO_PROVEEDOR'),new Option('Ajuste de inventario','AJUSTE_INVENTARIO'),new Option('Devolución','DEVOLUCION'),new Option('Aceptada y documentada','ACEPTADA_DOCUMENTADA'),new Option('Otra gestión','OTRA'));resultLabel.append(result);
      const noteLabel=document.createElement('label');noteLabel.innerHTML='<span>Nota administrativa</span>';const managementNote=document.createElement('textarea');managementNote.maxLength=1000;managementNote.rows=3;managementNote.placeholder='Describe la acción, responsable externo o soporte relacionado.';noteLabel.append(managementNote);
      const action=document.createElement('button');action.type='submit';action.className='button primary';action.textContent='Marcar como gestionada';form.append(resultLabel,noteLabel,action);
      form.addEventListener('submit',async event=>{event.preventDefault();if(!result.value)return;if(result.value==='OTRA'&&!managementNote.value.trim()){showError('Describe la gestión realizada cuando seleccionas Otra.');managementNote.focus();return;}try{action.disabled=true;action.textContent='Guardando gestión…';if(state.runtimeMode==='api'&&state.erpSession?.api){await apiRequest(`/api/v1/companies/${state.erpSession.company.id}/warehouse-receipt-issues/${issue.recepcionMercanciaRevisionUnidadId}/resolve`,{method:'POST',body:JSON.stringify({resultado:result.value,observacionGestion:managementNote.value.trim()||null})});}else{state.warehouseIssues=state.warehouseIssues.filter(x=>x.recepcionMercanciaRevisionUnidadId!==issue.recepcionMercanciaRevisionUnidadId);}await refreshWarehouseReceiptIssues();showSuccess(`Novedad de la factura ${issue.numeroDocumento} gestionada.`);}catch(error){showError(error.message);action.disabled=false;action.textContent='Marcar como gestionada';}});
      row.append(detail,form);unitList.append(row);
    });
    card.append(unitList);list.append(card);
  });
  elements.inventoryOperationPanel.append(list);
}
function filterWarehouseIssueDemo(rows){
  const query=elements.inventorySearch.value.trim().toLocaleLowerCase('es-CO');const warehouse=elements.inventoryWarehouse.selectedOptions[0]?.textContent.split(' · ').pop();const type=elements.inventoryIssueType.value;const from=elements.inventoryDateFrom.value;const to=elements.inventoryDateTo.value;
  return rows.filter(x=>(!query||Object.values(x).join(' ').toLocaleLowerCase('es-CO').includes(query))&&(!elements.inventoryWarehouse.value||x.bodega===warehouse)&&(!type||x.estadoFisico===type)&&(!from||x.fechaContable>=from)&&(!to||x.fechaContable<=to));
}
async function refreshWarehouseReceiptIssues(request=++inventoryRefreshVersion){
  const companyId=state.erpSession?.company?.id;
  const reportContext=window.kardexReports?.capture();
  window.kardexReports?.loading(state.inventoryView);
  const current=()=>request===inventoryRefreshVersion&&state.inventoryView==='receipt-issues'&&companyId===state.erpSession?.company?.id;
  elements.inventoryStatus.textContent='Consultando novedades…';elements.inventoryNotice.hidden=true;
  try{
    if(!canUseWarehouseHistory())throw new Error('La gestión de novedades está disponible solo para administradores.');
    if(state.runtimeMode==='api'&&state.erpSession?.api){const params=new URLSearchParams();if(elements.inventoryWarehouse.value)params.set('bodegaId',elements.inventoryWarehouse.value);if(elements.inventorySearch.value.trim())params.set('q',elements.inventorySearch.value.trim());if(elements.inventoryIssueType.value)params.set('tipo',elements.inventoryIssueType.value);if(elements.inventoryDateFrom.value)params.set('desde',elements.inventoryDateFrom.value);if(elements.inventoryDateTo.value)params.set('hasta',elements.inventoryDateTo.value);const issues=await apiRequest(`/api/v1/companies/${companyId}/warehouse-receipt-issues?${params}`);if(!current())return;state.warehouseIssues=issues;renderWarehouseReceiptIssues(issues);window.kardexReports?.loaded(issues,reportContext);}
    else{if(!state.warehouseIssuesDemoInitialized){state.warehouseIssues=warehouseIssueDemo.map(x=>({...x}));state.warehouseIssuesDemoInitialized=true;}if(!current())return;elements.inventoryNotice.textContent='Vista demostrativa local. En modo API ERP las gestiones quedan auditadas en SQL Server.';elements.inventoryNotice.hidden=false;const filtered=filterWarehouseIssueDemo(state.warehouseIssues);renderWarehouseReceiptIssues(filtered);window.kardexReports?.loaded(filtered,reportContext);}
  }catch(error){if(!current())return;window.kardexReports?.failed();elements.inventoryNotice.textContent=error.message;elements.inventoryNotice.hidden=false;elements.inventoryStatus.textContent='No fue posible consultar';}
}
async function openWarehouseReceiptHistory(receiptId){elements.inventoryOperationPanel.hidden=false;elements.inventoryOperationPanel.replaceChildren(emptyMessage('Cargando informe de recepción…'));try{state.warehouseReceiptDetail=await apiRequest(`/api/v1/companies/${state.erpSession.company.id}/warehouse-receipts-history/${receiptId}`);renderWarehouseReceiptHistoryDetail();elements.inventoryOperationPanel.scrollIntoView({behavior:'smooth',block:'start'});}catch(error){elements.inventoryOperationPanel.replaceChildren(emptyMessage(error.message));}}
function renderWarehouseReceiptHistoryDetail(){const detail=state.warehouseReceiptDetail;if(!detail)return;const receipt=detail.recepcion;const panel=elements.inventoryOperationPanel;panel.replaceChildren();const heading=document.createElement('div');heading.className='operation-heading';heading.innerHTML=`<span>INFORME DE RECEPCIÓN</span><h2>${receipt.numero}</h2><p>${receipt.tipoDocumento} ${receipt.numeroDocumento} · ${receipt.proveedor} · ${receipt.bodega}</p>`;panel.append(heading);const status=document.createElement('div');status.className='workflow-status';status.innerHTML=`<span>Estado<strong>${receipt.estado}</strong></span><span>Motos<strong>${receipt.unidadesSerializadas}</strong></span><span>Revisadas<strong>${receipt.revisadas}</strong></span><span>Novedad<strong>${receipt.recibidasConNovedad}</strong></span><span>No recibida<strong>${receipt.noRecibidas}</strong></span>`;panel.append(status);const table=document.createElement('table');const head=document.createElement('thead');head.innerHTML='<tr><th>Moto</th><th>Identificadores</th><th>Color / modelo</th><th>Estado físico</th><th>Observación</th><th>Revisado por</th><th>Fecha revisión</th></tr>';const body=document.createElement('tbody');detail.unidades.forEach(unit=>{const row=document.createElement('tr');const moto=document.createElement('td');moto.innerHTML=`<strong>${unit.codigoArticulo}</strong><small>Línea ${unit.numeroLinea} · Moto ${unit.numeroUnidad}</small>`;const ids=document.createElement('td');ids.textContent=[unit.serial&&`Serial ${unit.serial}`,unit.motor&&`Motor ${unit.motor}`,unit.chasis&&`Chasis ${unit.chasis}`,unit.vin&&`VIN ${unit.vin}`].filter(Boolean).join(' · ')||'Sin identificadores';const color=document.createElement('td');color.textContent=[unit.color,unit.modelo].filter(Boolean).join(' · ')||'—';const stateCell=document.createElement('td');stateCell.textContent=unit.estadoFisico||'Sin revisar';const note=document.createElement('td');note.textContent=unit.observacion||'—';const user=document.createElement('td');user.textContent=unit.revisadoPor||'—';const date=document.createElement('td');date.textContent=unit.revisadoEnUtc?new Date(unit.revisadoEnUtc).toLocaleString('es-CO'):'—';row.append(moto,ids,color,stateCell,note,user,date);body.append(row);});if(!detail.unidades.length){const row=document.createElement('tr');const cell=document.createElement('td');cell.colSpan=7;cell.className='empty';cell.textContent='Esta recepción no tiene unidades serializadas en el informe.';row.append(cell);body.append(row);}table.append(head,body);const wrap=document.createElement('div');wrap.className='table-wrap receiving-check-form';wrap.append(table);panel.append(wrap);}
async function openWarehouseReceipt(receiptId){elements.inventoryOperationPanel.hidden=false;elements.inventoryOperationPanel.replaceChildren(emptyMessage('Cargando motos y revisiones…'));try{state.warehouseReceiptDetail=await apiRequest(`/api/v1/companies/${state.erpSession.company.id}/warehouse-receipts/${receiptId}`);renderWarehouseReceiptDetail();elements.inventoryOperationPanel.scrollIntoView({behavior:'smooth',block:'start'});}catch(error){elements.inventoryOperationPanel.replaceChildren(emptyMessage(error.message));}}
function warehouseReceiptCheckRows(){return [...elements.inventoryOperationPanel.querySelectorAll('[data-receipt-unit-id]')].map(row=>({recepcionMercanciaUnidadId:Number(row.dataset.receiptUnitId),estadoFisico:row.querySelector('select').value,observacion:row.querySelector('input').value.trim()||null})).filter(x=>x.estadoFisico);}
async function saveWarehouseReceiptChecks(silent=false){const detail=state.warehouseReceiptDetail;if(!detail)return null;const checks=warehouseReceiptCheckRows();if(!checks.length){if(!silent)throw new Error('Marca al menos una moto antes de guardar la revisión.');return null;}const summary=await apiRequest(`/api/v1/companies/${state.erpSession.company.id}/warehouse-receipts/${detail.recepcion.recepcionMercanciaId}/checks`,{method:'PUT',body:JSON.stringify({revisiones:checks})});state.warehouseReceiptDetail=await apiRequest(`/api/v1/companies/${state.erpSession.company.id}/warehouse-receipts/${detail.recepcion.recepcionMercanciaId}`);return summary;}
function renderWarehouseReceiptDetail(){const detail=state.warehouseReceiptDetail;if(!detail)return;const receipt=detail.recepcion;const panel=elements.inventoryOperationPanel;panel.replaceChildren();const heading=document.createElement('div');heading.className='operation-heading';heading.innerHTML=`<span>RECEPCIÓN FÍSICA</span><h2>${receipt.numero}</h2><p>${receipt.tipoDocumento} ${receipt.numeroDocumento} · ${receipt.proveedor} · ${receipt.bodega}</p>`;panel.append(heading);const status=document.createElement('div');status.className='workflow-status';status.innerHTML=`<span>Estado<strong>${receipt.estado}</strong></span><span>Motos<strong>${receipt.unidadesSerializadas}</strong></span><span>Conforme<strong>${receipt.recibidasConforme}</strong></span><span>Novedad<strong>${receipt.recibidasConNovedad}</strong></span><span>No recibida<strong>${receipt.noRecibidas}</strong></span>`;panel.append(status);const form=document.createElement('form');form.className='receiving-check-form';const table=document.createElement('table');const head=document.createElement('thead');head.innerHTML='<tr><th>Moto</th><th>Identificadores</th><th>Color / modelo</th><th>Estado físico</th><th>Observación</th></tr>';const body=document.createElement('tbody');detail.unidades.forEach(unit=>{const row=document.createElement('tr');row.dataset.receiptUnitId=unit.recepcionMercanciaUnidadId;const moto=document.createElement('td');moto.innerHTML=`<strong>${unit.codigoArticulo}</strong><small>Línea ${unit.numeroLinea} · Moto ${unit.numeroUnidad}</small>`;const ids=document.createElement('td');ids.textContent=[unit.serial&&`Serial ${unit.serial}`,unit.motor&&`Motor ${unit.motor}`,unit.chasis&&`Chasis ${unit.chasis}`,unit.vin&&`VIN ${unit.vin}`].filter(Boolean).join(' · ')||'Sin identificadores';const color=document.createElement('td');color.textContent=[unit.color,unit.modelo].filter(Boolean).join(' · ')||'—';const stateCell=document.createElement('td');const select=document.createElement('select');select.append(new Option('Sin revisar',''),new Option('Recibida conforme','RECIBIDA_CONFORME'),new Option('Recibida con novedad','RECIBIDA_NOVEDAD'),new Option('No recibida','NO_RECIBIDA'));select.value=unit.estadoFisico||'';stateCell.append(select);const note=document.createElement('td');const input=document.createElement('input');input.maxLength=500;input.placeholder='Observación opcional';input.value=unit.observacion||'';note.append(input);row.append(moto,ids,color,stateCell,note);body.append(row);});if(!detail.unidades.length){const row=document.createElement('tr');const cell=document.createElement('td');cell.colSpan=5;cell.className='empty';cell.textContent='Esta recepción no tiene motos serializadas para chulear. Puedes contabilizarla igualmente.';row.append(cell);body.append(row);}table.append(head,body);form.append(table);const actions=document.createElement('div');actions.className='saved-detail-actions';if(hasPermission('COMPRAS.RECEPCION.REVISAR')){const save=document.createElement('button');save.type='button';save.className='button secondary';save.textContent='Guardar revisión física';save.addEventListener('click',async()=>{try{save.disabled=true;save.textContent='Guardando…';await saveWarehouseReceiptChecks(false);renderWarehouseReceiptDetail();await refreshWarehouseReceiving();showSuccess('Revisión física guardada.');}catch(error){showError(error.message);}finally{save.disabled=false;save.textContent='Guardar revisión física';}});actions.append(save);}if(hasPermission('COMPRAS.RECEPCION.CONTABILIZAR')){const post=document.createElement('button');post.type='button';post.className='button primary large';post.textContent='Contabilizar e ingresar a bodega';post.addEventListener('click',async()=>{if(!window.confirm(`Se contabilizará la recepción ${receipt.numero} y las motos ingresarán a ${receipt.bodega}. El check físico queda como historial, aunque existan novedades. ¿Deseas continuar?`))return;try{post.disabled=true;post.textContent='Contabilizando…';await saveWarehouseReceiptChecks(true);const posted=await apiRequest(`/api/v1/companies/${state.erpSession.company.id}/receipts/${receipt.recepcionMercanciaId}/post`,{method:'POST',body:JSON.stringify({correlationId:crypto.randomUUID?crypto.randomUUID():null})});const message=accountingDisplayText(posted.zeus?.mensaje||'Recepción guardada en Nexo.');state.warehouseReceiptDetail=null;elements.inventoryOperationPanel.replaceChildren(emptyMessage(message));await Promise.all([refreshWarehouseReceiving(),loadApiCompanyContext()]);showSuccess(message);await printSavedPurchaseEntry(receipt.documentoProveedorId);}catch(error){showError(`No fue posible contabilizar. ${error.message}`);post.disabled=false;post.textContent='Contabilizar e ingresar a bodega';}});actions.append(post);}if(!actions.children.length)actions.append(emptyMessage('Tu usuario puede consultar esta recepción, pero no tiene acciones asignadas.'));form.append(actions);panel.append(form);}
function warehousePhysicalReviewSaved(detail=state.warehouseReceiptDetail){const receipt=detail?.recepcion;return Boolean(receipt&&(receipt.unidadesSerializadas===0||receipt.revisadas>0));}
function syncWarehouseReceiptWorkflowActions(){const reviewed=warehousePhysicalReviewSaved();const panel=elements.inventoryOperationPanel;const actions=panel.querySelector('.saved-detail-actions');if(!actions)return;const buttons=[...actions.querySelectorAll('button')];const save=buttons.find(button=>button.textContent.includes('revisión física')||button.textContent.includes('Recepción física'));const post=buttons.find(button=>button.textContent.includes('Contabilizar'));if(save){save.disabled=reviewed;if(reviewed)save.textContent='Recepción física guardada';}if(post){post.disabled=!reviewed;post.title=reviewed?'':'Primero guarda la recepción física.';}if(reviewed)panel.querySelectorAll('.receiving-check-form select,.receiving-check-form input').forEach(input=>input.disabled=true);}
const renderWarehouseReceiptDetailBase=renderWarehouseReceiptDetail;
renderWarehouseReceiptDetail=function(){renderWarehouseReceiptDetailBase();syncWarehouseReceiptWorkflowActions();};
let inventoryRefreshVersion=0;
async function refreshInventory(){
  const request=++inventoryRefreshVersion;
  const view=state.inventoryView;
  const companyId=state.erpSession?.company?.id;
  if(inventoryKardexUnit?.companyId!==companyId)inventoryKardexUnit=null;
  renderInventoryUnitFilter();
  const unitId=view==='kardex'?selectedInventoryUnit()?.unidadSerializadaId:null;
  const reportContext=['kardex','stock','serials','expiry'].includes(view)&&typeof window!=='undefined'?window.kardexReports?.capture():null;
  if(typeof window!=='undefined')window.kardexReports?.loading(view);
  if(view==='operations'){renderInventoryOperationPanel();return;}
  if(view==='receiving'){await refreshWarehouseReceiving(request);return;}
  if(view==='receipt-issues'){await refreshWarehouseReceiptIssues(request);return;}
  if(view==='receipt-history'){await refreshWarehouseReceiptHistory(request);return;}
  const current=()=>request===inventoryRefreshVersion&&view===state.inventoryView&&companyId===state.erpSession?.company?.id;
  elements.inventoryStatus.textContent='Actualizando…';
  elements.inventoryNotice.hidden=true;
  try{
    let rows;
    if(state.runtimeMode==='api'&&state.erpSession?.api){
      const base=`/api/v1/companies/${companyId}`;
      const params=new URLSearchParams();
      if(elements.inventoryWarehouse.value)params.set('bodegaId',elements.inventoryWarehouse.value);
      if(elements.inventorySearch.value.trim())params.set('q',elements.inventorySearch.value.trim());
      if(view==='kardex'){
        if(unitId)params.set('unidadSerializadaId',unitId);
        if(elements.inventoryDateFrom.value)params.set('desde',elements.inventoryDateFrom.value);
        if(elements.inventoryDateTo.value)params.set('hasta',elements.inventoryDateTo.value);
      }
      if(view==='expiry')params.set('dias','365');
      const endpoint={stock:'inventory/stock',kardex:'inventory/kardex',serials:'inventory/serialized-units',expiry:'inventory/expiry-alerts'}[view];
      rows=await apiRequest(`${base}/${endpoint}?${params}`, {cache:'no-store'});
    }else{
      const query=elements.inventorySearch.value.trim().toLocaleLowerCase('es-CO');
      rows=inventoryDemo[view].filter(x=>!query||Object.values(x).join(' ').toLocaleLowerCase('es-CO').includes(query));
      if(!current())return;
      elements.inventoryNotice.textContent='Vista demostrativa local. Cambia el origen de datos a API ERP para consultar y registrar movimientos reales en SQL Server.';
      elements.inventoryNotice.hidden=false;
    }
    if(!current())return;
    if(view==='expiry'&&elements.inventorySearch.value.trim()){
      // La consulta de vencimientos devuelve el rango completo de la bodega; filtrar el texto aquí.
      const normalize=value=>String(value??'').normalize('NFD').replace(/[\u0300-\u036f]/g,'').toLocaleLowerCase('es-CO');
      const query=normalize(elements.inventorySearch.value.trim());
      rows=rows.filter(row=>normalize([row.bodega,row.codigo,row.descripcion,row.numeroLote,row.fechaVencimiento,row.estado].join(' ')).includes(query));
    }
    if(unitId){
      if(rows.some(row=>!Array.isArray(row.unidades)))throw new Error('Actualiza el backend para consultar el Kardex de una unidad por su chasis o serial.');
      rows=rows.filter(row=>row.unidades.some(unit=>Number(unit.unidadSerializadaId)===Number(unitId)));
    }
    state.inventoryData=rows;
    elements.inventoryTable.replaceChildren(buildInventoryTable(view,rows,unitId));
    elements.inventoryTable.dataset.view=view;
    if(unitId)renderUnitKardexStats(rows,unitId);
    else renderInventoryStats(rows);
    elements.inventoryStatus.textContent=`${rows.length} registros consultados`;
    if(['kardex','stock','serials','expiry'].includes(view)&&typeof window!=='undefined')window.kardexReports?.loaded(rows,reportContext);
  }catch(error){
    if(!current())return;
    if(unitId){
      elements.inventoryTable.replaceChildren(emptyMessage('No fue posible cargar el historial de esta unidad.'));
      elements.inventoryStats.replaceChildren();
    }
    elements.inventoryNotice.textContent=error.message;
    elements.inventoryNotice.hidden=false;
    elements.inventoryStatus.textContent='No fue posible consultar';
    if(['kardex','stock','serials','expiry'].includes(view)&&typeof window!=='undefined')window.kardexReports?.failed();
  }
}
function showInventoryView(view='stock'){clearTimeout(inventorySearchTimer);if(!isInventoryViewAllowed(view)){const fallback=firstAllowedInventoryView();if(fallback&&fallback!==view){showInventoryView(fallback);return;}routeToDefaultWorkspace(true);return;}if(view!=='kardex')inventoryKardexUnit=null;state.inventoryView=view;renderInventoryUnitFilter();elements.purchaseModule.hidden=true;elements.masterDataModule.hidden=true;elements.savedPurchasesModule.hidden=true;elements.accountsPayableModule.hidden=true;elements.inventoryModule.hidden=false;elements.advancedControlsModule.hidden=true;elements.securityModule.hidden=true;elements.savedPurchasesNav.classList.remove('active');elements.accountsPayableNav.classList.remove('active');elements.controlsNav.classList.remove('active');elements.securityAdminNav.classList.remove('active');document.querySelector('.breadcrumb span').textContent=view==='receiving'?'Bodega':view==='receipt-history'||view==='receipt-issues'?'Administración':'Inventario';elements.breadcrumbCurrent.textContent={stock:'Existencias',receiving:'Recepción física','receipt-issues':'Novedades pendientes','receipt-history':'Historial recepciones',kardex:'Kardex',serials:'Seriales',expiry:'Vencimientos',operations:'Movimientos'}[view];document.querySelectorAll('[data-registration-mode],[data-master-view]').forEach(x=>x.classList.remove('active'));document.querySelectorAll('[data-inventory-view]').forEach(x=>x.classList.toggle('active',x.dataset.inventoryView===view));const isKardex=view==='kardex';const isOperations=view==='operations';const isReceiving=view==='receiving';const isReceiptHistory=view==='receipt-history';const isReceiptIssues=view==='receipt-issues';elements.inventoryDateFromField.hidden=!(isKardex||isReceiptHistory||isReceiptIssues);elements.inventoryDateToField.hidden=!(isKardex||isReceiptHistory||isReceiptIssues);elements.inventoryIssueTypeField.hidden=!isReceiptIssues;elements.inventoryTable.hidden=isOperations||isReceiptIssues;elements.inventoryOperationPanel.hidden=!(isOperations||isReceiving||isReceiptHistory||isReceiptIssues);elements.inventorySearch.closest('label').hidden=isOperations;elements.inventoryWarehouse.closest('label').hidden=isOperations;$('#refreshInventory').hidden=isOperations;populateInventoryWarehouses();if(isReceiving||isReceiptHistory)state.warehouseReceiptDetail=null;void refreshInventory();window.scrollTo({top:0,behavior:'smooth'});}
function fillOperationSelect(select,rows,valueKey,label){select.replaceChildren(new Option('Seleccionar…',''));rows.forEach(x=>select.add(new Option(label(x),x[valueKey])));}
async function fetchTransferAvailability(base, origin, article, signal) {
  const filters = new URLSearchParams({bodegaId:origin, articuloId:article.id});
  const request = {cache:'no-store', signal};
  const [balances, units] = await Promise.all([
    apiRequest(`${base}/inventory/balances?${filters}`, request),
    article.serial ? apiRequest(`${base}/inventory/serialized-units?${filters}&estado=DISPONIBLE`, request) : []
  ]);
  const balance = balances.find(row => Number(row.bodegaId) === origin && Number(row.articuloId) === article.id);
  const registered = Number(balance?.existencia ?? 0);
  const stock = Math.max(0, Number(balance?.disponible ?? registered));
  const selectableUnits = units
    .filter(unit => Number(unit.bodegaActualId) === origin && Number(unit.articuloId) === article.id && unit.estado === 'DISPONIBLE')
    .map(unit => ({
      id: Number(unit.unidadSerializadaId),
      label: [['Chasis',unit.chasis],['VIN',unit.vin],['Serial',unit.serial],['Motor',unit.motor],['Placa',unit.placa]]
        .filter(([,value]) => value).map(([name,value]) => `${name} ${value}`).join(' · ')
    }))
    .filter(unit => unit.label);
  return {
    registered,
    available: article.serial ? Math.min(Math.floor(stock), selectableUnits.length) : stock,
    units: selectableUnits
  };
}

function renderInventoryOperationPanel() {
  const panel = elements.inventoryOperationPanel;
  const heading = document.createElement('div');
  heading.className = 'operation-heading transfer-operation-heading';
  heading.innerHTML = '<h2>Traslados y devoluciones</h2>';
  const form = document.createElement('form');
  form.className = 'inventory-operation-form';
  form.innerHTML = `
    <label><span>Tipo de operación</span><select name="type"><option value="transfer">Traslado entre bodegas</option><option value="supplier">Devolución a proveedor</option><option value="sales">Devolución de cliente</option></select></label>
    <label><span>Número</span><input name="number" required></label>
    <label><span>Fecha contable</span><input name="date" type="date" required></label>
    <label><span>Periodo</span><select name="period" required></select></label>
    <label data-op-field="origin"><span>Bodega origen</span><select name="origin"></select></label>
    <label data-op-field="destination"><span>Bodega destino</span><select name="destination"></select></label>
    <div class="transfer-article-picker" data-op-field="article">
      <label for="transferArticleSearch"><span>Artículo</span></label>
      <input id="transferArticleSearch" name="articleSearch" type="search" placeholder="Busca por código o nombre…" autocomplete="off" role="combobox" aria-controls="transferArticleResults" aria-autocomplete="list" aria-expanded="false">
      <div id="transferArticleResults" class="transfer-article-results" data-article-results role="listbox" aria-label="Artículos encontrados" hidden></div>
    </div>
    <label data-op-field="source" hidden><span>Documento / línea original</span><select name="source"></select></label>
    <label><span>Cantidad</span><input name="quantity" type="number" min="0.000001" step="0.000001" value="1" required></label>
    <div class="wide transfer-stock" data-transfer-stock>
      <p role="status" data-stock-message></p>
      <button class="button secondary" type="button" data-refresh-stock hidden>Actualizar disponibilidad</button>
    </div>
    <fieldset class="wide transfer-units" data-transfer-units hidden>
      <legend>Chasis y seriales disponibles</legend>
      <div class="transfer-units-toolbar">
        <label><span>Filtrar unidades</span><input type="search" data-unit-search placeholder="Chasis, VIN, serial o motor" autocomplete="off"></label>
        <small data-selection-count aria-live="polite"></small>
      </div>
      <div class="transfer-units-list" data-unit-list></div>
    </fieldset>
    <label class="wide transfer-observation" data-op-field="observation"><span>Observaciones (opcional)</span><textarea name="observation" rows="2" maxlength="500"></textarea></label>
    <label data-op-field="serials" hidden><span>Seriales (IDs separados por coma)</span><input name="serials" placeholder="Opcional"></label>
    <label class="wide" data-op-field="reason" hidden><span>Motivo</span><input name="reason" value="Movimiento operativo de inventario"></label>
    <p class="wide" data-transfer-permission hidden>Para completar traslados necesitas los permisos de despacho y recepción.</p>
    <button class="button primary wide" type="submit">Confirmar traslado</button>
    <div class="operation-result wide" role="status" hidden></div>`;
  const saved = document.createElement('section');
  saved.className = 'transfer-saved';
  saved.hidden = true;
  saved.innerHTML = `
    <h3 tabindex="-1"></h3>
    <p data-saved-message></p>
    <p data-saved-zeus hidden></p>
    <p data-saved-observation hidden></p>
    <div class="transfer-saved-actions">
      <button class="button primary" type="button">Nuevo traslado</button>
      <div data-saved-documents></div>
    </div>`;
  panel.replaceChildren(heading, form, saved);
  const fields = form.elements;
  const articleSearch = fields.articleSearch;
  const articleResults = form.querySelector('[data-article-results]');
  const stockPanel = form.querySelector('[data-transfer-stock]');
  const stockMessage = form.querySelector('[data-stock-message]');
  const refreshButton = form.querySelector('[data-refresh-stock]');
  const unitPanel = form.querySelector('[data-transfer-units]');
  const unitSearch = form.querySelector('[data-unit-search]');
  const unitList = form.querySelector('[data-unit-list]');
  const selectionCount = form.querySelector('[data-selection-count]');
  const permissionMessage = form.querySelector('[data-transfer-permission]');
  const submit = form.querySelector('[type="submit"]');
  const output = form.querySelector('.operation-result');
  const savedHeading = saved.querySelector('h3');
  const savedMessage = saved.querySelector('[data-saved-message]');
  const savedZeus = saved.querySelector('[data-saved-zeus]');
  const savedObservation = saved.querySelector('[data-saved-observation]');
  const savedDocuments = saved.querySelector('[data-saved-documents]');
  const newTransfer = saved.querySelector('button');

  const company = state.erpSession?.company?.id;
  const apiActive = state.runtimeMode === 'api' && state.erpSession?.api && company;
  const canCompleteTransfer = hasPermission('INVENTARIO.TRASLADO.DESPACHAR') && hasPermission('INVENTARIO.TRASLADO.RECIBIR');
  const base = `/api/v1/companies/${company}`;
  const warehouses = state.apiContext?.warehouses || [];
  const articles = (state.apiContext?.masterData?.articles || []).filter(article => article.inventory && article.active !== false);
  const foldSearch = window.customerCatalogSearch.fold;
  const articleIndex = articles.map(article => ({article, code:foldSearch(article.code), description:foldSearch(article.description)}));
  const quantityFormat = new Intl.NumberFormat('es-CO',{maximumFractionDigits:6});
  const chosenUnits = new Set();
  let sourceRequest;
  let availability = null;
  let unitsError = '';
  let busy = false;
  let pendingTransfer = null;
  let lastTransfer = null;
  let articleSelection = null;
  let articleMatches = [];
  let activeArticleMatch = -1;

  fillOperationSelect(fields.period, state.apiContext?.periods || [], 'periodoInventarioId', row => `${row.codigo} · ${row.estado}`);
  for (const field of [fields.origin, fields.destination]) {
    fillOperationSelect(field, warehouses, 'bodegaId', row => `${row.codigo} · ${row.nombre}`);
  }
  setOperationDefaults();

  const isTransfer = () => fields.type.value === 'transfer';
  const isCurrent = () => form.isConnected && company === state.erpSession?.company?.id;
  if (apiActive) window.transferDocuments?.attachHistory(heading, company, refreshAfterReversal);

  function setOperationDefaults() {
    fields.date.value = accountingToday();
    const period = receiptPeriodForDate(fields.date.value);
    fields.period.value = period ? String(period.periodoInventarioId) : '';
    fields.number.value = `MOV-${Date.now().toString().slice(-6)}`;
  }

  newTransfer.addEventListener('click', () => {
    lastTransfer = null;
    form.reset();
    setOperationDefaults();
    articleSelection = null;
    articleMatches = [];
    articleResults.replaceChildren();
    unitList.replaceChildren();
    output.hidden = true;
    output.replaceChildren();
    saved.hidden = true;
    form.hidden = false;
    void configure();
    fields.origin.focus();
  });

  function refreshAfterReversal(originalId) {
    if (!isCurrent() || !isTransfer()) return;
    if (lastTransfer?.documentoId === originalId) {
      savedHeading.textContent = `Traslado ${lastTransfer.numero} revertido`;
      savedMessage.textContent = 'La mercancía volvió a la bodega de origen.';
      savedZeus.hidden = true;
    }
    if (!form.hidden) void loadTransferAvailability();
  }
  function closeArticleResults() {
    articleResults.hidden = true;
    articleSearch.setAttribute('aria-expanded', 'false');
    articleSearch.removeAttribute('aria-activedescendant');
    activeArticleMatch = -1;
  }

  function chooseArticle(article) {
    articleSelection = article;
    articleSearch.value = `${article.code} · ${article.description}`;
    articleSearch.setCustomValidity('');
    closeArticleResults();
    void loadTransferAvailability({clear:true});
  }

  function renderArticleResults() {
    const query = foldSearch(articleSearch.value);
    if (!query || articleSelection) {
      closeArticleResults();
      return;
    }
    const terms = query.split(/\s+/);
    const rank = entry => entry.code === query ? 0 : entry.code.startsWith(query) ? 1 : entry.description.startsWith(query) ? 2 : 3;
    const matches = articleIndex.filter(entry => terms.every(term => `${entry.code} ${entry.description}`.includes(term)));
    matches.sort((a,b) => rank(a)-rank(b) || a.description.localeCompare(b.description, 'es-CO') || a.code.localeCompare(b.code, 'es-CO'));
    articleMatches = matches.slice(0, 12).map(entry => entry.article);
    activeArticleMatch = -1;
    const results = articleMatches.map((article,index) => {
      const option = document.createElement('button');
      option.type = 'button';
      option.tabIndex = -1;
      option.id = `transferArticleMatch${index}`;
      option.setAttribute('role', 'option');
      option.setAttribute('aria-selected', 'false');
      const name = document.createElement('strong');
      name.textContent = article.description;
      const detail = document.createElement('small');
      detail.textContent = `${article.code}${article.serial ? ' · Seriado' : ''}`;
      option.append(name, detail);
      option.addEventListener('click', () => chooseArticle(article));
      return option;
    });
    if (!results.length) results.push(emptyMessage('No se encontraron artículos.'));
    else if (matches.length > results.length) results.push(emptyMessage('Escribe más detalles para acotar los resultados.'));
    articleResults.replaceChildren(...results);
    articleResults.hidden = false;
    articleSearch.setAttribute('aria-expanded', 'true');
    articleSearch.removeAttribute('aria-activedescendant');
  }

  articleSearch.addEventListener('input', () => {
    const wasSelected = Boolean(articleSelection);
    articleSelection = null;
    articleSearch.setCustomValidity('Selecciona un artículo de los resultados.');
    if (wasSelected) void loadTransferAvailability({clear:true});
    renderArticleResults();
  });
  articleSearch.addEventListener('focus', renderArticleResults);
  articleSearch.addEventListener('blur', closeArticleResults);
  articleResults.addEventListener('pointerdown', event => { if (event.target.closest('button')) event.preventDefault(); });
  articleSearch.addEventListener('keydown', event => {
    if (articleResults.hidden) return;
    if (event.key === 'Escape') {
      event.preventDefault();
      event.stopPropagation();
      closeArticleResults();
      return;
    }
    if (event.key === 'Enter') {
      event.preventDefault();
      const article = articleMatches[Math.max(0,activeArticleMatch)];
      if (article) chooseArticle(article);
      return;
    }
    if (!articleMatches.length || (event.key !== 'ArrowDown' && event.key !== 'ArrowUp')) return;
    event.preventDefault();
    const last = articleMatches.length - 1;
    activeArticleMatch = event.key === 'ArrowDown'
      ? (activeArticleMatch + 1) % articleMatches.length
      : activeArticleMatch <= 0 ? last : activeArticleMatch - 1;
    for (let index = 0; index <= last; index++) articleResults.children[index].setAttribute('aria-selected', String(index === activeArticleMatch));
    const option = articleResults.children[activeArticleMatch];
    articleSearch.setAttribute('aria-activedescendant', option.id);
    option.scrollIntoView({block:'nearest'});
  });

  function updateActions() {
    const transferring = isTransfer();
    const serial = transferring && Boolean(articleSelection?.serial);
    const origin = Number(fields.origin.value);
    const sameWarehouse = origin && origin === Number(fields.destination.value);
    fields.destination.setCustomValidity(transferring && sameWarehouse ? 'Elige una bodega distinta de la bodega de origen.' : '');
    fields.quantity.readOnly = serial;
    if (transferring && availability?.available > 0) fields.quantity.max = availability.available;
    else fields.quantity.removeAttribute('max');
    if (serial) fields.quantity.value = chosenUnits.size;
    permissionMessage.hidden = !transferring || !apiActive || canCompleteTransfer;
    submit.textContent = transferring ? (pendingTransfer ? 'Reintentar traslado' : 'Confirmar traslado') : 'Crear y contabilizar';
    submit.disabled = Boolean(busy || !apiActive || (transferring
      ? !canCompleteTransfer || (!pendingTransfer && (!availability?.available || (serial && !chosenUnits.size)))
      : !fields.source.value));
    refreshButton.disabled = busy || Boolean(pendingTransfer);
    unitPanel.disabled = busy || Boolean(pendingTransfer);
    for (const field of [fields.type,fields.origin,fields.destination,articleSearch,fields.number,fields.date,fields.period,fields.quantity,fields.source,fields.serials,fields.reason,fields.observation]) {
      field.disabled = busy || Boolean(pendingTransfer);
    }
  }

  function syncUnitSelection() {
    selectionCount.textContent = `${chosenUnits.size} ${chosenUnits.size === 1 ? 'seleccionada' : 'seleccionadas'}`;
    const filled = chosenUnits.size >= (availability?.available ?? 0);
    unitList.querySelectorAll('input[type="checkbox"]').forEach(check => { check.disabled = filled && !check.checked; });
    updateActions();
  }

  function renderUnitList() {
    const search = unitSearch.value.trim().toLocaleLowerCase('es-CO');
    const fragment = document.createDocumentFragment();
    for (const unit of availability?.units || []) {
      if (search && !unit.label.toLocaleLowerCase('es-CO').includes(search)) continue;
      const label = document.createElement('label');
      const check = document.createElement('input');
      check.type = 'checkbox';
      check.value = unit.id;
      check.checked = chosenUnits.has(unit.id);
      const title = document.createElement('strong');
      title.textContent = unit.label;
      label.append(check, title);
      fragment.append(label);
    }
    unitList.replaceChildren(fragment);
    if (!unitList.children.length) unitList.append(emptyMessage('No hay unidades con ese identificador.'));
    syncUnitSelection();
  }

  function renderTransferAvailability() {
    const article = articleSelection;
    const origin = Number(fields.origin.value);
    refreshButton.hidden = !(apiActive && origin && article);
    unitPanel.hidden = !(article?.serial && availability?.available > 0);
    stockPanel.dataset.stockState = 'pending';
    if (!apiActive) stockMessage.textContent = 'Activa la API del ERP para consultar existencias.';
    else if (!origin || !article) stockMessage.textContent = 'Selecciona la bodega de origen y el artículo para ver la disponibilidad.';
    else if (unitsError) {
      stockPanel.dataset.stockState = 'empty';
      stockMessage.textContent = `No se pudo consultar la disponibilidad. ${unitsError}`;
    } else if (!availability) stockMessage.textContent = 'Consultando disponibilidad en la bodega de origen…';
    else if (availability.available <= 0) {
      stockPanel.dataset.stockState = 'empty';
      stockMessage.textContent = article.serial
        ? 'Sin existencias disponibles para trasladar en esta bodega. No hay chasis habilitados para seleccionar.'
        : 'Sin existencias disponibles para trasladar en esta bodega.';
    } else {
      stockPanel.dataset.stockState = 'available';
      stockMessage.textContent = `Disponible en origen: ${quantityFormat.format(availability.available)}`;
      if (article.serial) stockMessage.textContent += '. Selecciona los chasis o seriales que vas a trasladar.';
    }
    if (availability && availability.registered > availability.available) {
      stockMessage.textContent += ` · Saldo registrado: ${quantityFormat.format(availability.registered)}`;
    }
    if (!unitPanel.hidden) renderUnitList();
    else updateActions();
  }

  async function loadTransferAvailability({clear = false} = {}) {
    sourceRequest?.abort();
    const request = new AbortController();
    sourceRequest = request;
    const origin = Number(fields.origin.value);
    const article = articleSelection;
    availability = null;
    unitsError = '';
    if (clear) {
      chosenUnits.clear();
      unitSearch.value = '';
      fields.quantity.value = '1';
    }
    renderTransferAvailability();
    if (!apiActive || !origin || !article) return null;
    try {
      const result = await fetchTransferAvailability(base, origin, article, request.signal);
      if (!isCurrent() || request.signal.aborted || !isTransfer()) return null;
      availability = result;
      const latestIds = new Set(result.units.map(unit => unit.id));
      [...chosenUnits].forEach(id => { if (!latestIds.has(id)) chosenUnits.delete(id); });
      return result;
    } catch (error) {
      if (isCurrent() && !request.signal.aborted) unitsError = error.message;
      return null;
    } finally {
      if (isCurrent() && !request.signal.aborted) renderTransferAvailability();
    }
  }

  async function configure() {
    sourceRequest?.abort();
    const transferring = isTransfer();
    for (const key of ['origin','destination','article','observation']) form.querySelector(`[data-op-field="${key}"]`).hidden = !transferring;
    for (const key of ['source','serials','reason']) form.querySelector(`[data-op-field="${key}"]`).hidden = transferring;
    fields.origin.required = fields.destination.required = articleSearch.required = transferring;
    articleSearch.setCustomValidity(transferring && articleSearch.value && !articleSelection ? 'Selecciona un artículo de los resultados.' : '');
    closeArticleResults();
    fields.source.required = !transferring;
    stockPanel.hidden = !transferring;
    unitPanel.hidden = true;
    if (transferring) {
      await loadTransferAvailability({clear:true});
      return;
    }
    fields.quantity.value = '1';
    fields.source.replaceChildren(new Option('Seleccionar documento original…',''));
    updateActions();
    if (!apiActive) return;
    const request = new AbortController();
    sourceRequest = request;
    const path = fields.type.value === 'supplier' ? 'supplier-returns' : 'sales-returns';
    try {
      const rows = await apiRequest(`${base}/${path}/sources`, {cache:'no-store', signal:request.signal});
      if (!isCurrent() || request.signal.aborted) return;
      for (const row of rows) {
        const option = new Option(`${row.documento || row.recepcion} · ${row.codigo} · disponible ${row.cantidadDisponible}`, row.movimientoSalidaOriginalId || row.recepcionMercanciaLineaId);
        option.dataset.row = JSON.stringify(row);
        fields.source.add(option);
      }
    } catch (error) {
      if (isCurrent() && !request.signal.aborted) {
        output.hidden = false;
        output.textContent = error.message;
      }
    }
  }

  async function completeTransfer(date, period) {
    if (!pendingTransfer) {
      const requestedUnits = [...chosenUnits];
      const quantity = Number(fields.quantity.value);
      const article = articleSelection;
      const origin = Number(fields.origin.value);
      const destination = Number(fields.destination.value);
      const number = fields.number.value.trim();
      const observation = fields.observation.value.trim();
      const latest = await loadTransferAvailability();
      if (!latest) throw new Error(unitsError || 'No se pudo comprobar la disponibilidad del artículo.');
      if (!Number.isFinite(quantity) || quantity <= 0 || quantity > latest.available) {
        throw new Error('Ingresa una cantidad positiva dentro de la disponibilidad de la bodega de origen.');
      }
      if (article.serial && (requestedUnits.length !== quantity || requestedUnits.some(id => !chosenUnits.has(id)))) {
        throw new Error('Cambió la disponibilidad. Revisa los chasis o seriales seleccionados.');
      }
      const created = await apiRequest(`${base}/transfers`, {
        method:'POST',
        body:JSON.stringify({
          numero:number, bodegaOrigenId:origin, bodegaTransitoId:null, bodegaDestinoId:destination,
          fechaSalida:`${date}T12:00:00`,
          observacion:observation || null,
          lineas:[{articuloId:article.id, loteId:null, cantidad:quantity, unidadSerializadaIds:requestedUnits}]
        })
      });
      if (created.yaExistia) throw new Error('Ya existe un traslado con ese número. Usa otro número para crear este traslado.');
      if (observation && created.observacion !== observation) {
        throw new Error(`El traslado ${created.numero} quedó en borrador. El servidor no confirmó la observación.`);
      }
      pendingTransfer = {document:created, date, period, destination};
    }
    const draft = pendingTransfer;
    const created = draft.document;
    const posted = await apiRequest(`${base}/transfers/${created.documentoId}/complete`, {
      method:'POST',
      body:JSON.stringify({periodoInventarioId:draft.period, fechaContable:draft.date, fechaRecepcion:null})
    });
    if (posted?.estado !== 'RECIBIDO') throw new Error('El servidor no confirmó la llegada a la bodega destino.');
    pendingTransfer = null;
    lastTransfer = created;
    const destinationName = warehouses.find(row => Number(row.bodegaId) === draft.destination)?.nombre;
    const destinationLabel = destinationName ? `la bodega ${destinationName}` : 'la bodega destino';
    savedHeading.textContent = `Traslado ${created.numero} completado`;
    savedMessage.textContent = `Mercancía disponible en ${destinationLabel}.`;
    savedZeus.textContent = accountingDisplayText(posted.zeus?.mensaje || '');
    savedZeus.hidden = !posted.zeus?.mensaje;
    savedObservation.textContent = created.observacion ? `Observaciones: ${created.observacion}` : '';
    savedObservation.hidden = !created.observacion;
    savedDocuments.replaceChildren();
    window.transferDocuments?.appendActions(savedDocuments, company, created.documentoId, refreshAfterReversal);
    form.hidden = true;
    saved.hidden = false;
    savedHeading.focus();
  }

  async function postReturn(date, period) {
    lastTransfer = null;
    const source = JSON.parse(fields.source.selectedOptions[0].dataset.row);
    const supplier = fields.type.value === 'supplier';
    const path = supplier ? 'supplier-returns' : 'sales-returns';
    const line = {
      articuloId:source.articuloId, cantidadBase:Number(fields.quantity.value), ubicacionId:null, loteId:source.loteId,
      unidadSerializadaIds:fields.serials.value.split(',').map(value => Number(value.trim())).filter(Boolean)
    };
    if (supplier) line.recepcionMercanciaLineaId = source.recepcionMercanciaLineaId;
    else line.movimientoSalidaOriginalId = source.movimientoSalidaOriginalId;
    const created = await apiRequest(`${base}/${path}`, {
      method:'POST',
      body:JSON.stringify({
        numero:fields.number.value, terceroId:source.terceroId, bodegaId:source.bodegaId, periodoInventarioId:period,
        fechaMovimiento:`${date}T12:00:00`, fechaContable:date, motivo:fields.reason.value, lineas:[line]
      })
    });
    const posted = await apiRequest(`${base}/${path}/${created.documentoId}/post`, {method:'POST',body:'{}'});
    output.textContent = `${supplier ? 'Devolución a proveedor' : 'Devolución de cliente'} contabilizada · ${posted.movimientos} movimiento(s) · estado ${posted.estado}.`;
  }

  fields.type.addEventListener('change', () => void configure());
  fields.origin.addEventListener('change', () => void loadTransferAvailability({clear:true}));
  fields.destination.addEventListener('change', updateActions);
  fields.source.addEventListener('change', updateActions);
  refreshButton.addEventListener('click', () => void loadTransferAvailability());
  unitSearch.addEventListener('input', renderUnitList);
  unitList.addEventListener('change', event => {
    const check = event.target;
    if (!check.matches('input[type="checkbox"]')) return;
    const id = Number(check.value);
    if (check.checked && chosenUnits.size >= availability.available) {
      check.checked = false;
      return;
    }
    if (check.checked) chosenUnits.add(id);
    else chosenUnits.delete(id);
    syncUnitSelection();
  });
  form.addEventListener('submit', async event => {
    event.preventDefault();
    if (form.hidden || busy || !apiActive || (isTransfer() && !canCompleteTransfer)) return;
    const date = fields.date.value;
    const period = Number(fields.period.value);
    busy = true;
    updateActions();
    output.hidden = false;
    output.textContent = 'Procesando operación…';
    try {
      if (isTransfer()) await completeTransfer(date, period);
      else await postReturn(date, period);
    } catch (error) {
      const message = pendingTransfer && error.status === 404
        ? 'Actualiza el backend para confirmar traslados en un solo paso.'
        : error.message;
      output.textContent = pendingTransfer ? `No se pudo confirmar el traslado ${pendingTransfer.document.numero}. ${message}` : message;
    } finally {
      busy = false;
      if (isCurrent()) updateActions();
    }
  });
  void configure();
}

function calculateNitVerificationDigit(nit) {
  const digits=String(nit??'').trim();
  if(!/^[0-9]{1,15}$/.test(digits))return '';
  const weights=[3,7,13,17,19,23,29,37,41,43,47,53,59,67,71];
  let sum=0;
  for(let i=0;i<digits.length;i++)sum+=Number(digits[digits.length-1-i])*weights[i];
  const remainder=sum%11;
  return String(remainder<2?remainder:11-remainder);
}

function addMasterField(labelText,name,type='text',options=null,wide=false,required=true) {
  const label=document.createElement('label'); if(wide) label.className='wide'; const span=document.createElement('span'); span.textContent=labelText;
  let input;
  if(options){ input=document.createElement('select'); options.forEach(([value,text])=>{const option=document.createElement('option');option.value=value;option.textContent=text;input.append(option);}); }
  else { input=document.createElement('input'); input.type=type; }
  input.name=name; input.required=required; label.append(span,input); elements.masterFormFields.append(label); return input;
}

function addMasterCheck(labelText,name,checked=false) {
  const label=document.createElement('label'); label.className='check-field'; const input=document.createElement('input'); input.type='checkbox'; input.name=name; input.checked=checked;
  const span=document.createElement('span'); span.textContent=labelText; label.append(input,span); elements.masterFormFields.append(label); return input;
}

function addMasterHeading(title,description='') {
  const heading=document.createElement('div');heading.className='master-form-heading';
  const strong=document.createElement('strong');strong.textContent=title;heading.append(strong);
  if(description){const small=document.createElement('small');small.textContent=description;heading.append(small);}
  elements.masterFormFields.append(heading);
}

function setupMasterCityLookup(record=null) {
  const form=elements.masterRecordForm;
  const search=form.elements.cityLookup;
  const list=document.createElement('datalist');list.id='zeus-city-options';
  search.setAttribute('list',list.id);search.autocomplete='off';search.placeholder='Escribe ciudad o código DANE…';
  search.after(list);
  const company=state.erpSession.company.id;
  const fields=['cityCode','city','departmentCode','department','countryCode','country','divisionPoliticaZeus'];
  const clear=()=>fields.forEach(name=>{form.elements[name].value='';});
  const label=city=>`${city.ciudad} · ${city.departamento||city.departamentoCodigo} (${city.ciudadCodigo})`;
  let choices=[],sequence=0,timer;
  function select(city){
    search.value=label(city);search.dataset.selectedCode=city.ciudadCodigo;
    form.elements.cityCode.value=city.ciudadCodigo;form.elements.city.value=city.ciudad;
    form.elements.departmentCode.value=city.departamentoCodigo;form.elements.department.value=city.departamento;
    form.elements.countryCode.value=city.paisCodigo;form.elements.country.value=city.pais;
    form.elements.divisionPoliticaZeus.value=city.divisionPolitica;
  }
  if(record?.cityCode){
    search.value=`${record.city||'Ciudad'} · ${record.department||record.departmentCode||''} (${record.cityCode})`;
    search.dataset.selectedCode=record.cityCode;
  }
  search.addEventListener('input',()=>{
    clearTimeout(timer);sequence++;
    const chosen=choices.find(city=>label(city)===search.value);
    if(chosen){select(chosen);return;}
    search.dataset.selectedCode='';clear();list.replaceChildren();
    const query=search.value.trim();if(query.length<2)return;
    const request=sequence;
    timer=setTimeout(async()=>{
      try{
        const cities=await apiRequest(`/api/v1/companies/${company}/zeus/cities?q=${encodeURIComponent(query)}`);
        if(request!==sequence||!elements.masterRecordDialog.open||company!==state.erpSession?.company?.id)return;
        choices=cities;list.replaceChildren(...cities.map(city=>new Option(label(city),label(city))));
      }catch(error){if(request===sequence){elements.masterFormError.textContent=`No se pudo consultar el catálogo de ciudades: ${error.message}`;elements.masterFormError.hidden=false;}}
    },250);
  });
}

function openMasterForm(record=null) {
  if(state.masterView==='warehouses'&&!record?.activa)return;
  const data=getCompanyMasterData().data; const editingArticle=state.masterView==='articles'&&record?.id!=null?record:null;const editingSupplier=state.masterView==='suppliers'&&record?.id!=null?record:null;const editingClient=state.masterView==='clients'&&record?.id!=null?record:null;state.masterEditingArticleId=editingArticle?.id||null;state.masterEditingSupplierId=editingSupplier?.id||null;state.masterEditingClientId=editingClient?.id||null;state.masterEditingBrandId=state.masterView==='brands'?record?.id||null:null;
  elements.masterFormFields.replaceChildren(); elements.masterFormError.hidden=true;
  state.masterEditingBranchId=state.masterView==='branches'?record?.id||null:null;
  elements.masterDialogTitle.textContent=editingArticle?'Editar artículo':editingSupplier?'Editar proveedor':editingClient?'Editar cliente':`Nuevo: ${masterViewConfig[state.masterView][0]}`;
  elements.masterDialogSubtitle.textContent=editingArticle?'Actualiza la información permitida del artículo.':editingSupplier?'Corrige o completa los datos fiscales, de ubicación y contacto del proveedor.':state.masterView==='clients'?'El tercero se sincronizará con el catálogo contable. Su registro de cliente se completará al emitir la primera factura.':'Completa la información requerida.';
  elements.masterRecordDialog.classList.toggle('person-master-dialog',state.masterView==='suppliers'||state.masterView==='clients');
  if(state.masterView==='suppliers'||state.masterView==='clients') {
    addMasterHeading('1. Identificación',state.masterView==='clients'?'Datos de identificación del cliente para el catálogo contable.':'Verifica los datos capturados del XML antes de guardarlos.');
    const person=addMasterField('Tipo de persona *','personType','text',[['','Pendiente de confirmación'],['N','Persona natural'],['J','Persona jurídica']]);
    if(editingSupplier)person.value=resolvedSupplierPersonType({...editingSupplier,xmlFields:JSON.parse(editingSupplier.xmlData||'{}')});
    if(editingClient)person.value=editingClient.personType;
    addMasterField('Tipo de identificación','identificationType','text',[['NIT','NIT'],['CC','Cédula'],['CE','Cédula de extranjería']]);
    addMasterField('Número de identificación *','identification');
    addMasterField('Dígito de verificación (automático para NIT)','verificationDigit','text',null,false,false);
    addMasterField('Razón social / nombre completo *','name','text',null,true);
    addMasterField('Nombre comercial','commercialName','text',null,false,false);
    if(state.masterView==='clients'){
      addMasterField('Nombres (persona natural)','firstName','text',null,false,false);
      addMasterField('Apellidos (persona natural)','lastName','text',null,false,false);
    }
    addMasterHeading('2. Ubicación',state.masterView==='clients'?'Selecciona una ciudad del catálogo para completar sus códigos.':'Dirección y división política del proveedor.');
    addMasterField('Buscar ciudad *','cityLookup','search',null,true);
    addMasterField('Dirección','address','text',null,true,false);
    const cityCode=addMasterField('Código DANE ciudad','cityCode','text',null,false,false);
    const city=addMasterField('Ciudad','city','text',null,false,false);
    const departmentCode=addMasterField('Código departamento','departmentCode','text',null,false,false);
    const department=addMasterField('Departamento','department','text',null,false,false);
    const countryCode=addMasterField('Código país','countryCode','text',null,false,false);
    const country=addMasterField('País','country','text',null,false,false);
    const division=addMasterField('División política','divisionPoliticaZeus','text',null,false,false);
    division.readOnly=true;
    [cityCode,city,departmentCode,department,countryCode,country].forEach(field=>field.readOnly=true);
    addMasterField('Código postal','postalCode','text',null,false,false);
    addMasterHeading('3. Contacto y datos fiscales');
    addMasterField('Persona de contacto','contactName','text',null,false,false);
    addMasterField('Teléfono','phone','tel',null,false,false);
    addMasterField('Correo','email','email',null,false,false);
    addMasterField('Sitio web','website','url',null,false,false);
    addMasterField('Responsabilidad fiscal','taxResponsibility','text',null,false,false);
    addMasterField('Código régimen fiscal','taxSchemeCode','text',null,false,false);
    addMasterField('Régimen fiscal','taxSchemeName','text',null,false,false);
    if(state.masterView==='clients'){
      addMasterHeading('4. Clasificación del cliente','Se utilizará al emitir la primera factura.');
      const seller=addMasterField('Vendedor *','seller','text',[['','Cargando vendedores…']]);
      const kind=addMasterField('Tipo de cliente *','clientType','text',[['','Cargando tipos…']]);
      const company=state.erpSession.company.id;
      void apiRequest(`/api/v1/companies/${company}/zeus/client-catalogs`).then(result=>{
        if(company!==state.erpSession?.company?.id||state.masterView!=='clients'||!elements.masterRecordDialog.open)return;
        seller.replaceChildren(new Option('Selecciona vendedor…',''),...(result.vendedores||[]).map(x=>new Option(`${x.codigo} · ${x.nombre||'Sin nombre'}`,x.codigo)));
        kind.replaceChildren(new Option('Selecciona tipo…',''),...(result.tipos||[]).map(x=>new Option(x.codigo,x.codigo)));
        seller.value=editingClient?.seller||'';kind.value=editingClient?.clientType||'';
      }).catch(error=>{elements.masterFormError.textContent=`No se pudieron cargar los vendedores y tipos de cliente: ${error.message}`;elements.masterFormError.hidden=false;});
    }
  }
  else if(state.masterView==='brands') { const name=addMasterField('Nombre de la marca *','name','text',null,true);name.maxLength=100;name.value=record?.nombre||'';addMasterCheck('Activa para reconocimiento','active',record?.activa??true);if(record?.id)elements.masterDialogTitle.textContent='Editar marca'; }
  else if(state.masterView==='branches') {const code=addMasterField('Código *','code');code.maxLength=20;code.value=record?.codigo||'';const name=addMasterField('Nombre *','name','text',null,true);name.maxLength=80;name.value=record?.nombre||'';addMasterCheck('Activa','active',record?.activa??true);if(record?.id)elements.masterDialogTitle.textContent='Editar sucursal';}
  else if(state.masterView==='units') { addMasterField('Código *','code'); addMasterField('Símbolo *','symbol'); addMasterField('Nombre *','name','text',null,true); }
  else if(state.masterView==='articles') { addMasterField('Código interno *','code'); addMasterField('Tipo *','type','text',[['INVENTARIO','Artículo inventariable'],['SERVICIO','Servicio'],['ACTIVO_FIJO','Activo fijo'],['CONCEPTO','Concepto de costo']]); addMasterField('Descripción *','description','text',null,true); addMasterField('Unidad base *','unitId','text',data.units.map(x=>[x.id,`${x.code} · ${x.name}`])); addMasterField('Unidad de compra','purchaseUnitId','text',[['','Igual a la unidad base'],...data.units.map(x=>[x.id,`${x.code} · ${x.name}`])],false,false); const purchaseFactor=addMasterField('Factor a unidad base','purchaseFactor','number',null,false,false); purchaseFactor.min='0.0000000001'; purchaseFactor.step='0.0000000001'; purchaseFactor.value='1'; const iva=addMasterField('IVA de venta % (0 = no grava)','ivaVenta','number',null,false,false);iva.min='0';iva.max='100';iva.step='0.0001';iva.placeholder='Pendiente de clasificar'; const listPrice=addMasterField('Precio de lista con IVA','precioListaConIva','number',null,false,false);listPrice.min='0.01';listPrice.step='0.01';listPrice.placeholder='Opcional por ahora'; addMasterCheck('Maneja inventario','inventory',true); addMasterCheck('Maneja serial / motor / chasis','serial'); addMasterCheck('Maneja lote','lot'); addMasterCheck('Requiere vencimiento','expiry'); }
  else if(state.masterView==='warehouses') {
    const code=addMasterField('Código','code');code.value=record.codigo;code.readOnly=true;
    const name=addMasterField('Nombre','name');name.value=record.nombre;name.readOnly=true;
    const branch=addMasterField('Sucursal *','sucursalId','text',[['','Selecciona sucursal…'],...(data.branches||[]).filter(x=>x.activa).map(x=>[x.id,`${x.codigo} · ${x.nombre}`])]);
    branch.value=String(record.sucursalId||'');
    addMasterCheck('Usa ubicaciones','locations',record.usaUbicaciones);
    addMasterCheck('Es bodega de tránsito','transit',record.esTransito);
    elements.masterDialogTitle.textContent=record.bodegaId?'Editar vínculo de bodega':'Vincular bodega';
    elements.masterDialogSubtitle.textContent='Elige la sucursal que usará esta bodega en Nexo.';
  }
  else { addMasterField('Proveedor *','supplierId','text',data.suppliers.map(x=>[x.id,`${x.identification} · ${x.name}`]),true); addMasterField('Código externo *','externalCode'); addMasterField('Descripción externa','externalDescription','text',null,true,false); addMasterField('Artículo interno *','articleId','text',data.articles.map(x=>[x.id,`${x.code} · ${x.description}`]),true); addMasterField('Unidad','unitId','text',[['','Unidad base'],...data.units.map(x=>[x.id,`${x.code} · ${x.name}`])],false,false); const factor=addMasterField('Factor a unidad base *','factor','number'); factor.min='0.0000000001'; factor.step='0.0000000001'; factor.value='1'; }
  if(state.masterView==='articles'){
    addMasterField('Tipo de inventario','inventoryFamily','text',[['SIN_CLASIFICAR','Sin clasificar'],['MOTO','Motos'],['ELECTRO','Electrodomésticos'],['REPUESTO','Repuestos'],['OTRO','Otros']]);
    addMasterField('Marca','brandId','text',[['','Sin marca'],...(data.brands||[]).filter(x=>x.activa||x.id===record?.brandId).map(x=>[x.id,x.nombre])],false,false);
  }
  if(state.masterView==='suppliers'||state.masterView==='clients'){
    const identification=elements.masterRecordForm.elements.identificationType;
    [['RC','Registro civil'],['TI','Tarjeta de identidad'],['TE','Tarjeta de extranjería'],['PAS','Pasaporte'],['DE','Documento extranjero'],['OTRO','Otro'],['NITEXT','NIT extranjero'],['NUIP','NUIP']].forEach(([value,label])=>identification.add(new Option(label,value)));
    const existingPerson=editingSupplier||editingClient;
    if(existingPerson&&!Array.from(identification.options).some(o=>o.value===existingPerson.identificationType))identification.add(new Option(existingPerson.identificationType||'Pendiente',existingPerson.identificationType||''));
  }
  if(editingArticle){
    const values={code:editingArticle.code,type:editingArticle.type,description:editingArticle.description,unitId:editingArticle.unitId,purchaseUnitId:editingArticle.purchaseUnitId||'',purchaseFactor:editingArticle.purchaseFactor||1,ivaVenta:editingArticle.ivaVenta??'',precioListaConIva:editingArticle.precioListaConIva??'',inventoryFamily:editingArticle.inventoryFamily||'SIN_CLASIFICAR',brandId:editingArticle.brandId||''};
    Object.entries(values).forEach(([name,value])=>{if(elements.masterRecordForm.elements[name])elements.masterRecordForm.elements[name].value=String(value);});
    ['inventory','serial','lot','expiry'].forEach(name=>{if(elements.masterRecordForm.elements[name])elements.masterRecordForm.elements[name].checked=Boolean(editingArticle[name]);});
  }
  if(editingSupplier){
    const values={identificationType:editingSupplier.identificationType,identification:editingSupplier.identification,verificationDigit:editingSupplier.verificationDigit,name:editingSupplier.name,commercialName:editingSupplier.commercialName,taxResponsibility:editingSupplier.taxResponsibility,taxSchemeCode:editingSupplier.taxSchemeCode,taxSchemeName:editingSupplier.taxSchemeName,address:editingSupplier.address,cityCode:editingSupplier.cityCode,city:editingSupplier.city,departmentCode:editingSupplier.departmentCode,department:editingSupplier.department,postalCode:editingSupplier.postalCode,countryCode:editingSupplier.countryCode,country:editingSupplier.country,contactName:editingSupplier.contactName,phone:editingSupplier.phone,email:editingSupplier.email,website:editingSupplier.website};
    Object.entries(values).forEach(([name,value])=>{if(elements.masterRecordForm.elements[name])elements.masterRecordForm.elements[name].value=String(value??'');});
    elements.masterRecordForm.elements.divisionPoliticaZeus.value=supplierPoliticalDivision(editingSupplier);
  }
  if(editingClient){
    const values={identificationType:editingClient.identificationType,identification:editingClient.identification,verificationDigit:editingClient.verificationDigit,name:editingClient.name,commercialName:editingClient.commercialName,taxResponsibility:editingClient.taxResponsibility,taxSchemeCode:editingClient.taxSchemeCode,taxSchemeName:editingClient.taxSchemeName,address:editingClient.address,cityCode:editingClient.cityCode,city:editingClient.city,departmentCode:editingClient.departmentCode,department:editingClient.department,postalCode:editingClient.postalCode,countryCode:editingClient.countryCode,country:editingClient.country,contactName:editingClient.contactName,phone:editingClient.phone,email:editingClient.email,website:editingClient.website,firstName:editingClient.firstName,lastName:editingClient.lastName};
    Object.entries(values).forEach(([name,value])=>{if(elements.masterRecordForm.elements[name])elements.masterRecordForm.elements[name].value=String(value??'');});
    elements.masterRecordForm.elements.divisionPoliticaZeus.value=editingClient.division||supplierPoliticalDivision(editingClient);
  }
  if(state.masterView==='suppliers'||state.masterView==='clients'){
    const form=elements.masterRecordForm.elements;
    const updateDigit=()=>{
      const isNit=form.identificationType.value==='NIT';
      form.verificationDigit.value=isNit?calculateNitVerificationDigit(form.identification.value):'';
      form.verificationDigit.disabled=!isNit;
      form.verificationDigit.readOnly=true;
      form.identification.inputMode=isNit?'numeric':'text';
      form.identification.maxLength=isNit?10:30;
    };
    form.identificationType.addEventListener('change',updateDigit);
    form.identification.addEventListener('input',updateDigit);
    updateDigit();
  }
  if(state.masterView==='suppliers'||state.masterView==='clients')setupMasterCityLookup(editingSupplier||editingClient);
  openErpDialog(elements.masterRecordDialog);
}

async function saveMasterRecord(event) {
  event.preventDefault(); const values=Object.fromEntries(new FormData(elements.masterRecordForm)); const context=getCompanyMasterData(); const data=context.data;
  const checkbox=(name)=>elements.masterRecordForm.elements[name]?.checked||false;
  try {
    const base=`/api/v1/companies/${state.erpSession.company.id}/master-data`;let path;let payload;
    if(state.masterView==='warehouses'){
      const company=state.erpSession.company,submit=elements.masterRecordForm.querySelector('[type="submit"]');
      if(submit.disabled)return;
      submit.disabled=true;
      try{
        await apiRequest(`/api/v1/companies/${company.id}/inventory/warehouse-catalog/link`,{method:'POST',body:JSON.stringify({
          codigo:values.code,sucursalId:Number(values.sucursalId),usaUbicaciones:checkbox('locations'),esTransito:checkbox('transit')
        })});
        if(company!==state.erpSession?.company)return;
        closeErpDialog(elements.masterRecordDialog);
        const refreshed=await refreshWarehouseCatalog();
        if(company!==state.erpSession?.company||state.masterView!=='warehouses')return;
        showMasterNotice(refreshed?'Vínculo de bodega guardado.':'Vínculo guardado. Vuelve a actualizar el catálogo para verlo.');
        window.notifySaleCatalogChange?.(company.id);
      }catch(error){
        if(company===state.erpSession?.company)throw error;
      }finally{
        submit.disabled=false;
      }
      return;
    }
    if(state.masterView==='branches'){
      const id=state.masterEditingBranchId;
      await apiRequest(`${base}/branches${id?`/${id}`:''}`,{method:id?'PUT':'POST',body:JSON.stringify({codigo:values.code.trim(),nombre:values.name.trim(),activa:checkbox('active')})});
      state.masterEditingBranchId=null;await loadApiCompanyContext();closeErpDialog(elements.masterRecordDialog);renderMasterView();showMasterNotice('Sucursal guardada correctamente.');return;
    }
    if(state.masterView==='brands'){
      const id=state.masterEditingBrandId;
      await apiRequest(`${base}/brands${id?`/${id}`:''}`,{method:id?'PUT':'POST',body:JSON.stringify({nombre:values.name.trim(),activa:checkbox('active')})});
      state.masterEditingBrandId=null;await loadApiCompanyContext();closeErpDialog(elements.masterRecordDialog);renderMasterView();showMasterNotice('Marca guardada correctamente.');return;
    }
    if(state.masterView==='suppliers'){
      const lookup=elements.masterRecordForm.elements.cityLookup;
      if(!values.cityCode||lookup.dataset.selectedCode!==values.cityCode)
        throw new Error('Selecciona una ciudad del catálogo antes de guardar el proveedor.');
      const current=findById(data.suppliers,state.masterEditingSupplierId);path='suppliers';payload=supplierApiPayload({identificationType:values.identificationType,identification:values.identification,name:values.name,verificationDigit:values.verificationDigit,commercialName:values.commercialName,taxResponsibility:values.taxResponsibility,taxSchemeCode:values.taxSchemeCode,cityCode:values.cityCode,city:values.city,departmentCode:values.departmentCode,department:values.department,postalCode:values.postalCode,countryCode:values.countryCode,country:values.country,contactName:values.contactName,phone:values.phone,email:values.email,website:values.website,xmlData:current?.xmlData||null});}
    else if(state.masterView==='clients'){
      if(!['N','J'].includes(values.personType))throw new Error('Selecciona el tipo de persona del cliente.');
      if(!values.cityCode||elements.masterRecordForm.elements.cityLookup.dataset.selectedCode!==values.cityCode)
        throw new Error('Selecciona una ciudad del catálogo antes de guardar.');
      if(!values.seller||!values.clientType)throw new Error('Selecciona vendedor y tipo de cliente del catálogo contable.');
      if(values.personType==='N'&&(!values.firstName?.trim()||!values.lastName?.trim()))throw new Error('Completa nombres y apellidos de la persona natural.');
      path='clients';payload={...supplierApiPayload({identificationType:values.identificationType,identification:values.identification,name:values.name,verificationDigit:values.verificationDigit,commercialName:values.commercialName,taxResponsibility:values.taxResponsibility,taxSchemeCode:values.taxSchemeCode,taxSchemeName:values.taxSchemeName,address:values.address,cityCode:values.cityCode,city:values.city,departmentCode:values.departmentCode,department:values.department,postalCode:values.postalCode,countryCode:values.countryCode,country:values.country,contactName:values.contactName,phone:values.phone,email:values.email,website:values.website}),tipoPersona:values.personType,nombre1:values.firstName?.trim()||null,apellido1:values.lastName?.trim()||null,vendedorZeus:values.seller,tipoClienteZeus:values.clientType};
    }
    else if(state.masterView==='units'){path='units';payload={codigo:values.code.trim().toUpperCase(),nombre:values.name.trim(),simbolo:values.symbol.trim()};}
    else if(state.masterView==='articles'){path='articles';payload={codigo:values.code.trim().toUpperCase(),descripcion:values.description.trim(),tipo:values.type,unidadBaseId:Number(values.unitId),manejaInventario:values.type==='SERVICIO'?false:checkbox('inventory'),manejaLote:checkbox('lot'),manejaSerial:checkbox('serial'),requiereVencimiento:checkbox('expiry'),pesoBaseKg:null,volumenBaseM3:null,porcentajeIvaVenta:values.ivaVenta===''?null:Number(values.ivaVenta),precioListaConIva:values.precioListaConIva===''?null:Number(values.precioListaConIva),tipoInventario:values.inventoryFamily||'SIN_CLASIFICAR',marcaId:values.brandId?Number(values.brandId):null,actualizarMarca:true};}
    else{path='item-mappings';payload={terceroId:Number(values.supplierId),codigoExterno:values.externalCode.trim(),descripcionExterna:values.externalDescription.trim()||null,articuloId:Number(values.articleId),unidadMedidaId:values.unitId?Number(values.unitId):null,factorAUnidadBase:Number(values.factor)||1};}
    if(state.masterView==='suppliers'){
      if(!['J','N'].includes(values.personType))throw new Error('Confirma el tipo de persona del proveedor.');
      payload.direccion=values.address||null;
      if(values.identificationType==='CC'&&values.personType!=='N')throw new Error('Una cédula de ciudadanía corresponde a persona natural.');
      const fields=JSON.parse(payload.datosXmlJson||'{}');
      fields.NexoPersonConfirmation={type:values.personType,identification:payload.numeroIdentificacion,identificationType:payload.tipoIdentificacion};
      payload.datosXmlJson=JSON.stringify(fields);
    }
    const editingArticle=state.masterView==='articles'&&state.masterEditingArticleId;const editingSupplier=state.masterView==='suppliers'&&state.masterEditingSupplierId;const editingClient=state.masterView==='clients'&&state.masterEditingClientId;const endpoint=editingArticle?`${base}/articles/${editingArticle}`:editingSupplier?`${base}/suppliers/${editingSupplier}`:editingClient?`${base}/clients/${editingClient}`:`${base}/${path}`;
    await apiRequest(endpoint,{method:editingArticle||editingSupplier||editingClient?'PUT':'POST',body:JSON.stringify(payload)});state.masterEditingArticleId=null;state.masterEditingSupplierId=null;state.masterEditingClientId=null;await loadApiCompanyContext();closeErpDialog(elements.masterRecordDialog);renderMasterView();showMasterNotice(editingArticle?'Artículo actualizado correctamente.':editingSupplier?'Proveedor actualizado correctamente.':editingClient?'Cliente actualizado correctamente.':state.masterView==='clients'?'Cliente guardado en Nexo. Consulta aquí el estado de la sincronización contable.':'Registro guardado correctamente.');if(state.invoice)renderInvoice();
  } catch(error) { elements.masterFormError.textContent=error.message||'No fue posible guardar el registro.'; elements.masterFormError.hidden=false; }
}

async function deleteMasterArticle(article) {
  if(!article||!window.confirm(`¿Eliminar el artículo ${article.code} · ${article.description}?\n\nSolo podrá eliminarse si nunca ha sido utilizado.`))return;
  try{
    await apiRequest(`/api/v1/companies/${state.erpSession.company.id}/master-data/articles/${article.id}`,{method:'DELETE'});await loadApiCompanyContext();
    renderMasterView();showMasterNotice(`Artículo ${article.code} eliminado correctamente.`);if(state.invoice)renderInvoice();
  }catch(error){showMasterNotice(error.message||'No fue posible eliminar el artículo.',true);}
}

async function deleteMasterSupplier(supplier) {
  const warning='Solo podrá eliminarse si no tiene compras, pagos, movimientos u otro historial relacionado.';
  if(!supplier||!window.confirm(`¿Eliminar el proveedor ${supplier.name}?\n\n${warning}`))return;
  try{
    await apiRequest(`/api/v1/companies/${state.erpSession.company.id}/master-data/suppliers/${supplier.id}`,{method:'DELETE'});await loadApiCompanyContext();
    renderMasterView();showMasterNotice(`Proveedor ${supplier.name} eliminado correctamente.`);if(state.invoice)renderInvoice();
  }catch(error){showMasterNotice(error.message||'No fue posible eliminar el proveedor.',true);}
}

const exampleXml = `<?xml version="1.0" encoding="UTF-8"?>
<Factura moneda="COP" version="1.0">
  <Numero>FV-1042</Numero><Fecha>2026-08-14</Fecha>
  <Cliente identificacion="900123456"><Nombre>Comercial Andina SAS</Nombre><Ciudad>Bogotá</Ciudad></Cliente>
  <Lineas>
    <Linea codigo="A-01"><Descripcion>Café especial</Descripcion><Cantidad>2</Cantidad><Precio>42000</Precio></Linea>
    <Linea codigo="B-07"><Descripcion>Filtro de cerámica</Descripcion><Cantidad>1</Cantidad><Precio>65000</Precio></Linea>
  </Lineas>
  <Totales><Subtotal>149000</Subtotal><Impuesto>28310</Impuesto><Total>177310</Total></Totales>
</Factura>`;

function localName(node) { return node.localName || node.nodeName.replace(/^.*:/, ''); }
function elementChildren(node) { return Array.from(node?.children || []); }
function directText(node) {
  return Array.from(node?.childNodes || []).filter((child) => child.nodeType === Node.TEXT_NODE || child.nodeType === Node.CDATA_SECTION_NODE)
    .map((child) => child.nodeValue.trim()).filter(Boolean).join(' ');
}
function childrenByLocal(node, name) { return elementChildren(node).filter((child) => localName(child) === name); }
function childByLocal(node, name) { return childrenByLocal(node, name)[0] || null; }
function nodeAt(node, names) { return names.reduce((current, name) => current ? childByLocal(current, name) : null, node); }
function textAt(node, names) { const target = nodeAt(node, names); return target ? directText(target) : ''; }
function descendantsByLocal(node, name) { return Array.from(node?.getElementsByTagNameNS?.('*', name) || []); }
function firstDescendantText(node, ...names) {
  for (const name of names) {
    const target = descendantsByLocal(node, name)[0];
    if (target && directText(target)) return directText(target);
  }
  return '';
}
function numeric(value) {
  const normalized = String(value ?? '').trim().replace(',', '.');
  if (!normalized) return null;
  const parsed = Number(normalized);
  return Number.isFinite(parsed) ? parsed : null;
}

function datePlusDays(value, days) {
  if (!value) return '';
  const date = new Date(`${value}T00:00:00Z`);
  if (Number.isNaN(date.getTime())) return '';
  date.setUTCDate(date.getUTCDate() + Number(days || 0));
  return date.toISOString().slice(0, 10);
}

function daysBetweenDates(start, end) {
  if (!start || !end) return 0;
  const from = new Date(`${start}T00:00:00Z`); const to = new Date(`${end}T00:00:00Z`);
  if (Number.isNaN(from.getTime()) || Number.isNaN(to.getTime())) return 0;
  return Math.max(Math.round((to - from) / 86400000), 0);
}
function normalizePropertyName(value) {
  return String(value || '').normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase().replace(/[^a-z0-9]/g, '');
}
function extractItemProperties(itemNode) {
  return descendantsByLocal(itemNode, 'AdditionalItemProperty').map((property) => ({
    name: textAt(property, ['Name']) || textAt(property, ['NameCode']) || firstDescendantText(property, 'Name', 'NameCode'),
    value: textAt(property, ['Value']) || textAt(property, ['ValueQuantity']) || textAt(property, ['ValueQualifier']) || firstDescendantText(property, 'Value', 'ValueQuantity', 'ValueQualifier'),
  })).filter((property) => property.name || property.value);
}
function propertyValue(properties, aliases) {
  const match = properties.find((property) => property.value && aliases.some((alias) => normalizePropertyName(property.name).includes(alias)));
  return match?.value || '';
}
function propertyNameMatches(property, aliases) {
  const name = normalizePropertyName(property.name);
  return aliases.some((alias) => name.includes(alias));
}
function splitIdentifierValues(value) {
  return String(value || '').split(/[|,\r\n]+/).map((part) => part.trim()).filter(Boolean);
}
function extractModelYear(value) {
  const match = String(value || '').match(/\b((?:19|20)\d{2})\b/);
  return match?.[1] || '';
}
const colorWords = new Set(['NEGRO', 'NEGRA', 'GRIS', 'AZUL', 'ROJO', 'ROJA', 'VERDE', 'DORADO', 'DORADA', 'BLANCO', 'BLANCA', 'PLATA', 'AMARILLO', 'AMARILLA', 'NARANJA', 'BEIGE', 'CAFE', 'MARRON', 'MORADO', 'MORADA', 'VIOLETA', 'ROSADO', 'ROSADA', 'BRONCE']);
const colorQualifiers = new Set(['MATE', 'NEBULOSA', 'GRAFITO', 'CARBONO', 'ACERO', 'METALIZADO', 'METALIZADA', 'PERLADO', 'PERLADA', 'ASPAS']);
function inferColorFromDescription(description) {
  const tokens = String(description || '').normalize('NFD').replace(/[\u0300-\u036f]/g, '').toUpperCase().replace(/[^A-Z0-9]+/g, ' ').trim().split(/\s+/).filter(Boolean);
  const colors = [];
  tokens.forEach((token, index) => {
    if (!colorWords.has(token)) return;
    const qualifiers = [];
    let cursor = index + 1;
    while (cursor < tokens.length && colorQualifiers.has(tokens[cursor])) { qualifiers.push(tokens[cursor]); cursor += 1; }
    const decorative = tokens[index - 1] === 'CALCOMANIA';
    const phrase = `${decorative ? 'CALCOMANÍA ' : ''}${token}${qualifiers.length ? ` ${qualifiers.join(' ')}` : ''}`;
    if (!colors.includes(phrase)) colors.push(phrase);
  });
  return colors.join(' / ');
}
const vinYearCodes = 'ABCDEFGHJKLMNPRSTVWXY123456789';
function inferModelYearFromVin(value, invoiceYear) {
  const vin = String(value || '').toUpperCase().replace(/[^A-Z0-9]/g, '');
  const referenceYear = Number(invoiceYear);
  if (vin.length !== 17 || !Number.isInteger(referenceYear)) return '';
  const codeIndex = vinYearCodes.indexOf(vin[9]);
  if (codeIndex < 0) return '';
  const candidates = [];
  for (let year = 1980 + codeIndex; year <= referenceYear + 2; year += 30) candidates.push(year);
  const best = candidates.sort((left, right) => Math.abs(left - referenceYear) - Math.abs(right - referenceYear))[0];
  return best >= referenceYear - 1 && best <= referenceYear + 2 ? String(best) : '';
}
function extractMotoSerials(properties, itemNode) {
  const found = [];
  const add = (serial) => {
    const normalized = {
      serial: String(serial.serial || '').trim(), motor: String(serial.motor || '').trim(), chassis: String(serial.chassis || '').trim(),
      vin: String(serial.vin || '').trim(), color: String(serial.color || '').trim(), technical: String(serial.technical || '').trim(),
      model: String(serial.model || '').trim(), raw: String(serial.raw || '').trim(),
    };
    if (!normalized.serial && !normalized.motor && !normalized.chassis && !normalized.vin) return;
    const key = [normalized.serial, normalized.motor, normalized.chassis, normalized.vin].map((value) => value.toUpperCase()).join('|');
    if (!found.some((item) => item.key === key)) found.push({ key, ...normalized });
  };

  properties.filter((property) => normalizePropertyName(property.name) === 'informacionmoto' && property.value).forEach((property) => {
    const [color = '', chassis = '', motor = '', technical = '', model = ''] = property.value.split(';').map((value) => value.trim());
    add({ color, chassis, motor, technical, model, raw: property.value });
  });

  const combined = properties.filter((property) => {
    const name = normalizePropertyName(property.name);
    return property.value && (name.includes('motor') || name.includes('engine')) && (name.includes('chasis') || name.includes('chassis') || name.includes('vin') || name.includes('bastidor'));
  });
  combined.forEach((property) => {
    const parts = property.value.split(/\s*\/\s*/).map((value) => value.trim()).filter(Boolean);
    if (parts.length >= 2) add({ chassis: parts[0], motor: parts.slice(1).join('/'), raw: property.value });
  });

  const standalone = properties.filter((property) => !combined.includes(property) && normalizePropertyName(property.name) !== 'informacionmoto');
  const valuesFor = (aliases) => standalone.filter((property) => property.value && propertyNameMatches(property, aliases)).flatMap((property) => splitIdentifierValues(property.value));
  const chassisValues = valuesFor(['chasis', 'chassis', 'bastidor']);
  const vinValues = valuesFor(['vin']);
  const motorValues = valuesFor(['motor', 'engine']);
  const serialValues = valuesFor(['numeroserie', 'serialnumber', 'serial']);
  const colorValues = valuesFor(['color', 'colour']);
  const modelValues = valuesFor(['anomodelo', 'modelyear', 'yearmodel', 'modelo', 'model']);
  const count = Math.max(chassisValues.length, vinValues.length, motorValues.length, serialValues.length, colorValues.length, modelValues.length);
  for (let index = 0; index < count; index += 1) {
    const vin = vinValues[index] || '';
    add({ serial: serialValues[index], motor: motorValues[index], chassis: chassisValues[index], vin, color: colorValues[index], model: modelValues[index], raw: standalone.map((property) => `${property.name}=${property.value}`).join('; ') });
  }

  descendantsByLocal(itemNode, 'ItemInstance').forEach((instance) => {
    const serial = firstDescendantText(instance, 'SerialID', 'LotNumberID');
    if (serial) add({ serial, raw: serial });
  });
  return found.map(({ key, ...serial }, index) => ({ number: index + 1, ...serial }));
}
function joinUnique(values) { return [...new Set(values.filter(Boolean))].join(' | '); }
function identifierInDescription(description, labelPattern) {
  const match = String(description || '').match(new RegExp(`\\b(?:${labelPattern})\\s*(?:n(?:o|umero)?\\.?\\s*)?[:#-]?\\s*([A-Z0-9][A-Z0-9.-]{3,})`, 'i'));
  return match?.[1] || '';
}

const retentionTaxCodes = new Set(['05', '06', '07']);
const taxNamesByCode = { '01': 'IVA', '03': 'ICA', '04': 'INC', '05': 'ReteIVA', '06': 'Retención en la fuente', '07': 'ReteICA' };
function isRetentionTax(code, name, totalName = '') {
  return totalName === 'WithholdingTaxTotal' || retentionTaxCodes.has(String(code || '').trim()) || /rete|retenci|withhold/i.test(String(name || ''));
}
function includeXmlRetention(component) {
  // Code 06 is shared with ordinary withholding: never infer self-withholding from code or rate.
  return !/autorr?et|selfwithhold/.test(normalizePropertyName(component.name));
}
function extractTaxComponents(parent, totalName) {
  return childrenByLocal(parent, totalName).flatMap((total) => {
    const subtotals = childrenByLocal(total, 'TaxSubtotal');
    if (!subtotals.length) {
      const amount = numeric(textAt(total, ['TaxAmount']));
      return amount === null ? [] : [{ code: '', name: totalName === 'WithholdingTaxTotal' ? 'Retención' : 'Impuesto', rate: null, taxableAmount: null, amount, retention: totalName === 'WithholdingTaxTotal' }];
    }
    return subtotals.map((subtotal) => {
      const category = childByLocal(subtotal, 'TaxCategory') || subtotal;
      const scheme = childByLocal(category, 'TaxScheme') || category;
      const code = textAt(scheme, ['ID']);
      const rawName = textAt(scheme, ['Name']);
      const name = rawName || taxNamesByCode[code] || (totalName === 'WithholdingTaxTotal' ? 'Retención' : 'Impuesto');
      return {
        code, name, rate: numeric(textAt(category, ['Percent']) || firstDescendantText(subtotal, 'Percent')),
        taxableAmount: numeric(textAt(subtotal, ['TaxableAmount'])), amount: numeric(textAt(subtotal, ['TaxAmount'])),
        retention: isRetentionTax(code, name, totalName),
      };
    });
  });
}
function extractCustomRetentions(root) {
  const values = new Map();
  let generalTotal = null;
  let hasSelfRetention = false;
  descendantsByLocal(root, 'CustomField').forEach((field) => {
    const name = field.getAttribute?.('Name') || firstDescendantText(field, 'Name');
    const value = numeric(field.getAttribute?.('Value') || firstDescendantText(field, 'Value'));
    if (value === null || value <= 0) return;
    const normalized = normalizePropertyName(name);
    if(!includeXmlRetention({name})){hasSelfRetention=true;return;}
    if (normalized.includes('totalretenciones')) { generalTotal = Math.max(generalTotal || 0, value); return; }
    const definition = normalized.includes('retefuente') ? ['06', 'Retención en la fuente']
      : normalized.includes('reteiva') ? ['05', 'ReteIVA']
        : normalized.includes('reteica') ? ['07', 'ReteICA'] : null;
    if (!definition) return;
    const [code, label] = definition;
    values.set(code, { code, name: label, rate: null, taxableAmount: null, amount: Math.max(values.get(code)?.amount || 0, value), retention: true });
  });
  const result = [...values.values()];
  if (!result.length && generalTotal && !hasSelfRetention) result.push({ code: '', name: 'Retenciones', rate: null, taxableAmount: null, amount: generalTotal, retention: true });
  return result;
}

function inferLineClassification(description) {
  const normalized = String(description || '').normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase();
  if (/flete|manejo de transporte|transporte de mercanc|acarreo|seguro de transporte|nacionalizacion|arancel/.test(normalized)) return 'acquisition-cost';
  if (/servicio|honorario|asesoria|consultoria|mantenimiento|reparacion|vigilancia|arrendamiento|comision|publicidad/.test(normalized)) return 'service';
  return 'inventory';
}

const classificationLabels = {
  inventory: 'Mercancía inventariable',
  service: 'Servicio o gasto',
  'acquisition-cost': 'Costo adicional de compra',
};

function findEmbeddedBusinessDocument(documentNode) {
  const acceptedRoots = new Set(['Invoice', 'CreditNote', 'DebitNote']);
  for (const element of Array.from(documentNode.getElementsByTagName('*'))) {
    for (const child of Array.from(element.childNodes || [])) {
      if (child.nodeType !== Node.CDATA_SECTION_NODE && child.nodeType !== Node.TEXT_NODE) continue;
      const candidate = child.nodeValue.trim().replace(/^\uFEFF/, '');
      if (!/<(?:[\w.-]+:)?(?:Invoice|CreditNote|DebitNote)\b/.test(candidate)) continue;
      try {
        const embedded = parseXml(candidate);
        if (acceptedRoots.has(localName(embedded.documentElement))) return embedded;
      } catch { /* El texto no era un XML UBL completo. */ }
    }
  }
  return null;
}

function xmlAttribute(node,name) { return node?.getAttribute?.(name) || ''; }
function collectPartyXmlFields(section) {
  const fields={};
  function visit(node,path='') {
    elementChildren(node).forEach((child)=>{
      const key=path?`${path}.${localName(child)}`:localName(child); const value=directText(child);
      const attributes=Array.from(child.attributes||[]).reduce((all,attribute)=>{all[attribute.name]=attribute.value;return all;},{});
      if(value||Object.keys(attributes).length){(fields[key]??=[]).push({value,attributes});}
      visit(child,key);
    });
  }
  visit(section); return fields;
}

function identificationTypeFromXml(companyId) {
  const value=xmlAttribute(companyId,'schemeName').trim().toUpperCase();
  return ({'31':'NIT','13':'CC','22':'CE','11':'RC','12':'TI','21':'TE','41':'PAS','42':'DE','43':'OTRO','50':'NITEXT','91':'NUIP','NIT':'NIT','CC':'CC','CE':'CE'})[value]||'';
}
function supplierPoliticalDivision(supplier) {
  const country=String(supplier.countryCode||'').trim().toUpperCase();
  const city=String(supplier.cityCode||'').trim();
  return ['CO','COL','57'].includes(country)&&/^[0-9]{5}$/.test(city)?`57${city}`:'';
}
function supplierPersonType(fields) {
  if(typeof fields==='string'){try{fields=JSON.parse(fields);}catch{return '';}}
  const values=fields?.AdditionalAccountID;
  const codes=Array.isArray(values)?[...new Set(values.map(x=>String(x.value||'').trim()))]:[];
  return codes.length===1?({'1':'J','2':'N'}[codes[0]]||''):'';
}
function resolvedSupplierPersonType(supplier) {
  const fields=supplier.xmlFields||{};
  const confirmed=fields.NexoPersonConfirmation;
  if(confirmed?.identification===supplier.identification && confirmed?.identificationType===supplier.identificationType && ['J','N'].includes(confirmed.type))return supplier.identificationType==='CC'&&confirmed.type==='J'?'':confirmed.type;
  const detected=supplierPersonType(fields);
  return supplier.identificationType==='CC'&&detected==='J'?'':detected;
}
function requireSupplierIdentity(supplier) {
  if(!supplier.identificationType)throw new Error('Confirma el tipo de identificación del proveedor en el resumen del XML.');
  if(!resolvedSupplierPersonType(supplier))throw new Error('Confirma si el proveedor es persona natural o jurídica en el resumen del XML.');
}
function extractParty(root, sectionName) {
  const section = childByLocal(root, sectionName);
  if (!section) return { name: '', identification: '', identificationType:'', verificationDigit:'', commercialName:'', taxResponsibility:'', taxSchemeCode:'', taxSchemeName:'', cityCode:'', city: '', departmentCode:'', department:'', postalCode:'', address: '', countryCode:'', country:'', contactName:'', phone: '', email: '', website:'', xmlFields:{} };
  const party=childByLocal(section,'Party')||section;
  const taxParty=descendantsByLocal(party,'PartyTaxScheme')[0]||null;
  const legalEntity=descendantsByLocal(party,'PartyLegalEntity')[0]||null;
  const companyId=descendantsByLocal(taxParty||legalEntity||party,'CompanyID')[0]||null;
  const address=(legalEntity&&childByLocal(legalEntity,'RegistrationAddress'))||(taxParty&&childByLocal(taxParty,'RegistrationAddress'))||childByLocal(party,'PostalAddress')||descendantsByLocal(party,'RegistrationAddress')[0]||descendantsByLocal(party,'Address')[0]||null;
  const addressLine=address?(nodeAt(address,['AddressLine','Line'])||descendantsByLocal(address,'Line')[0]):null;
  const country=address?(childByLocal(address,'Country')||descendantsByLocal(address,'Country')[0]):null;
  const contact=childByLocal(party,'Contact')||descendantsByLocal(party,'Contact')[0]||null;
  const taxScheme=taxParty?(childByLocal(taxParty,'TaxScheme')||descendantsByLocal(taxParty,'TaxScheme')[0]):null;
  const partyName=nodeAt(party,['PartyName','Name'])||null;
  const registrationName=legalEntity?childByLocal(legalEntity,'RegistrationName'):null;
  return {
    name: directText(registrationName)||firstDescendantText(section,'RegistrationName','Name'),
    commercialName: directText(partyName),
    identification: directText(companyId),
    identificationType: identificationTypeFromXml(companyId),
    verificationDigit: xmlAttribute(companyId,'schemeID'),
    taxResponsibility: taxParty?textAt(taxParty,['TaxLevelCode']):'',
    taxSchemeCode: taxScheme?textAt(taxScheme,['ID']):'',
    taxSchemeName: taxScheme?textAt(taxScheme,['Name']):'',
    cityCode: address?textAt(address,['ID']):'',
    city: address?textAt(address,['CityName']):'',
    departmentCode: address?textAt(address,['CountrySubentityCode']):'',
    department: address?textAt(address,['CountrySubentity']):'',
    postalCode: address?textAt(address,['PostalZone']):'',
    address: directText(addressLine),
    countryCode: country?textAt(country,['IdentificationCode']):'',
    country: country?textAt(country,['Name']):'',
    contactName: contact?textAt(contact,['Name']):'',
    phone: contact?textAt(contact,['Telephone']):firstDescendantText(section,'Telephone'),
    email: contact?textAt(contact,['ElectronicMail']):firstDescendantText(section,'ElectronicMail'),
    website: firstDescendantText(party,'WebsiteURI'),
    xmlFields: collectPartyXmlFields(section),
  };
}

function normalizeXmlRetentionLines(items,total){
  const cents=Math.round(total*100);
  const values=items.map((item,index)=>{const exact=(item.retention||0)*100;return {index,cents:Math.floor(exact+1e-7),fraction:exact-Math.floor(exact+1e-7)};});
  let remaining=cents-values.reduce((sum,x)=>sum+x.cents,0);
  if(remaining<0||remaining>values.length)throw new Error('El reparto de retenciones no coincide con el total del XML.');
  for(const value of [...values].sort((a,b)=>b.fraction-a.fraction||a.index-b.index)){if(!remaining)break;value.cents++;remaining--;}
  values.forEach(x=>items[x.index].retention=x.cents/100);
}
function xmlPayableWithRetention(raw,before,retention){
  if(!retention)return raw;
  const gross=Math.round(before*100),withheld=Math.round(retention*100),net=gross-withheld;
  if(!Number.isSafeInteger(gross)||net<0)throw new Error('La retención supera el valor pagable de la factura.');
  if(raw!=null&&Math.round(raw*100)!==gross&&Math.round(raw*100)!==net)
    throw new Error('El total XML no coincide con el importe antes o después de retenciones. Revisa anticipos, cargos y redondeos antes de guardar.');
  return net/100;
}
function extractInvoiceData(documentNode) {
  const root = documentNode.documentElement;
  const documentType = localName(root);
  if (!['Invoice', 'CreditNote', 'DebitNote'].includes(documentType)) return null;
  const issueDate = textAt(root, ['IssueDate']);
  const invoiceYear = Number(issueDate.slice(0, 4));
  const lineName = documentType === 'CreditNote' ? 'CreditNoteLine' : documentType === 'DebitNote' ? 'DebitNoteLine' : 'InvoiceLine';
  const quantityName = documentType === 'CreditNote' ? 'CreditedQuantity' : documentType === 'DebitNote' ? 'DebitedQuantity' : 'InvoicedQuantity';
  const monetary = childByLocal(root, 'LegalMonetaryTotal') || childByLocal(root, 'RequestedMonetaryTotal');
  const items = childrenByLocal(root, lineName).map((line) => {
    const quantityNode = childByLocal(line, quantityName);
    const itemNode = childByLocal(line, 'Item');
    const priceNode = childByLocal(line, 'Price');
    const lineAdjustments = childrenByLocal(line, 'AllowanceCharge');
    const lineDiscounts = lineAdjustments.filter((adjustment) => /^false$/i.test(textAt(adjustment, ['ChargeIndicator'])));
    const lineSurcharges = lineAdjustments.filter((adjustment) => /^true$/i.test(textAt(adjustment, ['ChargeIndicator'])));
    const description = firstDescendantText(itemNode, 'Description', 'Name');
    const code = firstDescendantText(nodeAt(itemNode, ['SellersItemIdentification']) || nodeAt(itemNode, ['StandardItemIdentification']) || itemNode, 'ID');
    const properties = extractItemProperties(itemNode);
    let serials = extractMotoSerials(properties, itemNode);
    const motor = joinUnique(serials.map((serial) => serial.motor)) || propertyValue(properties.filter((property) => normalizePropertyName(property.name) !== 'informacionmoto'), ['motor', 'engine']) || identifierInDescription(description, 'motor|engine');
    const chassis = joinUnique(serials.map((serial) => serial.chassis || serial.vin)) || propertyValue(properties.filter((property) => normalizePropertyName(property.name) !== 'informacionmoto'), ['chasis', 'chassis', 'vin', 'bastidor'])
      || firstDescendantText(nodeAt(itemNode, ['ItemInstance']), 'SerialID')
      || identifierInDescription(description, 'chasis|chassis|vin|bastidor');
    if (!serials.length && (motor || chassis)) serials = [{ number: 1, serial: '', motor, chassis, vin: '', color: '', technical: '', model: '', raw: description }];
    const inferredColor = inferColorFromDescription(description);
    const descriptionYear = extractModelYear(description);
    serials = serials.map((serial) => ({
      ...serial,
      color: serial.color || inferredColor,
      model: extractModelYear(serial.model) || descriptionYear || inferModelYearFromVin(serial.vin || serial.chassis, invoiceYear),
    }));
    const lineTaxComponents = [...extractTaxComponents(line, 'TaxTotal'), ...extractTaxComponents(line, 'WithholdingTaxTotal')];
    const quantity = numeric(quantityNode ? directText(quantityNode) : '');
    const unitPrice = numeric(textAt(priceNode, ['PriceAmount']));
    const lineTotal = numeric(textAt(line, ['LineExtensionAmount']));
    const discount = lineDiscounts.reduce((sum, adjustment) => sum + (numeric(textAt(adjustment, ['Amount'])) || 0), 0);
    const surcharge = lineSurcharges.reduce((sum, adjustment) => sum + (numeric(textAt(adjustment, ['Amount'])) || 0), 0);
    const rawDiscountRate = numeric(textAt(lineDiscounts[0], ['MultiplierFactorNumeric']));
    const discountRate = rawDiscountRate === null ? (discount ? numeric((discount / Math.max((quantity || 0) * (unitPrice || 0), 1) * 100).toFixed(4)) : 0) : (Math.abs(rawDiscountRate) <= 1 ? rawDiscountRate * 100 : rawDiscountRate);
    const grossTotal = quantity !== null && unitPrice !== null ? quantity * unitPrice : (lineTotal === null ? null : lineTotal + discount - surcharge);
    return {
      line: textAt(line, ['ID']), code, description, motor, chassis, serials, properties,
      classification: inferLineClassification(description),
      quantity,
      unit: quantityNode?.getAttribute('unitCode') || '',
      unitPrice, grossTotal, discount, discountRate, surcharge, lineTotal,
      tax: lineTaxComponents.filter((component) => !component.retention).reduce((sum, component) => sum + (component.amount || 0), 0),
      xmlRetentionComponents: lineTaxComponents.filter(component=>component.retention),
      retention: lineTaxComponents.filter((component) => component.retention&&includeXmlRetention(component)).reduce((sum, component) => sum + (component.amount || 0), 0),
    };
  });
  const rootTaxComponents = [...extractTaxComponents(root, 'TaxTotal'), ...extractTaxComponents(root, 'WithholdingTaxTotal')];
  const taxes = rootTaxComponents.filter((component) => !component.retention);
  const standardRetentions = rootTaxComponents.filter((component) => component.retention);
  const lineRetentions=items.flatMap(item=>item.xmlRetentionComponents);
  // Select the source before filtering: custom totals must not resurrect self-withholding.
  const retentionSource=standardRetentions.length?standardRetentions:lineRetentions.length?lineRetentions:extractCustomRetentions(root);
  let retentions = retentionSource.filter(component=>includeXmlRetention(component)&&(component.amount||0)>0);
  const explicitLineRetention = items.reduce((sum, item) => sum + (item.retention || 0), 0);
  const retentionTotal = Math.round(Math.max(retentions.reduce((sum, retention) => sum + (retention.amount || 0), 0),explicitLineRetention)*100)/100;
  if(explicitLineRetention>retentions.reduce((sum,x)=>sum+(x.amount||0),0))retentions=[{name:'Retenciones de líneas',rate:null,taxableAmount:null,amount:explicitLineRetention,retention:true}];
  const pendingRetention = Math.max(retentionTotal - explicitLineRetention, 0);
  if (pendingRetention > 0 && items.length) {
    const bases = items.map((item) => Math.max(item.lineTotal || item.grossTotal || 0, 0));
    const totalBase = bases.reduce((sum, base) => sum + base, 0);
    let allocated = 0;
    items.forEach((item, index) => {
      const share = index === items.length - 1 ? pendingRetention - allocated : (totalBase > 0 ? pendingRetention * bases[index] / totalBase : pendingRetention / items.length);
      item.retention = (item.retention || 0) + share;
      allocated += share;
    });
  }
  normalizeXmlRetentionLines(items,retentionTotal);
  const charges = childrenByLocal(root, 'AllowanceCharge').filter((charge) => /^true$/i.test(textAt(charge, ['ChargeIndicator']))).map((charge) => {
    const reason = textAt(charge, ['AllowanceChargeReason']) || textAt(charge, ['AllowanceChargeReasonCode']) || 'Cargo';
    return { reason, amount: numeric(textAt(charge, ['Amount'])), baseAmount: numeric(textAt(charge, ['BaseAmount'])), isFreight: /flete|freight|transporte|env[ií]o/i.test(reason) };
  });
  items.filter((item) => /flete|freight|transporte|env[ií]o/i.test(item.description)).forEach((item) => charges.push({ reason: item.description, amount: item.lineTotal, baseAmount: item.lineTotal, isFreight: true }));
  const paymentMeans = childByLocal(root, 'PaymentMeans');
  const informedDueDate = textAt(root, ['DueDate']) || firstDescendantText(paymentMeans, 'PaymentDueDate');
  const paymentMeansCode = firstDescendantText(paymentMeans, 'ID');
  const informedCreditDays = daysBetweenDates(issueDate, informedDueDate);
  const paymentCondition = paymentMeansCode === '2' || informedCreditDays > 0 ? 'CREDITO' : 'CONTADO';
  const creditDays = paymentCondition === 'CREDITO' ? (informedCreditDays || 30) : 0;
  const dueDate = paymentCondition === 'CREDITO' ? (informedCreditDays > 0 ? informedDueDate : datePlusDays(issueDate, creditDays)) : issueDate;
  const chargeTotal = numeric(textAt(monetary, ['ChargeTotalAmount']));
  const freight = charges.filter((charge) => charge.isFreight).reduce((sum, charge) => sum + (charge.amount || 0), 0);
  const otherCharges = chargeTotal === null
    ? charges.filter((charge) => !charge.isFreight).reduce((sum, charge) => sum + (charge.amount || 0), 0)
    : Math.max(chargeTotal - freight, 0);
  const netSubtotal = numeric(textAt(monetary, ['LineExtensionAmount']));
  const lineDiscountTotal = items.reduce((sum, item) => sum + (item.discount || 0), 0);
  const allowanceTotal = numeric(textAt(monetary, ['AllowanceTotalAmount'])) ?? lineDiscountTotal;
  const grossSubtotal = items.reduce((sum, item) => sum + (item.grossTotal || 0), 0) || (netSubtotal === null ? null : netSubtotal + allowanceTotal);
  const rawPayable=numeric(textAt(monetary,['PayableAmount']));
  const inclusive=numeric(textAt(monetary,['TaxInclusiveAmount']))??((numeric(textAt(monetary,['TaxExclusiveAmount']))??((netSubtotal??items.reduce((s,x)=>s+(x.lineTotal||0),0))-(numeric(textAt(monetary,['AllowanceTotalAmount']))??0)+(chargeTotal??0)))+taxes.reduce((s,x)=>s+(x.amount||0),0));
  const beforeRetention=inclusive-(numeric(textAt(monetary,['PrepaidAmount']))??0)+(numeric(textAt(monetary,['PayableRoundingAmount']))??0);
  return {
    documentType,
    number: textAt(root, ['ID']),
    cufeCude: textAt(root, ['UUID']),
    issueDate,
    dueDate,
    paymentCondition,
    creditDays,
    autoCreateItems: true,
    currency: textAt(root, ['DocumentCurrencyCode']) || 'COP',
    supplier: extractParty(root, 'AccountingSupplierParty'),
    customer: extractParty(root, 'AccountingCustomerParty'),
    totals: {
      cost: netSubtotal,
      grossSubtotal,
      taxExclusive: numeric(textAt(monetary, ['TaxExclusiveAmount'])),
      taxInclusive: numeric(textAt(monetary, ['TaxInclusiveAmount'])),
      allowances: allowanceTotal,
      charges: chargeTotal,
      otherCharges,
      payable: xmlPayableWithRetention(rawPayable,beforeRetention,retentionTotal),
      xmlPayable: rawPayable,
      freight,
      retentions: retentionTotal,
    },
    taxes, retentions, charges, items,
  };
}
function inferType(value) {
  if (value === '') return 'vacío';
  if (/^(true|false)$/i.test(value)) return 'booleano';
  if (/^-?\d+(?:[.,]\d+)?$/.test(value)) return 'número';
  if (/^\d{4}-\d{2}-\d{2}(?:T.*)?$/.test(value)) return 'fecha';
  return 'texto';
}

function elementToJson(element) {
  const result = {};
  for (const attribute of element.attributes) result[`@${attribute.name}`] = attribute.value;
  const children = elementChildren(element);
  const text = directText(element);
  if (!children.length) return Object.keys(result).length ? { ...result, ...(text ? { '#text': text } : {}) } : text;
  if (text) result['#text'] = text;
  for (const child of children) {
    const key = child.nodeName;
    const value = elementToJson(child);
    if (Object.prototype.hasOwnProperty.call(result, key)) result[key] = Array.isArray(result[key]) ? [...result[key], value] : [result[key], value];
    else result[key] = value;
  }
  return result;
}

function markDescendants(element, set) {
  set.add(element);
  elementChildren(element).forEach((child) => markDescendants(child, set));
}
function flattenRecord(element) {
  const record = {};
  function walk(node, prefix) {
    for (const attr of node.attributes) record[prefix ? `${prefix}.@${attr.name}` : `@${attr.name}`] = attr.value;
    const text = directText(node);
    if (text) record[prefix || '#text'] = text;
    const counts = new Map();
    elementChildren(node).forEach((child) => counts.set(child.nodeName, (counts.get(child.nodeName) || 0) + 1));
    const indexes = new Map();
    for (const child of elementChildren(node)) {
      const current = (indexes.get(child.nodeName) || 0) + 1;
      indexes.set(child.nodeName, current);
      const label = counts.get(child.nodeName) > 1 ? `${child.nodeName}[${current}]` : child.nodeName;
      walk(child, prefix ? `${prefix}.${label}` : label);
    }
  }
  walk(element, '');
  return record;
}
function findDetailGroups(root) {
  const groups = [];
  const repeatedElements = new Set();
  function visit(parent, parentPath) {
    const grouped = new Map();
    for (const child of elementChildren(parent)) {
      if (!grouped.has(child.nodeName)) grouped.set(child.nodeName, []);
      grouped.get(child.nodeName).push(child);
    }
    for (const [name, nodes] of grouped) {
      const path = `${parentPath}/${name}`;
      if (nodes.length > 1) {
        nodes.forEach((node) => markDescendants(node, repeatedElements));
        groups.push({ path, name, nodes, rows: nodes.map(flattenRecord) });
      }
      nodes.forEach((node) => visit(node, path));
    }
  }
  visit(root, `/${root.nodeName}`);
  return { groups, repeatedElements };
}
function collectFields(element, path, fields, repeatedElements) {
  for (const attribute of element.attributes) fields.push({ path: `${path}/@${attribute.name}`, value: attribute.value, type: 'atributo', repeated: repeatedElements.has(element) });
  const text = directText(element);
  if (text) fields.push({ path, value: text, type: inferType(text), repeated: repeatedElements.has(element) });
  const counts = new Map();
  elementChildren(element).forEach((child) => counts.set(child.nodeName, (counts.get(child.nodeName) || 0) + 1));
  const indexes = new Map();
  for (const child of elementChildren(element)) {
    const index = (indexes.get(child.nodeName) || 0) + 1;
    indexes.set(child.nodeName, index);
    collectFields(child, `${path}/${child.nodeName}${counts.get(child.nodeName) > 1 ? `[${index}]` : ''}`, fields, repeatedElements);
  }
}

function parseXml(source) {
  const doc = new DOMParser().parseFromString(source, 'application/xml');
  const error = doc.querySelector('parsererror');
  if (error) throw new Error(error.textContent.replace(/\s+/g, ' ').trim());
  if (!doc.documentElement) throw new Error('El documento no tiene un elemento raíz.');
  return doc;
}
async function analyze() {
  hideError();
  const source = elements.xmlInput.value.trim();
  if (!source) return showError('Carga un archivo o pega contenido XML para comenzar.');
  try {
    const containerDocument = parseXml(source);
    const embeddedDocument = findEmbeddedBusinessDocument(containerDocument);
    const doc = embeddedDocument || containerDocument;
    const root = doc.documentElement;
    const { groups, repeatedElements } = findDetailGroups(root);
    const fields = [];
    collectFields(root, `/${root.nodeName}`, fields, repeatedElements);
    const primaryJson = { [root.nodeName]: elementToJson(root) };
    Object.assign(state, {
      document: doc,
      containerDocument: embeddedDocument ? containerDocument : null,
      invoice: extractInvoiceData(doc),
      json: embeddedDocument ? { documentoComercial: primaryJson, contenedor: { tipo: containerDocument.documentElement.nodeName } } : primaryJson,
      fields,
      headers: fields.filter((field) => !field.repeated),
      details: groups,
      purchaseWorkflow: null,
    });
    renderResults();
    await persistAnalyzedSupplier(state.invoice);
  } catch (error) { showError(`No se pudo interpretar el XML. ${error.message}`); }
}

function renderResults() {
  const root = state.document.documentElement;
  elements.documentTitle.textContent = state.fileName || localName(root);
  renderInvoice();
  document.body.classList.add('has-results');
  elements.results.hidden = false;
  elements.results.scrollIntoView({ behavior: 'smooth', block: 'start' });
}
function formatCurrency(value, currency = 'COP') {
  if (value === null || value === undefined) return 'No informado';
  const validCurrency = /^[A-Z]{3}$/.test(currency) ? currency : 'COP';
  return new Intl.NumberFormat('es-CO', { style: 'currency', currency: validCurrency, maximumFractionDigits: 2 }).format(value);
}
function formatPercentage(value) {
  if (value === null || value === undefined) return '';
  return `${new Intl.NumberFormat('es-CO', { maximumFractionDigits: 2 }).format(value)} %`;
}
function buildDataTable(headers, rows) {
  if (!rows.length) return emptyMessage('No se encontraron registros en esta sección.');
  const table = document.createElement('table');
  const head = table.createTHead().insertRow();
  headers.forEach((header) => { const th = document.createElement('th'); th.textContent = header; head.append(th); });
  const body = table.createTBody();
  rows.forEach((values) => {
    const row = body.insertRow();
    values.forEach((value) => { const cell = row.insertCell(); cell.textContent = value ?? ''; });
  });
  return table;
}
function invoiceCard(title, subtitle, content, extraClass = '') {
  const card = document.createElement('article'); card.className = `result-card ${extraClass}`.trim();
  const heading = document.createElement('div'); heading.className = 'card-heading compact-heading';
  const text = document.createElement('div');
  const h3 = document.createElement('h3'); h3.textContent = title;
  const paragraph = document.createElement('p'); paragraph.textContent = subtitle;
  text.append(h3, paragraph); heading.append(text); card.append(heading);
  const wrap = document.createElement('div'); wrap.className = 'table-wrap'; wrap.append(content); card.append(wrap);
  return card;
}

function invoiceOperationalSummary(invoice) {
  const summary = document.createElement('section');
  summary.className = 'operational-summary';
  const heading = document.createElement('div');
  heading.className = 'operational-heading';
  const headingText = document.createElement('div');
  const title = document.createElement('h3');
  title.textContent = 'Efectos propuestos en el ERP';
  const copy = document.createElement('p');
  copy.textContent = 'La clasificación es editable y determina qué proceso se generará al confirmar.';
  headingText.append(title, copy);
  const badge = document.createElement('span');
  badge.className = 'review-badge';
  badge.textContent = 'REQUIERE REVISIÓN';
  heading.append(headingText, badge);
  const cards = document.createElement('div');
  cards.className = 'effect-grid';
  const definitions = [
    ['inventory', 'Entrada de mercancía', 'Afecta existencias y Kardex'],
    ['service', 'Causación de servicios', 'Afecta gasto y cuentas por pagar'],
    ['acquisition-cost', 'Costos adicionales', 'Se distribuirán al inventario'],
  ];
  definitions.forEach(([type, label, detail]) => {
    const matching = invoice.items.filter((item) => item.classification === type);
    const total = matching.reduce((sum, item) => sum + (item.lineTotal || 0), 0);
    const card = document.createElement('div');
    card.className = `effect-card ${type}`;
    const count = document.createElement('strong');
    count.textContent = String(matching.length);
    const text = document.createElement('div');
    const name = document.createElement('b');
    name.textContent = label;
    const small = document.createElement('small');
    small.textContent = `${detail} · ${formatCurrency(total, invoice.currency)}`;
    text.append(name, small);
    card.append(count, text);
    cards.append(card);
  });
  summary.append(heading, cards);
  return summary;
}

function externalProductCode(item) {
  const explicit=String(item.code||'').trim();
  if(explicit) return explicit;
  const normalized=normalizePropertyName(item.description||'ARTICULO SIN DESCRIPCION');
  let hash=2166136261;
  for(let index=0;index<normalized.length;index++){ hash^=normalized.charCodeAt(index); hash=Math.imul(hash,16777619); }
  return `DESC-${(hash>>>0).toString(16).padStart(8,'0').toUpperCase()}`;
}

function mappingForLine(data,invoice,item) {
  const supplier=data.suppliers.find(x=>x.identification===invoice.supplier.identification);
  if(!supplier) return null;
  const externalCode=externalProductCode(item).toUpperCase();
  return data.mappings.find(x=>x.active&&x.supplierId===supplier.id&&x.externalCode.toUpperCase()===externalCode)||null;
}

function compatibleArticles(data,classification) {
  if(classification==='inventory') return data.articles.filter(x=>x.active&&x.inventory);
  if(classification==='service') return data.articles.filter(x=>x.active&&(x.type==='SERVICIO'||x.type==='CONCEPTO'));
  return data.articles.filter(x=>x.active&&(x.type==='CONCEPTO'||x.type==='SERVICIO'));
}

function xmlBrandLabel(invoice,index) {
  const recognition=invoice.brandRecognition;
  if(!recognition||recognition.companyId!==String(state.erpSession?.company?.id))return 'Consultando…';
  if(recognition.status==='error')return 'No se pudo consultar';
  return recognition.status==='loading'?'Consultando…':recognition.brands[index]||'Sin reconocer';
}

async function recognizeXmlBrands(invoice) {
  const companyId=String(state.erpSession?.company?.id||'');
  if(!companyId||!apiToken())return;
  const descriptions=invoice.items.map(x=>x.description||'');
  const codes=invoice.items.map(x=>String(x.code||'').trim());
  const signature=JSON.stringify([descriptions,codes]);
  if(invoice.brandRecognition?.companyId===companyId&&invoice.brandRecognition.signature===signature)return;
  const recognition={companyId,signature,status:'loading',brands:[]};invoice.brandRecognition=recognition;
  await Promise.resolve();
  try {
    // Batch large documents without truncating descriptions or confusing row indexes.
    for(let start=0;start<descriptions.length;start+=1000){
      const batch=descriptions.slice(start,start+1000);const valid=batch.map((description,index)=>({description,index})).filter(x=>x.description.length<=300);
      if(!valid.length)continue;
      const matches=await apiRequest(`/api/v1/companies/${companyId}/master-data/brands/recognize`,{method:'POST',body:JSON.stringify({descripciones:valid.map(x=>x.description),codigos:valid.map(x=>codes[start+x.index].length<=100?codes[start+x.index]:null)})});
      matches.forEach(x=>{if(valid[x.indice])recognition.brands[start+valid[x.indice].index]=x.marca;});
    }
    recognition.status='ready';
  }catch{recognition.status='error';}
  if(state.invoice===invoice&&invoice.brandRecognition===recognition&&String(state.erpSession?.company?.id)===companyId)renderInvoice();
}

function buildHomologationPanel(invoice) {
  const context=getCompanyMasterData(); const data=context.data; const resolved=invoice.items.map(item=>mappingForLine(data,invoice,item)); const completed=resolved.filter(Boolean).length;
  const panel=document.createElement('section'); panel.className='homologation-panel';
  const heading=document.createElement('div'); heading.className='homologation-heading'; const copy=document.createElement('div'); const title=document.createElement('h3'); title.textContent='Relacionar productos del XML';
  const description=document.createElement('p'); description.textContent='A la izquierda está el producto del proveedor. A la derecha, elige el artículo que le corresponde en tu sistema.'; copy.append(title,description);
  const progress=document.createElement('span'); progress.className=`homologation-progress${completed===invoice.items.length?' complete':''}`; progress.textContent=`${completed} de ${invoice.items.length} relacionados`; heading.append(copy,progress);
  if(invoice.brandRecognition?.status==='error'){const retry=document.createElement('button');retry.type='button';retry.className='button secondary';retry.textContent='Reintentar marcas';retry.addEventListener('click',()=>{invoice.brandRecognition=null;renderInvoice();});heading.append(retry);}
  const wrap=document.createElement('div'); wrap.className='homologation-table'; const table=document.createElement('table'); const head=table.createTHead().insertRow();
  ['Producto del proveedor (XML)','Marca','Artículo correspondiente en el sistema'].forEach(text=>{const th=document.createElement('th');th.scope='col';th.textContent=text;head.append(th);});
  const body=table.createTBody(); invoice.items.forEach((item,index)=>{
    const row=body.insertRow();const source=row.insertCell();source.dataset.label='Producto del proveedor (XML)';
    const code=document.createElement('strong');code.textContent=`Línea ${item.line} · Código ${item.code||'sin código'}`;
    const product=document.createElement('p');product.textContent=item.description;
    const classification=document.createElement('small');classification.textContent=classificationLabels[item.classification]||'';source.append(code,product,classification);
    const brandCell=row.insertCell();brandCell.dataset.label='Marca';brandCell.textContent=xmlBrandLabel(invoice,index);
    const selectCell=row.insertCell();selectCell.dataset.label='Artículo en el sistema'; const select=document.createElement('select');select.setAttribute('aria-label',`Artículo del sistema para línea ${item.line}, ${item.code||item.description}`); const empty=document.createElement('option'); empty.value=''; empty.textContent='Elige el artículo del sistema…'; select.append(empty);
    const candidates=compatibleArticles(data,item.classification); const current=resolved[index];
    candidates.forEach(article=>{const option=document.createElement('option');option.value=article.id;option.textContent=`${article.code} · ${article.description}`;option.selected=current?.articleId===article.id;select.append(option);});
    if(current&&!candidates.some(x=>x.id===current.articleId)){const article=findById(data.articles,current.articleId);if(article){const option=document.createElement('option');option.value=article.id;option.textContent=`${article.code} · ${article.description}`;option.selected=true;select.append(option);}}
    select.addEventListener('change',async()=>{
      if(!select.value){ renderInvoice(); return; }
      try {
        const supplier=await ensureApiSupplier(invoice); const article=findById(data.articles,select.value);
        await apiRequest(`/api/v1/companies/${state.erpSession.company.id}/master-data/item-mappings`,{method:'POST',body:JSON.stringify({terceroId:supplier.id,codigoExterno:externalProductCode(item),descripcionExterna:item.description,articuloId:article.id,unidadMedidaId:article.unitId,factorAUnidadBase:1})});
        await loadApiCompanyContext();
      } catch(error) { showError(`No fue posible guardar la homologación. ${error.message}`); renderInvoice(); }
    }); selectCell.append(select);
    const selectedDescription=document.createElement('p');selectedDescription.className='homologation-selected';selectedDescription.textContent=select.value?select.selectedOptions[0].textContent:candidates.length?'Selecciona el mismo producto, aunque su código sea diferente al del proveedor.':'No hay artículos compatibles. Revisa el maestro de artículos y la clasificación del producto.';selectCell.append(selectedDescription);
    const status=document.createElement('span'); status.className=`mapping-status ${current?'':'pending'}`; status.textContent=current?'Relacionado':'Falta seleccionar'; selectCell.append(status);
  });
  wrap.append(table); panel.append(heading,wrap); return panel;
}

function updateXmlRetentionTotal(invoice,value) {
  if(!Number.isFinite(value)||value<0)throw new Error('Escribe una retención válida mayor o igual a cero.');
  const cents=Math.round(value*100);
  if(!Number.isSafeInteger(cents))throw new Error('El valor de retención es demasiado grande.');
  const amount=cents/100;
  const capacities=invoice.items.map(item=>Math.max(0,Math.floor(((item.lineTotal??item.grossTotal??0)+(item.tax||0))*100+1e-7)));
  const capacity=capacities.reduce((sum,x)=>sum+x,0);
  if(cents>capacity)throw new Error('La retención no puede superar el valor de los artículos más impuestos.');
  const previous=invoice.items.reduce((sum,item)=>sum+(item.retention||0),0);
  const payable=invoice.totals.payable;
  const nextPayable=payable==null?null:Math.round((payable+previous-amount)*100)/100;
  if(nextPayable!==null&&nextPayable<0)throw new Error('La retención dejaría un total a pagar negativo.');
  const shares=capacities.map(base=>capacity?Math.floor(cents*(base/capacity)):0);
  let remainder=cents-shares.reduce((sum,x)=>sum+x,0);
  for(let index=0;index<shares.length&&remainder>0;index++)if(shares[index]<capacities[index]){shares[index]++;remainder--;}
  if(remainder)throw new Error('No fue posible distribuir la retención entre los artículos.');
  invoice.originalXmlRetentions??=invoice.retentions.map(x=>({...x}));
  invoice.items.forEach((item,index)=>{item.retention=shares[index]/100;});
  invoice.totals.retentions=amount;
  if(nextPayable!==null)invoice.totals.payable=nextPayable;
  invoice.retentions=amount?[{name:'Retención ajustada manualmente',rate:null,taxableAmount:null,amount,retention:true}]:[];
  invoice.retentionEdited=true;
}

function buildXmlRetentionInput(invoice) {
  const formattedValue=()=>new Intl.NumberFormat('es-CO',{minimumFractionDigits:0,maximumFractionDigits:2}).format(invoice.totals.retentions||0);
  const input=document.createElement('input');input.type='text';input.inputMode='decimal';input.className='xml-retention-total';
  input.value=formattedValue();input.placeholder='Ej. 166.377,50';input.setAttribute('aria-label','Retención total');input.disabled=Boolean(state.purchaseWorkflow);
  input.title=input.disabled?'El documento ya está guardado.':'Usa puntos para miles y coma para decimales (166.377,50). Al modificarlo se actualiza el total a pagar.';
  input.addEventListener('change',()=>{
    try{
      if(state.purchaseWorkflow)throw new Error('El documento ya está guardado.');
      if(!input.value.trim())throw new Error('Escribe el valor de retención; usa 0 si no aplica.');
      const value=input.value.trim();
      if(!/^(?:\d+|\d{1,3}(?:\.\d{3})+)(?:,\d{1,2})?$/.test(value))throw new Error('Usa puntos para miles y coma para decimales, por ejemplo 166.377,50.');
      updateXmlRetentionTotal(invoice,Number(value.replace(/\./g,'').replace(',','.')));input.value=formattedValue();renderInvoice();
    }catch(error){input.value=formattedValue();showError(error.message);}
  });
  return input;
}

function buildInvoiceClassificationTable(invoice) {
  if (!invoice.items.length) return emptyMessage('No se encontraron líneas en la factura.');
  const table = document.createElement('table');
  table.className = 'classification-table';
  const headers = ['Clasificación', 'Línea', 'Código', 'Descripción', 'Marca', 'Cantidad', 'Unidad', 'Precio unitario', 'Subtotal bruto', 'Descuento', 'Descuento %', 'Impuesto', 'Retención', 'Total neto'];
  const head = table.createTHead().insertRow();
  headers.forEach((header) => { const th = document.createElement('th'); th.textContent = header; head.append(th); });
  const body = table.createTBody();
  invoice.items.forEach((item, index) => {
    const row = body.insertRow();
    const classificationCell = row.insertCell();
    const select = document.createElement('select');
    select.className = `classification-select ${item.classification}`;
    Object.entries(classificationLabels).forEach(([value, label]) => {
      const option = document.createElement('option');
      option.value = value;
      option.textContent = label;
      option.selected = item.classification === value;
      select.append(option);
    });
    select.addEventListener('change', () => {
      state.invoice.items[index].classification = select.value;
      select.className = `classification-select ${select.value}`;
      renderInvoice();
    });
    classificationCell.append(select);
    [item.line, item.code, item.description, xmlBrandLabel(invoice,index), item.quantity, item.unit, formatCurrency(item.unitPrice, invoice.currency), formatCurrency(item.grossTotal, invoice.currency), formatCurrency(item.discount, invoice.currency), formatPercentage(item.discountRate), formatCurrency(item.tax, invoice.currency), formatCurrency(item.retention, invoice.currency), formatCurrency(item.lineTotal, invoice.currency)]
      .forEach((value) => { const cell = row.insertCell(); cell.textContent = value ?? ''; });
  });
  return table;
}

function mappedLine(invoice,item) { return mappingForLine(getCompanyMasterData().data,invoice,item); }
function documentTypeForApi(value) { return ({Invoice:'FACTURA',CreditNote:'NOTA_CREDITO',DebitNote:'NOTA_DEBITO'})[value]||'FACTURA'; }

const xmlSerialMissingFields = new WeakMap();
function buildXmlSerialsCard(invoice, editable) {
  const units = invoice.items.flatMap(item => item.serials.map(serial => ({ item, serial })));
  if (!units.length) return null;

  const table = buildDataTable(
    ['Línea', 'Código', 'Moto #', 'Descripción', 'Motor', 'Chasis', 'VIN', 'Color', 'Modelo (año)'],
    units.map(({ item, serial }) => [item.line, item.code, serial.number, item.description, serial.motor, serial.chassis, serial.vin, serial.color, serial.model]),
  );
  let hasInputs = false;
  if (editable) units.forEach(({ item, serial }, index) => {
    if (item.classification !== 'inventory') return;
    const missing = xmlSerialMissingFields.get(serial) ?? { color: !serial.color, model: !serial.model };
    xmlSerialMissingFields.set(serial, missing);
    const fields = [
      { key: 'color', column: 7, label: 'Color', hint: 'Color confirmado', maxLength: 80 },
      { key: 'model', column: 8, label: 'Año modelo', hint: '4 dígitos', maxLength: 4 },
    ];
    for (const { key, column, label, hint, maxLength } of fields) {
      if (!missing[key]) continue;
      const input = document.createElement('input');
      input.type = 'text';
      input.className = 'classification-select';
      input.maxLength = maxLength;
      input.placeholder = hint;
      input.value = serial[key] ?? '';
      input.setAttribute('aria-label', `${label} de la moto ${serial.number ?? 1}, línea ${item.line}`);
      if (key === 'model') { input.inputMode = 'numeric'; input.pattern = '[0-9]{4}'; }
      input.addEventListener('input', () => { serial[key] = input.value.trim(); });
      table.tBodies[0].rows[index].cells[column].replaceChildren(input);
      hasInputs = true;
    }
  });
  const summary = `${units.length} motos identificadas`;
  return invoiceCard('Seriales de motos', hasInputs ? `${summary}. Completa el color y el año modelo cuando tengas el dato confirmado.` : summary, table, 'invoice-table-card serials-card');
}

function buildSupplierDocumentPayload(invoice,preparation=null) {
  requireSupplierIdentity(invoice.supplier);
  const classification={inventory:'INVENTARIO',service:'SERVICIO_GASTO','acquisition-cost':'COSTO_ADQUISICION'};
  const lineas=invoice.items.map((item,index)=>{
    const mapping=mappedLine(invoice,item); const serials=item.serials.length?item.serials:(item.motor||item.chassis?[{number:1,motor:item.motor,chassis:item.chassis,raw:item.description}]:[]);
    if(item.classification==='inventory'&&serials.some(serial=>xmlSerialMissingFields.get(serial)?.model&&serial.model&&!/^[0-9]{4}$/.test(serial.model)))
      throw new Error(`Ingresa el año modelo en cuatro dígitos para la línea ${item.line||index+1}.`);
    return {
      numeroLinea:Number(item.line)||index+1,articuloId:mapping?.articleId||null,codigoExterno:externalProductCode(item),descripcion:item.description||`Línea ${index+1}`,
      clasificacion:classification[item.classification],cantidad:item.quantity||1,unidadMedidaId:mapping?.unitId||findById(getCompanyMasterData().data.articles,mapping?.articleId)?.unitId||null,
      unidadCodigo:item.unit||'UND',manejaSerial:serials.length>0,
      factorAUnidadBase:mapping?.factor||1,precioUnitario:item.unitPrice||0,subtotalBruto:item.grossTotal??item.lineTotal??0,descuento:item.discount||0,
      impuesto:item.tax||0,cargo:item.surcharge||0,totalNeto:item.lineTotal??Math.max((item.grossTotal||0)-(item.discount||0)+(item.surcharge||0),0),
      retencion:item.retention||0,
      numeroLote:null,fechaVencimiento:null,
      seriales:serials.map((serial,serialIndex)=>({numeroUnidad:serial.number||serialIndex+1,serial:serial.serial||null,motor:serial.motor||null,chasis:serial.chassis||null,vin:serial.vin||null,color:serial.color||null,modelo:serial.model||null,informacionOriginal:serial.raw||null})),
    };
  });
  const taxTotal=invoice.taxes.reduce((sum,tax)=>sum+(tax.amount||0),0); const lineCharges=invoice.items.reduce((sum,item)=>sum+(item.surcharge||0),0);
  const supplier=invoice.supplier;const payload={ proveedorIdentificacion:supplier.identification,proveedorRazonSocial:supplier.name||'Proveedor desde XML',proveedorTipoIdentificacion:supplier.identificationType||'NIT',proveedorDigitoVerificacion:supplier.verificationDigit||null,proveedorNombreComercial:supplier.commercialName||null,proveedorResponsabilidadFiscal:supplier.taxResponsibility||null,proveedorRegimenFiscalCodigo:supplier.taxSchemeCode||null,proveedorRegimenFiscalNombre:supplier.taxSchemeName||null,proveedorDireccion:supplier.address||null,proveedorCiudadCodigo:supplier.cityCode||null,proveedorCiudad:supplier.city||null,proveedorDepartamentoCodigo:supplier.departmentCode||null,proveedorDepartamento:supplier.department||null,proveedorCodigoPostal:supplier.postalCode||null,proveedorPaisCodigo:supplier.countryCode||null,proveedorPais:supplier.country||null,proveedorContactoNombre:supplier.contactName||null,proveedorTelefono:supplier.phone||null,proveedorCorreo:supplier.email||null,proveedorSitioWeb:supplier.website||null,proveedorDatosXmlJson:JSON.stringify(supplier.xmlFields||{}),tipoDocumento:documentTypeForApi(invoice.documentType),numeroDocumento:invoice.number,
    fechaDocumento:invoice.issueDate,fechaVencimiento:invoice.dueDate||null,condicionPago:invoice.paymentCondition||'CONTADO',diasCredito:Number(invoice.creditDays)||0,crearArticulosFaltantes:invoice.autoCreateItems!==false,moneda:invoice.currency||'COP',cufeCude:invoice.cufeCude||null,fuente:'XML_DIAN',
    subtotalBruto:invoice.totals.grossSubtotal??invoice.totals.cost??0,descuentoTotal:invoice.totals.allowances||0,impuestoTotal:taxTotal,cargoTotal:invoice.totals.charges??lineCharges,
    totalPagar:invoice.totals.payable??0,xmlOriginal:elements.xmlInput.value.trim(),documentoGuid:null,lineas };
  if(preparation) Object.assign(payload,preparation);
  return payload;
}

async function refreshPurchaseWorkflow(documentId,receiptId=null,saveResult=null) {
  const companyId=state.erpSession.company.id; const workflow=await apiRequest(`/api/v1/companies/${companyId}/supplier-documents/${documentId}`);
  const effectiveReceipt=receiptId||workflow.recepcionMercanciaId; let movements=[];
  if(effectiveReceipt) movements=await apiRequest(`/api/v1/companies/${companyId}/receipts/${effectiveReceipt}/movements`);
  const accrual=workflow.causacionServicioId?await apiRequest(`/api/v1/companies/${companyId}/service-accruals/${workflow.causacionServicioId}`):null;
  state.purchaseWorkflow={documentId,receiptId:effectiveReceipt,causacionId:workflow.causacionServicioId,workflow,movements,accrual,lastCreatedItems:saveResult?.articulosCreados??state.purchaseWorkflow?.lastCreatedItems??0}; renderInvoice();
}

function accountingToday() {
  return new Intl.DateTimeFormat('sv-SE',{timeZone:state.erpSession?.company?.zonaHoraria||'America/Bogota',year:'numeric',month:'2-digit',day:'2-digit'}).format(new Date());
}
function receiptPeriodForDate(date,periods=state.apiContext?.periods||[]) {
  const matches=periods.filter(p=>['ABIERTO','REABIERTO'].includes(p.estado)&&date>=p.fechaInicio.slice(0,10)&&date<=p.fechaFin.slice(0,10));
  return matches.length===1?matches[0]:null;
}
function bindReceiptAccountingDate(date,period,container,onChange=()=>{}) {
  const notice=document.createElement('p');notice.className='workflow-notice';container.append(notice);
  const sync=()=>{
    const match=receiptPeriodForDate(date.value);
    period.value=match?String(match.periodoInventarioId):'';
    date.setCustomValidity(match?'':'No hay un período abierto para esta fecha contable.');
    notice.textContent=match?`Período automático: ${match.codigo} · ${match.estado}`:'No hay un período abierto para esta fecha contable. Abre el mes en Inventarios → Períodos de inventario.';
    onChange();
  };
  date.addEventListener('change',sync);sync();return sync;
}
function supplierDocumentPreparationPayload({hasInventory,hasServices,bodegaId,periodoInventarioId,fechaContable,numeroDocumento}) {
  return {
      prepararProcesos:hasInventory||hasServices,
      bodegaId:hasInventory?Number(bodegaId):null,
      periodoInventarioId:hasInventory?Number(periodoInventarioId):null,
      fechaContable,
      numeroRecepcion:hasInventory?`ENT-${numeroDocumento}`.slice(0,50):null,
      numeroCausacion:hasServices?`CAU-${numeroDocumento}`.slice(0,50):null
    };
}
async function prepareSupplierDocumentForReceipt(documentId,options) {
  if(!options.hasInventory&&!options.hasServices) return { recepcionMercanciaId:null, causacionServicioId:null };
  return apiRequest(`/api/v1/companies/${state.erpSession.company.id}/supplier-documents/${documentId}/prepare`,{
    method:'POST',
    body:JSON.stringify(supplierDocumentPreparationPayload(options))
  });
}

function buildPurchaseWorkflowPanel(invoice) {
  const panel=document.createElement('section'); panel.className='purchase-workflow-panel';
  const heading=document.createElement('div'); heading.className='purchase-workflow-heading'; heading.innerHTML='<div><span>REGISTRO ERP</span><h3>Guardar la entrada de mercancía</h3><p>Puedes conservar un borrador o guardar y contabilizar todo en una sola acción.</p></div>';
  panel.append(heading);
  if(!state.apiContext){ const notice=document.createElement('p'); notice.className='workflow-notice'; notice.textContent='Cargando bodegas, periodos y homologaciones de la empresa…'; panel.append(notice); return panel; }

  const inventoryLines=invoice.items.filter(x=>x.classification==='inventory'); const serviceLines=invoice.items.filter(x=>x.classification==='service');
  if(inventoryLines.length&&!state.apiContext.warehouses.length){
    const setup=document.createElement('div');setup.className='workflow-notice';setup.textContent=warehouseCatalogMessage(state.apiContext.warehouseCatalog,true);
    panel.append(setup);return panel;
  }
  const pending=inventoryLines.filter(item=>!mappedLine(invoice,item)); const workflow=state.purchaseWorkflow?.workflow;
  const controls=document.createElement('div'); controls.className='workflow-controls';
  const warehouse=document.createElement('select'); warehouse.innerHTML='<option value="">Selecciona bodega…</option>'; state.apiContext.warehouses.forEach(x=>warehouse.add(new Option(`${x.codigo} · ${x.nombre}`,x.bodegaId)));
  const period=document.createElement('select'); period.innerHTML='<option value="">Selecciona periodo…</option>'; state.apiContext.periods.forEach(x=>period.add(new Option(`${x.codigo} · ${x.estado}`,x.periodoInventarioId)));
  if(state.apiContext.warehouses.length===1)warehouse.value=String(state.apiContext.warehouses[0].bodegaId);if(state.apiContext.periods.length===1)period.value=String(state.apiContext.periods[0].periodoInventarioId);
  const date=document.createElement('input'); date.type='date'; date.value=invoice.accountingDate||accountingToday();date.addEventListener('change',()=>{invoice.accountingDate=date.value;});
  const invoiceDate=document.createElement('input');invoiceDate.type='date';invoiceDate.value=invoice.issueDate||'';invoiceDate.readOnly=true;
  const payment=document.createElement('select'); payment.innerHTML='<option value="CONTADO">Contado</option><option value="CREDITO">Crédito</option>'; payment.value=invoice.paymentCondition||'CONTADO';
  const creditDays=document.createElement('input'); creditDays.type='number'; creditDays.min='1'; creditDays.max='3650'; creditDays.value=String(invoice.creditDays||30); creditDays.title='Días de crédito';
  const autoCreateLabel=document.createElement('label'); autoCreateLabel.className='workflow-check'; const autoCreate=document.createElement('input'); autoCreate.type='checkbox'; autoCreate.checked=invoice.autoCreateItems!==false; const autoText=document.createElement('span'); autoText.textContent='Crear artículos faltantes'; autoCreateLabel.append(autoCreate,autoText);
  const controlField=(labelText,control)=>{const field=document.createElement('label');field.className='workflow-field';const label=document.createElement('span');label.textContent=labelText;field.append(label,control);return field;};
  const warehouseControl=controlField('Bodega',warehouse);const periodControl=controlField('Periodo de inventario',period);periodControl.hidden=true;const dateControl=controlField('Fecha contable',date);const paymentControl=controlField('Condición de pago',payment);const creditControl=controlField('Días de crédito',creditDays);
  warehouseControl.hidden=inventoryLines.length===0;
  controls.append(warehouseControl,controlField('Fecha de factura',invoiceDate),dateControl,paymentControl,creditControl,autoCreateLabel); panel.append(controls);

  const actions=document.createElement('div'); actions.className='workflow-actions';
  const save=document.createElement('button'); save.type='button'; save.className='button secondary'; save.textContent=workflow?'Borrador guardado':inventoryLines.length?'Guardar borrador para recepción':'Guardar solo como borrador'; save.disabled=Boolean(workflow);
  const complete=document.createElement('button'); complete.type='button'; complete.className='button primary large'; complete.textContent=workflow?.recepcionEstado==='CONTABILIZADA'?'Entrada contabilizada':workflow?.recepcionMercanciaId?'Contabilizar entrada':inventoryLines.length?'Guardar y contabilizar entrada':'Guardar y preparar causación'; complete.disabled=workflow?.recepcionEstado==='CONTABILIZADA';
  const openTray=document.createElement('button');openTray.type='button';openTray.className='button secondary';openTray.textContent='Ver entradas guardadas';openTray.addEventListener('click',showSavedPurchases);
  actions.append(save,complete,openTray); panel.append(actions);
  const readiness=document.createElement('p'); panel.append(readiness);

  const updateCompleteState=()=>{ const missingWarehouse=inventoryLines.length>0&&(!period.value||(!workflow?.recepcionMercanciaId&&!warehouse.value)); complete.disabled=workflow?.recepcionEstado==='CONTABILIZADA'||(pending.length>0&&!autoCreate.checked)||missingWarehouse; save.disabled=Boolean(workflow)||(pending.length>0&&!autoCreate.checked)||missingWarehouse; };
  const updatePayment=()=>{ invoice.paymentCondition=payment.value; invoice.creditDays=payment.value==='CREDITO'?Math.max(Number(creditDays.value)||30,1):0; creditControl.hidden=payment.value!=='CREDITO'; invoice.dueDate=payment.value==='CREDITO'?datePlusDays(invoice.issueDate,invoice.creditDays):invoice.issueDate; };
  const updateAutoCreate=()=>{ invoice.autoCreateItems=autoCreate.checked; save.disabled=Boolean(workflow)||(pending.length>0&&!autoCreate.checked); readiness.className=`workflow-readiness${pending.length&&!autoCreate.checked?' pending':''}`; readiness.textContent=pending.length?(autoCreate.checked?`${pending.length} artículo(s) se crearán usando primero el código del proveedor y quedarán homologados automáticamente.`:`${pending.length} línea(s) requieren homologación manual antes de guardar.`):'Datos revisados: descuentos, impuestos, fletes y seriales se guardarán con el XML original.'; updateCompleteState(); };
  payment.addEventListener('change',updatePayment); creditDays.addEventListener('input',updatePayment); autoCreate.addEventListener('change',updateAutoCreate); updatePayment(); updateAutoCreate();
  warehouse.addEventListener('change',updateCompleteState); period.addEventListener('change',updateCompleteState);
  if(inventoryLines.length)bindReceiptAccountingDate(date,period,panel,updateCompleteState);
  save.addEventListener('click',async()=>{ try { updatePayment(); save.disabled=true; save.textContent='Guardando para recepción…'; const preparation={hasInventory:inventoryLines.length>0,hasServices:serviceLines.length>0,bodegaId:warehouse.value,periodoInventarioId:period.value,fechaContable:date.value,numeroDocumento:invoice.number}; const result=await apiRequest(`/api/v1/companies/${state.erpSession.company.id}/supplier-documents`,{method:'POST',body:JSON.stringify(buildSupplierDocumentPayload(invoice,supplierDocumentPreparationPayload(preparation)))}); let receiptId=result.recepcionMercanciaId;if((inventoryLines.length||serviceLines.length)&&!receiptId){const prepared=await prepareSupplierDocumentForReceipt(result.documentoProveedorId,preparation);receiptId=prepared.recepcionMercanciaId;} await loadApiCompanyContext(); await refreshPurchaseWorkflow(result.documentoProveedorId,receiptId,result); showSuccess(receiptId?'Borrador preparado para recepción física. El auxiliar ya puede verlo.':'Borrador guardado. Puedes recuperarlo desde Entradas guardadas.'); if(inventoryLines.length)await printSavedPurchaseEntry(result.documentoProveedorId); } catch(error){ showError(`No fue posible guardar la entrada. ${error.message}`); save.disabled=false; save.textContent=inventoryLines.length?'Guardar borrador para recepción':'Guardar solo como borrador'; } });
  complete.addEventListener('click',async()=>{if(inventoryLines.length&&!window.confirm(`Se guardará y contabilizará la factura ${invoice.number}. Esto afectará existencias y Kardex. ¿Deseas continuar?`))return;try{if(inventoryLines.length&&!receiptPeriodForDate(date.value))throw new Error('Abre el período de la fecha contable antes de guardar.');updatePayment();complete.disabled=true;complete.textContent='Guardando y contabilizando…';let documentId=workflow?.documentoProveedorId;let current=workflow;let saveResult=null;const preparation={hasInventory:inventoryLines.length>0,hasServices:serviceLines.length>0,bodegaId:warehouse.value,periodoInventarioId:period.value,fechaContable:date.value,numeroDocumento:invoice.number};if(!documentId){saveResult=await apiRequest(`/api/v1/companies/${state.erpSession.company.id}/supplier-documents`,{method:'POST',body:JSON.stringify(buildSupplierDocumentPayload(invoice,supplierDocumentPreparationPayload(preparation)))});documentId=saveResult.documentoProveedorId;current=await apiRequest(`/api/v1/companies/${state.erpSession.company.id}/supplier-documents/${documentId}`);}let receiptId=current.recepcionMercanciaId||saveResult?.recepcionMercanciaId;if(!receiptId&&!current.causacionServicioId){const prepared=await prepareSupplierDocumentForReceipt(documentId,preparation);receiptId=prepared.recepcionMercanciaId;}const posted=receiptId&&current.recepcionEstado!=='CONTABILIZADA'?await apiRequest(`/api/v1/companies/${state.erpSession.company.id}/receipts/${receiptId}/post`,{method:'POST',body:JSON.stringify({fechaContable:date.value,correlationId:crypto.randomUUID?crypto.randomUUID():null})}):null;await loadApiCompanyContext();await refreshPurchaseWorkflow(documentId,receiptId,saveResult);showSuccess(accountingDisplayText(posted?.zeus?.mensaje||(receiptId?'Entrada guardada en Nexo.':'Documento guardado y procesos preparados.')));if(inventoryLines.length)await printSavedPurchaseEntry(documentId);}catch(error){showError(`No fue posible completar la entrada. El borrador queda recuperable en Entradas guardadas. ${error.message}`);complete.disabled=false;complete.textContent=inventoryLines.length?'Guardar y contabilizar entrada':'Guardar y preparar causación';}});

  if(workflow){ const status=document.createElement('div'); status.className='workflow-status'; status.innerHTML=`<span>Documento <strong>${workflow.estado}</strong></span><span>Pago <strong>${workflow.condicionPago==='CREDITO'?`Crédito · ${workflow.diasCredito} días`:'Contado'}</strong></span><span>Recepción <strong>${workflow.recepcionEstado||'No aplica'}</strong></span><span>Causación <strong>${workflow.causacionEstado||'No aplica'}</strong></span><span>Artículos nuevos <strong>${state.purchaseWorkflow?.lastCreatedItems||0}</strong></span><span>XML <strong>${workflow.xmlOriginalGuardado?'Guardado':'Sin original'}</strong></span>`; panel.append(status); }
  if(state.purchaseWorkflow?.movements?.length){ const wrap=document.createElement('div'); wrap.className='workflow-movements'; const h=document.createElement('h4'); h.textContent='Movimientos de Kardex generados'; wrap.append(h,buildDataTable(['Movimiento','Línea','Artículo','Cantidad','Costo unitario','Valor','Existencia posterior'],state.purchaseWorkflow.movements.map(x=>[x.movimientoInventarioId,x.numeroLinea,`${x.codigoArticulo} · ${x.descripcion}`,x.cantidadEntrada,formatCurrency(x.costoUnitario,invoice.currency),formatCurrency(x.valorMovimiento,invoice.currency),x.existenciaPosterior]))); panel.append(wrap); }
  if(state.purchaseWorkflow?.accrual) panel.append(buildServiceAccountingPanel(state.purchaseWorkflow.accrual,()=>refreshPurchaseWorkflow(state.purchaseWorkflow.documentId,state.purchaseWorkflow.receiptId)));
  return panel;
}

function renderInvoice() {
  elements.invoicePanel.replaceChildren();
  const invoice = state.invoice;
  if (!invoice) { elements.invoicePanel.hidden = true; return; }
  void recognizeXmlBrands(invoice);
  elements.invoicePanel.hidden = false;
  const hero = document.createElement('div'); hero.className = 'invoice-hero';
  const eyebrow = document.createElement('p'); eyebrow.className = 'eyebrow'; eyebrow.textContent = 'FACTURA ELECTRÓNICA DIAN';
  const title = document.createElement('h3'); title.textContent = `${invoice.documentType} ${invoice.number || 'sin número'}`;
  hero.append(eyebrow, title);

  const meta = document.createElement('div'); meta.className = 'invoice-meta';
  [
    ['Proveedor', invoice.supplier.name || 'No informado'],
    ['Identificación proveedor', `${invoice.supplier.identificationType||'Tipo pendiente'} ${invoice.supplier.identification||'No informada'}`],
    ['Tipo de persona', ({J:'Persona jurídica',N:'Persona natural'})[resolvedSupplierPersonType(invoice.supplier)]||'Pendiente de confirmación'],
    ['División política', supplierPoliticalDivision(invoice.supplier)||'Pendiente: revisar país y código de ciudad'],
    ['Fecha', invoice.issueDate || 'No informada'],
    ['Vencimiento', invoice.dueDate || 'No informado'],
  ].forEach(([label, value]) => {
    const box = document.createElement('div'); const span = document.createElement('span'); const strong = document.createElement('strong');
    span.textContent = label; strong.textContent = value; box.append(span, strong); meta.append(box);
  });

  if(!invoice.supplier.identificationType||!resolvedSupplierPersonType(invoice.supplier)){
    const review=document.createElement('div');review.className='supplier-identity-review';
    const label=document.createElement('p');label.textContent='El XML no informa una clasificación válida o presenta datos contradictorios. Confirma los datos del proveedor antes de guardarlo.';
    const identification=document.createElement('select');identification.setAttribute('aria-label','Tipo de identificación del proveedor');
    [['','Seleccionar identificación…'],['NIT','NIT'],['CC','Cédula de ciudadanía'],['CE','Cédula de extranjería'],['RC','Registro civil'],['TI','Tarjeta de identidad'],['TE','Tarjeta de extranjería'],['PAS','Pasaporte'],['DE','Documento extranjero'],['OTRO','Otro'],['NITEXT','NIT extranjero'],['NUIP','NUIP']].forEach(([v,t])=>identification.add(new Option(t,v)));
    identification.value=invoice.supplier.identificationType||'';
    const person=document.createElement('select');person.setAttribute('aria-label','Tipo de persona del proveedor');
    [['','Seleccionar tipo de persona…'],['N','Persona natural'],['J','Persona jurídica']].forEach(([v,t])=>person.add(new Option(t,v)));
    person.value=resolvedSupplierPersonType(invoice.supplier);
    const confirm=document.createElement('button');confirm.type='button';confirm.className='button primary';confirm.textContent='Confirmar proveedor';
    confirm.addEventListener('click',async()=>{
      if(!identification.value||!person.value){showError('Selecciona el tipo de identificación y el tipo de persona.');return;}
      if(identification.value==='CC'&&person.value!=='N'){showError('Una cédula de ciudadanía corresponde a persona natural.');return;}
      invoice.supplier.identificationType=identification.value;
      invoice.supplier.xmlFields??={};
      invoice.supplier.xmlFields.NexoPersonConfirmation={type:person.value,identification:invoice.supplier.identification,identificationType:identification.value};
      renderInvoice();await persistAnalyzedSupplier(invoice);
    });
    review.append(label,identification,person,confirm);meta.append(review);
  }
  const taxTotal = invoice.taxes.reduce((sum, tax) => sum + (tax.amount || 0), 0);
  const retentionTotal = invoice.retentions.reduce((sum, retention) => sum + (retention.amount || 0), 0);
  const amounts = document.createElement('div'); amounts.className = 'amount-grid';
  const amountData = [
    ['Subtotal bruto', invoice.totals.grossSubtotal], ['Descuentos', invoice.totals.allowances], ['Subtotal neto', invoice.totals.cost],
    ['Impuestos', taxTotal], ['Retenciones', retentionTotal], ['Fletes detectados', invoice.totals.freight], ['Otros cargos', invoice.totals.otherCharges], ['Total a pagar', invoice.totals.payable],
  ];
  amountData.forEach(([label, value], index) => {
    const card = document.createElement('div'); card.className = `amount-card${index === amountData.length - 1 ? ' total' : ''}`;
    const span = document.createElement('span'); span.textContent = label;
    const strong = document.createElement('strong'); strong.textContent = formatCurrency(value, invoice.currency);
    card.append(span,label==='Retenciones'?buildXmlRetentionInput(invoice):strong);
    if(label==='Retenciones'){const help=document.createElement('small');help.textContent=state.purchaseWorkflow?'Documento guardado':invoice.retentionEdited?'Total ajustado manualmente':'Editable · se excluyen autorretenciones';card.append(help);}
    amounts.append(card);
  });

  const items = invoiceCard('Clasificación de artículos y servicios', `${invoice.items.length} líneas encontradas · revisa la propuesta antes de continuar`, buildInvoiceClassificationTable(invoice), 'invoice-table-card articles-card');
  const serials = buildXmlSerialsCard(invoice, !state.purchaseWorkflow);
  const serialsEditable = Boolean(serials?.querySelector('input'));
  const taxes = invoiceCard('Impuestos', `${invoice.taxes.length} conceptos encontrados`, buildDataTable(['Impuesto', 'Tarifa %', 'Base', 'Valor'], invoice.taxes.map((tax) => [tax.name, tax.rate, formatCurrency(tax.taxableAmount, invoice.currency), formatCurrency(tax.amount, invoice.currency)])));
  const retentions = invoiceCard('Retenciones', invoice.retentionEdited?'Valor ajustado desde el resumen superior':'Se excluyen las autorretenciones identificadas por nombre. Las demás se conservan sin límite mínimo de tarifa.', invoice.retentions.length ? buildDataTable(['Retención', 'Tarifa %', 'Base', 'Valor'], invoice.retentions.map((retention) => [retention.name, retention.rate, formatCurrency(retention.taxableAmount, invoice.currency), formatCurrency(retention.amount, invoice.currency)])) : emptyMessage('No hay retenciones aplicables. Puedes ajustar el valor total arriba.'));
  const charges = invoiceCard('Fletes y otros cargos', `${invoice.charges.length} cargos encontrados`, buildDataTable(['Concepto', 'Base', 'Valor', 'Clasificación'], invoice.charges.map((charge) => [charge.reason, formatCurrency(charge.baseAmount, invoice.currency), formatCurrency(charge.amount, invoice.currency), charge.isFreight ? 'Flete' : 'Otro cargo'])));
  const support = document.createElement('div'); support.className = 'invoice-support-grid'; support.append(taxes, retentions, charges);
  elements.invoicePanel.append(hero, meta, amounts, invoiceOperationalSummary(invoice), buildHomologationPanel(invoice));
  if (serialsEditable) elements.invoicePanel.append(serials);
  elements.invoicePanel.append(buildPurchaseWorkflowPanel(invoice));
  if (serials && !serialsEditable) elements.invoicePanel.append(serials);
  elements.invoicePanel.append(items, support);
}
function emptyMessage(text) { const node = document.createElement('div'); node.className = 'empty'; node.textContent = text; return node; }
function showError(message) { elements.errorBox.textContent = message; elements.errorBox.hidden = false; elements.errorBox.scrollIntoView({ behavior: 'smooth' }); }
function hideError() { elements.errorBox.hidden = true; }
let successMessageTimer;
function showSuccess(message) {
  let toast = document.querySelector('#successToast');
  if (!toast) {
    toast = document.createElement('div');
    toast.id = 'successToast';
    toast.className = 'success-toast';
    toast.setAttribute('role', 'status');
    toast.setAttribute('aria-live', 'polite');
    document.body.append(toast);
  }
  toast.textContent = message;
  toast.classList.add('visible');
  clearTimeout(successMessageTimer);
  successMessageTimer = setTimeout(() => toast.classList.remove('visible'), 4500);
}

function handleFile(file) {
  if (!file) return;
  document.body.classList.remove('has-results');
  elements.results.hidden = true;
  elements.xmlInput.value = '';
  hideError();
  elements.inputStatus.classList.remove('status-error');
  state.fileName = file.name;
  if (file.size === 0) {
    elements.inputStatus.textContent = `${file.name} · archivo vacío (0 bytes)`;
    elements.inputStatus.classList.add('status-error');
    return showError('El archivo seleccionado está vacío (0 bytes). Si está guardado en Google Drive, descárgalo o márcalo como disponible sin conexión y vuelve a seleccionarlo.');
  }
  if (file.size > MAX_FILE_SIZE) {
    elements.inputStatus.textContent = `${file.name} · supera 25 MB`;
    elements.inputStatus.classList.add('status-error');
    return showError('El archivo supera el límite de 25 MB.');
  }
  if (!file.name.toLowerCase().endsWith('.xml') && !/xml/.test(file.type)) {
    elements.inputStatus.textContent = `${file.name} · formato no compatible`;
    elements.inputStatus.classList.add('status-error');
    return showError('Selecciona un archivo con formato XML.');
  }
  const reader = new FileReader();
  reader.onload = () => {
    try {
      const decoded = decodeXmlBuffer(reader.result);
      elements.xmlInput.value = decoded.text;
      state.fileName = file.name;
      elements.inputStatus.textContent = `${file.name} · ${formatBytes(file.size)} · ${decoded.encoding.toUpperCase()}`;
      analyze();
    } catch (error) { showError(error.message); }
  };
  reader.onerror = () => showError('No fue posible leer el archivo.');
  reader.readAsArrayBuffer(file);
}
function formatBytes(bytes) { return bytes < 1024 ? `${bytes} B` : bytes < 1048576 ? `${(bytes / 1024).toFixed(1)} KB` : `${(bytes / 1048576).toFixed(1)} MB`; }
function decodeXmlBuffer(buffer) {
  const bytes = new Uint8Array(buffer);
  let encoding = 'utf-8';
  let offset = 0;
  if (bytes[0] === 0xef && bytes[1] === 0xbb && bytes[2] === 0xbf) offset = 3;
  else if (bytes[0] === 0xff && bytes[1] === 0xfe) { encoding = 'utf-16le'; offset = 2; }
  else if (bytes[0] === 0xfe && bytes[1] === 0xff) { encoding = 'utf-16be'; offset = 2; }
  else {
    const preview = String.fromCharCode(...bytes.subarray(0, Math.min(bytes.length, 512)));
    const declaration = preview.match(/<\?xml[^>]*encoding\s*=\s*["']([^"']+)["']/i);
    if (declaration) encoding = declaration[1].toLowerCase();
  }
  try {
    return { text: new TextDecoder(encoding).decode(bytes.subarray(offset)), encoding };
  } catch {
    throw new Error(`La codificación “${encoding}” declarada por el XML no es compatible con este navegador.`);
  }
}
function download(name, content, type) {
  const link = document.createElement('a'); link.href = URL.createObjectURL(new Blob([content], { type })); link.download = name; link.click();
  setTimeout(() => URL.revokeObjectURL(link.href), 500);
}
function csvEscape(value) { const text = String(value ?? ''); return /[",\n;]/.test(text) ? `"${text.replace(/"/g, '""')}"` : text; }
function exportCsv() {
  const rows = [['seccion', 'grupo', 'registro', 'ruta', 'valor', 'tipo']];
  state.headers.forEach((field) => rows.push(['cabecera', '', '', field.path, field.value, field.type]));
  state.details.forEach((group) => {
    group.rows.forEach((record, index) => {
      Object.entries(record).forEach(([path, value]) => {
        rows.push(['detalle', group.path, index + 1, path, value, inferType(String(value))]);
      });
    });
  });
  download('datos-xml.csv', '\ufeff' + rows.map((row) => row.map(csvEscape).join(';')).join('\n'), 'text/csv;charset=utf-8');
}
async function exportExcel() {
  const button = $('#exportExcel');
  const originalText = button.textContent;
  button.disabled = true;
  button.textContent = 'Creando Excel…';
  hideError();
  try {
    const response = await fetch('/api/export-xlsx', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({
        documentTitle: state.fileName,
        headers: state.headers,
        details: state.details.map(({ path, name, rows }) => ({ path, name, rows })),
        fields: state.fields,
        invoice: state.invoice,
      }),
    });
    if (!response.ok) throw new Error((await response.json()).error || 'No fue posible crear el archivo Excel.');
    const url = URL.createObjectURL(await response.blob());
    const link = document.createElement('a');
    link.href = url;
    link.download = `${(state.fileName || 'datos-xml').replace(/\.xml$/i, '')}.xlsx`;
    link.click();
    setTimeout(() => URL.revokeObjectURL(url), 500);
  } catch (error) { showError(error.message); }
  finally { button.disabled = false; button.textContent = originalText; }
}

function manualCurrency(value) {
  return new Intl.NumberFormat('es-CO', { style: 'currency', currency: 'COP', maximumFractionDigits: 2 }).format(value || 0);
}

function buildServiceAccountingPanel(accrual,refresh) {
  const panel=document.createElement('section'); panel.className='service-accounting-panel';
  const heading=document.createElement('div'); heading.className='service-accounting-heading';
  const copy=document.createElement('div'); const eyebrow=document.createElement('span'); eyebrow.textContent='CAUSACIÓN CONTABLE';
  const title=document.createElement('h3'); title.textContent=`Servicios ${accrual.numero}`;
  const text=document.createElement('p'); text.textContent='Asigna la cuenta de cada gasto y confirma el comprobante. Este proceso no genera movimientos de inventario.';
  copy.append(eyebrow,title,text); const noKardex=document.createElement('strong'); noKardex.className='no-kardex-badge'; noKardex.textContent='SIN KARDEX'; heading.append(copy,noKardex); panel.append(heading);

  const totals=document.createElement('div'); totals.className='service-accounting-totals';
  [['Base',accrual.base],['Impuestos',accrual.impuestos],['Retenciones',accrual.retenciones],['Cuenta por pagar',accrual.porPagar]].forEach(([label,value])=>{const box=document.createElement('div');const small=document.createElement('span');small.textContent=label;const strong=document.createElement('strong');strong.textContent=manualCurrency(value);box.append(small,strong);totals.append(box);});
  panel.append(totals);

  const accounts=state.apiContext?.accounts||[]; const periods=state.apiContext?.accountingPeriods||[]; const posted=accrual.estado==='CONTABILIZADA';
  if(!accounts.length||!periods.length){const notice=document.createElement('p');notice.className='workflow-notice';notice.textContent='La empresa necesita al menos un periodo contable abierto y cuentas de movimiento para contabilizar servicios.';panel.append(notice);return panel;}

  const dimensions=document.createElement('div'); dimensions.className='accounting-dimensions';
  const inputField=(label,value='')=>{const wrapper=document.createElement('label');const span=document.createElement('span');span.textContent=label;const input=document.createElement('input');input.value=value||'';input.disabled=posted;wrapper.append(span,input);dimensions.append(wrapper);return input;};
  const center=inputField('Centro de costo',accrual.centroCostoCodigo); const project=inputField('Proyecto',accrual.proyectoCodigo); panel.append(dimensions);

  const expenseAccounts=accounts.filter(x=>['GASTO','COSTO','ACTIVO'].includes(x.tipo));
  const lineWrap=document.createElement('div'); lineWrap.className='service-account-lines';
  accrual.lineas.forEach(line=>{const row=document.createElement('label');const info=document.createElement('span');const name=document.createElement('strong');name.textContent=`Línea ${line.numeroLinea} · ${line.descripcion}`;const values=document.createElement('small');values.textContent=`Base ${manualCurrency(line.base)} · IVA ${manualCurrency(line.impuestos)} · Retención ${manualCurrency(line.retenciones)}`;info.append(name,values);const select=document.createElement('select');select.dataset.serviceLine=String(line.numeroLinea);select.disabled=posted;select.add(new Option('Seleccionar cuenta de gasto…',''));expenseAccounts.forEach(x=>select.add(new Option(`${x.codigo} · ${x.nombre}`,x.codigo)));select.value=line.cuentaContableCodigo||'';row.append(info,select);lineWrap.append(row);});
  panel.append(lineWrap);

  const assign=document.createElement('button'); assign.type='button'; assign.className='button secondary'; assign.textContent=posted?'Cuentas validadas':'3. Validar cuentas y dimensiones'; assign.disabled=posted;
  assign.addEventListener('click',async()=>{const lineas=Array.from(lineWrap.querySelectorAll('[data-service-line]')).map(select=>({numeroLinea:Number(select.dataset.serviceLine),cuentaContableCodigo:select.value}));if(lineas.some(x=>!x.cuentaContableCodigo))return showError('Selecciona una cuenta contable para cada línea de servicio.');try{assign.disabled=true;assign.textContent='Validando…';await apiRequest(`/api/v1/companies/${state.erpSession.company.id}/service-accruals/${accrual.causacionServicioId}/accounts`,{method:'PUT',body:JSON.stringify({centroCostoCodigo:center.value.trim()||null,proyectoCodigo:project.value.trim()||null,lineas})});await refresh();}catch(error){showError(`No fue posible validar las cuentas. ${error.message}`);assign.disabled=false;assign.textContent='3. Validar cuentas y dimensiones';}});
  panel.append(assign);

  const posting=document.createElement('div'); posting.className='service-posting-controls';
  const selectField=(label,rows,placeholder)=>{const wrapper=document.createElement('label');const span=document.createElement('span');span.textContent=label;const select=document.createElement('select');select.add(new Option(placeholder,''));rows.forEach(x=>select.add(new Option(`${x.codigo} · ${x.nombre||x.estado}`,x.periodoContableId||x.codigo)));select.disabled=posted;wrapper.append(span,select);posting.append(wrapper);return select;};
  const period=selectField('Periodo contable *',periods,'Seleccionar periodo…');
  const matchingPeriod=periods.find(x=>accrual.fechaContable>=x.fechaInicio&&accrual.fechaContable<=x.fechaFin);period.value=String(accrual.periodoContableId||matchingPeriod?.periodoContableId||'');
  const taxAccounts=accounts.filter(x=>x.tipo==='ACTIVO'); const retentionAccounts=accounts.filter(x=>x.tipo==='PASIVO'); const payableAccounts=accounts.filter(x=>x.tipo==='PASIVO');
  const tax=selectField('Cuenta de impuesto',taxAccounts,'No aplica'); const retention=selectField('Cuenta de retención',retentionAccounts,'No aplica'); const payable=selectField('Cuenta por pagar *',payableAccounts,'Seleccionar cuenta…');
  const choose=(select,matcher)=>{const match=accounts.find(matcher);if(match&&[...select.options].some(x=>x.value===match.codigo))select.value=match.codigo;};
  choose(tax,x=>x.tipo==='ACTIVO'&&(/2408/.test(x.codigo)||/iva|impuesto/i.test(x.nombre)));choose(retention,x=>x.tipo==='PASIVO'&&(/236/.test(x.codigo)||/retenci/i.test(x.nombre)));choose(payable,x=>x.tipo==='PASIVO'&&(/^22/.test(x.codigo)||/proveedor|por pagar/i.test(x.nombre)));
  panel.append(posting);

  const post=document.createElement('button');post.type='button';post.className='button confirm-entry';post.textContent=posted?'4. Servicio contabilizado':'4. Contabilizar servicio';
  const updatePost=()=>{post.disabled=posted||accrual.estado!=='VALIDADA'||!period.value||!payable.value||(accrual.impuestos>0&&!tax.value)||(accrual.retenciones>0&&!retention.value);};[period,tax,retention,payable].forEach(x=>x.addEventListener('change',updatePost));updatePost();
  post.addEventListener('click',async()=>{if(!window.confirm(`Vas a contabilizar la causación ${accrual.numero}. Se generará un comprobante contable y una cuenta por pagar, sin afectar Kardex. ¿Deseas continuar?`))return;try{post.disabled=true;post.textContent='Contabilizando…';await apiRequest(`/api/v1/companies/${state.erpSession.company.id}/service-accruals/${accrual.causacionServicioId}/post`,{method:'POST',body:JSON.stringify({periodoContableId:Number(period.value),cuentaImpuestoCodigo:tax.value||null,cuentaRetencionCodigo:retention.value||null,cuentaPorPagarCodigo:payable.value,correlationId:crypto.randomUUID?crypto.randomUUID():null})});await refresh();}catch(error){showError(`No fue posible contabilizar el servicio. ${error.message}`);post.textContent='4. Contabilizar servicio';updatePost();}});panel.append(post);

  if(posted){const result=document.createElement('div');result.className='accounting-result';const resultTitle=document.createElement('h4');resultTitle.textContent=`Comprobante ${accrual.comprobanteContableId} balanceado`;const debit=accrual.comprobanteLineas.reduce((s,x)=>s+x.debito,0);const credit=accrual.comprobanteLineas.reduce((s,x)=>s+x.credito,0);const balance=document.createElement('p');balance.textContent=`Débitos ${manualCurrency(debit)} · Créditos ${manualCurrency(credit)} · Diferencia ${manualCurrency(debit-credit)}`;result.append(resultTitle,balance,buildDataTable(['Línea','Cuenta','Descripción','Débito','Crédito','Centro / proyecto'],accrual.comprobanteLineas.map(x=>[x.numeroLinea,`${x.cuentaCodigo} · ${x.cuentaNombre}`,x.descripcion,manualCurrency(x.debito),manualCurrency(x.credito),[x.centroCostoCodigo,x.proyectoCodigo].filter(Boolean).join(' · ')||'—'])));panel.append(result);}
  return panel;
}

function updateManualTotals() {
  let total = 0;
  let requiresWarehouse = false;
  elements.manualLines.querySelectorAll('[data-manual-line]').forEach((row) => {
    const classification = row.querySelector('[data-field="classification"]').value;
    const quantity = Math.max(Number(row.querySelector('[data-field="quantity"]').value) || 0, 0);
    const unitPrice = Math.max(Number(row.querySelector('[data-field="unitPrice"]').value) || 0, 0);
    const discount = Math.max(Number(row.querySelector('[data-field="discount"]').value) || 0, 0);
    const tax = Math.max(Number(row.querySelector('[data-field="tax"]').value) || 0, 0);
    const charge = Math.max(Number(row.querySelector('[data-field="charge"]').value) || 0, 0);
    const retention = Math.max(Number(row.querySelector('[data-field="retention"]').value) || 0, 0);
    const lineTotal = Math.max((quantity * unitPrice) - discount + charge + tax - retention, 0);
    row.querySelector('[data-field="total"]').textContent = manualCurrency(lineTotal);
    total += lineTotal;
    if (classification === 'inventory') requiresWarehouse = true;
  });
  elements.manualGrandTotal.textContent = manualCurrency(total);
  elements.warehouseField.hidden = !requiresWarehouse;
  elements.manualWarehouse.required = requiresWarehouse;
}

function manualLineField(labelText,name,type='text',className='') {
  const label=document.createElement('label'); label.className=`manual-line-field ${className}`.trim(); const span=document.createElement('span'); span.textContent=labelText;
  const input=type==='select'?document.createElement('select'):type==='textarea'?document.createElement('textarea'):document.createElement('input');
  if(type!=='select'&&type!=='textarea') input.type=type; input.dataset.field=name; label.append(span,input); return {label,input};
}

function populateManualArticleOptions(select,classification,current='') {
  const data=getCompanyMasterData().data; const candidates=state.runtimeMode==='api'&&state.erpSession?.api&&!state.apiContext?[]:compatibleArticles(data,classification);
  select.replaceChildren(new Option(classification==='inventory'?'Seleccionar artículo inventariable…':'Seleccionar concepto…',''));
  candidates.forEach(x=>select.add(new Option(`${x.code} · ${x.description}`,x.id)));
  if([...select.options].some(x=>x.value===String(current))) select.value=String(current);
}

function addManualLine(defaultClassification = state.registrationMode === 'services' ? 'service' : 'inventory') {
  state.manualLineSequence += 1;
  const row = document.createElement('article'); row.className='manual-line-card'; row.dataset.manualLine='true';
  row.dataset.lineId = String(state.manualLineSequence);
  const head=document.createElement('div'); head.className='manual-line-head'; const headText=document.createElement('div'); const strong=document.createElement('strong'); strong.textContent=`Línea ${state.manualLineSequence}`; const small=document.createElement('span'); small.textContent=defaultClassification==='service'?'Base, impuestos y retenciones del servicio':'Valores y trazabilidad de la unidad recibida'; headText.append(strong,small);
  const remove = document.createElement('button'); remove.type='button'; remove.className='remove-line'; remove.setAttribute('aria-label','Eliminar línea'); remove.textContent='×'; head.append(headText,remove);
  const grid=document.createElement('div'); grid.className='manual-line-grid';
  const classificationField=manualLineField('Clasificación *','classification','select','medium'); const classification=classificationField.input;
  Object.entries(classificationLabels).filter(([value])=>state.registrationMode!=='services'||value==='service').forEach(([value, label]) => {
    const option = document.createElement('option'); option.value = value; option.textContent = label; option.selected = value === defaultClassification; classification.append(option);
  });
  const articleField=manualLineField('Artículo o concepto interno *','articleId','select','wide'); populateManualArticleOptions(articleField.input,defaultClassification);
  const descriptionField=manualLineField('Descripción *','description','text','medium'); descriptionField.input.placeholder=defaultClassification==='service'?'Ej. Mantenimiento preventivo':'Ej. Motocicleta XR190'; descriptionField.input.required=true;
  const codeField=manualLineField('Código externo','code'); codeField.input.placeholder='Código proveedor';
  const numericDefinitions=[['Cantidad *','quantity','1','0.000001'],['Valor unitario *','unitPrice','0','0.01'],['Descuento','discount','0','0.01'],['Impuesto','tax','0','0.01'],['Retención','retention','0','0.01'],['Cargo / flete','charge','0','0.01']];
  const numericFields=numericDefinitions.map(([label,name,value,step])=>{const field=manualLineField(label,name,'number');field.input.min='0';field.input.step=step;field.input.value=value;return field;});
  const total=document.createElement('div'); total.className='manual-line-total'; const totalLabel=document.createElement('span'); totalLabel.textContent='TOTAL LÍNEA'; const totalValue=document.createElement('strong'); totalValue.dataset.field='total'; totalValue.textContent=manualCurrency(0); total.append(totalLabel,totalValue);
  const lotField=manualLineField('Número de lote','lot','text'); lotField.input.placeholder='Lote del proveedor';
  const expiryField=manualLineField('Fecha de vencimiento','expiry','date');
  const serialField=manualLineField('Unidades serializadas','serials','textarea','full'); serialField.input.placeholder='Una unidad por línea: serial; motor; chasis; VIN; color; modelo';
  const traceHint=document.createElement('span'); traceHint.className='manual-trace-hint'; traceHint.textContent='Para motos puedes dejar serial vacío: ; MOTOR; CHASIS; VIN; COLOR; MODELO'; serialField.label.append(traceHint);
  grid.append(classificationField.label,articleField.label,descriptionField.label,codeField.label,...numericFields.map(x=>x.label),total,lotField.label,expiryField.label,serialField.label); row.append(head,grid);
  const syncArticle=()=>{const article=findById(getCompanyMasterData().data.articles,articleField.input.value);const isInventory=classification.value==='inventory';const retentionField=row.querySelector('[data-field="retention"]');if(article){if(!descriptionField.input.value)descriptionField.input.value=article.description;if(!codeField.input.value)codeField.input.value=article.code;}descriptionField.input.placeholder=classification.value==='service'?'Ej. Mantenimiento preventivo':'Ej. Motocicleta XR190';lotField.label.hidden=!isInventory;expiryField.label.hidden=!isInventory;serialField.label.hidden=!isInventory;lotField.input.disabled=!isInventory||Boolean(article&&!article.lot);expiryField.input.disabled=!isInventory||Boolean(article&&!article.expiry);serialField.input.disabled=!isInventory;retentionField.disabled=classification.value!=='service';if(lotField.input.disabled)lotField.input.value='';if(expiryField.input.disabled)expiryField.input.value='';if(serialField.input.disabled)serialField.input.value='';if(retentionField.disabled)retentionField.value='0';small.textContent=classification.value==='service'?'Base, impuestos y retenciones del servicio':'Valores y trazabilidad de la unidad recibida';};
  classification.addEventListener('change',()=>{populateManualArticleOptions(articleField.input,classification.value);syncArticle();updateManualTotals();}); articleField.input.addEventListener('change',syncArticle);
  remove.addEventListener('click', () => {
    if (elements.manualLines.querySelectorAll('[data-manual-line]').length === 1) return;
    row.remove(); updateManualTotals();
  });
  row.addEventListener('input', updateManualTotals);
  row.addEventListener('change', updateManualTotals);
  elements.manualLines.append(row);
  syncArticle();
  updateManualTotals();
}

function collectManualLines() {
  return Array.from(elements.manualLines.querySelectorAll('[data-manual-line]')).map((row,index) => {
    const get = (field) => row.querySelector(`[data-field="${field}"]`).value;
    const quantity = Number(get('quantity')) || 0;
    const unitPrice = Number(get('unitPrice')) || 0;
    const discount = Number(get('discount')) || 0;
    const tax=Number(get('tax'))||0; const retention=Number(get('retention'))||0; const charge=Number(get('charge'))||0; const gross=quantity*unitPrice; const net=Math.max(gross-discount+charge,0);
    const article=findById(getCompanyMasterData().data.articles,get('articleId'));
    const serials=get('serials').split(/\r?\n/).map(x=>x.trim()).filter(Boolean).map((value,serialIndex)=>{const [serial='',motor='',chassis='',vin='',color='',model='']=value.split(';').map(x=>x.trim());return {number:serialIndex+1,serial,motor,chassis,vin,color,model,raw:value};});
    return { line:index+1,classification:get('classification'),articleId:article?.id||null,unitId:article?.unitId||null,article,description:get('description').trim(),code:get('code').trim(),quantity,unitPrice,discount,tax,retention,charge,gross,net,total:net+tax-retention,lot:get('lot').trim(),expiry:get('expiry')||null,serials };
  });
}

function appendSummaryValue(parent, label, value) {
  const box = document.createElement('div');
  const span = document.createElement('span'); span.textContent = label;
  const strong = document.createElement('strong'); strong.textContent = value;
  box.append(span, strong); parent.append(box);
}

function buildManualSupplierDocumentPayload(draft,preparation=null) {
  const classification={inventory:'INVENTARIO',service:'SERVICIO_GASTO','acquisition-cost':'COSTO_ADQUISICION'};
  const supplier=draft.supplierProfile;
  const payload={
    proveedorIdentificacion:draft.nit,proveedorRazonSocial:supplier?.name||draft.supplier,
    proveedorTipoIdentificacion:supplier?.identificationType||'NIT',proveedorDigitoVerificacion:supplier?.verificationDigit||draft.verificationDigit||null,
    proveedorNombreComercial:supplier?.commercialName||null,proveedorResponsabilidadFiscal:supplier?.taxResponsibility||null,
    proveedorRegimenFiscalCodigo:supplier?.taxSchemeCode||null,proveedorRegimenFiscalNombre:supplier?.taxSchemeName||null,
    proveedorDireccion:supplier?.address||null,proveedorCiudadCodigo:supplier?.cityCode||null,proveedorCiudad:supplier?.city||null,
    proveedorDepartamentoCodigo:supplier?.departmentCode||null,proveedorDepartamento:supplier?.department||null,
    proveedorCodigoPostal:supplier?.postalCode||null,proveedorPaisCodigo:supplier?.countryCode||null,proveedorPais:supplier?.country||null,
    proveedorContactoNombre:supplier?.contactName||null,proveedorTelefono:supplier?.phone||null,proveedorCorreo:supplier?.email||null,
    proveedorSitioWeb:supplier?.website||null,proveedorDatosXmlJson:supplier?.xmlData||null,
    tipoDocumento:draft.documentType,numeroDocumento:draft.invoiceNumber,
    fechaDocumento:draft.issueDate,fechaVencimiento:draft.dueDate||null,condicionPago:draft.paymentCondition,diasCredito:draft.creditDays,crearArticulosFaltantes:false,moneda:'COP',cufeCude:null,fuente:'MANUAL',
    subtotalBruto:draft.lines.reduce((s,x)=>s+x.gross,0),descuentoTotal:draft.lines.reduce((s,x)=>s+x.discount,0),
    impuestoTotal:draft.lines.reduce((s,x)=>s+x.tax,0),cargoTotal:draft.lines.reduce((s,x)=>s+x.charge,0),totalPagar:draft.total,xmlOriginal:null,documentoGuid:draft.id,
    lineas:draft.lines.map(x=>({numeroLinea:x.line,articuloId:Number(x.articleId)||null,codigoExterno:x.code||null,descripcion:x.description,clasificacion:classification[x.classification],cantidad:x.quantity,
      unidadMedidaId:Number(x.unitId)||null,unidadCodigo:findById(getCompanyMasterData().data.units,x.unitId)?.code||'UND',manejaSerial:Boolean(x.article?.serial||x.serials.length),factorAUnidadBase:1,precioUnitario:x.unitPrice,subtotalBruto:x.gross,descuento:x.discount,impuesto:x.tax,cargo:x.charge,retencion:x.retention,totalNeto:x.net,
      numeroLote:x.lot||null,fechaVencimiento:x.expiry||null,seriales:x.serials.map(s=>({numeroUnidad:s.number,serial:s.serial||null,motor:s.motor||null,chasis:s.chassis||null,vin:s.vin||null,color:s.color||null,modelo:s.model||null,informacionOriginal:s.raw||null}))}))
  };
  if(preparation) Object.assign(payload,preparation);
  return payload;
}

async function refreshManualWorkflow(documentId,receiptId=null) {
  const companyId=state.erpSession.company.id; const workflow=await apiRequest(`/api/v1/companies/${companyId}/supplier-documents/${documentId}`); const effectiveReceipt=receiptId||workflow.recepcionMercanciaId;
  const movements=effectiveReceipt?await apiRequest(`/api/v1/companies/${companyId}/receipts/${effectiveReceipt}/movements`):[];
  const accrual=workflow.causacionServicioId?await apiRequest(`/api/v1/companies/${companyId}/service-accruals/${workflow.causacionServicioId}`):null;
  state.manualWorkflow={documentId,receiptId:effectiveReceipt,workflow,movements,accrual}; renderManualDraft(state.manualDraft);
}

function buildManualWorkflowPanel(draft) {
  const panel=document.createElement('section'); panel.className='purchase-workflow-panel manual-posting-panel'; const workflow=state.manualWorkflow?.workflow;
  const inventoryLines=draft.lines.filter(x=>x.classification==='inventory'); const serviceLines=draft.lines.filter(x=>x.classification==='service');
  const heading=document.createElement('div'); heading.className='purchase-workflow-heading'; heading.innerHTML='<div><span>CONTROL ERP</span><h3>Estado de la compra</h3><p>El borrador puede completarse aquí o recuperarse en cualquier momento desde Entradas guardadas.</p></div>'; panel.append(heading);
  const actions=document.createElement('div');actions.className='workflow-actions';const process=document.createElement('button');process.type='button';process.className='button primary';process.textContent=inventoryLines.length?(workflow?.recepcionEstado==='CONTABILIZADA'?'Entrada contabilizada':workflow?.recepcionMercanciaId?'Contabilizar entrada':'Preparar y contabilizar entrada'):(workflow?.causacionServicioId?'Causación preparada':'Preparar causación');process.disabled=!workflow||workflow?.recepcionEstado==='CONTABILIZADA'||(!inventoryLines.length&&Boolean(workflow?.causacionServicioId));const tray=document.createElement('button');tray.type='button';tray.className='button secondary';tray.textContent='Ver entradas guardadas';tray.addEventListener('click',showSavedPurchases);actions.append(process,tray);panel.append(actions);
  process.addEventListener('click',async()=>{if(inventoryLines.length&&!window.confirm(`Se afectarán existencias y Kardex con ${draft.invoiceNumber}. ¿Deseas continuar?`))return;try{process.disabled=true;process.textContent='Procesando…';let receiptId=workflow.recepcionMercanciaId;if(!receiptId&&!workflow.causacionServicioId){const prepared=await apiRequest(`/api/v1/companies/${state.erpSession.company.id}/supplier-documents/${state.manualWorkflow.documentId}/prepare`,{method:'POST',body:JSON.stringify({bodegaId:inventoryLines.length?Number(draft.warehouse):null,periodoInventarioId:inventoryLines.length?Number(draft.period):null,fechaContable:draft.accountingDate||accountingToday(),numeroRecepcion:inventoryLines.length?`ENT-${draft.invoiceNumber}`.slice(0,50):null,numeroCausacion:serviceLines.length?`CAU-${draft.invoiceNumber}`.slice(0,50):null})});receiptId=prepared.recepcionMercanciaId;}const posted=receiptId&&workflow.recepcionEstado!=='CONTABILIZADA'?await apiRequest(`/api/v1/companies/${state.erpSession.company.id}/receipts/${receiptId}/post`,{method:'POST',body:JSON.stringify({fechaContable:draft.accountingDate||accountingToday(),correlationId:crypto.randomUUID?crypto.randomUUID():null})}):null;await refreshManualWorkflow(state.manualWorkflow.documentId,receiptId);showSuccess(accountingDisplayText(posted?.zeus?.mensaje||(receiptId?'Entrada guardada en Nexo.':'Causación preparada.')));if(inventoryLines.length)await printSavedPurchaseEntry(state.manualWorkflow.documentId);}catch(error){showError(`No fue posible completar el proceso. ${error.message}`);process.disabled=false;}});
  if(workflow){const status=document.createElement('div');status.className='workflow-status';status.innerHTML=`<span>Documento <strong>${workflow.estado}</strong></span><span>Recepción <strong>${workflow.recepcionEstado||'No aplica'}</strong></span><span>Causación <strong>${workflow.causacionEstado||'No aplica'}</strong></span><span>Seriales <strong>${workflow.unidadesSerializadas}</strong></span>`;panel.append(status);}
  if(state.manualWorkflow?.movements?.length){const wrap=document.createElement('div');wrap.className='workflow-movements';const h=document.createElement('h4');h.textContent='Movimientos de Kardex generados';wrap.append(h,buildDataTable(['Movimiento','Línea','Artículo','Cantidad','Costo unitario','Valor','Lote / vencimiento','Existencia posterior'],state.manualWorkflow.movements.map(x=>[x.movimientoInventarioId,x.numeroLinea,`${x.codigoArticulo} · ${x.descripcion}`,x.cantidadEntrada,manualCurrency(x.costoUnitario),manualCurrency(x.valorMovimiento),x.numeroLote?`${x.numeroLote}${x.fechaVencimiento?` · ${x.fechaVencimiento}`:''}`:'—',x.existenciaPosterior])));panel.append(wrap);}
  if(state.manualWorkflow?.accrual) panel.append(buildServiceAccountingPanel(state.manualWorkflow.accrual,()=>refreshManualWorkflow(state.manualWorkflow.documentId,state.manualWorkflow.receiptId)));
  return panel;
}

function renderManualDraft(draft) {
  elements.manualResult.replaceChildren();
  const heading = document.createElement('div'); heading.className = 'manual-result-heading';
  const headingText = document.createElement('div');
  const workflow=state.manualWorkflow?.workflow; const allPosted=workflow&&(workflow.recepcionMercanciaId?workflow.recepcionEstado==='CONTABILIZADA':true)&&(workflow.causacionServicioId?workflow.causacionEstado==='CONTABILIZADA':true); const eyebrow = document.createElement('p'); eyebrow.className = 'eyebrow'; eyebrow.textContent = allPosted?'DOCUMENTO CONTABILIZADO':'BORRADOR GUARDADO';
  const title = document.createElement('h2'); title.textContent = draft.invoiceNumber ? `Documento ${draft.invoiceNumber}` : 'Compra sin número de factura';
  const description = document.createElement('p'); description.textContent = allPosted?'Mercancía y servicios quedaron procesados según el efecto de cada línea.':'El borrador todavía no afecta inventario ni contabilidad.';
  headingText.append(eyebrow, title, description);
  const badge = document.createElement('span'); badge.className = 'draft-badge'; badge.textContent = workflow?workflow.estado:'BORRADOR LOCAL';
  heading.append(headingText, badge);

  const meta = document.createElement('div'); meta.className = 'draft-meta';
  appendSummaryValue(meta, 'Proveedor', draft.supplier);
  appendSummaryValue(meta, 'NIT', draft.nit || 'No informado');
  appendSummaryValue(meta, 'Fecha', draft.issueDate);
  appendSummaryValue(meta, 'Bodega', draft.warehouseName || draft.warehouse || 'No aplica');

  const effect = { inventory: 0, service: 0, 'acquisition-cost': 0 };
  draft.lines.forEach((line) => { effect[line.classification] += line.total; });
  const effects = document.createElement('div'); effects.className = 'effect-grid draft-effects';
  [
    ['inventory', 'Mercancía', 'Entrada y Kardex'],
    ['service', 'Servicios', 'Causación sin Kardex'],
    ['acquisition-cost', 'Costos adicionales', 'Pendiente de distribución'],
  ].forEach(([type, label, detail]) => {
    const card = document.createElement('div'); card.className = `effect-card ${type}`;
    const amount = document.createElement('strong'); amount.textContent = manualCurrency(effect[type]);
    const copy = document.createElement('div'); const name = document.createElement('b'); name.textContent = label;
    const small = document.createElement('small'); small.textContent = detail; copy.append(name, small); card.append(amount, copy); effects.append(card);
  });

  const table = buildDataTable(['Clasificación','Artículo','Descripción','Cantidad','Valor unitario','Descuento','Impuesto','Retención','Cargo','Lote / vencimiento','Seriales','Total'], draft.lines.map((line) => [classificationLabels[line.classification],line.article?`${line.article.code} · ${line.article.description}`:line.code,line.description,line.quantity,manualCurrency(line.unitPrice),manualCurrency(line.discount),manualCurrency(line.tax),manualCurrency(line.retention),manualCurrency(line.charge),line.lot?`${line.lot}${line.expiry?` · ${line.expiry}`:''}`:'—',line.serials.length,manualCurrency(line.total)]));
  const linesCard = invoiceCard('Detalle del borrador', `${draft.lines.length} líneas · Total ${manualCurrency(draft.total)}`, table, 'invoice-table-card manual-draft-lines');
  const serialRows=draft.lines.flatMap(line=>line.serials.map(serial=>[line.line,line.article?.code||line.code||'—',line.description,serial.number,serial.serial||'—',serial.motor||'—',serial.chassis||'—',serial.vin||'—',serial.color||'—',serial.model||'—']));
  const serialCard=serialRows.length?invoiceCard('Seriales de motos',`${serialRows.length} unidades guardadas en el borrador`,buildDataTable(['Línea','Artículo','Descripción','Moto #','Serial','Motor','Chasis','VIN','Color','Modelo'],serialRows),'serials-card manual-draft-serials'):null;
  elements.manualResult.append(heading, meta, effects, linesCard);if(serialCard)elements.manualResult.append(serialCard);
  if(state.runtimeMode==='api'&&state.erpSession?.api&&['goods','services'].includes(state.registrationMode)) elements.manualResult.append(buildManualWorkflowPanel(draft));
  elements.manualResult.hidden = false;
  document.body.classList.add('has-results');
  elements.manualResult.scrollIntoView({ behavior: 'smooth', block: 'start' });
}

function setRegistrationMode(mode) {
  if (!canPurchaseMode(mode)) { routeToDefaultWorkspace(true); return; }
  const opening = elements.purchaseModule.hidden;
  hideWorkspaces();
  state.registrationMode = mode;
  elements.purchaseModule.hidden = false;
  elements.inventoryNav.classList.remove('active');
  elements.controlsNav.classList.remove('active');
  elements.securityAdminNav.classList.remove('active');
  elements.savedPurchasesNav.classList.remove('active');
  elements.accountsPayableNav.classList.remove('active');
  document.querySelector('.breadcrumb span').textContent = 'Compras';
  document.querySelectorAll('[data-master-view],[data-inventory-view]').forEach((button) => button.classList.remove('active'));
  document.querySelectorAll('[data-registration-mode]').forEach((button) => button.classList.toggle('active', button.dataset.registrationMode === mode));
  const modeCopy = {
    xml: { breadcrumb: 'Entrada automática', title: 'Entrada automática<br>de mercancía' },
    goods: { breadcrumb: 'Entrada manual', title: 'Entrada manual<br>de mercancía' },
    services: { breadcrumb: 'Causar servicios', title: 'Causación de<br>servicios' },
  }[mode];
  elements.breadcrumbCurrent.textContent = modeCopy.breadcrumb;
  elements.moduleHeadingTitle.innerHTML = modeCopy.title;
  const isXml = mode === 'xml';
  elements.xmlWorkspace.hidden = !isXml;
  elements.xmlWorkspace.classList.toggle('active', isXml);
  elements.manualWorkspace.hidden = isXml;
  elements.manualWorkspace.classList.toggle('active', !isXml);
  elements.results.hidden = true;
  elements.manualResult.hidden = true;
  document.body.classList.remove('has-results');
  if (!isXml) {
    const isService = mode === 'services';
    elements.manualWorkspaceTitle.textContent = isService ? 'Causación manual de servicios' : 'Entrada manual de mercancía';
    elements.manualWorkspaceSubtitle.textContent = isService ? 'Registra gastos de proveedores sin afectar inventario.' : 'Registra artículos recibidos con o sin factura del proveedor.';
    elements.manualTypePill.textContent = isService ? 'SERVICIOS' : 'MERCANCÍA';
    elements.manualPostButton.firstChild.textContent=isService?'Guardar y preparar causación ':'Guardar y contabilizar entrada ';
    elements.manualLines.replaceChildren();
    state.manualWorkflow=null; state.manualDraft=null;
    addManualLine(isService ? 'service' : 'inventory');
    renderManualReferenceOptions();
    syncManualSupplierFromNit();
  }
  if (opening) window.scrollTo({ top: 0, behavior: 'smooth' });
}

function selectCompany(option) {
  const email = state.erpSession?.email || state.pendingEmail;
  const session = {
    email,
    name: state.pendingName||state.erpSession?.name || displayNameFromEmail(email), api:option.dataset.api==='true',
    superAdmin:state.pendingSuperAdmin||Boolean(state.erpSession?.superAdmin),
    company: { id: option.dataset.companyId, name: option.dataset.companyName, nit: option.dataset.companyNit, initials: option.dataset.companyInitials, currency:option.dataset.currency||'COP' },
    signedInAt: state.erpSession?.signedInAt || new Date().toISOString(),
  };
  state.apiContext=null; state.purchaseWorkflow=null; state.manualWorkflow=null; state.manualDraft=null;
  closeManualSupplierSearch();
  $('#manualNit').value='';$('#manualSupplier').value='';$('#manualSupplier').readOnly=false;manualSupplierAutoFilled=false;$('#manualSupplierStatus').textContent='';
  closeErpDialog(elements.companyDialog);
  enterErp(session);
}

async function createCompanyAsSuperAdmin(event) {
  event.preventDefault();
  elements.companyCreateError.hidden=true;
  if(!(state.pendingSuperAdmin||state.erpSession?.superAdmin)) return;
  const form=elements.companyCreateForm;
  const submit=form.querySelector('[type="submit"]');
  const data=new FormData(form);
  const payload={
    codigo:String(data.get('codigo')||'').trim(),nit:String(data.get('nit')||'').trim(),
    digitoVerificacion:String(data.get('digitoVerificacion')||'').trim()||null,razonSocial:String(data.get('razonSocial')||'').trim(),
    monedaFuncional:String(data.get('monedaFuncional')||'COP'),zonaHoraria:'America/Bogota',marcoContable:String(data.get('marcoContable')||'GRUPO_2')
  };
  try {
    submit.disabled=true;submit.textContent='Creando empresa…';
    const created=await apiRequest('/api/v1/companies',{method:'POST',body:JSON.stringify(payload)});
    const companies=await apiRequest('/api/v1/companies');
    renderCompanyOptions(companies);configureSuperAdminCompanyPanel(true,true);form.reset();
    const option=Array.from($('#companyOptions').querySelectorAll('.company-option')).find(x=>x.dataset.companyId===String(created.empresaId));
    if(option)selectCompany(option);
  } catch(error) {
    elements.companyCreateError.textContent=error.message;elements.companyCreateError.hidden=false;
  } finally {submit.disabled=false;submit.textContent='Crear empresa operativa';}
}

async function openCompanyManager() {
  if(!state.erpSession?.superAdmin&&!state.pendingSuperAdmin)return;
  if(state.runtimeMode==='api'&&apiToken()){
    try {const companies=await apiRequest('/api/v1/companies');renderCompanyOptions(companies);configureSuperAdminCompanyPanel(Boolean(state.erpSession?.superAdmin),companies.length>0);}
    catch(error){showError(`No fue posible cargar las empresas. ${error.message}`);return;}
  } else configureSuperAdminCompanyPanel(false,true);
  openErpDialog(elements.companyDialog);
}

async function beginLogin(event) {
  event.preventDefault();
  const email = elements.loginEmail.value.trim();
  if (!email || elements.loginPassword.value.length < 4) {
    elements.loginError.textContent = 'Escribe un correo válido y una contraseña de al menos 4 caracteres.';
    elements.loginError.hidden = false;
    return;
  }
  elements.loginError.hidden = true;
  state.pendingEmail = email;
  state.pendingName='';
  state.pendingSuperAdmin=false;
  const submit=elements.loginForm.querySelector('[type="submit"]'); submit.disabled=true; submit.firstChild.textContent='Conectando ';
  try {
    const login=await apiRequest('/api/v1/auth/login',{method:'POST',body:JSON.stringify({correo:email,password:elements.loginPassword.value})});
    sessionStorage.setItem(uiStorage.apiToken,login.token); state.pendingName=login.nombreCompleto;state.pendingSuperAdmin=Boolean(login.esSuperAdministrador);
    const companies=await apiRequest('/api/v1/companies');
    if(!companies.length&&!state.pendingSuperAdmin) throw new Error('El usuario no tiene empresas activas asignadas.');
    renderCompanyOptions(companies);configureSuperAdminCompanyPanel(state.pendingSuperAdmin,companies.length>0);
    if(state.pendingSuperAdmin)openErpDialog(elements.companyDialog);
    else {
      if(companies.length!==1||String(companies[0].empresaId)!==String(login.empresaId))throw new Error('Tu usuario debe tener una única empresa asignada. Contacta al superadministrador.');
      selectCompany($('#companyOptions').firstElementChild);
    }
  } catch(error) { sessionStorage.removeItem(uiStorage.apiToken); elements.loginError.textContent=`No fue posible ingresar a la API. ${error.message}`; elements.loginError.hidden=false; }
  finally { submit.disabled=false; submit.firstChild.textContent='Continuar '; }
}

async function saveManualDraft(event) {
  event.preventDefault(); hideError();const intent=event.submitter?.value||'draft';
  const supplierProfile=findManualSupplier($('#manualNit').value);
  const lines = collectManualLines();
  if (!lines.length || lines.some((line) => !line.description || line.quantity <= 0)) return showError('Completa la descripción y una cantidad mayor que cero en todas las líneas.');
  if(lines.some(line=>line.discount>line.gross+line.charge)) return showError('El descuento de una línea no puede superar su valor bruto más los cargos.');
  if(lines.some(line=>line.retention>line.net+line.tax)) return showError('La retención de una línea no puede superar su base más impuestos.');
  const needsWarehouse = lines.some((line) => line.classification === 'inventory');
  if (needsWarehouse && !elements.manualWarehouse.value) return showError('Selecciona la bodega para las líneas que afectan inventario.');
  const isApiManual=state.runtimeMode==='api'&&state.erpSession?.api&&['goods','services'].includes(state.registrationMode);
  if(isApiManual){
    if(!state.apiContext) return showError('Espera a que terminen de cargar los maestros de la empresa.');
    const accountingPeriod=receiptPeriodForDate($('#manualAccountingDate').value);if(needsWarehouse&&!accountingPeriod)return showError('Abre el período de la fecha contable en Inventarios → Períodos de inventario.');if(accountingPeriod)elements.manualPeriod.value=String(accountingPeriod.periodoInventarioId);
    if(state.registrationMode==='goods'&&!lines.some(line=>line.classification==='inventory')) return showError('La entrada manual de mercancía debe contener al menos una línea inventariable.');
    if(state.registrationMode==='services'&&lines.some(line=>line.classification!=='service')) return showError('La causación de servicios solo admite líneas de servicio o gasto. Para una factura mixta usa Entrada manual.');
    if(lines.some(line=>['inventory','service'].includes(line.classification)&&!line.articleId)) return showError('Selecciona el artículo o concepto interno de todas las líneas de mercancía y servicio.');
    for(const line of lines.filter(x=>x.classification==='inventory')){
      if(line.lot&&!line.article?.lot) return showError(`El artículo ${line.article?.code||line.description} no está configurado para manejar lotes.`);
      if(line.expiry&&!line.lot) return showError(`La fecha de vencimiento de ${line.article?.code||line.description} requiere un número de lote.`);
      if(line.article?.expiry&&(!line.lot||!line.expiry)) return showError(`El artículo ${line.article.code} requiere lote y fecha de vencimiento.`);
      if(line.article?.serial){
        if(!Number.isInteger(line.quantity)||line.serials.length!==line.quantity) return showError(`El artículo ${line.article.code} requiere ${line.quantity} unidad(es) serializada(s), una por cada unidad recibida.`);
        if(line.serials.some(x=>!x.serial&&!x.motor&&!x.chassis&&!x.vin)) return showError(`Completa al menos serial, motor, chasis o VIN para cada unidad de ${line.article.code}.`);
      } else if(line.serials.length) return showError(`El artículo ${line.article?.code||line.description} no está configurado para manejar seriales.`);
    }
  }
  const draft = {
    id: crypto.randomUUID ? crypto.randomUUID() : String(Date.now()),
    createdAt: new Date().toISOString(),
    supplier: supplierProfile?.name||$('#manualSupplier').value.trim(),nit:manualSupplierNit($('#manualNit').value),
    verificationDigit:/^[0-9]+-([0-9])$/.exec($('#manualNit').value.trim().replace(/[.\s]/g,''))?.[1]||null,supplierProfile,
    documentType:$('#manualDocumentType').value,invoiceNumber: $('#manualInvoiceNumber').value.trim(),
    issueDate: $('#manualIssueDate').value, accountingDate:$('#manualAccountingDate').value, dueDate: $('#manualDueDate').value, paymentCondition:elements.manualPaymentCondition.value,creditDays:elements.manualPaymentCondition.value==='CREDITO'?Number(elements.manualCreditDays.value):0,warehouse: needsWarehouse ? elements.manualWarehouse.value : '',warehouseName:needsWarehouse?elements.manualWarehouse.selectedOptions[0]?.textContent:'No aplica',period:needsWarehouse?elements.manualPeriod.value:'',
    lines, total: lines.reduce((sum, line) => sum + line.total, 0), status: 'draft', source: 'manual',
  };
  state.manualDraft=draft;
  if(isApiManual){
    const submit=event.submitter;elements.manualDraftButton.disabled=true;elements.manualPostButton.disabled=true;const originalText=submit.textContent;submit.textContent=intent==='post'?'Guardando y procesando…':'Guardando borrador…';
    try{
      const preparation={hasInventory:needsWarehouse,hasServices:lines.some(x=>x.classification==='service'),bodegaId:draft.warehouse,periodoInventarioId:draft.period,fechaContable:draft.accountingDate||accountingToday(),numeroDocumento:draft.invoiceNumber};
      const result=await apiRequest(`/api/v1/companies/${state.erpSession.company.id}/supplier-documents`,{method:'POST',body:JSON.stringify(buildManualSupplierDocumentPayload(draft,supplierDocumentPreparationPayload(preparation)))});
      const current=await apiRequest(`/api/v1/companies/${state.erpSession.company.id}/supplier-documents/${result.documentoProveedorId}`);
      let receiptId=current.recepcionMercanciaId||result.recepcionMercanciaId;
      if(!receiptId&&!current.causacionServicioId){
        const prepared=await prepareSupplierDocumentForReceipt(result.documentoProveedorId,preparation);
        receiptId=prepared.recepcionMercanciaId;
      }
      const posted=intent==='post'&&receiptId&&current.recepcionEstado!=='CONTABILIZADA'
        ?await apiRequest(`/api/v1/companies/${state.erpSession.company.id}/receipts/${receiptId}/post`,{method:'POST',body:JSON.stringify({fechaContable:draft.accountingDate||accountingToday(),correlationId:crypto.randomUUID?crypto.randomUUID():null})})
        :null;
      const message=accountingDisplayText(posted?.zeus?.mensaje||(intent==='post'
        ?(receiptId?'Entrada guardada en Nexo.':'Causación preparada para asignación contable.')
        :(receiptId?'Borrador preparado para recepción física.':'Borrador guardado. Puedes recuperarlo en Entradas guardadas.')));
      elements.manualFormStatus.textContent=message;
      showSuccess(message);
      await refreshManualWorkflow(result.documentoProveedorId,receiptId);
      if(needsWarehouse)await printSavedPurchaseEntry(result.documentoProveedorId);
    }
    catch(error){showError(`No fue posible guardar la entrada manual. ${error.message}`);}
    finally{elements.manualDraftButton.disabled=false;elements.manualPostButton.disabled=false;submit.textContent=originalText;}
    return;
  }
  const drafts = JSON.parse(localStorage.getItem('nexo.purchaseDrafts') || '[]');
  drafts.push(draft); localStorage.setItem('nexo.purchaseDrafts', JSON.stringify(drafts));
  elements.manualFormStatus.textContent = `Borrador guardado · ${new Date().toLocaleTimeString('es-CO', { hour: '2-digit', minute: '2-digit' })}`;
  renderManualDraft(draft);
}

$('#manualIssueDate').value = new Date().toISOString().slice(0, 10);
$('#manualAccountingDate').value=accountingToday();
function syncManualPaymentFields(){const credit=elements.manualPaymentCondition.value==='CREDITO';elements.manualCreditDaysField.hidden=!credit;if(credit){elements.manualCreditDays.value=String(Math.max(Number(elements.manualCreditDays.value)||30,1));$('#manualDueDate').value=datePlusDays($('#manualIssueDate').value,Number(elements.manualCreditDays.value));}else{$('#manualDueDate').value=$('#manualIssueDate').value;}}
elements.manualPaymentCondition.addEventListener('change',syncManualPaymentFields);elements.manualCreditDays.addEventListener('input',syncManualPaymentFields);$('#manualIssueDate').addEventListener('change',syncManualPaymentFields);syncManualPaymentFields();
document.querySelectorAll('[data-registration-mode]').forEach((button) => button.addEventListener('click', () => setRegistrationMode(button.dataset.registrationMode)));
elements.savedPurchasesNav.addEventListener('click',showSavedPurchases);
elements.accountsPayableNav.addEventListener('click',showAccountsPayable);
elements.refreshSavedPurchases.addEventListener('click',()=>void refreshSavedPurchases());
elements.refreshAccountsPayable.addEventListener('click',()=>void refreshAccountsPayable());
elements.accountsPayableSupplier.addEventListener('change',()=>void refreshAccountsPayable());
elements.accountsPayableState.addEventListener('change',()=>void refreshAccountsPayable());
elements.accountsPayableTable.addEventListener('click',event=>{const button=event.target.closest('[data-payable-document-id]');if(button){showSavedPurchases();void openSavedPurchase(Number(button.dataset.payableDocumentId));}});
elements.savedPurchasesSearch.addEventListener('keydown',event=>{if(event.key==='Enter'){event.preventDefault();void refreshSavedPurchases();}});
elements.savedPurchasesState.addEventListener('change',()=>void refreshSavedPurchases());
elements.savedPurchasesTable.addEventListener('click',event=>{const button=event.target.closest('[data-saved-purchase-id]');if(button)void openSavedPurchase(Number(button.dataset.savedPurchaseId));});
elements.inventoryNav.addEventListener('click',()=>{if(!elements.inventoryNav.dataset.inventoryView)showInventoryView(isInventoryViewAllowed(state.inventoryView)?state.inventoryView:firstAllowedInventoryView()||'receiving');});
document.querySelectorAll('[data-inventory-view]').forEach(button=>button.addEventListener('click',()=>showInventoryView(button.dataset.inventoryView)));
$('#refreshInventory').addEventListener('click',()=>void refreshInventory());
elements.inventorySearch.addEventListener('input',()=>{
  if(!['kardex','serials','stock','aging','expiry','receiving','receipt-history','receipt-issues'].includes(state.inventoryView))return;
  inventoryRefreshVersion++;
  if(state.inventoryView==='aging')window.invalidateInventoryAging?.();
  clearTimeout(inventorySearchTimer);
  inventoryKardexUnit=null;
  renderInventoryUnitFilter();
  inventorySearchTimer=setTimeout(()=>void refreshInventory(),220);
});
elements.inventorySearch.addEventListener('keydown',event=>{
  if(event.key==='Enter'){
    event.preventDefault();
    clearTimeout(inventorySearchTimer);
    void refreshInventory();
  }
});
elements.inventoryWarehouse.addEventListener('change',()=>void refreshInventory());
elements.inventoryIssueType.addEventListener('change',()=>void refreshInventory());
elements.inventoryDateFrom.addEventListener('change',()=>void refreshInventory());
elements.inventoryDateTo.addEventListener('change',()=>void refreshInventory());
elements.inventoryTable.addEventListener('click',event=>{const historyButton=event.target.closest('[data-warehouse-history-id]');if(historyButton){void openWarehouseReceiptHistory(Number(historyButton.dataset.warehouseHistoryId));return;}const button=event.target.closest('[data-warehouse-receipt-id]');if(button)void openWarehouseReceipt(Number(button.dataset.warehouseReceiptId));});
$('#addManualLine').addEventListener('click', () => addManualLine());
elements.manualForm.addEventListener('submit', saveManualDraft);
wireManualSupplierSearch();

elements.browseButton.addEventListener('click', (event) => { event.stopPropagation(); elements.fileInput.click(); });
elements.dropZone.addEventListener('click', (event) => {
  if (event.target !== elements.fileInput) elements.fileInput.click();
});
elements.dropZone.addEventListener('keydown', (event) => { if (event.key === 'Enter' || event.key === ' ') elements.fileInput.click(); });
elements.fileInput.addEventListener('click', () => { elements.fileInput.value = ''; });
elements.fileInput.addEventListener('change', () => handleFile(elements.fileInput.files[0]));
['dragenter', 'dragover'].forEach((name) => elements.dropZone.addEventListener(name, (event) => { event.preventDefault(); elements.dropZone.classList.add('dragging'); }));
['dragleave', 'drop'].forEach((name) => elements.dropZone.addEventListener(name, (event) => { event.preventDefault(); elements.dropZone.classList.remove('dragging'); }));
elements.dropZone.addEventListener('drop', (event) => handleFile(event.dataTransfer.files[0]));
elements.analyzeButton.addEventListener('click', () => void analyze());
elements.exampleButton.addEventListener('click', () => { elements.xmlInput.value = exampleXml; state.fileName = 'factura-ejemplo.xml'; elements.inputStatus.textContent = 'Ejemplo de factura cargado'; void analyze(); });
$('#exportJson').addEventListener('click', () => download('datos-xml.json', JSON.stringify(state.json, null, 2), 'application/json'));
$('#exportCsv').addEventListener('click', exportCsv);
$('#exportExcel').addEventListener('click', exportExcel);

elements.loginForm.addEventListener('submit', beginLogin);
$('#togglePassword').addEventListener('click', () => {
  const show = elements.loginPassword.type === 'password';
  elements.loginPassword.type = show ? 'text' : 'password';
  $('#togglePassword').textContent = show ? 'Ocultar' : 'Ver';
  $('#togglePassword').setAttribute('aria-label', show ? 'Ocultar contraseña' : 'Mostrar contraseña');
});
$('#companyOptions').addEventListener('click',(event)=>{const option=event.target.closest('.company-option');if(option)selectCompany(option);});
elements.companyCreateForm.addEventListener('submit',createCompanyAsSuperAdmin);
document.querySelectorAll('[data-close-dialog]').forEach((button) => button.addEventListener('click', () => closeErpDialog($(`#${button.dataset.closeDialog}`))));
elements.companySwitcher.addEventListener('click', () => void openCompanyManager());
$('#companiesAdminNav').addEventListener('click',()=>{if(state.erpSession?.superAdmin)showSecurityView('companies');});
elements.securityAdminNav.addEventListener('click',()=>showSecurityView(state.securityView==='companies'?'users':state.securityView));
document.querySelectorAll('[data-security-view]').forEach(button=>button.addEventListener('click',()=>showSecurityView(button.dataset.securityView)));
elements.addSecurityRecord.addEventListener('click',()=>state.securityView==='companies'?openCompanyMasterForm():state.securityView==='users'?openSecurityUser():openSecurityRole());
elements.securityTable.addEventListener('click',event=>{const button=event.target.closest('[data-security-action]');if(!button||!state.securityData)return;const id=Number(button.dataset.id);if(button.dataset.securityAction==='edit-user')openSecurityUser(state.securityData.users.find(x=>x.usuarioId===id));else if(button.dataset.securityAction==='password')openSecurityPassword(state.securityData.users.find(x=>x.usuarioId===id));else if(button.dataset.securityAction==='edit-role')openSecurityRole(state.securityData.roles.find(x=>x.rolId===id));});
elements.securityUserForm.addEventListener('submit',saveSecurityUser);
elements.securityRoleForm.addEventListener('submit',saveSecurityRole);
elements.securityPasswordForm.addEventListener('submit',saveSecurityPassword);
document.querySelectorAll('[data-master-view]').forEach((button) => button.addEventListener('click', () => showMasterView(button.dataset.masterView)));
elements.importMasterArticles.addEventListener('click', () => void importMasterArticles());
elements.addMasterRecord.addEventListener('click',async()=>{
  if(state.masterView!=='warehouses'){openMasterForm();return;}
  const company=state.erpSession?.company;
  elements.addMasterRecord.disabled=true;
  showMasterNotice('');
  try{await refreshWarehouseCatalog();}
  finally{
    if(company===state.erpSession?.company&&state.masterView==='warehouses')elements.addMasterRecord.disabled=!state.apiContext;
  }
});
elements.masterTable.addEventListener('click',(event)=>{const supplierButton=event.target.closest('[data-master-supplier-action]');if(supplierButton){const supplier=findById(getCompanyMasterData().data.suppliers,supplierButton.dataset.id);if(supplierButton.dataset.masterSupplierAction==='edit')openMasterForm(supplier);else if(supplierButton.dataset.masterSupplierAction==='delete')void deleteMasterSupplier(supplier);return;}const button=event.target.closest('[data-master-article-action]');if(!button)return;const article=findById(getCompanyMasterData().data.articles,button.dataset.id);if(button.dataset.masterArticleAction==='edit')openMasterForm(article);else if(button.dataset.masterArticleAction==='delete')void deleteMasterArticle(article);});
elements.masterRecordForm.addEventListener('submit', saveMasterRecord);
elements.masterSearch.addEventListener('input',()=>{
  if(state.masterView==='price-list'){window.erpPriceList.render(1);return;}
  if(state.masterView==='articles'){articlePageState.page=1;renderArticleMasterPage();return;}
  if(state.masterView!=='clients'){renderMasterView();return;}
  clearTimeout(clientSearchTimer);
  clientPageRequestVersion++;
  elements.masterCount.textContent='Buscando clientes…';
  clientSearchTimer=setTimeout(()=>void loadClientMasterPage(1),300);
});
elements.logoutButton.addEventListener('click', leaveErp);

const mobileNavToggle=document.querySelector('#mobileNavToggle');
const mobileNavClose=document.querySelector('#mobileNavClose');
const mobileNavBackdrop=document.querySelector('#mobileNavBackdrop');
const mobileNavSidebar=document.querySelector('#erpSidebar');
const mobileNavMedia=window.matchMedia('(max-width: 960px)');
function setMobileNav(open,restoreFocus=false){
  const visible=Boolean(open&&mobileNavMedia.matches&&!elements.erpShell.hidden);
  document.body.classList.toggle('mobile-nav-open',visible);
  mobileNavToggle.setAttribute('aria-expanded',String(visible));
  mobileNavBackdrop.hidden=!visible;
  mobileNavSidebar.inert=mobileNavMedia.matches&&!visible;
  if(restoreFocus&&!visible&&mobileNavMedia.matches)mobileNavToggle.focus();
}
mobileNavToggle.addEventListener('click',()=>{setMobileNav(true);mobileNavClose.focus();});
mobileNavClose.addEventListener('click',()=>setMobileNav(false,true));
mobileNavBackdrop.addEventListener('click',()=>setMobileNav(false,true));
mobileNavSidebar.addEventListener('click',event=>{
  if(event.target.closest('.erp-nav button:not(:disabled), #companySwitcher, #logoutButton'))setMobileNav(false);
});
document.addEventListener('keydown',event=>{if(event.key==='Escape'&&document.body.classList.contains('mobile-nav-open'))setMobileNav(false,true);});
mobileNavMedia.addEventListener('change',()=>setMobileNav(false));
setMobileNav(false);
setupCollapsibleNavigation();
initializeErpUi();

