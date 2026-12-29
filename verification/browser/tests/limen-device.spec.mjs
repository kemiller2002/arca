// A full browser store and clearing the device, across real tabs (Limen
// LCP-070, LCP-086, LCP-087). A queue that stays behind in IndexedDB when it
// cannot be written is reported with its count, and clearing never deletes a
// change nobody was told about, whatever another tab does in between.
import { expect, test } from "@playwright/test";

const DATABASE = "chrona/arca-queue";
const KEY = "arca.queue.chrona";

// While `window.arcaFull` is set, a write to the queue database fails at the
// commit as a full browser store does.
const fullStorage = () => {
  const put = IDBObjectStore.prototype.put;
  IDBObjectStore.prototype.put = function (...args) {
    const request = put.apply(this, args);
    const transaction = this.transaction;
    if (window.arcaFull && transaction.db.name.endsWith("arca-queue")) {
      Object.defineProperty(transaction, "error", { get: () => new DOMException("full", "QuotaExceededError") });
      request.addEventListener("success", () => transaction.abort());
    }
    return request;
  };
};

async function openTab(context, { full = false } = {}) {
  const page = await context.newPage();
  const errors = [];
  page.on("pageerror", (error) => errors.push(error.message));
  await page.addInitScript(fullStorage);
  if (full) await page.addInitScript(() => { window.arcaFull = true; });
  await page.goto("/web/limen-queue.html");
  await expect(page.locator("html")).toHaveAttribute("data-kernel", "running", { timeout: 60_000 });
  await expect(page.locator("html")).toHaveAttribute("data-capabilities", /limen\.store/);
  return { page, errors };
}

async function press(page, name, expected) {
  await page.getByRole("button", { name, exact: true }).click();
  if (expected !== undefined) await expect(page.locator("#last")).toHaveText(expected);
}

const enqueueAndSave = async (page, button = "Enqueue") => {
  await press(page, button, /^enqueued /);
  await press(page, "Save", "saved");
};

// The stored queue's keys, read straight from the browser; null without one.
const storedKeys = (page) =>
  page.evaluate(
    ([database, key]) =>
      new Promise((resolve, reject) => {
        const open = indexedDB.open(database);
        open.onerror = () => reject(open.error);
        open.onsuccess = () => {
          const db = open.result;
          const get = db.transaction("queues", "readonly").objectStore("queues").get(key);
          get.onerror = () => reject(get.error);
          get.onsuccess = () => {
            db.close();
            const queue = get.result?.queue;
            resolve(queue ? JSON.parse(queue).entries.map((entry) => entry.operation.idempotencyKey) : null);
          };
        };
      }),
    [DATABASE, KEY]
  );

const plantText = (page, text) =>
  page.evaluate(
    ([database, key, queue]) =>
      new Promise((resolve, reject) => {
        const open = indexedDB.open(database);
        open.onerror = () => reject(open.error);
        open.onsuccess = () => {
          const db = open.result;
          const transaction = db.transaction("queues", "readwrite");
          const store = transaction.objectStore("queues");
          const get = store.get(key);
          get.onsuccess = () => store.put({ ...get.result, queue });
          transaction.oncomplete = () => { db.close(); resolve(); };
          transaction.onerror = () => reject(transaction.error);
        };
      }),
    [DATABASE, KEY, text]
  );

// Another tab's lock is released a moment after it closes.
const ownInAnyStore = (page) =>
  expect(async () => {
    await press(page, "Own in any store");
    await expect(page.locator("#ownership")).toHaveText("owned", { timeout: 1_000 });
  }).toPass({ timeout: 30_000 });

// Plants with room for this one write.
async function plantDamaged(page, text) {
  await page.evaluate(() => { window.arcaFull = false; });
  await plantText(page, text);
  await page.evaluate(() => { window.arcaFull = true; });
}

// Holds back the reply that would change the queue database, once.
const holdTheClear = (page) =>
  page.evaluate(() => {
    let armed = true;
    window.arcaHold = (reply) => {
      const effects = JSON.stringify(reply.effects ?? []);
      if (!armed || !/putIf|deleteDatabase/.test(effects)) return undefined;
      armed = false;
      return new Promise((resolve) => {
        window.arcaRelease = resolve;
        document.documentElement.dataset.held = "yes";
      });
    };
  });

const held = (page) => expect(page.locator("html")).toHaveAttribute("data-held", "yes");
const release = (page) => page.evaluate(() => window.arcaRelease());

test("with storage full, a tab says how many changes IndexedDB still holds, and opens them once there is room", async ({ browser }) => {
  const context = await browser.newContext();
  const a = await openTab(context);
  await press(a.page, "Own", "loaded");
  await enqueueAndSave(a.page);
  await enqueueAndSave(a.page);
  const kept = await storedKeys(a.page);
  await a.page.close();

  const b = await openTab(context, { full: true });
  await ownInAnyStore(b.page);
  await expect(b.page.locator("#mode")).toHaveText("localstorage");
  await expect(b.page.locator("#notices")).toHaveText("indexeddb holds 2");
  await expect(b.page.locator("#entries")).toHaveText("0");
  expect(await storedKeys(b.page)).toEqual(kept);
  await b.page.close();

  const d = await openTab(context);
  await ownInAnyStore(d.page);
  await expect(d.page.locator("#mode")).toHaveText("indexeddb");
  await expect(d.page.locator("#keys")).toHaveText(kept.join(","));
  await expect(d.page.locator("#notices")).toHaveText("");
  await d.page.close();

  // A damaged queue is unknown, never none.
  const c = await openTab(context, { full: true });
  await plantDamaged(c.page, "not a queue");
  await ownInAnyStore(c.page);
  await expect(c.page.locator("#notices")).toHaveText("indexeddb holds unknown");
  expect([...a.errors, ...b.errors, ...c.errors, ...d.errors]).toEqual([]);
  await context.close();
});

test("with storage full, the read cache gives up its space and the queue opens in IndexedDB", async ({ browser }) => {
  const context = await browser.newContext();
  const a = await openTab(context);
  await press(a.page, "Own", "loaded");
  await enqueueAndSave(a.page);
  await press(a.page, "Cache one partition", "cached");
  const kept = await storedKeys(a.page);
  await a.page.close();

  const b = await openTab(context, { full: true });
  // Room comes back when the cache's records are deleted.
  await b.page.evaluate(() => {
    const remove = IDBObjectStore.prototype.delete;
    const clear = IDBObjectStore.prototype.clear;
    const freed = (store) => { if (store.transaction.db.name.endsWith("arca-cache")) window.arcaFull = false; };
    IDBObjectStore.prototype.delete = function (...args) { freed(this); return remove.apply(this, args); };
    IDBObjectStore.prototype.clear = function (...args) { freed(this); return clear.apply(this, args); };
  });
  await ownInAnyStore(b.page);
  await expect(b.page.locator("#mode")).toHaveText("indexeddb");
  await expect(b.page.locator("#notices")).toHaveText("");
  await expect(b.page.locator("#keys")).toHaveText(kept.join(","));
  expect([...a.errors, ...b.errors]).toEqual([]);
  await context.close();
});

test("clearing refuses with the count, deletes exactly what was told, and the other tab cannot bring it back", async ({ browser }) => {
  const context = await browser.newContext();
  const a = await openTab(context);
  const b = await openTab(context);
  await press(a.page, "Own", "loaded");
  await enqueueAndSave(a.page);
  await enqueueAndSave(a.page);

  await press(b.page, "Clear this device", "refused waiting 2");
  await expect(b.page.locator("#device")).toHaveText(`${KEY}: browser 2`);
  expect(await storedKeys(b.page)).toHaveLength(2);

  // The first tab goes on; what was told is no longer what is there.
  await enqueueAndSave(a.page);
  await press(b.page, "Delete these too", "refused changed 3");
  expect(await storedKeys(b.page)).toHaveLength(3);

  await press(b.page, "Delete these too", "cleared 3, cache deleted");
  expect(await storedKeys(b.page)).toBeNull();

  await press(a.page, "Enqueue", /^enqueued /);
  await press(a.page, "Save", "save unavailable");
  await expect(a.page.locator("#ownership")).toHaveText("fenced");
  expect(await storedKeys(b.page)).toBeNull();
  expect([...a.errors, ...b.errors]).toEqual([]);
  await context.close();
});

test("a change saved in another tab between the look and the deletion is kept", async ({ browser }) => {
  const context = await browser.newContext();
  const a = await openTab(context);
  const b = await openTab(context);
  await press(a.page, "Own", "loaded");

  // Nothing waits when b looks; a saves before b's deletion reaches the browser.
  await holdTheClear(b.page);
  await press(b.page, "Clear this device");
  await held(b.page);
  await enqueueAndSave(a.page);
  await release(b.page);
  await expect(b.page.locator("#last")).toHaveText("refused waiting 1");
  expect(await storedKeys(b.page)).toEqual([await a.page.locator("#keys").textContent()]);

  // The same with a confirmed count.
  await b.page.evaluate(() => { delete document.documentElement.dataset.held; });
  await holdTheClear(b.page);
  await press(b.page, "Delete these too");
  await held(b.page);
  await enqueueAndSave(a.page);
  await release(b.page);
  await expect(b.page.locator("#last")).toHaveText("refused changed 2");
  expect(await storedKeys(b.page)).toHaveLength(2);
  // The first tab was not disturbed.
  await enqueueAndSave(a.page);
  expect([...a.errors, ...b.errors]).toEqual([]);
  await context.close();
});

test("another account's changes, and a queue that cannot be read, are never deleted", async ({ browser }) => {
  const context = await browser.newContext();
  const a = await openTab(context);
  const b = await openTab(context);
  await press(a.page, "Own", "loaded");
  await enqueueAndSave(a.page);
  await enqueueAndSave(a.page, "Enqueue for another account");

  await press(b.page, "Clear this device", "refused waiting 2");
  await expect(b.page.locator("#device")).toHaveText(`${KEY}: browser 1, subject:github:2002 1`);
  await press(b.page, "Delete these too", "refused other accounts 2");
  expect(await storedKeys(b.page)).toHaveLength(2);

  await plantText(b.page, "not a queue");
  await press(b.page, "Clear this device", "refused unreadable 0");
  await expect(b.page.locator("#device")).toHaveText(`${KEY}: unreadable`);
  await press(b.page, "Delete everyone's", "refused unreadable 0");
  expect([...a.errors, ...b.errors]).toEqual([]);
  await context.close();
});

test("queues too large for one transaction are cleared together", async ({ browser }) => {
  const context = await browser.newContext();
  const a = await openTab(context);
  await press(a.page, "Own", "loaded");
  await enqueueAndSave(a.page);
  // Eleven more queues of 900,000 characters: over the pack's 8 MiB.
  const store = (page, act) =>
    page.evaluate(
      ([database, key, action]) =>
        new Promise((resolve, reject) => {
          const open = indexedDB.open(database);
          open.onerror = () => reject(open.error);
          open.onsuccess = () => {
            const db = open.result;
            const transaction = db.transaction("queues", "readwrite");
            const queues = transaction.objectStore("queues");
            const all = queues.getAll();
            all.onsuccess = () => {
              if (action !== "plant") return;
              const record = all.result.find((item) => item.namespace === key);
              const queue = JSON.parse(record.queue);
              queue.entries[0].operation.changes[0].content = "x".repeat(900_000);
              for (let n = 1; n <= 11; n++) queues.put({ ...record, namespace: `${key}.org${n}`, queue: JSON.stringify(queue) });
            };
            transaction.oncomplete = () => { db.close(); resolve(all.result.filter((item) => item.queue).length); };
            transaction.onerror = () => reject(transaction.error);
          };
        }),
      [DATABASE, KEY, act]
    );
  await store(a.page, "plant");
  expect(await store(a.page, "count")).toBe(12);

  const b = await openTab(context);
  await press(b.page, "Clear this device", "refused waiting 12");
  await press(b.page, "Delete these too", "cleared 12, cache deleted");
  expect(await store(b.page, "count")).toBe(0);
  expect([...a.errors, ...b.errors]).toEqual([]);
  await context.close();
});

test("a device erased on purpose is not reported as lost by the browser", async ({ browser }) => {
  const context = await browser.newContext();
  const a = await openTab(context);
  await press(a.page, "Own", "loaded");
  await enqueueAndSave(a.page);
  await press(a.page, "Erase without looking", "erased");
  await a.page.close();

  const b = await openTab(context);
  await ownInAnyStore(b.page);
  await expect(b.page.locator("#mode")).toHaveText("indexeddb");
  await expect(b.page.locator("#entries")).toHaveText("0");
  await expect(b.page.locator("#notices")).toHaveText("");
  expect([...a.errors, ...b.errors]).toEqual([]);
  await context.close();
});

test("saves and clears racing in two tabs never lose an acknowledged change", async ({ browser }) => {
  const context = await browser.newContext();
  const a = await openTab(context);
  const b = await openTab(context);
  const seen = new Set();
  await press(a.page, "Own", "loaded");
  for (let round = 0; round < 8; round++) {
    await press(a.page, "Enqueue", /^enqueued /);
    const key = (await a.page.locator("#last").textContent()).replace("enqueued ", "");
    const button = (page, name) => page.getByRole("button", { name, exact: true }).evaluate((node) => node.click());
    await Promise.all(round % 2 ? [button(a.page, "Save"), button(b.page, "Clear this device")] : [button(b.page, "Clear this device"), button(a.page, "Save")]);
    await expect(a.page.locator("#last")).toHaveText("saved");
    await expect(b.page.locator("#last")).toHaveText(/^(refused waiting \d+|cleared 0, cache deleted)$/);
    expect(await storedKeys(b.page)).toContain(key);
    seen.add((await b.page.locator("#last").textContent()).split(" ")[0]);
    // Start the next round with an empty queue; the owner opens it again.
    await press(b.page, "Clear this device", /^refused waiting/);
    await press(b.page, "Delete these too", /^cleared 1/);
    await press(a.page, "Use this tab instead", "loaded");
    await expect(a.page.locator("#entries")).toHaveText("0");
  }
  console.log(`races answered: ${[...seen].join(", ")}`);
  expect([...a.errors, ...b.errors]).toEqual([]);
  await context.close();
});
