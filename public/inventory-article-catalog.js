(() => {
  const root = $('#inventoryArticleCatalogModule');
  const nav = $('#inventoryArticleCatalogNav');
  if (!root || !nav) return;

  const form = $('#inventoryArticleCatalogForm');
  const search = $('#inventoryArticleCatalogSearch');
  const status = $('#inventoryArticleCatalogStatus');
  const panel = $('#inventoryArticleCatalogPanel');
  const rows = $('#inventoryArticleCatalogRows');
  const pageLabel = $('#inventoryArticleCatalogPage');
  const previous = $('#inventoryArticleCatalogPrevious');
  const next = $('#inventoryArticleCatalogNext');
  const importButton = $('#inventoryArticleCatalogImport');
  const importStatus = $('#inventoryArticleCatalogImportStatus');
  const openingButton = $('#inventoryArticleCatalogOpening');
  const openingForm = $('#inventoryArticleCatalogOpeningForm');
  const openingDate = $('#inventoryArticleCatalogOpeningDate');
  const openingStatus = $('#inventoryArticleCatalogOpeningStatus');
  const openingSubmit = openingForm.querySelector('button[type="submit"]');
  const openingCancel = openingForm.querySelector('[data-opening-cancel]');
  const submit = form.querySelector('button[type="submit"]');
  const importsInProgress = new Set();
  const openingSubmissions = new Set();
  const formatNumber = new Intl.NumberFormat('es-CO');
  const formatValue = new Intl.NumberFormat('es-CO', { minimumFractionDigits: 2, maximumFractionDigits: 4 });
  const openingPath = companyId => `/api/v1/companies/${companyId}/inventory/article-catalog/opening-balance`;

  let controller = null;
  let searchTimer = null;
  let page = 1;
  let failedPage = null;
  let requestedPage = 1;
  let requestedQuery = '';
  let openingProgress = null;
  let openingRequest = null;
  let openingTimer = null;

  function cancelQuery() {
    clearTimeout(searchTimer);
    controller?.abort();
    controller = null;
  }

  function renderEmpty(message) {
    const row = document.createElement('tr');
    const cell = document.createElement('td');
    cell.className = 'cash-report-empty';
    cell.colSpan = 6;
    cell.textContent = message;
    row.append(cell);
    rows.replaceChildren(row);
  }

  function setStatus(message, error = false) {
    status.textContent = message;
    status.dataset.error = String(error);
  }

  function renderPending() {
    previous.disabled = true;
    next.disabled = true;
    pageLabel.textContent = '';
    panel.setAttribute('aria-busy', 'true');
    renderEmpty('Consultando artículos…');
    setStatus('Consultando la base de inventario.');
  }

  function renderItems(items) {
    const fragment = document.createDocumentFragment();
    for (const item of items) {
      const row = document.createElement('tr');
      const stateLabel = item.activo == null ? null : item.activo ? 'Activo' : 'Inactivo';
      const seriesLabel = item.manejaSeries == null ? null : item.manejaSeries ? 'Sí' : 'No';
      for (const value of [item.codigo, item.descripcion, item.codigoBarras, item.presentacion, seriesLabel, stateLabel]) {
        const cell = document.createElement('td');
        cell.textContent = value ?? '—';
        row.append(cell);
      }
      fragment.append(row);
    }
    rows.replaceChildren(fragment);
  }

  async function load(newPage = 1) {
    cancelQuery();
    const companyId = state.erpSession?.company?.id;
    if (root.hidden || !companyId || !canUseInventoryArticleCatalog()) return;

    const request = new AbortController();
    const activeRequest = () => request === controller && !root.hidden && companyId === state.erpSession?.company?.id;
    controller = request;
    failedPage = null;
    submit.textContent = 'Consultar';
    renderPending();

    const q = search.value.trim();
    requestedQuery = q;
    requestedPage = newPage;
    const params = new URLSearchParams({ q, pagina: newPage });
    try {
      const data = await apiRequest(`/api/v1/companies/${companyId}/inventory/article-catalog?${params}`, { cache: 'no-store', signal: request.signal });
      if (!activeRequest()) return;

      page = data.pagina;
      requestedPage = page;
      previous.disabled = page <= 1;
      next.disabled = !data.hayMas;
      pageLabel.textContent = `Página ${page}`;
      if (data.items.length) {
        renderItems(data.items);
        setStatus(data.items.length === 1 ? '1 artículo en esta página.' : `${data.items.length} artículos en esta página.`);
      } else {
        renderEmpty(q ? 'No se encontraron artículos para esta búsqueda.' : 'No hay artículos en esta página.');
        setStatus(q ? 'Sin resultados.' : 'Sin artículos para mostrar.');
      }
    } catch (error) {
      if (!activeRequest()) return;
      failedPage = newPage;
      submit.textContent = 'Reintentar';
      renderEmpty('Consulta no disponible.');
      setStatus(error.message || 'No fue posible consultar la base de inventario.', true);
    } finally {
      if (activeRequest()) panel.setAttribute('aria-busy', 'false');
    }
  }

  function canLoadOpening() {
    return hasPermission('MAESTROS.ARTICULO.ADMINISTRAR') && hasPermission('INVENTARIO.CONTEO.APLICAR');
  }

  function canViewOpening(companyId) {
    return companyId === state.erpSession?.company?.id && !root.hidden && canLoadOpening();
  }

  function openingIsPending(companyId) {
    return openingSubmissions.has(companyId) || ['PENDIENTE', 'PROCESANDO'].includes(openingProgress?.estado);
  }

  function updateActions() {
    const companyId = state.erpSession?.company?.id;
    const importing = importsInProgress.has(companyId);
    const opening = openingIsPending(companyId);
    const completed = openingProgress?.estado === 'COMPLETADO';
    importButton.hidden = !hasPermission('MAESTROS.ARTICULO.ADMINISTRAR');
    importButton.disabled = importing || opening;
    importButton.textContent = importing ? 'Importando catálogo…' : 'Importar catálogo a Nexo';
    openingButton.hidden = !canLoadOpening();
    openingButton.disabled = opening || importing || completed || Boolean(openingRequest);
    openingButton.textContent = completed ? 'Saldo inicial cargado' : opening ? 'Cargando saldo inicial…' : 'Cargar saldo inicial';
    openingSubmit.disabled = openingButton.disabled;
    openingDate.disabled = openingButton.disabled;
    openingCancel.disabled = opening;
  }

  function setActionStatus(target, message, error = false) {
    if (target.textContent !== message) target.textContent = message;
    target.hidden = !message;
    target.dataset.error = String(error);
  }

  async function importCatalog() {
    const companyId = state.erpSession?.company?.id;
    if (root.hidden || !companyId || !hasPermission('MAESTROS.ARTICULO.ADMINISTRAR')
      || importsInProgress.has(companyId) || openingIsPending(companyId)) return;
    const sameCompany = () => companyId === state.erpSession?.company?.id;
    const visible = () => sameCompany() && !root.hidden;
    importsInProgress.add(companyId);
    updateActions();
    setActionStatus(importStatus, 'Importando a Nexo todos los artículos del catálogo de la empresa…');
    try {
      const { total, creados, actualizados, vinculados } = await apiRequest(
        `/api/v1/companies/${companyId}/inventory/article-catalog/import`, { method: 'POST' },
      );
      window.notifySaleCatalogChange?.(companyId);
      if (sameCompany()) void loadApiCompanyContext();
      if (!visible()) return;
      setActionStatus(importStatus, `Importación completa. ${formatNumber.format(total)} revisados, ${formatNumber.format(creados)} creados, ${formatNumber.format(actualizados)} actualizados y ${formatNumber.format(vinculados)} vinculados.`);
      await load(search.value.trim() === requestedQuery ? requestedPage : 1);
    } catch (error) {
      if (visible()) setActionStatus(importStatus, error.message || 'No fue posible importar el catálogo a Nexo.', true);
    } finally {
      importsInProgress.delete(companyId);
      if (visible()) updateActions();
    }
  }

  function showOpeningForm(visible) {
    openingForm.hidden = !visible;
    openingButton.setAttribute('aria-expanded', String(visible));
    if (visible) openingDate.focus();
    else openingForm.reset();
  }

  function cancelOpeningStatus() {
    clearTimeout(openingTimer);
    openingRequest?.abort();
    openingRequest = null;
  }

  function renderOpeningStatus(companyId, job) {
    const previousState = openingProgress?.estado;
    openingProgress = job;
    if (job?.estado === 'PENDIENTE' || job?.estado === 'PROCESANDO') {
      const message = job.estado === 'PENDIENTE' ? 'Carga de saldo inicial en espera.' : 'Importando el catálogo y cargando el saldo inicial en Nexo…';
      setActionStatus(openingStatus, `${message} Fecha contable ${job.fechaContable}. Puedes seguir consultando el catálogo.`);
      openingTimer = setTimeout(() => void fetchOpeningStatus(companyId), 2000);
    } else if (job?.estado === 'REQUIERE_REVISION') {
      setActionStatus(openingStatus, job.error || 'Revisa la solicitud antes de volver a cargar el saldo inicial.', true);
    } else if (job?.estado === 'COMPLETADO' && job.resultado) {
      const { movimientos, unidades, series, valor, yaAplicado } = job.resultado;
      showOpeningForm(false);
      const outcome = yaAplicado ? 'El saldo inicial de esta empresa ya estaba registrado.' : 'Saldo inicial registrado en Nexo.';
      setActionStatus(openingStatus, `${outcome} ${formatNumber.format(movimientos)} movimientos, ${formatNumber.format(unidades)} unidades, ${formatNumber.format(series)} series y ${formatValue.format(valor)} en valor de inventario.`);
      if (previousState !== 'COMPLETADO') {
        window.notifySaleCatalogChange?.(companyId);
        void loadApiCompanyContext();
      }
    }
    updateActions();
  }

  async function fetchOpeningStatus(companyId) {
    if (!canViewOpening(companyId) || openingSubmissions.has(companyId)) return;
    cancelOpeningStatus();
    const request = new AbortController();
    openingRequest = request;
    updateActions();
    const active = () => openingRequest === request && canViewOpening(companyId);
    try {
      const job = await apiRequest(openingPath(companyId), { cache: 'no-store', signal: request.signal });
      if (active()) renderOpeningStatus(companyId, job);
    } catch (error) {
      if (!active()) return;
      setActionStatus(openingStatus, error.message || 'No fue posible consultar el estado del saldo inicial.', true);
      if (openingIsPending(companyId)) openingTimer = setTimeout(() => void fetchOpeningStatus(companyId), 2000);
    } finally {
      if (active()) {
        openingRequest = null;
        updateActions();
      }
    }
  }

  async function loadOpeningBalance(event) {
    event.preventDefault();
    const companyId = state.erpSession?.company?.id;
    if (!companyId || !canViewOpening(companyId) || openingForm.hidden || openingSubmit.disabled || !openingForm.reportValidity()) return;
    const accountingDate = openingDate.value;
    if (!window.confirm(`¿Confirmas cargar el saldo inicial con fecha contable ${accountingDate}? Se importará el catálogo y se registrarán en Nexo las cantidades, los costos y las series como apertura, una sola vez.`)) return;

    cancelOpeningStatus();
    openingSubmissions.add(companyId);
    updateActions();
    setActionStatus(openingStatus, 'Solicitando la carga del saldo inicial…');
    let checkStatus = false;
    try {
      const job = await apiRequest(
        openingPath(companyId),
        { method: 'POST', body: JSON.stringify({ fechaContable: accountingDate }) },
      );
      if (canViewOpening(companyId)) renderOpeningStatus(companyId, job);
    } catch (error) {
      if (canViewOpening(companyId)) {
        setActionStatus(openingStatus, error.message || 'No fue posible solicitar la carga del saldo inicial.', true);
        checkStatus = error.status === undefined || error.status >= 500;
      }
    } finally {
      openingSubmissions.delete(companyId);
      if (canViewOpening(companyId)) {
        updateActions();
        if (checkStatus) void fetchOpeningStatus(companyId);
      }
    }
  }

  function close() {
    if (root.hidden) return;
    cancelQuery();
    cancelOpeningStatus();
    openingProgress = null;
    root.hidden = true;
    nav.classList.remove('active');
    form.reset();
    rows.replaceChildren();
    failedPage = null;
    setActionStatus(importStatus, '');
    setActionStatus(openingStatus, '');
    showOpeningForm(false);
  }

  nav.addEventListener('click', () => {
    if (!canUseInventoryArticleCatalog()) return;
    hideWorkspaces();
    root.hidden = false;
    document.querySelectorAll('.erp-nav .nav-subitem.active').forEach(button => button.classList.remove('active'));
    nav.classList.add('active');
    document.querySelector('.breadcrumb span').textContent = 'Inventario';
    elements.breadcrumbCurrent.textContent = 'Catálogo de inventario';
    updateActions();
    if (importsInProgress.has(state.erpSession.company.id))
      setActionStatus(importStatus, 'Importando a Nexo todos los artículos del catálogo de la empresa…');
    if (openingSubmissions.has(state.erpSession.company.id))
      setActionStatus(openingStatus, 'Solicitando la carga del saldo inicial…');
    else if (canLoadOpening()) void fetchOpeningStatus(state.erpSession.company.id);
    window.scrollTo({ top: 0 });
    void load();
  });

  document.querySelector('.erp-nav')?.addEventListener('click', event => {
    const destination = event.target.closest('.nav-subitem');
    if (destination && destination !== nav) close();
  }, { capture: true });

  search.addEventListener('input', () => {
    cancelQuery();
    failedPage = null;
    submit.textContent = 'Consultar';
    renderPending();
    searchTimer = setTimeout(() => void load(), 250);
  });
  form.addEventListener('submit', event => {
    event.preventDefault();
    void load(failedPage ?? 1);
  });
  previous.addEventListener('click', () => void load(page - 1));
  next.addEventListener('click', () => void load(page + 1));
  importButton.addEventListener('click', () => void importCatalog());
  openingButton.addEventListener('click', () => {
    if (canLoadOpening()) showOpeningForm(openingForm.hidden);
  });
  openingCancel.addEventListener('click', () => {
    showOpeningForm(false);
    openingButton.focus();
  });
  openingForm.addEventListener('submit', event => void loadOpeningBalance(event));
  window.closeInventoryArticleCatalog = close;
})();
