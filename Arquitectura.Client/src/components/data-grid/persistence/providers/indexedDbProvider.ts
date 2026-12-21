import type { GridPersistenceProvider } from '../types'

export interface IndexedDbProviderOptions {
  dbName?: string
  storeName?: string
  factory?: IDBFactory
}

function resolveFactory(factory?: IDBFactory): IDBFactory | null {
  if (factory) {
    return factory
  }

  if (typeof indexedDB !== 'undefined') {
    return indexedDB
  }

  return null
}

function openDatabase(
  factory: IDBFactory,
  dbName: string,
  storeName: string,
): Promise<IDBDatabase> {
  return new Promise((resolve, reject) => {
    const request = factory.open(dbName, 1)

    request.onupgradeneeded = () => {
      const database = request.result
      if (!database.objectStoreNames.contains(storeName)) {
        database.createObjectStore(storeName)
      }
    }
    request.onsuccess = () => resolve(request.result)
    request.onerror = () => reject(request.error ?? new Error('IndexedDB open failed'))
    request.onblocked = () => reject(new Error('IndexedDB open blocked'))
  })
}

async function runTransaction<T>(
  factory: IDBFactory | null,
  dbName: string,
  storeName: string,
  mode: IDBTransactionMode,
  action: (store: IDBObjectStore) => IDBRequest<unknown>,
): Promise<T | null> {
  if (!factory) {
    return null
  }

  const database = await openDatabase(factory, dbName, storeName)
  return new Promise<T | null>((resolve, reject) => {
    const transaction = database.transaction(storeName, mode)
    const store = transaction.objectStore(storeName)
    const request = action(store)
    let result: T | null = null

    request.onsuccess = () => {
      result = (request.result as T | null) ?? null
    }
    request.onerror = () => {
      reject(request.error ?? new Error('IndexedDB request failed'))
    }
    transaction.oncomplete = () => {
      database.close()
      resolve(result)
    }
    transaction.onerror = () => {
      database.close()
      reject(transaction.error ?? new Error('IndexedDB transaction failed'))
    }
    transaction.onabort = () => {
      database.close()
      reject(transaction.error ?? new Error('IndexedDB transaction aborted'))
    }
  })
}

export function createIndexedDbProvider<T>(
  key: string,
  options: IndexedDbProviderOptions = {},
): GridPersistenceProvider<T> {
  const dbName = options.dbName ?? 'arquitectura-datagrid'
  const storeName = options.storeName ?? 'cache'
  const resolve = () => resolveFactory(options.factory)

  return {
    async load(): Promise<T | null> {
      try {
        const value = await runTransaction<T>(
          resolve(),
          dbName,
          storeName,
          'readonly',
          (store) => store.get(key) as IDBRequest<unknown>,
        )
        return value
      } catch {
        return null
      }
    },
    async save(value: T): Promise<void> {
      try {
        await runTransaction<T>(
          resolve(),
          dbName,
          storeName,
          'readwrite',
          (store) => store.put(value, key) as IDBRequest<unknown>,
        )
      } catch {
        // IndexedDB can be unavailable (private mode/quota); keep working in memory.
      }
    },
    async remove(): Promise<void> {
      try {
        await runTransaction<T>(
          resolve(),
          dbName,
          storeName,
          'readwrite',
          (store) => store.delete(key) as IDBRequest<unknown>,
        )
      } catch {
        // Ignore unavailable storage.
      }
    },
  }
}
