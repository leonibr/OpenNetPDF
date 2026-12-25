type Store = 'documents' | 'library' | 'session' | 'versions' | 'version-scenes';
type DocumentTitle = {title: string};
export type DraftDetails = {id: string; title: string; updated: number};
export type VersionDetails = {id: string; projectId: string; name: string; updated: number};
export type Draft<Report> = {id: string; scene: Report; pageIndex: number; updated: number};
export type StoredVersion<Report> = {id: string; projectId: string; scene: Report};

const databaseName = 'folio-report-studio';
let connection: Promise<IDBDatabase> | undefined;
let openDatabase: IDBDatabase | undefined;

function database() {
  connection ??= new Promise<IDBDatabase>((resolve, reject) => {
    const request = indexedDB.open(databaseName, 2);
    request.onupgradeneeded = ({oldVersion}) => {
      if (oldVersion < 1) {
        request.result.createObjectStore('documents', {keyPath: 'id'});
        request.result.createObjectStore('library', {keyPath: 'id'});
        request.result.createObjectStore('session');
      }
      const versions = request.result.createObjectStore('versions', {keyPath: ['projectId', 'id']});
      versions.createIndex('project', 'projectId');
      request.result.createObjectStore('version-scenes', {keyPath: ['projectId', 'id']});
    };
    request.onsuccess = () => {
      const db = request.result;
      function disconnect() {
        if (openDatabase !== db) return;
        openDatabase = undefined;
        connection = undefined;
      }
      db.onversionchange = () => {
        db.close();
        disconnect();
      };
      db.onclose = disconnect;
      openDatabase = db;
      resolve(db);
    };
    request.onerror = () => { connection = undefined; reject(request.error); };
  });
  return connection;
}

async function read<Result>(store: Store, operation: (store: IDBObjectStore) => IDBRequest<Result>) {
  const db = await database();
  return new Promise<Result>((resolve, reject) => {
    const request = operation(db.transaction(store).objectStore(store));
    request.onsuccess = () => resolve(request.result);
    request.onerror = () => reject(request.error);
  });
}

export function loadDraft<Report extends DocumentTitle>(id: string) {
  return read<Draft<Report> | undefined>('documents', store => store.get(id));
}
export const listDrafts = () => read<DraftDetails[]>('library', store => store.getAll());
export const listVersions = (projectId: string) => read<VersionDetails[]>('versions', store => store.index('project').getAll(projectId));
export function loadVersion<Report extends DocumentTitle>(projectId: string, id: string) {
  return read<StoredVersion<Report> | undefined>('version-scenes', store => store.get([projectId, id]));
}

export async function activeDraft<Report extends DocumentTitle>() {
  const id = await read<string | undefined>('session', store => store.get('active'));
  return id ? loadDraft<Report>(id) : null;
}

async function write(stores: Store[], operation: (transaction: IDBTransaction) => void) {
  return writeTo(await database(), stores, operation);
}

function writeTo(db: IDBDatabase, stores: Store[], operation: (transaction: IDBTransaction) => void) {
  return new Promise<void>((resolve, reject) => {
    const transaction = db.transaction(stores, 'readwrite');
    transaction.oncomplete = () => resolve();
    transaction.onabort = () => reject(transaction.error);
    transaction.onerror = () => reject(transaction.error);
    try { operation(transaction); }
    catch (error) { transaction.abort(); reject(error); }
  });
}

export async function saveDraft<Report extends DocumentTitle>(record: Draft<Report>) {
  const db = openDatabase;
  // An open database can snapshot the live report immediately as part of put().
  // When the connection is pending, capture it before yielding instead.
  const payload = db ? record : structuredClone(record);
  const {id, scene, updated} = payload;
  const stores: Store[] = ['documents', 'library', 'session'];
  const storeDraft = (transaction: IDBTransaction) => {
    transaction.objectStore('documents').put(payload);
    transaction.objectStore('library').put({id, title: scene.title, updated});
    transaction.objectStore('session').put(id, 'active');
  };
  return db ? writeTo(db, stores, storeDraft) : write(stores, storeDraft);
}

export function saveVersion<Report extends DocumentTitle>(details: VersionDetails, scene: Report) {
  return write(['versions', 'version-scenes'], transaction => {
    const {projectId, id} = details;
    transaction.objectStore('versions').add(details);
    transaction.objectStore('version-scenes').add({projectId, id, scene});
  });
}

export function deleteVersion(projectId: string, id: string) {
  return write(['versions', 'version-scenes'], transaction => {
    transaction.objectStore('versions').delete([projectId, id]);
    transaction.objectStore('version-scenes').delete([projectId, id]);
  });
}

export function draftWrites<Report extends DocumentTitle>(onError: (record: Draft<Report>) => void) {
  let pending = Promise.resolve();
  return {
    // Start each transaction immediately. IndexedDB orders transactions on overlapping stores.
    enqueue(record: Draft<Report>) {
      const saved = saveDraft(record).catch(() => onError(record));
      pending = Promise.all([pending, saved]).then(() => undefined);
    },
    settled() { return pending; }
  };
}
