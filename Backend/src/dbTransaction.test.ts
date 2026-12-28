import { after, test } from "node:test";
import assert from "node:assert/strict";
import Database from "better-sqlite3";
import { openTestDb } from "./testDb.js";

const { db, sqlite } = await openTestDb();
sqlite.exec("create table lock_test (n integer not null); insert into lock_test values (0)");
// The other writing thread. It does not wait here, or the test would hang: both connections live in the same thread.
const other = new Database(process.env.DATABASE_PATH!, { timeout: 0 });
after(() => {
  other.close();
  sqlite.close();
});

/** The other thread tries to write after our transaction has read and before it writes. */
const readOtherWriteThenWrite = (): void => {
  sqlite.prepare("select n from lock_test").get();
  try {
    other.prepare("update lock_test set n = n + 100").run();
  } catch (err) {
    assert.equal((err as { code: string }).code, "SQLITE_BUSY"); // it has to wait for us
  }
  sqlite.prepare("update lock_test set n = n + 1").run();
};
const value = (): number => (sqlite.prepare("select n from lock_test").get() as { n: number }).n;

test("a transaction that reads first and writes later does not fail when another thread writes in between", () => {
  sqlite.transaction(readOtherWriteThenWrite)();
  assert.equal(value(), 1);
  db.transaction(readOtherWriteThenWrite);
  assert.equal(value(), 2);
});

test("a transaction inside a transaction still works, passes its arguments and is undone on an error", () => {
  const add = sqlite.transaction((n: number) => {
    sqlite.prepare("update lock_test set n = n + ?").run(n);
    return n;
  });
  const before = value();
  assert.equal(sqlite.transaction(() => add(5))(), 5);
  assert.equal(value(), before + 5);
  assert.throws(() => sqlite.transaction(() => {
    add(7);
    throw new Error("stop");
  })(), /stop/);
  assert.equal(value(), before + 5);
});
