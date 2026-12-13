(() => {
  "use strict";

  const PRODUCTION_API = "https://api.myroslav-diakunchak.politechlinux.webuniverseua.com";
  const LOCAL_API = "https://localhost:7093";
  const LOCAL_HOSTS = new Set(["localhost", "127.0.0.1"]);
  const API_BASE_URL = LOCAL_HOSTS.has(window.location.hostname) ? LOCAL_API : PRODUCTION_API;
  const CURRENCIES = ["UAH", "USD", "EUR", "PLN", "GBP", "CHF"];
  const state = {
    wallets: [],
    rates: null,
    portfolio: null,
    baseCurrency: "UAH",
    operations: [],
    auditLogs: [],
    activeActivityTab: "history",
    activityPeriod: "all"
  };

  const $ = (id) => document.getElementById(id);
  const apiKeyInput = $("apiKeyInput");
  const toastRegion = $("toastRegion");
  const walletDialog = $("walletDialog");

  class ApiError extends Error {
    constructor(status, message, retryAfter) {
      super(message);
      this.name = "ApiError";
      this.status = status;
      this.retryAfter = retryAfter;
    }
  }

  function escapeHtml(value) {
    return String(value ?? "").replace(/[&<>"']/g, (character) => ({
      "&": "&amp;",
      "<": "&lt;",
      ">": "&gt;",
      '"': "&quot;",
      "'": "&#39;"
    })[character]);
  }

  function formatMoney(value, currency, maximumFractionDigits = 2) {
    const amount = Number(value);
    if (!Number.isFinite(amount)) return "—";
    try {
      return new Intl.NumberFormat("uk-UA", {
        style: "currency",
        currency: CURRENCIES.includes(currency) ? currency : "UAH",
        minimumFractionDigits: 2,
        maximumFractionDigits
      }).format(amount);
    } catch {
      return `${amount.toFixed(maximumFractionDigits)} ${currency}`;
    }
  }

  function parseUtcDate(value) {
    if (!value) return new Date(NaN);
    if (value instanceof Date) return value;
    const raw = String(value).trim();
    const hasZone = /(?:Z|[+-]\d{2}:?\d{2})$/i.test(raw);
    return new Date(hasZone ? raw : `${raw}Z`);
  }

  function formatDate(value) {
    const date = parseUtcDate(value);
    if (Number.isNaN(date.getTime())) return "—";
    return new Intl.DateTimeFormat("uk-UA", {
      day: "2-digit",
      month: "short",
      hour: "2-digit",
      minute: "2-digit"
    }).format(date);
  }

  function matchesPeriod(isoDate, period) {
    if (period === "all") return true;

    const timestamp = parseUtcDate(isoDate).getTime();
    const now = Date.now();
    if (!Number.isFinite(timestamp) || timestamp > now + 5000) return false;

    if (period === "today") {
      const localMidnight = new Date();
      localMidnight.setHours(0, 0, 0, 0);
      return timestamp >= localMidnight.getTime();
    }

    const durations = {
      "1h": 60 * 60 * 1000,
      "7d": 7 * 24 * 60 * 60 * 1000,
      "30d": 30 * 24 * 60 * 60 * 1000
    };
    const duration = durations[period];
    return duration !== undefined && timestamp >= now - duration;
  }

  function apiErrorMessage(status, payload, retryAfter) {
    const serverMessage = typeof payload?.error === "string" ? payload.error : "";
    if (status === 401) return "Your API key is missing or invalid. Check the key above and connect again.";
    if (status === 409) return serverMessage || "This change conflicts with the wallet’s current balance or history.";
    if (status === 422) return serverMessage || "The operation cannot be completed because of a balance or spending limit.";
    if (status === 429) return `Too many requests. Try again${retryAfter ? ` in ${retryAfter} seconds` : " shortly"}.`;
    if (status === 404) return serverMessage || "The requested wallet or resource could not be found.";
    if (status >= 500) return serverMessage || "The API encountered a server error. Please try again.";
    return serverMessage || `The API request failed with status ${status}.`;
  }

  async function apiFetch(path, options = {}) {
    const headers = new Headers(options.headers || {});
    headers.set("Accept", "application/json");
    headers.set("X-API-Key", apiKeyInput.value.trim());
    if (options.body && !headers.has("Content-Type")) {
      headers.set("Content-Type", "application/json");
    }

    let response;
    try {
      response = await fetch(`${API_BASE_URL}${path}`, { ...options, headers });
    } catch (error) {
      const networkError = new Error("Could not reach the API. Check the API URL, server status, and CORS configuration.");
      networkError.cause = error;
      throw networkError;
    }

    if (!response.ok) {
      let payload = null;
      try {
        payload = await response.json();
      } catch {
        payload = null;
      }
      throw new ApiError(
        response.status,
        apiErrorMessage(response.status, payload, response.headers.get("Retry-After")),
        response.headers.get("Retry-After")
      );
    }

    if (response.status === 204) return null;
    return response.json();
  }

  function notify(message, type = "success", title = "") {
    const toast = document.createElement("div");
    toast.className = `toast ${type === "error" ? "toast-error" : type === "warning" ? "toast-warning" : ""}`;
    const icon = type === "error" ? "!" : type === "warning" ? "i" : "✓";
    const heading = title || (type === "error" ? "Something needs attention" : type === "warning" ? "Please note" : "All set");
    toast.innerHTML = `
      <span class="toast-icon" aria-hidden="true">${icon}</span>
      <span class="toast-copy"><strong>${escapeHtml(heading)}</strong><span>${escapeHtml(message)}</span></span>
      <button class="toast-close" type="button" aria-label="Dismiss notification">×</button>`;
    toast.querySelector(".toast-close").addEventListener("click", () => toast.remove());
    toastRegion.append(toast);
    window.setTimeout(() => toast.remove(), 6500);
  }

  function notifyApiError(error) {
    const type = error instanceof ApiError && error.status === 429 ? "warning" : "error";
    const title = error instanceof ApiError
      ? ({ 401: "API key required", 409: "Wallet conflict", 422: "Operation declined", 429: "Rate limit reached" })[error.status]
      : "Connection problem";
    notify(error.message || "The request could not be completed.", type, title);
  }

  function setConnection(status, kind = "") {
    const chip = $("connectionState").parentElement;
    chip.classList.remove("is-online", "is-error");
    if (kind) chip.classList.add(kind);
    $("connectionState").textContent = status;
  }

  function sourceBadge(source) {
    const badge = $("rateSourceBadge");
    badge.classList.remove("source-live", "source-cache", "source-pending");
    if (source === "NBU_LIVE") {
      badge.classList.add("source-live");
      badge.innerHTML = '<span class="source-dot"></span> NBU LIVE';
    } else if (source === "DB_CACHE") {
      badge.classList.add("source-cache");
      badge.innerHTML = '<span class="source-dot"></span> DB CACHE';
    } else {
      badge.classList.add("source-pending");
      badge.innerHTML = '<span class="source-dot"></span> UNAVAILABLE';
    }
  }

  function renderRates() {
    const rates = state.rates?.rates || [];
    if (!rates.length) {
      $("rateStrip").innerHTML = '<span class="muted-copy">Exchange rates are unavailable.</span>';
      sourceBadge("");
      $("ratesUpdated").textContent = "Retry with refresh";
      return;
    }

    $("rateStrip").innerHTML = rates
      .filter((rate) => rate.currencyCode !== "UAH")
      .map((rate) => `
        <div class="rate-item">
          <div class="rate-topline"><span class="rate-currency">${escapeHtml(rate.currencyCode)}</span><span class="rate-arrow">↗</span></div>
          <strong class="rate-value">${escapeHtml(formatMoney(rate.rateToUah, "UAH", 2))}</strong>
          <span class="rate-label">per 1 ${escapeHtml(rate.currencyCode)}</span>
        </div>`)
      .join("");
    sourceBadge(state.rates.source);

    const latest = rates.reduce((date, rate) => {
      const candidate = parseUtcDate(rate.updatedAtUtc);
      return Number.isNaN(candidate.getTime()) || candidate < date ? date : candidate;
    }, new Date(0));
    $("ratesUpdated").textContent = latest.getTime() ? `As of ${formatDate(latest.toISOString())}` : "Updates every 15 min";
    updateExchangePreview();
  }

  function renderPortfolio() {
    if (!state.portfolio) {
      $("portfolioTitle").textContent = "—";
      $("portfolioWalletCount").textContent = "— wallets";
      return;
    }
    $("portfolioTitle").textContent = formatMoney(state.portfolio.totalValue, state.baseCurrency);
    $("portfolioBaseLabel").textContent = state.baseCurrency;
    $("portfolioWalletCount").textContent = `${state.portfolio.wallets.length} ${state.portfolio.wallets.length === 1 ? "wallet" : "wallets"}`;
  }

  function currencyClass(currency) {
    return `currency-${String(currency || "").toLowerCase()}`;
  }

  function renderWallets() {
    const grid = $("walletGrid");
    const activeWallets = state.wallets.filter((wallet) => wallet.isActive);
    $("walletCount").textContent = activeWallets.length;
    if (!activeWallets.length) {
      grid.innerHTML = `<div class="empty-state">
        <span class="empty-state-icon" aria-hidden="true">＋</span>
        <strong>${state.wallets.length ? "No active wallets" : "No wallets yet"}</strong>
        <span>${state.wallets.length ? "Create a wallet to start tracking your money again." : "Create a wallet to start tracking your money."}</span>
      </div>`;
      return;
    }

    grid.innerHTML = activeWallets.map((wallet, index) => {
      const limits = wallet.activeSpendingLimits || [];
      const limitMarkup = limits.length
        ? `<div class="wallet-limits">${limits.map((limit) => {
          const progress = limit.monthlyLimit > 0
            ? Math.min(100, (Number(wallet.currentMonthOutgoingTotal || 0) / Number(limit.monthlyLimit)) * 100)
            : 0;
          const progressClass = progress >= 100 ? "is-over-limit" : progress >= 80 ? "is-near-limit" : "";
          return `<div class="limit-row">
            <div class="limit-meta"><span>Monthly limit</span><strong>${escapeHtml(formatMoney(limit.monthlyLimit, wallet.currencyCode))}</strong></div>
            <div class="progress-track" role="progressbar" aria-label="Monthly spending limit usage" aria-valuenow="${Math.round(progress)}" aria-valuemin="0" aria-valuemax="100">
              <span class="progress-fill ${progressClass}" style="width:${progress}%"></span>
            </div>
          </div>`;
        }).join("")}</div>`
        : `<div class="wallet-card-bottom"><span>Monthly spending</span><strong>No active limit</strong></div>`;
      const glowColors = ["rgba(131,240,194,.08)", "rgba(134,169,255,.09)", "rgba(192,155,255,.08)"];
      return `<article class="wallet-card" style="--wallet-glow:${glowColors[index % glowColors.length]}">
        <div class="wallet-card-top">
          <span class="currency-badge ${currencyClass(wallet.currencyCode)}">${escapeHtml(wallet.currencyCode)}</span>
          <span class="wallet-status">${wallet.isActive ? "Active" : "Inactive"}</span>
          <button class="delete-wallet" type="button" data-delete-wallet="${Number(wallet.id)}" aria-label="Archive ${escapeHtml(wallet.name)}" title="Archive wallet">×</button>
        </div>
        <div class="wallet-name-row"><h3 class="wallet-name" title="${escapeHtml(wallet.name)}">${escapeHtml(wallet.name)}</h3></div>
        <p class="wallet-balance">${escapeHtml(formatMoney(wallet.balance, wallet.currencyCode))}</p>
        ${limitMarkup}
      </article>`;
    }).join("");
    grid.querySelectorAll("[data-delete-wallet]").forEach((button) => {
      button.addEventListener("click", () => deleteWallet(Number(button.dataset.deleteWallet)));
    });
  }

  function walletOptionLabel(wallet) {
    return `${wallet.name} · ${wallet.currencyCode} · ${formatMoney(wallet.balance, wallet.currencyCode)}`;
  }

  function setSelectOptions(select, wallets, selectedValue = "") {
    const current = selectedValue || select.value;
    select.innerHTML = wallets.length
      ? wallets.map((wallet) => `<option value="${Number(wallet.id)}">${escapeHtml(walletOptionLabel(wallet))}</option>`).join("")
      : '<option value="">Create a wallet first</option>';
    if (wallets.some((wallet) => String(wallet.id) === String(current))) select.value = String(current);
    select.disabled = wallets.length === 0;
  }

  function populateWalletSelects() {
    const previousFrom = $("exchangeFromWallet").value;
    const previousTo = $("exchangeToWallet").value;
    const previousDeposit = $("depositWallet").value;
    const previousWithdraw = $("withdrawWallet").value;
    const previousFilter = $("historyWalletFilter").value;

    const activeWallets = state.wallets.filter((wallet) => wallet.isActive);
    const sourceDefault = activeWallets[0] ? String(activeWallets[0].id) : "";
    const destinationDefault = activeWallets[1]
      ? String(activeWallets[1].id)
      : sourceDefault;
    setSelectOptions($("exchangeFromWallet"), activeWallets, previousFrom || sourceDefault);
    setSelectOptions($("exchangeToWallet"), activeWallets, previousTo || destinationDefault);
    setSelectOptions($("depositWallet"), activeWallets, previousDeposit);
    setSelectOptions($("withdrawWallet"), activeWallets, previousWithdraw);
    $("historyWalletFilter").innerHTML = '<option value="">All wallets</option>' +
      state.wallets.map((wallet) => `<option value="${Number(wallet.id)}">${escapeHtml(wallet.name)} · ${escapeHtml(wallet.currencyCode)}</option>`).join("");
    if (state.wallets.some((wallet) => String(wallet.id) === String(previousFilter))) {
      $("historyWalletFilter").value = previousFilter;
    }
    updateOperationCurrencyLabels();
    updateExchangePreview();
  }

  function updateOperationCurrencyLabels() {
    const from = state.wallets.find((wallet) => String(wallet.id) === $("exchangeFromWallet").value);
    const deposit = state.wallets.find((wallet) => String(wallet.id) === $("depositWallet").value);
    const withdraw = state.wallets.find((wallet) => String(wallet.id) === $("withdrawWallet").value);
    $("exchangeCurrencySuffix").textContent = from?.currencyCode || "—";
    $("depositCurrencySuffix").textContent = deposit?.currencyCode || "—";
    $("withdrawCurrencySuffix").textContent = withdraw?.currencyCode || "—";
  }

  function renderOperations() {
    const body = $("operationsTableBody");
    const visibleOperations = state.operations.filter((operation) =>
      matchesPeriod(operation.createdAtUtc, state.activityPeriod));
    if (!visibleOperations.length) {
      body.innerHTML = '<tr><td colspan="4" class="table-empty">No operations match this filter.</td></tr>';
    } else {
      body.innerHTML = visibleOperations.map((operation) => {
        const type = operation.operationType || "";
        const isOutgoing = type === "WITHDRAW" || type === "EXCHANGE_OUT" || type === "EXCHANGE_DEBIT";
        const kindClass = type === "WITHDRAW" ? "kind-withdraw" : type === "EXCHANGE_OUT" || type === "EXCHANGE_DEBIT" ? "kind-exchange-out" : type === "EXCHANGE_IN" ? "kind-exchange-in" : "";
        const isWalletEvent = type === "WALLET_CREATED" || type === "WALLET_CLOSED";
        const label = ({
          WALLET_CREATED: "Wallet created",
          WALLET_CLOSED: "Wallet closed",
          DEPOSIT: "Deposit",
          WITHDRAW: "Withdrawal",
          EXCHANGE_OUT: "Exchange out",
          EXCHANGE_IN: "Exchange in",
          EXCHANGE_DEBIT: "Exchange out"
        })[type] || type.replace(/_/g, " ");
        const sign = isOutgoing ? "−" : "+";
        return `<tr>
          <td><span class="activity-kind ${kindClass} ${isWalletEvent ? "kind-wallet-event" : ""}">${escapeHtml(label)}</span>${operation.description ? `<span class="type-label operation-note">${escapeHtml(operation.description)}</span>` : ""}</td>
          <td>${escapeHtml(operation.walletName)} <span class="type-label">· ${escapeHtml(operation.currencyCode)}</span></td>
          <td>${escapeHtml(formatDate(operation.createdAtUtc))}</td>
          <td class="align-right"><span class="operation-amount ${isOutgoing ? "is-outgoing" : ""}">${isWalletEvent ? "—" : `${sign}${escapeHtml(formatMoney(operation.amount, operation.currencyCode))}`}</span></td>
        </tr>`;
      }).join("");
    }
    updateActivitySummary();
  }

  function statusClass(statusCode) {
    if (statusCode >= 500 || statusCode === 429) return "status-error";
    if (statusCode >= 400) return "status-warning";
    return "";
  }

  function renderAuditLogs() {
    const body = $("auditTableBody");
    const visibleLogs = state.auditLogs.filter((log) =>
      matchesPeriod(log.timestampUtc, state.activityPeriod));
    if (!visibleLogs.length) {
      body.innerHTML = '<tr><td colspan="5" class="table-empty">No audit entries match this period.</td></tr>';
    } else {
      body.innerHTML = visibleLogs.map((log) => `<tr>
        <td><span class="activity-kind">${escapeHtml(log.method)}</span><span class="type-label">${escapeHtml(log.path)}</span></td>
        <td>${escapeHtml(log.clientName || "Unknown client")}</td>
        <td>${escapeHtml(formatDate(log.timestampUtc))}</td>
        <td><span class="status-pill ${statusClass(Number(log.statusCode))}">${Number(log.statusCode)}</span></td>
        <td class="align-right">${Number(log.durationMs)} ms</td>
      </tr>`).join("");
    }
    updateActivitySummary();
  }

  function updateActivitySummary() {
    const isHistory = state.activeActivityTab === "history";
    const entries = isHistory ? state.operations : state.auditLogs;
    const visibleCount = entries.filter((entry) => matchesPeriod(
      isHistory ? entry.createdAtUtc : entry.timestampUtc,
      state.activityPeriod
    )).length;
    const totalCount = entries.length;
    const singular = isHistory ? "operation" : "audit entry";
    const plural = isHistory ? "operations" : "audit entries";
    const countLabel = visibleCount === 1 ? singular : plural;

    $("activitySummary").textContent = visibleCount === totalCount
      ? `${visibleCount} recent ${countLabel}`
      : `Showing ${visibleCount} of ${totalCount} ${plural}`;
  }

  async function loadVersion() {
    const data = await apiFetch("/version");
    const commit = data.commitHash ? String(data.commitHash) : "local build";
    const shortCommit = commit.length > 10 ? `${commit.slice(0, 7)}…` : commit;
    $("versionLabel").textContent = `v${data.version || "1.0.0"} · ${shortCommit}`;
    $("versionLabel").title = `Version ${data.version || "1.0.0"} · ${commit}`;
  }

  async function loadRates() {
    state.rates = await apiFetch("/api/rates");
    renderRates();
  }

  async function loadWallets() {
    const wallets = await apiFetch("/api/wallets");
    state.wallets = wallets.filter((wallet) => wallet.isActive);
    renderWallets();
    populateWalletSelects();
  }

  async function loadPortfolio() {
    state.portfolio = await apiFetch(`/api/portfolio/summary?baseCurrency=${encodeURIComponent(state.baseCurrency)}`);
    renderPortfolio();
  }

  async function loadOperations() {
    const walletId = $("historyWalletFilter").value;
    const query = walletId ? `?walletId=${encodeURIComponent(walletId)}` : "";
    state.operations = await apiFetch(`/api/operations${query}`);
    renderOperations();
  }

  async function loadAuditLogs() {
    state.auditLogs = await apiFetch("/api/audit/logs");
    renderAuditLogs();
  }

  async function loadDashboard() {
    const refreshButton = $("refreshButton");
    refreshButton.classList.add("is-loading");
    refreshButton.disabled = true;
    setConnection("Connecting");
    const tasks = await Promise.allSettled([
      loadVersion(),
      loadRates(),
      loadWallets(),
      loadPortfolio(),
      loadOperations(),
      loadAuditLogs()
    ]);
    refreshButton.classList.remove("is-loading");
    refreshButton.disabled = false;

    const failures = tasks.filter((task) => task.status === "rejected");
    if (!failures.length) {
      setConnection("All systems live", "is-online");
      return;
    }
    const firstError = failures[0].reason;
    if (firstError instanceof ApiError && firstError.status === 401) {
      setConnection("Check API key", "is-error");
    } else {
      setConnection("Connection issue", "is-error");
    }
    notifyApiError(firstError);
  }

  async function refreshPrivatePanels() {
    const results = await Promise.allSettled([
      loadRates(),
      loadWallets(),
      loadPortfolio(),
      loadOperations(),
      loadAuditLogs()
    ]);
    const failure = results.find((result) => result.status === "rejected");
    if (failure) {
      notifyApiError(failure.reason);
      setConnection("Connection issue", "is-error");
    } else {
      setConnection("All systems live", "is-online");
    }
  }

  function selectedWallet(selectId) {
    return state.wallets.find((wallet) => String(wallet.id) === $(selectId).value);
  }

  function rateToUah(currency) {
    const rate = state.rates?.rates?.find((item) => item.currencyCode === currency);
    return rate ? Number(rate.rateToUah) : null;
  }

  function updateExchangePreview() {
    if (!state.wallets.length) {
      $("exchangePreviewAmount").textContent = "Create a wallet to exchange";
      $("exchangePreviewRate").textContent = "Rates will appear here";
      updateOperationCurrencyLabels();
      return;
    }

    const from = selectedWallet("exchangeFromWallet");
    const to = selectedWallet("exchangeToWallet");
    updateOperationCurrencyLabels();
    if (!from || !to) {
      $("exchangePreviewAmount").textContent = "Select wallets to preview";
      $("exchangePreviewRate").textContent = "Based on current NBU cross-rate";
      return;
    }
    if (from.id === to.id) {
      $("exchangePreviewAmount").textContent = "Choose two different wallets";
      $("exchangePreviewRate").textContent = "Source and destination must differ";
      return;
    }

    const sourceRate = rateToUah(from.currencyCode);
    const targetRate = rateToUah(to.currencyCode);
    const amount = Number($("exchangeAmount").value);
    if (!sourceRate || !targetRate) {
      $("exchangePreviewAmount").textContent = "Rates are currently unavailable";
      $("exchangePreviewRate").textContent = "Try refreshing the dashboard";
      return;
    }
    const crossRate = sourceRate / targetRate;
    const preview = Number.isFinite(amount) && amount > 0 ? amount * crossRate : 0;
    $("exchangePreviewAmount").textContent = preview > 0
      ? formatMoney(preview, to.currencyCode, 4)
      : `1 ${from.currencyCode} = ${formatMoney(crossRate, to.currencyCode, 4)}`;
    $("exchangePreviewRate").textContent = `1 ${from.currencyCode} = ${formatMoney(crossRate, to.currencyCode, 4)} · ${state.rates?.source === "DB_CACHE" ? "cached" : "NBU rate"}`;
  }

  function setBusy(button, busy, busyText = "Working…") {
    if (busy) {
      button.dataset.originalText = button.innerHTML;
      button.innerHTML = `<span>${escapeHtml(busyText)}</span>`;
      button.disabled = true;
    } else {
      button.innerHTML = button.dataset.originalText || button.innerHTML;
      button.disabled = false;
    }
  }

  async function submitOperation(form, endpoint, payload, successMessage, options = {}) {
    const button = form.querySelector('button[type="submit"]');
    setBusy(button, true, options.busyText || "Processing…");
    try {
      await apiFetch(endpoint, {
        method: "POST",
        headers: options.idempotencyKey ? { "Idempotency-Key": options.idempotencyKey } : {},
        body: JSON.stringify(payload)
      });
      notify(successMessage, "success", "Operation complete");
      form.reset();
      populateWalletSelects();
      await refreshPrivatePanels();
    } catch (error) {
      notifyApiError(error);
    } finally {
      setBusy(button, false);
    }
  }

  async function deleteWallet(walletId) {
    const wallet = state.wallets.find((item) => item.id === walletId);
    if (!wallet || !window.confirm(`Archive “${wallet.name}” from active wallets? Its balance must be zero. Ledger history will be preserved.`)) return;
    try {
      await apiFetch(`/api/wallets/${walletId}`, { method: "DELETE" });
      notify(`${wallet.name} was archived. Its ledger history has been preserved.`, "success", "Wallet archived");
      await refreshPrivatePanels();
    } catch (error) {
      notifyApiError(error);
    }
  }

  function createIdempotencyKey() {
    if (window.crypto?.randomUUID) return window.crypto.randomUUID();
    return `${Date.now()}-${Math.random().toString(36).slice(2)}-${Math.random().toString(36).slice(2)}`;
  }

  function activateTab(buttons, panels, activeButton, activePanel) {
    buttons.forEach((button) => {
      const active = button === activeButton;
      button.classList.toggle("is-active", active);
      button.setAttribute("aria-selected", String(active));
    });
    panels.forEach((panel) => { panel.hidden = panel === activePanel ? false : true; });
  }

  function setupEvents() {
    $("refreshButton").addEventListener("click", loadDashboard);
    $("connectButton").addEventListener("click", loadDashboard);
    $("toggleKeyVisibility").addEventListener("click", () => {
      const visible = apiKeyInput.type === "password";
      apiKeyInput.type = visible ? "text" : "password";
      $("toggleKeyVisibility").setAttribute("aria-label", visible ? "Hide API key" : "Show API key");
      $("toggleKeyVisibility").title = visible ? "Hide API key" : "Show API key";
    });

    document.querySelectorAll("[data-base-currency]").forEach((button) => {
      button.addEventListener("click", async () => {
        state.baseCurrency = button.dataset.baseCurrency;
        document.querySelectorAll("[data-base-currency]").forEach((option) => {
          const active = option === button;
          option.classList.toggle("is-active", active);
          option.setAttribute("aria-pressed", String(active));
        });
        $("portfolioBaseLabel").textContent = state.baseCurrency;
        try {
          await loadPortfolio();
        } catch (error) {
          notifyApiError(error);
        }
      });
    });

    $("newWalletButton").addEventListener("click", () => walletDialog.showModal());
    $("closeWalletDialog").addEventListener("click", () => walletDialog.close());
    $("cancelWalletDialog").addEventListener("click", () => walletDialog.close());
    walletDialog.addEventListener("click", (event) => {
      if (event.target === walletDialog) walletDialog.close();
    });
    $("walletForm").addEventListener("submit", async (event) => {
      event.preventDefault();
      const form = event.currentTarget;
      const button = form.querySelector('button[type="submit"]');
      setBusy(button, true, "Creating…");
      try {
        await apiFetch("/api/wallets", {
          method: "POST",
          body: JSON.stringify({
            name: $("newWalletName").value.trim(),
            currencyCode: $("newWalletCurrency").value
          })
        });
        walletDialog.close();
        form.reset();
        notify("Your new wallet is ready.", "success", "Wallet created");
        await refreshPrivatePanels();
      } catch (error) {
        notifyApiError(error);
      } finally {
        setBusy(button, false);
      }
    });

    const operationTabs = [...document.querySelectorAll("[data-operation-tab]")];
    const operationPanels = [...document.querySelectorAll("[data-operation-panel]")];
    operationTabs.forEach((button) => {
      button.addEventListener("click", () => {
        activateTab(operationTabs, operationPanels, button, $(`${button.dataset.operationTab}Form`));
      });
    });

    const activityTabs = [...document.querySelectorAll("[data-activity-tab]")];
    const activityPanels = [...document.querySelectorAll("#historyPanel, #auditPanel")];
    activityTabs.forEach((button) => {
      button.addEventListener("click", () => {
        const panel = $(button.dataset.activityTab === "history" ? "historyPanel" : "auditPanel");
        activateTab(activityTabs, activityPanels, button, panel);
        state.activeActivityTab = button.dataset.activityTab;
        $("historyFilterWrap").hidden = button.dataset.activityTab !== "history";
        updateActivitySummary();
      });
    });

    $("historyWalletFilter").addEventListener("change", async () => {
      try {
        await loadOperations();
      } catch (error) {
        notifyApiError(error);
      }
    });

    $("activityPeriodFilter").addEventListener("change", () => {
      state.activityPeriod = $("activityPeriodFilter").value;
      renderOperations();
      renderAuditLogs();
    });

    $("exchangeFromWallet").addEventListener("change", updateExchangePreview);
    $("exchangeToWallet").addEventListener("change", updateExchangePreview);
    $("exchangeAmount").addEventListener("input", updateExchangePreview);
    $("depositWallet").addEventListener("change", updateOperationCurrencyLabels);
    $("withdrawWallet").addEventListener("change", updateOperationCurrencyLabels);
    $("swapWalletsButton").addEventListener("click", () => {
      const from = $("exchangeFromWallet").value;
      $("exchangeFromWallet").value = $("exchangeToWallet").value;
      $("exchangeToWallet").value = from;
      updateExchangePreview();
    });

    $("exchangeForm").addEventListener("submit", (event) => {
      event.preventDefault();
      const from = selectedWallet("exchangeFromWallet");
      const to = selectedWallet("exchangeToWallet");
      if (!from || !to || from.id === to.id) {
        notify("Choose two different wallets before exchanging.", "warning", "Check your wallets");
        return;
      }
      const amount = Number($("exchangeAmount").value);
      if (!Number.isFinite(amount) || amount <= 0) {
        notify("Enter an amount greater than zero.", "warning", "Check the amount");
        return;
      }
      submitOperation(event.currentTarget, "/api/operations/exchange", {
        fromWalletId: from.id,
        toWalletId: to.id,
        amount
      }, `Exchanged ${formatMoney(amount, from.currencyCode)} into ${to.currencyCode}.`, { busyText: "Exchanging…" });
    });

    $("depositForm").addEventListener("submit", (event) => {
      event.preventDefault();
      const wallet = selectedWallet("depositWallet");
      const amount = Number($("depositAmount").value);
      if (!wallet || !Number.isFinite(amount) || amount <= 0) {
        notify("Choose a wallet and enter an amount greater than zero.", "warning", "Check the deposit");
        return;
      }
      submitOperation(event.currentTarget, "/api/operations/deposit", {
        walletId: wallet.id,
        amount
      }, `Deposited ${formatMoney(amount, wallet.currencyCode)} into ${wallet.name}.`, {
        idempotencyKey: createIdempotencyKey(),
        busyText: "Depositing…"
      });
    });

    $("withdrawForm").addEventListener("submit", (event) => {
      event.preventDefault();
      const wallet = selectedWallet("withdrawWallet");
      const amount = Number($("withdrawAmount").value);
      if (!wallet || !Number.isFinite(amount) || amount <= 0) {
        notify("Choose a wallet and enter an amount greater than zero.", "warning", "Check the withdrawal");
        return;
      }
      submitOperation(event.currentTarget, "/api/operations/withdraw", {
        walletId: wallet.id,
        amount
      }, `Withdrawal requested from ${wallet.name}.`, { busyText: "Withdrawing…" });
    });
  }

  function initialize() {
    $("apiBaseUrl").textContent = API_BASE_URL;
    $("apiBaseUrl").title = API_BASE_URL;
    setupEvents();
    loadDashboard();
  }

  initialize();
})();
