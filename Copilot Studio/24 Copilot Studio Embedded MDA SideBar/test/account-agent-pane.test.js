const test = require("node:test");
const assert = require("node:assert/strict");
const vm = require("node:vm");
const fs = require("node:fs");
const path = require("node:path");

const source = fs.readFileSync(path.join(__dirname, "..", "src", "account-agent-pane.js"), "utf8");

function setup({ appId = "3a86978c-6200-f211-a2d0-000d3a80a2d2", entity = "account", navigate, existing = false } = {}) {
  const calls = [];
  let registrations = 0;
  let currentPane;
  const attributes = Object.fromEntries(["name", "telephone1", "websiteurl", "address1_line1"].map(name => {
    const attribute = { value: null, getValue() { return this.value; }, addOnChange(handler) { registrations++; this.handler = handler; } };
    return [name, attribute];
  }));
  const page = { pageType: "entityrecord", entityName: entity };
  const form = {
    getAttribute: name => attributes[name],
    data: { entity: { getEntityName: () => entity, getId: () => "", addOnPostSave() {} } }
  };
  const pane = { navigate: navigate || (async value => calls.push(value)), close: () => { currentPane = undefined; calls.push("closed"); }, select: () => calls.push("selected") };
  if (existing) currentPane = pane;
  const Xrm = {
    Utility: { getGlobalContext: () => ({ getCurrentAppProperties: async () => ({ appId }) }), getPageContext: () => ({ input: page }) },
    App: { sidePanes: { getPane: () => currentPane, createPane: async () => { currentPane = pane; calls.push("created"); return pane; } } },
    Navigation: { openErrorDialog: async value => calls.push(value.message) }
  };
  const topXrm = { Utility: { getPageContext: () => ({ input: page }) } };
  const context = { Xrm, window: { top: { Xrm: topXrm } }, console: { error() {} } };
  vm.runInNewContext(source, context);
  const execution = { getFormContext: () => form };
  return { onLoad: () => context.AccountAgentPane.onLoad(execution), openFromCommand: () => context.AccountAgentPane.openFromCommand(form), calls, context, attributes, page, execution, registrations: () => registrations, closePane: () => pane.close() };
}

test("opens one agent pane for concurrent Account form loads", async () => {
  let release;
  const gate = new Promise(resolve => { release = resolve; });
  const { onLoad, calls } = setup({ navigate: async () => gate });
  const first = onLoad();
  const second = onLoad();
  await new Promise(resolve => setImmediate(resolve));
  assert.deepEqual(calls, ["created"]);
  release();
  await Promise.all([first, second]);
});

test("publishes current unsaved Account values and rejects another page", async () => {
  const { onLoad, context, attributes, page, execution } = setup();
  await onLoad();
  const bridge = context.window.top.AccountAgentContext;
  const before = bridge.getSnapshot();
  attributes.name.value = "Unsaved account";
  attributes.name.handler(execution);
  const after = bridge.getSnapshot();
  assert.equal(after.values.name, "Unsaved account");
  assert.ok(after.revision > before.revision);
  page.pageType = "entitylist";
  assert.throws(() => bridge.getSnapshot(), /Open an Account form/);
});

test("does not add the pane to other apps or tables", async () => {
  for (const options of [{ appId: "another-app" }, { entity: "contact" }]) {
    const { onLoad, calls } = setup(options);
    await onLoad();
    assert.deepEqual(calls, []);
  }
});

test("closes a pane and reports navigation errors", async () => {
  const { onLoad, calls } = setup({ navigate: async () => { throw new Error("failed"); } });
  await onLoad();
  assert.deepEqual(calls, ["created", "closed", "Could not open the PyTorch Agent side pane."]);
});

test("command selects an existing pane without registering the form twice", async () => {
  const { onLoad, openFromCommand, calls, registrations } = setup({ existing: true });
  await onLoad();
  const count = registrations();
  await openFromCommand();
  assert.deepEqual(calls, ["selected"]);
  assert.equal(registrations(), count);
});

test("command creates and selects a closed pane", async () => {
  const { openFromCommand, calls } = setup();
  await openFromCommand();
  assert.equal(calls[0], "created");
  assert.equal(calls[1].webresourceName, "crd96_accountagent_chat.html");
  assert.equal(calls[2], "selected");
});

test("command waits for an automatic open before selecting the pane", async () => {
  let release;
  const gate = new Promise(resolve => { release = resolve; });
  const { onLoad, openFromCommand, calls } = setup({ navigate: async () => gate });
  const first = onLoad();
  const second = openFromCommand();
  await new Promise(resolve => setImmediate(resolve));
  assert.deepEqual(calls, ["created"]);
  release();
  await Promise.all([first, second]);
  assert.deepEqual(calls, ["created", "selected"]);
});

test("command does not open the pane in another app or table", async () => {
  for (const options of [{ appId: "another-app" }, { entity: "contact" }]) {
    const { openFromCommand, calls } = setup(options);
    await openFromCommand();
    assert.deepEqual(calls, []);
  }
});

test("closing the pane during navigation does not report an error", async () => {
  let rejectNavigation;
  const gate = new Promise((resolve, reject) => { rejectNavigation = reject; });
  const { onLoad, closePane, calls } = setup({ navigate: async () => gate });
  const opening = onLoad();
  await new Promise(resolve => setImmediate(resolve));
  closePane();
  rejectNavigation(new Error("Pane does not exist"));
  await opening;
  assert.deepEqual(calls, ["created", "closed"]);
});

test("command recreates a pane closed during an in-flight automatic open", async () => {
  let rejectNavigation;
  let attempt = 0;
  const gate = new Promise((resolve, reject) => { rejectNavigation = reject; });
  const { onLoad, openFromCommand, closePane, calls } = setup({
    navigate: async () => { if (++attempt === 1) await gate; }
  });
  const opening = onLoad();
  await new Promise(resolve => setImmediate(resolve));
  closePane();
  const command = openFromCommand();
  rejectNavigation(new Error("Pane does not exist"));
  await Promise.all([opening, command]);
  assert.deepEqual(calls, ["created", "closed", "created", "selected"]);
});
