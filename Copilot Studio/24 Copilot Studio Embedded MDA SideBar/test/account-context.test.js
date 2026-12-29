const test = require("node:test");
const assert = require("node:assert/strict");
const { getAccountContext, formatMessage } = require("../src/account-context");

test("merges unsaved fields with every page of saved addresses", async () => {
  const snapshot = {
    instance: {}, revision: 1, id: "123",
    values: { name: "Current", telephone1: "111", websiteurl: "https://example.test", address1_line1: "Changed street" }
  };
  const queries = [];
  const api = {
    async retrieveMultipleRecords(entity, query) {
      queries.push(query);
      return queries.length === 1
        ? { entities: [{ addressnumber: 1, line1: "Old street", city: "City" }], nextLink: "https://example.test/customeraddresses?$skiptoken=next" }
        : { entities: [{ addressnumber: 3, line1: "Other street" }] };
    }
  };
  const result = await getAccountContext({ getSnapshot: () => snapshot }, api);
  assert.equal(result.details.addresses[0].line1, "Changed street");
  assert.equal(result.details.addresses[0].city, "City");
  assert.equal(result.details.addresses[1].line1, "Other street");
  assert.equal(queries[1], "?$skiptoken=next");
  assert.match(formatMessage("Where?", result.details), /Changed street/);
});

test("supports a new unsaved Account without querying Dataverse", async () => {
  const snapshot = { instance: {}, revision: 1, id: "", values: { name: "New", address1_city: "Paris" } };
  const result = await getAccountContext({ getSnapshot: () => snapshot }, {});
  assert.equal(result.details.id, null);
  assert.equal(result.details.name, "New");
  assert.equal(result.details.addresses[0].city, "Paris");
});

test("refuses to send context when the Account changes during retrieval", async () => {
  const first = { instance: {}, revision: 1, id: "123", values: { name: "A", telephone1: null, websiteurl: null } };
  let reads = 0;
  const bridge = { getSnapshot: () => ++reads === 1 ? first : { ...first, revision: 2 } };
  const api = { retrieveMultipleRecords: async () => ({ entities: [] }) };
  await assert.rejects(getAccountContext(bridge, api), /Account changed/);
});

test("retrieves selected Account fields absent from the form", async () => {
  const snapshot = { instance: {}, revision: 1, id: "123", values: { name: "Current" } };
  const api = {
    async retrieveRecord(entity, id, query) {
      assert.equal(query, "?$select=telephone1,websiteurl");
      return { telephone1: "222", websiteurl: "https://example.test" };
    },
    retrieveMultipleRecords: async () => ({ entities: [] })
  };
  const result = await getAccountContext({ getSnapshot: () => snapshot }, api);
  assert.equal(result.details.phone, "222");
});
