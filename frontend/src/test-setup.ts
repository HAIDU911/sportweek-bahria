import '@testing-library/jest-dom/vitest';

// Node 22+ exposes a placeholder `localStorage` global (methodless unless the process was
// started with --localstorage-file) and it shadows the implementation jsdom installs.
// Replace it with a minimal in-memory Storage so browser-storage code under test behaves
// exactly as it does in a real browser.
if (typeof (globalThis as { localStorage?: Partial<Storage> }).localStorage?.getItem !== 'function') {
  const store = new Map<string, string>();
  const storage: Storage = {
    get length() { return store.size; },
    clear: () => store.clear(),
    getItem: (key: string) => (store.has(key) ? store.get(key)! : null),
    key: (index: number) => Array.from(store.keys())[index] ?? null,
    removeItem: (key: string) => { store.delete(key); },
    setItem: (key: string, value: string) => { store.set(key, String(value)); },
  };
  Object.defineProperty(globalThis, 'localStorage', { value: storage, configurable: true, writable: true });
}

// jsdom's Blob implements only the constructor surface used by DOM code and is missing the
// standard async readers (.text / .arrayBuffer) that browsers and Node provide. Polyfill them
// so APIs under test behave as they do for real.
type BlobWithReaders = Blob & { text(): Promise<string>; arrayBuffer(): Promise<ArrayBuffer> };
const blobProto = Blob.prototype as BlobWithReaders;

if (typeof blobProto.text !== 'function') {
  const read = (blob: Blob, as: 'text' | 'arrayBuffer') =>
    new Promise<never>((resolve, reject) => {
      const reader = new FileReader();
      reader.onload = () => resolve(reader.result as never);
      reader.onerror = () => reject(reader.error);
      if (as === 'text') reader.readAsText(blob);
      else reader.readAsArrayBuffer(blob);
    });

  blobProto.text = function (this: Blob) {
    return read(this, 'text') as unknown as Promise<string>;
  };
  blobProto.arrayBuffer = function (this: Blob) {
    return read(this, 'arrayBuffer') as unknown as Promise<ArrayBuffer>;
  };
}
