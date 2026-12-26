export const fieldLocales = ['en-US', 'en-GB', 'de-DE', 'fr-FR', 'es-ES', 'pt-BR'] as const;
export const fieldCurrencies = ['USD', 'EUR', 'GBP', 'CAD', 'AUD', 'BRL', 'CHF', 'JPY', 'MXN', 'INR'] as const;
export const fieldDateStyles = ['short', 'long'] as const;
export const fieldNumberStyles = ['decimal', 'currency', 'percent'] as const;

type Locale = typeof fieldLocales[number];
type Currency = typeof fieldCurrencies[number];
type DateStyle = typeof fieldDateStyles[number];
export type FieldFormat = {locale: Locale} & (
  {kind: 'date'; style: DateStyle} |
  {kind: 'currency'; decimals: number; currency: Currency} |
  {kind: 'decimal' | 'percent'; decimals: number}
);
export type FieldResult = {text: string; issue?: never} | {text?: never; issue: string};

function includes<T>(values: readonly T[], value: unknown): value is T {
  return values.some(option => option === value);
}

const decimal = /^[+-]?(?:\d+(?:\.\d*)?|\.\d+)(?:e[+-]?\d{1,3})?$/i;
const grouped = /^[+-]?\d{1,3}(?:,\d{3})+(?:\.\d+)?$/;
const date = /^(?!0000)\d{4}-\d{2}-\d{2}$/;

export function validFieldFormat(format: unknown, allowDate = true): format is FieldFormat | undefined {
  if (format === undefined) return true;
  if (!format || typeof format !== 'object') return false;
  const value = format as Partial<Record<'locale' | 'kind' | 'style' | 'decimals' | 'currency', unknown>>;
  if (!includes(fieldLocales, value.locale)) return false;
  if (value.kind === 'date') return allowDate && includes(fieldDateStyles, value.style);
  return includes(fieldNumberStyles, value.kind) && typeof value.decimals === 'number' && Number.isInteger(value.decimals)
    && value.decimals >= 0 && value.decimals <= 6
    && (value.kind !== 'currency' || includes(fieldCurrencies, value.currency));
}

export function createFieldFormatter(format?: FieldFormat | null): (value: string) => FieldResult {
  if (!format) return value => ({text: value});
  if (format.kind === 'date') {
    const formatter = new Intl.DateTimeFormat(format.locale, {dateStyle: format.style, timeZone: 'UTC'});
    return value => {
      const parsed = date.test(value) ? new Date(value + 'T00:00:00Z') : null;
      if (!parsed || !Number.isFinite(parsed.getTime()) || parsed.toISOString().slice(0, 10) !== value)
        return {issue: 'Use a calendar date in YYYY-MM-DD format.'};
      return {text: formatter.format(parsed)};
    };
  }

  const options: Intl.NumberFormatOptions = {style: format.kind, minimumFractionDigits: format.decimals, maximumFractionDigits: format.decimals};
  if (format.kind === 'currency') Object.assign(options, {currency: format.currency, currencyDisplay: 'code'});
  const formatter = new Intl.NumberFormat(format.locale, options);
  return value => {
    const number = grouped.test(value) ? value.replaceAll(',', '') : value;
    if (!decimal.test(number) || !Number.isFinite(Number(number))) return {issue: 'Use a finite decimal number for this format.'};
    // Pass the decimal string to Intl without rounding it through a Number first.
    return {text: formatter.format(number as `${number}`).replace(/[  ]/g, ' ')};
  };
}

export function formatFieldValue(value: string, format?: FieldFormat | null) {
  return createFieldFormatter(format)(value);
}
