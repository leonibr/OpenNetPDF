import {Directive, ElementRef, inject, input} from '@angular/core';

import type {ProjectFileSelection} from '../frontend-runtime/project-validation';

type Destination = ProjectFileSelection['destination'];

@Directive({
  selector: 'input[folioProjectFile]',
  host: {'(change)': 'selectFile()'}
})
export class FolioProjectFile {
  readonly folioProjectFile = input.required<Destination>();
  private readonly element = inject(ElementRef<HTMLInputElement>).nativeElement;

  protected selectFile() {
    const file = this.element.files?.[0];
    this.element.value = '';
    if (!file) return;
    const readBundle = /\.zip$/i.test(file.name) || file.type === 'application/zip'
      ? () => this.readBundle(file) : undefined;
    const detail: ProjectFileSelection = {file, destination: this.folioProjectFile(), readBundle};
    this.element.dispatchEvent(new CustomEvent('folio-project-file', {bubbles: true, detail}));
  }

  private async readBundle(file: File) {
    const {maxTemplateBundleBytes, projectFromBundle} = await import('../frontend-runtime/template-bundle');
    if (file.size > maxTemplateBundleBytes) throw Error('The Folio bundle is too large.');
    return projectFromBundle(new Uint8Array(await file.arrayBuffer()));
  }
}
