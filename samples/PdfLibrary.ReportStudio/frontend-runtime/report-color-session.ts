import {validColorOverrides, type ColorReport} from './paint-colors.js';
import type {EditableProject} from './project-state.js';
import type {ColorOverrides, ScenePage} from './scene-model.js';
import {validTemplateColorInputs} from './template-keys.js';

type Location = {report: EditableProject; pageIndex: number; revision: number};
export type ReportColorRequest = {
  report: ColorReport;
  initialPage: number;
  thumbnail: (page: ScenePage, index: number, overrides: ColorOverrides) => SVGSVGElement;
  apply: (overrides: ColorOverrides, inputs: Readonly<Record<string, string>>) => string | null;
};
type Options = {
  current: () => Location | null;
  thumbnail: ReportColorRequest['thumbnail'];
  show: (request: ReportColorRequest) => void;
  change: (apply: () => void, message: string, settings: {refreshDerived: boolean}) => void;
};

export function reportColorSession(options: Options) {
  return () => {
    const initial = options.current();
    if (!initial) return;
    const {report, pageIndex, revision} = initial;
    options.show({report, initialPage: pageIndex, thumbnail: options.thumbnail, apply(overrides, inputs) {
      const latest = options.current();
      if (!latest || latest.report !== report || latest.revision !== revision)
        return 'The report changed. Reopen Report colors to edit the current palette.';
      if (!validColorOverrides(overrides) || !validTemplateColorInputs(inputs))
        return 'Enter valid colors and unique template color keys.';
      options.change(() => {
        if (Object.keys(overrides).length) report.colorOverrides = {...overrides};
        else delete report.colorOverrides;
        if (Object.keys(inputs).length) report.templateColorInputs = {...inputs};
        else delete report.templateColorInputs;
      }, 'Report colors updated', {refreshDerived: false});
      return null;
    }});
  };
}
