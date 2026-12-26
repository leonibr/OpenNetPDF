export const editorTools = ['select', 'text', 'shape', 'link', 'pen', 'nodes', 'gradient', 'specimen', 'reserve', 'chart-range'] as const;
export type EditorTool = typeof editorTools[number];
type ViewAction = 'grid' | 'layout-guides' | 'preview-links' | 'show-flow' | 'facing-pages' | 'snap';
type Options = {
  document: Document;
  paper: HTMLElement;
  clearCrop: () => void;
  clearPen: () => void;
  clearNode: () => void;
  clearGuide: () => void;
  prepareLinkPreview: () => void;
  render: () => void;
  repaintSelection: () => void;
  repaintGuides: () => void;
  revealFacing: () => void;
  feedback: (message: string) => void;
};

const hints: Partial<Record<EditorTool, string>> = {
  pen: 'Click points or drag curve handles. Click the first point to close, or press Enter for an open path.',
  nodes: 'Select a vector path, then drag an anchor or its handle.',
  gradient: 'Drag on the page from the start color toward the end color.',
  link: 'Draw an area on the page, then choose its destination.',
  specimen: 'Click where the base of the leaf blade should sit.',
  reserve: 'Click where the lease comparison should start.'
};

export function editorViewControls(options: Options) {
  const state = {tool: 'select' as EditorTool, grid: false, snap: true, layoutGuides: false,
    previewLinks: false, facingPages: false, showFrameFlow: false};

  function setTool(value: string) {
    const next = editorTools.find(tool => tool === value);
    if (!next) return;
    options.clearCrop();
    if (next !== 'pen') options.clearPen();
    const leavePreview = next !== 'select' && state.previewLinks;
    if (leavePreview) state.previewLinks = false;
    if (next !== 'nodes') options.clearNode();
    state.tool = next;
    for (const button of options.document.querySelectorAll<HTMLButtonElement>('[data-tool]'))
      button.classList.toggle('active', button.dataset.tool === next);
    options.paper.style.cursor = next === 'select' ? '' : 'crosshair';
    options.repaintGuides();
    const hint = hints[next];
    if (hint) options.feedback(hint);
    if (leavePreview) options.render();
    else options.repaintSelection();
  }

  function pressed(name: ViewAction, value: boolean) {
    options.document.querySelector('[data-action=' + name + ']')?.setAttribute('aria-pressed', String(value));
  }

  function toggle(action: ViewAction) {
    switch (action) {
      case 'grid':
        state.grid = !state.grid;
        pressed(action, state.grid);
        options.render();
        break;
      case 'layout-guides':
        state.layoutGuides = !state.layoutGuides;
        if (!state.layoutGuides) options.clearGuide();
        options.render();
        break;
      case 'preview-links':
        state.previewLinks = !state.previewLinks;
        if (state.previewLinks) {
          options.prepareLinkPreview();
          setTool('select');
        }
        options.render();
        if (state.previewLinks) options.feedback('Click a page link to test its destination.');
        break;
      case 'show-flow':
        state.showFrameFlow = !state.showFrameFlow;
        pressed(action, state.showFrameFlow);
        options.repaintSelection();
        break;
      case 'facing-pages':
        state.facingPages = !state.facingPages;
        options.render();
        options.revealFacing();
        break;
      case 'snap':
        state.snap = !state.snap;
        pressed(action, state.snap);
        break;
    }
  }

  return {state, setTool, toggle};
}
