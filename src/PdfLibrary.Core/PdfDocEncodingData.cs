namespace PdfLibrary;

// ISO 32000-1:2008 Annex D.3/Table D.2. This byte mapping does not
// interpret PDF string syntax, Unicode BOMs, language escapes or source editions.
internal static class PdfDocEncodingData
{
    internal static bool TryDecode(byte value, out char scalar)
    {
        if (value < 24 && value is not (9 or 10 or 13) || value is 0x7f or 0x9f or 0xad)
        { scalar = default; return false; }
        scalar = value switch
        {
            0x18 => '\u02d8', // breve
            0x19 => '\u02c7', // caron
            0x1a => '\u02c6',
            0x1b => '\u02d9',
            0x1c => '\u02dd',
            0x1d => '\u02db',
            0x1e => '\u02da',
            0x1f => '\u02dc',
            0x80 => '\u2022',
            0x81 => '\u2020',
            0x82 => '\u2021',
            0x83 => '\u2026',
            0x84 => '\u2014',
            0x85 => '\u2013',
            0x86 => '\u0192',
            0x87 => '\u2044',
            0x88 => '\u2039',
            0x89 => '\u203a',
            0x8a => '\u2212',
            0x8b => '\u2030',
            0x8c => '\u201e',
            0x8d => '\u201c',
            0x8e => '\u201d',
            0x8f => '\u2018',
            0x90 => '\u2019',
            0x91 => '\u201a',
            0x92 => '\u2122',
            0x93 => '\ufb01',
            0x94 => '\ufb02',
            0x95 => '\u0141',
            0x96 => '\u0152',
            0x97 => '\u0160',
            0x98 => '\u0178',
            0x99 => '\u017d',
            0x9a => '\u0131',
            0x9b => '\u0142',
            0x9c => '\u0153',
            0x9d => '\u0161',
            0x9e => '\u017e',
            0xa0 => '\u20ac',
            _ => (char)value
        };
        return true;
    }
}
