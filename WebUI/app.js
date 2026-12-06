// ==================== STATE ====================
const state = {
  isCapturing: false,
  targetPid: 0,
  targetProcessName: '',
  requests: [], // list of CapturedRequest
  selectedRequestId: null,
  processes: [],
  mockRules: [],
  isCertTrusted: false,
  filterQuery: ''
};

// ==================== BACKEND BRIDGE ====================
function sendBackend(command, payload = {}) {
  if (window.chrome && window.chrome.webview) {
    window.chrome.webview.postMessage({ command, ...payload });
  } else {
    console.warn('[Bridge] window.chrome.webview is not available');
  }
}

if (window.chrome && window.chrome.webview) {
  window.chrome.webview.addEventListener('message', (event) => {
    try {
      const msg = typeof event.data === 'string' ? JSON.parse(event.data) : event.data;
      handleBackendMessage(msg.action, msg.data);
    } catch (err) {
      console.error('[Bridge] Error handling message:', err);
    }
  });
}

function handleBackendMessage(action, data) {
  switch (action) {
    case 'initialState':
      state.isCapturing = data.isRunning;
      state.targetPid = data.targetPid || 0;
      state.targetProcessName = data.targetProcessName || '';
      state.isCertTrusted = data.isCertTrusted;
      state.mockRules = data.mockRules || [];
      updateCaptureUi();
      updateTargetLabel();
      updateCertUi();
      renderMockRules();
      if (typeof updateLcuUi === 'function' && (data.lcuPort || data.lcuConnected)) updateLcuUi({ connected: !!data.lcuConnected, port: data.lcuPort });
      if (typeof updateLcuStreamUi === 'function') updateLcuStreamUi(!!data.lcuStreaming);
      if (typeof updateWindowState === 'function') updateWindowState(data.isMaximized);
      break;

    case 'windowStateChanged':
      if (typeof updateWindowState === 'function') updateWindowState(data.isMaximized);
      break;

    case 'statusChanged':
      state.isCapturing = data.isRunning;
      updateCaptureUi();
      break;

    case 'appLaunched':
      state.requests = [];
      state.selectedRequestId = null;
      renderRequestList();
      showInspectorDetails(null);
      updateRequestCount();
      break;

    case 'targetProcessChanged':
      state.targetPid = data.pid;
      state.targetProcessName = data.name;
      updateTargetLabel();
      break;

    case 'requestCaptured':
      addCapturedRequest(data);
      break;

    case 'responseCaptured':
      updateCapturedResponse(data);
      break;

    case 'processesLoaded':
      state.processes = data || [];
      renderProcessList();
      break;

    case 'mockRulesLoaded':
      state.mockRules = data || [];
      renderMockRules();
      break;

    case 'certStatus':
      state.isCertTrusted = data.isTrusted;
      updateCertUi();
      break;

    case 'replayResult':
      handleReplayResult(data);
      break;

    case 'lcuStatus':
      updateLcuUi(data);
      break;

    case 'lcuStreamChanged':
      updateLcuStreamUi(!!data.streaming);
      break;

    case 'appLaunched':
      alert(`Đã khởi động app qua proxy (PID ${data.pid}):\n${data.exePath}\n\nTraffic của app (kể cả process con Node.js) giờ đi qua cổng 8888 và sẽ hiện trong Inspector.\n\nLưu ý: nếu đây là trình duyệt đang chạy sẵn, hãy TẮT HẲN trình duyệt rồi chạy lại qua nút này — trình duyệt chỉ nhận proxy khi khởi động mới.`);
      break;

    case 'error':
      alert('Lỗi: ' + data.message);
      break;
  }
}

// ==================== DOM ELEMENTS ====================
const btnToggleCapture = document.getElementById('btnToggleCapture');
const btnCaptureText = document.getElementById('btnCaptureText');
const btnSelectTarget = document.getElementById('btnSelectTarget');
const targetLabel = document.getElementById('targetLabel');
const filterInput = document.getElementById('filterInput');
const btnClearFilter = document.getElementById('btnClearFilter');
const btnClearRequests = document.getElementById('btnClearRequests');
const requestCountBadge = document.getElementById('requestCountBadge');
const mockCountBadge = document.getElementById('mockCountBadge');
const certStatusDot = document.getElementById('certStatusDot');

const navTabs = document.querySelectorAll('.nav-tab');
const viewPanels = document.querySelectorAll('.view-panel');

// Inspector Elements
const requestList = document.getElementById('requestList');
const inspectorDetails = document.getElementById('inspectorDetails');
const inspectorDetailsEmpty = document.getElementById('inspectorDetailsEmpty');
const detailMethodBadge = document.getElementById('detailMethodBadge');
const detailStatusCode = document.getElementById('detailStatusCode');
const detailUrl = document.getElementById('detailUrl');
const btnSendToComposer = document.getElementById('btnSendToComposer');
const btnCopyCurl = document.getElementById('btnCopyCurl');
const btnCreateMockFromReq = document.getElementById('btnCreateMockFromReq');

const inspectorSubTabs = document.querySelectorAll('.sub-tab');
const inspectorSubPanels = document.querySelectorAll('.subtab-panel');
const responseHeadersTable = document.getElementById('responseHeadersTable');
const requestHeadersTable = document.getElementById('requestHeadersTable');
const responseBodyViewer = document.getElementById('responseBodyViewer');
const requestBodyViewer = document.getElementById('requestBodyViewer');
const respBodyType = document.getElementById('respBodyType');
const respBodySize = document.getElementById('respBodySize');
const btnFormatRespJson = document.getElementById('btnFormatRespJson');
const btnCopyRespBody = document.getElementById('btnCopyRespBody');
const btnCopyReqBody = document.getElementById('btnCopyReqBody');
const queryParamsTable = document.getElementById('queryParamsTable');
const metaInfoTable = document.getElementById('metaInfoTable');

// Composer Elements
const composerMethod = document.getElementById('composerMethod');
const composerUrl = document.getElementById('composerUrl');
const btnSendComposer = document.getElementById('btnSendComposer');
const compTabs = document.querySelectorAll('.comp-tab');
const compPanels = document.querySelectorAll('.comp-panel');
const composerParamsList = document.getElementById('composerParamsList');
const btnAddParamRow = document.getElementById('btnAddParamRow');
const composerHeadersList = document.getElementById('composerHeadersList');
const btnAddHeaderRow = document.getElementById('btnAddHeaderRow');
const composerBodyInput = document.getElementById('composerBodyInput');
const btnFormatComposerJson = document.getElementById('btnFormatComposerJson');
const composerRespMeta = document.getElementById('composerRespMeta');
const composerRespStatus = document.getElementById('composerRespStatus');
const composerRespTime = document.getElementById('composerRespTime');
const composerRespSize = document.getElementById('composerRespSize');
const composerRespPlaceholder = document.getElementById('composerRespPlaceholder');
const composerRespDetails = document.getElementById('composerRespDetails');
const composerRespBodyViewer = document.getElementById('composerRespBodyViewer');
const composerRespHeadersTable = document.getElementById('composerRespHeadersTable');
const crespTabs = document.querySelectorAll('[data-cresptab]');
const crespPanels = document.querySelectorAll('.cresp-panel');

// Mock Elements
const mockRulesList = document.getElementById('mockRulesList');
const btnOpenAddMockModal = document.getElementById('btnOpenAddMockModal');
const mockModal = document.getElementById('mockModal');
const mockModalTitle = document.getElementById('mockModalTitle');
const btnCloseMockModal = document.getElementById('btnCloseMockModal');
const btnCancelMockModal = document.getElementById('btnCancelMockModal');
const btnSaveMockRule = document.getElementById('btnSaveMockRule');
const mockRuleId = document.getElementById('mockRuleId');
const mockRuleName = document.getElementById('mockRuleName');
const mockRuleMethod = document.getElementById('mockRuleMethod');
const mockRuleUrl = document.getElementById('mockRuleUrl');
const mockRuleStatus = document.getElementById('mockRuleStatus');
const mockRuleDelay = document.getElementById('mockRuleDelay');
const mockRuleBody = document.getElementById('mockRuleBody');
const btnFormatMockJson = document.getElementById('btnFormatMockJson');

// SSL Elements
const sslStatusBadge = document.getElementById('sslStatusBadge');
const btnTrustCert = document.getElementById('btnTrustCert');
const btnRemoveCert = document.getElementById('btnRemoveCert');

// Process Picker Modal Elements
const processModal = document.getElementById('processModal');
const btnCloseProcessModal = document.getElementById('btnCloseProcessModal');
const procSearchInput = document.getElementById('procSearchInput');
const btnRefreshProcesses = document.getElementById('btnRefreshProcesses');
const processItemsContainer = document.getElementById('processItemsContainer');

// Window Controls Elements
const btnWinMinimize = document.getElementById('btnWinMinimize');
const btnWinMaximize = document.getElementById('btnWinMaximize');
const btnWinClose = document.getElementById('btnWinClose');
const svgMaximize = document.getElementById('svgMaximize');
const svgRestore = document.getElementById('svgRestore');

// ==================== INITIALIZATION ====================
document.addEventListener('DOMContentLoaded', () => {
  setupWindowControls();
  setupNavigation();
  setupCaptureControls();
  setupFilter();
  setupInspector();
  setupComposer();
  setupMockRules();
  setupSsl();
  setupProcessPicker();

  // Send init message to backend
  sendBackend('init');
});

// ==================== WINDOW CONTROLS ====================
function setupWindowControls() {
  if (btnWinMinimize) btnWinMinimize.addEventListener('click', () => sendBackend('windowMinimize'));
  if (btnWinMaximize) btnWinMaximize.addEventListener('click', () => sendBackend('windowMaximize'));
  if (btnWinClose) btnWinClose.addEventListener('click', () => sendBackend('windowClose'));

  const header = document.querySelector('.app-header');
  if (header) {
    header.addEventListener('mousedown', (e) => {
      // Don't drag if clicking buttons, inputs, tabs, or modal
      if (e.target.closest('button, input, select, .nav-tab, .btn, .btn-icon-clear, .win-btn, .filter-box, .target-picker-wrapper, .modal-backdrop')) {
        return;
      }
      if (e.button === 0) { // Primary left click
        sendBackend('windowDrag');
      }
    });

    header.addEventListener('dblclick', (e) => {
      if (e.target.closest('button, input, select, .nav-tab, .btn, .win-btn, .filter-box, .target-picker-wrapper, .modal-backdrop')) {
        return;
      }
      sendBackend('windowMaximize');
    });
  }
}

function updateWindowState(isMaximized) {
  if (!svgMaximize || !svgRestore) return;
  if (isMaximized) {
    svgMaximize.style.display = 'none';
    svgRestore.style.display = 'block';
    if (btnWinMaximize) btnWinMaximize.title = 'Khôi phục kích thước';
  } else {
    svgMaximize.style.display = 'block';
    svgRestore.style.display = 'none';
    if (btnWinMaximize) btnWinMaximize.title = 'Phóng to';
  }
}

// ==================== NAVIGATION TABS ====================
function setupNavigation() {
  navTabs.forEach(tab => {
    tab.addEventListener('click', () => {
      const target = tab.dataset.tab;
      navTabs.forEach(t => t.classList.remove('active'));
      viewPanels.forEach(p => p.classList.remove('active'));

      tab.classList.add('active');
      const panel = document.getElementById('view' + target.charAt(0).toUpperCase() + target.slice(1));
      if (panel) panel.classList.add('active');
    });
  });
}

// ==================== CAPTURE CONTROLS ====================
function setupCaptureControls() {
  btnToggleCapture.addEventListener('click', () => {
    if (state.isCapturing) {
      sendBackend('stopCapture');
    } else {
      sendBackend('startCapture');
    }
  });

  const btnLaunchApp = document.getElementById('btnLaunchApp');
  if (btnLaunchApp) {
    btnLaunchApp.addEventListener('click', () => {
      sendBackend('launchWithProxy');
    });
  }

  btnClearRequests.addEventListener('click', () => {
    state.requests = [];
    state.selectedRequestId = null;
    renderRequestList();
    showInspectorDetails(null);
    updateRequestCount();
  });

  const btnExportLogs = document.getElementById('btnExportLogs');
  if (btnExportLogs) {
    btnExportLogs.addEventListener('click', () => {
      exportAllLogs();
    });
  }
}

function exportAllLogs() {
  if (!state.requests || state.requests.length === 0) {
    alert('Chưa có request nào trong danh sách để xuất log!');
    return;
  }

  // Gui sang backend C# de don sach log cu trong thu muc Downloads va xuat file moi voi day du thong tin
  sendBackend('exportLogs', { requests: state.requests });
}

function updateCaptureUi() {
  if (state.isCapturing) {
    btnToggleCapture.classList.add('capturing');
    btnCaptureText.textContent = 'Dừng Bắt Request';
  } else {
    btnToggleCapture.classList.remove('capturing');
    btnCaptureText.textContent = 'Bắt Đầu Bắt Request';
  }
}

function updateTargetLabel() {
  if (state.targetPid === 0) {
    targetLabel.textContent = 'Mục tiêu: Tất cả ứng dụng';
  } else {
    targetLabel.textContent = `Mục tiêu: ${state.targetProcessName} (${state.targetPid})`;
  }
}

function updateRequestCount() {
  requestCountBadge.textContent = state.requests.length;
}

// ==================== FILTERING ====================
function setupFilter() {
  filterInput.addEventListener('input', (e) => {
    state.filterQuery = e.target.value.trim().toLowerCase();
    renderRequestList();
  });

  btnClearFilter.addEventListener('click', () => {
    filterInput.value = '';
    state.filterQuery = '';
    renderRequestList();
  });
}

// ==================== REQUEST CAPTURING & INSPECTOR ====================
function addCapturedRequest(req) {
  state.requests.unshift(req);
  if (state.requests.length > 1000) state.requests.pop();
  renderRequestList();
  updateRequestCount();
}

function updateCapturedResponse(req) {
  const index = state.requests.findIndex(r => r.id === req.id);
  if (index >= 0) {
    state.requests[index] = req;
    renderRequestList();
    if (state.selectedRequestId === req.id) {
      showInspectorDetails(req);
    }
  }
}

function renderRequestList() {
  const filtered = state.requests.filter(r => {
    if (!state.filterQuery) return true;
    const q = state.filterQuery;
    return (
      (r.url && r.url.toLowerCase().includes(q)) ||
      (r.method && r.method.toLowerCase().includes(q)) ||
      (r.statusCode && r.statusCode.toString().includes(q)) ||
      (r.processName && r.processName.toLowerCase().includes(q))
    );
  });

  if (filtered.length === 0) {
    requestList.innerHTML = `
      <div class="empty-state">
        <div class="empty-icon">📡</div>
        <div class="empty-title">${state.requests.length === 0 ? 'Chưa có request nào' : 'Không tìm thấy request phù hợp'}</div>
        <div class="empty-desc">${state.requests.length === 0 ? 'Bấm "Bắt Đầu Bắt Request" và mở ứng dụng của bạn.' : 'Thử tìm kiếm với từ khóa khác.'}</div>
      </div>
    `;
    return;
  }

  requestList.innerHTML = filtered.map(r => {
    const isSelected = r.id === state.selectedRequestId ? 'selected' : '';
    const isMocked = r.isMocked ? 'mocked' : '';
    const statusClass = getStatusClass(r.statusCode, r.isMocked);
    const methodClass = 'method-' + (r.method || 'GET').toUpperCase();
    const durationText = r.durationMs ? `${r.durationMs}ms` : '...';
    const statusText = r.statusCode ? r.statusCode : '...';

    return `
      <div class="req-row ${isSelected} ${isMocked}" data-id="${r.id}">
        <div class="col-status">
          <span class="status-pill ${statusClass}">${statusText}</span>
        </div>
        <div class="col-method">
          <span class="method-badge ${methodClass}">${r.method}</span>
        </div>
        <div class="col-url req-url-box">
          <span class="req-host">${escapeHtml(r.host || '')}</span>
          <span class="req-path">${escapeHtml(r.path || '/')}</span>
        </div>
        <div class="col-app req-app-info" title="${r.processName} (PID: ${r.processId})">
          ${escapeHtml(r.processName || '')}
        </div>
        <div class="col-time req-time">${durationText}</div>
      </div>
    `;
  }).join('');

  // Row click listeners
  requestList.querySelectorAll('.req-row').forEach(row => {
    row.addEventListener('click', () => {
      const id = row.dataset.id;
      const req = state.requests.find(r => r.id === id);
      if (req) {
        state.selectedRequestId = id;
        requestList.querySelectorAll('.req-row').forEach(r => r.classList.remove('selected'));
        row.classList.add('selected');
        showInspectorDetails(req);
      }
    });
  });
}

function getStatusClass(code, isMocked) {
  if (isMocked) return 'status-mock';
  if (!code) return 'status-pending';
  if (code >= 200 && code < 300) return 'status-2xx';
  if (code >= 300 && code < 400) return 'status-3xx';
  if (code >= 400 && code < 500) return 'status-4xx';
  if (code >= 500) return 'status-5xx';
  return 'status-pending';
}

function showInspectorDetails(req) {
  if (!req) {
    inspectorDetails.style.display = 'none';
    inspectorDetailsEmpty.style.display = 'flex';
    return;
  }

  inspectorDetails.style.display = 'flex';
  inspectorDetailsEmpty.style.display = 'none';

  detailMethodBadge.textContent = req.method;
  detailMethodBadge.className = `badge badge-method method-${(req.method || 'GET').toUpperCase()}`;

  const statusText = req.statusCode ? `${req.statusCode} ${req.statusDescription || ''}` : 'Pending...';
  detailStatusCode.textContent = statusText;
  detailStatusCode.className = `badge badge-status ${getStatusClass(req.statusCode, req.isMocked)}`;

  detailUrl.textContent = req.url;
  detailUrl.title = req.url;

  // Render Subtabs
  renderKvTable(responseHeadersTable, req.responseHeaders);
  renderKvTable(requestHeadersTable, req.requestHeaders);

  // Body
  respBodyType.textContent = 'Type: ' + (req.contentType || 'unknown');
  respBodySize.textContent = 'Size: ' + formatBytes(req.responseSize || 0);

  // Response Body
  renderCodeViewer(responseBodyViewer, req.responseBody);

  // Request Body
  renderCodeViewer(requestBodyViewer, req.requestBody);

  // Query Params
  const params = extractQueryParams(req.url);
  renderKvTable(queryParamsTable, params);

  // Metadata
  const meta = {
    'Protocol': req.protocol || 'HTTP/1.1',
    'Timestamp': req.timestamp,
    'Client Process': `${req.processName} (PID: ${req.processId})`,
    'Duration': req.durationMs ? `${req.durationMs} ms` : 'In progress',
    'Is Mocked': req.isMocked ? 'Yes (Simulated by HTTPRequestIT)' : 'No (Real Server)'
  };
  renderKvTable(metaInfoTable, meta);
}

function setupInspector() {
  inspectorSubTabs.forEach(tab => {
    tab.addEventListener('click', () => {
      const target = tab.dataset.subtab;
      inspectorSubTabs.forEach(t => t.classList.remove('active'));
      inspectorSubPanels.forEach(p => p.classList.remove('active'));

      tab.classList.add('active');
      const panel = document.getElementById('subtab' + target.charAt(0).toUpperCase() + target.slice(1));
      if (panel) panel.classList.add('active');
    });
  });

  btnFormatRespJson.addEventListener('click', () => {
    try {
      const current = responseBodyViewer.textContent;
      const parsed = JSON.parse(current);
      responseBodyViewer.textContent = JSON.stringify(parsed, null, 2);
    } catch { }
  });

  btnCopyRespBody.addEventListener('click', () => {
    copyToClipboard(responseBodyViewer.textContent);
  });

  btnCopyReqBody.addEventListener('click', () => {
    copyToClipboard(requestBodyViewer.textContent);
  });

  // Action: Send to Composer
  btnSendToComposer.addEventListener('click', () => {
    const req = state.requests.find(r => r.id === state.selectedRequestId);
    if (!req) return;

    // Populate composer
    composerMethod.value = req.method || 'GET';
    composerUrl.value = req.url || '';

    // Headers
    setComposerHeaders(req.requestHeaders || {});

    // Body
    composerBodyInput.value = req.requestBody || '';

    // Switch to Composer Tab
    document.querySelector('.nav-tab[data-tab="composer"]').click();
  });

  // Action: Copy cURL
  btnCopyCurl.addEventListener('click', () => {
    const req = state.requests.find(r => r.id === state.selectedRequestId);
    if (!req) return;

    let curl = `curl -X ${req.method} "${req.url}"`;
    if (req.requestHeaders) {
      for (const [k, v] of Object.entries(req.requestHeaders)) {
        curl += ` \\\n  -H "${k}: ${v}"`;
      }
    }
    if (req.requestBody) {
      curl += ` \\\n  -d '${req.requestBody.replace(/'/g, "'\\''")}'`;
    }
    copyToClipboard(curl);
    alert('Đã copy cURL vào clipboard!');
  });

  // Action: Create Mock Rule from request
  btnCreateMockFromReq.addEventListener('click', () => {
    const req = state.requests.find(r => r.id === state.selectedRequestId);
    if (!req) return;

    openMockModal({
      id: '',
      name: `Mock cho ${req.path || req.url}`,
      method: req.method || 'ALL',
      urlPattern: `*${req.path || req.url}*`,
      statusCode: req.statusCode || 200,
      delayMs: 0,
      responseBody: req.responseBody || '{\n  "message": "Mocked response"\n}'
    });
  });
}

function renderKvTable(container, obj) {
  if (!obj || Object.keys(obj).length === 0) {
    container.innerHTML = '<div class="kv-row"><div class="kv-val" style="color:var(--text-muted);">(Trống)</div></div>';
    return;
  }

  container.innerHTML = Object.entries(obj).map(([k, v]) => `
    <div class="kv-row">
      <div class="kv-key">${escapeHtml(k)}</div>
      <div class="kv-val">${escapeHtml(v || '')}</div>
    </div>
  `).join('');
}

function renderCodeViewer(viewer, text) {
  if (!text) {
    viewer.textContent = '(Không có nội dung payload)';
    return;
  }

  try {
    const obj = JSON.parse(text);
    viewer.textContent = JSON.stringify(obj, null, 2);
  } catch {
    viewer.textContent = text;
  }
}

function extractQueryParams(urlStr) {
  const result = {};
  try {
    const url = new URL(urlStr);
    url.searchParams.forEach((val, key) => {
      result[key] = val;
    });
  } catch { }
  return result;
}

// ==================== API COMPOSER (POSTMAN STYLE) ====================
function setupComposer() {
  compTabs.forEach(tab => {
    tab.addEventListener('click', () => {
      const target = tab.dataset.comptab;
      compTabs.forEach(t => t.classList.remove('active'));
      compPanels.forEach(p => p.classList.remove('active'));

      tab.classList.add('active');
      const panel = document.getElementById('comptab' + target.charAt(0).toUpperCase() + target.slice(1));
      if (panel) panel.classList.add('active');
    });
  });

  crespTabs.forEach(tab => {
    tab.addEventListener('click', () => {
      const target = tab.dataset.cresptab;
      crespTabs.forEach(t => t.classList.remove('active'));
      crespPanels.forEach(p => p.classList.remove('active'));

      tab.classList.add('active');
      const panel = document.getElementById('cresptab' + target.charAt(0).toUpperCase() + target.slice(1));
      if (panel) panel.classList.add('active');
    });
  });

  btnAddParamRow.addEventListener('click', () => addParamRow('', ''));
  btnAddHeaderRow.addEventListener('click', () => addHeaderRow('', ''));

  btnFormatComposerJson.addEventListener('click', () => {
    try {
      const current = composerBodyInput.value;
      const parsed = JSON.parse(current);
      composerBodyInput.value = JSON.stringify(parsed, null, 2);
    } catch { }
  });

  // Send Composer Request
  btnSendComposer.addEventListener('click', () => {
    const url = composerUrl.value.trim();
    if (!url) {
      alert('Vui lòng nhập URL!');
      return;
    }
    if (url.startsWith('lcu:')) return; // đã xử lý bởi LCU hook (capture phase)

    const method = composerMethod.value;
    const headers = getComposerHeaders();
    const body = composerBodyInput.value;

    btnSendComposer.disabled = true;
    btnSendComposer.innerHTML = '<span>Đang gửi...</span>';

    sendBackend('sendReplay', {
      request: {
        method,
        url,
        headers,
        body,
        contentType: 'application/json'
      }
    });
  });

  // Seed default rows
  addHeaderRow('Content-Type', 'application/json');
  addHeaderRow('Accept', '*/*');
  addParamRow('', '');

  setupLcuBar();
}

function setupLcuBar() {
  const btnCheck = document.getElementById('btnLcuCheck');
  if (btnCheck) btnCheck.addEventListener('click', () => sendBackend('getLcuStatus'));

  const btnStream = document.getElementById('btnLcuStream');
  if (btnStream) btnStream.addEventListener('click', () => {
    sendBackend(btnStream.dataset.streaming === '1' ? 'stopLcuStream' : 'startLcuStream');
  });

  document.querySelectorAll('.btn-lcu-quick').forEach(btn => {
    btn.addEventListener('click', () => {
      const path = btn.dataset.path;
      // Điền sẵn vào composer để user thấy path đang gọi
      composerMethod.value = 'GET';
      composerUrl.value = 'lcu:' + path;
      composerBodyInput.value = '';
      sendBackend('lcuSend', { method: 'GET', path, body: '' });
    });
  });

  // Nếu URL có dạng lcu:/... thì đi qua LCU thay vì replay thường
  if (btnSendComposer && !btnSendComposer.dataset.lcuHooked) {
    btnSendComposer.dataset.lcuHooked = '1';
    btnSendComposer.addEventListener('click', () => {
      const url = composerUrl.value.trim();
      if (url.startsWith('lcu:')) {
        const path = url.slice(4) || '/';
        sendBackend('lcuSend', { method: composerMethod.value, path, body: composerBodyInput.value });
      }
    }, true);
  }

  // Tự kiểm tra 1 lần khi mở app (backend cũng gửi kèm trong init)
  sendBackend('getLcuStatus');
}

function updateLcuStreamUi(streaming) {
  const btn = document.getElementById('btnLcuStream');
  if (!btn) return;
  btn.dataset.streaming = streaming ? '1' : '';
  btn.textContent = streaming ? '⏹ Dừng bắt event' : '▶ Bắt event live';
}

function updateLcuUi(data) {
  const badge = document.getElementById('lcuStatusBadge');
  if (!badge) return;
  if (data.connected) {
    badge.textContent = `LCU: đã kết nối (port ${data.port})`;
    badge.className = 'badge badge-trusted';
  } else {
    badge.textContent = 'LCU: chưa kết nối — hãy mở League Client';
    badge.className = 'badge badge-untrusted';
    badge.title = data.errorMessage || '';
  }
}

function addParamRow(key = '', val = '') {
  const row = document.createElement('div');
  row.className = 'kv-editor-row';
  row.innerHTML = `
    <input type="text" placeholder="Key" class="param-key" value="${escapeHtml(key)}">
    <input type="text" placeholder="Value" class="param-val" value="${escapeHtml(val)}">
    <button class="btn btn-xs btn-outline btn-del-row" title="Xóa">&times;</button>
  `;
  row.querySelector('.btn-del-row').addEventListener('click', () => row.remove());
  composerParamsList.appendChild(row);
}

function addHeaderRow(key = '', val = '') {
  const row = document.createElement('div');
  row.className = 'kv-editor-row';
  row.innerHTML = `
    <input type="text" placeholder="Header (vd: Authorization)" class="header-key" value="${escapeHtml(key)}">
    <input type="text" placeholder="Value (vd: Bearer token...)" class="header-val" value="${escapeHtml(val)}">
    <button class="btn btn-xs btn-outline btn-del-row" title="Xóa">&times;</button>
  `;
  row.querySelector('.btn-del-row').addEventListener('click', () => row.remove());
  composerHeadersList.appendChild(row);
}

function getComposerHeaders() {
  const headers = {};
  composerHeadersList.querySelectorAll('.kv-editor-row').forEach(row => {
    const k = row.querySelector('.header-key').value.trim();
    const v = row.querySelector('.header-val').value.trim();
    if (k) headers[k] = v;
  });
  return headers;
}

function setComposerHeaders(headers) {
  composerHeadersList.innerHTML = '';
  for (const [k, v] of Object.entries(headers)) {
    addHeaderRow(k, v);
  }
}

function handleReplayResult(res) {
  btnSendComposer.disabled = false;
  btnSendComposer.innerHTML = `
    <span>Send</span>
    <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.5" class="send-icon">
      <line x1="22" y1="2" x2="11" y2="13"></line>
      <polygon points="22 2 15 22 11 13 2 9 22 2"></polygon>
    </svg>
  `;

  composerRespPlaceholder.style.display = 'none';
  composerRespDetails.style.display = 'block';
  composerRespMeta.style.display = 'flex';

  if (res.errorMessage) {
    composerRespStatus.textContent = 'Error';
    composerRespStatus.className = 'badge badge-status status-5xx';
    composerRespTime.textContent = `${res.durationMs} ms`;
    composerRespSize.textContent = '0 B';
    composerRespBodyViewer.textContent = 'LỖI KẾT NỐI: ' + res.errorMessage;
    renderKvTable(composerRespHeadersTable, {});
    return;
  }

  composerRespStatus.textContent = `${res.statusCode} ${res.statusDescription || ''}`;
  composerRespStatus.className = `badge badge-status ${getStatusClass(res.statusCode, false)}`;
  composerRespTime.textContent = `⚡ ${res.durationMs} ms`;
  composerRespSize.textContent = `📦 ${formatBytes(res.size || 0)}`;

  renderCodeViewer(composerRespBodyViewer, res.body);
  renderKvTable(composerRespHeadersTable, res.headers);
}

// ==================== MOCK RULES ====================
function setupMockRules() {
  btnOpenAddMockModal.addEventListener('click', () => {
    openMockModal();
  });

  btnCloseMockModal.addEventListener('click', closeMockModal);
  btnCancelMockModal.addEventListener('click', closeMockModal);

  btnFormatMockJson.addEventListener('click', () => {
    try {
      const current = mockRuleBody.value;
      const parsed = JSON.parse(current);
      mockRuleBody.value = JSON.stringify(parsed, null, 2);
    } catch { }
  });

  btnSaveMockRule.addEventListener('click', () => {
    const id = mockRuleId.value || ('mock-' + Date.now());
    const name = mockRuleName.value.trim() || 'Mock Rule';
    const method = mockRuleMethod.value;
    const urlPattern = mockRuleUrl.value.trim() || '*';
    const statusCode = parseInt(mockRuleStatus.value) || 200;
    const delayMs = parseInt(mockRuleDelay.value) || 0;
    const responseBody = mockRuleBody.value;

    const rule = {
      id,
      name,
      isEnabled: true,
      urlPattern,
      method,
      statusCode,
      delayMs,
      responseHeaders: { 'Content-Type': 'application/json', 'Access-Control-Allow-Origin': '*' },
      responseBody
    };

    sendBackend('saveMockRule', { rule });
    closeMockModal();
  });
}

function openMockModal(initial = null) {
  if (initial) {
    mockModalTitle.textContent = 'Sửa Quy Tắc Mock';
    mockRuleId.value = initial.id || '';
    mockRuleName.value = initial.name || '';
    mockRuleMethod.value = initial.method || 'ALL';
    mockRuleUrl.value = initial.urlPattern || '*';
    mockRuleStatus.value = initial.statusCode || 200;
    mockRuleDelay.value = initial.delayMs || 0;
    mockRuleBody.value = initial.responseBody || '';
  } else {
    mockModalTitle.textContent = 'Thêm Quy Tắc Mock Mới';
    mockRuleId.value = '';
    mockRuleName.value = 'Mô phỏng lỗi 500';
    mockRuleMethod.value = 'ALL';
    mockRuleUrl.value = '*/api/*';
    mockRuleStatus.value = '500';
    mockRuleDelay.value = '0';
    mockRuleBody.value = '{\n  "error": "Internal Server Error",\n  "message": "Mock response generated by HTTPRequestIT"\n}';
  }
  mockModal.classList.add('open');
}

function closeMockModal() {
  mockModal.classList.remove('open');
}

function renderMockRules() {
  mockCountBadge.textContent = state.mockRules.length;

  if (state.mockRules.length === 0) {
    mockRulesList.innerHTML = `
      <div class="empty-state">
        <div class="empty-icon">🎭</div>
        <div class="empty-title">Chưa có quy tắc mock nào</div>
        <div class="empty-desc">Bấm nút "+ Thêm Quy Tắc Mock" để tạo giả lập phản hồi cho ứng dụng của bạn.</div>
      </div>
    `;
    return;
  }

  mockRulesList.innerHTML = state.mockRules.map(rule => `
    <div class="mock-card ${rule.isEnabled ? '' : 'disabled'}" data-id="${rule.id}">
      <div class="mock-card-main">
        <div class="mock-card-title">
          <span>${escapeHtml(rule.name)}</span>
          <span class="badge ${getStatusClass(rule.statusCode, true)}">${rule.statusCode}</span>
        </div>
        <div class="mock-card-pattern">
          <strong>${rule.method}</strong> &bull; ${escapeHtml(rule.urlPattern)}
        </div>
        <div class="mock-card-meta">
          <span>Độ trễ: ${rule.delayMs}ms</span>
          <span>&bull;</span>
          <span>Headers: ${Object.keys(rule.responseHeaders || {}).length}</span>
        </div>
      </div>
      <div class="mock-card-actions">
        <label class="switch" title="Bật/Tắt quy tắc">
          <input type="checkbox" class="mock-toggle" data-id="${rule.id}" ${rule.isEnabled ? 'checked' : ''}>
          <span class="slider"></span>
        </label>
        <button class="btn btn-xs btn-outline btn-edit-mock" data-id="${rule.id}">Sửa</button>
        <button class="btn btn-xs btn-outline btn-del-mock" data-id="${rule.id}" style="color:var(--accent-rose);">Xóa</button>
      </div>
    </div>
  `).join('');

  mockRulesList.querySelectorAll('.mock-toggle').forEach(chk => {
    chk.addEventListener('change', (e) => {
      const id = e.target.dataset.id;
      sendBackend('toggleMockRule', { id, isEnabled: e.target.checked });
    });
  });

  mockRulesList.querySelectorAll('.btn-edit-mock').forEach(btn => {
    btn.addEventListener('click', () => {
      const id = btn.dataset.id;
      const rule = state.mockRules.find(r => r.id === id);
      if (rule) openMockModal(rule);
    });
  });

  mockRulesList.querySelectorAll('.btn-del-mock').forEach(btn => {
    btn.addEventListener('click', () => {
      const id = btn.dataset.id;
      if (confirm('Bạn có chắc muốn xóa quy tắc mock này?')) {
        sendBackend('deleteMockRule', { id });
      }
    });
  });
}

// ==================== SSL CERTIFICATE ====================
function setupSsl() {
  btnTrustCert.addEventListener('click', () => {
    sendBackend('trustCert');
  });

  btnRemoveCert.addEventListener('click', () => {
    if (confirm('Bạn có chắc muốn gỡ bỏ chứng chỉ Root CA khỏi Windows?')) {
      sendBackend('removeCert');
    }
  });

  const btnResetProxy = document.getElementById('btnResetProxy');
  if (btnResetProxy) {
    btnResetProxy.addEventListener('click', () => {
      sendBackend('resetSystemProxy');
      alert('Đã gỡ bỏ toàn bộ cấu hình proxy hệ thống và khôi phục mạng Windows về mặc định!');
    });
  }
}

function updateCertUi() {
  if (state.isCertTrusted) {
    sslStatusBadge.textContent = 'Đã Tin Cậy (Đã Cài Đặt Trên Windows)';
    sslStatusBadge.className = 'badge badge-trusted';
    certStatusDot.classList.add('trusted');
    certStatusDot.title = 'Chứng chỉ Root CA đã được tin cậy';
  } else {
    sslStatusBadge.textContent = 'Chưa Tin Cậy (Chưa Cài Đặt)';
    sslStatusBadge.className = 'badge badge-untrusted';
    certStatusDot.classList.remove('trusted');
    certStatusDot.title = 'Chứng chỉ Root CA chưa cài đặt';
  }
}

// ==================== PROCESS PICKER MODAL ====================
function setupProcessPicker() {
  btnSelectTarget.addEventListener('click', () => {
    processModal.classList.add('open');
    sendBackend('getProcesses');
  });

  btnCloseProcessModal.addEventListener('click', () => {
    processModal.classList.remove('open');
  });

  btnRefreshProcesses.addEventListener('click', () => {
    sendBackend('getProcesses');
  });

  procSearchInput.addEventListener('input', () => {
    renderProcessList();
  });

  // Default All Apps item
  const allItem = processModal.querySelector('.proc-all-item');
  allItem.addEventListener('click', () => {
    sendBackend('setTargetProcess', { pid: 0, name: '' });
    processModal.classList.remove('open');
  });
}

function renderProcessList() {
  const query = procSearchInput.value.trim().toLowerCase();
  const filtered = state.processes.filter(p => {
    if (!query) return true;
    return (
      p.name.toLowerCase().includes(query) ||
      (p.title && p.title.toLowerCase().includes(query)) ||
      p.id.toString().includes(query)
    );
  });

  if (filtered.length === 0) {
    processItemsContainer.innerHTML = '<div class="empty-state"><div class="empty-desc">Không tìm thấy tiến trình nào phù hợp.</div></div>';
    return;
  }

  processItemsContainer.innerHTML = filtered.map(p => {
    const isSelected = state.targetPid === p.id ? 'selected' : '';
    const archBadge = p.is64Bit ? '<span class="arch-badge">x64</span>' : '<span class="arch-badge">x86</span>';

    return `
      <div class="proc-item ${isSelected}" data-pid="${p.id}" data-name="${escapeHtml(p.name)}">
        <div class="proc-icon">⚙️</div>
        <div class="proc-info">
          <div class="proc-title">${escapeHtml(p.name)} ${archBadge} (PID: ${p.id})</div>
          <div class="proc-desc">${escapeHtml(p.title || p.exePath || 'Chạy ngầm')}</div>
        </div>
      </div>
    `;
  }).join('');

  processItemsContainer.querySelectorAll('.proc-item').forEach(item => {
    item.addEventListener('click', () => {
      const pid = parseInt(item.dataset.pid);
      const name = item.dataset.name;
      sendBackend('setTargetProcess', { pid, name });
      processModal.classList.remove('open');
    });
  });
}

// ==================== UTILITY FUNCTIONS ====================
function escapeHtml(str) {
  if (!str) return '';
  return str.toString()
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;')
    .replace(/"/g, '&quot;')
    .replace(/'/g, '&#039;');
}

function formatBytes(bytes) {
  if (bytes === 0) return '0 B';
  const k = 1024;
  const sizes = ['B', 'KB', 'MB', 'GB'];
  const i = Math.floor(Math.log(bytes) / Math.log(k));
  return parseFloat((bytes / Math.pow(k, i)).toFixed(1)) + ' ' + sizes[i];
}

function copyToClipboard(text) {
  if (!text) return;
  navigator.clipboard.writeText(text).then(() => {
    alert('Đã sao chép vào bộ nhớ tạm!');
  }).catch(() => {
    // Fallback
    const t = document.createElement('textarea');
    t.value = text;
    document.body.appendChild(t);
    t.select();
    document.execCommand('copy');
    document.body.removeChild(t);
    alert('Đã sao chép vào bộ nhớ tạm!');
  });
}
