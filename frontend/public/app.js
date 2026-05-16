const examples = {
  test1: {
    flows: [
      flow("X1", "Input", "N1", 10.005, 0.2),
      flow("X2", "N1", "Output1", 3.033, 0.121),
      flow("X3", "N1", "N2", 6.831, 0.683),
      flow("X4", "N2", "Output2", 1.985, 0.04),
      flow("X5", "N2", "N3", 5.093, 0.102),
      flow("X6", "N3", "Output3", 4.057, 0.081),
      flow("X7", "N3", "Output4", 0.991, 0.02)
    ],
    balanceNodes: ["N1", "N2", "N3"]
  },
  test2: {
    flows: [
      flow("X1", "Input", "N1", 10.005, 0.2),
      flow("X2", "N1", "Output1", 3.033, 0.121),
      flow("X3", "N1", "N2", 6.831, 0.683),
      flow("X4", "N2", "Output2", 1.985, 0.04),
      flow("X5", "N2", "N3", 5.093, 0.102),
      flow("X6", "N3", "Output3", 4.057, 0.081),
      flow("X7", "N3", "Output4", 0.991, 0.02),
      flow("X8", "N1", "Output5", 6.666, 0.667)
    ],
    balanceNodes: ["N1", "N2", "N3"]
  }
};

const state = structuredClone(examples.test2);
let lastResult = null;

const flowsBody = document.querySelector("#flows-body");
const nodesList = document.querySelector("#nodes-list");
const resultsBody = document.querySelector("#results-body");
const jsonPreview = document.querySelector("#json-preview");
const statusBox = document.querySelector("#status");
const globalTestBox = document.querySelector("#global-test");

document.querySelector("#load-test-1").addEventListener("click", () => loadExample("test1"));
document.querySelector("#load-test-2").addEventListener("click", () => loadExample("test2"));
document.querySelector("#add-flow").addEventListener("click", addFlow);
document.querySelector("#sync-nodes").addEventListener("click", syncNodes);
document.querySelector("#solve-button").addEventListener("click", solve);

render();

function flow(id, from, to, value, tolerance, min = 0, max = 10000, active = true, isMeasured = true) {
  return { id, from, to, value, tolerance, min, max, active, isMeasured };
}

function loadExample(name) {
  const next = structuredClone(examples[name]);
  state.flows = next.flows;
  state.balanceNodes = next.balanceNodes;
  lastResult = null;
  setStatus("Пример загружен");
  render();
}

function addFlow() {
  const nextNumber = state.flows.length + 1;
  state.flows.push(flow(`X${nextNumber}`, "", "", 0, 0.1));
  lastResult = null;
  render();
}

function removeFlow(index) {
  state.flows.splice(index, 1);
  lastResult = null;
  syncNodes(false);
  render();
}

function syncNodes(shouldRender = true) {
  const candidates = collectInternalNodes();
  state.balanceNodes = state.balanceNodes.filter(node => candidates.includes(node));

  for (const node of candidates) {
    if (!state.balanceNodes.includes(node)) {
      state.balanceNodes.push(node);
    }
  }

  if (shouldRender) {
    render();
  }
}

async function solve() {
  const request = buildRequest();
  setStatus("Расчет выполняется...");

  try {
    const response = await fetch("/api/balance/solve", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify(request)
    });

    if (!response.ok) {
      throw new Error(`HTTP ${response.status}`);
    }

    const data = await response.json();
    lastResult = data;
    setStatus(data.status || "Расчет завершен", isErrorStatus(data.status));
    renderResults();
    renderGlobalTest();
  } catch (error) {
    lastResult = null;
    setStatus(`Ошибка запроса: ${error instanceof Error ? error.message : "неизвестная ошибка"}`, true);
    renderResults();
    renderGlobalTest();
  }
}

function render() {
  renderFlows();
  renderNodes();
  renderResults();
  renderGlobalTest();
  renderJson();
}

function renderFlows() {
  flowsBody.replaceChildren();

  state.flows.forEach((item, index) => {
    const row = document.createElement("tr");
    row.append(
      cell(input("text", item.id, value => item.id = value)),
      cell(input("text", item.from, value => item.from = value)),
      cell(input("text", item.to, value => item.to = value)),
      cell(input("number", item.value, value => item.value = numberOrZero(value), "0.001")),
      cell(input("number", item.tolerance, value => item.tolerance = numberOrZero(value), "0.001")),
      cell(input("number", item.min, value => item.min = numberOrZero(value), "0.001")),
      cell(input("number", item.max, value => item.max = numberOrZero(value), "0.001")),
      cell(checkbox(item.active, checked => item.active = checked)),
      cell(checkbox(item.isMeasured, checked => item.isMeasured = checked)),
      actionCell(index)
    );
    flowsBody.append(row);
  });
}

function renderNodes() {
  nodesList.replaceChildren();
  const nodes = collectInternalNodes();

  for (const node of nodes) {
    const label = document.createElement("label");
    label.className = "node-toggle";

    const box = document.createElement("input");
    box.type = "checkbox";
    box.checked = state.balanceNodes.includes(node);
    box.addEventListener("change", () => {
      if (box.checked) {
        state.balanceNodes.push(node);
      } else {
        state.balanceNodes = state.balanceNodes.filter(item => item !== node);
      }

      renderJson();
    });

    label.append(box, document.createTextNode(node));
    nodesList.append(label);
  }
}

function renderResults() {
  resultsBody.replaceChildren();
  const balanced = lastResult?.balancedFlows ?? state.flows;

  state.flows.forEach((source, index) => {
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
  const test = lastResult?.globalTest;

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

function renderJson() {
  jsonPreview.textContent = JSON.stringify(buildRequest(), null, 2);
}

function buildRequest() {
  return {
    flows: state.flows.map(item => ({
      id: item.id.trim(),
      from: item.from.trim(),
      to: item.to.trim(),
      value: Number(item.value),
      tolerance: Number(item.tolerance),
      min: Number(item.min),
      max: Number(item.max),
      active: Boolean(item.active),
      isMeasured: Boolean(item.isMeasured)
    })),
    balanceNodes: [...state.balanceNodes]
  };
}

function collectInternalNodes() {
  const from = new Set(state.flows.map(item => item.from.trim()).filter(Boolean));
  const to = new Set(state.flows.map(item => item.to.trim()).filter(Boolean));
  return [...new Set([...from].filter(node => to.has(node)))].sort((a, b) => a.localeCompare(b));
}

function input(type, value, onChange, step) {
  const element = document.createElement("input");
  element.type = type;
  element.value = value;

  if (step) {
    element.step = step;
  }

  element.addEventListener("input", () => {
    onChange(element.value);
    lastResult = null;
    syncNodes(false);
    renderNodes();
    renderResults();
    renderGlobalTest();
    renderJson();
  });

  return element;
}

function checkbox(value, onChange) {
  const element = document.createElement("input");
  element.type = "checkbox";
  element.checked = value;
  element.addEventListener("change", () => {
    onChange(element.checked);
    lastResult = null;
    renderResults();
    renderGlobalTest();
    renderJson();
  });
  return element;
}

function actionCell(index) {
  const td = document.createElement("td");
  td.className = "actions-cell";
  const button = document.createElement("button");
  button.type = "button";
  button.className = "danger";
  button.title = "Удалить поток";
  button.textContent = "x";
  button.addEventListener("click", () => removeFlow(index));
  td.append(button);
  return td;
}

function cell(child) {
  const td = document.createElement("td");
  td.append(child);
  return td;
}

function textCell(value, className = "") {
  const td = document.createElement("td");
  td.textContent = value;

  if (className) {
    td.className = className;
  }

  return td;
}

function numberOrZero(value) {
  const number = Number(value);
  return Number.isFinite(number) ? number : 0;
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
