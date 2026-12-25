import {describe, expect, it, vi} from 'vitest';
import {paragraphStyleSession, type StyleLibraryRequest} from './paragraph-style-session.js';
import {initializeProject} from './project-state.js';
import {
  assignParagraphStyle, defaultParagraphStyles, synchronizeParagraph, validParagraphProperties, validParagraphStyles
} from './paragraph-styles.js';

describe('paragraph styles', () => {
  it('opens styles saved before indent and character width were added', () => {
    const styles = defaultParagraphStyles();
    expect(validParagraphStyles(styles, 4)).toBe(true);
    expect(validParagraphStyles([{...styles[0], name: 'Broken', characterWidth: 0}], 4)).toBe(false);
    expect(validParagraphProperties({misspelledLeading: 18}, 4, true)).toBe(false);
  });

  it('updates linked text while preserving overrides and keeps the appearance when detached', () => {
    const [body, heading] = defaultParagraphStyles();
    const block = {...body, paragraphStyleId: body.id, styleOverrides: {size: 16}};
    expect(synchronizeParagraph(block, {...body, size: 12, leading: 20, hangingIndent: 6})).toBe(true);
    expect(block).toMatchObject({size: 16, leading: 20, hangingIndent: 6});
    expect(assignParagraphStyle(block, null)).toBe(false);
    expect(block).toMatchObject({size: 16, leading: 20, hangingIndent: 6});
    expect(block).not.toHaveProperty('paragraphStyleId');
    expect(block).not.toHaveProperty('styleOverrides');
    expect(assignParagraphStyle(block, heading)).toBe(true);
    expect(block).toMatchObject({size: heading.size, hangingIndent: 0, paragraphStyleId: heading.id});
  });

  it('does not edit a matching style in a different report from an open library', () => {
    const makeReport = (title: string) => initializeProject({title,
      pages: [{name: 'Cover', width: 612, height: 792, items: []}]});
    const original = makeReport('Original'), replacement = makeReport('Replacement');
    let report = original;
    const show = vi.fn<(request: StyleLibraryRequest) => void>();
    const change = vi.fn((edit: () => void) => edit());
    const library = paragraphStyleSession({current: () => report, show, change, refreshParagraph() {}});
    library.open();
    const [[request]] = show.mock.calls;
    const [style] = replacement.paragraphStyles;
    report = replacement;
    expect(request.edit(style.id, 'name', 'Changed')).toContain('The project changed');
    expect(change).not.toHaveBeenCalled();
    expect(style.name).toBe('Body');
    expect(original.paragraphStyles[0].name).toBe('Body');
  });
});
