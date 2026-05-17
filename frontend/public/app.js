const state = {
  plants: [],
  plant: null,
  periods: [],
  selectedPlantId: null,
  selectedPeriodId: null,
  request: { flows: [], balanceNodes: [] },
  result: null,
  hasUnsavedChanges: false
};

const plantSelect = document.querySelector("#plant-select");
const periodSelect = document.querySelector("#period-select");
const diagram = document.querySelector("#plant-diagram");
const flowsBody = document.querySelector("#flows-body");
const nodesList = document.querySelector("#nodes-list");
const resultsBody = document.querySelector("#results-body");
const jsonPreview = document.querySelector("#json-preview");
const statusBox = document.querySelector("#status");
const globalTestBox = document.querySelector("#global-test");
const gedBox = document.querySelector("#ged-result");

plantSelect.addEventListener("change", async () => {
  await loadPlant(Number(plantSelect.value));
});

periodSelect.addEventListener("change", async () => {
  await loadPeriodRequest(Number(periodSelect.value));
});

document.querySelector("#solve-button").addEventListener("click", solveVisibleRequest);
document.querySelector("#save-calculation").addEventListener("click", saveLastCalculation);
document.querySelector("#delete-period").addEventListener("click", deleteSelectedPeriod);

await initialize();

async function initialize() {
  try {
    state.plants = await fetchJson("/api/plants");
    state.selectedPlantId = state.plants[0]?.id ?? null;
    renderPlantSelect();

    if (state.selectedPlantId) {
      await loadPlant(state.selectedPlantId);
    } else {
      setStatus("В базе нет моделей завода", true);
      render();
    }
  } catch (error) {
    setStatus(`Ошибка загрузки: ${error.message}`, true);
    render();
  }
}

async function loadPlant(plantId) {
  state.selectedPlantId = plantId;
  state.result = null;
  state.hasUnsavedChanges = false;
  plantSelect.value = String(plantId);
  setStatus("Загрузка модели...");

  try {
    const [plant, periods] = await Promise.all([
      fetchJson(`/api/plants/${plantId}`),
      fetchJson(`/api/periods?plantId=${plantId}`)
    ]);

    state.plant = plant;
    state.periods = periods;
    state.selectedPeriodId = periods[0]?.id ?? null;
    renderPeriodSelect();

    if (state.selectedPeriodId) {
      await loadPeriodRequest(state.selectedPeriodId);
    } else {
      state.request = buildEmptyRequestFromPlant();
      setStatus("Для выбранной модели еще нет периодов");
      render();
    }
  } catch (error) {
    state.plant = null;
    state.periods = [];
    state.selectedPeriodId = null;
    state.request = { flows: [], balanceNodes: [] };
    setStatus(`Ошибка модели: ${error.message}`, true);
    render();
  }
}

async function loadPeriodRequest(periodId) {
  state.selectedPeriodId = periodId;
  state.result = null;
  state.hasUnsavedChanges = false;
  periodSelect.value = String(periodId);
  setStatus("Загрузка периода...");

  try {
    state.request = await fetchJson(`/api/periods/${periodId}/request`);
    syncBalanceNodesFromFlows();
    setStatus("Период загружен");
  } catch (error) {
    state.request = buildEmptyRequestFromPlant();
    setStatus(`Ошибка периода: ${error.message}`, true);
  }

  render();
}

async function solveVisibleRequest() {
  if (state.request.flows.length === 0) {
    setStatus("Нет данных для расчета", true);
    return;
  }

  setStatus("Расчет выполняется...");

  try {
    const response = await fetch("/api/periods/solve", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify(state.request)
    });

    if (!response.ok) {
      throw new Error(`HTTP ${response.status}`);
    }

    state.result = await response.json();
    state.hasUnsavedChanges = false;
    setStatus(state.result.status || "Расчет завершен", isErrorStatus(state.result.status));
  } catch (error) {
    state.result = null;
    setStatus(`Ошибка расчета: ${error.message}`, true);
  }

  renderResults();
  renderGlobalTest();
  renderGed();
  renderJson();
}

async function saveLastCalculation() {
  if (!state.selectedPlantId) {
    setStatus("Модель не выбрана", true);
    return;
  }

  if (!state.result?.balancedFlows?.length) {
    await solveVisibleRequest();
  }

  if (!state.result?.balancedFlows?.length) {
    return;
  }

  setStatus("Сохранение последнего расчета...");

  try {
    const now = new Date().toISOString();
    const response = await fetch("/api/periods", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({
        plantModelId: state.selectedPlantId,
        startedAt: now,
        finishedAt: now,
        flows: state.result.balancedFlows
      })
    });

    if (!response.ok) {
      throw new Error(`HTTP ${response.status}`);
    }

    const created = await response.json();
    state.periods = await fetchJson(`/api/periods?plantId=${state.selectedPlantId}`);
    renderPeriodSelect();
    await loadPeriodRequest(created.id);
    setStatus(`Расчет сохранен как период "${created.name}"`);
  } catch (error) {
    setStatus(`Ошибка сохранения: ${error.message}`, true);
  }
}

async function deleteSelectedPeriod() {
  if (!state.selectedPeriodId) {
    setStatus("Период не выбран", true);
    return;
  }

  const period = getSelectedPeriod();
  const confirmed = window.confirm(`Удалить период "${period?.name ?? state.selectedPeriodId}"?`);

  if (!confirmed) {
    return;
  }

  setStatus("Удаление периода...");

  try {
    const response = await fetch(`/api/periods/${state.selectedPeriodId}`, { method: "DELETE" });

    if (!response.ok) {
      throw new Error(`HTTP ${response.status}`);
    }

    state.periods = await fetchJson(`/api/periods?plantId=${state.selectedPlantId}`);
    state.selectedPeriodId = state.periods[0]?.id ?? null;
    state.result = null;
    renderPeriodSelect();

    if (state.selectedPeriodId) {
      await loadPeriodRequest(state.selectedPeriodId);
      setStatus("Период удален");
    } else {
      state.request = buildEmptyRequestFromPlant();
      state.hasUnsavedChanges = false;
      setStatus("Период удален, у модели больше нет периодов");
      render();
    }
  } catch (error) {
    setStatus(`Ошибка удаления: ${error.message}`, true);
  }
}

async function fetchJson(url) {
  const response = await fetch(url);

  if (!response.ok) {
    throw new Error(`HTTP ${response.status}`);
  }

  return await response.json();
}

function render() {
  renderPlant();
  renderNodes();
  renderFlows();
  renderResults();
  renderGlobalTest();
  renderGed();
  renderJson();
}

function renderPlantSelect() {
  plantSelect.replaceChildren();

  for (const plant of state.plants) {
    const option = document.createElement("option");
    option.value = plant.id;
    option.textContent = plant.name;
    plantSelect.append(option);
  }
}

function renderPeriodSelect() {
  periodSelect.replaceChildren();

  for (const period of state.periods) {
    const option = document.createElement("option");
    option.value = period.id;
    option.textContent = period.name;
    periodSelect.append(option);
  }
}

function renderPlant() {
  if (!state.plant) {
    diagram.textContent = "Модель завода не загружена";
    return;
  }

  const nodes = new Map(state.plant.nodes.map(node => [node.code, node]));
  const flowLines = state.plant.flows.map(flow => {
    const from = nodes.get(flow.from);
    const to = nodes.get(flow.to);

    if (!from || !to) {
      return "";
    }

    return `
      <line class="flow-line" x1="${from.x}" y1="${from.y}" x2="${to.x}" y2="${to.y}" marker-end="url(#arrow)" />
      <text class="flow-label" x="${(from.x + to.x) / 2}" y="${(from.y + to.y) / 2 - 8}">${flow.code}</text>
    `;
  }).join("");

  const nodeShapes = state.plant.nodes.map(node => `
    <g>
      <circle class="${node.isBalanceNode ? "node balance-node" : "node"}" cx="${node.x}" cy="${node.y}" r="23"></circle>
      <text class="node-label" x="${node.x}" y="${node.y + 5}">${node.displayName}</text>
    </g>
  `).join("");

  diagram.innerHTML = `
    <svg viewBox="0 0 850 340" role="img" aria-label="Схема завода ${state.plant.name}">
      <defs>
        <marker id="arrow" markerWidth="10" markerHeight="10" refX="8" refY="3" orient="auto" markerUnits="strokeWidth">
          <path d="M0,0 L0,6 L9,3 z"></path>
        </marker>
      </defs>
      ${flowLines}
      ${nodeShapes}
    </svg>
  `;
}

function renderNodes() {
  nodesList.replaceChildren();

  for (const node of state.request.balanceNodes) {
    const item = document.createElement("span");
    item.className = "node-toggle";
    item.textContent = node;
    nodesList.append(item);
  }
}

function renderFlows() {
  flowsBody.replaceChildren();

  state.request.flows.forEach((flow, index) => {
    const row = document.createElement("tr");
    row.append(
      textCell(flow.id),
      textCell(flow.from),
      textCell(flow.to),
      numberInputCell(flow.value, value => updateFlow(index, { value })),
      numberInputCell(flow.tolerance, tolerance => updateFlow(index, { tolerance })),
      textCell(formatNumber(flow.min)),
      textCell(formatNumber(flow.max)),
      checkboxCell(flow.active, active => updateFlow(index, { active })),
      checkboxCell(flow.isMeasured, isMeasured => updateFlow(index, { isMeasured }))
    );
    flowsBody.append(row);
  });
}

function renderResults() {
  resultsBody.replaceChildren();
  const balanced = state.result?.balancedFlows ?? state.request.flows;

  state.request.flows.forEach((source, index) => {
    const result = balanced[index] ?? source;
    const delta = result.value - source.value;
    const row = document.createElement("tr");
    row.append(
      textCell(source.id),
      textCell(source.from),
      textCell(source.to),
      textCell(formatNumber(source.value)),
      textCell(formatNumber(result.value)),
      textCell(formatSigned(delta), delta > 0 ? "delta-positive" : delta < 0 ? "delta-negative" : "")
    );
    resultsBody.append(row);
  });
}

function renderGlobalTest() {
  const test = state.result?.globalTest;

  if (!test) {
    globalTestBox.textContent = "Расчет еще не выполнялся";
    globalTestBox.classList.remove("error");
    return;
  }

  globalTestBox.classList.toggle("error", !test.passed);
  globalTestBox.innerHTML = `
    <dl>
      <div><dt>GTst</dt><dd>${formatNumber(test.normalized)}</dd></div>
      <div><dt>GT original</dt><dd>${formatNumber(test.original)}</dd></div>
      <div><dt>Предел</dt><dd>${formatNumber(test.limit)}</dd></div>
      <div><dt>Степени свободы</dt><dd>${test.degreeOfFreedom}</dd></div>
      <div><dt>Вывод</dt><dd>${test.passed ? "Пройден" : "Не пройден"}</dd></div>
    </dl>
  `;
}

function renderGed() {
  const ged = state.result?.grossErrorDetection;

  if (!ged) {
    gedBox.textContent = "Расчет еще не выполнялся";
    gedBox.classList.remove("error");
    return;
  }

  if (!ged.hasSuspectedError) {
    gedBox.textContent = "Грубая ошибка измерения не обнаружена";
    gedBox.classList.remove("error");
    return;
  }

  const candidate = ged.candidates?.find(item => item.isSuspected) ?? ged.candidates?.[0];
  gedBox.classList.add("error");
  gedBox.innerHTML = `
    <dl>
      <div><dt>Потоки</dt><dd>${(ged.suspectedFlowIds?.length ? ged.suspectedFlowIds : [ged.suspectedFlowId]).join(", ")}</dd></div>
      <div><dt>GED score</dt><dd>${formatNumber(candidate.detectionScore)}</dd></div>
      <div><dt>Поправка</dt><dd>${formatSigned(candidate.adjustment)}</dd></div>
      <div><dt>Норм. поправка</dt><dd>${formatNumber(candidate.normalizedAdjustment)}</dd></div>
      <div><dt>GTst без него</dt><dd>${formatNumber(candidate.globalTestAfterExclusion)}</dd></div>
    </dl>
  `;
}

function renderJson() {
  jsonPreview.textContent = JSON.stringify(state.request, null, 2);
}

function updateFlow(index, patch) {
  state.request.flows[index] = { ...state.request.flows[index], ...patch };
  syncBalanceNodesFromFlows();
  state.result = null;
  state.hasUnsavedChanges = true;
  renderResults();
  renderGlobalTest();
  renderGed();
  renderJson();
}

function buildEmptyRequestFromPlant() {
  if (!state.plant) {
    return { flows: [], balanceNodes: [] };
  }

  const request = {
    balanceNodes: [...state.plant.balanceNodes],
    flows: state.plant.flows.map(flow => ({
      id: flow.code,
      from: flow.from,
      to: flow.to,
      value: 0,
      tolerance: flow.tolerance,
      min: flow.min,
      max: flow.max,
      active: flow.activeByDefault,
      isMeasured: flow.isMeasuredByDefault
    }))
  };

  return request;
}

function syncBalanceNodesFromFlows() {
  state.request.balanceNodes = Array.from(new Set(
    state.request.flows
      .flatMap(flow => [flow.from, flow.to])
      .filter(isBalanceNodeCode)
  )).sort((left, right) => left.localeCompare(right, "ru"));
}

function isBalanceNodeCode(code) {
  return typeof code === "string" && code.trim().toUpperCase().startsWith("N");
}

function getSelectedPeriod() {
  return state.periods.find(period => period.id === state.selectedPeriodId);
}

function textCell(value, className = "") {
  const td = document.createElement("td");
  td.textContent = value;

  if (className) {
    td.className = className;
  }

  return td;
}

function numberInputCell(value, onChange) {
  const input = document.createElement("input");
  input.type = "number";
  input.step = "0.001";
  input.value = String(value);
  input.addEventListener("change", () => onChange(Number(input.value)));

  const td = document.createElement("td");
  td.append(input);
  return td;
}

function checkboxCell(value, onChange) {
  const input = document.createElement("input");
  input.type = "checkbox";
  input.checked = value;
  input.addEventListener("change", () => onChange(input.checked));

  const td = document.createElement("td");
  td.append(input);
  return td;
}

function formatNumber(value) {
  return Number(value).toLocaleString("ru-RU", {
    minimumFractionDigits: 3,
    maximumFractionDigits: 3
  });
}

function formatSigned(value) {
  const formatted = formatNumber(Math.abs(value));
  return value > 0 ? `+${formatted}` : value < 0 ? `-${formatted}` : formatted;
}

function setStatus(message, isError = false) {
  statusBox.textContent = message;
  statusBox.classList.toggle("error", isError);
}

function isErrorStatus(status) {
  return typeof status === "string" && status.toLowerCase().includes("не найдено");
}
