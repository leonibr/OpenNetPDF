const printable = /^[ -~\u00a0-\u024f\u1e00-\u1eff\u2010-\u2015\u2018-\u201f\u2020-\u2022\u2026\u2030\u2032\u2033\u2039\u203a\u20ac\u2122\u2212]$/u;

export function printableGlyph(glyph: string) {
  return printable.test(glyph) && glyph !== '\u00ad';
}

export function validText(text: string, limit: number, multiline = false) {
  if (text.length > limit) return false;
  for (const glyph of text) {
    if (!printableGlyph(glyph) && !(multiline && glyph === '\n')) return false;
  }
  return true;
}
