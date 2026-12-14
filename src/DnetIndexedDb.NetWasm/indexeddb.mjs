// The upgrade callback runs synchronously while the browser's versionchange transaction is active.
export const open = (name, version) => indexedDB.open(name, version);
export function upgrade(request, configure) {
    request.onupgradeneeded = () => configure();
    return { dispose() { request.onupgradeneeded = null; } };
}
export const abortUpgrade = request => request.transaction.abort();
export const stores = request => Array.from(request.result.objectStoreNames);
export const drop = (request, name) => request.result.deleteObjectStore(name);
export function store(request, name, keyPath, autoIncrement) {
    if (!request.result.objectStoreNames.contains(name))
        return request.result.createObjectStore(name, { keyPath: keyPath || null, autoIncrement });
    const target = request.transaction.objectStore(name);
    if ((target.keyPath ?? "") !== keyPath || target.autoIncrement !== autoIncrement)
        throw Error("Incompatible primary key for " + name);
    return target;
}
export const indexes = target => Array.from(target.indexNames);
export const dropIndex = (target, name) => target.deleteIndex(name);
export function index(target, name, unique, multiEntry) {
    if (target.indexNames.contains(name)) {
        const old = target.index(name);
        if (old.keyPath === name && old.unique === unique && old.multiEntry === multiEntry) return;
        target.deleteIndex(name);
    }
    target.createIndex(name, name, { unique, multiEntry });
}
export function ready(request) {
    return new Promise((resolve, reject) => {
        request.onerror = () => reject(request.error);
        request.onsuccess = () => {
            const db = request.result;
            db.onversionchange = () => { db.close(); db.onversionchange = null; };
            db.onclose = () => { db.onversionchange = null; };
            resolve(db);
        };
    });
}
export const active = db => db.onversionchange !== null;
export const close = db => db.close();
export function remove(name) {
    return new Promise((resolve, reject) => {
        const request = indexedDB.deleteDatabase(name);
        request.onerror = () => reject(request.error);
        request.onsuccess = () => resolve();
    });
}

export const begin = (db, name, mode) => db.transaction(name, mode).objectStore(name);
export const batch = (db, names) => db.transaction(names, "readwrite").objectStore(names[0]);
export const target = (first, name) => first.transaction.objectStore(name);
export const putObject = (target, value, key) => target.put(value, key === "" ? undefined : JSON.parse(key));
export const eraseRange = (target, lower, upper) => target.delete(IDBKeyRange.bound(JSON.parse(lower), JSON.parse(upper)));
export const abort = target => target.transaction.abort();
export const write = (target, operation, value, key) =>
    target[operation](JSON.parse(value), key === "" ? undefined : JSON.parse(key));
export const erase = (target, key) => key === "" ? target.clear() : target.delete(JSON.parse(key));
export function read(target, operation, indexName, lower, upper) {
    const source = indexName ? target.index(indexName) : target;
    const range = upper !== "" ? IDBKeyRange.bound(JSON.parse(lower), JSON.parse(upper))
        : lower !== "" ? IDBKeyRange.only(JSON.parse(lower)) : undefined;
    if (operation === "next" || operation === "prev")
        return source.openKeyCursor(null, operation);
    return source[operation](range);
}

// A request may succeed and still be rolled back by another request in the same transaction.
function complete(target, request) {
    return new Promise((resolve, reject) => {
        const tx = target.transaction;
        tx.onabort = () => reject(tx.error ?? Error("Transaction aborted"));
        tx.oncomplete = () => resolve(request?.result);
    });
}

export async function finishObject(target, request) {
    const value = await complete(target, request);
    if (value == null || typeof value !== "object") throw Error("Missing IndexedDB object");
    return value;
}

export async function finish(target, request) {
    const value = await complete(target, request);
    return JSON.stringify(value instanceof IDBCursor ? value.key : value ?? null);
}
