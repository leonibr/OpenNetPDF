import {afterNextRender, Component, inject, signal} from '@angular/core';
import {bootstrapApplication} from '@angular/platform-browser';
import {DocumentSearchVisibility, FolioDocumentSearch} from './document-search';
import {FolioIcon} from './icon';
import {FolioGraphicSlots} from './graphic-slots';
import {FolioShapeStyle} from './shape-style';
import {FolioPreflight} from './preflight';
import {FolioPrintProof} from './print-proof';
import {FolioDataField} from './data-field';
import {FolioArrange} from './arrange';
import {FolioSelectionActions} from './selection-actions';
import {FolioInspectorDetails, FolioInspectorHeading} from './inspector-details';
import {FolioObjectTransform} from './object-transform';
import {FolioTextFit} from './text-fit';
import {FolioLineTypography} from './line-typography';
import {FolioParagraphInspector} from './paragraph-inspector';
import {FolioContents} from './contents';
import {FolioColumnGrid} from './column-grid';
import {FolioBaselineGrid} from './baseline-grid';
import {FolioFontLibrary} from './font-library';
import {FolioParagraphStyles} from './paragraph-styles';
import {FolioLineEditor} from './line-editor';
import {FolioPageTextEditor} from './page-text-editor';
import {FolioInsertTable} from './insert-table';
import {FolioTableSheet} from './table-sheet';
import {FolioTablePrintView} from './table-print-view';
import {FolioTableFrameInspector} from './table-frame-inspector';
import {FolioTableHighlights} from './table-highlights';
import {FolioTableColumnFormat} from './table-column-format';
import {FolioChartScale} from './chart-scale';
import {FolioChartInspector} from './chart-inspector';
import {FolioChartAppearance} from './chart-appearance';
import {FolioRepeatGrid} from './repeat-grid';
import {FolioLayerVisibility} from './layer-visibility';
import {FolioLayerProperties} from './layer-properties';
import {TemplateData} from './template-data';
import {EditorControl} from './editor-control';
import {PhotoResolution} from './photo-resolution';
import {FolioNavigator} from './navigator';
import {FolioPhotoCaption} from './photo-caption';
import {FolioWatermark} from './watermark';
import {FolioChartTable} from './chart-table';
import {FolioLeasePresentation} from './lease-presentation';
import {FolioLeaseInspector} from './lease-inspector';
import {FolioSpecimenResults} from './specimen-results';
import {FolioSpecimenInspector} from './specimen-inspector';
import {FolioSampleFigureInspector} from './sample-figure-inspector';
import {FolioReadingOrder} from './reading-order';
import {FolioProofComparison} from './proof-comparison';
import {FolioStackedFade} from './stacked-fade';
import {FolioPhotoPlacement} from './photo-placement';
import {FolioPhotoInspector} from './photo-inspector';
import {FolioPhotoCrop} from './photo-crop';
import {FolioMarkPlot} from './mark-plot';
import {FolioPathGeometry} from './path-geometry';
import {FolioPathAppearance} from './path-appearance';
import {FolioLinePlot} from './line-plot';
import {FolioCommandPalette} from './command-palette';
import {FolioPdfReference} from './pdf-reference';
import {FolioGraphicLibrary} from './graphic-library';
import {FolioNewReport} from './new-report';
import {FolioImportPages} from './import-pages';
import {FolioAppearanceClipboard} from './appearance-clipboard';
import {FolioProjectVersions} from './project-versions';
import {FolioProjectFile} from './project-file';
import {FolioPageBackground} from './page-background';
import {FolioPageLayout} from './page-layout';
import {FolioPageProperties} from './page-properties';
import {FolioGuideInspector} from './guide-inspector';
import {FolioPageOrganizer} from './page-organizer';
import {FolioPageRepeat} from './page-repeat';
import {FolioRecordPreview} from './record-preview';
import {FolioRecordPhoto} from './record-photo';
import {FolioImageLibrary} from './image-library';
import {FolioReportColors} from './report-colors';

@Component({
  selector: 'folio-toolbar',
  imports: [EditorControl, FolioIcon, FolioProjectFile],
  templateUrl: './toolbar.html',
  host: {class: 'angular-layout'}
})
class FolioToolbar {
  protected readonly search = inject(DocumentSearchVisibility);
}

@Component({
  selector: 'folio-workspace',
  imports: [EditorControl, FolioIcon, FolioDocumentSearch, FolioNavigator, FolioArrange, FolioSelectionActions, FolioInspectorDetails, FolioInspectorHeading, FolioGraphicSlots, FolioShapeStyle, FolioLineTypography, FolioParagraphInspector, FolioTextFit, FolioContents, FolioObjectTransform, FolioLayerVisibility, FolioLayerProperties, FolioColumnGrid, FolioBaselineGrid, FolioTableFrameInspector, FolioTablePrintView, FolioTableHighlights, FolioTableColumnFormat, FolioChartInspector, FolioChartAppearance, FolioChartScale, FolioPhotoCaption, FolioChartTable, FolioLeaseInspector, FolioLeasePresentation, FolioSpecimenInspector, FolioSpecimenResults, FolioSampleFigureInspector, FolioStackedFade, FolioPhotoInspector, FolioPhotoPlacement, FolioPhotoCrop, FolioMarkPlot, FolioPathGeometry, FolioPathAppearance, FolioLinePlot, FolioAppearanceClipboard, FolioPdfReference, FolioPageBackground, FolioPageLayout, FolioPageProperties, FolioGuideInspector, FolioPageRepeat, FolioRecordPreview, FolioRecordPhoto],
  templateUrl: './workspace.html',
  host: {class: 'angular-layout'}
})
class FolioWorkspace {
  protected readonly search = inject(DocumentSearchVisibility);
}

@Component({
  selector: 'folio-dialogs',
  imports: [FolioPreflight, FolioPrintProof, FolioWatermark, FolioGraphicLibrary, FolioNewReport, FolioImportPages, FolioInsertTable, FolioTableSheet, FolioFontLibrary, FolioParagraphStyles, FolioLineEditor, FolioPageTextEditor, FolioReportColors, FolioImageLibrary, FolioPageOrganizer, FolioProjectVersions],
  templateUrl: './dialogs.html',
  host: {class: 'angular-layout'}
})
class FolioDialogs {}

@Component({
  selector: 'folio-app',
  imports: [FolioToolbar, FolioWorkspace, FolioDialogs, TemplateData, PhotoResolution, FolioDataField, FolioRepeatGrid, FolioReadingOrder, FolioProofComparison, FolioCommandPalette],
  host: {class: 'angular-layout'},
  template: `
    <folio-toolbar/>
    <folio-workspace/>
    <folio-dialogs/>
    <folio-template-data/>
    <folio-data-field/>
    <folio-repeat-grid/>
    <folio-photo-resolution/>
    <folio-reading-order/>
    <folio-proof-comparison/>
    <folio-command-palette/>
    @if (startupError()) { <p class="angular-startup-error" role="alert">{{ startupError() }}</p> }
  `
})
class FolioApp {
  protected readonly startupError = signal('');

  constructor() {
    const studioEntry = '/studio.js';
    afterNextRender(() => {
      void import(studioEntry).then(() => {
        document.documentElement.dataset['folioReady'] = 'true';
      }).catch((error: Error) => {
        this.startupError.set(error.message || 'Folio could not start.');
      });
    });
  }
}

void bootstrapApplication(FolioApp);
