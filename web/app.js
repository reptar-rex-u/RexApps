const rexGrid = document.querySelector("#rexapps-panel");
const recommendsGrid = document.querySelector("#recommends-panel");
const gamingGrid = document.querySelector("#gaming-panel");
const statusLine = document.querySelector("#status-line");
const overall = document.querySelector("#overall-status");
const statusDot = document.querySelector("#status-dot");
const installedOnly = document.querySelector("#installed-only");
const confirmDialog = document.querySelector("#confirm");
const confirmCopy = document.querySelector("#confirm-copy");
const confirmGo = document.querySelector("#confirm-go");
const confirmTitle = document.querySelector("#confirm-title");
const hubButton = document.querySelector("#hub-update");

const labels = {
  install: "Install",
  update: "Update",
  switch: "Switch to Private",
  current: "Up to date",
  self: "Updates itself",
  notify: "Update available",
  unknown: "Unavailable"
};

if (!("switch" in HTMLInputElement.prototype)) {
  installedOnly.setAttribute("role", "switch");
  const sync = () => installedOnly.setAttribute("aria-checked", installedOnly.checked ? "true" : "false");
  installedOnly.addEventListener("change", sync);
  sync();
}

let apps = [];
let polling = false;
let pendingApp = null;
let pendingHub = false;
let hub = null;

function el(tag, className, text) {
  const node = document.createElement(tag);
  if (className) node.className = className;
  if (text != null) node.textContent = text;
  return node;
}

function pill(text, kind) {
  return el("span", `pill ${kind}`, text);
}

function editionLabel(app) {
  if (!app.installed) return "Not installed";
  if (app.installedEdition === "private" || app.installedEdition === "friends" || app.installedEdition === "personal") return "Private";
  if (app.installedEdition === "public" || app.installedEdition === "standard") return "Public";
  return "Installed";
}

function buttonLabel(app) {
  if (app.job?.phase === "downloading") return `Downloading ${app.job.percent}%`;
  if (app.job?.phase === "installing") return "Installing";
  return labels[app.action] || "Update";
}

function card(app) {
  const article = el("article", "app-card");
  article.dataset.installed = app.installed ? "yes" : "no";
  const head = el("div", "card-head");
  const titles = el("div");
  titles.append(el("h3", "", app.name));
  if (app.icon) {
    const icon = document.createElement("img");
    icon.src = app.icon;
    icon.width = 56;
    icon.height = 56;
    icon.alt = "";
    head.append(icon);
  }
  head.append(titles);
  if (app.id === "dolphin") {
    const find = el("button", "find");
    find.type = "button";
    find.dataset.find = app.id;
    find.setAttribute("aria-label", "Find Dolphin.exe");
    head.append(find);
  }

  const versions = el("div", "versions");
  const installedText = app.installed
    ? `${editionLabel(app)} ${app.installedVersion}`.trim()
    : "Not installed";
  const installedKind = !app.installed ? "off" : (app.installedEdition === "public" || app.installedEdition === "standard") ? "wait" : "on";
  versions.append(pill(installedText, installedKind));
  if (app.updatesItself && app.installed) {
    if (app.action === "notify" && app.availableVersion) versions.append(pill(`Available ${app.availableVersion}`, "wait"));
    versions.append(pill("Updates itself", "on"));
  }
  else if (app.availableVersion) versions.append(pill(`Available ${app.availableVersion}${app.sizeLabel ? ` · ${app.sizeLabel}` : ""}`, "on"));
  else if (app.updatesItself && !app.feedError) versions.append(pill(app.sizeLabel ? `Installer · ${app.sizeLabel}` : "Ready to install", "on"));
  else versions.append(pill(app.feedError || "Feed unavailable", "off"));

  article.append(head, versions);
  const busy = app.job?.phase === "downloading" || app.job?.phase === "installing";
  if (busy) {
    const progress = document.createElement("progress");
    progress.className = "progress";
    progress.max = 100;
    if (app.job.phase === "downloading") progress.value = app.job.percent;
    progress.textContent = buttonLabel(app);
    article.append(progress);
  }
  const actions = el("div", "card-actions");
  const button = el("button", "", buttonLabel(app));
  button.type = "button";
  button.dataset.apply = app.id;
  button.disabled = busy || app.action === "current" || app.action === "unknown" || app.action === "self" || app.action === "notify";
  actions.append(button);
  article.append(actions);
  return article;
}

function fill(grid, items) {
  grid.replaceChildren();
  items.forEach((app) => grid.append(card(app)));
}

function render() {
  const shown = apps.filter((app) => !installedOnly.checked || app.installed);
  fill(rexGrid, shown.filter((app) => app.section === "rexapps"));
  fill(recommendsGrid, shown.filter((app) => app.section === "recommends"));
  fill(gamingGrid, shown.filter((app) => app.section === "gaming"));
}

function setHub(next) {
  hub = next || null;
  const show = hub && hub.action === "update";
  hubButton.hidden = !show;
  if (!show) return;
  hubButton.textContent = `Update ${hub.availableVersion}`;
  const busy = hub.job?.phase === "downloading" || hub.job?.phase === "installing";
  hubButton.disabled = busy;
}

function setOverall() {
  if (hub?.job && hub.job.phase !== "idle" && hub.job.message) {
    overall.textContent = hub.job.message;
    statusDot.className = hub.job.phase === "error" ? "status-dot warn" : "status-dot";
    statusLine.textContent = hub.job.message;
    return;
  }
  const busy = apps.find((app) => app.job && app.job.phase !== "idle" && app.job.message);
  if (busy) {
    overall.textContent = busy.job.message;
    statusDot.className = busy.job.phase === "error" ? "status-dot warn" : "status-dot";
    statusLine.textContent = busy.job.message;
    return;
  }
  overall.textContent = "Ready";
  statusDot.className = "status-dot";
  statusLine.textContent = "";
}

async function load(refresh, quiet) {
  const res = await fetch(refresh ? "/api/catalog?refresh=1" : "/api/catalog");
  const data = await res.json();
  apps = data.apps || [];
  setHub(data.hub);
  render();
  setOverall();
}

function confirmText(app) {
  const size = app.sizeLabel ? ` (${app.sizeLabel})` : "";
  if (app.updatesItself && app.action === "install") {
    return `Install ${app.name}${size}. After that, it updates itself.`;
  }
  if (app.action === "install") {
    return `Download ${app.name} ${app.availableVersion}${size} from its update server and install it for this Windows user.`;
  }
  if (app.action === "switch") {
    return `Replace ${app.name} ${editionLabel(app)} ${app.installedVersion} with Private ${app.availableVersion}${size}. It will close first.`;
  }
  return `Download ${app.name} ${app.availableVersion}${size} and replace ${app.installedVersion}. It will close first.`;
}

document.querySelector(".shell").addEventListener("click", async (event) => {
  if (event.target.closest("#hub-update")) {
    pendingApp = null;
    pendingHub = true;
    confirmTitle.textContent = "Update RexApps?";
    confirmCopy.textContent = `Download the RexApps ${hub.availableVersion} setup${hub.sizeLabel ? ` (${hub.sizeLabel})` : ""} and install it. Your keys and the saved Dolphin location stay. RexApps will restart.`;
    confirmGo.textContent = "Update";
    confirmDialog.returnValue = "";
    confirmDialog.showModal();
    return;
  }
  const find = event.target.closest("[data-find]");
  if (find) {
    statusLine.textContent = "Choose Dolphin.exe.";
    const res = await fetch("/api/apps/dolphin/find", { method: "POST", headers: { "x-rexapps": "1" } });
    const data = await res.json().catch(() => ({}));
    statusLine.textContent = data.ok ? "" : "Dolphin was not selected.";
    await load(true);
    return;
  }
  const button = event.target.closest("[data-apply]");
  if (!button || button.disabled) return;
  pendingApp = apps.find((item) => item.id === button.dataset.apply);
  const app = pendingApp;
  if (!app) return;
  confirmTitle.textContent = app.action === "install" ? `Install ${app.name}?` : app.action === "switch" ? `Switch ${app.name} to Private?` : `Update ${app.name}?`;
  confirmCopy.textContent = confirmText(app);
  confirmGo.textContent = labels[app.action] || "Update";
  confirmDialog.returnValue = "";
  confirmDialog.showModal();
});

confirmDialog.addEventListener("close", async () => {
  const choice = confirmDialog.returnValue;
  confirmDialog.returnValue = "";
  if (pendingHub) {
    pendingHub = false;
    if (choice !== "go") return;
    statusLine.textContent = "Downloading…";
    const res = await fetch("/api/hub/apply", {
      method: "POST",
      headers: { "content-type": "application/json", "x-rexapps": "1" },
      body: "{}"
    });
    const data = await res.json().catch(() => ({}));
    if (!res.ok) {
      statusLine.textContent = data.error || "RexApps could not be updated.";
      await load(true, true);
      return;
    }
    poll();
    return;
  }
  const app = pendingApp;
  pendingApp = null;
  if (!app) return;
  if (choice !== "go") return;
  statusLine.textContent = "Downloading…";
  const res = await fetch(`/api/apps/${app.id}/apply`, {
    method: "POST",
    headers: { "content-type": "application/json", "x-rexapps": "1" },
    body: "{}"
  });
  const data = await res.json().catch(() => ({}));
  if (!res.ok) {
    statusLine.textContent = data.error || "RexDesk could not be installed.";
    await load(true, true);
    return;
  }
  poll();
});

async function poll() {
  if (polling) return;
  polling = true;
  try {
    try {
      await load(false, true);
    } catch {
      setTimeout(() => location.reload(), 1500);
      return;
    }
    if (hub?.job?.phase === "ready") {
      setTimeout(() => location.reload(), 1500);
      return;
    }
    const active = apps.some((item) => item.job?.phase === "downloading" || item.job?.phase === "installing") || hub?.job?.phase === "downloading" || hub?.job?.phase === "installing";
    if (active) {
      polling = false;
      setTimeout(poll, 700);
      return;
    }
  } finally {
    polling = false;
  }
}

function bindSection(button) {
  const panel = document.getElementById(button.getAttribute("aria-controls"));
  const setOpen = (open) => {
    panel.hidden = open ? false : "until-found";
    button.setAttribute("aria-expanded", open ? "true" : "false");
  };
  button.addEventListener("click", () => setOpen(button.getAttribute("aria-expanded") !== "true"));
  panel.addEventListener("beforematch", () => setOpen(true));
}

document.querySelectorAll(".section-toggle").forEach(bindSection);
installedOnly.addEventListener("change", render);
document.querySelector("#refresh").addEventListener("click", () => load(true));
load(true);
