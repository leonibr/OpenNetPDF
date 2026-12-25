import {afterNextRender, ChangeDetectorRef, Component, computed, ElementRef, inject, Injector, signal, viewChild} from '@angular/core';
import {FolioIcon} from './icon';

import type {
  NamedValue as ValueFields, TemplateInput as Input, TemplateMode as Mode,
  TemplateTable as Table
} from '../frontend-runtime/template-data';
import type {EditableProject as Report} from '../frontend-runtime/project-state';
import type {TemplateDataConnection as Connection, TrialCheck} from '../frontend-runtime/template-data-session';
import type {ImageKeys} from '../frontend-runtime/template-images';
import type {Table as EditableTable} from '../frontend-runtime/table-model';
import type {TemplateEdit as Edit, TemplatePlacement as Placement} from '../frontend-runtime/template-project';

type NamedValue = ValueFields & {id: string};
type FileCheck = {index: number; file: File; check?: TrialCheck; error?: string};
type DataEngine = typeof import('../frontend-runtime/template-data');

@Component({
  selector: 'folio-template-data',
  imports: [FolioIcon],
  templateUrl: './template-data.html',
  host: {class: 'angular-layout', '(folio-template-open)': 'open($event)'}
})
export class TemplateData {
  readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('dialog');
  private readonly injector = inject(Injector);
  private readonly changeDetector = inject(ChangeDetectorRef);
  private readonly groupName = viewChild<ElementRef<HTMLInputElement>>('groupName');
  private readonly newGroupButton = viewChild<ElementRef<HTMLButtonElement>>('newGroupButton');
  protected readonly connection = signal<Connection | null>(null);
  protected readonly inputs = signal<Input[]>([]);
  protected readonly json = signal('');
  private lastSample = '';
  private resumeReport: Report | null = null;
  protected readonly status = signal('');
  protected readonly selected = signal('');
  protected readonly busy = signal(false);
  protected readonly imageKeys = signal<ImageKeys>({});
  protected readonly checkingFiles = signal(false);
  private stopChecks = false;
  private readonly checkedFiles = signal<{
    definitions: Input[]; imageKeys: ImageKeys; files: FileCheck[];
  } | null>(null);
  protected readonly fileChecks = computed(() => {
    const result = this.checkedFiles();
    return result && result.definitions === this.inputs() && result.imageKeys === this.imageKeys() ? result.files : [];
  });
  protected readonly hasReadyFiles = computed(() => this.fileChecks().some(({check}) => check && !check.issues));
  protected readonly imageFrames = computed(() => {
    const report = this.report();
    return report ? this.engine()?.templatePhotoFrames(report) ?? [] : [];
  });
  protected readonly slots = computed(() => [...new Set(this.imageFrames()
    .map(({entry}) => this.imageKey(entry)).filter(Boolean))]);
  protected readonly colorInputs = computed(() => Object.entries(this.connection()?.scene.templateColorInputs ?? {})
    .map(([source, key]) => ({source, key})));
  protected readonly hasInputs = computed(() => this.inputs().length > 0 || this.slots().length > 0 || this.colorInputs().length > 0);
  private readonly newTables = signal<Record<string, EditableTable>>({});
  protected readonly namedGroup = signal('');
  protected readonly namedValues = signal<NamedValue[]>([]);
  protected readonly engine = signal<DataEngine | null>(null);
  protected readonly report = computed(() => {
    const connection = this.connection();
    return connection && {...connection.scene, tables: {...connection.scene.tables, ...this.newTables()}};
  });
  protected readonly sources = computed(() => {
    const used = new Set(this.inputs().map(input => input.tableId));
    return Object.entries(this.connection()?.scene.tables ?? {}).filter(([id]) => !used.has(id));
  });

  async open(event: Event) {
    const dialog = this.dialog().nativeElement;
    if (dialog.open) return;
    const connection = (event as CustomEvent<Connection>).detail;
    const resume = this.resumeReport === connection.scene;
    this.resumeReport = null;
    this.connection.set(connection);
    this.checkedFiles.set(null);
    if (!resume) {
      this.newTables.set({});
      this.imageKeys.set({});
      this.namedGroup.set('');
      this.namedValues.set([]);
      this.inputs.set(structuredClone(connection.scene.templateInputs ?? []));
      this.selected.set(this.sources()[0]?.[0] ?? '');
      this.lastSample = '';
      this.json.set('');
    }
    this.status.set('');
    if (!resume && this.engine() && this.hasInputs()) this.sample();
    this.changeDetector.detectChanges();
    dialog.showModal();
    if (this.engine()) return;
    try {
      const engineUrl = '/template-data.js';
      this.engine.set(await import(engineUrl) as DataEngine);
      if (dialog.open && this.connection() === connection && this.hasInputs()) this.sample();
    } catch (error) { this.fail(error); }
  }

  protected locateInputUse(id: number) {
    const connection = this.connection();
    if (!connection || this.busy()) return;
    try {
      connection.locate(id);
      this.resumeReport = connection.scene;
      this.close();
    } catch (error) { this.fail(error); }
  }

  protected imageKey(entry: {id: string; templateImage?: string}) {
    return this.imageKeys()[entry.id] ?? entry.templateImage ?? '';
  }

  protected updateImageKey(id: string, value: string) {
    this.imageKeys.update(keys => ({...keys, [id]: value.trim()}));
  }

  protected async loadImage(key: string, event: Event) {
    const input = event.currentTarget as HTMLInputElement;
    const file = input.files?.[0], report = this.report(), engine = this.engine();
    input.value = '';
    if (!file || !report || !engine || this.busy()) return;
    this.busy.set(true);
    this.status.set('Preparing image…');
    try {
      const {sample} = engine.describeTemplateData(report, this.inputs(), this.imageKeys());
      const json = this.json().trim() ? JSON.parse(this.json()) : sample;
      if (!json || typeof json !== 'object' || Array.isArray(json)) throw Error('Template data must be an object.');
      const photo = await engine.readTemplatePhoto(file);
      json.images = Object.fromEntries(Object.entries(sample.images ?? {}).map(([name, value]) =>
        [name, name === key ? photo : json.images?.[name] ?? value]));
      this.json.set(JSON.stringify(json, null, 2));
      this.status.set('Image loaded. Apply the data to update its frames.');
    } catch (error) { this.fail(error); }
    finally { this.busy.set(false); }
  }

  protected value(event: Event) { return (event.target as HTMLInputElement).value; }

  protected columnName(input: Input, id: string) {
    return this.report()?.tables[input.tableId]?.columns.find(column => column.id === id)?.label ?? 'Removed column';
  }

  protected needsRefresh(input: Input, table: Table) {
    const columns = this.engine()?.inputColumns(table, input.mode) ?? [];
    return columns.length !== input.columns.length || columns.some(column => !input.columns.some(mapping => mapping.id === column.id));
  }

  protected add() {
    const tableId = this.selected() || this.sources()[0]?.[0];
    if (!tableId || !this.engine()) return;
    const table = this.connection()?.scene.tables[tableId];
    if (!table) return;
    const key = this.keyFor(table.name, 'input', new Set(this.inputs().map(input => input.key)));
    const input = this.remap({tableId, key, mode: 'dataset', columns: []}, table);
    this.inputs.update(entries => [...entries, input]);
    this.selected.set(this.sources()[0]?.[0] ?? '');
  }

  protected startNamedGroup() {
    this.namedGroup.set('');
    this.addNamedValue();
    afterNextRender(() => this.groupName()?.nativeElement.focus(), {injector: this.injector});
  }

  protected addNamedValue() {
    this.namedValues.update(values => [...values, {id: crypto.randomUUID(), label: '', sample: ''}]);
  }

  protected updateNamedValue(id: string, field: 'label' | 'sample', value: string) {
    this.namedValues.update(values => values.map(entry => entry.id === id ? {...entry, [field]: value} : entry));
  }

  protected removeNamedValue(id: string) {
    this.namedValues.update(values => values.filter(entry => entry.id !== id));
  }

  protected cancelNamedGroup() {
    this.namedGroup.set('');
    this.namedValues.set([]);
    this.status.set('');
    afterNextRender(() => this.newGroupButton()?.nativeElement.focus(), {injector: this.injector});
  }

  protected createNamedGroup() {
    const engine = this.engine();
    if (!engine) return;
    try {
      const table = engine.createNamedSource(this.namedGroup(), this.namedValues());
      const tableId = crypto.randomUUID();
      const key = this.keyFor(table.name, 'values', new Set(this.inputs().map(input => input.key)));
      const input = this.remap({tableId, key, mode: 'values', columns: []}, table);
      this.newTables.update(tables => ({...tables, [tableId]: table}));
      this.inputs.update(inputs => [...inputs, input]);
      this.cancelNamedGroup();
      if (!this.json().trim()) this.sample();
    } catch (error) { this.fail(error); }
  }

  protected async importDataset(input: HTMLInputElement) {
    const file = input.files?.[0], engine = this.engine(), report = this.report();
    input.value = '';
    if (!file || !engine || !report || this.busy()) return;
    this.busy.set(true);
    try {
      const draft = this.json();
      const refresh = !draft.trim() || draft === this.lastSample;
      const table = await engine.readDatasetSource(file);
      const tableId = crypto.randomUUID();
      const key = this.keyFor(table.name, 'dataset', new Set(this.inputs().map(entry => entry.key)));
      const definition = this.remap({tableId,key,mode:'dataset',columns:[]}, table);
      this.newTables.update(tables => ({...tables, [tableId]:table}));
      this.inputs.update(inputs => [...inputs, definition]);
      if (refresh && this.json() === draft) this.sample();
      this.status.set('CSV dataset added. Save inputs to use it in the report.');
    } catch (error) { this.fail(error); }
    finally { this.busy.set(false); }
  }

  protected update(tableId: string, key: string) {
    this.inputs.update(list => list.map(input => input.tableId === tableId ? {...input, key} : input));
  }

  protected updateColumn(tableId: string, id: string, key: string) {
    this.inputs.update(list => list.map(input => input.tableId === tableId ? {...input,
      columns: input.columns.map(column => column.id === id ? {...column, key} : column)} : input));
  }

  protected remove(tableId: string) {
    this.inputs.update(entries => entries.filter(input => input.tableId !== tableId));
    this.newTables.update(tables => Object.fromEntries(Object.entries(tables).filter(([id]) => id !== tableId)));
    this.selected.set(this.sources()[0]?.[0] ?? '');
  }

  protected setMode(tableId: string, mode: Mode) {
    const table = this.report()?.tables[tableId];
    if (table) this.inputs.update(entries => entries.map(input => input.tableId === tableId
      ? this.remap({...input, mode, paginate: mode === 'dataset' ? input.paginate : undefined}, table) : input));
  }

  protected setPagination(tableId: string, event: Event) {
    const enabled = (event.currentTarget as HTMLInputElement).checked;
    this.inputs.update(entries => entries.map(input => input.tableId === tableId ? {...input, paginate: enabled} : input));
  }

  protected cancel(event: Event) {
    if (this.busy()) event.preventDefault();
  }

  protected close() { this.dialog().nativeElement.close(); }

  protected sample() {
    const report = this.report(), engine = this.engine();
    if (!engine || !report) return;
    try {
      this.lastSample = JSON.stringify(engine.describeTemplateData(report, this.inputs(), this.imageKeys()).sample, null, 2);
      this.json.set(this.lastSample);
      this.status.set('');
    } catch (error) { this.fail(error); }
  }

  protected schema() {
    const connection = this.connection(), report = this.report(), engine = this.engine();
    if (!engine || !connection || !report) return;
    try {
      const {schema} = engine.describeTemplateData(report, this.inputs(), this.imageKeys());
      connection.download(schema, report.title, 'schema');
    } catch (error) { this.fail(error); }
  }

  protected async downloadBundle() {
    const connection = this.connection();
    if (!connection || !this.hasInputs() || this.busy() || this.namedValues().length) return;
    this.busy.set(true);
    this.status.set('Preparing the template bundle…');
    try {
      const files = connection.prepareBundle(connection.scene, {
        definitions: this.inputs(), tables: this.newTables(), imageKeys: this.imageKeys()
      });
      const {packTemplateBundle} = await import('../frontend-runtime/template-bundle');
      const bytes = await packTemplateBundle(files);
      connection.download(new Blob([bytes], {type: 'application/zip'}), connection.scene.title, 'bundle');
      this.status.set('Template bundle downloaded.');
    } catch (error) { this.fail(error); }
    finally { this.busy.set(false); }
  }

  protected async loadData(input: HTMLInputElement) {
    const file = input.files?.[0], report = this.report(), engine = this.engine();
    input.value = '';
    if (!file || !report || !engine || this.busy()) return;
    const definitions = this.inputs(), imageKeys = this.imageKeys();
    this.busy.set(true);
    try {
      const json = await this.readDataFile(file, engine);
      engine.bindTemplateData(report, JSON.parse(json), definitions, imageKeys);
      this.json.set(json);
      this.status.set('Data file loaded. Proof or apply the data.');
    } catch (error) { this.fail(error); }
    finally { this.busy.set(false); }
  }

  private readDataFile(file: File, engine: DataEngine) {
    if (file.size > engine.maxTemplateJsonBytes) throw Error('Choose a JSON file under 20 MB.');
    return file.text();
  }

  protected async checkFiles(input: HTMLInputElement) {
    const files = Array.from(input.files ?? []);
    input.value = '';
    const connection = this.connection(), report = this.report(), engine = this.engine();
    if (!files.length || !connection || !report || !engine || this.busy()) return;

    const definitions = this.inputs(), imageKeys = this.imageKeys(), tables = this.newTables();
    this.checkedFiles.set({definitions, imageKeys, files: []});
    this.busy.set(true);
    this.checkingFiles.set(true);
    this.stopChecks = false;
    let checked = 0;
    try {
      engine.describeTemplateData(report, definitions, imageKeys);
      for (const [index, file] of files.entries()) {
        if (this.stopChecks || !this.dialog().nativeElement.open || this.connection() !== connection) break;
        this.status.set('Checking file ' + (index + 1) + ' of ' + files.length + '…');
        const entry: FileCheck = {index, file};
        try {
          const edit = await this.fileEdit(file, engine, report, {definitions, tables, imageKeys});
          entry.check = await connection.check(connection.scene, edit);
        } catch (error) {
          entry.error = error instanceof Error ? error.message : String(error);
        }
        if (this.connection() !== connection) break;
        this.checkedFiles.update(current => current && {...current, files: [...current.files, entry]});
        checked++;
      }
      this.status.set('Checked ' + checked + ' of ' + files.length + ' files.');
    } catch (error) { this.fail(error); }
    finally {
      this.checkingFiles.set(false);
      this.busy.set(false);
    }
  }

  private async fileEdit(file: File, engine: DataEngine, report: Report, setup: Edit): Promise<Edit> {
    const data = JSON.parse(await this.readDataFile(file, engine));
    return {...setup, ...engine.readTemplateInput(report, data, setup.definitions, setup.imageKeys)};
  }

  protected async proofFile(result: FileCheck) {
    const connection = this.connection(), report = this.report(), engine = this.engine();
    if (!connection || !report || !engine || this.busy() || !result.check?.pageCount) return;
    const setup = {definitions: this.inputs(), tables: this.newTables(), imageKeys: this.imageKeys()};
    const read = (file: File) => this.fileEdit(file, engine, report, setup);
    const references = this.fileChecks().filter(other => other !== result && other.check?.pageCount)
      .map(({index, file}) => ({id: 'file-' + index, name: file.name, edit: () => read(file)}));
    this.busy.set(true);
    this.status.set('Preparing proof for ' + result.file.name + '…');
    try {
      await connection.proof(connection.scene, await read(result.file), {name: result.file.name, references});
      this.status.set('');
    } catch (error) { this.fail(error); }
    finally { this.busy.set(false); }
  }

  protected async downloadReadyPdfs() {
    const connection = this.connection(), report = this.report(), engine = this.engine();
    if (!connection || !report || !engine || this.busy() || !this.hasReadyFiles()) return;
    const checks = this.fileChecks();
    const setup = {definitions: this.inputs(), tables: this.newTables(), imageKeys: this.imageKeys()};
    this.busy.set(true);
    this.checkingFiles.set(true);
    this.stopChecks = false;
    let exported = 0;
    let failed = 0;
    try {
      const {pdfArchive, reportFilename} = await import('./pdf-archive');
      const archive = pdfArchive(), names = new Set<string>();
      const files = [];
      for (const [index, {file, check, error}] of checks.entries()) {
        const info = {data: file.name, pages: check?.pageCount, warnings: check?.warnings};
        if (error || !check || check.issues) {
          files.push({...info, status: 'not-ready', issues: check?.issues, error});
          continue;
        }
        if (this.stopChecks) {
          files.push({...info, status: 'stopped'});
          continue;
        }
        this.status.set('Rendering ' + file.name + ' (' + (index + 1) + ' of ' + checks.length + ')…');
        let pdf;
        try {
          const edit = await this.fileEdit(file, engine, report, setup);
          pdf = await connection.render(connection.scene, edit);
        } catch (error) {
          files.push({...info, status: 'failed', error: error instanceof Error ? error.message : String(error)});
          failed++;
          continue;
        }
        const name = reportFilename(file.name, names);
        await archive.add(name, pdf);
        files.push({...info, status: 'exported', pdf: name});
        exported++;
      }
      if (exported) {
        const archiveFile = await archive.finish({template: report.title, files});
        connection.download(archiveFile, report.title, 'reports');
      }
      const result = exported ? 'Downloaded ' + exported + (exported === 1 ? ' PDF.' : ' PDFs.') : 'No PDFs downloaded.';
      this.status.set(failed ? result + ' ' + failed + (failed === 1 ? ' file could not be rendered.' : ' files could not be rendered.') : result);
    } catch (error) { this.fail(error); }
    finally {
      this.checkingFiles.set(false);
      this.busy.set(false);
    }
  }

  protected stopFileChecks() {
    this.stopChecks = true;
  }

  protected reviewCheck(check: TrialCheck, filename?: string) {
    const connection = this.connection();
    if (!connection) return;
    check.review(() => {
      this.resumeReport = connection.scene;
      this.close();
    }, filename);
  }

  protected downloadData() {
    const connection = this.connection(), report = this.report(), engine = this.engine();
    if (!engine || !connection || !report || this.busy()) return;
    try {
      const data = JSON.parse(this.json());
      engine.bindTemplateData(report, data, this.inputs(), this.imageKeys());
      connection.download(data, report.title, 'data');
      this.status.set('');
    } catch (error) { this.fail(error); }
  }

  protected async apply(mode: 'save' | 'apply' | 'proof' | 'check', placement?: Placement) {
    const connection = this.connection(), report = this.report(), engine = this.engine();
    if (!engine || !connection || !report || this.busy()) return;
    this.busy.set(true);
    try {
      const definitions = this.inputs(), imageKeys = this.imageKeys();
      const input = mode === 'save' ? undefined : JSON.parse(this.json());
      engine.describeTemplateData(report, definitions, imageKeys);
      const data = mode === 'save' ? undefined : engine.readTemplateInput(report, input, definitions, imageKeys);
      const edit: Edit = {definitions, tables: this.newTables(), placement, imageKeys, ...data};
      this.status.set('');
      if (mode === 'check') this.reviewCheck(await connection.check(connection.scene, edit));
      else if (mode === 'proof') await connection.proof(connection.scene, edit);
      else {
        await connection.apply(connection.scene, edit);
        this.close();
      }
    } catch (error) { this.fail(error); }
    finally { this.busy.set(false); }
  }

  private remap(input: Input, table: Table): Input {
    const columns = this.engine()?.inputColumns(table, input.mode) ?? [];
    const previous = new Map(input.columns.map(column => [column.id, column.key]));
    const keys = new Set(columns.flatMap(column => {
      const key = previous.get(column.id);
      return key === undefined ? [] : [key];
    }));
    return {...input, columns: columns.map((column, index) => ({id: column.id,
      key: previous.get(column.id) ?? this.keyFor(column.label, 'column' + (index + 1), keys)}))};
  }

  private keyFor(label: string, fallback: string, used: Set<string>) {
    const root = this.engine()?.dataKey(label, fallback) ?? fallback;
    let key = root;
    for (let index = 2; used.has(key); index++) key = root.slice(0, 58) + index;
    used.add(key);
    return key;
  }

  private fail(error: unknown) { this.status.set(error instanceof Error ? error.message : String(error)); }
}
